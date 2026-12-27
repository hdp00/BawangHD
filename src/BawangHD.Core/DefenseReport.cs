using System.Buffers.Binary;

namespace BawangHD;

public enum DefenseOutcome { CommanderLost, TimeLimit, FortTaken, Withdrawal, AttackerOutOfRice, DefenderOutOfRice,
    AttackerCommanderLost, EnemyWithdrawal }

// 0E:A2BF preserves initiator order. 0F:ADAA puts a responding player first
// in a duel. DD82/DD9E later overwrite 0514 with a side, leaving 0516 intact.
internal readonly record struct DefensePair(byte Defender,byte Attacker,int PlayerIndex,DuelExit DefenseExit,DuelExit AttackExit)
{
    internal static DefensePair? Read(byte[] m)
    {
        int player=(m[0x562],m[0x563]) switch { (0,3)=>0,(3,0)=>1,_=>-1 };
        if(player<0) return null;
        byte defender=m[0x560+player],attacker=m[0x561-player];
        if(defender>=237 || attacker>=237 || defender==attacker ||
            m[0x516]!=defender && m[0x516]!=attacker) return null;
        int second=m[0x516]==defender ? 1 : 0;
        return new(defender,attacker,player,(DuelExit)(m[0x515+2*second]&7),(DuelExit)(m[0x517-2*second]&7));
    }
}

public sealed record OfficerGrowth(byte Officer,int PreviousPower,int Power)
{
    // 09:D390 indexes suffixes of a shared list. The cartridge queues 4B only on a match.
    internal static bool ExtraNotice(ReadOnlySpan<byte> rom,int grade,byte officer)
    {
        int start=grade switch {3=>0,4=>11,5=>17,6=>20,_=>21};
        return rom.Slice(16+9*8192+0x13d8+start,21-start).Contains(officer);
    }

    // 0D:C6BC waits for DF27 before accepting A. Text length varies in the translation.
    internal static byte[] WaitForPrompt(byte[] m,Func<byte[]> idle)
    {
        var expected=(m[0x500],m[0x501],m[0x42c]);
        for(int i=0;i<360 && !BattleController.PromptReady(m);i++)
        {
            m=idle();
            if((m[0x500],m[0x501],m[0x42c])!=expected)
                throw new InvalidDataException("等待成长提示时交战状态发生变化。");
        }
        if(!BattleController.PromptReady(m)) throw new InvalidDataException("成长提示尚未就绪。");
        return m;
    }

    internal static OfficerGrowth ReadPrompt(byte[] m,byte[] ram,ReadOnlySpan<byte> rom)
    {
        byte id=m[0x42c];
        int slot=(m[0x500],m[0x501]) switch
        {
            (5,9) or (4,6)=>m[0x50a],
            (7,6)=>m[0x52f],
            _=>-1
        };
        int index=slot>=0 || m[0x560]==id ? 0 : 1;
        int at=0x3c0+12*id;
        if((m[0x300],m[0x304])!=(255,255) || id>=237 ||
            (slot>=0 ? slot>=20 || m[0x664+slot]!=id :
                (m[0x500],m[0x501])!=(11,3) || m[0x470] is not (1 or 2) ||
                m[0x514+2*(m[0x470]-1)]!=id || m[0x560+index]!=id) ||
            (m[0x52c+index]&15)!=0 || (ram[at+11]&0xf0)<=m[0x52c+index] ||
            ram[at+1]-m[0x52e+index]!=m[0x42f] ||
            !(m[0x42d]==255 || m[0x42d]==0 && ExtraNotice(rom,ram[at+11]>>4,id)) ||
            slot<0 && !Enumerable.Range(0,20).Any(i=>m[0x664+i]==id && ram[0xfa1+i]==255))
            throw new InvalidDataException("无法核对战后成长提示。");
        return new(id,m[0x52e+index],ram[at+1]);
    }

