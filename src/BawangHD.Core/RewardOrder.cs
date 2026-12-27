namespace BawangHD;

public sealed record RewardReceipt(City After,byte? Recipient,int Previous,int Current,int OrdersLeft);

/// <summary>1B:BA04. Award a stationed officer or distribute resources to the city.</summary>
public sealed class RewardOrder : CityOrder
{
    public int Gold { get; }
    public int Rice { get; }
    public bool Treasure { get; }
    public int Row { get; }
    public byte? Recipient { get; }
    public int Previous { get; }
    public static int Limit(int stock)=>Math.Min(100,stock)/10*10;
    public static bool ValidAmount(int amount,int stock)=>amount>=0 && amount<=Limit(stock) && amount%10==0;
    public static byte Loyalty(byte[] ram,byte officer)=>ram[0x3c3+12*officer];
    public static bool CanAward(City city,int loyalty)=>loyalty<90 && (city.Gold>=10 || city.Treasures>0);
    public static bool CanRelieve(City city)=>city.Control<100 && (city.Gold>=10 || city.Rice>=10);

    public static RewardOrder Award(NesSession session,byte[] rom,int row,int gold,bool treasure=false)
        =>new(session,rom,row,gold,0,treasure);
    public static RewardOrder Relief(NesSession session,byte[] rom,int gold,int rice)
        =>new(session,rom,null,gold,rice,false);

    RewardOrder(NesSession session,byte[] rom,int? row,int gold,int rice,bool treasure):base(session,rom)
    {
        try
        {
            var start=session.Memory(0);
            Gold=gold;
            Rice=rice;
            Treasure=treasure;
            Row=row??-1;
            if(!ValidAmount(gold,before.Gold) || !ValidAmount(rice,before.Rice))
                throw new InvalidOperationException("金米需以十为单位，每项最多一百，且不能超过库存。");
            if(treasure ? gold!=0 || before.Treasures==0 : gold+rice==0)
                throw new InvalidOperationException("请核对赏赐或赈济的物资。");
            if(row.HasValue)
            {
                var officers=DomesticOrder.Officers(start,before.Id);
                if((uint)Row>=officers.Length) throw new InvalidOperationException("请选择本城驻将。");
                Recipient=officers[Row].Id;
                Previous=Loyalty(start,Recipient.Value);
                if(Previous>=90) throw new InvalidOperationException("忠诚达到 90 的武将无法受赏。");
            }
            else
            {
                Previous=before.Control;
                if(Previous>=100) throw new InvalidOperationException("本城统治度已满。");
            }

            flow.Advance(30,Pad.Right);
            flow.Advance(30,Pad.Right);
            Enter(120,0xb815,"物资菜单");
            flow.Advance(30,Pad.Down);
            Enter(150,0xbac5,"赏赐与赈济");
            if(Recipient.HasValue)
            {
                Enter(150,0xbb74,"赏赐种类");
                if(treasure) flow.Advance(30,Pad.Right);
                else
                {
                    flow.Advance(150,Pad.A);
                    InputTens(gold,before.Gold,7,0);
                }
                Enter(treasure?150:120,0xd758,"受赏武将");
                for(int i=0;i<Row;i++) flow.Advance(30,Pad.Down);
                Require(session.Memory()[18]==Row,"受赏武将位置");
                Enter(150,0xd641,"赏赐确认");
            }
            else
            {
                flow.Advance(30,Pad.Down);
                flow.Advance(150,Pad.A);
                InputTens(gold,before.Gold,10,0);
                flow.Advance(120,Pad.A);
                InputTens(rice,before.Rice,10,2);
                Enter(120,0xd641,"赈济确认");
            }
            var m=session.Memory();
            Require(m[0x400]==4 && m[0x401]==(Recipient.HasValue?9:11) && m[0x402]==before.Id && m[18]==0 &&
                (Recipient.HasValue ? m[0x481]==Recipient && m[0x470]==(treasure?1:0) && (treasure || m[0x48e]==gold)
                : m[0x42c]==gold && m[0x42f]==rice),"所选物资和对象");
            Require(start.AsSpan(0,0xf06).SequenceEqual(session.Memory(0).AsSpan(0,0xf06)),"支付前状态");
        }
        catch { Dispose(); throw; }
    }

    void InputTens(int amount,int stock,int stage,int field)
    {
        var m=session.Memory();
        Require(m[0x401]==stage && m[0x472]==field && m[0x48e]==0 && m[0x490]==Limit(stock)/10,"物资上限");
        if(amount==100) flow.Advance(30,Pad.Left);
        for(int i=0;i<(amount==100?1:amount/10);i++) flow.Advance(30,Pad.Up);
        Require(session.Memory()[0x48e]==amount/10,"发放数量");
    }

    public RewardReceipt Confirm()
    {
        CheckPending();
        try
        {
            flow.Advance(600,Pad.A);
            var m=session.Memory();
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6 && m[0x401]==14,"赏赐或赈济结果");
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            int current=Recipient is byte id ? Loyalty(ram,id) : city.Control;
            Require(current-Previous==m[0x42c] && current<=(Recipient.HasValue?99:100) &&
                ram[0xf05]==orders-1 && city==before with
                {
                    Gold=before.Gold-Gold,Rice=before.Rice-Rice,Treasures=before.Treasures-(Treasure?1:0),
                    Control=Recipient.HasValue?before.Control:current
                },"发放物资、命令书与实际增量");
            flow.Advance(120,Pad.A);
            Finish();
            return new(city,Recipient,Previous,current,orders-1);
        }
        finally { Dispose(); }
    }
}
