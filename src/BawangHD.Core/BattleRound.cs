using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BawangHD;

/// <summary>Close combat or end-of-day actions between two stable player prompts.</summary>
public sealed class BattleRound
{
    const int Block=1200;
    // A183 checks the order flags between squad actions. A full round can
    // still be in 01/02 after four blocks. Bound corrupt replays separately.
    internal const int Limit=16*Block;
    readonly NesSession session;
    readonly NesSession.Observer sample;
    public PlayContext Context { get; }
    // Optional UI undo metadata is never a source of live combat instructions.
    public bool AcceptsUndo(byte[] anchor,int segments)
    {
        if(EndingDay || Start.Phase!=BattlePhase.Orders || segments is <1 or >64 ||
           anchor.Length!=Before.Length || !anchor.AsSpan().StartsWith("BWH2"u8)) return false;
        try
        {
            var prior=SaveSlot.Inspect(anchor);
            long delta=startFrame-prior.Frame;
            return prior.Context==Context && delta>=segments*Block && delta<=segments*Limit && delta%Block==0;
        }
        catch(InvalidDataException) { return false; }
    }
    readonly long startFrame;
    bool ended;
    bool legacyTiming;
    bool waitForInput;
    byte[]? previousPass;
    int pressUntil=3;
    int requestAt=-1;
    bool ordersReady;
    public bool OrdersRequested=>requestAt>=0;
    public Battlefield Start { get; }
    public byte[] Before { get; }
    public int Elapsed { get; private set; }
    Skirmish? display;
    public Skirmish Display=>display ?? throw new InvalidOperationException("当前没有近战部队。");
    public bool EndingDay=>Start.Phase==BattlePhase.EndDay;
    // A stable menu can be reached hundreds of frames before the next block check.
    // The UI can drain those remaining frames promptly, still through Step().
    public bool WaitingAtPrompt { get; private set; }
    readonly IEnumerator<int>? dayWait;
    int dayBoundary=540;

    internal BattleRound(NesSession session,Battlefield field,bool endingDay=false)
    {
        if(endingDay ? field.Phase!=BattlePhase.EndDay :
            field.Phase is not (BattlePhase.Orders or BattlePhase.ClashPause or BattlePhase.DuelOffer or
            BattlePhase.ClashResult or BattlePhase.ClashTactics) ||
            field.Phase==BattlePhase.Orders && field.Clash!.Orders[0]==TroopOrder.Tactics)
            throw new InvalidOperationException("当前没有待执行的军令。");
        this.session=session;
        sample=Sample;
        Start=field;
        display=field.Clash;
        if(endingDay) dayWait=new BattleController(session).HandoffBlocks(field).GetEnumerator();
        Before=SaveSlot.Pack(session);
        Context=session.Context;
        startFrame=session.Frame;
        // An intermediate frame is not a standalone battlefield prompt.
        session.Context=PlayContext.Raw;
    }

    static bool SameCombat(Battlefield start,ReadOnlySpan<byte> m)=>
        (m[0x500],m[0x501],m[0x504])==(3,3,start.EnemyTurn==start.Defending ? 0x80 : 0) &&
        m[start.EnemyTurn?0x50a:0x509]==start.EnemySlot &&
        m[start.EnemyTurn?0x509:0x50a]==start.ActiveSlot;

    internal static bool NeedsMoreFrames(Battlefield start,ReadOnlySpan<byte> m,int elapsed)
    {
        if(!SameCombat(start,m) || m[0x540] is not (1 or 2)) return false;
        if(elapsed>=Limit) throw new InvalidDataException("交战未返回军令，已恢复交战前的进度。");
        return true;
    }

    // 0E:A15F does not sample A. A4F7 calls A39D during phase 02, and
    // A183 consumes the resulting request between two squad actions.
    internal static bool RepeatedPass(ReadOnlySpan<byte> prior,ReadOnlySpan<byte> current)=>
        prior.Length==current.Length && current[0x540]==1 &&
        prior[0x57a]!=current[0x57a] &&
        prior.Slice(0x540,8).SequenceEqual(current.Slice(0x540,8)) &&
        prior.Slice(0x580,88).SequenceEqual(current.Slice(0x580,88));

