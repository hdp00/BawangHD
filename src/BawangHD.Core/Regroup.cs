namespace BawangHD;

/// <summary>0D:CD2A rebuilds the remaining roster after each batch. 1E never names a city.</summary>
public sealed record Regroup(int City,int Home,int RulerId,IReadOnlyList<Officer> Officers,
    IReadOnlyList<RetreatDestination> Routes,int Target,int Cursor,IReadOnlyList<int> Marked)
{
    public const int Disperse=30;
    public bool Attacking { get; init; }
    public bool CommanderLost { get; init; }
    public bool Stationing { get; init; }
    internal int Phase=>Stationing ? 14 : 13;
    public bool Choosing=>Target<0;
    public bool CommanderPending=>Home==-1;
    public int CommanderId { get; init; }=-1;
    public bool NeedsSuccessor=>Home==FallenHome;
    internal const int FallenHome=-2;
    public int Capacity=>Choosing ? 0 : Target==Disperse ? Officers.Count : 10-Routes.Single(r=>r.City==Target).Officers;
    public bool CanToggle(int i)=>!Choosing && (uint)i<Officers.Count &&
        (Marked.Contains(i) || Marked.Count<Capacity && (Target!=Disperse || Officers[i].Id!=RulerId));

    internal static bool CommanderReturned(byte[] m,byte[] ram,int city,int faction)=>
        m[0x514]==0 && m[0x664]==255 && m[0x52b]<237 && m[0x52c]<30 && m[0x52c]!=city &&
        ram[32*m[0x52c]]==faction && ram.AsSpan(32*m[0x52c]+17,10).Contains(m[0x52b]);

    // On a fort or rice loss the commander is still in the first defender slot.
    // D261 only assigns 052C once this specific officer is dispatched.
    internal static bool CommanderWaiting(byte[] m,byte[] ram,int faction)=>
        faction<7 && m[0x514]==0 && m[0x628]<128 && m[0x664]==m[0x52b] && m[0x52b]<237 &&
        ram[0xf07+8*faction]<237 && (m[0x52b]==ram[0xf07+8*faction] ||
            RulerCity(ram,m[0x50e],faction)>=0);

    internal static int RulerCity(byte[] ram,int city,int faction)
    {
        int ruler=ram[0xf07+8*faction];
        if(ruler<237)
            for(int i=0;i<30;i++)
                if(i!=city && ram[32*i]==faction && ram[32*i+17]==ruler) return i;
        return -1;
    }

    internal static bool RulerFell(byte[] m,byte[] ram,int faction)=>
        faction<7 && (m[0x514],m[0x52b],m[0x628],m[0x664])==(0,255,255,255) &&
        FallenRecord(ram,ram[0xf07+8*faction]) &&
        (m[0x500]==13 || DefensePair.Read(m) is {DefenseExit:DuelExit.Fallen} pair &&
            pair.Defender==ram[0xf07+8*faction] ||
            TacticCommanderLoss.Report(m,ram) is {Slot:0,Exit:DuelExit.Fallen} loss && loss.Officer==ram[0xf07+8*faction]);

    public static bool FallenRecord(byte[] ram,byte id)=>id<237 && ram[0x3c0+12*id] is 0 or 255 &&
        (ram[0x3cb+12*id]&3)==3;

    // DD72 loses the garrison even when its commander survives by changing sides.
    // In this case no commander is dispatched at 052C. Return to the current ruler.
    internal static int LostCommanderHome(byte[] m,byte[] ram,int city,int faction)
    {
        if((uint)faction>=7 || (uint)city>=30 || m[0x514]!=0) return -1;
        byte ruler=ram[0xf07+8*faction];
        if(ruler>=237) return -1;
        // D0E1 reuses 042C..044B for the next batch. After dispatch only the
        // empty/flipped commander slot and the ruler's garrison are stable.
        if(m[0x500]==13)
        {
            if(m[0x628]<128) return -1;
            // D214 disperses an ordinary commander without changing 052B/052C.
            int id=m[0x52b];
            if(id!=255 && (id>=237 || id==ruler || m[0x664]!=255 ||
                (ram[0x3cb+12*id]&3)!=0 || CommanderReturned(m,ram,city,faction))) return -1;
        }
        else
        {
            if(m[0x52b]!=255) return -1;
            var tactic=TacticCommanderLoss.Report(m,ram);
            var pair=DefensePair.Read(m);
            if((tactic?.Officer ?? pair?.Defender) is not byte id || id==ruler ||
                (tactic?.Exit ?? pair?.DefenseExit) is not DuelExit exit ||
                !DuelResult.MatchesSlot(exit,0,id,false,m,ram) || exit==DuelExit.Fallen && !FallenRecord(ram,id))
                return -1;
        }
        return RulerCity(ram,city,faction);
    }

    internal static byte[] Remaining(byte[] m,byte[] ram)=>
        Enumerable.Range(0,20).Where(i=>m[0x628+i]<128).Select(i=>m[0x664+i])
            .Concat(ram.Skip(0xf47).Take(20)).Where(id=>id!=255).ToArray();

    // 0D:D134 selects the high-bit slots plus 6F5B, not the defending reserve at 6F47.
    internal static byte[] Attackers(byte[] m,byte[] ram)=>
        Enumerable.Range(0,20).Where(i=>m[0x628+i]>=128).Select(i=>m[0x664+i])
            .Concat(ram.Skip(0xf5b).Take(20)).Where(id=>id!=255).ToArray();

    internal static bool ReleasedAt(byte[] ram,byte[] officers,int ruler,int city)=>
        officers.Length>0 && officers.All(id=>id<237 && (id==ruler ?
            (ram[0x3cb+12*id]&3)==3 : (ram[0x3cb+12*id]&3)==0 && ram[0x3c5+12*id]==city));

    static void Check(bool valid)
    {
        if(!valid) throw new InvalidDataException("无法核对撤离中的守军与去向。");
    }

    public static Regroup Read(NesSession session)=>Decode(session.Memory(),session.Memory(0),session.Context);

    internal static Regroup Decode(byte[] m,byte[] ram,PlayContext context)
    {
        bool stationing=m[0x500]==14;
        bool attacking=m[0x50b]==0x11;
        int city=context.City, defender=m[0x507]&15, attacker=m[0x507]>>4;
        int faction=attacking?attacker:defender;
        bool pending=!stationing && !attacking && CommanderWaiting(m,ram,faction);
        bool fallen=!stationing && !attacking && RulerFell(m,ram,faction);
        int home=stationing ? city : attacking ? -1 : LostCommanderHome(m,ram,city,faction);
        Check(context is {Valid:true,Scene:PlayScene.Regroup} && CityReport.ValidDate(ram) &&
            defender<7 && attacker<7 && attacker!=defender && ram[0xf03]==attacker &&
            Opening.RulerIndex((byte)faction)==context.Ruler &&
            (ram[32*city]==defender || stationing && ram[32*city]==faction) &&
            m[0x500] is 13 or 14 && m[0x50e]==city && m[0x501] is 2 or 5 && m[0x300]==255 && m[0x304]==255 &&
            (attacking ? (m[0x400],m[0x401],m[0x504],m[0x514])==(3,0,128,stationing?0:1) &&
                ExpeditionOrder.OriginMatches(ram,m[0x52a],attacker) :
                (m[0x400],m[0x401],m[0x504],m[0x50b])==(9,5,0,2) &&
                (stationing ? m[0x514]==1 : pending || fallen || home>=0 || CommanderReturned(m,ram,city,faction))));
        var ids=attacking?Attackers(m,ram):Remaining(m,ram);
        Check(ids.Length is >0 and <=20 && ids.All(id=>id<237) &&
            (stationing ? ids.Length>10 : attacking || ids.Contains(m[0x52b])==pending) &&
            ids.Distinct().Count()==ids.Length);
        var officers=ids.Select(id=>DomesticOrder.ReadOfficer(ram,id)).ToArray();
        int ruler=ram[0xf07+8*faction], count=m[0x50a], cursor=m[18];
        bool choosing=m[0x501]==2;
        var routes=new List<RetreatDestination>();
        var marked=new List<int>();
        int target=-1;
        if(choosing)
        {
            Check((m[16],m[17])==(0x6f,0xbb) && count<=8 && cursor<=count &&
                m[0x42c+count]==Disperse);
            for(int i=0;i<count;i++)
            {
                int id=m[0x42c+i];
                Check(id<30 && id!=city && routes.All(r=>r.City!=id));
                routes.Add(Route(id,i));
            }
            Check(stationing || routes.Any(r=>!r.Full));
        }
        else
        {
            Check((m[16],m[17])==(0x34,0xcf) && count==ids.Length && cursor<count && m[0x508]==cursor &&
                m.AsSpan(0x42c,count).SequenceEqual(ids) && m[0x42c+count]==255 && m[0x44c]==ruler);
            target=m[0x540];
            int index=m[0x541];
            Check(target<=Disperse && target!=city && index<=(target==Disperse ? 8 : 7));
            if(target!=Disperse) routes.Add(Route(target,index));
            for(int i=0;i<20;i++)
            {
                if(m[0x580+i]==255) continue;
                Check(i<count && m[0x580+i]==0 && (target!=Disperse || ids[i]!=ruler));
                marked.Add(i);
            }
            Check(target==Disperse || !routes[0].Full && marked.Count+routes[0].Officers<=10);
        }
        return new(city,stationing ? city : attacking ? m[0x52a] : fallen ? FallenHome : home>=0 ? home : pending ? -1 : m[0x52c],
            ruler,officers,routes.AsReadOnly(),target,cursor,marked.AsReadOnly())
            {Attacking=attacking,Stationing=stationing,CommanderLost=!stationing && home>=0,
                CommanderId=pending ? m[0x52b] : -1};

        RetreatDestination Route(int id,int index)
        {
            int owner=ram[id*32], n=m[0x550+index];
            Check((owner==7 || owner==faction) && n<=10 && ram.AsSpan(id*32+17,n).IndexOf((byte)255)<0 &&
                (n==10 || ram[id*32+17+n]==255));
            return new(id,n,owner==7);
        }
    }
}

