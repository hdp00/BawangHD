namespace BawangHD.Tests;

public sealed class PersonnelRulesTests
{
    [Fact]
    public void DirectScoutReviewAcceptsOnlyOccupiedForeignCities()
    {
        var cities=Enumerable.Range(0,30).Select(id=>
            new City(id,0,0,id switch {11 or 14=>1,4=>2,_=>-1},0,0,0,0,0,0,0,1,0,0)).ToArray();
        void Validate(DraftPage page,int target)=>new CommandDraft(page,Hundreds:1,Destination:target)
            .Validate(cities,new(PlayScene.Map,1,11),[],new byte[8192]);
        Validate(DraftPage.ScoutReview,-1);
        Validate(DraftPage.ScoutReview,4);
        Validate(DraftPage.ScoutMap,-1);
        Validate(DraftPage.ScoutReport,14);
        foreach(int id in new[]{-2,0,11,14,30})
            Assert.Throws<InvalidDataException>(()=>Validate(DraftPage.ScoutReview,id));
        Assert.Throws<InvalidDataException>(()=>Validate(DraftPage.ScoutMap,4));
        Assert.Throws<InvalidDataException>(()=>Validate(DraftPage.ScoutReport,-1));
    }

    [Theory]
    [InlineData(0,"平")]
    [InlineData(1,"山")]
    [InlineData(2,"水")]
    [InlineData(3,"—")]
    public void ScoutingReadsOnlyTheTwoTroopTypeBits(int type,string label)
    {
        var ram=new byte[8192];
        var officer=new Officer(131,85,60,92,500,70);
        for(int level=0;level<16;level++)
        for(int status=0;status<4;status++)
        {
            ram[0x3cb+12*officer.Id]=(byte)(level<<4 | type<<2 | status);
            Assert.Equal(label,ScoutOrder.TroopType(ram,officer));
        }
    }

    static (byte[] Work,byte[] Ram) Turn(int kind,int step)
    {
        var m=new byte[2048];
        var r=new byte[8192];
        m[0x300]=m[0x304]=255;
        m[0x400]=10;
        m[0x401]=(byte)kind;
        m[0x402]=(byte)step;
        m[0x40b]=m[0x42d]=r[0xf17]=131;
        m[0x408]=r[0xf18]=11;
        m[0x42c]=32;
        r[0xf00]=120;
        r[0xf03]=2;
        r[11*32]=2;
        r.AsSpan(11*32+17,10).Fill(255);
        r[11*32+17]=131;
        r[11*32+18]=32;
        r[0x3cb+32*12]=2;
        return (m,r);
    }

