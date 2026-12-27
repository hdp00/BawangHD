using System.Buffers.Binary;

namespace BawangHD;

/// <summary>Owns one reversible city command through a verified map or battlefield transition.</summary>
public abstract class CityOrder : IDisposable
{
    protected readonly NesSession session;
    protected readonly Opening flow;
    protected readonly byte[] rom;
    protected readonly City before;
    readonly byte[] initial;
    readonly byte[]? startingRam;
    protected int orders;
    protected bool pending;
    public int Orders => orders;
    public City Source => before;
    public byte[] BeforeOrder()
    {
        CheckPending();
        return (byte[])initial.Clone();
    }

    private protected CityOrder(NesSession session, byte[] rom)
    {
        this.session=session;
        flow=new Opening(session);
        this.rom=rom;
        if (session.Context.Scene!=PlayScene.Map)
            throw new InvalidOperationException("请选择本军城池。");
        var ram=session.Memory(0);
        before=City.ReadOpening(rom,ram)[session.Context.City];
        if(session.OnHandoff!=null && ram[0xf05]==1) startingRam=ram;
        if (before.Owner!=session.Context.Ruler)
            throw new InvalidOperationException("只能在本军城池下达指令。");
        initial=SaveSlot.Pack(session);
        pending=true;
        try
        {
            Run(EnterCity());
        }
        catch { Dispose(); throw; }
    }

    // A finished command already entered its city. Never navigate or pay again.
    private protected CityOrder(NesSession session,byte[] rom,byte[] rollback,byte[] start)
    {
        this.session=session;
        flow=new Opening(session);
        this.rom=rom;
        initial=rollback;
        before=City.ReadOpening(rom,start)[session.Context.City];
        orders=1;
        pending=true;
    }

    internal static bool IsMap(byte[] r) => r[0]==0 && r[1]==0x82 && r[2]==0xa0 && r[3]==0xdf;
    // 1D:A7B7 uses 1F:E9BA to render the order count. EA5D leaves units minus ten at $04.
    internal static bool DrawingNumber(byte[] m)=>
        m[1]<=9 && m[2]==0 && m[3]==0 && m[4]==0xf6+m[1];

    // Scripts share a single frame stream. An interactive caller may stop between any two frames.
    private protected static IEnumerable<Pad> Pulse(int count,Pad key=Pad.None)
    {
        for(int i=0;i<count;i++) yield return i<3 ? key : Pad.None;
    }

    private protected void Run(IEnumerable<Pad> frames)
    {
        foreach(var input in frames) session.Step(input);
    }

    private protected IEnumerable<Pad> EnterCity(int? remaining=null)
    {
        foreach(var p in TurnFrames(session,false)) yield return p;
        foreach(var p in Pulse(60)) yield return p;
        foreach(var p in Settle(session)) yield return p;
        Require(IsMap(session.Memory()),"等待地图稳定");
        var turn=Calendar.Read(session.Memory(0));
        if(remaining.HasValue) Require(turn.Orders==remaining,"本月余令");
        else orders=turn.Orders;
        if(!turn.CanIssue(before.Owner)) throw new InvalidOperationException("本月命令书已用完。");
        foreach(var p in Navigation(before,IsMap)) yield return p;
        foreach(var p in Pulse(180,Pad.A)) yield return p;
        Require(WordAtMenu()==0xa24c,"城池");
    }

    private protected int WordAtMenu()
    {
        var m=session.Memory();
        return m[16] | m[17]<<8;
    }

    static IEnumerable<Pad> Settle(NesSession session)
    {
        for(int i=0;i<10 && DrawingNumber(session.Memory());i++) yield return Pad.None;
    }
    protected void Require(bool ok,string step)
    {
        if (!ok) throw new InvalidOperationException($"未能核对{step}（帧 {session.Frame}），已撤回操作。");
    }

