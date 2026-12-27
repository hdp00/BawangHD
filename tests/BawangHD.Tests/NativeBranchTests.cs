using System.Text.Json;

namespace BawangHD.Tests;

// Each row contains only numeric inputs and outputs from tools/rom_probes.py.
// No emulated frames, campaign saves or live memory are involved.
public class NativeBranchTests
{
    static int[][] Rows(string name,int count)
    {
        var path=Path.Combine(Fixture.Root,"tests","BawangHD.Tests","RomResults.json");
        var rows=JsonSerializer.Deserialize<Dictionary<string,int[][]>>(File.ReadAllText(path))![name];
        Assert.Equal(count,rows.Length);
        return rows;
    }

    [Fact, Trait("Rom","war_news")]
    public void ComputerBattlesOnlyRevealTheWinnerOnTheResultPage()
    {
        foreach(var v in Rows("war_news",14))
        {
            var m=new byte[2048];
            var ram=new byte[8192];
            (m[0x400],m[0x401],m[0x3a],m[0x507],m[0x50e])=(9,(byte)v[6],11,(byte)v[2],(byte)v[3]);
            (ram[0xf03],ram[0xf8b],ram[0xf8c])=((byte)v[0],(byte)v[4],(byte)v[5]);
            foreach(int faction in v[..2])
            {
                ram[0xf07+8*faction]=(byte)(100+faction);
                ram[0xf0a+8*faction]=3;
            }
            Assert.Equal(6,v[8]);
            Assert.Equal(new WarBulletin(11,12,(byte)v[7],v[5]==0),WarBulletin.Read(m,ram));
            m[0x401]=9;
            Assert.Null(WarBulletin.Read(m,ram));
            m[0x401]=10;
            ram[0xf8b]=0xfe;
            Assert.Null(WarBulletin.Read(m,ram));
            ram[0xf8b]=0xfd;
            ram[0xf0a+8*v[1]]=0;
            Assert.Null(WarBulletin.Read(m,ram));
        }
    }

    [Fact, Trait("Rom","commander_exit")]
    public void OnlyEnemyCommanderWithdrawalEndsTheBattle()
    {
        foreach(var v in Rows("commander_exit",20))
        {
            int slot=v[0];
            bool defending=slot>=10;
            var army=new BattleArmy(4,1,0,0,0,[]);
            var field=new Battlefield(BattlePhase.EnemyRetreat,army,army,1,0,0,0,-1)
                {Defending=defending,EnemySlot=slot};
            Assert.Equal(v[1]==12,field.EnemyCommanderRetreating);
            Assert.False((field with {Phase=BattlePhase.Incoming}).EnemyCommanderRetreating);
            Assert.False((field with {Defending=!defending}).EnemyCommanderRetreating);
            if(!field.EnemyCommanderRetreating) continue;
            Assert.Equal(0,v[2]);
            var m=new byte[2048];
            var ram=new byte[8192];
            // After the ROM's report animation the same result must be ready (0C/03).
            (m[0x500],m[0x501],m[0x504],m[0x507],m[0x509],m[0x50b],m[0x50e])=
                ((byte)v[1],3,(byte)(defending?128:0),(byte)(defending?0x21:0x12),(byte)slot,11,4);
            (m[0x514],m[0x52b],m[0x52c])=((byte)v[3],(byte)v[4],(byte)v[5]);
            (m[0x664+slot],m[0x628+slot])=((byte)v[6],(byte)v[7]);
            (ram[11*32],ram[11*32+17])=(2,(byte)v[8]);
            Assert.True(DefenseReport.EnemyCommanderReturned(m,ram,defending));
            Assert.False(DefenseReport.EnemyCommanderReturned(m,ram,!defending));
            ram[11*32+17]=255;
            Assert.False(DefenseReport.EnemyCommanderReturned(m,ram,defending));
        }
    }

