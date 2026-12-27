namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class FacilityTests
{
    [Fact]
    public void LowFundsAndWrongServiceDraftsAreReversible()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(6); flow.Confirm(); flow.Browse(12);
        using(var shipment=new TransferOrder(s,rom,8,430,0)) shipment.Confirm();
        flow.Browse(12);
        var ram=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        Assert.Contains("金不足",Assert.Throws<InvalidOperationException>(
            ()=>new ServiceOrder(s,rom,Facility.Academy,2)).Message);
        foreach(var bad in new[]{new CommandDraft(DraftPage.Academy,Officer:2),
            new CommandDraft(DraftPage.Clinic,Gold:10),new CommandDraft(DraftPage.Sale,Treasures:1)})
            Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,GameSave.Pack(s,bad)));
        Assert.Equal(frame,s.Frame);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
    }

    [Fact]
    public void SellingLastOrderReplaysAfterTraining()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(6); flow.Confirm(); flow.Browse(12);
        using(var find=new DomesticOrder(s,rom,Investment.Search,0))
        {
            find.Explore();
            find.FinishSearch();
        }
        using(var study=new ServiceOrder(s,rom,Facility.Academy,2))
        {
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,new(DraftPage.ClinicReview,Officer:2),study));
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,new(DraftPage.AcademyReview,Officer:1),study));
            study.Confirm();
        }
        byte[] saved;
        using(var sale=new TreasureSale(s,rom,2))
        {
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,new(DraftPage.SaleReview,Treasures:1),sale));
            saved=GameSave.Pack(s,new(DraftPage.SaleReview,Treasures:2),sale);
            Assert.Equal(0,sale.Confirm().OrdersLeft);
        }
        var ram=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        Assert.Equal(2,Calendar.Read(ram).Month);
        using var resumed=Assert.IsType<TreasureSale>(GameSave.Load(s,rom,saved).Order);
        Assert.Equal(620,resumed.Confirm().After.Gold);
        Assert.Equal(frame,s.Frame);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FoundTreasureCanBeSoldAndCancelled(int quantity)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(6); flow.Confirm(); flow.Browse(12);
        Assert.Throws<InvalidOperationException>(()=>new TreasureSale(s,rom,1));
        using var find=new DomesticOrder(s,rom,Investment.Search,0);
        Assert.Equal(2,find.Explore().Treasures);
        find.FinishSearch();
        var ram=s.Memory(0);
        var work=s.Memory();
        Assert.Throws<InvalidOperationException>(()=>new TreasureSale(s,rom,3));
        using(var sale=new TreasureSale(s,rom,quantity))
            Assert.Equal(100*quantity,sale.Proceeds);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
        using var confirmed=new TreasureSale(s,rom,quantity);
        var result=confirmed.Confirm();
        Assert.Equal(2-quantity,result.After.Treasures);
        Assert.Equal(450+quantity*100,result.After.Gold);
        Assert.Equal(1,result.OrdersLeft);
    }

    [Fact]
    public void LuBuStudiesAfterSearchAndLiRuCannot()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(6); flow.Confirm(); flow.Browse(12);
        using var find=new DomesticOrder(s,rom,Investment.Search,0);
        find.Explore();
        find.FinishSearch();
        var ram=s.Memory(0);
        var work=s.Memory();
        Assert.Throws<InvalidOperationException>(()=>new ServiceOrder(s,rom,Facility.Academy,1));
        Assert.Throws<InvalidOperationException>(()=>new ServiceOrder(s,rom,Facility.Clinic,2));
        using(var study=new ServiceOrder(s,rom,Facility.Academy,2))
        {
            Assert.Equal(218,study.Recipient.Id);
            Assert.Equal(30,study.Cost);
        }
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
        using var accepted=new ServiceOrder(s,rom,Facility.Academy,2);
        var result=accepted.Confirm();
        Assert.Equal(9,result.Increase);
        Assert.Equal(26,result.Officer.Intellect);
        Assert.Equal(420,result.After.Gold);
        Assert.Equal(1,result.OrdersLeft);
    }

    [Theory]
    [InlineData(30,30)]
    [InlineData(31,20)]
    [InlineData(60,20)]
    [InlineData(61,10)]
    [InlineData(79,10)]
    [InlineData(80,0)]
    public void TuitionBreakpoints(int intellect,int cost)=>Assert.Equal(cost,ServiceOrder.Tuition(intellect));

    [Fact]
    public void TypesMatchThreeMenuLayouts()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var (service,expected) in new[]{(Facility.Armory,22),(Facility.Academy,14),
            (Facility.Clinic,23),(Facility.Merchant,23)})
            Assert.Equal(expected,Enumerable.Range(0,30).Count(city=>CityFacilities.Has(rom,city,service)));
        Assert.Equal(new byte[]{2,3},CityFacilities.Services(rom,14).ToArray());
        Assert.Equal(78,CityFacilities.MaxHealth(rom,222));
        Assert.Equal(99,CityFacilities.MaxHealth(rom,153));
    }

    [Fact]
    public void YuzhouTradesFromTwoServiceMenuWithoutChangingOldDraftTiming()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(14);
        byte[] start=SaveSlot.Pack(s);
        void A(int ticks)=>flow.Advance(ticks,Pad.A);
        A(120); A(120); flow.Advance(60);
        flow.Advance(15,Pad.Left); flow.Advance(15,Pad.Down); flow.Advance(15,Pad.Down);
        A(180); flow.Advance(30,Pad.Left); A(150);
        Assert.Equal(new byte[]{0x3d,0xdd},s.Memory()[16..18]);
        flow.Advance(30,Pad.Left); A(120); A(120); A(120);
        flow.Advance(30,Pad.Up); A(90); A(600); A(120);
        var expected=s.Memory(0);
        long last=s.Frame;
        SaveSlot.Load(s,start);
        using var trade=new MarketOrder(s,rom,false,1);
        Assert.Equal(1,trade.Price);
        Assert.Equal(249,trade.Confirm().After.Gold);
        Assert.Equal(expected,s.Memory(0));
        Assert.Equal(last,s.Frame);
    }

    [Fact]
    public void CityWithoutMerchantDeclinesWithoutConsumingAnOrder()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(3);
        flow.Confirm();
        flow.Browse(1);
        var initial=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        Assert.False(CityFacilities.Has(rom,1,Facility.Merchant));
        Assert.Throws<InvalidOperationException>(()=>new MarketOrder(s,rom,false));
        Assert.Equal(frame,s.Frame);
        Assert.Equal(work,s.Memory());
        Assert.Equal(initial,s.Memory(0));
    }
}
