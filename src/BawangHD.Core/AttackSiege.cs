using System.Buffers.Binary;

namespace BawangHD;

public sealed record AssaultResult(DefenseOutcome Outcome,int FriendlyLost,int EnemyLost,int FriendlyOfficersLost,int EnemyOfficersLost)
{
    // 0D:CBA3 / CC00 replace the defending and attacking totals with losses.
    // Read them before leaving 0C/03, with the attacking player first.
    internal static AssaultResult Decode(byte[] m,DefenseOutcome outcome)
    {
        if((m[0x500],m[0x501])!=(12,3) || m[0x51e]>10 || m[0x51f]>10)
            throw new InvalidOperationException("无法核对出征战报，已撤回本次操作。");
        return new(outcome,BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x51c)),
            BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x51a)),m[0x51f],m[0x51e]);
    }
}

public sealed partial class BattleController
{
    // 09:CEAB / CF06 / D66E. Message numbers are reversed on the two sides.
    internal static DefenseOutcome? AttackSiegeResult(byte[] m,byte[] ram)
    {
        int faction=m[0x507]>>4;
        if(faction>=7 || (m[0x507]&15)>=7 || m[0x52a]>=30 || m[0x50e]>=30 ||
            !ExpeditionOrder.OriginMatches(ram,m[0x52a],faction) || ram[0xf03]!=faction || m[0x50f]!=0 ||
            ram[0xf44]!=0 || ram[0xf0a+8*faction]!=0 || m[0x42c]!=ram[0xf07+8*faction] ||
            (m[0x300],m[0x304])!=(255,255) || m[0x664]>=237 || m[0x66e]>=237) return null;
        // 0C:BE01 starts the new day on the attacking side. CEDA / CF24 select
        // its commander for the report. D66E instead leaves the moving slot intact.
        if(m[0x504]!=128 || (m[0x50a]==0x50 ? m[0x509]>=20 : m[0x509]!=10)) return null;
        return DefenseReport.SiegeMessage(m,false);
    }

