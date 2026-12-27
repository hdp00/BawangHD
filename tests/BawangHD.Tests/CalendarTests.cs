namespace BawangHD.Tests;

public class CalendarTests
{
    [Fact]
    public void NativeTurnTablesOnlyReturnControlToTheActiveRuler()
    {
        byte[] rom=File.ReadAllBytes(Fixture.Rom);
        Cartridge.Verify(rom);
        const int bank=16+0x19*8192;
        byte[] m=new byte[2048],ram=new byte[8192];
        (m[1],m[2],m[3])=(0x82,0xa0,0xdf);
        ram[0xf00]=95;
        for(int row=0;row<5;row++)
        {
            var factions=rom.AsSpan(bank+0x104+row*8,7);
            Assert.Equal(7,factions.ToArray().Distinct().Count());
            foreach(byte faction in factions)
            {
                ram[0xf03]=faction;
                // 1B:A0A6 diverts all thirty cities to the ending before the map.
                for(int cities=0;cities<30;cities++)
                {
                    ram[0xf05]=rom[bank+0xe4+cities];
                    for(int player=0;player<7;player++)
                    {
                        var current=new PlayContext(PlayScene.DefenseReport,player,3);
                        var next=CityOrder.NextPrompt(m,ram,current,true);
                        if(cities>0 && Opening.RulerIndex(faction)==player)
                            Assert.Equal(current with {Scene=PlayScene.Map},next);
                        else Assert.Null(next);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(0,false)]
    [InlineData(1,true)]
    [InlineData(127,true)]
    [InlineData(128,false)]
    [InlineData(255,false)]
    public void OnlyAnActivePlayerWithPositiveOrdersGetsTheMap(int orders,bool usable)
    {
        byte[] m=new byte[2048],ram=new byte[8192];
        (m[1],m[2],m[3])=(0x82,0xa0,0xdf);
        (ram[0xf00],ram[0xf03],ram[0xf05])=(95,4,(byte)orders);
        var context=new PlayContext(PlayScene.Battle,0,4);
        var next=CityOrder.NextPrompt(m,ram,context,true);
        if(usable) Assert.Equal(context with { Scene=PlayScene.Map },next);
        else Assert.Null(next);
        ram[0xf03]=2;
        Assert.Null(CityOrder.NextPrompt(m,ram,context,true));
    }

    [Theory]
    [InlineData(0,6)]
    [InlineData(1,0)]
    [InlineData(2,1)]
    [InlineData(3,2)]
    [InlineData(4,3)]
    [InlineData(5,4)]
    [InlineData(6,5)]
    public void NextAttackUsesTheTargetCityEvenAcrossDecember(byte defender,byte attacker)
    {
        byte[] m=new byte[2048],ram=new byte[8192];
        const int city=29,origin=7;
        int player=Opening.RulerIndex(defender);
        (m[0],m[1],m[0x300],m[0x304])=(0x26,0xd3,255,255);
        (m[0x400],m[0x401],m[0x500],m[0x501])=(9,5,10,4);
        (m[0x504],m[0x506],m[0x50b],m[0x50e],m[0x52a])=(128,1,2,city,origin);
        m[0x507]=(byte)(attacker<<4|defender);
        ram[0xf03]=ram[origin*32]=attacker;
        ram[city*32]=defender;
        m[0x51e]=m[0x51f]=1;
        Array.Fill(m,(byte)255,0x600,120);
        (m[0x664],m[0x66e],m[0x628],m[0x632])=(10,11,0,128);
        m[0x60a]=m[0x61e]=1;
        var expected=new PlayContext(PlayScene.Defense,player,city);
        var prior=new PlayContext(PlayScene.Map,player,1);
        (ram[0xf00],ram[0xf01])=(94,11);
        Assert.Equal(expected,CityOrder.NextPrompt(m,ram,prior,true));
        Assert.Null(CityOrder.NextPrompt(m,ram,prior,false));
        (ram[0xf00],ram[0xf01],ram[0xf05])=(95,0,5);
        prior=prior with {Scene=PlayScene.DefenseReport};
        Assert.Equal(expected,CityOrder.NextPrompt(m,ram,prior,true));
        m[0x300]=1;
        Assert.Null(CityOrder.NextPrompt(m,ram,prior,true));
        m[0x300]=255;
        ram[city*32]=attacker;
        Assert.Null(CityOrder.NextPrompt(m,ram,prior,true));
        ram[city*32]=defender;
        m[0x66e]=m[0x664];
        Assert.Throws<InvalidOperationException>(()=>CityOrder.NextPrompt(m,ram,prior,true));
    }

    [Theory]
    [InlineData(89,0,0,true)]
    [InlineData(94,11,1,true)]
    [InlineData(95,0,2,true)]
    [InlineData(100,1,0,true)]
    [InlineData(88,11,0,false)]
    [InlineData(95,12,0,false)]
    [InlineData(95,0,3,false)]
    public void HeaderUsesTheNativeMonthAndSetting(int year,int month,int setting,bool valid)
    {
        // Standalone decoding fixture. No game session, state file or emulated input.
        var data=new byte[0xf06];
        data[0xf00]=(byte)year;
        data[0xf01]=(byte)month;
        data[0xf02]=(byte)setting;
        Assert.Equal(valid,Calendar.ValidHeader(data));
        if(valid) Assert.Equal((year+100,month+1),(Calendar.Read(data).Year,Calendar.Read(data).Month));
    }
}
