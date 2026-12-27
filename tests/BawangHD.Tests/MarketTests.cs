namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class MarketTests
{
    [Theory]
    [InlineData(false,1,1)]
    [InlineData(false,10,11)]
    [InlineData(false,100,116)]
    [InlineData(true,1,0)]
    [InlineData(true,10,7)]
    [InlineData(true,100,75)]
    public void BingzhouMatchesNativeTrade(bool sell,int quantity,int price)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Confirm();
        f.Browse(2);
        var start=SaveSlot.Pack(s);
        foreach(int n in new[]{120,120,180}) f.Advance(n,Pad.A);
        f.Advance(60);
        f.Advance(180,Pad.A);
        f.Advance(30,Pad.Left);
        f.Advance(150,Pad.A);
        f.Advance(30,Pad.Left);
        f.Advance(120,Pad.A);
        f.Advance(120,Pad.A);
        if (sell) f.Advance(30,Pad.Right);
        f.Advance(120,Pad.A);
        Assert.Equal(sell?280:164,BitConverter.ToUInt16(s.Memory(),0x490));
        for(int n=quantity;n>1;n/=10) f.Advance(30,Pad.Left);
        f.Advance(30,Pad.Up);
        f.Advance(90,Pad.A);
        Assert.Equal(price,BitConverter.ToUInt16(s.Memory(),0x42c));
        f.Advance(600,Pad.A);
        f.Advance(120,Pad.A);
        var expected=s.Memory(0);
        long frame=s.Frame;
        SaveSlot.Load(s,start);
        using var trade=new MarketOrder(s,rom,sell,quantity);
        Assert.Equal(sell?75:86,trade.Rate);
        Assert.Equal(sell?280:164,trade.Limit);
        Assert.Equal(price,trade.Price);
        var receipt=trade.Confirm();
        Assert.Equal(2,receipt.OrdersLeft);
        Assert.Equal(190+(sell?price:-price),receipt.After.Gold);
        Assert.Equal(280+(sell?-quantity:quantity),receipt.After.Rice);
        Assert.Equal(expected,s.Memory(0));
        Assert.Equal(frame,s.Frame);
    }

    [Theory]
    [InlineData(false,300,309)]
    [InlineData(true,400,344)]
    public void LuoyangUsesFullQuoteAndRestoresOnCancel(bool sell,int quantity,int price)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(6);
        f.Confirm();
        f.Browse(12);
        var ram=s.Memory(0);
        var work=s.Memory();
        using(var quote=new MarketOrder(s,rom,sell,quantity))
        {
            Assert.Equal(price,quote.Price);
            Assert.Equal(sell?640:437,quote.Limit);
        }
        Assert.Throws<InvalidOperationException>(()=>new MarketOrder(s,rom,sell,0));
        Assert.Throws<InvalidOperationException>(()=>new MarketOrder(s,rom,sell,sell?641:438));
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
        using var trade=new MarketOrder(s,rom,sell,quantity);
        var city=trade.Confirm().After;
        Assert.Equal(sell?794:141,city.Gold);
        Assert.Equal(sell?240:940,city.Rice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoreMarketAndReview(bool sell)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Confirm();
        f.Browse(2);
        var original=s.Memory(0);
        var draft=new CommandDraft(DraftPage.Market,Quantity:100,Sell:sell);
        byte[] saved,review;
        using(var market=new MarketOrder(s,rom,sell))
        {
            Assert.Throws<InvalidOperationException>(()=>market.Confirm());
            saved=GameSave.Pack(s,draft,market);
            Assert.True(saved.AsSpan(0,4).SequenceEqual("BWH4"u8));
        }
        var invalid=(byte[])saved.Clone();
        invalid[25]=10;
        System.Security.Cryptography.SHA256.HashData(invalid.AsSpan(0,invalid.Length-32)).CopyTo(invalid,invalid.Length-32);
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,invalid));
        Assert.Equal(original,s.Memory(0));
        var restored=GameSave.Load(s,rom,saved);
        Assert.Equal(draft,restored.Draft);
        using(var market=Assert.IsType<MarketOrder>(restored.Order))
        {
            market.Quote(100);
            review=GameSave.Pack(s,draft with { Page=DraftPage.MarketReview },market);
        }
        Assert.Equal(original,s.Memory(0));
        using var after=Assert.IsType<MarketOrder>(GameSave.Load(s,rom,review).Order);
        Assert.Equal(sell?75:116,after.Price);
        Assert.Equal(sell?180:380,after.Confirm().After.Rice);
    }

    [Theory]
    [InlineData(0,0,1)]
    [InlineData(10,1,2)]
    public void TreasureShipment(int gold,int rice,int treasures)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(6);
        f.Confirm();
        f.Browse(12);
        using var search=new DomesticOrder(s,rom,Investment.Search,0);
        Assert.Equal(2,search.Explore().Treasures);
        Assert.Equal(2,search.FinishSearch().After.Treasures);
        var initial=s.Memory(0);
        Assert.Throws<InvalidOperationException>(()=>new TransferOrder(s,rom,8,0,0,3));
        var draft=new CommandDraft(DraftPage.Dispatch,Destination:8,Gold:gold,Rice:rice,Treasures:treasures);
        Assert.Equal(draft,GameSave.Load(s,rom,GameSave.Pack(s,draft)).Draft);
        byte[] saved;
        using(var send=new TransferOrder(s,rom,8,gold,rice,treasures))
        {
            saved=GameSave.Pack(s,draft with { Page=DraftPage.DispatchReview },send);
        }
        Assert.Equal(initial,s.Memory(0));
        using var loaded=Assert.IsType<TransferOrder>(GameSave.Load(s,rom,saved).Order);
        Assert.Equal(treasures,loaded.Treasures);
        var shipment=loaded.Confirm();
        Assert.Equal(2-treasures,shipment.Source.Treasures);
        Assert.Equal(treasures,shipment.Destination.Treasures);
        Assert.Equal(450-gold,shipment.Source.Gold);
        Assert.Equal(500+gold,shipment.Destination.Gold);
        Assert.Equal(640-rice,shipment.Source.Rice);
        Assert.Equal(700+rice,shipment.Destination.Rice);
        Assert.Equal(1,shipment.OrdersLeft);
        using var trade=new MarketOrder(s,rom,true,100);
        trade.Confirm();
        Assert.Equal(new Calendar(189,2,6,3),Calendar.Read(s.Memory(0)));
    }
}
