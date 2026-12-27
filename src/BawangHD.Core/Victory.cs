using System.Buffers.Binary;

namespace BawangHD;

public sealed record VictoryResult(City Captured,int FriendlyLoss,int EnemyLoss,int Orders)
{
    public int FriendlyOfficersLost { get; init; }
    public int EnemyOfficersLost { get; init; }
    public DuelPrize? Prize { get; init; }
    public OfficerGrowth? Growth { get; init; }
    public bool PendingGarrison { get; init; }
}

public sealed partial class BattleController
{
    // 09:C07A adds each stock separately. C0A5 clamps at 0x270F.
    internal static int CapturedStock(int attacking,int defending)=>Math.Min(9999,attacking+defending);

    static void RequireVictory(bool ok,string step)
    {
        if (!ok) throw new InvalidOperationException($"尚未核对{step}，已恢复胜负确认前的进度。");
    }

    public VictoryResult ClaimVictory(byte[] rom)
    {
        var field=Current;
        if (!field.CommanderDefeated) throw new InvalidOperationException("尚未击败敌方主将。");
        var attacking=field.Attack;
        var defending=field.Defense;
        byte commander=field.TacticLoss?.Officer ?? defending.Units.Single(u=>u.Slot==0).Officer;
        var before=session.Memory(0);
        var totals=session.Memory();
        var backup=SaveSlot.Pack(session);
        var departure=new TurnOrigin(session,backup);
        static int Word(byte[] data,int at)=>BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
        try
        {
            WaitForDefeat(field);
            flow.Advance(field.Phase==BattlePhase.Duel?480:240,Pad.A);
            var prize=AcknowledgePrize(field);
            var growth=AcknowledgeGrowth(field);
            var m=session.Memory();
            RequireVictory((m[0x500],m[0x501],m[0x514])==(7,3,0) &&
                (field.TacticLoss is {} loss ? DuelResult.MatchesSlot(loss.Exit,0,commander,false,m,session.Memory(0)) :
                    field.CombatResult?.Confirm(field,m,session.Memory(0)) ?? m[0x664]==255),"占城提示");
            var winners=Regroup.Attackers(m,session.Memory(0));
            bool transferred=(field.TacticLoss?.Exit ?? field.CombatResult?.Exit) is DuelExit.Reserve or DuelExit.ChangeSides;
            RequireVictory(winners.Distinct().Count()==winners.Length && winners.All(id=>id<237) &&
                attacking.Units.All(u=>winners.Contains(u.Officer)) &&
                winners.Contains(commander)==transferred,"占城武将");
            flow.Advance(240,Pad.A);
            m=session.Memory();
            var report=AssaultResult.Decode(m,DefenseOutcome.CommanderLost);
            RequireVictory(transferred || report.EnemyOfficersLost>0,"战报和损将");
            VictoryResult Result(City city,int orders,bool pending=false)=>new(city,report.FriendlyLost,report.EnemyLost,orders)
            {
                FriendlyOfficersLost=report.FriendlyOfficersLost,EnemyOfficersLost=report.EnemyOfficersLost,
                Prize=prize,Growth=growth,PendingGarrison=pending
            };
            flow.Advance(240,Pad.A);
            if(TryGarrison(defending.City,true,winners))
                return Result(City.ReadOpening(rom,session.Memory(0))[defending.City],before[0xf05],true);
            m=session.Memory();
            RequireVictory((m[0x500],m[0x501])==(15,3),"战役结束");
            // Allow the cartridge to finish the succession announcement without a city command.
            if ((m[0],m[1])==(0x39,0x37)) flow.Advance(480);
            FinishOffensiveBattle(departure,defending.City,attacking.Owner,true);

            var ram=session.Memory(0);
            var cities=City.ReadOpening(rom,ram);
            var captured=cities[defending.City];
            var now=Calendar.Read(ram);
            var result=Result(captured,now.Orders);
            if(!Calendar.Read(before).CanIssue(attacking.Owner) || session.Context.Scene is PlayScene.Unified or PlayScene.Succession) return result;
            RequireVictory(now.Active==attacking.Owner && now==Calendar.Read(before) &&
                captured.Owner==attacking.Owner && ExpeditionOrder.OriginMatches(ram,attacking.City,ram[defending.City*32]) &&
                before.AsSpan(attacking.City*32,32).SequenceEqual(ram.AsSpan(attacking.City*32,32)),
                "城池和命令书");
            RequireVictory(captured.Gold==CapturedStock(attacking.Gold,defending.Gold) &&
                captured.Rice==CapturedStock(attacking.Rice,defending.Rice),"缴获辎重");
            var stationed=DomesticOrder.Officers(ram,captured.Id);
            RequireVictory(stationed.Select(o=>o.Id).Order().SequenceEqual(winners.Order()) &&
                (winners.Length==attacking.Units.Count ? captured.Soldiers+report.FriendlyLost==Word(totals,0x51c) :
                    captured.Soldiers==stationed.Sum(o=>o.Troops)),"占城兵力");
            var survivors=defending.Units.Where(u=>u.Slot!=0).Select(u=>u.Officer).ToHashSet();
            var remaining=cities.Where(c=>c.Owner==defending.Owner)
                .SelectMany(c=>DomesticOrder.Officers(ram,c.Id)).ToArray();
            var moved=remaining.Where(o=>survivors.Contains(o.Id)).ToArray();
            var released=survivors.Except(moved.Select(o=>o.Id));
            RequireVictory(!remaining.Any(o=>o.Id==commander) &&
                released.All(id=>(ram[0x3cb+12*id]&3) is 0 or 3) &&
                (transferred || moved.Length!=survivors.Count || moved.Sum(o=>o.Troops)+report.EnemyLost==Word(totals,0x51a)),"守军撤离");
            return result;
        }
        catch
        {
            SaveSlot.Load(session,backup);
            throw;
        }
    }
}