    [Fact]
    public void JoiningOfficerAlreadyHasASeatBeforeTheFirstPrompt()
    {
        var (m,r)=Turn(10,2);
        var first=CityReport.TryRead(m,r,1)!;
        Assert.Equal(32,first.Personnel!.Id);
        Assert.True(first.HasDetails);
        Assert.False(first.AllowsNext(null));
        m[0x402]=3;
        var next=CityReport.TryRead(m,r,1)!;
        Assert.True(first.AllowsNext(next));
        Assert.False(next.HasDetails);
        Assert.False(first.AllowsNext(next with {CityId=0}));
        Assert.True(next.AllowsNext(null));
        Assert.Null(CityReport.TryRead(m,r,2));
        r[11*32+18]=255;
        Assert.Null(CityReport.TryRead(m,r,1));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public void OfficersCanLeaveAnEmptyCity(bool departure,bool empty)
    {
        var (m,r)=Turn(departure?12:11,departure?7:2);
        m[0x40a]=(byte)(departure?2:32);
        m[0x40d]=131;
        m[0x40e]=m[0x408]=14;
        r[14*32]=(byte)(empty?7:2);
        r.AsSpan(14*32+17,10).Fill(255);
        if(!empty) r[14*32+17]=5;
        r[11*32+18]=255;
        r[0x3cb+32*12]=(byte)(departure?0:3);
        r[0x3c5+32*12]=14;
        var result=CityReport.TryRead(m,r,1)!;
        Assert.Equal(14,result.CityId);
        Assert.Equal(32,result.Personnel!.Id);
        Assert.True(result.AllowsNext(null));
        r[14*32+17]=32;
        Assert.Null(CityReport.TryRead(m,r,1));
    }

    [Fact]
    public void EmptyRealmDoesNotEndUntilTheOriginalClearsTheRuler()
    {
        var (m,r)=Turn(12,1);
        m[0x40a]=2;
        m[0x40c]=255;
        m[0x471]=14;
        m[0x42c]=131;
        r[11*32]=7;
        r.AsSpan(11*32+17,10).Fill(255);
        r[0x3cb+131*12]=3;
        var context=new PlayContext(PlayScene.Succession,1,11);
        Assert.Equal(SuccessionStage.Loss,Succession.Decode(m,r,context).Stage);
        m[0x401]=14;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
        r[0xf17]=255;
        Assert.Equal(SuccessionStage.Eliminated,Succession.Decode(m,r,context).Stage);
        r[14*32]=2;
        r[14*32+17]=5;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LastGarrisonLossRequiresAnOpponentAndAnEmptyRealm(bool trapped)
    {
        var (m,r)=Turn(4,1);
        (m[0x400],m[0x40a],m[0x40c],m[0x471])=(13,2,4,6);
        (m[0x500],m[0x501],m[0x507],m[0x50e])=(15,3,0x42,11);
        m[0x664]=m[0x52b]=(byte)(trapped?131:255);
        r[11*32]=r[0xf03]=4;
        r[11*32+17]=51;
        r[0x3cb+131*12]=3;
        var context=new PlayContext(PlayScene.Succession,1,11);
        var state=Succession.Decode(m,r,context);
        Assert.Equal(SuccessionStage.Loss,state.Stage);
        Assert.Empty(state.Cities);
        m[0x401]=6;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
        r[0xf17]=255;
        state=Succession.Decode(m,r,context);
        Assert.Equal(SuccessionStage.Eliminated,state.Stage);
        Assert.Equal(trapped,state.Trapped);
        Assert.False(state.NaturalDeath);
        m[0x40c]=255;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
        m[0x40c]=4;
        r[14*32]=2;
        r[14*32+17]=32;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
    }

    [Theory]
    [InlineData(SuccessionStage.Loss)]
    [InlineData(SuccessionStage.City)]
    [InlineData(SuccessionStage.Officer)]
    [InlineData(SuccessionStage.Confirm)]
    [InlineData(SuccessionStage.Elected)]
    public void NaturalDeathAndExpeditionPreservePlayerChoice(SuccessionStage stage)
    {
        var (m,r)=Turn(12,(int)stage);
        m[0x40a]=2;
        m[0x40c]=11;
        m[0x40d]=32;
        m[0x471]=14;
        m[0x42c]=(byte)(stage==SuccessionStage.Loss?131:32);
        r[11*32+17]=32;
        r[11*32+18]=255;
        r[0x3cb+131*12]=3;
        if(stage==SuccessionStage.Officer) { m[16]=0x58; m[17]=0xd7; }
        if(stage==SuccessionStage.Confirm) { m[16]=0xb0; m[17]=0xbf; }
        if(stage==SuccessionStage.Elected) r[0xf17]=32;
        var context=new PlayContext(PlayScene.Succession,1,11);
        var state=Succession.Decode(m,r,context);
        Assert.True(state.NaturalDeath);
        Assert.False(state.Trapped);
        Assert.Equal(stage,state.Stage);
        Assert.Equal(11,Assert.Single(state.Cities));
        Assert.Equal(stage>=SuccessionStage.Confirm?32:255,state.Candidate);
        m[0x400]=13;
        m[0x401]=4;
        m[0x470]=3;
        m[0x471]=6;
        m[0x472]=11;
        m[0x507]=0x21;
        m[0x52a]=11;
        var field=Succession.Decode(m,r,context);
        Assert.True(field.OnExpedition);
        Assert.False(field.NaturalDeath);
        Assert.Equal(stage,field.Stage);
        Assert.Equal(state.Candidate,field.Candidate);
        m[0x507]=0x31;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
        m[0x507]=0x21;
        r[0x3cb+131*12]=2;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
        m[0x400]=10;
        m[0x401]=12;
        m[0x471]=14;
        Assert.Throws<InvalidDataException>(()=>Succession.Decode(m,r,context));
    }
}