    internal static bool CanRequest(Battlefield start,ReadOnlySpan<byte> m)=>
        SameCombat(start,m) && m[0x540]==2 && m[0x568]==0 && m[0x569]==0;

    void AwaitMovement(ReadOnlySpan<byte> m,ReadOnlySpan<byte> ram)
    {
        if(!SameCombat(Start,m) || m[0x540]!=1) waitForInput=false;
        if(CanRequest(Start,m)) pressUntil=Elapsed+1;
    }

    // Queue one player decision, including during initial deployment or a pause.
    // Only a live action accepts the rising edge. Never answer another prompt.
    public void RequestOrders()
    {
        Check(session);
        if(EndingDay) throw new InvalidOperationException("换日中不能更改交锋军令。");
        if(OrdersRequested) return;
        requestAt=Elapsed;
        waitForInput=false;
        session.Inspect(WatchOrders);
    }

    void WatchOrders(ReadOnlySpan<byte> m,ReadOnlySpan<byte> ram)
    {
        if(!SameCombat(Start,m)) return;
        // A periodic request may already be opening the order menu (03/00).
        // Skip only the starting confirmation, not a prompt encountered mid-opening.
        ordersReady=Elapsed>=3 && (m[0],m[1],m[0x540],m[0x541])==(0xa3,0xac,3,2);
        if(Elapsed>=3 && CanRequest(Start,m) && (m[0x83]&1)==0)
            pressUntil=Elapsed+1;
    }

    void Check(NesSession owner)
    {
        if(ended || owner!=session || session.Context!=PlayContext.Raw || session.Frame!=startFrame+Elapsed)
            throw new InvalidOperationException("当前交战已结束或进度已改变。");
    }

    public Battlefield? Step(int frames)
    {
        Check(session);
        ArgumentOutOfRangeException.ThrowIfNegative(frames);
        try
        {
            if(frames>0 && ordersReady) return FinishCombat();
            for(int i=0;i<frames;i++)
            {
                if(waitForInput) session.Inspect(AwaitMovement);
                // ADE7 closes the list and resumes combat on B. Never spend points on cancel.
                session.Step(Elapsed>=pressUntil?Pad.None:
                    Elapsed<3 && Start.Phase==BattlePhase.ClashTactics?Pad.B:Pad.A);
                Elapsed++;
                if(dayWait!=null)
                {
                    if(Elapsed<dayBoundary) continue;
                    if(dayWait.MoveNext())
                    {
                        dayBoundary+=dayWait.Current;
                        continue;
                    }
                    dayWait.Dispose();
                    session.Context=Context;
                    ended=true;
                    return new BattleController(session).FinishDay(Start);
                }
                if(OrdersRequested)
                {
                    session.Inspect(WatchOrders);
                    if(ordersReady) return FinishCombat();
                }
                if(Elapsed%4==0) session.Inspect(sample);
                if(Elapsed%Block!=0) continue;
                // Another A pulse is only valid during live movement by this same pair.
                var m=session.Memory();
                if(OrdersRequested && Elapsed<Limit && SameCombat(Start,m) && m[0x540]==3) continue;
                if(NeedsMoreFrames(Start,m,Elapsed))
                {
                    if(OrdersRequested) continue;
                    waitForInput=!legacyTiming && previousPass!=null && RepeatedPass(previousPass,m);
                    previousPass=m;
                    if(!waitForInput) pressUntil=Elapsed+3;
                    continue;
                }
                return FinishCombat();
            }
            return null;
        }
        catch
        {
            ended=true;
            SaveSlot.Load(session,Before);
            throw;
        }
    }

    Battlefield FinishCombat()
    {
        session.Context=Context;
        ended=true;
        return new BattleController(session).FinishRound(Start);
    }

