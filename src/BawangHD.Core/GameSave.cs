using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BawangHD;

public enum DraftPage : byte
{
    Order=1, Review, Military, Allocate, Dispatch, DispatchReview, Target, March, Supplies, MarchReview, Record, Search,
    Market, MarketReview, Roster, Abandon, Award, AwardReview, Gift, GiftReview, Relief, ReliefReview,
    Academy, AcademyReview, Clinic, ClinicReview, Sale, SaleReview, Armory, Wares, Purchase,
    Appoint, ScoutReview, ScoutMap, ScoutReport, Diplomacy, AllianceReview, AllianceTerms,
    DiscordMap, DiscordTarget, DiscordAgent, DiscordReview, RecruitMap, RecruitTarget, RecruitAgent, RecruitReview,
    MonthAdvance
}

public sealed record CommandDraft(DraftPage Page, Investment Investment=Investment.Land, int First=0,
    int Officer=-1, int Hundreds=1, int Destination=-1, bool Relocate=false, int Gold=0, int Rice=0,
    int Mask=0, int Focus=-1, int Treasures=0, bool Sell=false, int Quantity=0, int RosterRow=-1)
{
    internal bool IsMarket=>Page is DraftPage.Market or DraftPage.MarketReview;
    public bool Recruiting=>Page is DraftPage.RecruitMap or DraftPage.RecruitTarget or DraftPage.RecruitAgent or DraftPage.RecruitReview;
    internal Facility Service=>Page is DraftPage.Clinic or DraftPage.ClinicReview ? Facility.Clinic : Facility.Academy;
    internal bool Extended=>IsMarket || Treasures!=0;
    internal bool ForOfficer=>Page is DraftPage.Award or DraftPage.AwardReview or DraftPage.Gift or DraftPage.GiftReview;
    internal bool Gift=>Page is DraftPage.Gift or DraftPage.GiftReview;
    internal bool ValidRosterRoute=>RosterRow==-1 ? Page is not (DraftPage.Roster or DraftPage.Appoint) && !ForOfficer :
        RosterRow is >=0 and <10 && !Extended && (Page switch
        {
            DraftPage.Roster or DraftPage.Appoint=>this==new CommandDraft(Page,Focus:Focus,RosterRow:RosterRow),
            DraftPage.Award or DraftPage.AwardReview or DraftPage.Gift or DraftPage.GiftReview=>
                this==new CommandDraft(Page,Gold:Gold,Focus:Focus,RosterRow:RosterRow) && (Gift?Gold==0:Gold>0),
            DraftPage.Review or DraftPage.Search=>Officer==RosterRow && First==Officer/5*5,
            DraftPage.Target or DraftPage.March or DraftPage.Supplies or DraftPage.MarchReview=>true,
            _=>false
        });
    public int[] Rows=>Enumerable.Range(0,10).Where(i=>(Mask&(1<<i))!=0).ToArray();
    internal Type? OrderType=>Page switch
    {
        DraftPage.Review or DraftPage.Search=>typeof(DomesticOrder),
        DraftPage.Allocate=>typeof(RecruitOrder),
        DraftPage.AwardReview or DraftPage.GiftReview or DraftPage.ReliefReview=>typeof(RewardOrder),
        DraftPage.DispatchReview or DraftPage.Abandon=>typeof(TransferOrder),
        DraftPage.MarchReview=>typeof(ExpeditionOrder),
        DraftPage.Record or DraftPage.MonthAdvance=>typeof(RecordOrder),
        DraftPage.Market or DraftPage.MarketReview=>typeof(MarketOrder),
        DraftPage.AcademyReview or DraftPage.ClinicReview=>typeof(ServiceOrder),
        DraftPage.SaleReview=>typeof(TreasureSale),
        DraftPage.Purchase=>typeof(PurchaseOrder),
        DraftPage.Appoint=>typeof(GovernorOrder),
        DraftPage.AllianceReview or DraftPage.AllianceTerms=>typeof(AllianceOrder),
        DraftPage.DiscordReview or DraftPage.RecruitReview=>typeof(SchemeOrder),
        DraftPage.ScoutReview or DraftPage.ScoutMap or DraftPage.ScoutReport=>typeof(ScoutOrder),
        _=>null
    };

    internal void Validate(City[] cities,PlayContext context,ReadOnlySpan<byte> rom,byte[] ram,bool allowDistantDispatch=false)
    {
        if (context.Scene!=PlayScene.Map || !Enum.IsDefined(Page) || !Enum.IsDefined(Investment))
            throw new InvalidDataException("未识别的指令存档。");
        var city=cities[context.City];
        bool target=Destination is >=0 and <30 && Destination!=city.Id;
        bool valid=Page switch
        {
            DraftPage.Roster=>Focus==-1 || Focus==RosterRow ||
                Focus>=city.Officers && Focus<=city.Officers+8,
            DraftPage.Appoint=>GovernorOrder.Available(ram,city) && RosterRow<city.Officers,
            DraftPage.DiscordMap or DraftPage.RecruitMap or DraftPage.DiscordTarget or DraftPage.RecruitTarget or
            DraftPage.DiscordAgent or DraftPage.RecruitAgent or DraftPage.DiscordReview or DraftPage.RecruitReview=>
                this==new CommandDraft(Page,First:First,Officer:Officer,Destination:Destination,Focus:Focus) &&
                (!Recruiting || city.Officers<10) &&
                (Page is DraftPage.DiscordMap or DraftPage.RecruitMap ? Destination==-1 && First==0 && Officer==-1 :
                target && cities[Destination].Owner>=0 && cities[Destination].Owner!=city.Owner &&
                (Page is DraftPage.DiscordTarget or DraftPage.RecruitTarget ? First==0 && Officer==-1 :
                SchemeOrder.Eligible(ram,city,cities[Destination],First) &&
                (Page is DraftPage.DiscordAgent or DraftPage.RecruitAgent ? Officer==-1 : (uint)Officer<city.Officers))),
            DraftPage.Diplomacy or DraftPage.AllianceReview or DraftPage.AllianceTerms=>
                this==new CommandDraft(Page,First:First,Officer:Officer,Focus:Focus) &&
                AllianceOrder.Eligible(ram,ram[city.Id*32],First) &&
                (Page==DraftPage.Diplomacy ? Officer==-1 :
                    AllianceOrder.Duration(ram,ram[city.Id*32],First)>0 ?
                    Page==DraftPage.AllianceReview && Officer==-1 : Officer>=0 && Officer<city.Officers),
            DraftPage.ScoutReview or DraftPage.ScoutMap or DraftPage.ScoutReport=>
                this==new CommandDraft(Page,Destination:Destination,Focus:Focus,Hundreds:Hundreds) && Hundreds is >=0 and <=100 &&
                (Page switch
                {
                    DraftPage.ScoutReport=>Destination is >=0 and <30 && cities[Destination].Owner>=0,
                    DraftPage.ScoutReview=>Destination==-1 || target && cities[Destination].Owner>=0 &&
                        cities[Destination].Owner!=city.Owner,
                    _=>Destination==-1
                }),
            DraftPage.Award or DraftPage.AwardReview or DraftPage.Gift or DraftPage.GiftReview=>
                ValidRosterRoute && RosterRow<city.Officers &&
                RewardOrder.CanAward(city,RewardOrder.Loyalty(ram,ram[city.Id*32+17+RosterRow])) &&
                (Gift ? city.Treasures>0 : RewardOrder.ValidAmount(Gold,city.Gold)),
            DraftPage.Relief or DraftPage.ReliefReview=>
                this==new CommandDraft(Page,Investment,First,Gold:Gold,Rice:Rice,Focus:Focus) &&
                (First==0 || First==5 && city.Officers>5) && RewardOrder.CanRelieve(city) &&
                RewardOrder.ValidAmount(Gold,city.Gold) && RewardOrder.ValidAmount(Rice,city.Rice) &&
                (Page==DraftPage.Relief || Gold+Rice>0),
            DraftPage.Order=>First==0 || First==5 && city.Officers>5,
            DraftPage.Armory=>this==new CommandDraft(Page,Focus:Focus) && CityFacilities.Has(rom,city.Id,Facility.Armory),
            DraftPage.Wares or DraftPage.Purchase=>this==new CommandDraft(Page,First:First,Officer:Officer,Focus:Focus) &&
                Officer>=0 && Officer<city.Officers && CityFacilities.Has(rom,city.Id,Facility.Armory) &&
                First is >=0 and <16 && (Page==DraftPage.Purchase || First%4==0),
            DraftPage.Academy or DraftPage.Clinic or DraftPage.AcademyReview or DraftPage.ClinicReview=>
                this==new CommandDraft(Page,Officer:Officer,Focus:Focus) && CityFacilities.Has(rom,city.Id,Service) &&
                (OrderType==null ? Officer==-1 : Officer>=0 && Officer<city.Officers),
            DraftPage.Sale or DraftPage.SaleReview=>this==new CommandDraft(Page,Focus:Focus,Treasures:Treasures) &&
                Treasures>0 && CityFacilities.Has(rom,city.Id,Facility.Merchant),
            DraftPage.Review=>Officer>=0 && Officer<city.Officers,
            DraftPage.Search=>Investment==Investment.Search && Officer>=0 && Officer<city.Officers &&
                First==Officer/5*5,
            DraftPage.Military or DraftPage.Allocate=>Hundreds is >=0 and <=100,
            DraftPage.Dispatch or DraftPage.DispatchReview or DraftPage.Abandon=>target &&
                TransferOrder.CanTarget(rom,city,cities[Destination],Relocate,allowDistantDispatch) &&
                (Page!=DraftPage.Abandon || Relocate && Mask!=0 && Rows.Length==city.Officers) &&
                (Page!=DraftPage.DispatchReview || (Relocate ? Mask!=0 : Gold+Rice+Treasures>0)),
            DraftPage.Market or DraftPage.MarketReview=>this==new CommandDraft(Page,Focus:Focus,Sell:Sell,Quantity:Quantity)
                && (Page==DraftPage.Market || Quantity>0),
            DraftPage.Target=>city.Officers>0,
            DraftPage.Record or DraftPage.MonthAdvance=>this==new CommandDraft(Page,Focus:Focus),
            DraftPage.March or DraftPage.Supplies or DraftPage.MarchReview=>target &&
                ExpeditionOrder.CanTarget(rom,ram,city,cities[Destination]) && Rows.Length<=city.Officers &&
                (Mask==0 ? Page==DraftPage.March && Officer==-1 : Rows.Contains(Officer)),
            _=>false
        };
        if (!valid || !ValidRosterRoute || RosterRow>=city.Officers || city.Owner!=context.Ruler ||
            Gold<0 || Gold>city.Gold || Rice<0 || Rice>city.Rice ||
            Treasures>city.Treasures || Treasures!=0 && Page is not (DraftPage.Dispatch or DraftPage.DispatchReview or
                DraftPage.Abandon or DraftPage.Sale or DraftPage.SaleReview) ||
            !IsMarket && (Sell || Quantity!=0) ||
            Mask<0 || Mask>=(1<<city.Officers) || Focus is < -1 or >64)
            throw new InvalidDataException("存档中的城池、部队或物资不匹配。");
    }

    internal CityOrder? Prepare(NesSession s,byte[] rom)=>Page switch
    {
        DraftPage.Review or DraftPage.Search=>new DomesticOrder(s,rom,Investment,Officer),
        DraftPage.Record or DraftPage.MonthAdvance=>new RecordOrder(s,rom),
        DraftPage.Allocate=>new RecruitOrder(s,rom,Hundreds),
        DraftPage.AwardReview or DraftPage.GiftReview=>RewardOrder.Award(s,rom,RosterRow,Gold,Gift),
        DraftPage.ReliefReview=>RewardOrder.Relief(s,rom,Gold,Rice),
        DraftPage.DispatchReview or DraftPage.Abandon when Relocate=>new TransferOrder(s,rom,Destination,Rows),
        DraftPage.DispatchReview=>new TransferOrder(s,rom,Destination,Gold,Rice,Treasures),
        DraftPage.Market=>new MarketOrder(s,rom,Sell),
        DraftPage.MarketReview=>new MarketOrder(s,rom,Sell,Quantity),
        DraftPage.AcademyReview or DraftPage.ClinicReview=>new ServiceOrder(s,rom,Service,Officer),
        DraftPage.SaleReview=>new TreasureSale(s,rom,Treasures),
        DraftPage.Purchase=>new PurchaseOrder(s,rom,Officer,First/4,First%4),
        DraftPage.Appoint=>new GovernorOrder(s,rom,RosterRow),
        DraftPage.AllianceReview or DraftPage.AllianceTerms=>new AllianceOrder(s,rom,First,Officer),
        DraftPage.DiscordReview or DraftPage.RecruitReview=>new SchemeOrder(s,rom,Recruiting,Destination,First,Officer),
        DraftPage.ScoutReview=>new ScoutOrder(s,rom,Destination),
        DraftPage.ScoutMap or DraftPage.ScoutReport=>new ScoutOrder(s,rom),
        DraftPage.MarchReview=>new ExpeditionOrder(s,rom,Destination,Rows,Officer,Gold,Rice),
        _=>null
    };
}

