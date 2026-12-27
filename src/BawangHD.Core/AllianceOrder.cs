using System.Buffers.Binary;

namespace BawangHD;

public enum AllianceResult { Rejected, Offered, Agreed, Declined, Insufficient, Cancelled }

// 1C:CDBA-CE31 determines whether terms can be offered. 19:BB48-BB72 sets
// their amount. Resource type and the actual response remain native rolls.
public readonly record struct AllianceForecast(int Threshold,int Tribute)
{
    internal static AllianceForecast Calculate(ReadOnlySpan<byte> rom,int ours,int theirs,int intellect,int virtue,int rival)
    {
        int divisor=rom[16+0x1c*8192+0xe16];
        int limit=System.Math.Max(0,ours-theirs)+System.Math.Max(0,intellect+virtue-rival)/divisor;
        int page=16+0x19*8192;
        return new(limit,(rom[page+0x1b49]-limit)*rom[page+0x1b5a]);
    }

    public static AllianceForecast Read(byte[] rom,byte[] ram,int source,int target,Officer envoy)
    {
        int ours=0,theirs=0;
        for(int city=0;city<30;city++)
        {
            int owner=ram[city*32]&7;
            if(owner==source) ours++;
            else if(owner==target) theirs++;
        }
        int rival=ram[0x3c2+12*ram[0xf07+8*target]];
        return Calculate(rom,ours,theirs,envoy.Intellect,envoy.Virtue,rival);
    }
}

/// <summary>One city order. The cartridge rolls the response and chooses the requested tribute.</summary>
public sealed class AllianceOrder : CityOrder
{
    public const int IncomingMonths=10, OutgoingMonths=12;

    // 19:A046-A068 calls A209 once per month, including the December rollover.
    public static (int Year,int Month) Expires(Calendar now,int months)
    {
        if(months is <0 or >15) throw new ArgumentOutOfRangeException(nameof(months));
        int index=now.Month-1+months;
        return (now.Year+index/12,index%12+1);
    }

    public int Faction { get; }
    public int EnvoyRow { get; }
    public int Months { get; }
    public bool Breaking=>Months>0;
    public bool Offered { get; private set; }
    public int Tribute { get; private set; }
    public bool Rice { get; private set; }
    public bool Affordable=>Tribute<=(Rice?Source.Rice:Source.Gold);
    public AllianceForecast? Forecast { get; }

    // 1C:D4ED. Faction IDs are native IDs, not the HD portrait order.
    public static int Duration(byte[] ram,int source,int target)
    {
        if((uint)source>=7 || (uint)target>=7) throw new ArgumentOutOfRangeException();
        return (ram[0xf0b+8*source+target/2]>>(4*(target&1)))&15;
    }

    public static bool Eligible(byte[] ram,int source,int target)=>
        (uint)source<7 && (uint)target<7 && source!=target && ram[0xf07+target*8]<237 &&
        ram[0xf0a+target*8]==3;

    public AllianceOrder(NesSession s,byte[] rom,int target,int row):base(s,rom)
    {
        try
        {
            var ram=s.Memory(0);
            int source=ram[before.Id*32];
            if(!Eligible(ram,source,target)) throw new InvalidOperationException("请选择其他在位君主。");
            Faction=target;
            EnvoyRow=row;
            Months=Duration(ram,source,target);
            Require(Months==Duration(ram,target,source),"双方盟约");
            Require(Breaking ? row==-1 : (uint)row<before.Officers,"使者");
            if(!Breaking) Forecast=AllianceForecast.Read(rom,ram,source,target,DomesticOrder.Officers(ram,before.Id)[row]);
            Enter(150,0xa355,"城内菜单");
            flow.Advance(30,Pad.Up);
            Require(s.Memory()[18]==4,"对外指令");
            Enter(180,0xcbf4,"外交");
            Enter(240,0xcd3b,"势力选择");
            var m=s.Memory();
            int index=Array.IndexOf(m,(byte)target,0x490,6)-0x490;
            Require(index>=0 && m[0x470]==source && m[18]==0,"目标势力");
            if((index&1)!=0) flow.Advance(30,Pad.Right);
            for(int i=0;i<index/2;i++) flow.Advance(30,Pad.Down);
            Require(s.Memory()[18]==index,"目标君主");
            if(Breaking) Enter(240,0xd641,"解盟确认");
            else
            {
                Enter(180,0xd758,"派遣使者");
                for(int i=0;i<row;i++) flow.Advance(30,Pad.Down);
                Require(s.Memory()[18]==row,"使者位置");
                Enter(180,0xd641,"出使确认");
            }
            m=s.Memory();
            Require((m[0x400],m[0x401],m[0x402],m[0x471],m[18])==(6,Breaking?6:4,before.Id,target,0) &&
                (Breaking || m[0x481]==ram[32*before.Id+17+row]) &&
                ram.AsSpan(0,0xf06).SequenceEqual(s.Memory(0).AsSpan(0,0xf06)),"使者及费用");
        }
        catch { Dispose(); throw; }
    }

    public AllianceResult Send()
    {
        CheckPending();
        if(Offered) throw new InvalidOperationException("请先答复盟约条件。");
        try
        {
            flow.Advance(Breaking?240:640,Pad.A);
            var m=session.Memory();
            Require(m[0x400]==6 && session.Memory(0)[0xf05]==orders-1,"出使消耗");
            if(!Breaking && m[0x401]==17)
            {
                Require((m[16],m[17],m[18],m[0x470],m[0x471],m[0x473])==(0xda,0xd2,0,0xec,Faction,3) &&
                    m[0x42d] is 0xf0 or 0xf1,"盟约条件");
                Tribute=BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x42f));
                Rice=m[0x42d]==0xf1;
                Offered=true;
                return AllianceResult.Offered;
            }
            Require(m[0x401]==14 && (Breaking ? m[0x473]==128 : m[0x470]==0x43),"外交答复");
            return Complete(Breaking?AllianceResult.Cancelled:AllianceResult.Rejected);
        }
        catch { Dispose(); throw; }
    }

    public AllianceResult Answer(bool accept)
    {
        CheckPending();
        if(!Offered) throw new InvalidOperationException("没有待答复的盟约。");
        try
        {
            if(!accept) flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==(accept?0:1),"答复选项");
            flow.Advance(240,Pad.A);
            return Complete(!accept ? AllianceResult.Declined :
                Affordable ? AllianceResult.Agreed : AllianceResult.Insufficient);
        }
        catch { Dispose(); throw; }
    }

    AllianceResult Complete(AllianceResult result)
    {
        var m=session.Memory();
        var ram=session.Memory(0);
        int source=ram[before.Id*32];
        bool paid=result==AllianceResult.Agreed;
        int duration=paid?OutgoingMonths:0;
        var city=City.ReadOpening(rom,ram)[before.Id];
        Require((m[0x400],m[0x401])==(6,14) && ram[0xf05]==orders-1 &&
            Duration(ram,source,Faction)==duration && Duration(ram,Faction,source)==duration &&
            city.Gold==before.Gold-(paid && !Rice?Tribute:0) &&
            city.Rice==before.Rice-(paid && Rice?Tribute:0),"盟约期限与金米");
        flow.Advance(240,Pad.A);
        Finish();
        return result;
    }
}
