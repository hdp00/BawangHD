using System.Security.Cryptography;

namespace BawangHD.Tests;

[Collection("Emulator")]
public class MonthProgressTests
{
    [Fact]
    public void PauseDuringInputAndRestoreDuringHandoff()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        using var first=new RecordOrder(s,rom);
        first.BeginMonth();
        long origin=s.Frame;
        Assert.False(first.StepMonth(1));
        Assert.Equal(origin+1,s.Frame);
        Assert.False(first.StepMonth(0));
        Assert.Equal(origin+1,s.Frame);
        Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,new(DraftPage.Record),first));
        Assert.False(first.StepMonth(600));
        Assert.Equal(1,first.CompletedOrders);
        Assert.False(first.StepMonth(3416));
        Assert.Equal(first.Orders,first.CompletedOrders);
        Assert.Equal(origin+4017,s.Frame);
        var work=s.Memory();
        var ram=s.Memory(0);
        var packet=GameSave.Pack(s,new(DraftPage.MonthAdvance),first);
        first.Dispose();
        var loaded=GameSave.Load(s,rom,packet);
        using var resumed=Assert.IsType<RecordOrder>(loaded.Order);
        Assert.True(resumed.Advancing);
        Assert.Equal(origin+4017,s.Frame);
        Assert.Equal(work,s.Memory());
        Assert.Equal(ram,s.Memory(0));
        Assert.False(resumed.StepMonth(362));
        Assert.True(resumed.StepMonth(30));
        Assert.Equal(6920,s.Frame);
        Assert.Equal(PlayScene.Map,s.Context.Scene);
        Assert.Equal(new Calendar(189,2,0,3),Calendar.Read(s.Memory(0)));
        // Measured once from the preceding synchronous implementation, same ROM and core.
        Assert.Equal("5CA27D69E879209BDE797C68AE641BA7770878991DF18C822E3F776ABAE84688",
            Convert.ToHexString(SHA256.HashData(s.Memory())));
        Assert.Equal("3C151A0B8CF9E46E0DFE720791DCA8F99434260F373F0DA003DD9A8CACD90CE3",
            Convert.ToHexString(SHA256.HashData(s.Memory(0))));
        Assert.Throws<InvalidOperationException>(()=>resumed.StepMonth(1));
    }
}
