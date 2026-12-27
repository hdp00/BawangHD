namespace BawangHD.Tests;

public sealed class TacticPreviewTests
{
    static readonly byte[] Rom=File.ReadAllBytes(Fixture.Rom);
    static readonly BattleTerrain Land=new(Rom,2);
    static readonly BattleUnit Caster=new(10,2,800,23,12),Enemy=new(0,1,900,24,12);
    readonly byte[] ram=new byte[8192];
    Battlefield field=new(BattlePhase.TacticReady,
        new(4,2,50,500,Caster.Troops,[Caster]),new(2,4,50,480,Enemy.Troops,[Enemy]),1,16,24,12,10)
        { EnemySlot=0,ProcessesQimen=true };

    public TacticPreviewTests()
    {
        (ram[0x3d9],ram[0x3da],ram[0x3e3])=(78,93,0x50);
        (ram[0x3cc],ram[0x3ce],ram[0x3d7])=(95,87,0x20);
    }

    TacticPreview Preview(int id,BattleUnit? target=null)=>
        TacticPreview.Read(Rom,ram,field,Land,Caster,id==11?Caster:target??Enemy,id);

    // Same synthetic records as tools/tactic_forecasts.py, with each of the
    // cartridge's 256 starting draws verified independently of this forecast.
    [Theory]
    [InlineData(0,163,200)]
    [InlineData(1,0,0,11,15)]
    [InlineData(3,109,156)]
    [InlineData(4,198,253)]
    [InlineData(6,163,200)]
    [InlineData(7,163,200)]
    [InlineData(9,109,156,11,15)]
    [InlineData(12,198,253)]
    [InlineData(13,235,434)]
    [InlineData(14,279,325)]
    public void DamageUsesSuccessfulRollBoundsOnly(int id,int min,int max,int least=0,int most=0)
    {
        var before=ram.ToArray();
        var preview=Preview(id);
        Assert.Equal(new EffectRange(min,max),preview.Soldiers);
        Assert.Equal(new EffectRange(least,most),preview.Health);
        Assert.Equal(preview.Soldiers,Preview(id).Soldiers);
        Assert.Equal(before,ram);
    }

    [Fact]
    public void CostsCapsAndPartialOrFatalHits()
    {
        Assert.Equal(new EffectRange(66,85),Preview(5).Rice);
        field=field with {Defense=field.Defense with {Rice=10}};
        Assert.Equal(new EffectRange(10,10),Preview(5).Rice);
        Assert.Equal(new EffectRange(60,60),Preview(0,Enemy with {Troops=60}).Soldiers);
        Assert.Equal(new EffectRange(0,0),Preview(13,Enemy with {Troops=0}).Soldiers);
        ram[0x3cc]=13;
        Assert.Equal(new EffectRange(0,156),Preview(9).Soldiers);
        ram[0x3cc]=5;
        Assert.Equal(new EffectRange(5,5),Preview(9).Health);
        Assert.Equal(default,Preview(9).Soldiers);
        (ram[0x3da],ram[0x3e3])=(100,0xf0);
        Assert.Equal(new EffectRange(34,280),Preview(0).Soldiers);
    }

    [Fact]
    public void LinkedAttacksRespectOrderPerUnitLimitsAndLevelGain()
    {
        BattleUnit left=new(2,3,41,23,12),right=new(1,4,900,25,12),diagonal=new(3,5,900,25,11);
        // Moving the caster one row keeps the intended enemy formation legal.
        field=field with {Defense=field.Defense with {Units=[right,diagonal,Enemy,left]}};
        ram[0x3e3]=0;
        (ram[0x3de],ram[0x3df])=(0xe7,3); // 999 XP
        var result=TacticPreview.Read(Rom,ram,field,Land,Caster with {Y=11},Enemy,7);
        Assert.Equal(new[]{Enemy,left,right},result.Hits.Select(h=>h.Unit));
        Assert.Equal(new EffectRange(41,41),result.Hits[1].Loss);
        Assert.Equal(new EffectRange(123,160),result.Hits[2].Loss);
        Assert.Equal(new EffectRange(277,351),result.Soldiers);
    }

    [Fact]
    public void StatusAllegianceAmbushAndConditionalDamage()
    {
        Assert.Equal(new EffectRange(3,3),Preview(2).Status);
        Assert.Equal(new EffectRange(4,5),Preview(10).Status);
        Assert.Equal(new EffectRange(6,9),Preview(15).Status);
        Assert.Equal(new EffectRange(80,150),Preview(15).NextDay);
        Assert.Equal(new EffectRange(35,35),Preview(15,Enemy with {Troops=35}).NextDay);
        field=field with {Day=30};
        Assert.Null(Preview(15).NextDay);
        field=field with {Day=1,ProcessesQimen=false,Defending=true};
        Assert.Null(Preview(15).NextDay);
        Assert.Equal(new EffectRange(5,8),Preview(15).Status);
        Assert.Equal(new EffectRange(311,404),Preview(11).Soldiers);
        ram[0x3e3]=0x7c;
        Assert.Equal(new EffectRange(496,589),Preview(11).Soldiers);
        ram[0x3cf]=71;
        Assert.Equal(0,Preview(8).Roll.Threshold);
        ram[0x3cf]=70;
        Assert.True(Preview(8).Roll.Threshold>0);
    }

    [Fact]
    public void ChallengeUsesAttackingSideAndExplosionUsesHitCorps()
    {
        var art=ClashPreview.Read(ram,2,1,false,TerrainKind.Plain);
        Assert.Equal(30,art.Challenge);
        Assert.Equal(0,ClashPreview.Read(ram,2,1,false,TerrainKind.Fort).Challenge);
        Assert.Equal(30,ClashPreview.Read(ram,2,1,true,TerrainKind.Fort).Challenge);
        Assert.Equal(new EffectRange(83,92),art.Foot);
        Assert.Equal(new EffectRange(54,60),art.Cavalry);
        Assert.Equal(new EffectRange(41,46),art.Officer);
    }

    [Theory]
    [InlineData(1000,0,1)]
    [InlineData(1000,4,1)]
    [InlineData(1000,5,2)]
    [InlineData(1000,8,2)]
    [InlineData(249,1,null)]
    [InlineData(249,0,1)]
    [InlineData(250,1,1)]
    public void DaysToEmptyRoundUpAndHandleZeroDailyCost(int troops,int rice,int? days)
    {
        var army=field.Attack with {Troops=troops,Rice=rice};
        Assert.Equal(days,army.DaysUntilEmpty);
        var both=field with {Attack=army,Defense=army};
        Assert.Equal(days==1?DefenseOutcome.AttackerOutOfRice:null,both.NextRations.Result);
        Assert.Equal(DefenseOutcome.TimeLimit,(both with {Day=30}).NextRations.Result);
    }
}
