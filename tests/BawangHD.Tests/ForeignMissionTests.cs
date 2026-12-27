namespace BawangHD.Tests;

// Detached decoder inputs. Never create a session or patch the cartridge's memory.
public class ForeignMissionTests
{
    internal static (byte[] m,byte[] ram) Sample(bool offer)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        ram[0xf00]=89;
        ram[0xf03]=0;
        ram[0xf07]=173;
        ram[0xf0a]=3;
        ram[0xf17]=131;
        ram[0xf44]=ram[0xf1a]=1;
        m[0x300]=m[0x304]=255;
        m[0x400]=9;
        m[0x40]=m[0x42d]=173;
        m[0x41]=m[0x42c]=131;
        ram[11*32]=2;
        ram[11*32+17]=131;
        ram[12*32+17]=173;
        ram[12*32+18]=218;
        if(offer)
        {
            ram[0xf8b]=0xf8;
            m[0x401]=16;
            m[0x38]=2;
            m[0x42]=m[0x42e]=218;
            m[0x3a]=96;
        }
        else
        {
            ram[0xf8b]=0xfa;
            m[0x401]=14;
            m[0x38]=12;
            m[0x42]=2;
            m[0x43]=218;
            m[0x3f]=14;
            ram[14*32]=2;
        }
        return (m,ram);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmingUnrestStopsBeforeTheNextMission(bool offer)
    {
        var first=new CityReport(11,1,null);
        var detail=first with {Governor=131};
        Assert.True(first.HasDetails);
        Assert.True(first.AllowsNext(detail));
        Assert.False(first.AllowsNext(detail with {CityId=14}));
        Assert.False(detail.HasDetails);
        var (m,ram)=Sample(offer);
        var prior=new PlayContext(PlayScene.CityReport,1,11);
        Assert.Equal(prior,CityOrder.NextPrompt(m,ram,prior,true));
        var following=CityReport.TryRead(m,ram,1)!;
        Assert.False(first.AllowsNext(following));
        Assert.True(detail.AllowsNext(following));
        Assert.False(following.HasDetails);
        Assert.Equal(offer,following.Mission!.Offer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncomingGiftGoesToThePlayersCapital(bool rice)
    {
        var (m,ram)=Sample(true);
        m[0x39]=(byte)(rice?1:0);
        var report=ForeignMission.Decode(m,ram,1)!;
        Assert.Equal(11,report.CityId);
        Assert.Equal(new ForeignMission(173,218,true,rice,96),report.Mission);
        Assert.Null(ForeignMission.Decode(m,ram,3));
        m[0x42e]=106;
        Assert.Null(ForeignMission.Decode(m,ram,1));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    public void RecruitmentAlreadyTookEffectBeforeTheNotice(byte owner)
    {
        var (m,ram)=Sample(false);
        ram[14*32]=owner;
        var report=ForeignMission.Decode(m,ram,1)!;
        Assert.Equal(14,report.CityId);
        Assert.Equal(new ForeignMission(173,218,false),report.Mission);
        ram[14*32+17]=218;
        Assert.Null(ForeignMission.Decode(m,ram,1));
    }

    [Theory]
    [InlineData(0x300,0)]
    [InlineData(0x304,0)]
    [InlineData(0x401,15)]
    [InlineData(0x402,1)]
    [InlineData(0x40c,1)]
    [InlineData(0x39,2)]
    [InlineData(0x42,255)]
    public void NeverAcknowledgeAnUnverifiedMessage(int offset,byte value)
    {
        var (m,ram)=Sample(true);
        m[offset]=value;
        Assert.Null(ForeignMission.Decode(m,ram,1));
    }
}
