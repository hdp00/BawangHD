using System.Buffers.Binary;

namespace BawangHD;

public enum BattlePhase { Arrival, Deployment, SelectUnit, Command, Movement, EndDay,
    Target, Contact, Formation, Orders, Withdrawal, Injury, Fallen, Duel,
    Tactics, TacticTarget, TacticReady, TacticRejected, TacticResult, Retreat, Incoming,
    EnemyTactic, EnemyTacticResult, EnemyRetreat, SiegeResult, RetreatChoice, ClashPause, Village, Inspection, Ambush, DayPromotion,
    DuelOffer, ClashTactics, ClashResult }

public sealed record BattleUnit(int Slot,byte Officer,int Troops,int X,int Y)
{
    public bool Placed => X!=255 && Y!=255;
}

public sealed record BattleArmy(int City,int Owner,int Gold,int Rice,int Troops,IReadOnlyList<BattleUnit> Units)
{
    // 09:CD43, for display before ending a day. The cartridge performs the deduction.
    public int DailyRice=>Troops*4/1000;
    // 09:CD78 checks for day 31 before charging either army. A zero balance
    // on the day change forces retreat even when consumption rounds to zero.
    public int? DaysUntilEmpty=>Rice==0 ? 1 : DailyRice==0 ? null : (Rice-1)/DailyRice+1;
}

