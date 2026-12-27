namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class RewardTests
{
    [Fact]
    public void AwardCapUsesActualIncrement()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        using var shipment=new TransferOrder(s,rom,14,210,300);
        shipment.Confirm();
        flow.Browse(14);
        using var award=RewardOrder.Award(s,rom,0,100);
        Assert.Equal(89,award.Previous);
        Assert.Equal(12,s.Memory()[0x42c]);
        Assert.Equal(99,award.Confirm().Current);
        Assert.Equal(99,RewardOrder.Loyalty(s.Memory(0),130));
    }

    [Fact]
    public void NinetyCannotReceiveGold()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(3);
        flow.Confirm();
        flow.Browse(4);
        Assert.Equal(90,RewardOrder.Loyalty(s.Memory(0),167));
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Award(s,rom,3,10));
    }

    [Fact]
    public void ReliefCapsControlAndCannotBeRepeatedAtOneHundred()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(14);
        using var shipment=new TransferOrder(s,rom,11,250,360);
        shipment.Confirm();
        flow.Browse(11);
        foreach(int control in new[]{64,73,86,97,100})
        {
            using var relief=RewardOrder.Relief(s,rom,control==100?70:100,100);
            Assert.Equal(control,relief.Confirm().Current);
        }
        Assert.Equal(100,s.Memory(0)[363]);
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Relief(s,rom,0,10));
    }

    [Fact]
    public void NativeAwardReadsRandomValueBeforeConfirmation()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        var start=SaveSlot.Pack(s);
        void A(int n)=>flow.Advance(n,Pad.A);
        void Down()=>flow.Advance(30,Pad.Down);
        A(120); A(120); flow.Advance(60); A(180);
        flow.Advance(30,Pad.Right); flow.Advance(30,Pad.Right);
        A(120); Down(); A(150); A(150); A(150);
        flow.Advance(30,Pad.Up); A(120); Down();
        var selection=SaveSlot.Pack(s);
        foreach(int wait in new[]{1,0})
        {
            SaveSlot.Load(s,selection);
            if(wait==1) s.Step();
            A(150);
            Assert.Equal(9-wait,s.Memory()[0x42c]);
            Assert.Equal(86,RewardOrder.Loyalty(s.Memory(0),5));
            A(600); A(120);
            Assert.Equal(95-wait,RewardOrder.Loyalty(s.Memory(0),5));
        }
        var expected=s.Memory(0);
        SaveSlot.Load(s,start);
        using var award=RewardOrder.Award(s,rom,1,10);
        award.Confirm();
        Assert.Equal(expected,s.Memory(0));
    }

    [Fact]
    public void ConsecutiveOrdersResumeOnLastReliefAndKeepOldMenu()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        var selection=new CommandDraft(DraftPage.Award,RosterRow:1,Gold:100,Focus:11);
        Assert.Equal(selection,GameSave.Load(s,rom,GameSave.Pack(s,selection)).Draft);
        foreach(var bad in new[]{selection with {Gold=11},selection with {RosterRow=0},
            selection with {Page=DraftPage.Gift,Gold=0},new CommandDraft(DraftPage.Relief,Rice:110)})
            Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,GameSave.Pack(s,bad)));
        byte[] saved;
        using(var order=RewardOrder.Award(s,rom,1,100))
        {
            var draft=selection with {Page=DraftPage.AwardReview,Focus=0};
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,draft with {Gold=10},order));
            saved=GameSave.Pack(s,draft,order);
        }
        using(var replay=Assert.IsType<RewardOrder>(GameSave.Load(s,rom,saved).Order))
            Assert.Equal(2,replay.Confirm().OrdersLeft);
        using(var relief=RewardOrder.Relief(s,rom,100,100))
            Assert.Equal(1,relief.Confirm().OrdersLeft);
        var before=s.Memory(0);
        var last=new CommandDraft(DraftPage.Relief,Investment.Search,Gold:20,Rice:100);
        Assert.Equal(last,GameSave.Load(s,rom,GameSave.Pack(s,last)).Draft);
        using(var order=RewardOrder.Relief(s,rom,20,100))
            saved=GameSave.Pack(s,last with {Page=DraftPage.ReliefReview},order);
        using(var cancel=Assert.IsType<RewardOrder>(GameSave.Load(s,rom,saved).Order))
            Assert.Equal(1,cancel.Orders);
        Assert.Equal(before,s.Memory(0));
        using var end=Assert.IsType<RewardOrder>(GameSave.Load(s,rom,saved).Order);
        var receipt=end.Confirm();
        Assert.Equal(0,receipt.OrdersLeft);
        Assert.Equal(0,receipt.After.Gold);
        Assert.Equal(new Calendar(189,2,1,3),Calendar.Read(s.Memory(0)));
        Assert.Equal(PlayScene.Map,s.Context.Scene);
    }

    [Fact]
    public void AwardAndReliefFollowTheNativeTiming()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        var start=SaveSlot.Pack(s);
        var ram=s.Memory(0);
        var work=s.Memory();
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Award(s,rom,0,10));
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Award(s,rom,1,0,true));
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Relief(s,rom,0,0));
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Relief(s,rom,11,10));
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Relief(s,rom,110,0));
        using(var cancel=RewardOrder.Award(s,rom,1,10)) Assert.Equal(86,cancel.Previous);
        using(var cancel=RewardOrder.Relief(s,rom,10,100)) Assert.Equal(50,cancel.Previous);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());

        using(var award=RewardOrder.Award(s,rom,1,10))
        {
            Assert.Equal<byte?>(5,award.Recipient);
            Assert.Equal(9,s.Memory()[0x42c]);
            var result=award.Confirm();
            Assert.Equal(95,result.Current);
            Assert.Equal(210,result.After.Gold);
            Assert.Equal(2,result.OrdersLeft);
            Assert.Throws<InvalidOperationException>(()=>award.Confirm());
        }
        Assert.Throws<InvalidOperationException>(()=>RewardOrder.Award(s,rom,1,10));

        foreach(var (gold,rice,control) in new[]{(10,10,50),(100,100,61),(0,10,50),(10,0,50)})
        {
            SaveSlot.Load(s,start);
            using var relief=RewardOrder.Relief(s,rom,gold,rice);
            var result=relief.Confirm();
            Assert.Equal(control,result.Current);
            Assert.Equal(220-gold,result.After.Gold);
            Assert.Equal(330-rice,result.After.Rice);
            Assert.Equal(2,result.OrdersLeft);
        }
    }

    [Fact]
    public void TreasureConsumesOneAndCanBeCancelled()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(6);
        flow.Confirm();
        flow.Browse(12);
        using var search=new DomesticOrder(s,rom,Investment.Search,0);
        Assert.Equal(2,search.Explore().Treasures);
        var city=search.FinishSearch().After;
        var before=s.Memory(0);
        using(var cancel=RewardOrder.Award(s,rom,1,0,true))
        {
            Assert.Equal(89,cancel.Previous);
            Assert.Equal<byte?>(219,cancel.Recipient);
        }
        Assert.Equal(before,s.Memory(0));
        var draft=new CommandDraft(DraftPage.Gift,RosterRow:1);
        Assert.Equal(draft,GameSave.Load(s,rom,GameSave.Pack(s,draft)).Draft);
        byte[] saved;
        using(var quote=RewardOrder.Award(s,rom,1,0,true))
            saved=GameSave.Pack(s,draft with {Page=DraftPage.GiftReview},quote);
        using var award=Assert.IsType<RewardOrder>(GameSave.Load(s,rom,saved).Order);
        var receipt=award.Confirm();
        Assert.Equal(city with {Treasures=1},receipt.After);
        Assert.Equal(1,receipt.OrdersLeft);
        Assert.Equal(94,receipt.Current);
    }
}