    public AssaultResult ResolveEnemyWithdrawal()
    {
        var old=Current;
        if(!old.EnemyCommanderRetreating) throw new InvalidOperationException("敌方主将尚未撤军。");
        var commander=old.Enemy.Units.Single(u=>u.Slot==old.EnemySlot);
        var backup=SaveSlot.Pack(session);
        var departure=old.Defending ? null : new TurnOrigin(session,backup);
        try
        {
            var m=RetreatStep(12,3);
            RequireRetreat(DefenseReport.EnemyCommanderReturned(m,session.Memory(0),old.Defending) &&
                m[0x52b]==commander.Officer && m[0x52c]==old.EnemyRetreatCity && m[0x506]==old.Day &&
                m[0x50e]==old.Defense.City && m[0x51e]<=10 && m[0x51f]<=10 &&
                (m[0x300],m[0x304])==(255,255),"敌方主将撤军战报");
            if(old.Defending)
            {
                session.Context=session.Context with {Scene=PlayScene.DefenseReport};
                var held=DefenseReport.Read(session);
                return new(held.Outcome,held.FriendlyLoss,held.EnemyLoss,held.FriendlyOfficersLost,held.EnemyOfficersLost);
            }
            var result=AssaultResult.Decode(m,DefenseOutcome.EnemyWithdrawal);
            flow.Advance(240,Pad.A);
            if(!TryGarrison(old.Defense.City,true)) FinishOffensiveBattle(departure!,old.Defense.City,old.Attack.Owner,true);
            return result;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public AssaultResult ResolveAttackSiege(byte[] rom)
    {
        var old=Current;
        if(old.Phase!=BattlePhase.SiegeResult || old.AttackResult is not {} outcome)
            throw new InvalidOperationException("当前没有待结算的出征战报。");
        bool won=outcome is DefenseOutcome.DefenderOutOfRice or DefenseOutcome.FortTaken;
        if(outcome==DefenseOutcome.FortTaken)
        {
            var terrain=new BattleTerrain(rom,old.Defense.City);
            int slot=session.Memory()[0x509];
            RequireRetreat(old.Attack.Units.Any(u=>u.Slot==slot && u.Placed &&
                terrain[u.X,u.Y]==TerrainKind.Fort),"攻方占寨");
        }
        var backup=SaveSlot.Pack(session);
        var departure=new TurnOrigin(session,backup);
        try
        {
            var report=RetreatStep(12,3);
            RequireRetreat(report[0x514]==(won?0:1),"攻城战报");
            var result=AssaultResult.Decode(report,outcome);
            if(won)
            {
                flow.Advance(240,Pad.A);
                if(!TryGarrison(old.Defense.City,true)) FinishOffensiveBattle(departure,old.Defense.City,old.Attack.Owner,true);
            }
            else
            {
                NextAttackerBatch(departure,rom,Regroup.Attackers(report,session.Memory(0)));
            }
            return result;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    byte[] NextAttackerBatch(TurnOrigin departure,byte[] rom,byte[] remaining)
    {
        var m=session.Memory();
        int city=m[0x50e], origin=m[0x52a], player=session.Context.Ruler;
        RequireRetreat(city<30 && origin<30 && m[0x514]==1 && Opening.RulerIndex((byte)(m[0x507]>>4))==player,"出征方撤离");
        flow.Advance(3,Pad.A);
        var dispatched=session.Memory(0);
        flow.Advance(237);
        if(remaining.Length==0)
        {
            FinishOffensiveBattle(departure,origin,player,false);
            return dispatched;
        }
        m=session.Memory();
        RequireRetreat((m[0x500],m[0x501],m[0x50b])==(13,1,0x11) &&
            m.AsSpan(0x42c,remaining.Length).SequenceEqual(remaining) && m[0x42c+remaining.Length]==255,"出征余部");
        var beforeChoice=session.Memory(0);
        if(!RetreatDestination.CanReceive(rom,City.ReadOpening(rom,beforeChoice),city,player))
        {
            int ruler=beforeChoice[0xf07+8*(m[0x507]>>4)];
            flow.Advance(240,Pad.A);
            RequireRetreat(Regroup.ReleasedAt(session.Memory(0),remaining,ruler,city),"退路满员后的出征军去向");
            FinishOffensiveBattle(departure,origin,player,false);
            return dispatched;
        }
        RetreatStep(13,2);
        session.Context=new(PlayScene.Regroup,player,city);
        var group=Regroup.Read(session);
        var cities=City.ReadOpening(rom,session.Memory(0));
        // BB84 scans neighbors of the contested city for the retreating faction.
        var routes=RetreatDestination.Neighbors(rom,cities,city,player);
        RequireRetreat(group.Attacking && group.Routes.SequenceEqual(routes) &&
            group.Officers.Select(o=>o.Id).SequenceEqual(remaining),"出征军退路");
        return dispatched;
    }

    void FinishOffensiveBattle(TurnOrigin departure,int city,int player,bool captured)
    {
        // Allow computer-controlled succession to finish without making any player choice.
        for(int i=0;i<24;i++)
        {
            var m=session.Memory();
            if(m[0x400]!=13) break;
            if(Succession.TryEnterExpedition(session,m)) return;
            flow.Advance(60);
        }
        var ram=session.Memory(0);
        if(!captured && ram[city*32]==7)
        {
            // A full sortie can return to a different city. Prefer the ruler's
            // current seat, then a surviving garrison, without moving any officer.
            byte faction=(byte)(session.Memory()[0x507]>>4);
            RequireRetreat(Opening.RulerIndex(faction)==player && ExpeditionOrder.OriginMatches(ram,city,faction),"出征原城");
            int seat=ram[0xf08+8*faction];
            city=seat<30 && ram[seat*32]==faction ? seat :
                Enumerable.Range(0,30).FirstOrDefault(i=>ram[32*i]==faction,-1);
            RequireRetreat(city>=0,"撤军后的本军城池");
        }
        RequireRetreat(Opening.RulerIndex(ram[city*32])==player && Calendar.ValidHeader(ram),
            captured?"占领城池":"出征军归属");
        session.Context=new(PlayScene.Map,player,city);
        if(Unification.TryEnter(session,flow)) return;
        if(!CityOrder.IsMap(session.Memory()) || !Calendar.Read(ram).CanIssue(player))
            departure.Continue(session);
    }
}