public readonly record struct MusicPosition(Theme Theme,int Sample)
{
    internal void Validate()
    {
        if(Enum.IsDefined(Theme) && Sample>=0 && Sample<MusicTrack.SampleCount(Theme)) return;
        throw new InvalidDataException("存档中的音乐位置无效。");
    }
}

public sealed record ResumedGame(CommandDraft? Draft,CityOrder? Order,bool Backup=false)
{
    public BattleRound? Round { get; init; }
    public MusicPosition? Music { get; init; }
}
public enum SaveKind : byte { Manual, Quick, Month, March, Defense, Suspend }

public readonly record struct SaveSummary(SaveKind Kind,int Year,int Month,byte Leader)
{
    internal bool Valid=>Enum.IsDefined(Kind) && Year is >=189 and <=355 && Month is >=1 and <=12 &&
        (Leader<237 || Leader==255);

    internal static SaveSummary From(NesSession s,SaveKind kind,BattleRound? round=null)
    {
        var ram=s.Memory(0);
        return new(kind,ram[0xf00]+100,ram[0xf01]+1,Opening.RulerId(ram,(round?.Context??s.Context).Ruler));
    }
}

public readonly record struct SlotInfo(PlayContext Context,DraftPage? Draft,long Frame,bool Legacy)
{
    public SaveSummary? Summary { get; init; }
    public bool InRound { get; init; }
    public bool EndingDay { get; init; }
    public PlayScene? HandoffFrom { get; init; }
    public MusicPosition? Music { get; init; }
}