    [Fact, Trait("Rom","retreat_routes")]
    public void RetreatCapacityMatchesBothSidesBeforeAndAfterTheCommanderArrives()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var v in Rows("retreat_routes",300))
        {
            int city=v[0],owner=v[1],scenario=v[2];
            int last=Enumerable.Range(0,30).First(i=>City.Adjacent(rom,city,i));
            var cities=Enumerable.Range(0,30).Select(i=>
            {
                int faction=scenario switch {0=>6,3=>(i%3) switch {0=>-1,1=>6,_=>owner},_=>owner};
                int n=faction<0?0:scenario switch {0=>1,1=>10,2=>9,3=>i%11,_=>i==last?9:10};
                return new City(i,0,0,faction,0,0,0,0,0,0,0,n,0,0);
            }).ToArray();
            var routes=RetreatDestination.Neighbors(rom,cities,city,owner);
            Assert.Equal(v[6..],routes.SelectMany(r=>new[]{r.City,r.Officers}).ToArray());
            Assert.Equal(v[3]==1,RetreatDestination.CanReceive(rom,cities,city,owner));
            Assert.Equal(v[4],routes.ToList().FindIndex(r=>!r.Full));
            Assert.Equal(v[5],RetreatDestination.OpenSeats(routes,v[4]<0?0:1));
        }
    }

    [Fact, Trait("Rom","enemy_tactics")]
    public void EnemyEffectsUseTheCommittedActorAndActualLosses()
    {
        foreach(var v in Rows("enemy_tactics",62))
        {
            var m=new byte[2048];
            (m[0x501],m[0x509],m[0x50a],m[0x543],m[0x544])=(11,(byte)v[3],(byte)v[4],(byte)v[0],(byte)v[6]);
            (m[0x42c],m[0x42d],m[0x42f],m[0x650+v[5]])=((byte)v[7],(byte)v[8],(byte)v[9],(byte)v[10]);
            var result=EnemyTacticResult.Read(m,v[5]);
            Assert.Equal(10*v[1],m[0x509]);
            Assert.Equal(v[2]!=0,result.Failed);
            Assert.Equal(v[0],result.Id);
            if(result.Failed)
            {
                Assert.Equal(0,result.Effect);
                Assert.All(v[10..],loss=>Assert.Equal(0,loss));
                continue;
            }
            int expected=result.Id switch
            {
                1=>v[14],2 or 10=>v[10],5=>v[12],8=>v[5]+1,11=>v[13],15=>v[10]>>4,_=>v[11]
            };
            Assert.Equal(expected,result.Effect);
            Assert.True(expected>0);
            Assert.Equal(v[14],m[0x42f]);
            Assert.Equal(result.Id==8,v[15]==1);
        }
    }

    [Fact, Trait("Rom","tactic_status")]
    public void LingeringEffectsDependOnTheDailyOfficerScanAndActualTroops()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        const int record=0x3c0+12*0x6d;
        ram[record+1]=45;
        BattleUnit zhuge=new(10,0x6d,500,20,7);
        foreach(var v in Rows("tactic_status",56))
        {
            var initial=TacticStatus.Read((byte)v[6]);
            Assert.Equal(v[0]==15,initial.Qimen);
            Assert.Equal((v[0] switch {2=>2,10=>3,_=>5})+v[1]+v[2],initial.Remaining);
            bool active=TacticStatus.ProcessesQimen(ram,v[3]!=0?[zhuge]:[]);
            var forecast=initial.NextDay(rom,v[4],active);
            Assert.Equal(TacticStatus.Read((byte)v[7]).Remaining,forecast.Remaining);
            Assert.InRange(v[8],forecast.Minimum,forecast.Maximum);
            if(v[5]==0) Assert.Equal(v[8],forecast.Minimum);
            if(v[5]==70) Assert.Equal(v[8],forecast.Maximum);
        }
        ram[record+11]=3;
        Assert.False(TacticStatus.ProcessesQimen(ram,[zhuge]));
        ram[record+11]=ram[record+1]=0;
        Assert.False(TacticStatus.ProcessesQimen(ram,[zhuge]));
    }

    [Fact, Trait("Rom","tactic_links")]
    public void AreaPreviewMatchesOfficersActuallyHitOnSuccess()
    {
        var land=new BattleTerrain(File.ReadAllBytes(Fixture.Rom),2);
        foreach(var v in Rows("tactic_links",16))
        {
            var enemies=Enumerable.Range(0,(v.Length-3)/2-v[1])
                .Select(i=>new BattleUnit(i,(byte)(10+i),900,v[3+2*i],v[4+2*i])).ToArray();
            var hits=TacticState.Affected(v[0],enemies[0],land,enemies);
            Assert.Equal(v[2],hits.Sum(u=>1<<u.Slot));
        }
    }

    [Fact, Trait("Rom","tactic_targets")]
    public void TerrainAndTargetChecksMatchBothSidesForEveryTactic()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var land=new BattleTerrain(rom,2);
        var rows=Rows("tactic_targets",80);
        foreach(int id in Enumerable.Range(0,16))
            Assert.Equal([0,1],rows.Where(v=>v[0]==id).Select(v=>v[11]).Distinct().Order().ToArray());
        foreach(var v in rows)
        {
            var caster=new BattleUnit(v[1],2,v[4],v[2],v[3]);
            var target=v[0]==11?caster:new BattleUnit(v[6],1,1000,v[7],v[8]);
            var enemies=new List<BattleUnit>();
            if(v[0]!=11) enemies.Add(target);
            if(v[9]!=255) enemies.Add(new(v[6]/10*10+2,3,800,v[9],v[10]));
            Assert.Equal(v[11]==1,TacticState.Eligible(v[0],caster,target,land,enemies,v[5]==1));
            Assert.Equal(v[12],TacticState.MobilityCost(rom,v[0]));
        }
    }

    [Fact, Trait("Rom","tactic_rolls")]
    public void PlayerRollAndCostMatchEveryEffectEntry()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        foreach(var v in Rows("tactic_rolls",80))
        {
            (ram[0x3da],ram[0x3dc],ram[0x3e3])=((byte)v[1],(byte)v[2],(byte)(v[3]<<4));
            (ram[0x3ce],ram[0x3cf],ram[0x3d7])=((byte)v[4],(byte)v[7],(byte)(v[5]<<4));
            var caster=new BattleUnit(10,2,100,9,15+v[6]);
            var target=v[0]==11?caster:new BattleUnit(0,1,900,9,14);
            Assert.Equal(new TacticForecast(v[0]==11?0:v[6],v[8]),TacticForecast.Read(rom,ram,v[0],caster,target));
            Assert.Equal(v[9],18-TacticState.MobilityCost(rom,v[0]));
            if(v[0]==5)
            {
                var turned=caster with {Slot=1};
                Assert.Equal(v[8],FireArrowForecast.Read(rom,ram,turned,target,500,[target]).Threshold);
                Assert.False(TacticState.FireArrowInRange(turned,target,[]));
            }
        }
    }

    [Fact, Trait("Rom","march_targets")]
    public void MarchChecksAdjacencyAndBothAllianceNibblesIncludingNeutralCities()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        foreach(var v in Rows("march_targets",168))
        {
            ram[11*32]=(byte)v[0];
            ram[v[2]*32]=(byte)v[1];
            ram[0xf0b+8*v[0]+v[1]/2]=(byte)v[3];
            var cities=City.ReadOpening(rom,ram);
            Assert.Equal(v[4]!=0,ExpeditionOrder.CanTarget(rom,ram,cities[11],cities[v[2]]));
        }
    }

    [Fact, Trait("Rom","occupation")]
    public void VacantCitiesAcceptTheArmyAndCapEachResourceIndependently()
    {
        foreach(var v in Rows("occupation",12))
        {
            int[] army=v[0] switch {1=>[42],2=>[131,42],_=>Enumerable.Range(35,10).ToArray()};
            Assert.Equal(v[3],ExpeditionOrder.Stored(v[1],10));
            Assert.Equal(v[4],ExpeditionOrder.Stored(v[2],100));
            Assert.Equal(2,v[5]);
            Assert.Equal(army.Contains(131)?10:11,v[6]);
            Assert.Equal((0,0),(v[7],v[8]));
            Assert.Equal(army.Concat(Enumerable.Repeat(255,10-army.Length)).ToArray(),v[9..]);
        }
    }

    [Fact, Trait("Rom","sorties")]
    public void GovernorLeadsDefenseAndTheFirstRemainingOfficerHoldsTheCity()
    {
        foreach(var v in Rows("sorties",23))
        {
            var roster=Enumerable.Range(20,v[0]).Select(i=>(byte)i).ToArray();
            (roster[0],roster[v[1]])=(roster[v[1]],roster[0]);
            var army=roster.Where((_,i)=>(v[2]&(1<<i))!=0).ToArray();
            var guards=ExpeditionOrder.Garrison(roster,army);
            Assert.Equal(v[3]==1,guards.Length==0);
            Assert.Equal(v[4],roster[0]);
            Assert.Equal(35,v[5]);
            Assert.Equal(v[6],army[^1]);
            Assert.Equal(v[7],guards.Length==0?7:2);
            Assert.Equal(v[8..],guards.Select(x=>(int)x).Concat(Enumerable.Repeat(255,10-guards.Length)).ToArray());
            var ram=new byte[8192];
            ram[14*32]=(byte)v[7];
            for(int i=0;i<10;i++) ram[14*32+17+i]=(byte)v[8+i];
            Assert.True(ExpeditionOrder.OriginMatches(ram,14,2));
            ram[14*32]=7;
            ram[14*32+26]=90;
            Assert.False(ExpeditionOrder.OriginMatches(ram,14,2));
            ram[14*32]=1;
            Assert.False(ExpeditionOrder.OriginMatches(ram,14,2));
        }
    }

    [Fact, Trait("Rom","succession")]
    public void CpuSuccessionReportsTheChosenLordOrTheLossOfTheFaction()
    {
        byte[] preferred=[218,9,132,137,224,66,180];
        foreach(var v in Rows("succession",35))
        {
            var m=new byte[2048];
            var ram=new byte[8192];
            (m[0x400],m[0x401],m[0x40],m[0x38])=(9,(byte)v[6],(byte)v[0],(byte)v[3]);
            int lord=0xf07+8*v[0];
            (ram[lord],ram[lord+3],ram[0xf8b])=((byte)v[4],3,(byte)v[5]);
            (m[0x42c],m[0x27])=((byte)v[7],(byte)v[8]);
            byte? next=v[1]<0 ? null : v[1]==1 ? preferred[v[0]] : (byte)(v[1]>v[2]?5:6);
            var expected=new RealmNotice(173,next);
            Assert.Equal(expected,RealmNotice.Read(m,ram));
            if(next.HasValue)
            {
                (m[0x401],m[0x42c])=(12,next.Value);
                Assert.Equal(expected,RealmNotice.Read(m,ram));
            }
            ram[0xf8b]=1;
            Assert.Null(RealmNotice.Read(m,ram));
        }
    }

    [Fact, Trait("Rom","cursors")]
    public void SelectUnitUsesTheMapCursorAfterTheEnemyMoves()
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var context=new PlayContext(PlayScene.Battle,Opening.RulerIndex(2),24);
        (m[0x501],m[0x504],m[0x506],m[0x507])=(2,128,8,0x20);
        (m[0x50e],m[0x52a],ram[24*32])=(19,24,2);
        m[0x300]=m[0x304]=255;
        m[0x51e]=m[0x51f]=1;
        Array.Fill(m,(byte)255,0x600,0x78);
        foreach(int slot in new[]{0,10})
        {
            m[0x664+slot]=(byte)(slot+1);
            m[0x628+slot]=(byte)(slot==10 ? 128 : 0);
            m[0x600+slot]=13;
            m[0x614+slot]=5;
        }
        foreach(var v in Rows("cursors",10))
        {
            for(int i=0;i<4;i++) (m[i],ram[0xf3f+i])=((byte)v[i],(byte)v[4+i]);
            (m[0x60a],m[0x61e])=((byte)v[8],(byte)v[9]);
            var field=Battlefield.Decode(context,m,ram);
            Assert.Equal((v[8],v[9]),(field.CursorX,field.CursorY));
            Assert.Equal(BattlePhase.SelectUnit,field.Phase);
            (m[0x501],m[0x509],m[0x50a],m[16],m[17])=(3,10,10,0x9b,0xa1);
            Assert.Equal(10,Battlefield.Decode(context,m,ram).ActiveSlot);
            m[0x501]=2;
        }
        (m[0],m[1],m[2],m[3])=(5,0,12,0);
        Assert.Throws<InvalidDataException>(()=>Battlefield.Decode(context,m,ram));
        m[2]=13;
        ram[0xf42]=2;
        Assert.Throws<InvalidDataException>(()=>Battlefield.Decode(context,m,ram));
    }

    [Fact, Trait("Rom","clash_arts")]
    public void SkirmishTacticsUseSeparatePointsAndOrderLimitsForEachSide()
    {
        foreach(var v in Rows("clash_arts",82))
        {
            var m=new byte[2048];
            int side=v[0],points=v[1],index=v[3];
            (m[0x540],m[0x541],m[0x549],m[0x54a],m[0x54b])=(8,2,(byte)side,(byte)v[2],1);
            (m[17],m[18],m[0x424],m[0x425])=(0xaf,(byte)index,(byte)(index%2),(byte)(index/2));
            m[0x572+side]=(byte)points;
            m.AsSpan(0x580,88).Fill(255);
            Assert.True(Skirmish.Menu(m,side==1));
            Assert.False(Skirmish.Menu(m,side==0));
            var view=Skirmish.Read(m,BattlePhase.ClashTactics,side==1);
            Assert.Equal(index,view.Art);
            Assert.Equal(points,view.Points);
            Assert.Equal(v[2],Skirmish.LastArt(points));
            Assert.Equal(v[4],Skirmish.Cost(index));
            Assert.Equal(v[5]==1,points>=v[4]);
            Assert.Equal(v[6],points-v[4]*v[5]);
            Assert.Equal(5,view.OrderCount(0));
            Assert.Equal(4,view.OrderCount(1));
            for(int i=0;i<4;i++)
            {
                m[0x574+i]=(byte)(1<<(4*side));
                Assert.True(Skirmish.Effect(m,side));
                Assert.False(Skirmish.Effect(m,1-side));
                m[0x574+i]=0;
            }
            m[0x54b]=0;
            Assert.Equal(4,Skirmish.Read(m,BattlePhase.Orders,side==1).OrderCount(0));
        }
    }

    [Fact, Trait("Rom","investments")]
    public void ProjectLimitsAndPriceRangesMatchAllAcceptedRolls()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var group in Rows("investments",84).GroupBy(v=>(v[0],v[1],v[3])))
        {
            var (project,value,iq)=group.Key;
            var city=new City(0,0,0,0,0,0,value*100,value,value,value,0,0,0,0);
            var range=InvestmentQuote.Read(rom,city,(Investment)project,iq);
            Assert.Equal(group.First()[2]==0,range.Full);
            Assert.Equal(group.Min(row=>row[5]),range.Minimum);
            Assert.Equal(group.Max(row=>row[5]),range.Maximum);
            Assert.False(range.Available(range.Minimum-1));
            Assert.Equal(!range.Full,range.Available(range.Minimum));
            Assert.Equal(new InvestmentQuote(false,0,0),InvestmentQuote.Read(rom,city,Investment.Search,iq));
        }
    }

    [Fact, Trait("Rom","treaties")]
    public void BothSidesObserveTheSameExpiryAfterThePlayersDecision()
    {
        foreach(var v in Rows("treaties",28))
        {
            int source=v[0],target=v[1],action=v[2];
            int left=0xf0b+8*source+target/2,right=0xf0b+8*target+source/2;
            var ram=new byte[8192];
            (ram[left],ram[right])=((byte)v[3],(byte)v[4]);
            int months=action switch {0=>AllianceOrder.IncomingMonths,2=>AllianceOrder.OutgoingMonths,_=>0};
            Assert.Equal(months,AllianceOrder.Duration(ram,source,target));
            Assert.Equal(months,AllianceOrder.Duration(ram,target,source));
            Assert.Equal(5,(ram[left]>>(4*((target^1)&1)))&15);
            Assert.Equal(5,(ram[right]>>(4*((source^1)&1)))&15);
            Assert.Equal(months,v[5]);
            Assert.Equal((100+v[6],1+v[7]),AllianceOrder.Expires(new Calendar(199,12,source,0),months));
            (ram[left],ram[right])=((byte)v[8],(byte)v[9]);
            Assert.Equal(0,AllianceOrder.Duration(ram,source,target));
            Assert.Equal(0,AllianceOrder.Duration(ram,target,source));
            if(action<2) Assert.Equal(action==0?(104,276):(200,180),(v[10],v[11]));
        }
    }

    [Fact, Trait("Rom","gifts")]
    public void AllianceNoticeMatchesWhatBothCapitalsActuallyTransfer()
    {
        foreach(var v in Rows("gifts",6))
        {
            var (m,ram)=ForeignMissionTests.Sample(true);
            m[0x39]=(byte)v[0];
            for(int i=0;i<3;i++) m[0x42f+i]=(byte)v[1+i];
            (m[0x3a],m[0x3b])=((byte)v[4],(byte)v[5]);
            var report=ForeignMission.Decode(m,ram,1)!;
            Assert.Equal(11,report.CityId);
            var offer=report.Mission!;
            Assert.Equal(v[0]!=0,offer.Rice);
            Assert.Equal(v[1]+256*v[3],offer.Gift);
            int gold=offer.Rice?0:offer.Gift, rice=offer.Rice?offer.Gift:0;
            Assert.Equal((v[6],v[7],v[8],v[9]),(1000-gold,1000-rice,350+gold,350+rice));
        }
    }

    [Fact, Trait("Rom","surrender")]
    public void SurroundedCpuOfficerCanSurrenderWithPositiveHealth()
    {
        foreach(var v in Rows("surrender",6))
        {
            var m=new byte[2048];
            bool responding=v[0]==0;
            (m[0x540],m[0x541],m[0x42c])=(4,1,(byte)v[3]);
            for(int i=0;i<4;i++)
                (m[0x514+i],m[0x560+i])=((byte)v[4+i],(byte)v[8+i]);
            m[0x5ac+v[0]*11]=(byte)(v[2]-1);
            Assert.True(Skirmish.Surrender(m,responding));
            Assert.False(Skirmish.Surrender(m,!responding));
            m[0x515]=2;
            Assert.False(Skirmish.Surrender(m,responding));
            m[0x515]=3;
            m[0x42c]=255;
            Assert.False(Skirmish.Surrender(m,responding));
        }
    }

    [Fact, Trait("Rom","placement")]
    public void PlacementWaitsForScrollAndPortraitBeforeDirectionsAndConfirm()
    {
        var m=new byte[2048];
        foreach(var v in Rows("placement",7))
        {
            (m[0x508],m[0x7e],m[0x40d],m[0x300],m[0x304])=((byte)v[0],(byte)v[1],(byte)v[2],(byte)v[3],(byte)v[4]);
            Assert.Equal(v[5]!=0,BattleController.DeploymentReady(m,false));
            Assert.Equal(v[6]!=0,BattleController.DeploymentReady(m,true));
        }
    }

    [Fact, Trait("Rom","first_orders")]
    public void FirstOrdersIgnorePreviousSquadsUntilNativeDeployment()
    {
        foreach(var v in Rows("first_orders",4))
        {
            var m=new byte[2048];
            int[] addresses=[0x54b,0x54c,0x566,0x567,0x580,0x5c2];
            for(int i=0;i<addresses.Length;i++) m[addresses[i]]=(byte)v[i+1];
            var first=Skirmish.Read(m,BattlePhase.Orders,v[0]!=0);
            Assert.Empty(first.Squads);
            Assert.Equal(-1,first.EnemyHealth);
            m[0x54b]=m[0x54c]=1;
            Assert.Throws<InvalidDataException>(()=>Skirmish.Read(m,BattlePhase.Orders,v[0]!=0));
            m[0x580]=1;
            Assert.Equal(22,Skirmish.Read(m,BattlePhase.Orders,v[0]!=0).Squads.Count);
        }
    }

    [Fact, Trait("Rom","alliances")]
    public void AlliancePreviewMatchesNativeOfferThresholdAndPrice()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var v in Rows("alliances",20))
        {
            var f=AllianceForecast.Calculate(rom,v[0],v[1],v[2],v[3],v[4]);
            Assert.Equal(v[5],f.Threshold);
            Assert.Equal(v[7]!=0,v[6]<f.Threshold);
            if(v[7]!=0) Assert.Equal(v[8],f.Tribute);
        }
    }

    [Fact, Trait("Rom","prompts")]
    public void IncomingAndEnemyTacticsWaitForBothDisplayQueues()
    {
        var m=new byte[2048];
        foreach(var v in Rows("prompts",5))
        {
            (m[0x300],m[0x304])=((byte)v[0],(byte)v[1]);
            Assert.Equal(v[2],v[3]);
            Assert.Equal(v[2]!=0,BattleController.PromptReady(m));
            (m[0x500],m[0x501],m[0x540],m[0x541])=(3,3,4,1);
            Assert.Equal(v[5]==0,Skirmish.DrawingDefeat(m));
            foreach(byte phase in new byte[]{3,4,5})
            {
                m[0x541]=phase;
                Assert.Equal(v[5]==0,Skirmish.DrawingWithdrawal(m));
                m[0]=0x81;
                Assert.True(Skirmish.DrawingWithdrawal(m));
                m[0]=0;
            }
            (m[0x500],m[0x501],m[0x50f])=(8,14,3);
            foreach(bool defending in new[]{true,false})
            {
                m[0x504]=(byte)(defending?128:0);
                Assert.Equal(v[4]==0,BattleController.WaitingForHandoff(defending,m));
            }
        }
    }

    [Fact, Trait("Rom","market")]
    public void MarketClampsTheActualBalancesAfterQuoting()
    {
        foreach(var v in Rows("market",12))
        {
            bool sell=v[0]!=0;
            var m=new byte[2048];
            (m[0x492],m[0x493])=((byte)v[3],(byte)v[8]);
            int rate=MarketOrder.ReadRate(m);
            Assert.Equal(v[3],rate);
            Assert.Equal(v[5],sell?v[4]*rate/100:v[4]*100/rate);
            Assert.Equal((v[6],v[7]),MarketOrder.Balance(sell,v[1],v[2],v[5],v[4]));
        }
    }

    [Fact, Trait("Rom","allocation")]
    public void PartialHundredsMoveThroughTheReserveBeforeReinforcing()
    {
        foreach(var v in Rows("allocation",30))
        {
            int delta=RecruitOrder.Adjustment(v[0],v[1],v[2]!=0);
            Assert.Equal(v[3],v[0]+delta);
            Assert.Equal(v[4],v[1]-delta);
        }
    }

    [Fact, Trait("Rom","fire_arrows")]
    public void FireArrowPreviewMatchesTheCartridgeAcrossTheSkippedRow()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        foreach(var v in Rows("fire_arrows",30))
        {
            (ram[0x3da],ram[0x3ce])=((byte)v[1],(byte)v[2]);
            (ram[0x3e3],ram[0x3d7])=((byte)(v[3]<<4),(byte)(v[4]<<4));
            var shot=FireArrowForecast.Read(rom,ram,new(10,2,500,9,15+v[0]),new(0,1,500,9,14),v[5]);
            Assert.Equal(new FireArrowForecast(v[0],v[6],v[7],v[11]),shot);
            for(int i=7;i<=11;i++) Assert.InRange(v[i],shot.Minimum,shot.Maximum);
        }
    }

    [Fact, Trait("Rom","recruiting")]
    public void RecruitmentUsesTheBinaryAmountAndWholeHundreds()
    {
        foreach(var v in Rows("recruiting",13))
        {
            int limit=RecruitOrder.Limit(v[0],v[1]);
            Assert.Equal(limit,v[2]);
            Assert.Equal(limit,v[3]);
            Assert.Equal(v[0]-limit*20,v[4]);
            Assert.Equal(v[1]+limit*100,v[5]);
        }
    }

    [Fact, Trait("Rom","duel_offers")]
    public void BothSidesCanWaitForAcceptOrDeclineAtTheDuelOffer()
    {
        foreach(var v in Rows("duel_offers",12))
        {
            var m=new byte[2048];
            (m[0x560],m[0x561],m[0x5ac],m[0x5b7])=(141,41,92,50);
            (m[0x57c],m[18])=((byte)v[0],(byte)v[1]);
            int[] fields=[0x42c,16,17,0x300,0x304,0x540,0x541];
            for(int i=0;i<fields.Length;i++) m[fields[i]]=(byte)v[i+3];
            bool ready=v[7]==255;
            Assert.Equal(ready,Skirmish.IsDuelOffer(m));
            Assert.Equal(!ready || v[2]==0 ? (10,5) : v[1]==0 ? (5,0) : (3,3),(v[10],v[11]));
            foreach(var index in new[]{0x42c,16,17,0x300,0x540,0x541,0x57c,18})
            {
                m[index]^=2;
                Assert.False(Skirmish.IsDuelOffer(m));
                m[index]^=2;
            }
        }
    }

    [Fact, Trait("Rom","schemes")]
    public void SchemePreviewsMatchBothComparisonsAndAllFourReductionRolls()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var v in Rows("schemes",51))
        {
            var ram=new byte[8192];
            var agent=new Officer(2,100,1,v[0],1,v[1]);
            ram[0x3cb+12*agent.Id]=(byte)((v[2]<<4)|9);
            Assert.Equal(new SchemeForecast(v[4],0,0),SchemeForecast.Read(rom,ram,true,agent,v[3]));
            Assert.Equal(new SchemeForecast(v[5],v[6],v[7]),SchemeForecast.Read(rom,ram,false,agent,v[3]));
        }
    }

    [Fact, Trait("Rom","order_digits")]
    public void OrderCountDrawingCanInterruptNavigationAtAnyUnitsDigit()
    {
        foreach(var row in Rows("order_digits",31))
        {
            var m=new byte[2048];
            for(int i=1;i<=4;i++) m[i]=(byte)row[i];
            m[7]=(byte)row[5];
            Assert.Equal(row[0]%10,m[1]);
            Assert.Equal(row[0]/10*16+row[0]%10,m[7]);
            Assert.True(CityOrder.DrawingNumber(m));
            Assert.False(CityOrder.IsMap(m));
            m[4]^=1;
            Assert.False(CityOrder.DrawingNumber(m));
        }
    }

    [Fact, Trait("Rom","invitations")]
    public void SpecialInvitationsUseOneLowNibbleWithDifferentThresholds()
    {
        foreach(var row in Rows("invitations",2))
        {
            Assert.Equal(256,row.Skip(2).Sum());
            for(int roll=0;roll<16;roll++)
            {
                int refused=row[2+roll],joined=row[18+roll];
                Assert.True(refused+joined>0);
                Assert.Equal(roll<(row[0]==row[1]?2:13),refused>0);
                Assert.NotEqual(refused>0,joined>0);
            }
        }
    }

    [Fact, Trait("Rom","scouting")]
    public void ScoutingChargesOnceAndOnlyOccupiedCitiesHaveReports()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        for(int i=0;i<30;i++) Array.Fill(ram,(byte)255,i*32+17,10);
        foreach(var row in Rows("scouting",60))
        {
            ram[row[0]*32]=(byte)row[1];
            var city=City.ReadOpening(rom,ram)[row[0]];
            Assert.Equal(row[2]-1,row[3]);
            Assert.Equal(city.Owner<0 ? (3,23) : (0,0),(row[4],row[5]));
        }
    }

    [Theory]
    [InlineData(1,0,0,0)]
    [InlineData(2,0,0,0)]
    [InlineData(3,0,0,0)]
    [InlineData(4,0,0,0)]
    [InlineData(1,1,0,0)]
    [InlineData(2,0,2,0)]
    [InlineData(3,3,0,0)]
    [InlineData(4,0,0,1)]
    public void FullStoresCanReceivePartialOrZeroSearchGains(int kind,int gold,int rice,int treasures)
    {
        var city=new City(11,0,0,1,9999-gold,9999-rice,0,0,0,0,0,1,0,0,99-treasures);
        Assert.True(SearchReport.ValidGains(kind,city,gold,rice,treasures));
        Assert.False(SearchReport.ValidGains(kind,city,gold+1,rice,treasures));
        Assert.False(SearchReport.ValidGains(kind,city with {Gold=0,Rice=0,Treasures=0},0,0,0));
    }

    [Fact, Trait("Rom","melee")]
    public void MeleeRequiresAnAdjacentEnemyAndTwoMobilityPointsOnEitherSide()
    {
        foreach(var row in Rows("melee",47))
        {
            var source=new BattleUnit(10,30,800,row[0],row[1]);
            var target=new BattleUnit(0,8,1000,row[2],row[3]);
            var attack=new BattleArmy(11,1,0,100,800,[source]);
            var defense=new BattleArmy(4,3,0,390,1000,[target]);
            var field=new Battlefield(BattlePhase.Command,attack,defense,1,2,source.X,source.Y,10);
            Assert.Equal(row[4]!=0,field.CanEngage(target.X,target.Y));
            Assert.False((field with {Mobility=1}).CanEngage(target.X,target.Y));
            Assert.False(field.CanEngage(source.X,source.Y));
            var reverse=field with {Phase=BattlePhase.Target,Defending=true,ActiveSlot=0};
            Assert.Equal(row[4]!=0,reverse.CanEngage(source.X,source.Y));
        }
    }

    [Fact, Trait("Rom","rations")]
    public void RationsFollowTheCartridgeOrderIncludingExactDepletionAndTimeLimit()
    {
        foreach(var row in Rows("rations",45))
        {
            var attack=new BattleArmy(8,6,0,row[3],row[1],[]);
            var defense=new BattleArmy(7,4,0,row[4],row[2],[]);
            var field=new Battlefield(BattlePhase.EndDay,attack,defense,row[0],0,4,2,10);
            DefenseOutcome? result=row[5] switch {
                0=>null,1=>DefenseOutcome.AttackerOutOfRice,2=>DefenseOutcome.DefenderOutOfRice,
                3=>DefenseOutcome.TimeLimit,_=>throw new InvalidDataException()
            };
            Assert.Equal((row[6],row[7],result),field.NextRations);
            Assert.Equal(field.NextRations,(field with {Defending=true}).NextRations);
        }
    }

    [Fact, Trait("Rom","deployment")]
    public void AttackingBoundsMatchTheCartridgeForEveryLayout()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var row in Rows("deployment",91))
        {
            var zone=DeploymentZone.Read(rom,row[0],row[1],false);
            Assert.Equal(new DeploymentZone(row[6],row[5],row[8],row[7]),zone);
            Assert.Equal(row[4]!=0,zone.Contains(row[2],row[3]));
        }
    }

    [Fact, Trait("Rom","income")]
    public void SeasonalForecastUsesCartridgeRoundingAndStorageLimits()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        Cartridge.Verify(rom);
        foreach(var row in Rows("income",132))
        {
            var city=new City(29,0,0,1,row[5],row[6],row[2]*100,row[4],row[3],0,row[1],1,0,0);
            var forecast=SeasonalIncome.Forecast(rom,city,row[0]);
            Assert.Equal((row[7],row[8]),(forecast.Gold.After,forecast.Rice.After));
            Assert.Equal((row[7]-row[5],row[8]-row[6]),(forecast.Gold.Added,forecast.Rice.Added));
            if(row[2]==999)
            {
                Assert.True(forecast.Gold.Excess>0);
                Assert.Equal(0,forecast.Rice.Added);
            }
        }
    }

    [Fact, Trait("Rom","dates")]
    public void ReadCalendarOnBothSidesOfMonthEnd()
    {
        var ram=new byte[8192];
        foreach(var row in Rows("dates",24))
        {
            (ram[0xf00],ram[0xf01])=((byte)row[2],(byte)row[3]);
            Assert.True(Calendar.ValidHeader(ram));
            var display=Calendar.Read(ram);
            var date=new DateTime(194,row[0]+1,1).AddMonths(row[1]==6 ? 1 : 0);
            Assert.Equal((date.Year,date.Month,(row[1]+1)%7),(display.Year,display.Month,row[4]));
        }
    }

    [Fact, Trait("Rom","transitions")]
    public void ThirtiethCityTakesPriorityOverLastOrder()
    {
        foreach(var row in Rows("transitions",70))
        {
            var m=new byte[2048];
            var ram=new byte[8192];
            byte faction=(byte)row[0];
            int player=Opening.RulerIndex(faction);
            (ram[0xf00],ram[0xf03],ram[0xf05])=(94,faction,(byte)row[2]);
            m[0x400]=(byte)row[3];
            Assert.Equal(row[1]==30,m[0x400]==15);
            if(m[0x400]==0) (m[1],m[2],m[3])=(0x82,0xa0,0xdf);
            var next=CityOrder.NextPrompt(m,ram,new(PlayScene.Battle,player,29),true);
            Assert.Equal(row[4]==1,next?.Scene==PlayScene.Map);
            if(row[1]<30) Assert.Equal(row[4]==1,Calendar.Read(ram).CanIssue(player));
        }
    }

    [Fact, Trait("Rom","reports")]
    public void NativeReportDecodesForEveryFactionAndScoreTier()
    {
        foreach(var row in Rows("reports",7))
        {
            int faction=row[0];
            var m=new byte[2048];
            var ram=new byte[8192];
            (m[0x400],m[0x401],m[0x300],m[0x304])=((byte)row[9],(byte)row[10],(byte)row[11],(byte)row[12]);
            (ram[0xf00],ram[0xf01],ram[0xf02],ram[0xf03])=
                ((byte)(94+11*faction),(byte)faction,(byte)(faction%3),(byte)faction);
            ram[0xf07+8*faction]=131;
            for(int c=0;c<30;c++)
            {
                ram[c*32]=(byte)faction;
                ram.AsSpan(c*32+17,10).Fill(255);
                ram[c*32+17]=(byte)(c==0 ? 131 : c+20);
            }
            ram[29*32+18]=7;
            ram[0x3c2+12*25]=ram[0x3c2+12*7]=95;
            (m[0x42c],m[0x42d])=((byte)row[1],(byte)row[2]);
            int[] fields=[0x42f,0x432,0x44c,0x44f,0x435];
            for(int i=0;i<fields.Length;i++)
                for(int b=0;b<3;b++) m[fields[i]+b]=(byte)(row[3+i]>>(8*b));
            int player=Opening.RulerIndex((byte)faction);
            Assert.True(Unification.ReportReady(m));
            foreach(var source in new[]{PlayScene.Map,PlayScene.Battle})
            {
                var next=Unification.Enter(m,ram,new(source,player,29));
                Assert.Equal(new PlayContext(PlayScene.Unified,player,29),next);
            }
            foreach(int field in new[]{0x300,0x304,0x401})
            {
                byte ready=m[field];
                m[field]=0;
                Assert.False(Unification.ReportReady(m));
                Assert.Throws<InvalidDataException>(()=>Unification.Enter(m,ram,new(PlayScene.Map,player,29)));
                m[field]=ready;
            }
            var report=Unification.Decode(m,ram,player);
            Assert.Equal((131,7,row[7],row[8]),((int)report.Ruler,(int)report.Adviser,report.Score,report.Ending));
        }
    }

    [Fact, Trait("Rom","casualties")]
    public void ReportKeepsBothSidesOfNativeLossCalculation()
    {
        foreach(var row in Rows("casualties",5))
        {
            var m=new byte[2048];
            var ram=new byte[8192];
            (m[0x400],m[0x401],m[0x500],m[0x501])=(9,5,12,3);
            (m[0x300],m[0x304],m[0x504],m[0x506],m[0x507])=(255,255,128,30,0x21);
            (m[0x50a],m[0x50e],m[0x50f],m[0x514],m[0x52a])=(0xb5,4,3,1,11);
            m[0x664]=m[0x42c]=ram[0xf0f]=67;
            m[0x66e]=m[0x52b]=ram[0xf17]=131;
            ram[0xf00]=94;
            ram[4*32]=1;
            ram[11*32]=ram[0xf03]=2;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(0x51a),(ushort)row[2]);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(0x51c),(ushort)row[3]);
            (m[0x51e],m[0x51f])=((byte)row[4],(byte)row[5]);
            var result=DefenseReport.Decode(new(PlayScene.DefenseReport,3,4),m,ram,[]);
            Assert.Equal((Math.Max(900-row[0],0),Math.Max(800-row[1],0)),(result.FriendlyLoss,result.EnemyLoss));
            Assert.Equal((row[0]==0 ? 1 : 0,row[1]==0 ? 1 : 0),(result.FriendlyOfficersLost,result.EnemyOfficersLost));
        }
    }

    [Fact, Trait("Rom","injury_rolls")]
    public void AllRandomCursorsGiveTheSameInjuryRangeOnBothSides()
    {
        var rows=Rows("injury_rolls",2);
        Assert.Equal(rows[0][1..],rows[1][1..]);
        Assert.Equal(256,rows[0][1..].Sum());
        Assert.Equal(97,rows[0][1]);
        Assert.All(rows[0][2..6],count=>Assert.Equal(0,count));
        Assert.All(rows[0][6..],count=>Assert.True(count>0));
    }

    [Fact, Trait("Rom","withdrawals")]
    public void InjuredSideIsTheOneRetiredAfterConfirmation()
    {
        foreach(var row in Rows("withdrawals",6))
        {
            int side=row[0];
            var m=new byte[2048];
            (m[0x540],m[0x541],m[0x545])=(4,(byte)row[2],(byte)side);
            m[0x580+11*side]=254;
            m[0x5ac+11*side]=(byte)row[1];
            m[0x515+2*side]=1;
            m[0x42c]=m[0x514+2*side]=m[0x560+side]=22;
            Assert.Equal(1,row[4-side]);
            Assert.Equal(row[3+side]==2,Skirmish.FatalWithdrawal(m));
        }
    }
}
