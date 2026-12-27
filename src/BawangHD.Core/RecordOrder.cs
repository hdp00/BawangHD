namespace BawangHD;

public abstract record MonthNotice;

// 1A:CAFD-CB2B publishes the winner only on transition to 09/0A.
public sealed record WarBulletin(int Source,int City,byte Victor,bool Captured) : MonthNotice
{
    internal static WarBulletin? Read(ReadOnlySpan<byte> m,ReadOnlySpan<byte> ram)
    {
        if(m[0x400]!=9 || m[0x401]!=10 || ram[0xf8b]!=0xfd || ram[0xf8c]>1) return null;
        int attacker=m[0x507]>>4,defender=m[0x507]&15,city=m[0x50e],source=m[0x3a];
        if(attacker>=7 || defender>=7 || attacker==defender || source>=30 || city>=30 || source==city ||
            ram[0xf03]!=attacker || ram[0xf0a+attacker*8]!=3 || ram[0xf0a+defender*8]!=3) return null;
        bool captured=ram[0xf8c]==0;
        byte victor=ram[0xf07+8*(captured?attacker:defender)];
        return victor<237 ? new(source,city,victor,captured) : null;
    }
}

// 0B:CA6B-CB80 commits the change before 1A:C83A displays the timed announcement.
public sealed record RealmNotice(byte Former,byte? Successor) : MonthNotice
{
    internal static RealmNotice? Read(ReadOnlySpan<byte> m,ReadOnlySpan<byte> ram)
    {
        if(m[0x400]!=9 || m[0x40]>=7 || m[0x38]>=237) return null;
        int lord=0xf07+m[0x40]*8;
        if(ram[lord+3]!=3) return null;
        byte former=m[0x38],current=ram[lord];
        return (ram[0xf8b],m[0x401]) switch
        {
            (0xfb,12) when current==255 && m[0x42c]==former=>new(former,null),
            (0xfc,11 or 12) when current<237 && current!=former && m[0x27]==current &&
                m[0x42c]==(m[0x401]==11 ? former : current)=>new(former,current),
            _=>null
        };
    }
}

/// <summary>The cartridge's own record command spends one order. HD slots stay independent.</summary>
public sealed class RecordOrder : CityOrder
{
    public Calendar Start { get; }
    readonly List<MonthNotice> notices=[];
    public IReadOnlyList<MonthNotice> Notices=>notices;
    MonthNotice? last;

    void Observe(ReadOnlySpan<byte> m,ReadOnlySpan<byte> ram)
    {
        MonthNotice? notice=m[0x401] switch
        {
            10=>WarBulletin.Read(m,ram),
            11 or 12=>RealmNotice.Read(m,ram),
            _=>null
        };
        if(notice!=null && notice!=last) notices.Add(notice);
        last=notice;
    }

    IEnumerator<Pad>? sequence;
    public int CompletedOrders { get; private set; }
    public bool Advancing=>sequence!=null;
    public byte[] Confirmation { get; private set; }=[];
    public byte[] InitialRam { get; }
    internal byte[]? HandoffStart { get; }
    public PlayScene? PriorScene { get; }
    public TurnRecap? Recap { get; }
    public bool AfterCommand=>PriorScene==PlayScene.Map;
    public bool AfterEvent=>PriorScene!=null && !AfterCommand;

    internal RecordOrder(NesSession session,byte[] rom,byte[] rollback,byte[] start,TurnOrigin? origin=null)
        : base(session,rom,rollback,start)
    {
        InitialRam=start;
        Start=Calendar.Read(start);
        PriorScene=origin?.Context.Scene ?? PlayScene.Map;
        Recap=origin?.Recap();
        if(AfterCommand) Require(Start.Orders==1 && Start.CanIssue(session.Context.Ruler),"最后一枚命令书");
        CompletedOrders=1;
        Confirmation=rollback;
        HandoffStart=SaveSlot.Pack(session);
        sequence=Handoff(origin?.Frames(session,session.Context.City) ?? FinishFrames(1)).GetEnumerator();
        if(!sequence.MoveNext())
        {
            sequence.Dispose();
            sequence=null;
        }
    }

    IEnumerable<Pad> Handoff(IEnumerable<Pad> frames)
    {
        NesSession.Observer observer=Observe;
        foreach(var key in frames)
        {
            yield return key;
            session.Inspect(observer);
        }
        pending=false;
    }

