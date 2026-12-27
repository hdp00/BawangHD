namespace BawangHD.Tests;

public sealed class TacticRulesTests
{
    [Theory]
    [InlineData(false,2,0,"")]
    [InlineData(true,3,4,"连环、十面埋伏")]
    [InlineData(false,4,2,"水攻、连弩")]
    [InlineData(true,5,0,"劫火")]
    [InlineData(false,6,5,"奇门遁甲")]
    [InlineData(true,7,2,"")]
    public void DailyExperienceBelongsToZhugeLiangAndAdvancesTheDayOnlyOnce(
        bool defending,int grade,int gain,string arts)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var rom=File.ReadAllBytes(Fixture.Rom);
        const byte id=0x6d;
        int slot=defending?0:10;
        var context=new PlayContext(defending?PlayScene.Defense:PlayScene.Battle,defending?0:1,defending?2:4);
        m[0x300]=m[0x304]=ram[0xfa1+slot]=255;
        (m[0x400],m[0x401])=defending?((byte)9,(byte)5):((byte)3,(byte)0);
        (m[0x500],m[0x501],m[0x504],m[0x506],m[0x507],m[0x509])=(7,6,128,3,0x24,20);
        (m[0x50e],m[0x52a])=(2,4);
        m[0x50f]=(byte)(defending?3:0);
        ram[2*32]=4;
        ram[4*32]=ram[0xf03]=2;
        m[0x51e]=m[0x51f]=1;
        m.AsSpan(0x600,120).Fill(255);
        (m[0x628],m[0x632])=(0,128);
        (m[0x600],m[0x614],m[0x60a],m[0x61e])=(4,4,5,5);
        m[0x664+slot]=m[0x42c]=id;
        m[0x664+10-slot]=51;
        m[0x52f]=(byte)slot;
        m[0x52c]=(byte)((grade-1)<<4);
        m[0x52e]=(byte)(gain switch {0=>91,5=>67,4=>75,_=>82});
        m[0x42f]=(byte)gain;
        m[0x42d]=arts==""?(byte)255:(byte)0;
        ram[0x3c1+12*id]=(byte)(m[0x52e]+gain);
        ram[0x3cb+12*id]=(byte)(grade<<4);
        Battlefield Read()=>Battlefield.Decode(context,m,ram,0,rom);
        var field=Read();
        Assert.Equal(BattlePhase.DayPromotion,field.Phase);
        Assert.Equal(defending,field.EnemyTurn);
        Assert.Equal(slot,field.ActiveSlot);
        var promoted=field.Promotion!;
        Assert.Equal((promoted.Unit.X,promoted.Unit.Y),(field.CursorX,field.CursorY));
        Assert.Equal(grade+1,promoted.Level);
        Assert.Equal(gain,promoted.Growth.Power-promoted.Growth.PreviousPower);
        Assert.Equal(arts,promoted.Tactics);
        Assert.Equal(arts!="",promoted.ExtraPage);
        var old=field with {Day=2,Phase=BattlePhase.EndDay,EnemyTurn=false};
        Assert.Equal(3,BattleController.ExpectedDay(old,field,true));
        Assert.Equal(3,BattleController.ExpectedDay(old with {Phase=BattlePhase.Village,Mobility=0},field,false));
        Assert.Equal(3,BattleController.ExpectedDay(field,field with {Phase=BattlePhase.SelectUnit},true));
        m[0x42d]=255;
        Assert.Equal(promoted with {ExtraPage=false},Read().Promotion);
        foreach(int offset in new[]{0x42c,0x42f,0x504,0x509,0x50f,0x52c,0x52f,0x300})
        {
            m[offset]^=1;
            Assert.Throws<InvalidDataException>(()=>Read());
            m[offset]^=1;
        }
        ram[0xfa1+slot]=0;
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData(true,false,1)]
    [InlineData(true,false,8)]
    [InlineData(true,true,9)]
    [InlineData(true,true,8)]
    [InlineData(false,false,9)]
    [InlineData(false,false,8)]
    [InlineData(false,true,1)]
    [InlineData(false,true,8)]
    public void CommanderCanBeLostBeforeTacticResultIsDismissed(bool defending,bool incoming,byte tactic)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        int casterSide=defending==incoming ? 1 : 0;
        int caster=casterSide*10,target=10-caster;
        bool joined=tactic==8;
        var context=new PlayContext(defending?PlayScene.Defense:PlayScene.Battle,1,defending?11:4);
        byte attack=(byte)(defending?1:2),defense=(byte)(defending?2:1);
        m[0]=0x26;
        m[1]=0xd3;
        m[0x300]=m[0x304]=m[0x52b]=255;
        m[0x400]=(byte)(defending?9:3);
        m[0x401]=(byte)(defending?5:0);
        m[0x500]=(byte)(incoming?8:5);
        m[0x501]=(byte)(incoming?(joined?11:15):8);
        m[0x504]=(byte)(casterSide<<7);
        m[0x507]=(byte)(attack*16+defense);
        m[0x506]=1;
        m[0x50e]=11;
        m[0x52a]=4;
        m[0x509]=m[0x50a]=ram[0xf8c]=(byte)caster;
        ram[0xf8e]=(byte)target;
        m[0x51e+casterSide]=(byte)(joined?2:1);
        m[0x51f-casterSide]=(byte)(joined?0:1);
        m[0x543]=m[0x580]=tactic;
        m.AsSpan(0x600,120).Fill(255);
        m[0x664+caster]=153;
        m[0x628+caster]=m[0x504];
        m[0x600+caster]=m[0x614+caster]=1;
        ram[0xf00]=120;
        ram[0xf03]=ram[4*32]=attack;
        ram[11*32]=defense;
        ram[0xf17]=131;
        ram[14*32]=2;
        ram[14*32+17]=131;
        ram[0xf3f]=(byte)(incoming?16:32);
        ram[0xf41]=16;
        ram.AsSpan(0xf47,40).Fill(255);
        m[0x42c]=51;
        if(joined)
        {
            m[0x664+target]=51;
            m[0x628+target]=m[0x504];
            m[0x600+target]=2;
            m[0x614+target]=1;
        }
        else
        {
            m[0x432]=51;
            ram[0x3cb+12*51]=3;
        }
        var field=Battlefield.Decode(context,m,ram);
        Assert.Equal(new TacticCommanderLoss(51,target,joined?DuelExit.ChangeSides:DuelExit.Fallen),field.TacticLoss);
        Assert.Equal(incoming,field.FriendlyCommanderLost);
        Assert.Equal(!incoming && defending,field.AttackerDefeated);
        Assert.Equal(!incoming && !defending,field.CommanderDefeated);
        Assert.Empty((incoming?field.Friendly:field.Enemy).Units);
        m[0x500]=12;
        m[0x501]=3;
        m[0x514]=(byte)(target/10);
        m[0x42c]=131;
        Assert.Equal(field.TacticLoss,TacticCommanderLoss.Report(m,ram));
        if(defending)
        {
            var report=DefenseReport.Decode(context with {Scene=PlayScene.DefenseReport},m,ram,File.ReadAllBytes(Fixture.Rom));
            Assert.Equal(51,report.Commander);
            Assert.Equal(!incoming,report.Held);
        }
        m[0x544]=255;
        Assert.Null(TacticCommanderLoss.Report(m,ram));
    }

    [Theory]
    [InlineData(false,false,0)]
    [InlineData(false,true,77)]
    [InlineData(true,false,77)]
    [InlineData(true,true,0)]
    public void MovementCanStopAtAnAmbushBeforeReturningControl(bool defending,bool computer,int remaining)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var context=new PlayContext(defending?PlayScene.Defense:PlayScene.Battle,defending?0:1,defending?2:4);
        bool attacker=defending==computer;
        int target=attacker?10:0,source=10-target;
        m[0x300]=m[0x304]=ram[0xf8b]=255;
        (m[0x400],m[0x401])=defending?((byte)9,(byte)5):((byte)3,(byte)0);
        (m[0x500],m[0x501],m[0x506],m[0x507])=(4,5,1,0x24);
        m[0x504]=(byte)(attacker?128:0);
        m[0x509]=ram[0xf8c]=(byte)target;
        m[0x50a]=m[attacker?0x4d8:0x4dc]=(byte)source;
        (m[0x50e],m[0x52a])=(2,4);
        ram[2*32]=4;
        ram[4*32]=ram[0xf03]=2;
        m[0x51e]=m[0x51f]=1;
        m.AsSpan(0x600,120).Fill(255);
        (m[0x628],m[0x632])=(0,128);
        (m[0x600],m[0x614],m[0x60a],m[0x61e])=(4,4,5,5);
        m[0x664+target]=222;
        m[0x664+source]=51;
        ram[0x3c8+222*12]=(byte)remaining;
        m[0x42c]=100;
        m[attacker?0x51c:0x51a]=(byte)(remaining+100);
        Battlefield Read()=>Battlefield.Decode(context,m,ram);
        var next=Read();
        Assert.Equal(computer,next.EnemyTurn);
        Assert.Equal(BattlePhase.Ambush,next.Phase);
        var report=next.Ambush!;
        Assert.Equal(51,report.Caster!.Officer);
        Assert.Equal(remaining,report.Target.Troops);
        Assert.Equal(100,report.Loss);
        if(!computer)
        {
            var before=next.Friendly with {Units=[report.Target with {Troops=remaining+100}],Troops=remaining+100};
            var old=attacker?next with {Attack=before}:next with {Defense=before};
            Assert.True(report.MatchesMove(old,next));
            Assert.False(report.MatchesMove(old with {Mobility=9},next));
        }
        ram[0xfa1+target]=255;
        Assert.Throws<InvalidDataException>(()=>Read());
        m[0x50a]=(byte)target;
        Assert.Null(Read().Ambush!.Caster);
        ram[0xf8c]=(byte)source;
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData(5,9)]
    [InlineData(4,6)]
    public void TacticGrowthUsesTheCasterBeforeRestoringTheCursor(byte phase,byte step)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var rom=File.ReadAllBytes(Fixture.Rom);
        m[0x500]=phase;
        m[0x501]=step;
        m[0x50a]=11;
        m[0x300]=m[0x304]=255;
        m[0x42c]=m[0x66f]=161;
        m[0x52c]=0x20;
        m[0x52e]=71;
        m[0x42f]=2;
        ram[0x3c1+12*161]=73;
        ram[0x3cb+12*161]=0x32;
        var growth=OfficerGrowth.ReadPrompt(m,ram,rom);
        Assert.Equal(new OfficerGrowth(161,71,73),growth);
        m[0x42d]=255;
        Assert.Equal(growth,OfficerGrowth.ReadPrompt(m,ram,rom));
        m[0x50a]=10;
        Assert.Throws<InvalidDataException>(()=>OfficerGrowth.ReadPrompt(m,ram,rom));
    }

    static readonly BattleUnit plain=new(1,38,507,25,10),forest=new(2,153,630,26,10),
        water=new(11,117,1000,24,12),otherWater=new(12,174,1000,25,12),
        fort=new(0,222,630,21,9),gate=new(13,167,1000,22,9),mountain=new(14,30,800,18,12),
        foot=new(15,68,500,19,12),chief=new(10,51,1000,29,16);

    [Fact]
    public void AllNativeCommandsHaveDistinctLabelsAndTerrainChecks()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        var map=new BattleTerrain(rom,2);
        Assert.Equal(new[]{6,5,4,6,7,8,8,8,10,9,9,10,10,8,12,10},
            Enumerable.Range(0,16).Select(id=>TacticState.MobilityCost(rom,id)));
        Assert.Equal(16,Enumerable.Range(0,16).Select(TacticState.Name).Distinct().Count());
        bool Valid(int id,BattleUnit from,BattleUnit to,params BattleUnit[] others)=>
            TacticState.Eligible(id,from,to,map,[to,..others]);
        foreach(int id in new[]{0,1,2,3})
        {
            Assert.True(Valid(id,plain,forest));
            Assert.False(Valid(id,plain,water));
        }
        Assert.True(Valid(4,plain,water));
        Assert.False(Valid(4,forest,plain));
        Assert.True(Valid(5,plain,chief));
        Assert.False(Valid(5,plain,water));
        Assert.True(Valid(6,gate,fort));
        Assert.False(Valid(6,plain,fort));
        Assert.True(Valid(7,water,forest,plain));
        Assert.False(Valid(7,water,forest));
        Assert.True(Valid(8,plain,water));
        Assert.False(Valid(8,plain,fort));
        Assert.True(Valid(9,mountain,foot));
        Assert.False(Valid(9,foot,mountain));
        foreach(int id in new[]{10,12})
        {
            Assert.True(Valid(id,plain,water,otherWater));
            Assert.False(Valid(id,plain,water));
            Assert.False(Valid(id,plain,water,otherWater with {Y=10}));
        }
        Assert.True(Valid(11,forest,forest));
        Assert.False(Valid(11,plain,plain));
        Assert.False(TacticState.Eligible(11,forest,forest,map,[],false));
        var shortUnit=forest with {Troops=99};
        Assert.False(Valid(11,shortUnit,shortUnit));
        Assert.True(Valid(13,fort,gate));
        Assert.False(Valid(13,fort,plain));
        Assert.True(Valid(14,water,forest,plain));
        Assert.False(Valid(14,plain,gate,fort));
        Assert.True(Valid(15,plain,forest));
        Assert.False(Valid(15,plain,fort));
        Assert.False(Valid(15,plain,water));
    }

    [Fact]
    public void DefectionAndAmbushHaveDifferentCostsAndKeepSlots()
    {
        var a=new BattleArmy(2,0,37,30,507,[plain]);
        var b=new BattleArmy(4,3,45,108,2000,[chief,water]);
        var joined=a with {Troops=1507,Units=[plain,water]};
        var left=b with {Troops=1000,Units=[chief]};
        Assert.True(BattleController.TacticChanges(8,false,117,a,joined,b,left,1,11));
        Assert.False(BattleController.TacticChanges(8,false,117,a,joined,b,b,1,11));
        Assert.False(BattleController.TacticChanges(8,false,51,a,joined,b,left,1,11));
        var ambush=a with {Troops=407,Units=[plain with {Troops=407}]};
        Assert.True(BattleController.TacticChanges(11,false,100,a,ambush,b,b,1,-1));
        Assert.False(BattleController.TacticChanges(11,false,100,a,a,b,b,1,-1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void ADeadOfficerMustBeAbsentAndIdentified(byte id)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        m[0x543]=id;
        m[0x42c]=m[0x432]=m[0x66f]=117;
        Assert.Null(TacticState.FallenOfficer(m,ram));
        m[0x66f]=255;
        Assert.Equal<byte?>(117,TacticState.FallenOfficer(m,ram));
        var a=new BattleArmy(2,0,37,30,507,[plain]);
        var b=new BattleArmy(4,3,45,108,2000,[chief,water]);
        var after=b with {Troops=1000,Units=[chief]};
        Assert.True(BattleController.TacticChanges(id,false,0,a,a,b,after,1,11,117));
        Assert.False(BattleController.TacticChanges(id,false,0,a,a,b,after,1,11,51));
        ram[0x3c0+12*117]=1;
        Assert.Null(TacticState.FallenOfficer(m,ram));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(12)]
    [InlineData(14)]
    public void MultipleHitsUseTheTotalAndRejectAnUnrelatedTransfer(int id)
    {
        var a=new BattleArmy(2,0,37,30,507,[plain]);
        var b=new BattleArmy(4,3,45,108,2000,[water,otherWater]);
        var lost=b with {Troops=1700,Units=[water with {Troops=800},otherWater with {Troops=900}]};
        Assert.True(BattleController.TacticChanges(id,false,300,a,a,b,lost,1,11));
        Assert.False(BattleController.TacticChanges(id,false,200,a,a,b,lost,1,11));
        Assert.False(BattleController.TacticChanges(id,false,300,a,a,b,lost with {Rice=1},1,11));
        Assert.False(BattleController.TacticChanges(4,false,300,a,a,b,lost,1,11));
    }

    [Theory]
    [InlineData(2,3)]
    [InlineData(4,300)]
    [InlineData(9,300)]
    [InlineData(10,3)]
    [InlineData(11,100)]
    [InlineData(15,6)]
    public void OpponentUsesTheSameEffectBuffers(byte id,int effect)
    {
        var m=new byte[2048];
        m[0x543]=id;
        m[0x42c]=44;
        m[0x42d]=1;
        m[0x65b]=0x63;
        Assert.Equal(new EnemyTacticResult(id,false,effect),EnemyTacticResult.Read(m,11));
        m[0x544]=255;
        Assert.Equal(new EnemyTacticResult(id,true,0),EnemyTacticResult.Read(m,11));
    }
}