/// <summary>City commands and roster selection wrap normal BWH2 snapshots.</summary>
public static class GameSave
{
    // Keep the date and ruler with the snapshot through atomic replacement and
    // backup rotation. Rewind and command anchors retain their original layout.
    internal static byte[] Dated(byte[] state,SaveSummary summary)
    {
        if(!summary.Valid || state.Length>MaxBytes-40 || state.AsSpan().StartsWith("BWHC"u8))
            throw new InvalidDataException("存档摘要无效。");
        var packet=new byte[state.Length+40];
        "BWHC"u8.CopyTo(packet);
        packet[4]=(byte)summary.Kind;
        packet[5]=(byte)(summary.Year-100);
        packet[6]=(byte)summary.Month;
        packet[7]=summary.Leader;
        state.CopyTo(packet,8);
        SHA256.HashData(packet.AsSpan(0,packet.Length-32),packet.AsSpan(packet.Length-32));
        return packet;
    }

    static SaveSummary? ReadSummary(ref ReadOnlySpan<byte> data)
    {
        if(!data.StartsWith("BWHC"u8)) return null;
        if(data.Length<44 || data.Length>MaxBytes ||
            !SHA256.HashData(data[..^32]).AsSpan().SequenceEqual(data[^32..]))
            throw new InvalidDataException("存档摘要损坏。");
        var summary=new SaveSummary((SaveKind)data[4],data[5]+100,data[6],data[7]);
        if(!summary.Valid) throw new InvalidDataException("无法识别存档日期或君主。");
        data=data[8..^32];
        return summary;
    }