    internal static void WaitForTurn(NesSession session,Opening flow,bool allowEvent,int first=0)
    {
        foreach(var p in TurnFrames(session,allowEvent,first)) session.Step(p);
    }

    internal static IEnumerable<Pad> TurnFrames(NesSession session,bool allowEvent,int first=0)
    {
        for (int attempt=first;attempt<first+48;attempt++)
        {
            foreach(var p in Settle(session)) yield return p;
            var m=session.Memory();
            var ram=session.Memory(0);
            bool own=Opening.RulerIndex(ram[0xf03])==session.Context.Ruler;
            if (own && allowEvent && m[0x400]==15)
            {
                foreach(var p in Unification.EntryFrames(session)) yield return p;
                yield break;
            }
            if (own && allowEvent && Succession.TryEnterExpedition(session,m)) yield break;
            if (!CityReport.ValidDate(ram)) throw new InvalidOperationException($"未能核对年月（帧 {session.Frame}）。");
            if (NextPrompt(m,ram,session.Context,allowEvent) is {} next)
            {
                session.Context=next;
                yield break;
            }
            bool announcement=m[0x400]==11 && m[0x401]==2 &&
                (m[0],m[1]) is (0x39,0x38) or (0xe6,0xa1);
            foreach(var p in Pulse(attempt==2 ? 180 : 120,own && announcement ? Pad.A : Pad.None)) yield return p;
        }
        throw new InvalidOperationException($"未识别的回合交接（帧 {session.Frame}），已撤回操作。");
    }

    internal static PlayContext? NextPrompt(byte[] m,byte[] ram,PlayContext current,bool allowEvent)
    {
        int player=current.Ruler;
        var turn=Calendar.Read(ram);
        if (IsMap(m) && turn.CanIssue(player)) return current with {Scene=PlayScene.Map};
        if (!allowEvent) return null;
        if (turn.Active==player && (m[0x400],m[0x401],m[0x402],m[0x471])==(10,12,1,14) &&
            (m[0x300],m[0x304])==(255,255))
        {
            var next=current with {Scene=PlayScene.Succession};
            Succession.Decode(m,ram,next);
            return next;
        }
        // The affected ruler, not the active faction, receives disaster and unrest reports.
        if (CityReport.TryRead(m,ram,player)!=null) return current with {Scene=PlayScene.CityReport};
        // 0A:A876 packs attacker/defender. The target can differ from the previous battle.
        if (turn.Active==player || (m[0x400],m[0x401],m[0x500],m[0x501])!=(9,5,10,4) ||
            (m[0],m[1])!=(0x26,0xd3) || (m[0x300],m[0x304])!=(255,255) ||
            m[0x50e]>=30 || m[0x52a]>=30 || m[0x507]>>4!=ram[0xf03] ||
            (m[0x507]&15)!=ram[m[0x50e]*32] || Opening.RulerIndex((byte)(m[0x507]&15))!=player)
            return null;
        var defense=new PlayContext(PlayScene.Defense,player,m[0x50e]);
        try { Battlefield.Decode(defense,m,ram); }
        catch(InvalidDataException e) { throw new InvalidOperationException("未能核对来袭双方，已撤回操作。",e); }
        return defense;
    }

    protected void VisitFacility(Facility facility)
    {
        var row=CityFacilities.Services(rom,before.Id);
        int index=row.IndexOf((byte)facility);
        if(index<0) throw new InvalidOperationException("本城没有这项设施。");
        flow.Advance(30,Pad.Left);
        Require(session.Memory()[18]==3,"城内设施入口");
        // 1C:DCD0 selects one of three menu layouts. Always use Left to reach
        // the merchant, preserving the input frames of existing rice drafts.
        Enter(150,row.Length switch { 2=>0xdd3d,3=>0xdd41,_=>0xdd47 },"城内设施菜单");
        var m=session.Memory();
        Require(m[18]==0 && m[0x470]==CityFacilities.Kind(rom,before.Id) &&
            (m[0x400],m[0x401],m[0x402])==(5,1,before.Id),"本城设施");
        if(index==row.Length-1) flow.Advance(30,Pad.Left);
        else for(int n=0;n<index;n++) flow.Advance(30,Pad.Right);
        Require(session.Memory()[18]==index,"设施选项");
    }

