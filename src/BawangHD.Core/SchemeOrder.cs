using System.Buffers.Binary;

namespace BawangHD;

// D046 and D06E compare an original 0..99 draw with the threshold. Never advance either cursor here.
public readonly record struct SchemeForecast(int Threshold,int LeastLoss,int GreatestLoss)
{
    public static SchemeForecast Read(ReadOnlySpan<byte> rom,ReadOnlySpan<byte> ram,bool recruit,Officer agent,int loyalty)
    {
        if(loyalty is <0 or >100) throw new ArgumentOutOfRangeException(nameof(loyalty));
        const int page=16+0x1c*8192-0xc000;
        if(recruit)
        {
            // D2E3 chooses one of six pairs in D3AD. The last comparison rejects loyalty >=76.
            ReadOnlySpan<int> cutoffs=[0xd2f0,0xd2f6,0xd2fc,0xd302,0xd308,0xd30e];
            for(int i=0;i<cutoffs.Length;i++)
            {
                if(loyalty>=rom[page+cutoffs[i]]) continue;
                var pair=rom.Slice(page+0xd3ad+4*i,4);
                int bonus=BinaryPrimitives.ReadUInt16LittleEndian(pair);
                int divisor=BinaryPrimitives.ReadUInt16LittleEndian(pair[2..]);
                int grade=ram[0x3cb+12*agent.Id]>>4;
                return new((agent.Intellect*agent.Virtue+grade*rom[page+0xd377]+bonus)/divisor,0,0);
            }
            return default;
        }
        // D3C5 and D086. A successful first check can still roll a zero reduction.
        int limit=Math.Max(0,rom[page+0xd3d3]-loyalty)*(agent.Intellect+agent.Virtue)/rom[page+0xd40f];
        int loss=agent.Intellect/rom[page+0xd087];
        return new(Math.Min(100,limit),Math.Min(loyalty,loss),Math.Min(loyalty,loss+3));
    }
}

public readonly record struct SchemeResult(bool Success,int Loyalty,bool Vacated);

/// <summary>1C:CF00-D181. The cartridge owns both rolls, the loyalty change and any roster transfer.</summary>
public sealed class SchemeOrder : CityOrder
{
    public bool Recruit { get; }
    public City Target { get; }
    public int TargetRow { get; }
    public int AgentRow { get; }
    public Officer Subject { get; }
    public Officer Agent { get; }
    public int Loyalty { get; }
    public SchemeForecast Forecast { get; }
    readonly byte[] stationed,opponents;

    public static bool Eligible(byte[] ram,City source,City target,int row)=>
        target.Owner>=0 && target.Owner!=source.Owner && (uint)row<target.Officers &&
        ram[32*target.Id+17+row]!=Opening.RulerId(ram,target.Owner);

    public SchemeOrder(NesSession s,byte[] rom,bool recruit,int target,int targetRow,int agentRow):base(s,rom)
    {
        try
        {
            var ram=s.Memory(0);
            Require((uint)target<30 && (uint)agentRow<before.Officers && (!recruit || before.Officers<10),"执行武将及空位");
            Target=City.ReadOpening(rom,ram)[target];
            Require(Eligible(ram,before,Target,targetRow),"目标武将");
            Recruit=recruit;
            TargetRow=targetRow;
            AgentRow=agentRow;
            var ours=DomesticOrder.Officers(ram,before.Id);
            var theirs=DomesticOrder.Officers(ram,target);
            Agent=ours[agentRow];
            Subject=theirs[targetRow];
            Loyalty=RewardOrder.Loyalty(ram,Subject.Id);
            Forecast=SchemeForecast.Read(rom,ram,recruit,Agent,Loyalty);
            stationed=ours.Select(o=>o.Id).ToArray();
            opponents=theirs.Select(o=>o.Id).ToArray();

            Enter(150,0xa355,"城内菜单");
            flow.Advance(30,Pad.Up);
            Require(s.Memory()[18]==4,"对外指令");
            Enter(180,0xcbf4,"外交");
            flow.Advance(30,recruit?Pad.Down:Pad.Right);
            Require(s.Memory()[18]==(recruit?2:1),"计谋");
            flow.Advance(240,Pad.A);
            Navigate(Target,m=>(m[0x400],m[0x401])==(6,8));
            SelectOfficer(targetRow,Subject.Id,target);
            SelectOfficer(agentRow,Agent.Id,before.Id);
            Enter(180,0xd641,"执行确认");
            var m=s.Memory();
            Require((m[0x400],m[0x401],m[0x470],m[0x471],m[0x472],m[0x42c],m[0x481],m[18])==
                (6,11,before.Id,target,recruit?1:0,Subject.Id,Agent.Id,0) &&
                ram.AsSpan(0,0xf06).SequenceEqual(s.Memory(0).AsSpan(0,0xf06)),"双方武将及命令书");
        }
        catch { Dispose(); throw; }
    }

    void SelectOfficer(int row,byte id,int city)
    {
        Enter(180,0xd758,"武将名单");
        for(int i=0;i<row;i++) flow.Advance(30,Pad.Down);
        var m=session.Memory();
        Require(m[0x402]==city && m[18]==row && m[0x151+row]==id,"武将位置");
    }

    public SchemeResult Confirm()
    {
        CheckPending();
        try
        {
            flow.Advance(640,Pad.A);
            var m=session.Memory();
            var ram=session.Memory(0);
            bool success=m[0x470]==(Recruit?0x4b:0x4e);
            bool moved=success && Recruit;
            Require((m[0x400],m[0x401])==(6,14) && ram[0xf05]==orders-1 &&
                (success || m[0x470]==0x4c) && (!moved || m[0x473]==2),"计谋答复");
            var cities=City.ReadOpening(rom,ram);
            var source=cities[before.Id];
            var target=cities[Target.Id];
            int loyalty=RewardOrder.Loyalty(ram,Subject.Id);
            Require(source.Gold==before.Gold && source.Rice==before.Rice &&
                target.Gold==Target.Gold && target.Rice==Target.Rice &&
                DomesticOrder.Officers(ram,source.Id).Select(o=>o.Id).SequenceEqual(
                    moved?stationed.Append(Subject.Id):stationed) &&
                DomesticOrder.Officers(ram,target.Id).Select(o=>o.Id).SequenceEqual(
                    moved?opponents.Where(id=>id!=Subject.Id):opponents) &&
                (moved || (success ? loyalty<=Loyalty : loyalty==Loyalty)),"计谋结果");
            bool vacated=moved && opponents.Length==1;
            flow.Advance(240,Pad.A);
            if(vacated && orders>1) Require(session.Memory(0)[Target.Id*32]==7,"空城归属");
            Finish();
            return new(success,loyalty,vacated);
        }
        finally { Dispose(); }
    }
}
