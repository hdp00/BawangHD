namespace BawangHD;

public sealed record RetreatResult(bool Ended, City Home, City Target, int Orders)
{
    public AssaultResult? Report { get; init; }
}
public sealed record DefeatResult(City Home,City Target,int FriendlyLoss,int EnemyLoss)
{
    public int FriendlyOfficersLost { get; init; }
    public int EnemyOfficersLost { get; init; }
    public DuelPrize? Prize { get; init; }
}
public sealed record RetreatDestination(int City,int Officers,bool Neutral)
{
    public bool Full=>Officers==10;

    public static int OpenSeats(IEnumerable<RetreatDestination> routes,int arriving=0)=>
        Math.Max(0,routes.Sum(r=>10-r.Officers)-arriving);

    // CD83 and CD8C-CD9C converge if no friendly or vacant neighbor has a free seat.
    internal static bool CanReceive(ReadOnlySpan<byte> rom,City[] cities,int city,int owner)=>
        OpenSeats(Neighbors(rom,cities,city,owner))>0;

    // 0C:BB84 lists friendly and neutral neighbors in cartridge order, even if full.
    public static IReadOnlyList<RetreatDestination> Neighbors(ReadOnlySpan<byte> rom,City[] cities,int city,int? retreatingOwner=null)
    {
        var result=new List<RetreatDestination>();
        foreach(byte id in rom.Slice(0x21d82+8*city,8))
        {
            if(id==255) break;
            var candidate=cities[id];
            if(candidate.Owner==-1 || candidate.Owner==(retreatingOwner??cities[city].Owner))
                result.Add(new(id,candidate.Officers,candidate.Owner==-1));
        }
        return result.AsReadOnly();
    }
}

public sealed partial class BattleController
{
    static void RequireRetreat(bool ok,string step)
    {
        if (!ok) throw new InvalidOperationException($"无法核对{step}，已撤回本次操作。");
    }

    byte[] RetreatStep(int phase,int step,int frames=240)
    {
        flow.Advance(frames,Pad.A);
        var m=session.Memory();
        RequireRetreat(m[0x500]==phase && m[0x501]==step,$"撤退流程 {phase:X2} {step:X2}");
        return m;
    }

    void RetreatMenu()
    {
        flow.Advance(30,Pad.Up);
        var m=session.Memory();
        RequireRetreat((m[16],m[17],m[18])==(0x9b,0xa1,4),"撤退入口");
        RetreatStep(6,1,120);
    }

    public Battlefield OpenRetreatRoutes(byte[] rom)
    {
        var field=Current;
        if(field.Phase!=BattlePhase.Command) throw new InvalidOperationException("请先选择部队。");
        var choices=RetreatDestination.Neighbors(rom,City.ReadOpening(rom,session.Memory(0)),field.Defense.City,field.Friendly.Owner);
        if(choices.Count==0) throw new InvalidOperationException("周边没有可撤往的本军城池或空城。");
        if(RetreatDestination.OpenSeats(choices)==0) throw new InvalidOperationException("相邻城池驻将已满，无法撤退。");
        if(!field.Defending && choices.Count==1 && !choices[0].Full)
            return Transition(BattlePhase.Command,Pad.A,240,(old,next)=>
                next is {Phase:BattlePhase.Retreat,RetreatIndex:0} && old.ActiveSlot==next.ActiveSlot &&
                next.RetreatChoices.SequenceEqual(choices) && Unspent(old,next),()=>
            {
                RetreatMenu();
                var m=RetreatStep(6,2);
                RequireRetreat((m[16],m[17],m[18],m[0x50a],m[0x42c])==(0x6f,0xbb,0,0,choices[0].City),"唯一退路");
            });
        return Transition(BattlePhase.Command,Pad.A,240,(old,next)=>
            next is {Phase:BattlePhase.RetreatChoice,RetreatIndex:0} && old.ActiveSlot==next.ActiveSlot &&
            next.RetreatChoices.SequenceEqual(choices) && Unspent(old,next),RetreatMenu);
    }