public sealed partial class BattleController
{
    public DefenseReport WithdrawCommander(byte[] rom)
    {
        var old=Current;
        if(old is not {Defending:true,Phase:BattlePhase.Retreat,ActiveSlot:0})
            throw new InvalidOperationException("请先为守城主将选择退路。");
        var ram=session.Memory(0);
        var cities=City.ReadOpening(rom,ram);
        var home=cities[old.RetreatChoices[old.RetreatIndex].City];
        var commander=old.Friendly.Units.Single(u=>u.Slot==0);
        RequireRetreat(old.RetreatChoices.SequenceEqual(RetreatDestination.Neighbors(rom,cities,old.Defense.City)),
            "主将退路");
        var backup=SaveSlot.Pack(session);
        try
        {
            var m=RetreatStep(6,4);
            RequireRetreat(m[0x509]==0 && m[0x50b]==home.Id,"主将撤退");
            RetreatStep(12,3);
            session.Context=session.Context with {Scene=PlayScene.DefenseReport};
            var report=DefenseReport.Read(session);
            var after=session.Memory(0);
            RequireRetreat(report.Commander==commander.Officer && report.Destination==home.Id &&
                City.ReadOpening(rom,after)[home.Id]==home with {Owner=old.Friendly.Owner,
                    Officers=home.Officers+1,Soldiers=home.Soldiers+commander.Troops} &&
                Calendar.Read(ram)==Calendar.Read(after),"主将回城");
            return report;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    void RegroupAction(Action<TurnOrigin> action)
    {
        var origin=new TurnOrigin(session);
        try { action(origin); }
        catch { SaveSlot.Load(session,origin.Rollback); throw; }
    }

    public void BeginRegroup(byte[] rom)
    {
        var report=DefenseReport.Read(session);
        if(!report.NeedsRegroup) throw new InvalidOperationException("当前没有待撤守军。");
        var ids=Regroup.Remaining(session.Memory(),session.Memory(0));
        RegroupAction(origin=>NextBatch(origin,rom,report.Outcome==DefenseOutcome.CommanderLost && report.Destination<0 ?
            Regroup.FallenHome : report.Destination,ids));
    }

    byte[] NextBatch(TurnOrigin origin,byte[] rom,int home,byte[] remaining,int releasedCommander=-1)
    {
        if(session.Memory()[0x500]==14) return NextGarrisonBatch(origin,home,remaining);
        if(session.Memory()[0x50b]==0x11 && session.Context.Scene==PlayScene.Regroup)
            return NextAttackerBatch(origin,rom,remaining);
        int city=session.Context.City, enemy=session.Memory()[0x507]>>4;
        bool withoutCommander=home>=0 && Regroup.LostCommanderHome(session.Memory(),session.Memory(0),city,
            session.Memory()[0x507]&15)==home;
        // Capture D20D's result before an immediate invasion takes the new garrison out of its city.
        flow.Advance(3,Pad.A);
        var dispatched=session.Memory(0);
        if(releasedCommander>=0)
        {
            // D214 skips D261. The last batch can already be at 0F when the slot is cleared.
            home=Regroup.RulerCity(dispatched,city,session.Memory()[0x507]&15);
            RequireRetreat(home>=0 && (dispatched[0x3cb+12*releasedCommander]&3)==0,"遣散守将与君主驻地");
            withoutCommander=true;
        }
        if(home>=0 && !withoutCommander)
        {
            var result=session.Memory();
            RequireRetreat(result[0x52c]==home && home<30 &&
                dispatched.AsSpan(home*32+17,10).Contains(result[0x52b]),"主将驻地");
        }
        flow.Advance(237);
        if(remaining.Length==0)
        {
            if(home==Regroup.FallenHome)
            {
                session.Context=session.Context with {Scene=PlayScene.Succession};
                RequireRetreat(Succession.Read(session).Stage==SuccessionStage.Loss,"君主落败后的继任");
                return dispatched;
            }
            RequireRetreat(home>=0,"撤军后的主将去向");
            session.Context=session.Context with {City=home};
            origin.Continue(session);
            return dispatched;
        }
        var m=session.Memory();
        RequireRetreat((m[0x500],m[0x501],m[0x50b])==(13,1,2) &&
            m.AsSpan(0x42c,remaining.Length).SequenceEqual(remaining) && m[0x42c+remaining.Length]==255,"待撤守军");
        var beforeChoice=session.Memory(0);
        if(!RetreatDestination.CanReceive(rom,City.ReadOpening(rom,beforeChoice),city,session.Context.Ruler))
        {
            int ruler=beforeChoice[0xf07+8*(m[0x507]&15)];
            flow.Advance(240,Pad.A);
            var after=session.Memory(0);
            RequireRetreat(after[city*32]==enemy && Regroup.ReleasedAt(after,remaining,ruler,city),"退路满员后的守将去向");
            if(home==Regroup.FallenHome || remaining.Contains((byte)ruler))
            {
                session.Context=session.Context with {Scene=PlayScene.Succession};
                RequireRetreat(Succession.Read(session).Stage==SuccessionStage.Loss,"退路满员后的继任");
            }
            else
            {
                if(home==-1) home=Regroup.RulerCity(after,city,m[0x507]&15);
                RequireRetreat(home>=0 && Opening.RulerIndex(after[home*32])==session.Context.Ruler,"退路满员后的驻地");
                session.Context=session.Context with {City=home};
                origin.Continue(session);
            }
            return dispatched;
        }
        RetreatStep(13,2);
        session.Context=session.Context with {Scene=PlayScene.Regroup};
        var group=Regroup.Read(session);
        var cities=City.ReadOpening(rom,session.Memory(0));
        RequireRetreat(group.Home==home && group.Routes.SequenceEqual(RetreatDestination.Neighbors(rom,cities,city)) &&
            group.Officers.Select(o=>o.Id).SequenceEqual(remaining),"余部退路");
        return dispatched;
    }

    // CE08 uses two columns for cities. CEB1 uses three columns for officers and the final action.
    void PointBatch(int index,int columns,int phase)
    {
        for(int step=0;step<14;step++)
        {
            var m=session.Memory();
            int from=m[18];
            RequireRetreat(m[0x500] is 13 or 14 && m[0x501]==phase && from<=m[0x50a],"调派选单");
            if(from==index) return;
            Pad key=from%columns>index%columns ? Pad.Left :
                from/columns!=index/columns ? from<index ? Pad.Down : Pad.Up : Pad.Right;
            flow.Advance(30,key);
        }
        throw new InvalidOperationException("未能定位撤离选项，操作已撤回。");
    }

    public void ChooseRegroup(int index)
    {
        var group=Regroup.Read(session);
        if(!group.Choosing || index<0 || index>group.Routes.Count)
            throw new InvalidOperationException("请选择余部去向。");
        if(index<group.Routes.Count && group.Routes[index].Full)
            throw new InvalidOperationException("驻将已满，请另选城池。");
        int target=index==group.Routes.Count ? Regroup.Disperse : group.Routes[index].City;
        RegroupAction(_=>
        {
            PointBatch(index,2,2);
            var m=RetreatStep(group.Phase,3);
            RequireRetreat(m[0x540]==target && m[0x541]==index,"余部目的地");
            RetreatStep(group.Phase,5);
            var roster=Regroup.Read(session);
            RequireRetreat(roster.Target==target && roster.Marked.Count==0 &&
                roster.Officers.SequenceEqual(group.Officers),"待选武将");
        });
    }

    public void ToggleRegroup(int index)
    {
        var group=Regroup.Read(session);
        if(!group.CanToggle(index)) throw new InvalidOperationException("无法调派此将，请核对去向与空位。");
        RegroupAction(_=>
        {
            PointBatch(index,3,5);
            RetreatStep(group.Phase,5);
            var next=Regroup.Read(session);
            var marked=group.Marked.ToHashSet();
            marked.SymmetricExceptWith([index]);
            RequireRetreat(next.Cursor==index && marked.SetEquals(next.Marked) &&
                next.Target==group.Target && next.Officers.SequenceEqual(group.Officers),"勾选武将");
        });
    }

    public void ChangeRegroup(byte[] rom)
    {
        var group=Regroup.Read(session);
        if(group.Choosing) throw new InvalidOperationException("尚未选择去向。");
        RegroupAction(origin=>
        {
            foreach(int i in group.Marked)
            {
                PointBatch(i,3,5);
                RetreatStep(group.Phase,5);
            }
            RequireRetreat(Regroup.Read(session).Marked.Count==0,"清除勾选");
            // 0D:CEF0 branches to CF1A on an empty selection. B does not go back here.
            PointBatch(group.Officers.Count,3,5);
            NextBatch(origin,rom,group.Home,group.Officers.Select(o=>o.Id).ToArray());
        });
    }

    public void DispatchRegroup(byte[] rom)
    {
        var group=Regroup.Read(session);
        if(group.Marked.Count==0) throw new InvalidOperationException("请先勾选武将。");
        var before=session.Memory(0);
        var moved=group.Marked.Select(i=>group.Officers[i]).ToArray();
        var remaining=group.Officers.Except(moved).Select(o=>o.Id).ToArray();
        RegroupAction(origin=>
        {
            PointBatch(group.Officers.Count,3,5);
            var m=RetreatStep(group.Phase,6);
            RequireRetreat(m[0x540]==group.Target && m[0x508]==group.Officers.Count &&
                Enumerable.Range(0,20).Where(i=>m[0x580+i]!=255).SequenceEqual(group.Marked),"确认撤离名单");
            bool commanderMoved=group.CommanderPending && moved.Any(o=>o.Id==group.CommanderId);
            int home=commanderMoved && group.Target!=Regroup.Disperse ? group.Target : group.Home;
            int released=commanderMoved && group.Target==Regroup.Disperse ? group.CommanderId : -1;
            var after=NextBatch(origin,rom,home,remaining,released);
            if(group.Target==Regroup.Disperse)
            {
                foreach(var officer in moved)
                {
                    int offset=0x3c0+12*officer.Id;
                    int location=after[offset+5];
                    RequireRetreat((after[offset+11]&3)==0 && (location==group.City ||
                        location<30 && rom.AsSpan(0x21d82+8*group.City,8).Contains((byte)location)) &&
                        !Enumerable.Range(0,30).Any(c=>after.AsSpan(c*32+17,10).Contains(officer.Id)),"离队武将");
                }
                return;
            }
            var expected=DomesticOrder.Officers(before,group.Target).Concat(moved).Select(o=>(o.Id,o.Troops));
            var actual=DomesticOrder.Officers(after,group.Target).Select(o=>(o.Id,o.Troops));
            RequireRetreat(Opening.RulerIndex(after[group.Target*32])==session.Context.Ruler &&
                actual.Order().SequenceEqual(expected.Order()),"撤入城池的武将和兵力");
        });
    }
}
