namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class TransferTests
{
    [Fact]
    public void CargoUsesRemainingSpaceForEachResource()
    {
        var source=new City(7,0,0,1,6560,4932,0,0,0,0,0,1,0,0,3);
        var target=source with {Id=6,Gold=9067,Rice=9999,Treasures=98};
        var limit=CargoLimit.Between(source,target);
        Assert.Equal(new CargoLimit(932,0,1),limit);
        Assert.Null(limit.Excess(932,0,1));
        Assert.StartsWith("金",limit.Excess(933,0,1));
        Assert.StartsWith("米",limit.Excess(932,1,1));
        Assert.StartsWith("宝物",limit.Excess(932,0,2));
        Assert.Equal(new CargoLimit(0,1,0),CargoLimit.Between(source,target with {Gold=9999,Rice=9998,Treasures=99}));
        Assert.Equal(new CargoLimit(6560,4932,3),CargoLimit.Between(source,target with {Gold=0,Rice=0,Treasures=0}));
    }

    [Fact]
    public void DistantFriendlyDispatchUsesOneOrderAndRestoresDrafts()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        const int player=2,source=20,near=16,distant=15;
        byte[] oldReview;
        using(var original=new NesSession(Fixture.Dll,Fixture.Rom,captureMedia:false))
        {
            var flow=new Opening(original);
            flow.NewGame(); flow.Select(player); flow.Confirm(); flow.Browse(source);
            Assert.Throws<InvalidOperationException>(()=>new TransferOrder(original,rom,distant,10,0));
            using var order=new TransferOrder(original,rom,near,10,0);
            oldReview=GameSave.Pack(original,new CommandDraft(DraftPage.DispatchReview,Destination:near,Gold:10),order);
        }

        using var hd=new NesSession(Fixture.Dll,Fixture.Rom,captureMedia:false,allowDistantDispatch:true);
        using(Assert.IsType<TransferOrder>(GameSave.Load(hd,rom,oldReview).Order)) {}
        var opening=hd.Memory(0);
        var cities=City.ReadOpening(rom,opening);
        Assert.Equal(player,cities[source].Owner);
        Assert.Equal(player,cities[distant].Owner);
        Assert.False(City.Adjacent(rom,source,distant));
        Assert.True(TransferOrder.CanTarget(rom,cities[source],cities[distant],false));
        Assert.True(TransferOrder.CanTarget(rom,cities[source],cities[distant],true));
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(hd,rom,source,10,0));
        int enemy=Array.FindIndex(cities,c=>c.Owner>=0 && c.Owner!=player);
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(hd,rom,enemy,[0]));
        int neutral=Array.FindIndex(cities,c=>c.Owner<0 && !City.Adjacent(rom,source,c.Id));
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(hd,rom,neutral,[0]));

        var before=SaveSlot.Pack(hd);
        var cargo=new CommandDraft(DraftPage.Dispatch,Destination:distant,Gold:10,Rice:20);
        Assert.Equal(cargo,GameSave.Load(hd,rom,GameSave.Pack(hd,cargo)).Draft);
        byte[] review;
        using(var order=new TransferOrder(hd,rom,distant,cargo.Gold,cargo.Rice))
            review=GameSave.Pack(hd,cargo with { Page=DraftPage.DispatchReview },order);
        Assert.Equal(before,SaveSlot.Pack(hd));
        using(var shipment=Assert.IsType<TransferOrder>(GameSave.Load(hd,rom,review).Order))
        {
            var result=shipment.Confirm();
            Assert.Equal(cities[source].Gold-10,result.Source.Gold);
            Assert.Equal(cities[source].Rice-20,result.Source.Rice);
            Assert.Equal(cities[distant].Gold+10,result.Destination.Gold);
            Assert.Equal(cities[distant].Rice+20,result.Destination.Rice);
            Assert.Equal(opening[0xf05]-1,result.OrdersLeft);
        }

        var officer=DomesticOrder.Officers(opening,source)[0];
        using var move=new TransferOrder(hd,rom,distant,[0]);
        if(move.VacatesSource) move.AcceptAbandonment();
        var moved=move.Confirm();
        var after=hd.Memory(0);
        Assert.DoesNotContain(DomesticOrder.Officers(after,source),o=>o.Id==officer.Id);
        Assert.Contains(DomesticOrder.Officers(after,distant),o=>o.Id==officer.Id && o.Troops==officer.Troops);
        Assert.Equal(opening[0xf05]-2,moved.OrdersLeft);
        Assert.Equal(Cartridge.RomHash,Cartridge.Hash(File.ReadAllBytes(Fixture.Rom)));
    }

    [Theory]
    [InlineData(0,2,5,1,38)]
    [InlineData(1,11,10,2,30)]
    [InlineData(1,11,10,0,131)]
    public void OccupyAdjacentEmptyCity(int player,int source,int destination,int row,int id)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(player);
        flow.Confirm();
        flow.Browse(source);
        var initial=s.Memory(0);
        var work=s.Memory();
        var frame=s.Frame;
        Assert.True(City.Adjacent(rom,source,destination));
        Assert.False(City.Adjacent(rom,source,source));
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(s,rom,destination,10,0));
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(s,rom,0,[row]));
        var draft=new CommandDraft(DraftPage.Dispatch,Destination:destination,Relocate:true,Mask:1<<row);
        Assert.Equal(draft,GameSave.Load(s,rom,GameSave.Pack(s,draft)).Draft);
        var invalid=GameSave.Pack(s,draft with { Relocate=false,Gold=10 });
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,invalid));
        byte[] saved;
        using(var move=new TransferOrder(s,rom,destination,[row]))
        {
            Assert.Equal(-1,move.Destination.Owner);
            saved=GameSave.Pack(s,draft with { Page=DraftPage.DispatchReview },move);
        }
        Assert.Equal(initial,s.Memory(0));
        Assert.Equal(work,s.Memory());
        Assert.Equal(frame,s.Frame);
        using var resumed=Assert.IsType<TransferOrder>(GameSave.Load(s,rom,saved).Order);
        var result=resumed.Confirm();
        Assert.Equal(player,result.Source.Owner);
        Assert.Equal(player,result.Destination.Owner);
        Assert.Equal(resumed.Orders-1,result.OrdersLeft);
        var after=s.Memory(0);
        Assert.Equal(id,Assert.Single(DomesticOrder.Officers(after,destination)).Id);
        Assert.DoesNotContain(DomesticOrder.Officers(after,source),o=>o.Id==id);
        Assert.Equal(resumed.Destination.Gold,result.Destination.Gold);
        Assert.Equal(resumed.Destination.Rice,result.Destination.Rice);
        if(Opening.RulerId(after,player)==id)
            Assert.Equal(destination,after[0xf08+after[destination*32]*8]);
        flow.Browse(destination);
        using(var inspect=new DomesticOrder(s,rom,Investment.Search,0)) Assert.Equal(destination,inspect.Source.Id);
        Assert.Equal(after,s.Memory(0));
    }

    [Fact]
    public void TwoWayWithRollback()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        var initial=s.Memory(0);
        var state=SaveSlot.Pack(s);
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(s,rom,2,100,0));
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(s,rom,14,221,0));
        using(var all=new TransferOrder(s,rom,14,[0,1,2]))
            Assert.Throws<InvalidOperationException>(()=>all.Confirm());
        using (var cancel=new TransferOrder(s,rom,14,110,10))
            Assert.Equal(250,cancel.Destination.Gold);
        using (var cancel=new TransferOrder(s,rom,14,[1])) Assert.Equal(3,cancel.Orders);
        Assert.Equal(initial,s.Memory(0));
        using (var together=new TransferOrder(s,rom,14,[1,2]))
        {
            var group=together.Confirm();
            Assert.Equal(1,group.Source.Officers);
            Assert.Equal(6,group.Destination.Officers);
        }
        SaveSlot.Load(s,state);
        using var send=new TransferOrder(s,rom,14,110,10);
        var result=send.Confirm();
        Assert.Equal(110,result.Source.Gold);
        Assert.Equal(320,result.Source.Rice);
        Assert.Equal(360,result.Destination.Gold);
        Assert.Equal(370,result.Destination.Rice);
        Assert.Throws<InvalidOperationException>(()=>send.Confirm());
        var expected=s.Memory(0);
        SaveSlot.Load(s,state);
        void A(int frames)=>flow.Advance(frames,Pad.A);
        A(120); A(120); flow.Advance(60); A(180);
        flow.Advance(30,Pad.Right); flow.Advance(30,Pad.Right); A(120); A(120);
        flow.Advance(15,Pad.Left); flow.Advance(15,Pad.Down); flow.Advance(15,Pad.Down); A(120);
        flow.Advance(30,Pad.Left); flow.Advance(30,Pad.Up);
        flow.Advance(30,Pad.Left); flow.Advance(30,Pad.Up); A(90);
        flow.Advance(30,Pad.Left); flow.Advance(30,Pad.Up); A(90); A(90); A(810); A(120);
        Assert.Equal(expected,s.Memory(0));
        using var move=new TransferOrder(s,rom,14,[1]);
        var moved=move.Confirm();
        Assert.Equal(1800,moved.Source.Soldiers);
        Assert.Equal(4000,moved.Destination.Soldiers);
        Assert.Equal(5,DomesticOrder.Officers(s.Memory(0),14).Last().Id);
        flow.Browse(14);
        var checkpoint=SaveSlot.Pack(s);
        SaveSlot.Load(s,checkpoint);
        using var reverse=new TransferOrder(s,rom,11,0,25);
        Assert.Equal(345,reverse.Confirm().Destination.Rice);
        Assert.Equal(new Calendar(189,2,1,3),Calendar.Read(s.Memory(0)));
    }

    [Theory]
    [InlineData(1,11,14)]
    [InlineData(1,11,10)]
    public void LastOrderRelocatesBeforeTurnChanges(int player,int source,int target)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(player);
        flow.Confirm();
        flow.Browse(source);
        for(int i=0;i<2;i++)
        {
            using var record=new RecordOrder(s,rom);
            Assert.Equal(2-i,record.Confirm(false).Orders);
        }
        byte initialLoyalty=s.Memory(0)[0x3c3+12*126];
        using var move=new TransferOrder(s,rom,target,[0,1,2]);
        Assert.Equal(1,move.Orders);
        move.AcceptAbandonment();
        var receipt=move.Confirm();
        Assert.Equal(0,receipt.OrdersLeft);
        if(target==14)
        {
            Assert.Equal(PlayScene.CityReport,s.Context.Scene);
            Assert.Equal(target,s.Context.City);
            var notice=CityReport.Read(s);
            Assert.Equal(target,notice.CityId);
            Assert.Equal(87,initialLoyalty);
            Assert.Equal(new CityReport.Discord(126,220,78),notice.Intrigue);
            byte[] saved=SaveSlot.Pack(s);
            CityReport.Continue(s);
            var after=s.Memory(0);
            SaveSlot.Load(s,saved);
            Assert.Equal(notice,CityReport.Read(s));
            CityReport.Continue(s);
            Assert.Equal(after,s.Memory(0));
        }
        Assert.Equal(PlayScene.Map,s.Context.Scene);
        var ram=s.Memory(0);
        Assert.Equal(new Calendar(189,2,player,3),Calendar.Read(ram));
        Assert.Equal(target,ram[0xf18]);
        Assert.Equal(131,ram[target*32+17]);
        flow.Browse(target);
        using var next=new DomesticOrder(s,rom,Investment.Land,0);
        Assert.Equal(target,next.Source.Id);
    }

    [Fact]
    public void NativeAllMoveWarningCanBeDeclinedAndMatchesAcceptedOrder()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(1); flow.Confirm(); flow.Browse(11);
        var initial=SaveSlot.Pack(s);
        using(var order=new TransferOrder(s,rom,14,[0,1,2]))
        {
            order.AcceptAbandonment();
            order.Confirm();
        }
        var final=s.Memory(0);
        long end=s.Frame;
        SaveSlot.Load(s,initial);
        void A(int frames)=>flow.Advance(frames,Pad.A);
        A(120); A(120); flow.Advance(60); A(180); A(120);
        flow.Advance(30,Pad.Right); A(120); flow.Advance(15,Pad.Left);
        flow.Advance(15,Pad.Down); flow.Advance(15,Pad.Down); A(120);
        for(int i=0;i<3;i++) { A(60); flow.Advance(30,Pad.Down); }
        A(120);
        Assert.Equal(2735,s.Frame);
        Assert.Equal(new byte[]{0x1b,0xa8,0},s.Memory()[16..19]);
        var warning=SaveSlot.Pack(s);
        var before=s.Memory(0);
        flow.Advance(120,Pad.B);
        Assert.Equal(new byte[]{0x55,0xa3},s.Memory()[16..18]);
        Assert.Equal(before,s.Memory(0));
        SaveSlot.Load(s,warning);
        A(120);
        Assert.Equal(new byte[]{0x41,0xd6,0},s.Memory()[16..19]);
        Assert.Equal(before,s.Memory(0));
        A(810); A(120);
        Assert.InRange(end-s.Frame,0,10);
        while(s.Frame<end) s.Step();
        Assert.Equal(final,s.Memory(0));
    }

    [Theory]
    [InlineData(1,11,14)]
    [InlineData(1,11,10)]
    [InlineData(0,2,5)]
    [InlineData(2,17,18)]
    public void MovingEveryoneRequiresTwoSeparateDecisions(int player,int source,int target)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(player);
        flow.Confirm();
        flow.Browse(source);
        var initial=s.Memory(0);
        var start=s.Memory();
        int count=DomesticOrder.Officers(initial,source).Length;
        var draft=new CommandDraft(DraftPage.Abandon,Destination:target,Relocate:true,Mask:(1<<count)-1);
        byte[] warning,review;
        using(var order=new TransferOrder(s,rom,target,draft.Rows))
        {
            Assert.True(order.VacatesSource && order.AwaitingAbandonment);
            Assert.Throws<InvalidOperationException>(()=>order.Confirm());
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,draft with {Page=DraftPage.DispatchReview},order));
            warning=GameSave.Pack(s,draft,order);
        }
        Assert.Equal(start,s.Memory());
        Assert.Equal(initial,s.Memory(0));
        using(var order=Assert.IsType<TransferOrder>(GameSave.Load(s,rom,warning).Order))
        {
            Assert.True(order.AwaitingAbandonment);
            order.AcceptAbandonment();
            Assert.False(order.AwaitingAbandonment);
            Assert.Throws<InvalidOperationException>(()=>order.AcceptAbandonment());
            Assert.Equal(order.Orders,s.Memory(0)[0xf05]);
            review=GameSave.Pack(s,draft with {Page=DraftPage.DispatchReview},order);
        }
        Assert.Equal(start,s.Memory());
        Assert.Equal(initial,s.Memory(0));
        using var restored=Assert.IsType<TransferOrder>(GameSave.Load(s,rom,review).Order);
        Assert.False(restored.AwaitingAbandonment);
        var result=restored.Confirm();
        Assert.Equal(-1,result.Source.Owner);
        Assert.Equal(0,result.Source.Officers);
        Assert.Equal(restored.Source.Gold,result.Source.Gold);
        Assert.Equal(restored.Source.Rice,result.Source.Rice);
        Assert.Equal(restored.Source.Reserve,result.Source.Reserve);
        Assert.Equal(player,result.Destination.Owner);
        Assert.Equal(restored.Destination.Officers+count,result.Destination.Officers);
        Assert.Equal(restored.Orders-1,result.OrdersLeft);
        flow.Browse(target);
        using var next=new DomesticOrder(s,rom,Investment.Search,0);
        Assert.Equal(target,next.Source.Id);
    }

    [Theory]
    [InlineData(1,11,14)]
    [InlineData(2,15,16)]
    [InlineData(3,4,1)]
    [InlineData(4,7,6)]
    [InlineData(5,26,27)]
    [InlineData(6,12,8)]
    public void DifferentFactions(int player,int source,int target)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(player);
        flow.Confirm();
        flow.Browse(source);
        using var send=new TransferOrder(s,rom,target,10,0);
        Assert.Equal(send.Source.Gold-10,send.Confirm().Source.Gold);
        using var move=new TransferOrder(s,rom,target,[1]);
        Assert.Equal(move.Destination.Officers+1,move.Confirm().Destination.Officers);
    }
}