    public Battlefield PointRetreat(int index)
    {
        var field=Current;
        if(field.Phase!=BattlePhase.RetreatChoice || index<0 || index>=field.RetreatChoices.Count)
            throw new InvalidOperationException("请选择可撤往的城池。");
        var backup=SaveSlot.Pack(session);
        try
        {
            for(int step=0;step<6;step++)
            {
                int from=field.RetreatIndex;
                if(from==index) return field;
                var key=(from&1)!=0 && (index&1)==0 ? Pad.Left :
                    from/2!=index/2 ? from<index ? Pad.Down : Pad.Up : Pad.Right;
                field=Transition(BattlePhase.RetreatChoice,key,30,(old,next)=>
                    next.Phase==old.Phase && next.RetreatIndex!=from && next.ActiveSlot==old.ActiveSlot &&
                    next.RetreatChoices.SequenceEqual(old.RetreatChoices) && Unspent(old,next));
            }
            throw new InvalidOperationException("无法选中目的地。");
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield ReviewRetreat()
    {
        var field=Current;
        if(field.Phase!=BattlePhase.RetreatChoice) throw new InvalidOperationException("没有待确认的退路。");
        if(field.RetreatChoices[field.RetreatIndex].Full) throw new InvalidOperationException("驻将已满，请另选城池。");
        return Transition(BattlePhase.RetreatChoice,Pad.A,240,(old,next)=>
            next.Phase==BattlePhase.Retreat && next.ActiveSlot==old.ActiveSlot && next.RetreatIndex==old.RetreatIndex &&
            next.RetreatChoices.SequenceEqual(old.RetreatChoices) && Unspent(old,next));
    }

    public Battlefield ReviewRetreat(int index)
    {
        var backup=SaveSlot.Pack(session);
        try
        {
            PointRetreat(index);
            return ReviewRetreat();
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public City WithdrawDefender(byte[] rom)
    {
        var field=Current;
        if(field is not {Defending:true,Phase:BattlePhase.Retreat,ActiveSlot:>0})
            throw new InvalidOperationException("请先选择撤离的守军和目的地。");
        var initial=session.Memory(0);
        var cities=City.ReadOpening(rom,initial);
        var guard=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        var target=cities[field.RetreatChoices[field.RetreatIndex].City];
        RequireRetreat(field.RetreatChoices.SequenceEqual(RetreatDestination.Neighbors(rom,cities,field.Defense.City)),
            "守军退路");
        var backup=SaveSlot.Pack(session);
        try
        {
            var m=RetreatStep(6,4);
            RequireRetreat(m[0x509]==guard.Slot && m[0x50b]==target.Id,"撤离部队与目的地");
            RetreatStep(0,2);
            var next=Current;
            var ram=session.Memory(0);
            var after=City.ReadOpening(rom,ram)[target.Id];
            var prior=DomesticOrder.Officers(initial,target.Id).Select(o=>o.Id).Append(guard.Officer);
            RequireRetreat(after==target with {Owner=field.Friendly.Owner,Officers=target.Officers+1,
                Soldiers=target.Soldiers+guard.Troops} &&
                prior.SequenceEqual(DomesticOrder.Officers(ram,target.Id).Select(o=>o.Id)) &&
                initial.AsSpan(0x3c8+guard.Officer*12,2).SequenceEqual(ram.AsSpan(0x3c8+guard.Officer*12,2)),
                "撤离后的驻军和物资");
            RequireRetreat(next.Phase==BattlePhase.SelectUnit && next.Day==field.Day && next.Mobility==field.Mobility &&
                Calendar.Read(ram)==Calendar.Read(initial) && field.Enemy.Units.SequenceEqual(next.Enemy.Units) &&
                field.Friendly.Units.Where(u=>u!=guard).SequenceEqual(next.Friendly.Units) &&
                next.Enemy.Gold==field.Enemy.Gold && next.Enemy.Rice==field.Enemy.Rice &&
                next.Friendly.Gold==field.Friendly.Gold && next.Friendly.Rice==field.Friendly.Rice,"撤离后的战场");
            return after;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield CancelRetreat()=>Transition(Current.Phase==BattlePhase.RetreatChoice ?
        BattlePhase.RetreatChoice : BattlePhase.Retreat,Pad.B,240,
        (old,next)=>next.Phase==BattlePhase.SelectUnit && Unspent(old,next));

    public RetreatResult ConfirmRetreat(byte[] rom)
    {
        var field=Current;
        if (field.Phase!=BattlePhase.Retreat || field.Defending) throw new InvalidOperationException("请先选择出征军撤退。");
        bool commander=field.ActiveSlot==10;
        var army=field.Attack;
        var enemy=field.Defense;
        var initial=session.Memory(0);
        var cities=City.ReadOpening(rom,initial);
        var destination=cities[field.RetreatChoices[field.RetreatIndex].City];
        var unit=army.Units.Single(u=>u.Slot==field.ActiveSlot);
        RequireRetreat(field.RetreatChoices.SequenceEqual(RetreatDestination.Neighbors(rom,cities,enemy.City,army.Owner)),
            "出征军退路");
        var backup=SaveSlot.Pack(session);
        var departure=commander ? new TurnOrigin(session,backup) : null;
        try
        {
            var m=RetreatStep(6,4);
            RequireRetreat(m[0x509]==unit.Slot && m[0x50b]==destination.Id,"撤退武将和目的地");
            AssaultResult? report=null;
            if (commander)
            {
                m=RetreatStep(12,3);
                RequireRetreat(m[0x514]==1 && m[0x52b]==unit.Officer && m[0x52c]==destination.Id,"主将撤离");
                report=AssaultResult.Decode(m,DefenseOutcome.Withdrawal);
            }
            else
            {
                RetreatStep(0,2);
                var after=Current;
                RequireRetreat(after.Phase==BattlePhase.SelectUnit && after.Day==field.Day &&
                    after.Attack.City==army.City && after.Defense.City==enemy.City &&
                    after.Attack.Gold==army.Gold && after.Attack.Rice==army.Rice &&
                    after.Defense.Gold==enemy.Gold && after.Defense.Rice==enemy.Rice &&
                    after.Mobility==field.Mobility && after.Defense.Units.SequenceEqual(enemy.Units) &&
                    after.Attack.Units.SequenceEqual(army.Units.Where(u=>u!=unit)),"留在战场的部队");
            }
            // The commander arrives before the report. The remaining officers and
            // baggage are settled separately, possibly in different cities.
            var landed=session.Memory(0);
            var arrived=City.ReadOpening(rom,landed)[destination.Id];
            var expected=DomesticOrder.Officers(initial,destination.Id).Select(o=>o.Id).Append(unit.Officer);
            RequireRetreat(Calendar.Read(initial)==Calendar.Read(landed) &&
                arrived.Owner==army.Owner && arrived.Soldiers==destination.Soldiers+unit.Troops &&
                expected.Order().SequenceEqual(DomesticOrder.Officers(landed,destination.Id).Select(o=>o.Id).Order()),
                "撤入城池的驻将与兵力");
            if(commander) NextAttackerBatch(departure!,rom,Regroup.Attackers(m,landed));
            var ram=session.Memory(0);
            var result=City.ReadOpening(rom,ram);
            return new(commander,result[destination.Id],result[enemy.City],Calendar.Read(ram).Orders){Report=report};
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public DefeatResult ResolveDefeat(byte[] rom)
    {
        var field=Current;
        if (!field.AttackingCommanderLost)
            throw new InvalidOperationException("未确认主将落败。");
        var backup=SaveSlot.Pack(session);
        var departure=new TurnOrigin(session,backup);
        try
        {
            WaitForDefeat(field);
            flow.Advance(240,Pad.A);
            var prize=AcknowledgePrize(field);
            AcknowledgeGrowth(field);
            var m=session.Memory();
            byte commander=field.TacticLoss?.Officer ?? field.Attack.Units.Single(u=>u.Slot==10).Officer;
            RequireRetreat((m[0x500],m[0x501],m[0x514])==(7,3,1) &&
                (field.TacticLoss is {} loss ? DuelResult.MatchesSlot(loss.Exit,10,commander,true,m,session.Memory(0)) :
                    field.Duel?.Result?.Confirm(field,m,session.Memory(0)) ??
                    (m[0x66e]==255 && Regroup.FallenRecord(session.Memory(0),commander))),"主将损失");
            m=RetreatStep(12,3);
            var report=AssaultResult.Decode(m,DefenseOutcome.AttackerCommanderLost);
            RequireRetreat(m[0x514]==1 && (report.FriendlyOfficersLost>0 ||
                (field.TacticLoss?.Exit ?? field.Duel?.Result?.Exit) is DuelExit.Reserve or DuelExit.ChangeSides),"双方损将");
            NextAttackerBatch(departure,rom,Regroup.Attackers(m,session.Memory(0)));
            var cities=City.ReadOpening(rom,session.Memory(0));
            return new(cities[field.Attack.City],cities[field.Defense.City],report.FriendlyLost,report.EnemyLost)
                {FriendlyOfficersLost=report.FriendlyOfficersLost,EnemyOfficersLost=report.EnemyOfficersLost,Prize=prize};
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }
}
