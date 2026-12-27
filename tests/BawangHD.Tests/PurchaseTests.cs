namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class PurchaseTests
{
    [Fact]
    public void ShopCatalogAndUniqueItems()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ids=new HashSet<byte>();
        foreach(int id in Enumerable.Range(0,30))
        {
            if(!CityFacilities.Has(rom,id,Facility.Armory))
            {
                Assert.Throws<InvalidOperationException>(()=>Equipment.Stock(rom,id,0,0));
                continue;
            }
            for(int i=0;i<16;i++)
            {
                var item=Equipment.Stock(rom,id,i/4,i%4);
                Assert.Equal(i/4,item.Category);
                Assert.InRange(item.Price,1,400);
                ids.Add(item.Id);
            }
        }
        Assert.Equal(25,ids.Count);
        Assert.DoesNotContain((byte)22,ids);
        Assert.DoesNotContain((byte)30,ids);
        var blade=Equipment.Stock(rom,15,1,3);
        var lance=Equipment.Stock(rom,27,2,3);
        Assert.Equal(new Equipment(15,400),blade);
        Assert.Equal(new Equipment(23,400),lance);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(0); flow.Confirm(); flow.Browse(2);
        var city=City.ReadOpening(rom,s.Memory(0))[2] with {Gold=400};
        var troops=DomesticOrder.Officers(s.Memory(0),2);
        Assert.Null(blade.Unavailable(city,troops[1],0));
        Assert.Null(lance.Unavailable(city,troops[2],0));
        Assert.Equal("限关羽",blade.Unavailable(city,troops[0],0));
        Assert.Equal("限张飞",lance.Unavailable(city,troops[1],0));
        Assert.Equal("已售出",blade.Unavailable(city,troops[1],2));
        Assert.Equal("已售出",lance.Unavailable(city,troops[2],4));
        Assert.Equal("金不足",lance.Unavailable(city with {Gold=399},troops[2],4));
    }

    [Theory]
    [InlineData(0,0,70,0xa1)]
    [InlineData(1,1,200,0xab)]
    [InlineData(2,2,250,0xb4)]
    [InlineData(3,0,100,0x55)]
    [InlineData(3,3,250,0xb5)]
    public void LuBuChangesOnlyOneSlot(int category,int slot,int cost,int worn)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(6); flow.Confirm(); flow.Browse(12);
        using(var search=new DomesticOrder(s,rom,Investment.Search,0))
        {
            search.Explore();
            search.FinishSearch();
        }
        var ram=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        var draft=new CommandDraft(DraftPage.Purchase,First:category*4+slot,Officer:2);
        byte[] saved;
        using(var trade=new PurchaseOrder(s,rom,2,category,slot))
        {
            Assert.Equal(cost,trade.Item.Price);
            Assert.Equal(0xb5,trade.Worn);
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,draft with {Officer=1},trade));
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,draft with {First=draft.First^1},trade));
            saved=GameSave.Pack(s,draft,trade);
        }
        Assert.Equal(frame,s.Frame);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
        using var loaded=Assert.IsType<PurchaseOrder>(GameSave.Load(s,rom,saved).Order);
        var result=loaded.Confirm();
        Assert.Equal(450-cost,result.After.Gold);
        Assert.Equal(1,result.OrdersLeft);
        Assert.Equal(worn,Equipment.Worn(s.Memory(0),result.Officer));
    }

    [Fact]
    public void EquipmentFollowsOfficerToAnotherCity()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame(); flow.Select(1); flow.Confirm(); flow.Browse(11);
        var before=s.Memory(0);
        Assert.Throws<InvalidOperationException>(()=>new PurchaseOrder(s,rom,2,1,4));
        Assert.Throws<InvalidOperationException>(()=>new PurchaseOrder(s,rom,3,0,1));
        Assert.Equal(before,s.Memory(0));
        using var purchase=new PurchaseOrder(s,rom,2,0,0);
        var recipient=purchase.Confirm().Officer;
        using var move=new TransferOrder(s,rom,14,[2]);
        move.Confirm();
        var ram=s.Memory(0);
        Assert.Contains(recipient,DomesticOrder.Officers(ram,14));
        Assert.DoesNotContain(recipient,DomesticOrder.Officers(ram,11));
        Assert.Equal(0x40,Equipment.Worn(ram,recipient));
        flow.Browse(11);
        Assert.Contains("金不足",Assert.Throws<InvalidOperationException>(()=>new PurchaseOrder(s,rom,0,0,3)).Message);
        using var last=new PurchaseOrder(s,rom,0,0,0);
        Assert.Equal(0,last.Confirm().OrdersLeft);
        Assert.Equal(2,Calendar.Read(s.Memory(0)).Month);
        Assert.Equal(0x40,Equipment.Worn(s.Memory(0),recipient));
    }
}
