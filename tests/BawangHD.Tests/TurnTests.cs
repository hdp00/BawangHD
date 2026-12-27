namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class TurnTests
{
    // 19:A06B selects a faction. 19:A19F counts cities before 19:A0B0 grants orders.
    static void CheckTurnTables(byte[] rom,byte[] ram)
    {
        const int page=16+0x19*8192;
        int row=ram[0xf45],slot=ram[0xf04];
        Assert.InRange(row,0,4);
        Assert.InRange(slot,0,6);
        int faction=rom[page+0x104+row*8+slot];
        Assert.Equal(faction,(int)ram[0xf03]);
        int cities=Enumerable.Range(0,30).Count(id=>(ram[id*32]&15)==faction);
        Assert.Equal(rom[page+0xe4+cities],ram[0xf05]);
    }

    [Theory]
    [InlineData(0,2)]
    [InlineData(7,1)]
    [InlineData(9,0)]
    [InlineData(12,4)]
    [InlineData(18,3)]
    public void OpeningTimingSelectsNativeTurnRow(int delay,int expectedRow)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.Advance(500+delay);
        flow.Advance(90,Pad.Start);
        flow.Advance(90,Pad.Start);
        flow.Advance(360,Pad.Start);
        flow.Advance(120,Pad.A);
        Assert.Equal(0,flow.Cursor);
        Assert.Equal(expectedRow,(int)s.Memory(0)[0xf45]);
        flow.Advance(240,Pad.A);
        for(int step=0;step<8;step++)
        {
            var m=s.Memory();
            bool own=s.Memory(0)[0xf03]==4;
            if(own && m[0]==0 && m[1]==0x82 && m[2]==0xa0 && m[3]==0xdf) break;
            bool prompt=(m[0],m[1]) is (0x39,0x38) or (0xe6,0xa1);
            flow.Advance(step==2?180:120,own && prompt?Pad.A:Pad.None);
        }
        Assert.Equal(new byte[]{0,0x82,0xa0,0xdf},s.Memory()[..4]);
        var ram=s.Memory(0);
        Assert.Equal(new Calendar(189,1,0,3),Calendar.Read(ram));
        Assert.Equal(expectedRow,(int)ram[0xf45]);
        CheckTurnTables(rom,ram);
    }

    [Fact]
    public void BingzhouMapShortcutsDoNotSpendOrders()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        foreach(int frames in new[]{120,120,180}) flow.Advance(frames,Pad.A);
        flow.Advance(60);
        Assert.Equal(1880,s.Frame);
        var initial=SaveSlot.Pack(s);
        foreach(var (key,count,digest) in new[]{
            (Pad.Start,101,"108D8480A630750D"),
            (Pad.Select,102,"1374B62273580CC3"),
            (Pad.B,103,"D0F6A1528A435AE3")})
        {
            SaveSlot.Load(s,initial);
            flow.Advance(count,key);
            Assert.StartsWith(digest,Cartridge.Hash(s.Video));
            Assert.Equal(new Calendar(189,1,0,3),Calendar.Read(s.Memory(0)));
        }
    }

    [Theory]
    [InlineData(9,1,19700,335,280,30,35)]
    [InlineData(41,2,21000,255,212,30,35)]
    [InlineData(133,3,21000,335,280,26,27)]
    public void CityReportUsesNativeDamageAndWaitsTwice(int delay,int kind,int people,int gold,int rice,int land,int industry)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        for(int i=0;i<5;i++)
        {
            using var previous=new RecordOrder(s,rom);
            previous.Confirm(i<3);
        }
        flow.Advance(delay);
        using var last=new RecordOrder(s,rom);
        last.Confirm(false);
        var first=GameSave.Pack(s);
        Assert.Equal(new CityReport(2,kind,null),CityReport.Read(s));
        Assert.NotEqual(0,Calendar.Read(s.Memory(0)).Active);
        var city=City.ReadOpening(rom,s.Memory(0))[2];
        Assert.Equal((people,gold,rice,land,industry),(city.Population,city.Gold,city.Rice,city.Land,city.Industry));
        Assert.Equal(6,s.Memory(0)[2*32+27]);
        Assert.Throws<InvalidOperationException>(()=>flow.Browse(2));
        Assert.Throws<InvalidOperationException>(()=>new RecordOrder(s,rom));
        CityReport.Continue(s);
        Assert.Equal(new CityReport(2,kind,222),CityReport.Read(s));
        var second=GameSave.Pack(s);
        CityReport.Continue(s);
        Assert.Equal(PlayScene.Map,s.Context.Scene);
        Assert.Equal(new Calendar(189,5,0,3),Calendar.Read(s.Memory(0)));
        var after=s.Memory(0);
        long frame=s.Frame;
        GameSave.Load(s,rom,first);
        CityReport.Acknowledge(s);
        Assert.Equal(frame,s.Frame);
        Assert.Equal(after,s.Memory(0));
        GameSave.Load(s,rom,second);
        CityReport.Acknowledge(s);
        Assert.Equal(frame,s.Frame);
        Assert.Equal(after,s.Memory(0));
        using var next=new RecordOrder(s,rom);
        Assert.Equal(2,next.Confirm(false).Orders);
    }

    [Fact]
    public void RecordMatchesNativeInputAndCanBeCancelled()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        var initial=SaveSlot.Pack(s);
        var before=s.Memory(0);
        using(var order=new RecordOrder(s,rom))
        {
            Assert.Equal(2540,s.Frame);
            Assert.Equal(3,order.Orders);
        }
        Assert.Equal(1400,s.Frame);
        Assert.Equal(before,s.Memory(0));
        foreach(int frames in new[]{120,120,180}) flow.Advance(frames,Pad.A);
        flow.Advance(60);
        flow.Advance(180,Pad.A);
        flow.Advance(150,Pad.A);
        flow.Advance(30,Pad.Up);
        flow.Advance(30,Pad.Right);
        flow.Advance(150,Pad.A);
        flow.Advance(120,Pad.A);
        var prompt=SaveSlot.Pack(s);
        flow.Advance(150,Pad.B);
        Assert.Equal(3,s.Memory(0)[0xf05]);
        Assert.Equal(0xa355,BitConverter.ToUInt16(s.Memory(),16));
        SaveSlot.Load(s,prompt);
        flow.Advance(600,Pad.A);
        flow.Advance(120,Pad.A);
        var expected=s.Memory(0);
        SaveSlot.Load(s,initial);
        using var first=new RecordOrder(s,rom);
        var draft=new CommandDraft(DraftPage.Record,Focus:1);
        var saved=GameSave.Pack(s,draft,first);
        Assert.Equal(new Calendar(189,1,0,2),first.Confirm(false));
        Assert.Equal(expected,s.Memory(0));
        Assert.Equal(3260,s.Frame);
        var reload=GameSave.Load(s,rom,saved);
        Assert.Equal(draft,reload.Draft);
        using var restored=Assert.IsType<RecordOrder>(reload.Order);
        restored.Confirm(false);
        Assert.Equal(expected,s.Memory(0));
        Assert.Throws<InvalidOperationException>(()=>restored.Confirm(true));
    }

    [Fact]
    public void LowGoldStillAllowsWaiting()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        using var recruit=new RecruitOrder(s,rom,10);
        Assert.Equal(10,recruit.Confirm().After.Gold);
        using var wait=new RecordOrder(s,rom);
        Assert.Equal(2,wait.Orders);
        Assert.Equal(new Calendar(189,2,0,3),wait.Confirm(true));
        Assert.Equal(10,City.ReadOpening(rom,s.Memory(0))[2].Gold);
    }

    [Theory]
    [InlineData(0,2,3)]
    [InlineData(1,11,3)]
    [InlineData(2,20,4)]
    [InlineData(3,4,3)]
    [InlineData(4,6,3)]
    [InlineData(5,26,4)]
    [InlineData(6,12,3)]
    public void FirstHandover(int ruler,int city,int orders)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(ruler);
        flow.Confirm();
        flow.Browse(city);
        using var wait=new RecordOrder(s,rom);
        Assert.Equal(new Calendar(189,1,ruler,orders),wait.Start);
        CheckTurnTables(rom,s.Memory(0));
        Assert.Equal(new Calendar(189,2,ruler,orders),wait.Confirm(true));
        CheckTurnTables(rom,s.Memory(0));
        using var invest=new DomesticOrder(s,rom,Investment.Land,0);
        Assert.Equal(orders-1,invest.Confirm().OrdersLeft);
    }

    [Fact]
    public void BingzhouSeasonsAndFirstNewYear()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        for(int month=1;month<=12;month++)
        {
            using var wait=new RecordOrder(s,rom);
            Assert.Equal(new Calendar(189+month/12,1+month%12,0,3),wait.Confirm(true));
            CheckTurnTables(rom,s.Memory(0));
            var city=City.ReadOpening(rom,s.Memory(0))[2];
            Assert.Equal(month<3?190:335,city.Gold);
            Assert.Equal(month<9?280:472,city.Rice);
            Assert.Equal(21000,city.Population);
        }
        Assert.Equal(64461,s.Frame);
        using var invest=new DomesticOrder(s,rom,Investment.Industry,1);
        Assert.Equal(2,invest.Confirm().OrdersLeft);
    }
}
