namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class DefenseTests
{
    [Fact]
    public void ADeployedSuccessorIsStillTheRuler()
    {
        var ram=new byte[8192];
        ram[10*32]=2;
        ram[10*32+17]=255;
        ram[0xf17]=30;
        ram[0x3c0+30*12]=94;
        var ruler=Opening.Roster(ram)[1];
        Assert.Equal(("夏侯惇",94,1),(ruler.Name,ruler.Health,ruler.Cities));
        ram[0xf17]=255;
        Assert.Equal("曹操",Opening.Roster(ram)[1].Name);
    }

    [Fact]
    public void OnlyTheAttackingCommanderEndsTheSiegeAfterASortie()
    {
        var army=new BattleArmy(4,3,397,480,4000,[]);
        var defense=new BattleArmy(2,0,1038,1209,1748,[]);
        var field=new Battlefield(BattlePhase.Duel,army,defense,1,4,29,16,2)
        {
            Defending=true,EnemySlot=10,Duel=new(DuelStep.Defeat,-1,1,0,false,0,false)
        };
        Assert.True(field.AttackerDefeated);
        Assert.False(field.CommanderDefeated);
        Assert.False((field with {EnemySlot=11}).AttackerDefeated);
        Assert.False((field with {Defending=false}).AttackerDefeated);
        Assert.False((field with {Duel=field.Duel with {Step=DuelStep.Impact}}).AttackerDefeated);
        Assert.False((field with {Duel=field.Duel with {FriendlyHealth=0,EnemyHealth=60}}).AttackerDefeated);
        var clash=field with {Phase=BattlePhase.Fallen,Duel=null,Clash=new(-1,[],[],12,0)};
        Assert.True(clash.AttackerDefeated);
        Assert.False((clash with {Clash=clash.Clash with {FriendlyHealth=0}}).AttackerDefeated);
    }

    [Fact]
    public void EvacuationHasNoHomeUntilTheCommanderIsSent()
    {
        var report=new DefenseReport(11,7,2,0,0,0,0,false,DefenseOutcome.FortTaken);
        Assert.False(report.NeedsRegroup);
        var pending=report with {Commander=131,RemainingOfficers=3};
        Assert.True(pending.NeedsRegroup);
        Assert.False(pending.Held);
        var group=new Regroup(11,-1,131,[new(131,82,84,89,1000,97)],[new(14,4,false)],-1,0,[]);
        Assert.True(group.CommanderPending);
        Assert.Equal(0,group.Capacity);
        Assert.False(group.CanToggle(0));
        Assert.False((group with {Target=Regroup.Disperse}).CanToggle(0));
        Assert.True((group with {Target=14}).CanToggle(0));
        Assert.False((group with {Home=0}).CommanderPending);
    }

    [Fact]
    public void FireArrowUsesCommanderSlotAndFiveVisibleSquares()
    {
        var caster=new BattleUnit(1,38,507,25,10);
        var target=new BattleUnit(10,51,1000,29,16);
        Assert.True(TacticState.FireArrowInRange(caster,target));
        Assert.False(TacticState.FireArrowInRange(caster,target with {Y=17}));
        Assert.False(TacticState.FireArrowInRange(caster,target with {X=31}));
        Assert.False(TacticState.FireArrowInRange(caster,target with {Slot=11}));
        Assert.False(TacticState.FireArrowInRange(caster,target with {Slot=0}));
        Assert.True(TacticState.FireArrowInRange(target,caster with {Slot=0}));
    }

    [Fact]
    public void BatchCapacityAndRulerRestrictionsApplyOnlyToNewMarks()
    {
        Officer[] officers=[new(131,82,84,89,1000,97),new(5,77,79,56,700,59)];
        var group=new Regroup(11,14,131,officers,[new(14,9,false)],14,0,[]);
        Assert.True(group.CanToggle(0));
        Assert.True(group.CanToggle(1));
        Assert.False(group.CanToggle(2));
        var full=group with {Marked=[1]};
        Assert.False(full.CanToggle(0));
        Assert.True(full.CanToggle(1));
        var disperse=group with {Target=Regroup.Disperse,Routes=[]};
        Assert.False(disperse.CanToggle(0));
        Assert.True(disperse.CanToggle(1));
        Assert.False((group with {Target=-1}).CanToggle(1));
        Assert.True(new PlayContext(PlayScene.Regroup,1,11).Valid);
        Assert.False(new PlayContext(PlayScene.Regroup,1,30).Valid);
    }

    [Fact]
    public void CityNamesIncludeNeutralDestinations()
    {
        var labels=Enumerable.Range(0,30).Select(City.NameOf).ToArray();
        Assert.Equal(30,labels.Distinct().Count());
        Assert.All(labels,name=>Assert.InRange(name.Length,2,3));
        Assert.Equal("徐州",labels[10]);
        Assert.Equal("兖州",labels[11]);
        Assert.Equal("豫州",labels[14]);
        Assert.Equal("扬州",labels[16]);
    }

    [Fact]
    public void RoutesUseNativeOrderAndRetainFullDestinations()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        var cities=Enumerable.Range(0,30).Select(id=>new City(id,0,0,2,0,0,0,0,0,0,0,0,0,0)).ToArray();
        cities[11]=cities[11] with {Owner=1};
        Assert.Empty(RetreatDestination.Neighbors(rom,cities,11));
        cities[14]=cities[14] with {Owner=1,Officers=10};
        cities[10]=cities[10] with {Owner=-1};
        var routes=RetreatDestination.Neighbors(rom,cities,11);
        Assert.Equal(new RetreatDestination(14,10,false),routes[0]);
        Assert.True(routes[0].Full);
        Assert.Equal(new RetreatDestination(10,0,true),routes[1]);
        Assert.False(routes[1].Full);
    }

    [Fact]
    public void BingzhouUsesNativeMoveLimits()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        var zone=DeploymentZone.Read(rom,4,2);
        Assert.Equal(new DeploymentZone(17,5,26,14),zone);
        Assert.True(zone.Contains(17,5));
        Assert.True(zone.Contains(25,13));
        Assert.False(zone.Contains(16,9));
        Assert.False(zone.Contains(26,9));
        Assert.False(zone.Contains(21,4));
        Assert.False(zone.Contains(21,14));
        Assert.Throws<InvalidOperationException>(()=>DeploymentZone.Read(rom,11,2));
    }

    [Fact]
    public void AllDefenseRoutesRespectTheSkippedHardwareRow()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        int count=0;
        for(int city=0;city<30;city++)
        foreach(byte attacker in rom.AsSpan(0x21d82+8*city,8))
        {
            if(attacker==255) break;
            var area=DeploymentZone.Read(rom,attacker,city);
            Assert.InRange(area.Left,0,31);
            Assert.InRange(area.Right,area.Left+1,32);
            Assert.InRange(area.Top,0,19);
            Assert.InRange(area.Bottom,area.Top+1,20);
            Assert.False(area.Contains(area.Left,15));
            count++;
        }
        Assert.Equal(128,count);
    }
}