    // 0C:A433 preserves the initial values until the report. 0D:C71C compares
    // the upper nibble before presenting the change in power at 042F.
    internal static OfficerGrowth? Read(byte[] m,byte[] ram)
    {
        var pair=DefensePair.Read(m) ?? throw new InvalidDataException("无法核对守城武将。");
        byte id=pair.Defender;
        int index=pair.PlayerIndex;
        int at=0x3c0+12*id;
        int grade=m[0x52c+index];
        if((ram[at+11]&0xf0)==grade) return null;
        int before=m[0x52e+index], after=ram[at+1];
        if((grade&15)!=0 || grade>(ram[at+11]&0xf0) || after<before ||
            m[0x42d]!=255 || after-before!=m[0x42f] ||
            !Enumerable.Range(0,20).Any(i=>m[0x664+i]==id && m[0x628+i]<128 && ram[0xfa1+i]==255))
            throw new InvalidDataException("无法核对守军武将成长。");
        return new(id,before,after);
    }
}

/// <summary>The cartridge reports cumulative losses for both sides.</summary>
public sealed record DefenseReport(int City,int Day,int Attacker,int FriendlyLoss,int EnemyLoss,
    int FriendlyOfficersLost,int EnemyOfficersLost,bool Eliminated,DefenseOutcome Outcome)
{
    public bool Held=>Outcome is DefenseOutcome.TimeLimit or DefenseOutcome.AttackerOutOfRice or
        DefenseOutcome.AttackerCommanderLost or DefenseOutcome.EnemyWithdrawal;
    public int Destination { get; init; }=-1;
    public int Commander { get; init; }=-1;
    public OfficerGrowth? Growth { get; init; }
    public DuelPrize? Prize { get; init; }
    public int RemainingOfficers { get; init; }
    public int SurvivingCity { get; init; }=-1;
    public bool RulerTrapped { get; init; }
    public bool NeedsRegroup=>Outcome==DefenseOutcome.Withdrawal || RemainingOfficers>0 ||
        Outcome==DefenseOutcome.CommanderLost && Commander>=0;

    internal static DefenseOutcome? SiegeResult(byte[] m,byte[] ram)
    {
        int faction=m[0x507]&15;
        if((m[0x504],m[0x509],m[0x50f])!=(128,0,3) || m[0x664]>=237 || m[0x66e]>=237 ||
            m[0x52a]>=30 || ram[m[0x52a]*32]!=m[0x507]>>4 || faction>=7 ||
            ram[0xf44]!=ram[0xf0a+8*faction] || ram[0xf44]==3 ||
            m[0x42c]!=ram[0xf07+8*faction] || m[0x300]!=255 || m[0x304]!=255) return null;
        return SiegeMessage(m,true);
    }

    internal static DefenseOutcome? SiegeMessage(byte[] m,bool defending)
    {
        // 09:CD7D checks the date, then attacker rice, then defender rice.
        // CEAB, CF06 and D66E choose different text for the same outcome on each side.
        int loser=m[0x514],day=m[0x506],message=m[0x50a];
        if(loser>1 || day is <1 or >31 || m[0x52b]!=m[0x664+10*loser]) return null;
        if(day==31)
            return loser==1 && message==(defending?0xb5:0xbe) ? DefenseOutcome.TimeLimit : null;
        if(loser==0 && message==(defending?0x51:0x50)) return DefenseOutcome.FortTaken;
        bool attackerEmpty=m[0x524]==0 && m[0x525]==0;
        return loser switch
        {
            1 when attackerEmpty && message==(defending?0xb5:0xbf)=>DefenseOutcome.AttackerOutOfRice,
            0 when !attackerEmpty && m[0x522]==0 && m[0x523]==0 && message==(defending?0xbf:0xb5)
                =>DefenseOutcome.DefenderOutOfRice,
            _=>null
        };
    }

    // 0D:DD90 checks the commander. DE82 examines all 20 flags, including
    // holes left by a previous withdrawal, before selecting a message.
    internal static bool AttackerFell(byte[] m,byte[] ram)
    {
        int faction=m[0x507]&15, enemy=m[0x507]>>4;
        if(DefensePair.Read(m) is not {} pair || faction>=7 || enemy>=7 || m[0x52a]>=30 || ram[m[0x52a]*32]!=enemy ||
            (m[0x504],m[0x514],m[0x52b])!=(128*pair.PlayerIndex,1,255) || m[0x506] is <1 or >30 ||
            m[0x664]>=237 || m[0x628]>=128 ||
            ram[0xf44]!=ram[0xf0a+8*faction] || ram[0xf44]==3) return false;
        var exit=pair.AttackExit;
        if(exit is DuelExit.Reserve or DuelExit.ChangeSides)
        {
            if(!DuelResult.MatchesSlot(exit,10,pair.Attacker,true,m,ram)) return false;
        }
        else if(exit!=DuelExit.Fallen || m[0x51f]==0 || m[0x66e]!=255 || m[0x632]!=255) return false;
        if(Enumerable.Range(0,20).Any(i=>m[0x628+i] is >=128 and <255))
            return (m[0x509],m[0x50a])==(0,0x53) && m[0x42c]==ram[0xf07+8*faction] &&
                Enumerable.Range(0,20).Any(i=>i!=10 && m[0x628+i] is >=128 and <255 && m[0x664+i]<237);
        // DE6D passes 55 directly to F293. 0509 and 050A still hold the
        // two combat slots, and 042C now refers to the attacking ruler.
        int slot=m[0x50a-pair.PlayerIndex];
        return m[0x509+pair.PlayerIndex]==10 && slot<20 && m[0x628+slot]<128 && m[0x664+slot]==pair.Defender &&
            m[0x42c]==ram[0xf07+8*enemy];
    }

    // BC39 records the withdrawing commander and destination. DD72 skips the
    // fallen commander dialog and goes straight to the loss report in this case.
    internal static bool EnemyCommanderReturned(byte[] m,byte[] ram,bool defending)
    {
        int side=defending?1:0, slot=side*10, city=m[0x52c], id=m[0x52b];
        int faction=(m[0x507]>>(4*side))&15;
        return (m[0x500],m[0x501],m[0x514])==(12,3,side) && m[0x504]==128*side &&
            m[0x509]==slot && m[0x50b]==city && m[0x664+slot]==255 && m[0x628+slot]==255 &&
            m[0x664+10-slot]<237 && faction<7 && city<30 && city!=m[0x50e] && id<237 &&
            (ram[city*32]&7)==faction && ram.AsSpan(city*32+17,10).Contains((byte)id);
    }

    public static DefenseReport Read(NesSession session)=>Decode(session.Context,session.Memory(),session.Memory(0),session.Rom);

    internal static DefenseReport Decode(PlayContext context,byte[] m,byte[] ram,ReadOnlySpan<byte> rom)
    {
        int city=context.City, faction=m[0x507]&15, enemy=m[0x507]>>4;
        bool ended=(m[0x400],m[0x401],m[0x402])==(13,6,1);
        bool report=(m[0x400],m[0x401],m[0x500],m[0x501])==(9,5,12,3);
        if(context.Scene!=PlayScene.DefenseReport || !context.Valid || !CityReport.ValidDate(ram) ||
           faction>=7 || enemy>=7 || faction==enemy || Opening.RulerIndex((byte)faction)!=context.Ruler ||
           enemy!=ram[0xf03] || m[0x50e]!=city || m[0x506]==0 || m[0x51e]>10 || m[0x51f]>10 ||
           (m[0x300],m[0x304])!=(255,255) || ram[32*city]!=(ended ? enemy : faction))
            throw new InvalidDataException("无法核对守城战报。");
        if(report && EnemyCommanderReturned(m,ram,true))
            return new(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
                m[0x51e],m[0x51f],false,DefenseOutcome.EnemyWithdrawal){Commander=m[0x52b],Destination=m[0x52c]};
        DefenseOutcome? outcome=report ? SiegeResult(m,ram) : null;
        var tactic=report ? TacticCommanderLoss.Report(m,ram) : null;
        if(tactic is {Slot:10} && m[0x664]<237 && m[0x628]<128 && m[0x52a]<30 &&
            ram[m[0x52a]*32]==enemy && (tactic.Exit==DuelExit.ChangeSides || m[0x51f]>0))
            return new(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
                m[0x51e],m[0x51f],false,DefenseOutcome.AttackerCommanderLost){Commander=tactic.Officer};
        if(report && AttackerFell(m,ram)) outcome=DefenseOutcome.AttackerCommanderLost;
        int commanderHome=report ? Regroup.LostCommanderHome(m,ram,city,faction) : -1;
        if(commanderHome>=0 && m[0x66e]<237)
            return new(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
                m[0x51e],m[0x51f],false,DefenseOutcome.CommanderLost)
                {Commander=tactic?.Officer ?? DefensePair.Read(m)!.Value.Defender,Destination=commanderHome,
                    RemainingOfficers=Regroup.Remaining(m,ram).Length};
        if(report && Regroup.RulerFell(m,ram,faction) && m[0x51e]>0 && m[0x66e]<237)
        {
            int count=Regroup.Remaining(m,ram).Length;
            bool available=count>0 && RetreatDestination.CanReceive(rom,BawangHD.City.ReadOpening(rom,ram),city,context.Ruler);
            if(available || Enumerable.Range(0,30).Any(i=>i!=city && ram[32*i]==faction && ram[32*i+17]<237))
                return new(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
                    m[0x51e],m[0x51f],false,DefenseOutcome.CommanderLost)
                    {Commander=ram[0xf07+8*faction],RemainingOfficers=count};
        }
        if(report && Regroup.CommanderReturned(m,ram,city,faction) && m[0x50b]==m[0x52c] && m[0x509]==0)
            outcome=DefenseOutcome.Withdrawal;
        bool evacuation=outcome is DefenseOutcome.FortTaken or DefenseOutcome.DefenderOutOfRice &&
            Regroup.CommanderWaiting(m,ram,faction) &&
            RetreatDestination.Neighbors(rom,BawangHD.City.ReadOpening(rom,ram),city).Any(route=>!route.Full);
        // CD83 distinguishes a garrison with no route from a faction with no cities.
        if(outcome is DefenseOutcome.FortTaken or DefenseOutcome.DefenderOutOfRice &&
            m[0x628]<128 && m[0x664]==m[0x52b] && !evacuation)
        {
            int ruler=ram[0xf07+8*faction];
            var cities=BawangHD.City.ReadOpening(rom,ram);
            int home=Array.FindIndex(cities,c=>c.Id!=city && ram[c.Id*32]==faction && c.Officers>0 &&
                (m[0x664]==ruler || ram[c.Id*32+17]==ruler));
            if(home>=0 && ruler<237 && !RetreatDestination.CanReceive(rom,cities,city,context.Ruler))
                return new(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
                    m[0x51e],m[0x51f],false,outcome.Value)
                    {Commander=m[0x664],SurvivingCity=home,RulerTrapped=m[0x664]==ruler};
        }
        if(!evacuation && outcome is not (DefenseOutcome.TimeLimit or DefenseOutcome.AttackerOutOfRice or
            DefenseOutcome.AttackerCommanderLost or DefenseOutcome.Withdrawal))
        {
            if(m[0x514]!=0 || Enumerable.Range(0,30).Any(i=>i!=city && ram[32*i]==faction) ||
                !(report || ended && (m[0x500],m[0x501])==(15,3) && m[0x40a]==faction && m[0x40c]==enemy &&
                  ram[0xf07+8*faction]==255 && ram[32*city+17]<237))
                throw new InvalidDataException("无法核对守城失利的结算。");
            int ruler=ended ? m[0x40b] : ram[0xf07+8*faction];
            if(ruler<237 && m[0x664]==255 && (m[0x516]==ruler || DefensePair.Read(m)?.Defender==ruler ||
                tactic?.Officer==ruler || ended && m[0x40b]==ruler) &&
                m[0x51e]>0 && Regroup.FallenRecord(ram,(byte)ruler))
                outcome=DefenseOutcome.CommanderLost;
            else if(!(ruler<237 && m[0x664]==ruler && m[0x52b]==ruler &&
                     (ended || outcome is DefenseOutcome.FortTaken or DefenseOutcome.DefenderOutOfRice)))
                throw new InvalidDataException("无法核对守城主将。");
            else if(ended)
            {
                // 0D:D0E1 overwrites 050A before the final screen. The attacker's
                // positions persist, including the occupant in a fort capture.
                var terrain=new BattleTerrain(rom,city);
                bool taken=false;
                for(int i=10;i<20;i++)
                {
                    if(m[0x664+i]==255) continue;
                    int x=m[0x600+i],y=m[0x614+i];
                    if(x>=32 || y>=20 || y==15) throw new InvalidDataException("无法核对失守位置。");
                    taken|=terrain[x,y]==TerrainKind.Fort;
                }
                if(taken) outcome=DefenseOutcome.FortTaken;
                else if(m[0x522]==0 && m[0x523]==0 && (m[0x524]!=0 || m[0x525]!=0) && m[0x506]<=30)
                    outcome=DefenseOutcome.DefenderOutOfRice;
                else throw new InvalidDataException("无法核对失守原因。");
            }
        }
        int Loss(int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(offset));
        var result=new DefenseReport(city,m[0x506],Opening.RulerIndex((byte)enemy),Loss(0x51a),Loss(0x51c),
            m[0x51e],m[0x51f],ended,outcome ?? throw new InvalidDataException("无法核对守城结果。"));
        if(outcome==DefenseOutcome.AttackerCommanderLost)
            return result with {Commander=DefensePair.Read(m)!.Value.Attacker,Growth=OfficerGrowth.Read(m,ram)};
        if(evacuation) return result with {Commander=m[0x52b],RemainingOfficers=Regroup.Remaining(m,ram).Length};
        return outcome==DefenseOutcome.Withdrawal ? result with {Commander=m[0x52b],Destination=m[0x52c],
            RemainingOfficers=Regroup.Remaining(m,ram).Length} : result;
    }
}

