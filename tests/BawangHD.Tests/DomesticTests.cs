namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class DomesticTests(ITestOutputHelper output)
{
    [Fact]
    public void CommandMatchesRawInputAndCancelIsFree()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        var start=SaveSlot.Pack(s);
        var ram=s.Memory(0);
        using (var command=new DomesticOrder(s,rom,Investment.Land,0))
            Assert.True(command.Cost>0);
        Assert.Equal(1400,s.Frame);
        Assert.Equal(ram,s.Memory(0));
        foreach(int count in new[]{120,120,180}) flow.Advance(count,Pad.A);
        flow.Advance(60);
        foreach(int count in new[]{180,150,90,90,90,90,90,590,100}) flow.Advance(count,Pad.A);
        var expected=s.Memory(0);
        SaveSlot.Load(s,start);
        using var first=new DomesticOrder(s,rom,Investment.Land,0);
        var receipt=first.Confirm();
        Assert.Equal(expected,s.Memory(0));
        Assert.Equal(receipt.Gold,190-receipt.After.Gold);
        Assert.True(receipt.After.Land>30);
        Assert.Equal(2,receipt.OrdersLeft);
        Assert.Throws<InvalidOperationException>(()=>first.Confirm());
        var checkpoint=SaveSlot.Pack(s);
        SaveSlot.Load(s,checkpoint);
        using var second=new DomesticOrder(s,rom,Investment.Industry,1);
        Assert.True(second.Confirm().After.Industry>35);
        using var third=new DomesticOrder(s,rom,Investment.Population,2);
        Assert.True(third.Confirm().After.Population>21000);
        Assert.Equal(new Calendar(189,2,0,3),Calendar.Read(s.Memory(0)));
        using var fourth=new DomesticOrder(s,rom,Investment.Land,0);
        Assert.Equal(2,fourth.Confirm().OrdersLeft);
    }

    [Fact]
    public void SevenStarts()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        var start=SaveSlot.Pack(s);
        var errors=new List<string>();
        for(int player=0;player<7;player++)
        {
            SaveSlot.Load(s,start);
            flow.Select(player);
            flow.Confirm();
            int id = new[]{222,131,138,8,182,220,173}[player];
            var capital = City.ReadOpening(rom,s.Memory(0)).Single(c=>s.Memory(0)[c.Id*32+17]==id);
            Assert.Equal(player,capital.Owner);
            var state=SaveSlot.Pack(s);
            foreach(var city in City.ReadOpening(rom,s.Memory(0)).Where(c=>c.Owner==player))
            {
                SaveSlot.Load(s,state);
                flow.Browse(city.Id);
                try
                {
                    using var order=new DomesticOrder(s,rom,Investment.Land,0);
                    // 19:BA70..BAC6 indexes the nine quotes with intelligence and a draw in 0..4.
                    int intellect=DomesticOrder.Officers(s.Memory(0),city.Id)[0].Intellect;
                    int tier=intellect>=81?4:intellect>=51?2:0;
                    Assert.Contains((byte)order.Cost,rom.AsSpan(16+0x33adf+tier,5).ToArray());
                    var result=order.Confirm();
                    int basis=order.Cost*intellect/100;
                    Assert.Contains(result.After.Land,Enumerable.Range(10,8)
                        .Select(scale=>Math.Min(999,result.Before.Land+Math.Max(1,basis*scale/10))));
                    output.WriteLine($"{player}/{city.Id} {result.Gold} {result.OrdersLeft}");
                }
                catch(Exception e){errors.Add($"{player}/{city.Id}: {e.Message}");}
            }
        }
        Assert.True(errors.Count==0,string.Join("\n",errors));
    }
}
