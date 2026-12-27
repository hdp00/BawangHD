using System.Buffers.Binary;

namespace BawangHD;

/// <summary>Keep the ROM's recruitment and troop editor speculative until the player accepts.</summary>
public sealed class RecruitOrder : CityOrder
{
    public const int MaxAllocatedTroops=1099;
    public int Recruits { get; private set; }
    public int Cost { get; private set; }
    public int Reserve { get; private set; }
    public IReadOnlyList<Officer> Roster { get; }
    public int Troops(int row) => ReadTroops(session.Memory(0),row);
    // 1B:B294 caps the reserve first. B2C6 divides gold by 20 before buying whole hundreds.
    public static int Limit(int gold,int reserve)=>Math.Min(gold/20,Math.Max(0,10000-reserve)/100);
    int ReadTroops(byte[] ram,int row) =>
        BinaryPrimitives.ReadUInt16LittleEndian(ram.AsSpan(0x3c8+Roster[row].Id*12));

    public RecruitOrder(NesSession session,byte[] rom,int hundreds) : base(session,rom)
    {
        try
        {
            if (hundreds is <0 or >100) throw new ArgumentOutOfRangeException(nameof(hundreds));
            Roster=Array.AsReadOnly(DomesticOrder.Officers(session.Memory(0),before.Id));
            flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==1,"军备入口");
            Enter(120,0xaf05,"军备");
            flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==1,"征兵入口");
            flow.Advance(120,Pad.A);
            flow.Advance(90,Pad.A);
            var input=session.Memory();
            int limit=BinaryPrimitives.ReadUInt16LittleEndian(input.AsSpan(0x490));
            Require(limit==Limit(before.Gold,before.Reserve) && input[0x48e]==0 && input[0x48f]==0,"初始征兵数");
            if(limit==0 && hundreds>0) throw new InvalidOperationException("本城当前无法征兵，可选择只分兵。");
            int accepted=Math.Min(hundreds,limit);
            // Keep the extra capped tap of legacy single-digit drafts. 0007 is packed BCD,
            // while DA04 edits the binary quantity at 048E and DB09 selects 1, 10 or 100.
            if(accepted<10)
            {
                for(int n=0;n<Math.Min(hundreds,limit+1);n++) flow.Advance(30,Pad.Up);
            }
            else for(int n=accepted;n>0;n/=10)
            {
                if(n!=accepted) flow.Advance(30,Pad.Left);
                for(int digit=0;digit<n%10;digit++) flow.Advance(30,Pad.Up);
            }
            Require(BinaryPrimitives.ReadUInt16LittleEndian(session.Memory().AsSpan(0x48e))==accepted,"征兵数量");
            Recruits=accepted*100;
            Enter(90,0xd641,"确认征兵");
            Require(session.Memory()[18]==0,"征兵选项");
            flow.Advance(630,Pad.A);
            var result=session.Memory();
            Require(result[16] is 0x7b or 0x7f && result[17]==0xb6,"征兵结果页");
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            Cost=before.Gold-city.Gold;
            Reserve=city.Reserve;
            Require(Cost==accepted*20 && ram[0xf05]==orders-1 && city.Owner==before.Owner &&
                Reserve==before.Reserve+Recruits && city.Soldiers==before.Soldiers,"征兵开支与兵数");
            Enter(120,0xd758,"分兵");
            Require(session.Memory()[18]==0,"分兵位置");
        }
        catch { Dispose(); throw; }
    }

    void Select(int row)
    {
        int cursor=session.Memory()[18];
        Require(cursor<=Roster.Count,"分兵光标");
        int delta=row-cursor;
        if (row==Roster.Count && cursor==0) delta=-1;
        for(int i=0;i<Math.Abs(delta);i++) flow.Advance(30,delta<0 ? Pad.Up : Pad.Down);
        Require(session.Memory()[18]==row,"分兵目标");
    }

    // 1C:D805 first returns the remainder to the reserve, limited by its capacity
    // (D987). D83A then draws up to 100, D881 only subtracts 100 with no remainder.
    public static int Adjustment(int troops,int reserve,bool increase)
    {
        if(increase && troops>=1000 || !increase && troops==0) return 0;
        int returned=Math.Min(troops%100,Math.Max(0,10000-reserve));
        if(increase) return Math.Min(100,reserve+returned)-returned;
        return returned!=0 ? -returned : reserve<=9900 ? -100 : 0;
    }

    public bool Adjust(int row,bool increase)
    {
        CheckPending();
        if (row<0 || row>=Roster.Count) throw new ArgumentOutOfRangeException(nameof(row));
        try
        {
            Select(row);
            int old=Troops(row);
            flow.Advance(30,increase ? Pad.Right : Pad.Left);
            var ram=session.Memory(0);
            int delta=ReadTroops(ram,row)-old;
            Require(delta==Adjustment(old,Reserve,increase) &&
                BinaryPrimitives.ReadUInt16LittleEndian(session.Memory().AsSpan(0x42c))==Reserve-delta,"分兵变化");
            if (delta==0) return false;
            Reserve-=delta;
            Require(Reserve+Enumerable.Range(0,Roster.Count).Sum(i=>ReadTroops(ram,i))
                ==before.TotalTroops+Recruits,"分兵总数");
            return true;
        }
        catch { Dispose(); throw; }
    }

    internal void ResumeAllocation(byte[] quoted)
    {
        var ram=session.Memory(0);
        var work=session.Memory();
        Require(work[16]==0x58 && work[17]==0xd7 && work[18]<Roster.Count,"分兵存档位置");
        int soldiers=0;
        for(int i=0;i<Roster.Count;i++)
        {
            int amount=ReadTroops(ram,i);
            // D82A checks before adjustment. With a full reserve, 999 can become 1099.
            Require(amount<=MaxAllocatedTroops,"存档兵力");
            soldiers+=amount;
            int offset=0x3c8+Roster[i].Id*12;
            ram.AsSpan(offset,2).CopyTo(quoted.AsSpan(offset,2));
        }
        Reserve=before.TotalTroops+Recruits-soldiers;
        Require(Reserve is >=0 and <=10000 &&
            Reserve==BinaryPrimitives.ReadUInt16LittleEndian(work.AsSpan(0x42c)) &&
            quoted.AsSpan().SequenceEqual(ram),"存档后备与城池");
    }

    public Receipt Confirm()
    {
        CheckPending();
        try
        {
            Select(Roster.Count);
            // The next faction already has its own orders a few frames after the last command.
            flow.Advance(5,Pad.A);
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            Require(city.Reserve==Reserve && city.TotalTroops==before.TotalTroops+Recruits &&
                city.Gold==before.Gold-Cost && (orders==1 || ram[0xf05]==orders-1),"分兵结算");
            flow.Advance(115);
            Finish();
            return new Receipt(before,city,Cost,orders-1);
        }
        finally { Dispose(); }
    }
}
