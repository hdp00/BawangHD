namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class CityTaskTests
{
    [Theory]
    [InlineData(0,14,49,0,0x9c1f)]
    [InlineData(1,18,52,78,0x9cce)]
    [InlineData(2,13,42,0,0x9c83)]
    public void BingzhouNativeOutcomes(int row,int cost,int defense,int rice,int response)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Confirm();
        f.Browse(2);
        var start=SaveSlot.Pack(s);
        foreach(bool protect in new[]{true,false})
        {
            SaveSlot.Load(s,start);
            foreach(int n in new[]{120,120,180}) f.Advance(n,Pad.A);
            f.Advance(60);
            f.Advance(180,Pad.A);
            f.Advance(150,Pad.A);
            f.Advance(30,Pad.Down);
            if (protect) f.Advance(30,Pad.Right);
            f.Advance(150,Pad.A);
            Assert.Equal(0xd758,BitConverter.ToUInt16(s.Memory(),16));
            for(int n=0;n<row;n++) f.Advance(30,Pad.Down);
            f.Advance(90,Pad.A);
            if (protect)
            {
                Assert.Equal(cost,s.Memory()[0x472]);
                int intellect=DomesticOrder.Officers(s.Memory(0),2)[row].Intellect;
                int minimum=intellect>=81?16:intellect>=51?13:10;
                Assert.InRange(cost,minimum,minimum+3);
                Assert.Contains(defense,Enumerable.Range(6,5)
                    .Select(multiplier=>Math.Min(99,40+Math.Max(1,cost*intellect/100*multiplier/10))));
                f.Advance(90,Pad.A);
            }
            Assert.Equal(0xd641,BitConverter.ToUInt16(s.Memory(),16));
            Assert.Equal(DomesticOrder.Officers(s.Memory(0),2)[row].Id,s.Memory()[0x481]);
            f.Advance(590,Pad.A);
            Assert.Equal(2,s.Memory(0)[0xf05]);
            f.Advance(120,Pad.A);
            if (!protect)
            {
                Assert.Equal(response,BitConverter.ToUInt16(s.Memory(),0));
                f.Advance(120,Pad.A);
            }
            Assert.Equal(0x8200,BitConverter.ToUInt16(s.Memory(),0));
            var city=City.ReadOpening(rom,s.Memory(0))[2];
            Assert.Equal(protect ? 190-cost : 190,city.Gold);
            Assert.Equal(protect ? defense : 40,city.DisasterDefense);
            Assert.Equal(protect ? 280 : 280+rice,city.Rice);
            var expected=s.Memory(0);
            long frame=s.Frame;
            SaveSlot.Load(s,start);
            using var command=new DomesticOrder(s,rom,protect?Investment.DisasterDefense:Investment.Search,row);
            Assert.Equal(protect?cost:0,command.Cost);
            if (protect) command.Confirm();
            else
            {
                Assert.Equal(new SearchReport(0,rice,0,null,0),command.Explore());
                command.FinishSearch();
            }
            Assert.Equal(frame,s.Frame);
            Assert.Equal(expected,s.Memory(0));
        }
    }

    [Theory]
    [InlineData(1,11,0,91,0,0)]
    [InlineData(1,11,1,0,86,0)]
    [InlineData(1,11,2,0,0,0)]
    [InlineData(3,4,2,67,0,0)]
    [InlineData(4,6,1,0,53,0)]
    [InlineData(5,26,3,62,0,0)]
    [InlineData(6,12,0,0,0,2)]
    public void SearchSupplies(int player,int city,int row,int gold,int rice,int treasures)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(player);
        f.Confirm();
        f.Browse(city);
        var initial=SaveSlot.Pack(s);
        using var order=new DomesticOrder(s,rom,Investment.Search,row);
        Assert.Equal(new SearchReport(gold,rice,treasures,null,0),order.Explore());
        Assert.Throws<InvalidOperationException>(()=>order.FinishSearch(true));
        var result=order.FinishSearch();
        Assert.Equal(result.Before.Gold+gold,result.After.Gold);
        Assert.Equal(result.Before.Rice+rice,result.After.Rice);
        Assert.Equal(order.Orders-1,result.OrdersLeft);
        SaveSlot.Load(s,initial);
        using var protect=new DomesticOrder(s,rom,Investment.DisasterDefense,row);
        Assert.True(protect.Confirm().After.DisasterDefense>=protect.Source.DisasterDefense);
    }

    [Theory]
    [InlineData(2,20,0,233,57,0)]
    [InlineData(3,4,0,68,55,0)]
    [InlineData(5,26,1,168,53,0)]
    [InlineData(1,11,0,99,0,68)]
    [InlineData(2,20,0,233,0,102)]
    public void SearchAndHire(int player,int city,int row,int id,int fee,int delay)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(player);
        f.Confirm();
        f.Browse(city);
        if (delay>0)
        {
            if (player==1) f.Advance(120,Pad.A);
            f.Advance(120,Pad.A);
            f.Advance(delay);
            Assert.Equal(0x8200,BitConverter.ToUInt16(s.Memory(),0));
        }
        var original=s.Memory(0);
        var work=s.Memory();
        byte[] saved;
        using(var order=new DomesticOrder(s,rom,Investment.Search,row))
        {
            var report=order.Explore();
            Assert.Equal(id,report.Candidate!.Id);
            Assert.Equal(fee,report.Fee);
            if(fee>0)
                Assert.Equal((report.Candidate.Health+report.Candidate.Force+report.Candidate.Intellect)/3,fee);
            Assert.Throws<InvalidOperationException>(()=>order.FinishSearch());
            saved=GameSave.Pack(s,new CommandDraft(DraftPage.Search,Investment.Search,Officer:row),order);
        }
        Assert.Equal(work,s.Memory());
        Assert.Equal(original,s.Memory(0));
        foreach(bool hire in new[]{false,true})
        {
            var restored=GameSave.Load(s,rom,saved);
            using var command=Assert.IsType<DomesticOrder>(restored.Order);
            Assert.Equal(id,command.Report!.Candidate!.Id);
            var result=command.FinishSearch(hire);
            Assert.Equal(hire?fee:0,result.Gold);
            Assert.Equal(result.Before.Gold-result.Gold,result.After.Gold);
            Assert.Equal(result.Before.Officers+(hire?1:0),result.After.Officers);
            Assert.Equal(hire,DomesticOrder.Officers(s.Memory(0),city).Any(o=>o.Id==id));
            Assert.Equal(command.Orders-1,s.Memory(0)[0xf05]);
        }
    }

    [Fact]
    public void InsufficientFundsAndLastOrder()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Confirm();
        f.Browse(2);
        using var recruit=new RecruitOrder(s,rom,10);
        Assert.Equal(10,recruit.Confirm().After.Gold);
        var ram=s.Memory(0);
        var work=s.Memory();
        Assert.Contains("13 金",Assert.Throws<InvalidOperationException>(
            ()=>new DomesticOrder(s,rom,Investment.DisasterDefense,0)).Message);
        Assert.Equal(ram,s.Memory(0));
        Assert.Equal(work,s.Memory());
        using var record=new RecordOrder(s,rom);
        record.Confirm(false);
        using var search=new DomesticOrder(s,rom,Investment.Search,0);
        search.Explore();
        search.FinishSearch();
        Assert.Equal(new Calendar(189,2,0,3),Calendar.Read(s.Memory(0)));
    }
}
