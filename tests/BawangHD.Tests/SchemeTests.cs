namespace BawangHD.Tests;

[Collection("Emulator")]
public class SchemeTests
{
    [Theory]
    [InlineData(true,12,2,true)]
    [InlineData(false,12,2,true)]
    [InlineData(true,4,1,false)]
    public void OnlyAnAcceptedRecruitChangesCities(bool recruit,int city,int row,bool success)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var opening=new Opening(s);
        opening.NewGame(); opening.Select(1); opening.Confirm(); opening.Browse(11);
        var before=s.Memory(0);
        if(recruit && city==12)
        {
            Assert.Throws<InvalidOperationException>(()=>new SchemeOrder(s,rom,true,12,0,0));
            Assert.Throws<InvalidOperationException>(()=>new SchemeOrder(s,rom,true,11,1,0));
            using(var cancelled=new SchemeOrder(s,rom,true,city,row,1)) Assert.Equal(1,cancelled.AgentRow);
            Assert.Equal(before,s.Memory(0));
        }
        using var order=new SchemeOrder(s,rom,recruit,city,row,0);
        Assert.Equal(city==12?30:87,order.Loyalty);
        var result=order.Confirm();
        Assert.Equal(success,result.Success);
        var ram=s.Memory(0);
        Assert.Equal(2,ram[0xf05]);
        Assert.False(result.Vacated);
        if(success && recruit)
        {
            Assert.Equal(49,result.Loyalty);
            Assert.Equal(218,DomesticOrder.Officers(ram,11)[^1].Id);
            Assert.Equal(new byte[]{173,219,106,143},DomesticOrder.Officers(ram,12).Select(o=>o.Id));
        }
        else
        {
            Assert.Equal(success,result.Loyalty<order.Loyalty);
            Assert.Equal(order.Subject.Id,DomesticOrder.Officers(ram,city)[row].Id);
        }
    }
}
