namespace BawangHD.Tests;

public sealed class DisasterRulesTests
{
    static (byte[] Work,byte[] Ram) Report(int type,int row,int city,int defense,int kind)
    {
        var m=new byte[2048];
        var r=new byte[8192];
        m[0x300]=m[0x304]=255;
        m[0x400]=10;
        m[0x401]=(byte)type;
        m[0x402]=3;
        m[0x403]=(byte)row;
        m[0x42c]=m[0x42d+row]=m[0x472]=(byte)city;
        m[0x470]=(byte)kind;
        r[0xf00]=93;
        r[0xf01]=(byte)(type==8?8:4);
        r[city*32]=2;
        m[0x471]=r[city*32+17]=131;
        r[city*32+10]=(byte)defense;
        return (m,r);
    }

    [Theory]
    [InlineData(8,1,2,84)]
    [InlineData(8,1,2,89)]
    [InlineData(9,4,11,84)]
    [InlineData(9,4,11,89)]
    public void FullDefenseKeepsBothPages(int type,int row,int city,int defense)
    {
        var (m,r)=Report(type,row,city,defense,10);
        var first=CityReport.TryRead(m,r,1)!;
        Assert.True(first.HasDetails);
        Assert.Equal(99-defense,first.ProtectionSpent);
        Assert.False(first.AllowsNext(null));
        Assert.False(first.AllowsNext(first));
        m[0x470]=0;
        var next=CityReport.TryRead(m,r,1)!;
        Assert.False(next.HasDetails);
        Assert.Equal(first.ProtectionSpent,next.ProtectionSpent);
        Assert.True(first.AllowsNext(next));
        Assert.False(first.AllowsNext(next with {CityId=4}));
        Assert.True(next.AllowsNext(null));
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(2,12)]
    [InlineData(4,34)]
    [InlineData(6,66)]
    [InlineData(8,84)]
    public void AnotherCityCanFollowUnprotectedFlood(int kind,int defense)
    {
        var (m,r)=Report(9,4,11,defense,kind);
        var flood=CityReport.TryRead(m,r,1)!;
        Assert.Equal(0,flood.ProtectionSpent);
        var (other,ram)=Report(9,6,14,10,2);
        var next=CityReport.TryRead(other,ram,1);
        Assert.NotNull(next);
        Assert.False(flood.HasDetails);
        Assert.True(flood.AllowsNext(next));
        Assert.False(flood.AllowsNext(flood));
        Assert.Null(CityReport.TryRead(m,r,0));
        m[0x304]=0;
        Assert.Null(CityReport.TryRead(m,r,1));
    }

    [Theory]
    [InlineData(10,83,4)]
    [InlineData(10,90,4)]
    [InlineData(0,40,4)]
    [InlineData(4,21,15)]
    public void RejectsImpossiblePage(int kind,int defense,int row)
    {
        var (m,r)=Report(9,row,11,defense,kind);
        Assert.Null(CityReport.TryRead(m,r,1));
    }
}