    public RecordOrder(NesSession session,byte[] rom) : base(session,rom)
    {
        try
        {
            InitialRam=session.Memory(0);
            Start=Calendar.Read(InitialRam);
            Run(PrepareRecord(orders));
        }
        catch { Dispose(); throw; }
    }

    IEnumerable<Pad> PrepareRecord(int left)
    {
        foreach(var p in Pulse(150,Pad.A)) yield return p;
        Require(WordAtMenu()==0xa355 && session.Memory()[18]==0,"记录入口");
        foreach(var p in Pulse(30,Pad.Up)) yield return p;
        foreach(var p in Pulse(30,Pad.Right)) yield return p;
        Require(session.Memory()[18]==5,"记录选项");
        foreach(var p in Pulse(150,Pad.A)) yield return p;
        var m=session.Memory();
        Require((m[0],m[1]) is (0x63,0xd5) or (0x3b,0x9a) &&
            (m[16],m[17],m[0x470])==(0x55,0xa3,5),"记录提示");
        foreach(var p in Pulse(120,Pad.A)) yield return p;
        m=session.Memory();
        Require(WordAtMenu()==0xd641 && m[18]==0 && m[0x470]==5 && Start.Active==before.Owner &&
            Calendar.Read(session.Memory(0))==Start with { Orders=left },"记录命令书");
    }

    IEnumerable<Pad> Execute(bool all)
    {
        // A single transaction owns the original rollback point throughout all remaining orders.
        for(int left=orders;left>0;left--)
        {
            if(left!=orders)
            {
                foreach(var p in EnterCity(left)) yield return p;
                foreach(var p in PrepareRecord(left)) yield return p;
            }
            var prior=session.Memory(0);
            foreach(var p in Pulse(600,Pad.A)) yield return p;
            var m=session.Memory();
            var ram=session.Memory(0);
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6,"记录结果");
            Require(ram[0xf05]==left-1 && prior.AsSpan(0,0xf05).SequenceEqual(ram.AsSpan(0,0xf05)),"记录开支");
            Require(ram.AsSpan(0xffc,2).SequenceEqual("ID"u8) &&
                ram.AsSpan(0,0xffe).SequenceEqual(ram.AsSpan(0x1000,0xffe)),"记录副本");
            CompletedOrders++;
            NesSession.Observer? observer=left==1 ? Observe : null;
            foreach(var p in Pulse(120,Pad.A).Concat(FinishFrames(left)))
            {
                yield return p;
                if(observer!=null) session.Inspect(observer);
            }
            if(!all) break;
        }
        var date=Calendar.Read(session.Memory(0));
        if (session.Context.Scene==PlayScene.Defense ||
            session.Context.Scene==PlayScene.CityReport && CityReport.Read(session).Foreign)
            Require((all || orders==1) && date.Active!=Start.Active &&
                (date.Year-Start.Year)*12+date.Month-Start.Month is 0 or 1,"敌军行动");
        else if (all || orders==1)
            Require((session.Context.Scene is PlayScene.CityReport or PlayScene.Succession || date.CanIssue(Start.Active)) &&
                (date.Year-Start.Year)*12+date.Month-Start.Month==1,"下月回合");
        else Require(date==Start with { Orders=orders-1 },"当月余令");
        pending=false;
    }

    public Calendar Confirm(bool endMonth)
    {
        CheckPending();
        if(Advancing) throw new InvalidOperationException("本月正在结算。");
        try
        {
            Run(Execute(endMonth));
            return Calendar.Read(session.Memory(0));
        }
        catch { Dispose(); throw; }
    }

    public void BeginMonth()
    {
        CheckPending();
        if(Advancing) throw new InvalidOperationException("本月正在结算。");
        Confirmation=GameSave.Pack(session,new(DraftPage.Record,Focus:0),this);
        sequence=Execute(true).GetEnumerator();
        if(!sequence.MoveNext()) throw new InvalidOperationException("未能开始月末结算。");
    }

    // Leave the next input queued, including when a slice ends during a three-frame press.
    public bool StepMonth(int frames)
    {
        CheckPending();
        if(sequence==null || frames<0) throw new InvalidOperationException("月末进度无效。");
        try
        {
            for(int i=0;i<frames;i++)
            {
                session.Step(sequence.Current);
                if(sequence.MoveNext()) continue;
                sequence.Dispose();
                sequence=null;
                return true;
            }
            return false;
        }
        catch { Dispose(); throw; }
    }
}