    public static void WriteSlot(NesSession s,string file,SaveKind kind,CommandDraft? draft=null,
                                 CityOrder? order=null,BattleRound? round=null,MusicPosition? music=null)
    {
        ValidateSelection(s,draft,order);
        var state=Pack(s,draft,order,round,music);
        if((round?.Context??s.Context).Ruler>=0) state=Dated(state,SaveSummary.From(s,kind,round));
        SaveSlot.WritePacked(state,file);
    }

    const int BaseHeader=22, ExtendedHeader=26, RosterHeader=23, MaxBytes=9*1024*1024;
    public static byte[] Pack(NesSession s,CommandDraft? draft=null,CityOrder? order=null,BattleRound? round=null,
                              MusicPosition? music=null)
    {
        var state=PackState(s,draft,order,round);
        return music.HasValue?WithMusic(state,music.Value):state;
    }

    internal static byte[] WithMusic(ReadOnlySpan<byte> state,MusicPosition music)
    {
        music.Validate();
        if(state.Length<4 || state.Length>MaxBytes-41 || state.StartsWith("BWH7"u8))
            throw new InvalidDataException("音乐存档结构无效。");
        var bytes=new byte[9+state.Length+32];
        "BWH7"u8.CopyTo(bytes);
        bytes[4]=(byte)music.Theme;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(5),music.Sample);
        state.CopyTo(bytes.AsSpan(9));
        SHA256.HashData(bytes.AsSpan()[..^32],bytes.AsSpan()[^32..]);
        return bytes;
    }

    internal static MusicPosition? ReadMusic(ReadOnlySpan<byte> bytes)
    {
        if(!bytes.StartsWith("BWH7"u8)) return null;
        if(bytes.Length<45 || bytes.Length>MaxBytes || bytes[9..].StartsWith("BWH7"u8) ||
            !SHA256.HashData(bytes[..^32]).AsSpan().SequenceEqual(bytes[^32..]))
            throw new InvalidDataException("音乐存档已损坏。");
        var position=new MusicPosition((Theme)bytes[4],BinaryPrimitives.ReadInt32LittleEndian(bytes[5..]));
        position.Validate();
        return position;
    }

    static byte[] PackState(NesSession s,CommandDraft? draft,CityOrder? order,BattleRound? round)
    {
        if(round!=null)
        {
            if(draft!=null || order!=null) throw new InvalidDataException("交战与城内命令冲突。");
            return round.Pack(s);
        }
        if (draft?.OrderType!=order?.GetType() || draft!=null && s.Context.Scene!=PlayScene.Map ||
            draft is { ValidRosterRoute:false } ||
            order is RecordOrder month && month.Advancing!=(draft!.Page==DraftPage.MonthAdvance) ||
            order is DomesticOrder domestic && !domestic.Matches(draft!) ||
            order is ServiceOrder service && (service.Service!=draft!.Service || service.Row!=draft.Officer) ||
            order is TreasureSale sale && sale.Quantity!=draft!.Treasures ||
            order is GovernorOrder governor && governor.Row!=draft!.RosterRow ||
            order is SchemeOrder scheme && (scheme.Recruit!=draft!.Recruiting || scheme.Target.Id!=draft.Destination ||
                scheme.TargetRow!=draft.First || scheme.AgentRow!=draft.Officer) ||
            order is AllianceOrder alliance && (alliance.Faction!=draft!.First || alliance.EnvoyRow!=draft.Officer ||
                alliance.Offered!=(draft.Page==DraftPage.AllianceTerms)) ||
            order is ScoutOrder scout && (scout.Target!=draft!.Destination || scout.Paid!=(draft.Page!=DraftPage.ScoutReview)) ||
            order is PurchaseOrder purchase && (purchase.Row!=draft!.Officer ||
                purchase.Item.Category*4+purchase.Slot!=draft.First) ||
            order is RewardOrder reward && (reward.Row!=draft!.RosterRow || reward.Gold!=draft.Gold ||
                reward.Rice!=draft.Rice || reward.Treasure!=draft.Gift) ||
            order is TransferOrder transfer && transfer.AwaitingAbandonment!=(draft!.Page==DraftPage.Abandon) ||
            draft is { IsMarket:false } && (draft.Sell || draft.Quantity!=0) ||
            order is MarketOrder market && (market.Sell!=draft!.Sell || draft.Quantity>market.Limit ||
                market.Quantity!=(draft.Page==DraftPage.Market?0:draft.Quantity)))
            throw new InvalidDataException("界面与指令状态不一致。");
        if(order is RecordOrder { HandoffStart:{} anchor } handoff)
        {
            if(draft!=new CommandDraft(DraftPage.MonthAdvance,Focus:draft!.Focus))
                throw new InvalidDataException("最后一令的界面状态无效。");
            return PackHandoff(handoff.BeforeOrder(),anchor,SaveSlot.Pack(s),draft.Focus);
        }
        var state=SaveSlot.Pack(s);
        if (draft==null) return state;
        var initial=order?.BeforeOrder() ?? [];
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(draft.RosterRow>=0 ? "BWH5"u8 : draft.Extended ? "BWH4"u8 : "BWH3"u8);
        writer.Write((byte)draft.Page);
        writer.Write((byte)draft.Investment);
        writer.Write(checked((byte)draft.First));
        writer.Write(checked((sbyte)draft.Officer));
        writer.Write(checked((byte)draft.Hundreds));
        writer.Write(checked((sbyte)draft.Destination));
        writer.Write(draft.Relocate);
        writer.Write(checked((ushort)draft.Gold));
        writer.Write(checked((ushort)draft.Rice));
        writer.Write(checked((ushort)draft.Mask));
        writer.Write(checked((sbyte)draft.Focus));
        writer.Write(initial.Length);
        if (draft.RosterRow>=0) writer.Write((byte)draft.RosterRow);
        if (draft.Extended)
        {
            writer.Write(checked((byte)draft.Treasures));
            writer.Write(draft.Sell);
            writer.Write(checked((ushort)draft.Quantity));
        }
        writer.Write(initial);
        writer.Write(state);
        writer.Write(SHA256.HashData(stream.GetBuffer().AsSpan(0,(int)stream.Length)));
        return stream.ToArray();
    }

    // The prior player decision is for undo. Only the two later snapshots participate
    // in replay so that a paid command (including its random draws) never runs twice.
    const int HandoffHeader=13;
    internal static byte[] PackHandoff(byte[] prior,byte[] anchor,byte[] current,int focus)
    {
        var data=new byte[HandoffHeader+prior.Length+anchor.Length+current.Length+32];
        "BWH9"u8.CopyTo(data);
        data[4]=(byte)(focus+1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(5),prior.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(9),anchor.Length);
        prior.CopyTo(data,HandoffHeader);
        anchor.CopyTo(data,HandoffHeader+prior.Length);
        current.CopyTo(data,HandoffHeader+prior.Length+anchor.Length);
        SHA256.HashData(data.AsSpan()[..^32],data.AsSpan()[^32..]);
        _=InspectHandoff(data);
        return data;
    }

    static (SlotInfo Info,int Anchor,int Current) InspectHandoff(ReadOnlySpan<byte> data)
    {
        if(data.Length<=HandoffHeader+32 || data.Length>MaxBytes || data[4]>4 ||
            !SHA256.HashData(data[..^32]).AsSpan().SequenceEqual(data[^32..]))
            throw new InvalidDataException("回合交接存档已损坏。");
        int first=BinaryPrimitives.ReadInt32LittleEndian(data[5..]);
        int second=BinaryPrimitives.ReadInt32LittleEndian(data[9..]);
        if(first<=0 || second<=0 || (long)first+second+HandoffHeader+32>=data.Length)
            throw new InvalidDataException("回合交接存档长度异常。");
        int anchor=HandoffHeader+first,current=anchor+second;
        var prior=SaveSlot.Inspect(data[HandoffHeader..anchor]);
        var start=SaveSlot.Inspect(data[anchor..current]);
        var now=SaveSlot.Inspect(data[current..^32]);
        // A transfer may change the selected city, never the human ruler.
        if(prior.Context.Scene is not (PlayScene.Map or PlayScene.CityReport or PlayScene.DefenseReport or
            PlayScene.Regroup or PlayScene.Succession or PlayScene.Battle) || start.Context.Scene!=PlayScene.Map ||
            prior.Context.Ruler!=start.Context.Ruler || start.Context!=now.Context ||
            start.Frame<=prior.Frame || now.Frame<start.Frame || now.Frame-start.Frame>200000)
            throw new InvalidDataException("回合交接的帧或城池无效。");
        return (new(now.Context,DraftPage.MonthAdvance,now.Frame,false){HandoffFrom=prior.Context.Scene},anchor,current);
    }

    static ResumedGame RestoreHandoff(NesSession s,byte[] rom,ReadOnlySpan<byte> data)
    {
        var (info,anchor,current)=InspectHandoff(data);
        var rollback=data[HandoffHeader..anchor].ToArray();
        SaveSlot.Load(s,rollback);
        var origin=s.Context.Scene==PlayScene.Map ? null : new TurnOrigin(s,rollback);
        var start=origin?.Ram ?? s.Memory(0);
        SaveSlot.Load(s,data[anchor..current]);
        var order=new RecordOrder(s,rom,rollback,start,origin);
        if(!order.Advancing || order.StepMonth((int)(info.Frame-s.Frame)))
            throw new InvalidDataException("交接已结束。");
        var work=s.Memory();
        var ram=s.Memory(0);
        SaveSlot.Load(s,data[current..^32]);
        if(!work.AsSpan().SequenceEqual(s.Memory()) || !ram.AsSpan().SequenceEqual(s.Memory(0)))
            throw new InvalidDataException("无法重现交接进度。");
        return new(new(DraftPage.MonthAdvance,Focus:data[4]-1),order);
    }

    static (CommandDraft? Draft,int Previous,int Size) HeaderOf(ReadOnlySpan<byte> data)
    {
        bool extended=data.StartsWith("BWH4"u8);
        bool roster=data.StartsWith("BWH5"u8);
        if (!roster && !extended && !data.StartsWith("BWH3"u8)) return (null,0,0);
        int size=roster?RosterHeader:extended?ExtendedHeader:BaseHeader;
        if (data.Length<=size+32 || data.Length>MaxBytes || data[10]>1 || extended && data[23]>1 ||
            !SHA256.HashData(data[..^32]).AsSpan().SequenceEqual(data[^32..]))
            throw new InvalidDataException("指令存档已损坏。");
        var d=new CommandDraft((DraftPage)data[4],(Investment)data[5],data[6],(sbyte)data[7],data[8],
            (sbyte)data[9],data[10]!=0,BinaryPrimitives.ReadUInt16LittleEndian(data[11..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[13..]),BinaryPrimitives.ReadUInt16LittleEndian(data[15..]),
            (sbyte)data[17],extended?data[22]:0,extended && data[23]!=0,
            extended?BinaryPrimitives.ReadUInt16LittleEndian(data[24..]):0,roster?data[22]:-1);
        int previous=BinaryPrimitives.ReadInt32LittleEndian(data[18..]);
        if (!Enum.IsDefined(d.Page) || !d.ValidRosterRoute || d.Extended!=extended || previous<0 || previous>=data.Length-size-32 ||
            (d.OrderType!=null)!=(previous>0)) throw new InvalidDataException("指令存档长度错误。");
        return (d,previous,size);
    }

    static byte[] ReadFile(string file)
    {
        using var stream=File.OpenRead(file);
        if (stream.Length>MaxBytes) throw new InvalidDataException("存档过大。");
        var bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static SlotInfo Inspect(string file)=>InspectPacket(ReadFile(file));

    internal static SlotInfo InspectPacket(ReadOnlySpan<byte> bytes)
    {
        var summary=ReadSummary(ref bytes);
        var music=ReadMusic(bytes);
        return InspectState(music.HasValue?bytes[9..^32]:bytes) with {Music=music,Summary=summary};
    }

    static SlotInfo InspectState(ReadOnlySpan<byte> bytes)
    {
        if(BattleRound.IsRound(bytes)) return BattleRound.Inspect(bytes);
        if(bytes.StartsWith("BWH9"u8)) return InspectHandoff(bytes).Info;
        var (draft,previous,size)=HeaderOf(bytes);
        var (frame,context,legacy)=SaveSlot.Inspect(draft==null?bytes:bytes[(size+previous)..^32]);
        if (previous>0) _=SaveSlot.Inspect(bytes.Slice(size,previous));
        return new(context,draft?.Page,frame,legacy);
    }

    public static void Write(NesSession s,string file,CommandDraft? draft=null,CityOrder? order=null,BattleRound? round=null,
                             MusicPosition? music=null)
    {
        ValidateSelection(s,draft,order);
        SaveSlot.WritePacked(Pack(s,draft,order,round,music),file);
    }

    // Editable selections still point at the original map. Paid transactions
    // are checked against their own pre-command snapshot on replay.
    static void ValidateSelection(NesSession s,CommandDraft? draft,CityOrder? order)
    {
        if(draft==null || order!=null) return;
        var ram=s.Memory(0);
        draft.Validate(City.ReadOpening(s.Rom,ram),s.Context,s.Rom,ram,s.AllowsDistantDispatch);
    }

    // Keep a failed replay from displacing a known good backup across restarts.
    // Saving must never replay a command in the live session.
    internal static bool CanRotate(string file)
    {
        var bytes=ReadFile(file);
        _=InspectPacket(bytes);
        string marker=file+".rejected";
        if(!File.Exists(marker)) return true;
        using var stream=File.OpenRead(marker);
        Span<byte> digest=stackalloc byte[32];
        if(stream.Length!=digest.Length) return false;
        stream.ReadExactly(digest);
        return !digest.SequenceEqual(SHA256.HashData(bytes));
    }

    static ResumedGame ReadPrimary(NesSession s,byte[] rom,string file)
    {
        var bytes=ReadFile(file);
        try { return Load(s,rom,bytes); }
        catch(InvalidDataException)
        {
            try
            {
                // Structural failures already block rotation, including truncation.
                _=InspectPacket(bytes);
                File.WriteAllBytes(file+".rejected",SHA256.HashData(bytes));
            }
            catch(Exception e) when(e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // A read-only directory must still allow recovery from backup.
            }
            throw;
        }
    }

    // A sharing violation or access denial must never silently select an older save.
    static (T Value,bool Backup) ReadSlot<T>(string file,bool backupOnly,Func<string,T> read)
    {
        if(!backupOnly)
        {
            try { return (read(file),false); }
            catch(Exception e) when ((e is InvalidDataException or FileNotFoundException) && File.Exists(file+".bak")) {}
        }
        return (read(file+".bak"),true);
    }

    public static (SlotInfo Info,bool Backup) InspectSlot(string file,bool backupOnly=false)=>
        ReadSlot(file,backupOnly,Inspect);

    public static ResumedGame Read(NesSession s,byte[] rom,string file)
    {
        var (game,backup)=ReadSlot(file,false,path=>path==file?ReadPrimary(s,rom,path):Load(s,rom,ReadFile(path)));
        return game with {Backup=backup};
    }

    public static ResumedGame ReadBackup(NesSession s,byte[] rom,string file)=>
        Load(s,rom,ReadFile(file+".bak")) with { Backup=true };

    public static ResumedGame Load(NesSession s,byte[] rom,ReadOnlySpan<byte> data)
    {
        _=ReadSummary(ref data);
        var music=ReadMusic(data);
        return LoadState(s,rom,music.HasValue?data[9..^32]:data) with {Music=music};
    }

    static ResumedGame LoadState(NesSession s,byte[] rom,ReadOnlySpan<byte> data)
    {
        var (draft,previous,size)=HeaderOf(data);
        var backup=SaveSlot.Pack(s);
        try
        {
            if(BattleRound.IsRound(data)) return new(null,null){Round=BattleRound.Restore(s,data)};
            if(data.StartsWith("BWH9"u8)) return RestoreHandoff(s,rom,data);
            if (draft==null)
            {
                SaveSlot.Load(s,data);
                if (s.Context.Scene==PlayScene.Raw) throw new InvalidDataException("没有可恢复的界面。");
                if (s.Context.Scene==PlayScene.Selection) _=new Opening(s).Cursor;
                return new(null,null);
            }
            var current=data[(size+previous)..^32];
            SaveSlot.Load(s,previous>0 ? data.Slice(size,previous) : current);
            var context=s.Context;
            var initialRam=s.Memory(0);
            draft.Validate(City.ReadOpening(rom,initialRam),context,rom,initialRam,s.AllowsDistantDispatch);
            var order=draft.Prepare(s,rom);
            if(order is TransferOrder { AwaitingAbandonment:true } move && draft.Page==DraftPage.DispatchReview)
                move.AcceptAbandonment();
            if (order is MarketOrder market && draft.Quantity>market.Limit)
                throw new InvalidDataException("存档中的交易量超过市集上限。");
            if (draft.Page==DraftPage.Search) ((DomesticOrder)order!).Explore();
            if (draft.Page==DraftPage.AllianceTerms && ((AllianceOrder)order!).Send()!=AllianceResult.Offered)
                throw new InvalidDataException("无法核对盟约条件。");
            if (order!=null)
            {
                if(draft.Page==DraftPage.MonthAdvance && order is RecordOrder record)
                {
                    // Recreate the suspended input stream from the first confirmation.
                    // The embedded current snapshot must match both memory regions at the exact frame.
                    long target=SaveSlot.Inspect(current).Frame;
                    if(target<s.Frame || target-s.Frame>200000)
                        throw new InvalidDataException("月末帧数异常。");
                    record.BeginMonth();
                    if(record.StepMonth((int)(target-s.Frame)))
                        throw new InvalidDataException("月末结算已结束。");
                }
                // Rebuild private transaction data, then resume the exact simulator frame.
                long frame=s.Frame;
                var work=s.Memory();
                var ram=s.Memory(0);
                SaveSlot.Load(s,current);
                if (s.Context!=context || s.Frame<frame) throw new InvalidDataException("指令快照不匹配。");
                if (order is RecruitOrder recruitment) recruitment.ResumeAllocation(ram);
                else if(order is ScoutOrder scout && draft.Page!=DraftPage.ScoutReview) scout.Resume(ram,draft.Destination);
                else if (s.Frame!=frame || !work.AsSpan().SequenceEqual(s.Memory()) || !ram.AsSpan().SequenceEqual(s.Memory(0)))
                    throw new InvalidDataException("无法重现核对指令时的状态。");
            }
            return new(draft,order);
        }
        catch(Exception e)
        {
            SaveSlot.Load(s,backup);
            if (e is ArgumentException or InvalidOperationException)
                throw new InvalidDataException("指令无法恢复。",e);
            throw;
        }
    }
}
