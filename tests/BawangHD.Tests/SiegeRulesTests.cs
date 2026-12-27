namespace BawangHD.Tests;

public sealed class SiegeRulesTests
{
    [Fact]
    public void AreaAttackKeepsItsNameWhenTheProjectileLeavesTheBoard()
    {
        var m=new byte[2048];
        (m[0x540],m[0x541],m[0x549],m[0x54a],m[0x424],m[0x425])=(8,3,1,5,1,2);
        m[0x300]=m[0x304]=255;
        foreach(byte slot in new byte[]{0,1,11,16,17})
        {
            m[0x548]=slot;
            Assert.Equal(5,Skirmish.ResultArt(m,true));
        }
        Assert.Equal(-1,Skirmish.ResultArt(m,false));
        m[0x548]=1;
        m[0x541]=4;
        Assert.Equal(1,Skirmish.ResultArt(m,true));
        m[0x304]=0;
        Assert.Equal(-1,Skirmish.ResultArt(m,true));
    }

    [Fact]
    public void RepeatedSquadLoopNeedsAnInputWindowForTheSamePair()
    {
        var army=new BattleArmy(6,4,0,0,0,[]);
        var start=new Battlefield(BattlePhase.Orders,army,army,9,1,10,7,13){EnemySlot=0};
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x504],m[0x509],m[0x50a])=(3,3,128,0,13);
        (m[0x540],m[0x541],m[0x545],m[0x57a])=(1,2,17,54);
        var prior=(byte[])m.Clone();
        Assert.False(BattleRound.RepeatedPass(prior,m));
        m[0x57a]+=16;
        Assert.True(BattleRound.RepeatedPass(prior,m));
        Assert.False(BattleRound.CanRequest(start,m));
        foreach(int field in new[]{0x545,0x580,0x596,0x5ac,0x5c2})
        {
            m[field]++;
            Assert.False(BattleRound.RepeatedPass(prior,m));
            m[field]--;
        }
        m[0x540]=2;
        Assert.True(BattleRound.CanRequest(start,m));
        foreach(int field in new[]{0x568,0x569,0x509,0x50a,0x504})
        {
            m[field]++;
            Assert.False(BattleRound.CanRequest(start,m));
            m[field]--;
        }
        foreach(byte phase in new byte[]{1,3,4,5,10})
        {
            m[0x540]=phase;
            Assert.False(BattleRound.CanRequest(start,m));
        }
    }

    [Fact]
    public void LiangzhouOrdersCanOutlastFourBlocksAndStopAtTheNextDecision()
    {
        var army=new BattleArmy(6,4,0,0,0,[]);
        var start=new Battlefield(BattlePhase.Orders,army,army,9,1,10,7,13){EnemySlot=0};
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x504],m[0x509],m[0x50a])=(3,3,128,0,13);
        m[0x540]=2;
        Assert.True(BattleRound.NeedsMoreFrames(start,m,4800));
        Assert.Throws<InvalidDataException>(()=>BattleRound.NeedsMoreFrames(start,m,BattleRound.Limit));
        m[0x509]=1;
        Assert.False(BattleRound.NeedsMoreFrames(start,m,4800));
        m[0x509]=0;
        foreach(byte next in new byte[]{3,4,5,10})
        {
            m[0x540]=next;
            Assert.False(BattleRound.NeedsMoreFrames(start,m,6000));
        }
    }

    [Fact]
    public void OfficerAloneOnlyWhenDeployedAndLastFriendlySoldierIsGone()
    {
        var initial=new Skirmish(0,[TroopOrder.Hold],[],-1,-1);
        Assert.False(initial.OfficerAlone);
        var leader=new Squad(true,Corps.Officer,4,6,49);
        var opponent=new Squad(false,Corps.Cavalry,10,5,95);
        var soldier=new Squad(true,Corps.Archers,3,2,1);
        Assert.False((initial with {Squads=[leader,opponent,soldier]}).OfficerAlone);
        Assert.True((initial with {Squads=[leader,opponent,soldier with {Strength=0}]}).OfficerAlone);
        Assert.False((initial with {Squads=[opponent]}).OfficerAlone);
    }

    [Theory]
    [InlineData(0xbf,DefenseOutcome.DefenderOutOfRice)]
    [InlineData(0x51,DefenseOutcome.FortTaken)]
    public void ADefendingGovernorCanEvacuateWhileTheRulerRemainsAtHome(byte message,DefenseOutcome outcome)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var rom=File.ReadAllBytes(Fixture.Rom);
        for(int i=0;i<30;i++)
        {
            ram[32*i]=7;
            ram.AsSpan(32*i+17,10).Fill(255);
        }
        ram.AsSpan(0xf47,40).Fill(255);
        m.AsSpan(0x664,20).Fill(255);
        m.AsSpan(0x628,20).Fill(255);
        (m[0x400],m[0x401],m[0x500],m[0x501])=(9,5,12,3);
        (m[0x300],m[0x304],m[0x504],m[0x506],m[0x507])=(255,255,128,25,0x50);
        (m[0x50a],m[0x50e],m[0x50f],m[0x524],m[0x52a])=(message,27,3,24,28);
        m[0x664]=m[0x52b]=150;
        m[0x628]=0;
        m[0x66e]=201;
        ram[0xf00]=90;
        ram[0xf03]=ram[28*32]=5;
        ram[27*32]=ram[12*32]=0;
        m[0x42c]=ram[0xf07]=ram[12*32+17]=173;
        var result=DefenseReport.Decode(new(PlayScene.DefenseReport,6,27),m,ram,rom);
        Assert.Equal((outcome,150,1,true),(result.Outcome,result.Commander,result.RemainingOfficers,result.NeedsRegroup));
        m[0x500]=13;
        m[0x628]=m[0x664]=255;
        Assert.Equal(12,Regroup.LostCommanderHome(m,ram,27,0));
        ram[12*32+17]=255;
        Assert.Equal(-1,Regroup.LostCommanderHome(m,ram,27,0));
    }

    [Fact]
    public void OffensiveLossesAreOnlyAvailableWhenTheReportIsReady()
    {
        var m=new byte[2048];
        (m[0x500],m[0x501])=(7,3);
        (m[0x51a],m[0x51b],m[0x51c],m[0x51d],m[0x51e],m[0x51f])=(3,1,188,2,2,1);
        Assert.Throws<InvalidOperationException>(()=>AssaultResult.Decode(m,DefenseOutcome.Withdrawal));
        m[0x500]=12;
        Assert.Equal(new AssaultResult(DefenseOutcome.Withdrawal,700,259,1,2),
            AssaultResult.Decode(m,DefenseOutcome.Withdrawal));
        m[0x51e]=11;
        Assert.Throws<InvalidOperationException>(()=>AssaultResult.Decode(m,DefenseOutcome.Withdrawal));
    }

    [Theory]
    [InlineData(0,0x83,true)]
    [InlineData(255,3,true)]
    [InlineData(1,3,false)]
    [InlineData(0,2,false)]
    [InlineData(255,0,false)]
    public void FallenRequiresBothHealthAndDisposition(byte health,byte status,bool expected)
    {
        var ram=new byte[8192];
        ram[0x3c0+12*219]=health;
        ram[0x3cb+12*219]=status;
        Assert.Equal(expected,Regroup.FallenRecord(ram,219));
        Assert.False(Regroup.FallenRecord(ram,255));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void WithdrawalAtZeroHealthHasOneMoreAnnouncement(byte side)
    {
        var m=new byte[2048];
        (m[0x540],m[0x541],m[0x545])=(4,5,side);
        m[0x580+11*side]=254;
        m[0x515+2*side]=1;
        m[0x42c]=m[0x514+2*side]=m[0x560+side]=22;
        Assert.True(Skirmish.FatalWithdrawal(m));
        foreach(int index in new[]{0x42c,0x541,0x545,0x580+11*side,0x515+2*side,0x5ac+11*side})
        {
            m[index]^=1;
            Assert.False(Skirmish.FatalWithdrawal(m));
            m[index]^=1;
        }
    }

    [Theory]
    [InlineData(false,BattlePhase.Duel)]
    [InlineData(true,BattlePhase.Duel)]
    [InlineData(false,BattlePhase.Fallen)]
    [InlineData(true,BattlePhase.Fallen)]
    [InlineData(false,BattlePhase.Injury)]
    [InlineData(true,BattlePhase.Injury)]
    [InlineData(false,BattlePhase.Withdrawal)]
    [InlineData(true,BattlePhase.Withdrawal)]
    public void FinalAttackSpendsTwoAndWaitsForTheLastClashPrompt(bool defending,BattlePhase phase)
    {
        var atk=new BattleArmy(2,0,40,90,600,[new(10,5,600,2,3)]);
        var def=new BattleArmy(4,1,30,80,500,[new(0,51,500,2,4)]);
        var cmd=new Battlefield(BattlePhase.Command,atk,def,3,2,2,3,defending?0:10){Defending=defending};
        Assert.True(cmd.CanAttack);
        Assert.False((cmd with {Mobility=1}).CanAttack);
        var last=cmd with {Phase=phase,Mobility=0};
        var prompt=last with {Phase=BattlePhase.Injury};
        Assert.Equal(3,BattleController.ExpectedDay(last,prompt,true));
        Assert.False(BattleController.FieldAfterClash(last,prompt));
        var next=last with {Phase=BattlePhase.Incoming,EnemyTurn=true,Mobility=9,Day=defending?4:3};
        Assert.True(BattleController.FieldAfterClash(last,next));
        Assert.Equal(next.Day,BattleController.ExpectedDay(last,next,true));
        var ours=last with {Phase=BattlePhase.SelectUnit,Mobility=14,Day=4};
        Assert.True(BattleController.FieldAfterClash(last,ours));
        Assert.Equal(4,BattleController.ExpectedDay(last,ours,true));
        Assert.False(BattleController.FieldAfterClash(last with {Mobility=1},ours));
        Assert.False(BattleController.FieldAfterClash(last,ours with {Attack=atk with {Owner=3}}));
    }

    [Fact]
    public void EnemyCanWithdrawAfterAnInjuryWithoutAnotherMobilityCharge()
    {
        var atk=new BattleArmy(12,6,0,176,1000,[new(10,218,1000,11,16)]);
        var def=new BattleArmy(4,3,0,380,2500,[new(0,167,700,20,14),new(1,191,800,12,16),new(2,51,1000,19,14)]);
        var old=new Battlefield(BattlePhase.Injury,atk,def,2,17,11,16,10){EnemyTurn=true,EnemySlot=1};
        var next=old with {Phase=BattlePhase.EnemyRetreat,ActiveSlot=-1,
            Attack=atk with {Troops=690,Units=[atk.Units[0] with {Troops=690}]},
            Defense=def with {Troops=1700,Units=[def.Units[0],def.Units[1] with {Troops=0},def.Units[2]]}};
        Assert.True(BattleController.FieldAfterClash(old,next));
        Assert.Equal(2,BattleController.ExpectedDay(old,next,true));
        Assert.False(BattleController.FieldAfterClash(old,next with {Mobility=18}));
        Assert.False(BattleController.FieldAfterClash(old,next with {Phase=BattlePhase.Incoming}));
        Assert.False(BattleController.FieldAfterClash(old,next with {EnemyTurn=false}));
        Assert.False(BattleController.FieldAfterClash(old,next with {Defense=def with {Troops=3000}}));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandoffWaitsForEitherComputerArmyButNeverConfirmsPrompts(bool defending)
    {
        var m=new byte[2048];
        m[0x504]=(byte)(defending?128:0);
        m[0x50f]=3;
        bool Wait(int phase,int step)
        {
            m[0x500]=(byte)phase;
            m[0x501]=(byte)step;
            return BattleController.WaitingForHandoff(defending,m);
        }
        foreach(int step in new[]{0,1,2,3,4,5,8,12,13}) Assert.True(Wait(8,step));
        foreach(int step in new[]{6,9,11,15}) Assert.False(Wait(8,step));
        Assert.True(Wait(8,14));
        m[0x300]=m[0x304]=255;
        Assert.False(Wait(8,14));
        m[0x300]=m[0x304]=0;
        Assert.True(Wait(4,4));
        Assert.False(Wait(4,5));
        Assert.False(Wait(4,6));
        Assert.True(Wait(7,4));
        m[0x50f]=0;
        Assert.False(Wait(8,1));
        m[0x504]^=128;
        Assert.False(Wait(8,1));
        Assert.True(Wait(0,1));
        Assert.False(Wait(0,2));
        Assert.False(Wait(7,1));
        Assert.True(Wait(7,2));
        m[0x300]=255;
        Assert.True(Wait(7,3));
        m[0x304]=255;
        Assert.False(Wait(7,3));
        m[0x300]=0;
        Assert.True(Wait(7,3));
        Assert.True(Wait(7,5));
        Assert.False(Wait(7,6));
        Assert.True(Wait(7,7));
        Assert.False(Wait(9,9));
    }

    [Theory]
    [InlineData(0,0,0)]
    [InlineData(2345,7653,9998)]
    [InlineData(1,9998,9999)]
    [InlineData(1,9999,9999)]
    [InlineData(9999,9999,9999)]
    public void CapturedGoldAndRiceAreCappedSeparately(int brought,int seized,int expected)
    {
        Assert.Equal(expected,BattleController.CapturedStock(brought,seized));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void IncomingCommanderResultUsesOfficerIds(bool duel,bool defenderLost)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var m=new byte[2048];
        var ram=new byte[8192];
        var context=new PlayContext(PlayScene.DefenseReport,1,11);
        byte defender=131,attacker=51;
        m[0x300]=m[0x304]=m[0x52b]=255;
        m[0x400]=9;
        m[0x401]=5;
        m[0x500]=12;
        m[0x501]=3;
        m[0x504]=128;
        m[0x506]=1;
        m[0x507]=0x12;
        m[0x50e]=11;
        m[0x52a]=4;
        m[0x50a]=10;
        m[0x560]=attacker;
        m[0x561]=defender;
        m[0x562]=3;
        m[0x514]=(byte)(defenderLost?0:1);
        m[0x516]=duel ? attacker : defender;
        m[duel==defenderLost ? 0x515 : 0x517]=2;
        m[defenderLost ? 0x51e : 0x51f]=1;
        ram[0xf00]=120;
        ram[0xf03]=ram[4*32]=1;
        ram[11*32]=2;
        ram[0xf17]=defender;
        ram[0xf0f]=m[0x42c]=attacker;
        ram.AsSpan(0xf47,40).Fill(255);
        m.AsSpan(0x664,20).Fill(255);
        m.AsSpan(0x628,20).Fill(255);
        if(defenderLost)
        {
            m[0x66e]=attacker;
            m[0x632]=128;
            ram[0x3c0+12*defender]=(byte)(duel?0:255);
            ram[0x3cb+12*defender]=3;
            ram[14*32]=2;
            ram[14*32+17]=32;
            var result=DefenseReport.Decode(context,m,ram,rom);
            Assert.True(result.NeedsRegroup);
            Assert.Equal(0,result.RemainingOfficers);
            Assert.Equal(defender,result.Commander);
            Assert.Equal(DefenseOutcome.CommanderLost,result.Outcome);
            ram[14*32]=7;
            ram.AsSpan(14*32+17,10).Fill(255);
            Assert.False(DefenseReport.Decode(context,m,ram,rom).NeedsRegroup);
            m[0x509]=1;
            m[0x50a]=0x54;
            m[0x665]=32;
            m[0x629]=0;
            Assert.Equal(1,DefenseReport.Decode(context,m,ram,rom).RemainingOfficers);
        }
        else
        {
            m[0x664]=defender;
            m[0x628]=0;
            m[0x52d]=0x10;
            m[0x52f]=80;
            m[0x42f]=2;
            m[0x42d]=ram[0xfa1]=255;
            ram[0x3cb+12*defender]=0x22;
            ram[0x3c1+12*defender]=82;
            var result=DefenseReport.Decode(context,m,ram,rom);
            Assert.Equal(DefenseOutcome.AttackerCommanderLost,result.Outcome);
            Assert.Equal(attacker,result.Commander);
            Assert.Equal(new OfficerGrowth(defender,80,82),result.Growth);
            m[0x50a]=0x53;
            m[0x42c]=defender;
            m[0x629]=128;
            m[0x665]=8;
            Assert.True(DefenseReport.AttackerFell(m,ram));
        }
        m[0x516]=19;
        Assert.Throws<InvalidDataException>(()=>DefenseReport.Decode(context,m,ram,rom));
    }

    [Theory]
    [InlineData(true,true)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(false,false)]
    public void LeadershipDependsOnSlotAndSideNotInitiative(bool defending,bool responding)
    {
        var army=new BattleArmy(4,1,0,0,0,[]);
        var field=new Battlefield(BattlePhase.Fallen,army,army,1,4,0,0,defending?0:10)
            {Defending=defending,EnemyTurn=responding,EnemySlot=defending?10:0,Clash=new(0,[],[],0,23)};
        Assert.True(field.FriendlyCommanderLost);
        Assert.False((field with {ActiveSlot=defending?10:0}).FriendlyCommanderLost);
        var won=field with {Clash=new(0,[],[],23,0)};
        Assert.Equal(defending,won.AttackerDefeated);
        Assert.Equal(!defending,won.CommanderDefeated);
        var surrender=field with {Clash=new(0,[],[],95,28),EnemySurrendered=true};
        Assert.Equal(defending,surrender.AttackerDefeated);
        Assert.Equal(!defending,surrender.CommanderDefeated);
        Assert.Equal(new DuelResult(false,DuelExit.Reserve),surrender.CombatResult);
        var deputy=surrender with {EnemySlot=defending?11:1};
        Assert.False(deputy.AttackerDefeated || deputy.CommanderDefeated);
        var duel=field with {Phase=BattlePhase.Duel,Clash=null,Duel=new(DuelStep.Defeat,-1,0,23,true,0,true)};
        Assert.True(duel.FriendlyCommanderLost);
        Assert.Equal(defending,duel.DefenderDuelLost);
        Assert.Equal(!defending,duel.AttackingCommanderLost);
        var rivalLost=duel with {Duel=new(DuelStep.Defeat,-1,23,0,false,0,false)};
        Assert.Equal(defending,rivalLost.AttackerDefeated);
        Assert.Equal(!defending,rivalLost.CommanderDefeated);
    }

    [Theory]
    [InlineData(true,11)]
    [InlineData(false,11)]
    [InlineData(true,20)]
    [InlineData(false,20)]
    public void WinningSideAssignsExcessOfficersIncludingReserves(bool attacking,int count)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        byte attack=(byte)(attacking?2:1),defense=(byte)(attacking?1:2);
        var context=new PlayContext(PlayScene.Regroup,1,4);
        ram[0xf00]=120;
        ram[0xf03]=ram[11*32]=attack;
        ram[4*32]=defense;
        ram[0xf17]=1;
        ram.AsSpan(0xf47,40).Fill(255);
        m[0x300]=m[0x304]=255;
        m[0x400]=(byte)(attacking?3:9);
        m[0x401]=(byte)(attacking?0:5);
        m[0x500]=14;
        m[0x501]=2;
        m[0x504]=(byte)(attacking?128:0);
        m[0x507]=(byte)(attack*16+defense);
        m[0x50b]=(byte)(attacking?17:2);
        m[0x514]=(byte)(attacking?0:1);
        m[0x50e]=4;
        m[0x52a]=11;
        m.AsSpan(0x664,20).Fill(255);
        for(int i=0;i<10;i++)
        {
            int slot=i+(attacking?10:0);
            m[0x664+slot]=(byte)(i+1);
            m[0x628+slot]=m[0x504];
        }
        m[16]=0x6f;
        m[17]=0xbb;
        m[0x42c]=30;
        Assert.Throws<InvalidDataException>(()=>Regroup.Decode(m,ram,context));
        for(int i=10;i<count;i++) ram[(attacking?0xf5b:0xf47)+i-10]=(byte)(i+1);
        var group=Regroup.Decode(m,ram,context);
        Assert.True(group.Stationing);
        Assert.True(group.Choosing);
        Assert.Equal(count,group.Officers.Count);
        Assert.Empty(group.Routes);
        m[0x501]=5;
        m[0x540]=30;
        m[0x50a]=(byte)count;
        m[0x44c]=1;
        m[16]=0x34;
        m[17]=0xcf;
        m.AsSpan(0x580,20).Fill(255);
        for(int i=0;i<count;i++) m[0x42c+i]=(byte)(i+1);
        m[0x42c+count]=255;
        group=Regroup.Decode(m,ram,context);
        Assert.False(group.CanToggle(0));
        Assert.True(group.CanToggle(count-1));
        m[0x580]=0;
        Assert.Throws<InvalidDataException>(()=>Regroup.Decode(m,ram,context));
    }

    [Theory]
    [InlineData(DuelExit.Fallen)]
    [InlineData(DuelExit.Reserve)]
    [InlineData(DuelExit.ChangeSides)]
    public void LostGarrisonCommanderReturnsToRulerOnlyWhenAnotherCityExists(DuelExit exit)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        m[0x52b]=255;
        m[0x560]=153;
        m[0x563]=3;
        m[0x515]=(byte)exit;
        m[0x664]=exit==DuelExit.ChangeSides ? (byte)153 : (byte)255;
        m[0x628]=128;
        ram[0xf07+8]=222;
        ram[0x3cb+12*153]=3;
        ram[0xf5b]=153;
        Assert.Equal(-1,Regroup.LostCommanderHome(m,ram,4,1));
        ram[32*11]=1;
        ram[32*11+17]=222;
        Assert.Equal(11,Regroup.LostCommanderHome(m,ram,4,1));
        m[0x560]=222;
        Assert.Equal(-1,Regroup.LostCommanderHome(m,ram,4,1));
    }

    [Theory]
    [InlineData(DuelExit.Reserve)]
    [InlineData(DuelExit.ChangeSides)]
    public void RepelledAttackerMaySurviveOnTheDefendingSide(DuelExit exit)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        m[0x507]=0x21;
        m[0x514]=m[0x506]=1;
        m[0x52b]=255;
        m[0x52a]=4;
        ram[4*32]=2;
        m[0x516]=m[0x561]=8;
        m[0x563]=3;
        m[0x509]=10;
        m[0x664]=m[0x560]=153;
        m[0x42c]=ram[0xf07+16]=131;
        m[0x517]=(byte)exit;
        m[0x66e]=exit==DuelExit.ChangeSides ? (byte)8 : (byte)255;
        m[0x632]=128;
        Assert.False(DefenseReport.AttackerFell(m,ram));
        m[0x632]=exit==DuelExit.ChangeSides ? (byte)0 : (byte)255;
        ram[0xf47]=8;
        Assert.True(DefenseReport.AttackerFell(m,ram));
        m[0x516]=30;
        Assert.False(DefenseReport.AttackerFell(m,ram));
    }

    [Fact]
    public void LastAvailableSlotPreservesTheChoiceForTheRetreatingSide()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var cities=Enumerable.Range(0,30).Select(i=>new City(i,0,0,3,0,0,0,0,0,0,0,1,0,0)).ToArray();
        Assert.False(RetreatDestination.CanReceive(rom,cities,4,1));
        cities[11]=cities[11] with {Owner=1,Officers=10};
        Assert.False(RetreatDestination.CanReceive(rom,cities,4,1));
        cities[1]=cities[1] with {Owner=1,Officers=9};
        Assert.True(RetreatDestination.CanReceive(rom,cities,4,1));
        cities[1]=cities[1] with {Officers=10};
        Assert.False(RetreatDestination.CanReceive(rom,cities,4,1));
        cities[2]=cities[2] with {Owner=-1,Officers=0};
        Assert.True(RetreatDestination.CanReceive(rom,cities,4,1));
    }

    [Fact]
    public void NoSpaceReleasesOrdinaryOfficersAndTrapsTheRuler()
    {
        var ram=new byte[8192];
        ram[0x3c5+12*5]=4;
        ram[0x3cb+12*5]=0x18;
        ram[0x3cb+12*131]=3;
        Assert.True(Regroup.ReleasedAt(ram,[5,131],131,4));
        Assert.False(Regroup.ReleasedAt(ram,[5,131],131,11));
        ram[0x3cb+12*131]=2;
        Assert.False(Regroup.ReleasedAt(ram,[5,131],131,4));
        Assert.True(Regroup.ReleasedAt(ram,[5],131,4));
        Assert.False(Regroup.ReleasedAt(ram,[255],131,4));
    }

    [Theory]
    [InlineData(false,0xbe,1,31,DefenseOutcome.TimeLimit)]
    [InlineData(false,0xbf,1,30,DefenseOutcome.AttackerOutOfRice)]
    [InlineData(false,0xb5,0,2,DefenseOutcome.DefenderOutOfRice)]
    [InlineData(false,0x50,0,1,DefenseOutcome.FortTaken)]
    [InlineData(true,0xb5,1,31,DefenseOutcome.TimeLimit)]
    [InlineData(true,0xb5,1,30,DefenseOutcome.AttackerOutOfRice)]
    [InlineData(true,0xbf,0,2,DefenseOutcome.DefenderOutOfRice)]
    [InlineData(true,0x51,0,1,DefenseOutcome.FortTaken)]
    public void ReportsRequireTheMatchingSideAndCommander(bool defending,int message,int loser,int day,DefenseOutcome expected)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        m[0x300]=m[0x304]=255;
        m[0x504]=128;
        m[0x506]=(byte)day;
        m[0x507]=0x21;
        m[0x509]=(byte)(defending?0:message==0x50?13:10);
        m[0x50a]=(byte)message;
        m[0x50e]=4;
        m[0x50f]=(byte)(defending?3:0);
        m[0x514]=(byte)loser;
        m[0x52a]=11;
        m[0x664]=67;
        m[0x66e]=131;
        m[0x52b]=m[0x664+10*loser];
        m[0x42c]=(byte)(defending?67:131);
        ram[11*32]=2;
        ram[4*32]=1;
        ram[0xf03]=2;
        ram[0xf0f]=67;
        ram[0xf17]=131;
        ram[0xf0a+8*(defending?2:1)]=3;
        if(expected!=DefenseOutcome.AttackerOutOfRice) m[0x525]=1;
        if(expected!=DefenseOutcome.DefenderOutOfRice) m[0x523]=1;
        DefenseOutcome? Read()=>defending?DefenseReport.SiegeResult(m,ram):BattleController.AttackSiegeResult(m,ram);
        Assert.Equal(expected,Read());
        Assert.Null(DefenseReport.SiegeMessage(m,!defending));
        foreach(int offset in new[]{0x42c,0x504,0x50f,0x514,0x52b,0x304})
        {
            m[offset]^=1;
            Assert.Null(Read());
            m[offset]^=1;
        }
        if(expected==DefenseOutcome.TimeLimit)
        {
            m[0x525]=0;
            Assert.Equal(expected,Read());
        }
        if(expected==DefenseOutcome.AttackerOutOfRice)
        {
            m[0x525]=1;
            Assert.Null(Read());
        }
        if(expected==DefenseOutcome.DefenderOutOfRice)
        {
            m[0x525]=0;
            Assert.Null(Read());
        }
        m[0x506]=0;
        Assert.Null(Read());
    }
}