public sealed partial class BattleController
{
    OfficerGrowth? AcknowledgeGrowth(Battlefield field)
    {
        var m=session.Memory();
        if((m[0x500],m[0x501])!=(11,3) &&
           !(field.Phase==BattlePhase.TacticResult && (m[0x500],m[0x501])==(5,9)) &&
           !(field.Phase==BattlePhase.Ambush && (m[0x500],m[0x501])==(4,6))) return null;
        m=OfficerGrowth.WaitForPrompt(m,()=>{session.Step();return session.Memory();});
        var growth=OfficerGrowth.ReadPrompt(m,session.Memory(0),session.Rom);
        RequireRetreat(field.Friendly.Units.Any(u=>u.Slot==field.ActiveSlot && u.Officer==growth.Officer) ||
            field.Enemy.Units.Any(u=>u.Slot==field.EnemySlot && u.Officer==growth.Officer),"交战武将");
        if(m[0x42d]==0)
        {
            m=RetreatStep(m[0x500],m[0x501]);
            RequireRetreat(m[0x42d]==255 && OfficerGrowth.ReadPrompt(m,session.Memory(0),session.Rom)==growth,
                "武将成长后续提示");
        }
        flow.Advance(240,Pad.A);
        return growth;
    }

    public DefenseReport RepelAttack()
    {
        var old=Current;
        if(!old.AttackerDefeated) throw new InvalidOperationException("未确认来袭主将落败。");
        byte commander=old.TacticLoss?.Officer ?? old.Attack.Units.Single(u=>u.Slot==10).Officer;
        var backup=SaveSlot.Pack(session);
        try
        {
            WaitForDefeat(old);
            flow.Advance(240,Pad.A);
            var prize=AcknowledgePrize(old);
            var growth=AcknowledgeGrowth(old);
            var fallen=session.Memory();
            RequireRetreat((fallen[0x500],fallen[0x501])==(7,3) &&
                (old.TacticLoss!=null ? TacticCommanderLoss.Report(fallen,session.Memory(0))==old.TacticLoss :
                    (old.CombatResult?.Confirm(old,fallen,session.Memory(0)) ?? fallen[0x66e]==255) &&
                    DefensePair.Read(fallen)?.Attacker==commander) &&
                fallen[0x514]==1 && fallen[0x52b]==255,"来袭主将损失");
            RetreatStep(12,3);
            session.Context=session.Context with {Scene=PlayScene.DefenseReport};
            var report=DefenseReport.Read(session);
            RequireRetreat(report.Outcome==DefenseOutcome.AttackerCommanderLost && report.Day==old.Day &&
                (old.TacticLoss!=null || report.Growth==growth) &&
                report.Commander==commander && report.Attacker==old.Attack.Owner,"击退来袭战报");
            return report with {Prize=prize,Growth=growth};
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public DefenseReport ResolveSiege(byte[] rom)
    {
        var field=Current;
        if(field.Phase!=BattlePhase.SiegeResult) throw new InvalidOperationException("守城尚未结束。");
        var m=session.Memory();
        var ram=session.Memory(0);
        var outcome=DefenseReport.SiegeResult(m,ram);
        if(outcome is DefenseOutcome.FortTaken or DefenseOutcome.DefenderOutOfRice)
        {
            var terrain=new BattleTerrain(rom,field.Defense.City);
            RequireRetreat(field.Enemy.Units.Any(u=>terrain[u.X,u.Y]==TerrainKind.Fort)==
                (outcome==DefenseOutcome.FortTaken),"失守时城寨位置");
        }
        var backup=SaveSlot.Pack(session);
        try
        {
            RetreatStep(12,3);
            session.Context=session.Context with {Scene=PlayScene.DefenseReport};
            var report=DefenseReport.Read(session);
            RequireRetreat(report.Outcome==outcome && report.City==field.Defense.City && report.Attacker==field.Attack.Owner,
                "守城战报");
            return report;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public void ConfirmDefense()
    {
        var report=DefenseReport.Read(session);
        if(!report.Held) throw new InvalidOperationException("尚未确认守城成功。");
        var origin=new TurnOrigin(session);
        try
        {
            // A second attack can be in preparation before the AI's turn ends.
            // Only acknowledge this report. Stop at the next human prompt.
            flow.Advance(240,Pad.A);
            if(TryGarrison(report.City,false)) return;
            origin.Continue(session);
        }
        catch { SaveSlot.Load(session,origin.Rollback); throw; }
    }

    public DefenseReport ResolveLastStand(byte[] rom)
    {
        var old=Current;
        if(!old.Defending || !old.FriendlyCommanderLost)
            throw new InvalidOperationException("未确认守军主将落败。");
        byte commander=old.TacticLoss?.Officer ?? old.Friendly.Units.Single(u=>u.Slot==0).Officer;
        byte opponent=old.Enemy.Units.Single(u=>u.Slot==old.EnemySlot).Officer;
        var backup=SaveSlot.Pack(session);
        try
        {
            WaitForDefeat(old);
            flow.Advance(240,Pad.A);
            var prize=AcknowledgePrize(old);
            AcknowledgeGrowth(old);
            var m=session.Memory();
            RequireRetreat((m[0x500],m[0x501],m[0x514])==(7,3,0) &&
                (old.TacticLoss!=null ? TacticCommanderLoss.Report(m,session.Memory(0))==old.TacticLoss :
                    DefensePair.Read(m) is {} pair && pair.Defender==commander && pair.Attacker==opponent &&
                    pair.DefenseExit==(old.Duel?.Result?.Exit ?? DuelExit.Fallen) &&
                    DuelResult.MatchesSlot(pair.DefenseExit,0,commander,false,m,session.Memory(0))),"守城主将损失");
            m=RetreatStep(12,3);
            session.Context=session.Context with {Scene=PlayScene.DefenseReport};
            var report=DefenseReport.Decode(session.Context,m,session.Memory(0),rom);
            RequireRetreat(report.Outcome==DefenseOutcome.CommanderLost && report.Day==old.Day &&
                (!report.NeedsRegroup || report.Commander==commander),"战败后余部");
            return report with {Prize=prize};
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public void ConfirmIsolatedLoss()
    {
        var report=DefenseReport.Read(session);
        if(report.SurvivingCity<0) throw new InvalidOperationException("当前并非孤城失守。");
        var ram=session.Memory(0);
        int faction=ram[report.City*32], ruler=ram[0xf07+8*faction];
        var officers=Regroup.Remaining(session.Memory(),ram);
        RegroupAction(origin=>
        {
            var m=RetreatStep(13,1);
            RequireRetreat(m[0x50b]==2 && officers.Length>0 && officers[0]==report.Commander &&
                m.AsSpan(0x42c,officers.Length).SequenceEqual(officers) && m[0x42c+officers.Length]==255,
                "孤城留守名单");
            // CD9C releases ordinary officers at the lost city. CDE3 handles the
            // ruler separately, even when that officer still has health.
            flow.Advance(240,Pad.A);
            var after=session.Memory(0);
            RequireRetreat(Opening.RulerIndex(after[report.City*32])==report.Attacker &&
                after[report.SurvivingCity*32]==faction && officers.Contains((byte)ruler)==report.RulerTrapped,
                "孤城易手");
            RequireRetreat(Regroup.ReleasedAt(after,officers,ruler,report.City),"孤城守将去向");
            if(report.RulerTrapped)
            {
                session.Context=session.Context with {Scene=PlayScene.Succession};
                RequireRetreat(Succession.Read(session) is {Stage:SuccessionStage.Loss,Trapped:true},"孤城失守后继任");
                return;
            }
            session.Context=session.Context with {City=report.SurvivingCity};
            origin.Continue(session);
        });
    }

    public DefenseReport ConfirmLastStand(byte[] rom)
    {
        var report=DefenseReport.Read(session);
        if(report.Held || report.Eliminated || report.NeedsRegroup || report.SurvivingCity>=0)
            throw new InvalidOperationException("当前没有待确认的失守战报。");
        var backup=SaveSlot.Pack(session);
        try
        {
            flow.Advance(240,Pad.A);
            var m=session.Memory();
            if((m[0x500],m[0x501])==(13,1))
            {
                RequireRetreat(m[0x50b]==2 && m[0x514]==0,"败军归属");
                m=RetreatStep(15,3);
            }
            RequireRetreat((m[0x500],m[0x501],m[0x514])==(15,3,0),"守军结算");
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[report.City];
            RequireRetreat((m[0x400],m[0x401],m[0x402])==(13,4,1) && m[0x471]==6 &&
                Opening.RulerIndex(m[0x40a])==session.Context.Ruler && city.Owner==report.Attacker &&
                city.Officers>0 && !Enumerable.Range(0,30).Any(i=>ram[i*32]==m[0x40a]),
                "城池易手与继任条件");
            flow.Advance(240,Pad.A);
            var result=DefenseReport.Read(session);
            RequireRetreat(result==(report with {Eliminated=true}),"势力灭亡");
            return result;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }
}