    protected void Navigate(City city, Func<byte[],bool> onMap)=>Run(Navigation(city,onMap));

    IEnumerable<Pad> Navigation(City city,Func<byte[],bool> onMap)
    {
        foreach(var p in Settle(session)) yield return p;
        var m=session.Memory();
        int x=city.X, y=(city.Y+1)/8;
        for (int count=0;count<54;count++)
        {
            Require(onMap(m),"地图光标");
            int dx=x-m[12], dy=y-m[10]/8;
            if (dx==0 && dy==0) yield break;
            foreach(var p in Pulse(15,dx!=0 ? (dx>0 ? Pad.Right : Pad.Left) : dy>0 ? Pad.Down : Pad.Up)) yield return p;
            foreach(var p in Settle(session)) yield return p;
            m=session.Memory();
        }
        Require(false,"城池位置");
    }

    protected void Enter(int frames,int screen,string step)
    {
        flow.Advance(frames,Pad.A);
        Require(WordAtMenu()==screen,step);
    }

    protected void Amount(int amount,int field)
    {
        var m=session.Memory();
        Require(m[17]==3 && m[0x472]==field && amount<=BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x490)),"物资输入");
        for(int n=amount;n>0;n/=10)
        {
            if (n!=amount) flow.Advance(30,Pad.Left);
            for(int k=0;k<n%10;k++) flow.Advance(30,Pad.Up);
        }
        Require(BinaryPrimitives.ReadUInt16LittleEndian(session.Memory().AsSpan(0x48e))==amount,"物资数量");
        flow.Advance(90,Pad.A);
    }

    protected void SelectOfficers(byte[] stationed,int[] rows)
    {
        for(int i=0;i<stationed.Length;i++)
        {
            Require(session.Memory()[18]==i,"武将位置");
            if (rows.Contains(i))
            {
                flow.Advance(60,Pad.A);
                Require(session.Memory()[0x481+i]==stationed[i],"武将标记");
            }
            flow.Advance(30,Pad.Down);
        }
        Require(session.Memory()[18]==stationed.Length,"武将列表末行");
    }

    protected void Finish()
    {
        // Appointing a governor costs no order. It must return to the roster immediately.
        if(orders==1 && this is not GovernorOrder && startingRam!=null && session.OnHandoff is {} present)
        {
            var handoff=new RecordOrder(session,rom,initial,startingRam);
            if(handoff.Advancing) present(handoff);
        }
        else Run(FinishFrames(orders));
        pending=false;
    }

    private protected IEnumerable<Pad> FinishFrames(int remaining)
    {
        if(remaining==1)
        {
            foreach(var p in TurnFrames(session,true)) yield return p;
        }
        else
        {
            foreach(var p in Settle(session)) yield return p;
            if(!IsMap(session.Memory())) foreach(var p in Pulse(30)) yield return p;
        }
        if(session.Context.Scene is PlayScene.CityReport or PlayScene.Defense or PlayScene.Unified or PlayScene.Succession)
            yield break;
        if(session.Memory()[0x400]==15)
        {
            foreach(var p in Unification.EntryFrames(session)) yield return p;
            yield break;
        }
        foreach(var p in Settle(session)) yield return p;
        Require(IsMap(session.Memory()),"返回地图");
    }

    protected void CheckPending()
    {
        if (!pending) throw new InvalidOperationException("命令已结束。");
    }

    protected void PersistInitial(string file)=>SaveSlot.WritePacked(initial,file);

    public void Dispose()
    {
        if (!pending) return;
        SaveSlot.Load(session,initial);
        pending=false;
    }
}