    // Read the current frame in place. Only the decoded display outlives the callback.
    void Sample(ReadOnlySpan<byte> work,ReadOnlySpan<byte> ram)
    {
        WaitingAtPrompt=SameCombat(Start,work) && Elapsed>=24 && (
            (work[0],work[1],work[0x540],work[0x541])==(0xa3,0xac,3,2) ||
            Skirmish.IsDuelOffer(work) || work[0x540] is 4 or 5);
        if(!SameCombat(Start,work) || work[0x540] is not (1 or 2 or 3 or 10)) return;
        if(display?.Squads.Count==0 && work[0x540]==3) return; // previous lineup before B548
        // Some frames lie between clearing a slot and updating its other fields.
        // Keep the previous picture until the cartridge has published a coherent set.
        try
        {
            var candidate=Skirmish.Read(work,BattlePhase.ClashPause,Start.EnemyTurn);
            if(candidate.Squads.Count!=0) display=candidate;
        }
        catch(InvalidDataException) { }
    }

    // Same payload. BWH6 replays the original cadence, BWH8 includes delayed requests.
    internal static bool IsRound(ReadOnlySpan<byte> data)=>data.StartsWith("BWH6"u8) ||
        data.StartsWith("BWH8"u8) || data.StartsWith("BWHA"u8) || data.StartsWith("BWHB"u8);

    // No intermediate CPU state is accepted as a new command prompt.
    internal byte[] Pack(NesSession owner)
    {
        Check(owner);
        int header=OrdersRequested?80:72;
        var packet=new byte[header+Before.Length+32];
        (EndingDay?"BWHA"u8:OrdersRequested?"BWHB"u8:legacyTiming?"BWH6"u8:"BWH8"u8).CopyTo(packet);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4),Elapsed);
        SHA256.HashData(session.Memory(),packet.AsSpan(8,32));
        SHA256.HashData(session.Memory(0),packet.AsSpan(40,32));
        if(OrdersRequested)
        {
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(72),requestAt);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(76),legacyTiming?1:0);
        }
        Before.CopyTo(packet,header);
        SHA256.HashData(packet.AsSpan(0,packet.Length-32),packet.AsSpan(packet.Length-32));
        return packet;
    }

    internal static SlotInfo Inspect(ReadOnlySpan<byte> data)
    {
        if(data.Length<=104 || !IsRound(data) ||
            !SHA256.HashData(data[..^32]).AsSpan().SequenceEqual(data[^32..]))
            throw new InvalidDataException("交战进度已损坏。");
        bool manual=data.StartsWith("BWHB"u8);
        int elapsed=BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        if(manual && (data.Length<=112 || (uint)BinaryPrimitives.ReadInt32LittleEndian(data[72..])>(uint)elapsed ||
            BinaryPrimitives.ReadInt32LittleEndian(data[76..]) is not (0 or 1)))
            throw new InvalidDataException("改令时点无效。");
        var (frame,context,legacy)=SaveSlot.Inspect(data[(manual?80:72)..^32]);
        if(legacy || context.Scene is not (PlayScene.Battle or PlayScene.Defense) ||
            elapsed is <0 or >=Limit || frame>long.MaxValue-elapsed)
            throw new InvalidDataException("交战位置无效。");
        bool day=data.StartsWith("BWHA"u8);
        if(day && elapsed>=540+6*120+4*90) throw new InvalidDataException("换日进度无效。");
        return new(context,null,frame+elapsed,false){InRound=true,EndingDay=day};
    }

    internal static BattleRound Restore(NesSession session,ReadOnlySpan<byte> data)
    {
        var info=Inspect(data);
        bool manual=data.StartsWith("BWHB"u8);
        SaveSlot.Load(session,data[(manual?80:72)..^32]);
        var battle=new BattleController(session);
        var round=info.EndingDay ? battle.BeginEndDay() : battle.BeginRound();
        round.legacyTiming=data.StartsWith("BWH6"u8) || manual && data[76]==1;
        if(manual)
        {
            if(round.Step(BinaryPrimitives.ReadInt32LittleEndian(data[72..]))!=null)
                throw new InvalidDataException("改令早于保存位置结束。");
            round.RequestOrders();
        }
        if(round.Step((int)(info.Frame-session.Frame))!=null ||
            !SHA256.HashData(session.Memory()).AsSpan().SequenceEqual(data[8..40]) ||
            !SHA256.HashData(session.Memory(0)).AsSpan().SequenceEqual(data[40..72]))
            throw new InvalidDataException("交战进度不一致。");
        return round;
    }
}
