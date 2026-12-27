namespace BawangHD.Tests;

public class VillageRulesTests
{
    static Battlefield Deploy(int from,int to,int x,int y,params BattleUnit[] deployed)
    {
        var attack=new BattleArmy(from,1,0,0,700,[new(10,5,700,x,y),..deployed]);
        var defense=new BattleArmy(to,3,0,0,300,[]);
        return new Battlefield(BattlePhase.Deployment,attack,defense,1,0,x,y,10);
    }

    [Fact]
    public void BothSidesCanDetourAroundOccupiedCellsAndSkipTheHardwareGap()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var field=Deploy(11,4,2,16,new BattleUnit(11,30,0,3,16));
        var routes=new DeploymentRoutes(rom,field);
        Assert.Equal([Pad.Up],routes.Steps(2,14));
        Assert.Equal(4,routes.Steps(4,16).Count());
        Assert.Throws<InvalidOperationException>(()=>routes.Steps(3,16));
        Assert.Throws<InvalidOperationException>(()=>routes.Steps(2,15));
        Assert.Throws<InvalidOperationException>(()=>routes.Steps(12,13));
        var guard=Deploy(4,2,21,9,new BattleUnit(11,30,0,22,9)) with {Defending=true};
        Assert.Equal(4,new DeploymentRoutes(rom,guard).Steps(23,9).Count());
    }

    [Fact]
    public void AutomaticPlacementCanLeaveTheNormalCursorAreaButCannotStepBackDown()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var terrain=new BattleTerrain(rom,0);
        Assert.Equal(20,terrain.Rows);
        Assert.Equal(20,BattleTerrain.NativeY(BattleTerrain.Row(20)));
        var extra=Deploy(1,0,4,20);
        var routes=new DeploymentRoutes(rom,extra);
        Assert.Equal([Pad.Right],routes.Steps(5,20));
        Assert.Equal([Pad.Up],routes.Steps(4,19));
        var march=new MarchRoutes(extra with {Phase=BattlePhase.Movement},terrain,rom,7,2);
        Assert.Equal(0,march.Cost(4,20));
        Assert.DoesNotContain((4,20),new DeploymentRoutes(rom,Deploy(1,0,4,19)).Cells);
        Assert.DoesNotContain((31,8),new DeploymentRoutes(rom,Deploy(8,7,30,8)).Cells);
    }

    [Theory]
    [InlineData(5,0,1,3)]
    [InlineData(5,1,2,5)]
    [InlineData(5,2,2,2)]
    [InlineData(6,0,2,5)]
    [InlineData(6,1,3,6)]
    [InlineData(6,2,3,3)]
    public void UsesBothMovementTablesAndTreatsServiceTilesAsPlain(int mode,int type,int plain,int water)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        foreach(var land in new[]{TerrainKind.Plain,TerrainKind.Village1,TerrainKind.Village2,TerrainKind.Village3})
            Assert.Equal(plain,MarchRoutes.StepCost(rom,mode,type,land));
        Assert.Equal(water,MarchRoutes.StepCost(rom,mode,type,TerrainKind.Water));
    }

    [Fact]
    public void MarchSkipsTheHardwareGapAndAvoidsBothArmies()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var atk=new BattleArmy(11,1,0,0,700,[new(10,5,700,2,16),new(11,30,0,3,16)]);
        var def=new BattleArmy(4,3,0,0,300,[new(0,8,300,1,16)]);
        var field=new Battlefield(BattlePhase.Movement,atk,def,2,14,2,16,10);
        var routes=new MarchRoutes(field,new BattleTerrain(rom,4),rom,7,2);
        Assert.Equal(0,routes.Cost(2,16));
        Assert.Equal(int.MaxValue,routes.Cost(3,16));
        Assert.Throws<InvalidOperationException>(()=>routes.Steps(1,16));
        Assert.Throws<ArgumentOutOfRangeException>(()=>routes.Cost(2,15));
        Assert.Equal(new MarchStep(2,14,Pad.Up,3),Assert.Single(routes.Steps(2,14)));
        Assert.Equal(9,routes.Cost(1,13));
        Assert.Equal(12,routes.Cost(1,12));
        Assert.DoesNotContain(routes.Steps(0,16),p=>p.X==1 && p.Y==16);
        Assert.True(routes.CanApproach(2,16));
        Assert.False(routes.CanApproach(1,16));
        Assert.False(routes.CanApproach(2,14));
        int cost=routes.Cost(1,14);
        Assert.InRange(cost,1,12);
        foreach(int spare in new[]{1,2})
        {
            var preview=new MarchRoutes(field with {Mobility=cost+spare},new BattleTerrain(rom,4),rom,7,2);
            Assert.Equal(spare==2,preview.CanApproach(1,14));
        }
    }

    static readonly Officer visitor=new(222,30,90,65,630,90);

    [Theory]
    [InlineData(false,0)]
    [InlineData(false,10)]
    [InlineData(true,0)]
    [InlineData(true,10)]
    public void BothArmiesCanBeInspectedButOnlyAtTheSelectedSlot(bool defending,byte slot)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        var context=new PlayContext(defending?PlayScene.Defense:PlayScene.Battle,defending?0:1,defending?2:4);
        (m[0],m[1],m[0x300],m[0x304])=(0x26,0xd3,255,255);
        (m[0x400],m[0x401])=defending?((byte)9,(byte)5):((byte)3,(byte)0);
        (m[0x500],m[0x501],m[0x40d])=(1,1,255);
        m[0x504]=(byte)(defending?0:128);
        (m[0x507],m[0x50e],m[0x52a])=(0x24,2,4);
        ram[2*32]=4;
        ram[0xf03]=ram[4*32]=2;
        m[0x51e]=m[0x51f]=1;
        Array.Fill(m,(byte)255,0x600,120);
        (m[0x664],m[0x66e],m[0x628],m[0x632])=(222,51,0,128);
        (m[0x600],m[0x614],m[0x60a],m[0x61e])=(3,9,7,12);
        m[0x509]=m[0x50a]=slot;
        m[0x410]=m[0x664+slot];
        ram[0xf3f]=(byte)(16*m[0x600+slot]);
        ram[0xf41]=(byte)(16*m[0x614+slot]);
        Battlefield Read()=>Battlefield.Decode(context,m,ram);
        var field=Read();
        Assert.Equal(slot,field.Inspected!.Slot);
        Assert.Equal(-1,field.ActiveSlot);
        m[0x410]++;
        Assert.Throws<InvalidDataException>(()=>Read());
        m[0x410]--;
        ram[0xf41]+=16;
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Fact]
    public void EverySiteAndFieldShopUsesTheCartridgeTables()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        Cartridge.Verify(rom);
        var counts=new int[3];
        var items=new HashSet<byte>();
        for(int city=0;city<30;city++)
        for(int y=0;y<20;y++)
        for(int x=0;x<32;x++)
        {
            if(VillageVisit.At(rom,city,x,y) is not {} service) continue;
            counts[(int)service]++;
            Assert.NotEqual(15,y);
            if(service!=VillageService.Armory) continue;
            for(int category=0;category<4;category++)
            for(int slot=0;slot<4;slot++)
            {
                var item=VillageVisit.Item(rom,city,category,slot);
                Assert.Equal(category,item.Category);
                Assert.InRange(item.Price,50,400);
                items.Add(item.Id);
            }
        }
        Assert.Equal(new[]{21,21,25},counts);
        Assert.Equal(25,items.Count);
        Assert.Contains((byte)22,items);
        Assert.Contains((byte)30,items);
        Assert.DoesNotContain((byte)23,items);
        Assert.Null(VillageVisit.At(rom,1,255,255));
        Assert.Equal(VillageService.Market,VillageVisit.At(rom,15,5,10));
    }

    [Theory]
    [InlineData(22,89,false)]
    [InlineData(22,90,true)]
    [InlineData(30,89,false)]
    [InlineData(30,90,true)]
    public void FieldShopUsesNinetyAndOneTimeFlags(byte id,int stat,bool eligible)
    {
        var v=new VillageVisit(VillageService.Armory,VillageStep.Goods,
            visitor with {Force=stat,Virtue=stat},78,0,0);
        var item=new Equipment(id,350);
        Assert.Equal(eligible,v.Unavailable(item,350)==null);
        Assert.NotNull(v.Unavailable(item,349));
        Assert.NotNull((v with {Flags=(byte)item.Flag}).Unavailable(item,350));
    }

    [Theory]
    [InlineData(34,78,false)]
    [InlineData(35,78,true)]
    [InlineData(45,78,true)]
    [InlineData(46,78,false)]
    [InlineData(5,35,true)]
    [InlineData(6,35,false)]
    [InlineData(0,30,false)]
    public void TreatmentValidatesOnlyTheReportedGainAndCap(int gain,int maximum,bool valid)
    {
        var v=new VillageVisit(VillageService.Clinic,VillageStep.Treatment,visitor,maximum,0,0);
        var after=visitor with {Health=visitor.Health+gain};
        Assert.Equal(valid,v.MatchesTreatment(after,gain));
        Assert.False(v.MatchesTreatment(after with {Troops=0},gain));
    }

    [Theory]
    [InlineData(false,0,0)]
    [InlineData(false,123,143)]
    [InlineData(false,893,1038)]
    [InlineData(true,110,82)]
    [InlineData(true,1209,906)]
    public void ActiveArmyAndRateMustMatchTheTradePrompt(bool sell,int amount,int price)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        var m=new byte[2048];
        var army=new BattleArmy(2,0,1038,1209,630,[new(0,222,630,17,10)]);
        (m[16],m[17],m[0x300],m[0x304],m[0x500])=(0x76,3,255,255,9);
        m[0x501]=(byte)(sell?2:1);
        int limit=sell?1209:893;
        m[0x490]=(byte)limit;
        m[0x491]=(byte)(limit>>8);
        m[0x48e]=(byte)amount;
        m[0x48f]=(byte)(amount>>8);
        m[0x492]=(byte)(sell?75:86);
        VillageVisit Read()=>VillageVisit.Read(rom,m,ram,2,17,10,army);
        Assert.Equal(price,Read().Price);
        m[0x509]=10;
        Assert.Throws<InvalidDataException>(()=>Read());
        m[0x509]=0;
        m[0x492]++;
        Assert.Throws<InvalidDataException>(()=>Read());
        m[0x492]--;
        m[0x470]=1;
        Assert.Throws<InvalidDataException>(()=>Read());
    }
}
