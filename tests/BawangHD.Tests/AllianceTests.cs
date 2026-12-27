namespace BawangHD.Tests;

[Collection("Emulator")]
public class AllianceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOfferNeedsThePlayersAnswer(bool accept)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var opening=new Opening(s);
        opening.NewGame(); opening.Select(1); opening.Confirm(); opening.Browse(11);
        var before=s.Memory(0);
        using(var cancelled=new AllianceOrder(s,rom,1,0)) Assert.False(cancelled.Breaking);
        Assert.Equal(before,s.Memory(0));
        using var order=new AllianceOrder(s,rom,1,0);
        Assert.Equal(AllianceResult.Offered,order.Send());
        Assert.True(order.Rice);
        Assert.Equal(268,order.Tribute);
        Assert.Equal(2,s.Memory(0)[0xf05]);
        Assert.Equal(0,AllianceOrder.Duration(s.Memory(0),2,1));
        Assert.Equal(accept?AllianceResult.Agreed:AllianceResult.Declined,order.Answer(accept));
        var ram=s.Memory(0);
        Assert.Equal(accept?62:330,City.ReadOpening(rom,ram)[11].Rice);
        Assert.Equal(accept?12:0,AllianceOrder.Duration(ram,2,1));
        Assert.Equal(accept?12:0,AllianceOrder.Duration(ram,1,2));
        if(!accept) return;
        Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,4,[1],1,0,10));
        Assert.Equal(ram,s.Memory(0));
        using var end=new AllianceOrder(s,rom,1,-1);
        Assert.True(end.Breaking);
        Assert.Equal(AllianceResult.Cancelled,end.Send());
        Assert.Equal(0,AllianceOrder.Duration(s.Memory(0),1,2));
        Assert.Equal(1,s.Memory(0)[0xf05]);
    }

    [Theory]
    [InlineData(0,0,AllianceResult.Rejected)]
    [InlineData(3,2,AllianceResult.Insufficient)]
    public void RefusalOrInsufficientResources(int target,int row,AllianceResult result)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var opening=new Opening(s);
        opening.NewGame(); opening.Select(1); opening.Confirm(); opening.Browse(11);
        using var mission=new AllianceOrder(s,rom,target,row);
        var response=mission.Send();
        if(response==AllianceResult.Offered) response=mission.Answer(true);
        Assert.Equal(result,response);
        var ram=s.Memory(0);
        Assert.Equal(0,AllianceOrder.Duration(ram,2,target));
        Assert.Equal(2,ram[0xf05]);
        Assert.Equal(330,City.ReadOpening(rom,ram)[11].Rice);
    }
}