/// <summary>Attack and Defense are the cartridge sides. Friendly and Enemy follow the human player.</summary>
public sealed record Battlefield(BattlePhase Phase,BattleArmy Attack,BattleArmy Defense,
    int Day,int Mobility,int CursorX,int CursorY,int ActiveSlot)
{
    public bool Defending { get; init; }
    public const int AttackCost=2;
    public bool CanAttack=>Phase==BattlePhase.Command && Mobility>=AttackCost;
    // 0C:A368–A3D1 compares the four cardinal directions and skips hardware row 15.
    public static bool Adjacent(int x,int y,BattleUnit target)=>target.Placed &&
        Math.Abs(x-target.X)+Math.Abs(BattleTerrain.Row(y)-BattleTerrain.Row(target.Y))==1;
    public bool CanEngage(int x,int y)
    {
        if(Phase is not (BattlePhase.Command or BattlePhase.Target) || Mobility<AttackCost) return false;
        var source=Friendly.Units.Single(u=>u.Slot==ActiveSlot);
        return Enemy.Units.Any(u=>u.X==x && u.Y==y && Adjacent(source.X,source.Y,u));
    }
    // 09:CD78. Forecast only. The defender can still act before the next day begins.
    public (int Attack,int Defense,DefenseOutcome? Result) NextRations
    {
        get
        {
            if(Day>=30) return (Attack.Rice,Defense.Rice,DefenseOutcome.TimeLimit);
            int attack=Attack.Rice-Attack.DailyRice;
            if(attack<=0) return (0,Defense.Rice,DefenseOutcome.AttackerOutOfRice);
            int defense=Defense.Rice-Defense.DailyRice;
            return defense<=0 ? (attack,0,DefenseOutcome.DefenderOutOfRice) : (attack,defense,null);
        }
    }
    public BattleArmy Friendly=>Defending ? Defense : Attack;
    public BattleArmy Enemy=>Defending ? Attack : Defense;
    public int EnemySlot { get; init; }=-1;
    public bool EnemyTurn { get; init; }
    // 0C:A354-A364 records the terrain of the unit being engaged.
    public TerrainKind? ClashGround { get; init; }
    public bool EnemyWithdrawing { get; init; }
    public int Formation { get; init; }=-1;
    public TacticState? Tactic { get; init; }
    public VillageVisit? Visit { get; init; }
    public BattleUnit? Inspected { get; init; }
    public AmbushReport? Ambush { get; init; }
    public DayPromotion? Promotion { get; init; }
    public bool AmbushAvailable { get; init; }
    public int HealthLoss { get; init; }
    public byte? FallenByTactic { get; init; }
    public TacticCommanderLoss? TacticLoss { get; init; }
    public IReadOnlyList<byte> UnitEffects { get; init; }=[];
    public bool ProcessesQimen { get; init; }
    public EnemyTacticResult? EnemyEffect { get; init; }
    public BattleUnit? EnemyTacticTarget { get; init; }
    public BattleUnit? IncomingTarget { get; init; }
    public int EnemyRetreatCity { get; init; }=-1;
    public bool EnemyCommanderRetreating=>Phase==BattlePhase.EnemyRetreat && EnemySlot==(Defending?10:0);
    public IReadOnlyList<RetreatDestination> RetreatChoices { get; init; }=[];
    public int RetreatIndex { get; init; }=-1;
    // Include officers already off the field in the dispatch pool (6F47/6F5B).
    public int Followers { get; init; }
    public int SeatsAfterCommander=>RetreatDestination.OpenSeats(RetreatChoices,1);
    public Duel? Duel { get; init; }
    public bool EnemySurrendered { get; init; }
    public DuelResult? CombatResult=>EnemySurrendered?new(false,DuelExit.Reserve):Duel?.Result;
    public DuelPrize? Prize { get; init; }
    public OfficerGrowth? Growth { get; init; }
    public bool CommanderDefeated=>!Defending && (TacticLoss?.Slot==0 || EnemySlot==0 &&
        (CombatResult is { FriendlyLost:false } ||
         Phase==BattlePhase.Fallen && Clash is {EnemyHealth:0,FriendlyHealth:>0}));
    public DefenseOutcome? AttackResult { get; init; }
    public bool AttackerDefeated=>Defending && (TacticLoss?.Slot==10 || EnemySlot==10 &&
        (CombatResult is { FriendlyLost:false } ||
         Phase==BattlePhase.Fallen && Clash is {EnemyHealth:0,FriendlyHealth:>0}));
    public bool FriendlyCommanderLost=>TacticLoss?.Slot==(Defending?0:10) || ActiveSlot==(Defending?0:10) &&
        (Phase==BattlePhase.Duel && Duel?.Result is {FriendlyLost:true} ||
         Phase==BattlePhase.Fallen && Clash is {FriendlyHealth:0,EnemyHealth:>0});
    public bool DefenderDuelLost=>Defending && Phase==BattlePhase.Duel && FriendlyCommanderLost;
    public bool AttackingCommanderLost=>!Defending && FriendlyCommanderLost;
    public Skirmish? Clash { get; init; }

    public static Battlefield Read(NesSession session)=>Decode(session.Context,session.Memory(),session.Memory(0),session.Frame,session.Rom);

    internal static Battlefield Decode(PlayContext context,byte[] m,byte[] ram,long frame=0,ReadOnlySpan<byte> rom=default)
    {
        static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException("无法核对战场状态。");
        }
        bool OnMap(int x,int y)=>x is >=0 and <BattleTerrain.Width &&
            (y is >=0 and <=19 and not 15 || y==20 && m[0x50e]==0);
        bool defending=context.Scene==PlayScene.Defense;
        Check((context.Scene==PlayScene.Battle || defending) && context.Valid && m.Length==2048 && ram.Length==8192);
        if(defending) Check(m[0x400]==9 && m[0x401]==5 && ram[0xf03]==m[0x507]>>4);
        if(defending && m[0x500]==10) Check(m[0x300]==255 && m[0x304]==255);
        // Deployment runs with the attacker side bit set even for a human defender.
        bool deploying=m[0x500]==10;
        if(deploying) Check(m[0x504]==0x80 && (!defending || m[0x50b]==2));
        bool responding=!deploying && m[0x504]==(defending ? 0x80 : 0);
        bool fighting=m[0x500]==3 && m[0x501]==3;
        var attackResult=!defending && (m[0x500],m[0x501])==(7,3) ? BattleController.AttackSiegeResult(m,ram) : null;
        bool siegeResult=attackResult!=null ||
            defending && responding && (m[0x500],m[0x501])==(7,3) && DefenseReport.SiegeResult(m,ram)!=null;
        bool ambush=(m[0x500],m[0x501])==(4,5);
        bool promotion=(m[0x500],m[0x501])==(7,6);
        Check(m[0x504] is 0 or 0x80 && (!responding || fighting || m[0x500]==8 || siegeResult || ambush || promotion));
        var phase=(m[0x500],m[0x501]) switch
        {
            (10,4)=>BattlePhase.Arrival,
            (10,6)=>BattlePhase.Deployment,
            (0,2)=>BattlePhase.SelectUnit,
            (1,1) when m[0x40d]==255=>BattlePhase.Inspection,
            (0,3) when (m[16],m[17],m[18])==(0x9b,0xa1,0)=>BattlePhase.Command,
            (4,1)=>BattlePhase.Movement,
            (4,5)=>BattlePhase.Ambush,
            (9,0 or 1 or 2 or 4 or 5 or 7 or 8 or 9)=>BattlePhase.Village,
            (3,1)=>BattlePhase.Target,
            (3,2)=>BattlePhase.Contact,
            (3,3) when m[0]==0 && m[1]==0 && (m[0x540],m[0x541])==(responding ? (7,2) : (6,1))
                && (m[16],m[17])==(0x5a,0xcf) && m[18]<4=>BattlePhase.Formation,
            (3,3) when (m[0],m[1],m[0x540],m[0x541])==(0xa3,0xac,3,2)=>BattlePhase.Orders,
            (3,3) when (m[0x540],m[0x541],m[0x300],m[0x304])==(10,1,255,255) &&
                m[0x57c]<2 && m[0x5ac]<=100 && m[0x5b7]<=100=>BattlePhase.ClashPause,
            (3,3) when Skirmish.IsDuelOffer(m)=>BattlePhase.DuelOffer,
            (3,3) when Skirmish.Menu(m,responding)=>BattlePhase.ClashTactics,
            (3,3) when Skirmish.ResultArt(m,responding)>=0=>BattlePhase.ClashResult,
            (3,3) when (m[0x540],m[0x541])==(5,2)=>BattlePhase.Duel,
            (3,3) when (m[0],m[1],m[0x540])==(0,0,4)=>m[0x541] switch
            {
                1 when m[0x5ac]==255 || m[0x5b7]==255 || Skirmish.Surrender(m,responding)=>BattlePhase.Fallen,
                // 0E:A32F checks the initiator first, then A366 checks the responder.
                3 when m[0x545]<2 && m[0x580+11*m[0x545]]==254 &&
                    m[0x515+2*m[0x545]]==1 && m[0x42c]==m[0x560+m[0x545]]=>BattlePhase.Withdrawal,
                4 when m[0x580]==254 || m[0x58b]==254=>BattlePhase.Injury,
                5 when Skirmish.FatalWithdrawal(m)=>BattlePhase.Fallen,
                _=>throw new InvalidDataException($"尚未识别交战结果。{frame} / {m[0x541]:X2} / {m[0x545]:X2} / {m[0x5ac]:X2} {m[0x5b7]:X2}")
            },
            (5,3) when (m[0],m[1],m[16],m[17])==(0xc4,0xab,0xa4,0xab)=>BattlePhase.Tactics,
            (5,4)=>BattlePhase.TacticTarget,
            (5,5)=>BattlePhase.TacticReady,
            (5,10)=>BattlePhase.TacticRejected,
            (5,8)=>BattlePhase.TacticResult,
            (6,2) when (m[16],m[17])==(0x6f,0xbb)=>BattlePhase.RetreatChoice,
            (6,3)=>BattlePhase.Retreat,
            (7,1)=>BattlePhase.EndDay,
            (7,3) when siegeResult=>BattlePhase.SiegeResult,
            (7,6)=>BattlePhase.DayPromotion,
            (8,6) when responding=>BattlePhase.Incoming,
            (8,9) when responding=>BattlePhase.EnemyTactic,
            (8,11 or 15) when responding=>BattlePhase.EnemyTacticResult,
            (8,14) when responding=>BattlePhase.EnemyRetreat,
            _=>throw new InvalidDataException($"尚未识别这一战场阶段。{frame} / {m[0]:X2}{m[1]:X2} / {m[0x500]:X2}{m[0x501]:X2} / {m[0x540]:X2}{m[0x541]:X2}")
        };
        byte? fallen=phase is BattlePhase.TacticResult or BattlePhase.EnemyTacticResult ?
            TacticState.FallenOfficer(m,ram) : null;
        if(phase==BattlePhase.EnemyTacticResult) Check(fallen.HasValue==(m[0x501]==15));
        var tacticLoss=phase is BattlePhase.TacticResult or BattlePhase.EnemyTacticResult ?
            TacticCommanderLoss.Read(m,ram,fallen,true) : null;
        bool tactics=m[0x500]==5;
        int Word(byte[] block,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(offset));
        var officers=new HashSet<byte>();
        BattleArmy Army(int side,int city,int faction)
        {
            int count=m[0x51e+side];
            Check(city<30 && faction<7 &&
                (side==1 && !defending ? ExpeditionOrder.OriginMatches(ram,city,faction) : ram[city*32]==faction) &&
                (count>=1 || tacticLoss?.Slot==side*10) && count<=(deploying?10:20));
            int troops=Word(m,0x51a+side*2);
            var units=new List<BattleUnit>(count);
            // 0D:C91E decrements the count on retreat. 0C:BC4A clears
            // just that slot, so a surviving officer can lie beyond count.
            // B336 flips allegiance in place. Slot numbers remain stable after a defection.
            for(int i=0;i<(deploying ? count : 20);i++)
            {
                int slot=(side*10+i)%20;
                byte id=m[0x664+slot];
                int x=m[0x600+slot], y=m[0x614+slot];
                if (id==255 && !deploying)
                {
                    Check((slot%10!=0 || tacticLoss?.Slot==slot) && x==255 && y==255 &&
                        m[0x628+slot]==255 && m[0x63c+slot]==255);
                    continue;
                }
                if(!deploying && m[0x628+slot]>>7!=side) continue;
                Check(id<240 && officers.Add(id) && ((x==255 && y==255) || OnMap(x,y)));
                Check((m[0x628+slot]>>7)==side);
                units.Add(new BattleUnit(slot,id,Word(ram,0x3c8+id*12),x,y));
            }
            Check(units.Count<=count);
            // 0x51a/0x51c may still include casualties after a clash.
            int present=units.Sum(u=>u.Troops);
            // A second duel can reuse the high byte of the defense total.
            bool reused=side==0 && m[0x519]==1 && m[0x51b]==0 && m[0x514]<240 && m[0x516]<240;
            if (phase is BattlePhase.Arrival or BattlePhase.Deployment) Check(present==troops);
            else Check(present<=troops || reused);
            return new BattleArmy(city,Opening.RulerIndex((byte)faction),Word(m,0x526+2*side),
                Word(m,0x522+2*side),present,units.AsReadOnly());
        }
        var attack=Army(1,m[0x52a],m[0x507]>>4);
        var defense=Army(0,m[0x50e],m[0x507]&15);
        var ours=defending ? defense : attack;
        var theirs=defending ? attack : defense;
        Check(ours.City==context.City && ours.Owner==context.Ruler && ours.Owner!=theirs.Owner);
        Check(theirs.Units.All(u=>u.Placed));
        bool contact=fighting || phase is BattlePhase.Contact or BattlePhase.TacticReady
            or BattlePhase.TacticRejected or BattlePhase.TacticResult;
        int slot=phase is BattlePhase.Arrival or BattlePhase.SelectUnit ? -1 : contact || tactics ? m[0x50a] : m[0x509];
        int enemy=contact ? m[0x509] : -1;
        int cx=Word(ram,0xf3f)/16, cy=Word(ram,0xf41)/16;
        // At 00/02, A0BB refreshes scratch space before D68A reads the real
        // cursor from 6F3F/6F41. Zero page can still describe the last AI move.
        if (!fighting && !ambush && !promotion && phase!=BattlePhase.Tactics && (m[0],m[1])!=(0x26,0xd3))
        {
            bool atCursor=(m[0],m[1],m[2],m[3])==(cy,0,cx,0);
            bool atUnit=m[1]==0 && m[3]==0 && m[0x50f]==0 &&
                ours.Units.Concat(theirs.Units).Any(u=>u.Placed && (u.X,u.Y)==(m[2],m[0]));
            Check(phase is BattlePhase.Movement or BattlePhase.Village or BattlePhase.SelectUnit or BattlePhase.Command or BattlePhase.Inspection &&
                BattleController.PromptReady(m) && (atCursor || atUnit));
        }
        BattleUnit? inspected=null;
        AmbushReport? report=null;
        DayPromotion? promoted=null;
        if(promotion)
        {
            promoted=DayPromotion.Read(m,ram,rom,defending,ours);
            slot=promoted.Unit.Slot;
            (cx,cy)=(promoted.Unit.X,promoted.Unit.Y);
        }
        else if(ambush)
        {
            report=AmbushReport.Read(m,ram,responding ? theirs : ours,responding ? ours : theirs);
            slot=responding ? report.Caster?.Slot ?? -1 : report.Target.Slot;
            enemy=responding ? report.Target.Slot : report.Caster?.Slot ?? -1;
            (cx,cy)=(report.Target.X,report.Target.Y);
        }
        else if(phase==BattlePhase.Inspection)
        {
            // A101 calls D68A without the allegiance check used for commands.
            inspected=ours.Units.Concat(theirs.Units).SingleOrDefault(u=>u.Slot==slot);
            Check(inspected is {Placed:true} && (cx,cy)==(inspected.X,inspected.Y) &&
                m[0x50a]==slot && m[0x410]==inspected.Officer && m[0x40c]==0 &&
                (m[0x300],m[0x304])==(255,255));
            slot=-1;
        }
        else if (phase is BattlePhase.Incoming or BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult or BattlePhase.EnemyRetreat)
        {
            // 050A still refers to the preceding exchange. 0C:BFDC uses 6F8D
            // for the defender and 6F8C for the initiator of a melee attack.
            slot=-1;
            enemy=fallen.HasValue ? ram[0xf8c] : m[0x509];
            Check(theirs.Units.Any(u=>u.Slot==enemy && u.X==cx && u.Y==cy));
            if(phase==BattlePhase.Incoming)
                Check(ram[0xf8c]==enemy && ours.Units.Any(u=>u.Slot==ram[0xf8d] && u.Placed));
            if(phase==BattlePhase.EnemyRetreat)
            {
                int destination=ram[0xf8d];
                Check(enemy==ram[0xf8c] && destination<30 && destination!=defense.City &&
                    m[0x300]==255 && m[0x304]==255 && m[0x42c]==theirs.Units.Single(u=>u.Slot==enemy).Officer);
                int owner=ram[destination*32];
                Check((owner==7 || Opening.RulerIndex((byte)owner)==theirs.Owner) &&
                    ram.AsSpan(destination*32+17,10).Contains((byte)255));
            }
        }
        else if (siegeResult) slot=-1; // 0509 and 050A now select a message, not a combatant.
        else if (responding) (slot,enemy)=(enemy,slot);
        bool self=tactics && contact && m[0x543]==11;
        bool recruited=phase==BattlePhase.TacticResult && m[0x543]==8 && m[0x544]==0;
        var targets=recruited || self ? ours : theirs;
        if (phase==BattlePhase.TacticResult)
            enemy=targets.Units.SingleOrDefault(u=>u.X==cx && u.Y==cy)?.Slot ?? -1;
        if (slot>=0)
        {
            var unit=ours.Units.SingleOrDefault(u=>u.Slot==slot);
            Check(unit is {Placed:true});
            if(fallen.HasValue) Check(enemy==-1);
            else if (contact)
            {
                var target=targets.Units.SingleOrDefault(u=>u.Slot==enemy);
                Check(target!=null && (cx,cy)==(target.X,target.Y));
                if(self) { Check(enemy==slot); enemy=-1; }
                if(recruited) Check(target!.Officer==m[0x42c]);
                if (fighting) Check(m[responding ? 0x561 : 0x560]==unit!.Officer &&
                    m[responding ? 0x560 : 0x561]==target!.Officer);
            }
            else if (phase==BattlePhase.Target) Check(m[0x50a]==slot);
            else if (!tactics && !ambush) Check((cx,cy)==(unit!.X,unit.Y));
        }
        if (phase==BattlePhase.Arrival)
        {
            Check(ours.Units.All(u=>!u.Placed));
            cx=cy=-1;
        }
        else
        {
            Check(OnMap(cx,cy));
            if (phase!=BattlePhase.Deployment) Check(ours.Units.All(u=>u.Placed));
            else Check(ours.Units.All(u=>u.Placed==(u.Slot<=slot)));
        }
        var choices=new List<RetreatDestination>();
        int selected=-1;
        if(phase is BattlePhase.RetreatChoice or BattlePhase.Retreat)
        {
            Check(slot is >=0 and <20 && m[0x50a]<8 && (m[0x300],m[0x304])==(255,255));
            for(int i=0;i<=m[0x50a];i++)
            {
                int city=m[0x42c+i];
                Check(city<30 && city!=defense.City && choices.All(c=>c.City!=city));
                int owner=ram[city*32],count=m[0x550+i];
                Check((owner==7 || owner==(defending ? m[0x507]&15 : m[0x507]>>4)) && count<=10 &&
                    ram.AsSpan(city*32+17,count).IndexOf((byte)255)<0 &&
                    (count==10 || ram[city*32+17+count]==255));
                choices.Add(new(city,count,owner==7));
            }
            selected=phase==BattlePhase.RetreatChoice ? m[18] : choices.FindIndex(r=>r.City==m[0x50b]);
            Check(selected>=0 && selected<choices.Count && (phase==BattlePhase.RetreatChoice || !choices[selected].Full));
        }
        return new Battlefield(phase,attack,defense,m[0x506],m[0x505],cx,cy,slot)
        {
            Defending=defending,
            Inspected=inspected,
            Ambush=report,
            Promotion=promoted,
            Visit=phase==BattlePhase.Village ? VillageVisit.Read(rom,m,ram,defense.City,cx,cy,ours) : null,
            AttackResult=attackResult,
            EnemySlot=enemy,
            RetreatChoices=choices.AsReadOnly(),
            RetreatIndex=selected,
            Followers=phase==BattlePhase.Retreat && slot==(defending?0:10) ?
                (defending?Regroup.Remaining(m,ram):Regroup.Attackers(m,ram)).Count(id=>id!=m[0x664+slot]) : 0,
            EnemyRetreatCity=phase==BattlePhase.EnemyRetreat ? ram[0xf8d] : -1,
            IncomingTarget=phase==BattlePhase.Incoming ? ours.Units.Single(u=>u.Slot==ram[0xf8d]) : null,
            EnemyTurn=responding,
            ClashGround=fighting ? (TerrainKind)m[0x544] : null,
            EnemyWithdrawing=phase is BattlePhase.Withdrawal or BattlePhase.Injury &&
                (m[0x580]==254)==responding,
            Formation=phase==BattlePhase.Formation ? m[18] : fighting ? m[responding ? 0x56d : 0x56c] : -1,
            Tactic=tactics ? TacticState.Read(m,phase,enemy,fallen.HasValue) : null,
            FallenByTactic=fallen,
            TacticLoss=tacticLoss,
            AmbushAvailable=m[defending?0x4d8:0x4dc]==255,
            UnitEffects=Array.AsReadOnly(m.AsSpan(0x650,20).ToArray()),
            ProcessesQimen=TacticStatus.ProcessesQimen(ram,attack.Units.Concat(defense.Units)),
            HealthLoss=phase is BattlePhase.TacticResult or BattlePhase.EnemyTacticResult && m[0x543] is 1 or 9 ? m[0x42f] : 0,
            EnemyEffect=phase==BattlePhase.EnemyTacticResult ? EnemyTacticResult.Read(m,ram[0xf8e]) : null,
            EnemyTacticTarget=phase==BattlePhase.EnemyTacticResult ?
                (m[0x543]==11 || m[0x543]==8 && m[0x544]==0 ? theirs : ours).Units
                    .SingleOrDefault(u=>u.Slot==ram[0xf8e]) : null,
            Duel=phase==BattlePhase.Duel ? Duel.Read(m,ram,responding) : null,
            EnemySurrendered=phase==BattlePhase.Fallen && Skirmish.Surrender(m,responding),
            Clash=fighting && phase is not (BattlePhase.Formation or BattlePhase.Duel) ? Skirmish.Read(m,phase,responding) : null
        };
    }
}
