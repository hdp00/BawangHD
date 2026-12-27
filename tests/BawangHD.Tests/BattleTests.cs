using System.Buffers.Binary;

namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class BattleTests
{
    // The replay chooses the departure city explicitly. In the game the player chooses each batch.
    static City ReturnToOrigin(BattleController battle,NesSession session,byte[] rom,int city)
    {
        if(session.Context.Scene==PlayScene.Regroup)
        {
            var group=Regroup.Read(session);
            Assert.True(group.Attacking);
            battle.ChooseRegroup(group.Routes.ToList().FindIndex(r=>r.City==city));
            for(int i=0;i<group.Officers.Count;i++) battle.ToggleRegroup(i);
            battle.DispatchRegroup(rom);
        }
        Assert.Equal(PlayScene.Map,session.Context.Scene);
        return City.ReadOpening(rom,session.Memory(0))[city];
    }

    [Fact]
    public void YanzhouToJizhouAndReplay()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        byte[] state,expectedRam,expectedSram;
        using (var s=new NesSession(Fixture.Dll,Fixture.Rom))
        {
            var f=new Opening(s);
            void A(int frames=120)=>f.Advance(frames,Pad.A);
            void Screen(int id)=>Assert.Equal(id,BinaryPrimitives.ReadUInt16LittleEndian(s.Memory().AsSpan(16)));
            f.NewGame();
            f.Select(1);
            f.Confirm();
            A(); A(); f.Advance(60); A(180);
            f.Advance(30,Pad.Right);
            A();
            Screen(0xaf05);
            A();
            f.Advance(15,Pad.Left);
            f.Advance(15,Pad.Up);
            f.Advance(15,Pad.Up);
            A();
            Screen(0xd758);
            Assert.Equal(11,s.Memory()[0x470]);
            Assert.Equal(4,s.Memory()[0x471]);
            for(int i=0;i<2;i++) { f.Advance(30,Pad.Down); A(60); }
            f.Advance(30,Pad.Down);
            A();
            Assert.Equal(5,s.Memory()[0x481]);
            Assert.Equal(30,s.Memory()[0x482]);
            f.Advance(30,Pad.Left); f.Advance(30,Pad.Up); A(90);
            f.Advance(30,Pad.Left); f.Advance(30,Pad.Left); f.Advance(30,Pad.Up); A(90);
            Screen(0xb212);
            A(); A();
            Screen(0xd758);
            A();
            Screen(0xd641);
            Assert.Equal(3,s.Memory(0)[0xf05]);
            A(); A(); A(); f.Advance(600);
            Assert.Equal(4325,s.Frame);
            Assert.StartsWith("EDA44F19B9901B46",Cartridge.Hash(s.Video));
            var ram=s.Memory(0);
            Assert.Equal(2,ram[0xf05]);
            var cities=City.ReadOpening(rom,ram);
            Assert.Equal((210,230,1,1000),(cities[11].Gold,cities[11].Rice,cities[11].Officers,cities[11].Soldiers));
            Assert.Equal(0,cities[4].Officers);
            Assert.Equal(3,cities[4].Owner);
            state=SaveSlot.Pack(s);
            ReplayFirstTurn(s);
            expectedRam=s.Memory();
            expectedSram=s.Memory(0);
        }
        using var restored=new NesSession(Fixture.Dll,Fixture.Rom);
        SaveSlot.Load(restored,state);
        ReplayFirstTurn(restored);
        Assert.Equal(expectedRam,restored.Memory());
        Assert.Equal(expectedSram,restored.Memory(0));
    }

    static void ReplayFirstTurn(NesSession s)
    {
        var flow=new Opening(s);
        foreach(var hash in new[]{"715E7D00F3BF7BF2","BE426D9F529FFDFB","075090CE9DB05BFD",
                                 "60CF6C89ACE48BEB","FB3A9CA6C45FE58A","C3A85612CA26FAAB"})
        {
            flow.Advance(120,Pad.A);
            Assert.StartsWith(hash,Cartridge.Hash(s.Video));
        }
    }

    [Fact]
    public void RejectInvalidRoutesAndRestoreCancelledMarch()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(1);
        f.Confirm();
        f.Browse(11);
        var initial=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        foreach(int target in new[]{2,11,14,0})
            Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,target,[1,2],1,10,100));
        Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,4,[1,1],1,10,100));
        Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,4,[1,2],0,10,100));
        Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,4,[0,1],1,10,100));
        Assert.Throws<InvalidOperationException>(()=>new ExpeditionOrder(s,rom,4,[1],1,10,331));
        using (var draft=new ExpeditionOrder(s,rom,4,[2,1],1,10,100))
        {
            Assert.Equal(1500,draft.Troops);
            Assert.Equal(3365,s.Frame);
            Assert.Equal(3,s.Memory(0)[0xf05]);
            f.Advance(120,Pad.B);
            Assert.Equal(0xaf05,BinaryPrimitives.ReadUInt16LittleEndian(s.Memory().AsSpan(16)));
            Assert.Equal(3,s.Memory(0)[0xf05]);
        }
        Assert.Equal(initial,s.Memory(0));
        Assert.Equal(work,s.Memory());
        Assert.Equal(frame,s.Frame);
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),s.Context);
        // A failed automatic save must not leave the session halfway into battle.
        using var blocked=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
        var invalid=Path.Combine(Fixture.Rom,"not-a-directory","march.bwh");
        Assert.ThrowsAny<IOException>(()=>blocked.Confirm(invalid));
        Assert.Equal(frame,s.Frame);
        Assert.Equal(initial,s.Memory(0));
        Assert.Equal(work,s.Memory());
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),s.Context);
    }

    [Theory]
    [InlineData(1,11,4,1,5,1500)]
    [InlineData(1,11,4,2,30,1500)]
    [InlineData(1,11,4,0,131,1700)]
    [InlineData(1,11,12,1,5,700)]
    [InlineData(0,2,1,1,38,1400)]
    public void FieldRosterAndBattleSave(int player,int home,int target,int commander,int id,int men)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(player);
        f.Confirm();
        f.Browse(home);
        var initial=SaveSlot.Pack(s);
        int[] rows=commander==0 ? [0,1] : target==12 ? [1] : [1,2];
        using var order=new ExpeditionOrder(s,rom,target,rows,commander,10,100);
        var battle=order.Confirm();
        Assert.Equal(id,battle.Attack.Units[0].Officer);
        Assert.Equal(men,battle.Attack.Troops);
        Assert.Equal((10,100),(battle.Attack.Gold,battle.Attack.Rice));
        Assert.Equal(1,battle.Day);
        Assert.Equal(target,battle.Defense.City);
        Assert.Equal(new PlayContext(PlayScene.Battle,player,home),s.Context);
        Assert.Throws<InvalidOperationException>(()=>order.Confirm());
        Assert.Throws<InvalidOperationException>(()=>f.Browse(home));
        var save=SaveSlot.Pack(s);
        if (target==4 && commander==1)
        {
            Assert.Equal(4325,s.Frame);
            Assert.StartsWith("EDA44F19B9901B46",Cartridge.Hash(s.Video));
            ReplayFirstTurn(s);
        }
        SaveSlot.Load(s,initial);
        var bad=(byte[])save.Clone();
        bad[78]=(byte)(target+1);
        System.Security.Cryptography.SHA256.HashData(bad.AsSpan(0,bad.Length-32),bad.AsSpan(bad.Length-32));
        Assert.Throws<InvalidDataException>(()=>SaveSlot.Load(s,bad));
        Assert.Equal(new PlayContext(PlayScene.Map,player,home),s.Context);
        SaveSlot.Load(s,save);
        Assert.Equal(BattlePhase.Arrival,Battlefield.Read(s).Phase);
    }

    [Fact]
    public void DeployMarchUndoAndRestorePath()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(1);
        f.Confirm();
        f.Browse(11);
        using var order=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
        order.Confirm();
        var battle=new BattleController(s);
        var start=SaveSlot.Pack(s);
        var first=battle.StartDeployment();
        Assert.Equal((2,16),(first.CursorX,first.CursorY));
        battle.Nudge(Pad.Right);
        var shifted=battle.Nudge(Pad.Up);
        Assert.Equal((3,14),(shifted.CursorX,shifted.CursorY));
        Assert.Equal(11,battle.Place().ActiveSlot);
        battle.Nudge(Pad.Left);
        var placed=battle.Place();
        Assert.Equal((1,16),(placed.CursorX,placed.CursorY));
        SaveSlot.Load(s,start);
        battle.StartDeployment();
        battle.Place();
        battle.Place();
        battle.Nudge(Pad.Left);
        Assert.Throws<InvalidOperationException>(()=>battle.Select());
        battle.Nudge(Pad.Right);
        var selection=SaveSlot.Pack(s);
        Assert.Equal(2,battle.PointAt(2,16).CursorX);
        Assert.Equal(10,battle.Select().ActiveSlot);
        battle.CancelCommand();
        var corner=battle.PointAt(31,0);
        Assert.Equal((31,0),(corner.CursorX,corner.CursorY));
        SaveSlot.Load(s,selection);
        battle.Select();
        Assert.Equal(BattlePhase.SelectUnit,battle.CancelCommand().Phase);
        SaveSlot.Load(s,selection);
        Assert.Equal(11,battle.Select().ActiveSlot);
        Assert.Equal(16,battle.StartMove().Mobility);
        Assert.Equal(13,battle.Nudge(Pad.Right).Mobility);
        Assert.Equal(7,battle.Nudge(Pad.Up).Mobility);
        var path=SaveSlot.Pack(s);
        var step=battle.Nudge(Pad.Up);
        Assert.Equal((12,16,1),(step.CursorX,step.CursorY,step.Mobility));
        var ram=s.Memory();
        long frame=s.Frame;
        Assert.Throws<InvalidOperationException>(()=>battle.Nudge(Pad.Right));
        Assert.Equal(frame,s.Frame);
        Assert.Equal(ram,s.Memory());
        Assert.Equal(7,battle.UndoStep().Mobility);
        var done=battle.FinishMove();
        Assert.Equal(BattlePhase.SelectUnit,done.Phase);
        Assert.Equal((12,17),(done.CursorX,done.CursorY));
        SaveSlot.Load(s,path);
        Assert.Equal(13,battle.UndoStep().Mobility);
        var origin=battle.UndoStep();
        Assert.Equal((11,18,16),(origin.CursorX,origin.CursorY,origin.Mobility));
        Assert.Throws<InvalidOperationException>(()=>battle.UndoStep());
    }

    [Fact]
    public void CartridgeBattlefields()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        var fingerprints=new HashSet<string>();
        for(int city=0;city<30;city++)
        {
            var terrain=new BattleTerrain(rom,city);
            var cells=new List<byte>();
            for(int row=0;row<BattleTerrain.Height;row++)
            {
                int y=BattleTerrain.NativeY(row);
                Assert.Equal(row,BattleTerrain.Row(y));
                for(int x=0;x<BattleTerrain.Width;x++) cells.Add((byte)terrain[x,y]);
            }
            Assert.Equal(608,cells.Count);
            Assert.Single(cells,t=>t==(byte)TerrainKind.Fort);
            Assert.True(fingerprints.Add(Cartridge.Hash(cells.ToArray())));
        }
        var ji=new BattleTerrain(rom,4);
        Assert.Equal(TerrainKind.Fort,ji[20,14]);
        Assert.Equal(TerrainKind.Village2,ji[22,6]);
        Assert.Equal(TerrainKind.Plain,ji[12,18]);
        Assert.Equal(TerrainKind.Water,ji[12,17]);
        Assert.Equal(TerrainKind.Water,ji[12,16]);
        Assert.Equal(TerrainKind.Fort,new BattleTerrain(rom,1)[18,8]);
        Assert.Equal(TerrainKind.Fort,new BattleTerrain(rom,12)[15,9]);
        Assert.Throws<ArgumentOutOfRangeException>(()=>ji[0,15]);
        Assert.Throws<ArgumentOutOfRangeException>(()=>ji[32,5]);
    }

    [Fact]
    public void HandOverToDefenseAndRestoreConfirmation()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(1);
        f.Confirm();
        f.Browse(11);
        using var order=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
        order.Confirm();
        var battle=new BattleController(s);
        battle.StartDeployment();
        battle.Place();
        battle.Place();
        battle.Select();
        Assert.Equal(BattlePhase.EndDay,battle.PrepareEndDay().Phase);
        var slot=SaveSlot.Pack(s);
        var cancel=battle.CancelEndDay();
        Assert.Equal((1,100,390),(cancel.Day,cancel.Attack.Rice,cancel.Defense.Rice));
        SaveSlot.Load(s,slot);
        var next=battle.ConfirmEndDay();
        Assert.Equal((2,94,376,26),(next.Day,next.Attack.Rice,next.Defense.Rice,next.Mobility));
        Assert.Equal((13,13),(next.Defense.Units[1].X,next.Defense.Units[1].Y));
        var expectedRam=s.Memory();
        var expectedSave=s.Memory(0);
        SaveSlot.Load(s,slot);
        f.Advance(540,Pad.A);
        Assert.Equal(expectedRam,s.Memory());
        Assert.Equal(expectedSave,s.Memory(0));
        for(int day=3;day<=5;day++)
        {
            battle.Select();
            battle.PrepareEndDay();
            Assert.Equal(day,battle.ConfirmEndDay().Day);
        }
        Assert.Equal((76,350,250),(battle.Current.Attack.Rice,battle.Current.Defense.Rice,battle.Current.Defense.Gold));
    }

    static BattleController Approach(NesSession s,bool extraConfirm=false,int equipment=-1)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(1);
        f.Confirm();
        f.Browse(11);
        if(equipment>=0)
        {
            using var purchase=new PurchaseOrder(s,rom,2,equipment/4,equipment%4);
            purchase.Confirm();
        }
        using var order=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
        order.Confirm();
        var battle=new BattleController(s);
        battle.StartDeployment();
        battle.Place();
        if (extraConfirm)
        {
            f.Advance(120,Pad.A);
            Assert.Equal(4685,s.Frame);
            f.Advance(120,Pad.A);
        }
        else battle.Place();
        battle.Select();
        battle.StartMove();
        battle.Nudge(Pad.Right);
        battle.Nudge(Pad.Right);
        battle.Nudge(Pad.Up);
        battle.FinishMove();
        battle.Select();
        battle.PrepareEndDay();
        var second=battle.ConfirmEndDay();
        Assert.Equal((13,13),(second.Defense.Units[1].X,second.Defense.Units[1].Y));
        battle.PointAt(13,17);
        battle.Select();
        battle.StartMove();
        battle.Nudge(Pad.Up);
        battle.Nudge(Pad.Up);
        var position=battle.FinishMove();
        Assert.Equal((13,14),(position.CursorX,position.CursorY));
        battle.Select();
        return battle;
    }

    [Fact]
    public void ExtraDeploymentInputAndFallenOfficer()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var battle=Approach(s,true);
        battle.Aim();
        battle.PointAt(13,13);
        battle.Engage();
        battle.EnterFormation();
        battle.ConfirmFormation();
        Assert.Equal(8195,s.Frame);
        var start=SaveSlot.Pack(s);
        for(int i=0;i<3;i++) Assert.Equal(BattlePhase.Orders,battle.FightRound().Phase);
        var loss=battle.FightRound();
        Assert.Equal(16595,s.Frame);
        Assert.Equal(BattlePhase.Fallen,loss.Phase);
        Assert.Equal(0,loss.Clash!.FriendlyHealth);
        var end=battle.ReturnToField();
        Assert.Equal(BattlePhase.SelectUnit,end.Phase);
        Assert.Equal(700,end.Attack.Troops);
        Assert.Single(end.Attack.Units);
        Assert.Equal(326,end.Defense.Units[1].Troops);
        var after=SaveSlot.Pack(s);
        var ram=s.Memory();
        var sram=s.Memory(0);
        SaveSlot.Load(s,start);
        var flow=new Opening(s);
        for(int i=0;i<7;i++) flow.Advance(1200,Pad.A);
        flow.Advance(240,Pad.A);
        Assert.Equal(ram,s.Memory());
        Assert.Equal(sram,s.Memory(0));
        SaveSlot.Load(s,after);
        battle.PointAt(2,16);
        Assert.Equal(10,battle.Select().ActiveSlot);
    }

    [Theory]
    [InlineData(-1,7,5)]
    [InlineData(0,3,5)]
    [InlineData(2,7,5)]
    [InlineData(12,7,2)]
    public void XiahouDunUsesPurchasedEquipment(int item,int attack,int armor)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var battle=Approach(s,equipment:item);
        battle.Aim();
        battle.PointAt(13,13);
        battle.Engage();
        battle.EnterFormation();
        battle.ConfirmFormation();
        var m=s.Memory();
        Assert.Equal("夏侯惇",Officer.NameOf(m[0x560]));
        Assert.Equal("文丑",Officer.NameOf(m[0x561]));
        Assert.Equal(attack,m[0x570]);
        Assert.Equal(armor,m[0x56e]);
        Assert.Equal(7,m[0x571]);
        Assert.Equal(5,m[0x56f]);
    }

    [Fact]
    public void OrdersDuringCombatFollowTheNativeInputEdge()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom,false);
        var battle=Approach(s);
        battle.Aim();
        battle.PointAt(13,13);
        battle.Engage();
        battle.EnterFormation();
        battle.ConfirmFormation();
        Assert.Equal(8195,s.Frame);
        Assert.InRange(s.Fps,60.09,60.11);
        var start=SaveSlot.Pack(s);
        foreach(var (click,pulse,ready) in new[]{(0,42,81),(360,360,384),(720,720,752)})
        {
            SaveSlot.Load(s,start);
            for(int t=0;t<ready;t++) s.Step(t<3 || t==pulse?Pad.A:Pad.None);
            var work=s.Memory();
            var ram=s.Memory(0);
            SaveSlot.Load(s,start);
            var round=battle.BeginRound();
            Assert.Null(round.Step(click));
            round.RequestOrders();
            round.RequestOrders();
            Assert.Null(round.Step(pulse+1-click));
            Assert.Equal(1,s.Memory()[0x568]);
            var saved=GameSave.Pack(s,round:round);
            Assert.True(saved.AsSpan().StartsWith("BWHB"u8));
            var restored=Assert.IsType<BattleRound>(GameSave.Load(s,rom,saved).Round);
            Assert.True(restored.OrdersRequested);
            Assert.Equal(BattlePhase.Orders,restored.Step(1200)!.Phase);
            Assert.Equal(8195+ready,s.Frame);
            Assert.Equal(work,s.Memory());
            Assert.Equal(ram,s.Memory(0));
            Assert.True(battle.Current.Clash!.MidFight);
            Assert.Equal(TroopOrder.FallBack,battle.ChangeOrder(Pad.Left).Clash!.Orders[0]);
        }
        // At 1210 the periodic request is already opening the native menu.
        // At 1230 it has finished. Neither should wait until frame 2400.
        foreach(int at in new[]{1210,1230})
        {
            SaveSlot.Load(s,start);
            var round=battle.BeginRound();
            Assert.Null(round.Step(at));
            round.RequestOrders();
            Assert.Equal(BattlePhase.Orders,round.Step(1200)!.Phase);
            Assert.Equal(Math.Max(at,1228),round.Elapsed);
        }
    }

    [Fact]
    public void RestoreMidRoundAcrossAnotherConfirmationPulse()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var battle=Approach(s);
        battle.Aim();
        battle.PointAt(13,13);
        battle.Engage();
        battle.EnterFormation();
        battle.ConfirmFormation();
        var round=battle.BeginRound();
        Assert.Equal(TerrainKind.Plain,round.Start.ClashGround);
        Assert.Null(round.Step(601));
        Assert.NotEmpty(round.Display.Squads);
        var middle=GameSave.Pack(s,round:round);
        Assert.True(middle.AsSpan().StartsWith("BWH8"u8));
        var work=s.Memory();
        var ram=s.Memory(0);
        var damaged=(byte[])middle.Clone();
        damaged[14]^=1;
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,damaged));
        Assert.Null(round.Step(1));
        var restored=Assert.IsType<BattleRound>(GameSave.Load(s,rom,middle).Round);
        Assert.Equal(601,restored.Elapsed);
        Assert.Equal(work,s.Memory());
        Assert.Equal(ram,s.Memory(0));
        bool arrow=false;
        for(int i=0;i<598;i++)
        {
            Assert.Null(restored.Step(1));
            if(restored.Display.Attack is not {Arrow:true} shot) continue;
            var actor=Assert.Single(restored.Display.Squads,u=>u.Slot==shot.Attacker);
            Assert.Equal(Corps.Archers,actor.Corps);
            Assert.Contains(restored.Display.Squads,u=>u.Slot==shot.Target && actor.Friendly!=u.Friendly);
            arrow=true;
        }
        Assert.True(arrow);
        var field=restored.Step(3601);
        Assert.Equal(BattlePhase.Orders,field!.Phase);
        Assert.Equal(18,field.Clash!.Squads.Count);
        Assert.Equal(356,field.Clash.Squads.Where(u=>u.Friendly && u.Corps==Corps.Infantry).Sum(u=>u.Strength));
        Assert.Equal(326,field.Clash.Squads.Where(u=>u.Friendly && u.Corps==Corps.Archers).Sum(u=>u.Strength));
        Assert.Throws<InvalidOperationException>(()=>restored.Step(1));
    }

    [Fact]
    public void SecondDayContactAndFormationPrompt()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var battle=Approach(s);
        var f=new Opening(s);
        var before=SaveSlot.Pack(s);
        f.Advance(30,Pad.Right);
        f.Advance(120,Pad.A);
        f.Advance(30,Pad.Up);
        Assert.Equal(7415,s.Frame);
        Assert.Equal(1,s.Memory()[0x501]);
        Assert.Equal(3,s.Memory()[0x500]);
        f.Advance(120,Pad.A);
        Assert.Equal(2,s.Memory()[0x501]);
        Assert.Equal(1,s.Memory()[0x509]);
        f.Advance(120,Pad.A);
        Assert.Equal(0xcf5a,BinaryPrimitives.ReadUInt16LittleEndian(s.Memory().AsSpan(16)));
        Assert.Equal(3,s.Memory()[0x501]);
        Assert.Equal(12,s.Memory()[0x505]);
        SaveSlot.Load(s,before);
        Assert.Equal(BattlePhase.Command,battle.Current.Phase);
        battle.Aim();
        Assert.Throws<InvalidOperationException>(()=>battle.Engage());
        Assert.Equal(BattlePhase.SelectUnit,battle.CancelAim().Phase);
        SaveSlot.Load(s,before);
        battle.Aim();
        var aiming=battle.PointAt(13,13);
        Assert.Equal((13,14),(aiming.Attack.Units[1].X,aiming.Attack.Units[1].Y));
        Assert.Equal(7415,s.Frame);
        var contact=battle.Engage();
        Assert.Equal((11,1),(contact.ActiveSlot,contact.EnemySlot));
        Assert.Throws<InvalidOperationException>(()=>battle.CancelAim());
        var lineup=battle.EnterFormation();
        Assert.Equal(7655,s.Frame);
        Assert.Equal((0,12),(lineup.Formation,lineup.Mobility));
        var fresh=SaveSlot.Pack(s);
        Assert.Equal(3,battle.ChangeFormation(Pad.Left).Formation);
        for(int i=0;i<4;i++)
        {
            SaveSlot.Load(s,fresh);
            for(int j=0;j<i;j++) battle.ChangeFormation(Pad.Right);
            var orders=battle.ConfirmFormation();
            Assert.Equal(i,orders.Formation);
            Assert.Equal(0,orders.Clash!.Row);
            Assert.All(orders.Clash.Orders,n=>Assert.Equal(TroopOrder.Advance,n));
        }
        SaveSlot.Load(s,fresh);
        battle.ConfirmFormation();
        Assert.Equal(8195,s.Frame);
        var start=SaveSlot.Pack(s);
        Assert.Equal(TroopOrder.Surround,battle.ChangeOrder(Pad.Right).Clash!.Orders[0]);
        Assert.Equal(1,battle.ChangeOrder(Pad.Down).Clash!.Row);
        Assert.Equal(TroopOrder.FallBack,battle.ChangeOrder(Pad.Left).Clash!.Orders[1]);
        var custom=SaveSlot.Pack(s);
        battle.ChangeOrder(Pad.Left);
        SaveSlot.Load(s,custom);
        Assert.Equal(TroopOrder.FallBack,battle.Current.Clash!.Orders[1]);
        Assert.Equal(0,battle.ChangeOrder(Pad.Up).Clash!.Row);
        SaveSlot.Load(s,start);
        battle.ChangeOrder(Pad.Left);
        var leaving=battle.FightRound();
        Assert.Equal(BattlePhase.Withdrawal,leaving.Phase);
        Assert.Equal(94,leaving.Clash!.FriendlyHealth);
        long frames=s.Frame-8225;
        var injury=battle.AcknowledgeWithdrawal();
        Assert.Equal(BattlePhase.Injury,injury.Phase);
        var returned=battle.ReturnToField();
        Assert.Equal((BattlePhase.SelectUnit,2,12),(returned.Phase,returned.Day,returned.Mobility));
        Assert.Equal(injury.Clash!.FriendlyHealth,s.Memory(0)[0x3c0+30*12]);
        var ram=s.Memory();
        var sram=s.Memory(0);
        SaveSlot.Load(s,start);
        f.Advance(30,Pad.Left);
        f.Advance((int)frames,Pad.A);
        f.Advance(120,Pad.A);
        f.Advance(240,Pad.A);
        Assert.Equal(ram,s.Memory());
        Assert.Equal(sram,s.Memory(0));

        SaveSlot.Load(s,start);
        var round=battle.FightRound();
        Assert.Equal(BattlePhase.Orders,round.Phase);
        Assert.Equal(18,round.Clash!.Squads.Count);
        Assert.Equal(356,round.Clash.Squads.Where(u=>u.Friendly && u.Corps==Corps.Infantry).Sum(u=>u.Strength));
        Assert.Equal(326,round.Clash.Squads.Where(u=>u.Friendly && u.Corps==Corps.Archers).Sum(u=>u.Strength));
        var ongoing=SaveSlot.Pack(s);
        battle.FightRound();
        var expected=s.Memory();
        SaveSlot.Load(s,ongoing);
        battle.FightRound();
        Assert.Equal(expected,s.Memory());
        Assert.Equal(12995,s.Frame);
        SaveSlot.Load(s,start);
        for(int i=0;i<4;i++) f.Advance(1200,Pad.A);
        Assert.Equal(expected,s.Memory());
        battle.FightRound();
        battle.FightRound();
        var opening=battle.FightRound();
        Assert.Equal(18995,s.Frame);
        Assert.Equal(BattlePhase.Duel,opening.Phase);
        Assert.Equal((37,92),(opening.Duel!.FriendlyHealth,opening.Duel.EnemyHealth));
        Assert.Equal(new DuelRider(30,new(18),new(26)),opening.Duel.FriendlyRider);
        Assert.Equal(new DuelRider(191,new(2),new(26)),opening.Duel.EnemyRider);
        Assert.Equal(DuelAttack.None,opening.Duel.Attack);
        var intro=SaveSlot.Pack(s);
        for(int i=0;i<2;i++) battle.ContinueDuel();
        Assert.Equal(DuelStep.Choice,battle.Current.Duel!.Step);
        var choice=SaveSlot.Pack(s);
        Assert.Equal(6,battle.DuelCursor(Pad.Up).Duel!.Choice);
        Assert.Throws<InvalidOperationException>(()=>battle.DuelCursor(Pad.Right));
        Assert.Equal(0,battle.DuelCursor(Pad.Down).Duel!.Choice);
        battle.DuelCursor(Pad.Down);
        battle.DuelCursor(Pad.Down);
        Assert.Equal(DuelStep.Submenu,battle.ContinueDuel().Duel!.Step);
        Assert.Equal(1,battle.DuelCursor(Pad.Right).Duel!.Choice);
        Assert.Equal(DuelStep.Choice,battle.CloseDuelPanel().Duel!.Step);
        battle.DuelCursor(Pad.Right);
        Assert.Equal(5,battle.DuelCursor(Pad.Up).Duel!.Choice);
        Assert.Equal(DuelStep.Inspect,battle.ContinueDuel().Duel!.Step);
        Assert.Equal(1,battle.DuelCursor(Pad.Down).Duel!.Choice);
        Assert.Equal(0,battle.DuelCursor(Pad.Up).Duel!.Choice);
        Assert.Equal(5,battle.CloseDuelPanel().Duel!.Choice);
        SaveSlot.Load(s,choice);
        battle.DuelCursor(Pad.Down);
        var heavy=battle.ContinueDuel().Duel!;
        Assert.Equal(DuelAttack.Heavy,heavy.Attack);
        Assert.Equal((37,92),(heavy.FriendlyBefore,heavy.EnemyBefore));
        Assert.Equal((65,27,false),(heavy.EnemyHealth,heavy.Damage,heavy.FriendlyHit));
        SaveSlot.Load(s,choice);
        battle.DuelCursor(Pad.Up);
        var desperate=battle.ContinueDuel().Duel!;
        Assert.Equal(DuelAttack.Desperate,desperate.Attack);
        Assert.True(desperate.SelfHit);
        Assert.Equal((37,21,16),(desperate.FriendlyBefore,desperate.FriendlyHealth,desperate.Damage));
        foreach(var side in new[]{0,1})
        {
            SaveSlot.Load(s,choice);
            battle.DuelCursor(Pad.Down);
            battle.DuelCursor(Pad.Down);
            battle.ContinueDuel();
            if (side==1) battle.DuelCursor(Pad.Right);
            Assert.Equal(DuelStep.Opening,battle.ContinueDuel().Duel!.Step);
        }
        SaveSlot.Load(s,choice);
        battle.DuelCursor(Pad.Down);
        battle.DuelCursor(Pad.Right);
        Assert.Equal(DuelStep.Dialogue,battle.ContinueDuel().Duel!.Step);
        Assert.Equal(DuelStep.Surrender,battle.ContinueDuel().Duel!.Step);
        Assert.Single(battle.ContinueDuel().Attack.Units);
        SaveSlot.Load(s,choice);
        battle.DuelCursor(Pad.Right);
        for(int i=0;i<6;i++) battle.ContinueDuel();
        Assert.Equal(DuelStep.Choice,battle.Current.Duel!.Step);
        Assert.Equal(78,battle.Current.Duel!.EnemyHealth);
        SaveSlot.Load(s,choice);
        var strike=battle.ContinueDuel();
        Assert.Equal(DuelStep.Impact,strike.Duel!.Step);
        Assert.Equal(DuelAttack.Normal,strike.Duel.Attack);
        Assert.Equal((84,8,false),(strike.Duel.EnemyHealth,strike.Duel.Damage,strike.Duel.FriendlyHit));
        var hit=SaveSlot.Pack(s);
        var missed=battle.ContinueDuel().Duel!;
        Assert.True(missed.EnemyActing);
        Assert.Equal(DuelAttack.Heavy,missed.Attack);
        Assert.Equal(0,missed.Damage);
        Assert.Equal((missed.FriendlyBefore,missed.EnemyBefore),(missed.FriendlyHealth,missed.EnemyHealth));
        SaveSlot.Load(s,hit);
        for(int i=1;i<9;i++) battle.ContinueDuel();
        Assert.Equal(DuelStep.Defeat,battle.Current.Duel!.Step);
        Assert.Equal(0,battle.Current.Duel!.FriendlyHealth);
        Assert.Equal(BattlePhase.SelectUnit,battle.ContinueDuel().Phase);
        Assert.Single(battle.Current.Attack.Units);
        Assert.Equal(8,battle.Current.Defense.Units[1].Troops);
        var finalRam=s.Memory();
        var finalSave=s.Memory(0);
        SaveSlot.Load(s,intro);
        f.Advance(120,Pad.A);
        f.Advance(120,Pad.A);
        for(int i=0;i<10;i++) f.Advance(480,Pad.A);
        Assert.Equal(finalRam,s.Memory());
        Assert.Equal(finalSave,s.Memory(0));
    }

    [Fact]
    public void IncomingAttackUntilDaySeven()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        for(int day=2;day<=6;day++)
        {
            if (day>2) b.Select();
            b.PrepareEndDay();
            b.ConfirmEndDay();
        }
        Assert.Equal(11315,s.Frame);
        var start=SaveSlot.Pack(s);
        Assert.Throws<InvalidOperationException>(()=>b.Select());
        b.Respond(); b.ConfirmFormation();
        Assert.Equal(BattlePhase.Orders,b.FightRound().Phase);
        Assert.Equal(BattlePhase.Fallen,b.FightRound().Phase);
        Assert.Equal(16775,s.Frame);
        var fallen=SaveSlot.Pack(s);
        var defeat=b.ResolveDefeat(rom);
        Assert.Equal((1,0),(defeat.FriendlyOfficersLost,defeat.EnemyOfficersLost));
        Assert.True(Regroup.FallenRecord(s.Memory(0),5));
        var homeAfterDefeat=ReturnToOrigin(b,s,rom,11);
        var defended=City.ReadOpening(rom,s.Memory(0))[4];
        Assert.Equal((700,259,1800,3241),(defeat.FriendlyLoss,defeat.EnemyLoss,homeAfterDefeat.Soldiers,defended.Soldiers));
        Assert.Equal((210,230,260,406),(homeAfterDefeat.Gold,homeAfterDefeat.Rice,defended.Gold,defended.Rice));
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),s.Context);
        var defeatedRam=s.Memory();
        var defeatedSram=s.Memory(0);
        SaveSlot.Load(s,fallen);
        var raw=new Opening(s);
        for(int turn=0;turn<7;turn++) raw.Advance(240,Pad.A);
        raw.Advance(30,Pad.Right);
        raw.Advance(240,Pad.A); raw.Advance(240,Pad.A);
        Assert.Equal(defeatedRam,s.Memory());
        Assert.Equal(defeatedSram,s.Memory(0));
        SaveSlot.Load(s,start);
        b.Respond();
        b.ChangeFormation(Pad.Right);
        Assert.Equal(1,b.ConfirmFormation().Formation);
        b.ChangeOrder(Pad.Left);
        var alternate=b.FightRound();
        Assert.Equal(BattlePhase.Withdrawal,alternate.Phase);
        Assert.Equal(BattlePhase.Incoming,b.AcknowledgeWithdrawal().Phase);
        SaveSlot.Load(s,start);
        int[] health=[71,64,64,64,51,51,44,35];
        for(int i=0;i<8;i++)
        {
            var incoming=b.Current;
            Assert.Equal(BattlePhase.Incoming,incoming.Phase);
            Assert.True(incoming.EnemyTurn);
            Assert.Equal((6,14-2*i,1),(incoming.Day,incoming.Mobility,incoming.EnemySlot));
            var formation=b.Respond();
            Assert.Equal((10,1),(formation.ActiveSlot,formation.EnemySlot));
            Assert.True(formation.EnemyTurn);
            var orders=b.ConfirmFormation();
            Assert.Empty(orders.Clash!.Squads);
            var changed=b.ChangeOrder(Pad.Left);
            Assert.Equal(TroopOrder.FallBack,changed.Clash!.Orders[0]);
            var checkpoint=SaveSlot.Pack(s);
            var retreat=b.FightRound();
            Assert.Equal(BattlePhase.Withdrawal,retreat.Phase);
            Assert.Equal((i==0 ? 77 : health[i-1],92),(retreat.Clash!.FriendlyHealth,retreat.Clash.EnemyHealth));
            Assert.Contains(retreat.Clash.Squads,u=>!u.Friendly && u.Corps==Corps.Officer && u.Strength==92);
            if (i==0)
            {
                var ram=s.Memory();
                SaveSlot.Load(s,checkpoint);
                b.FightRound();
                Assert.Equal(ram,s.Memory());
            }
            if (b.AcknowledgeWithdrawal().Phase==BattlePhase.Injury) b.ReturnToField();
            Assert.Equal(health[i],s.Memory(0)[0x3fc]);
        }
        Assert.Equal(28595,s.Frame);
        var next=b.Current;
        Assert.False(next.EnemyTurn);
        Assert.Equal((BattlePhase.SelectUnit,7,26,64,322),(next.Phase,next.Day,next.Mobility,next.Attack.Rice,next.Defense.Rice));
        var work=s.Memory();
        var persistent=s.Memory(0);
        var daySeven=SaveSlot.Pack(s);
        SaveSlot.Load(s,start);
        var f=new Opening(s);
        for(int i=0;i<8;i++)
        {
            f.Advance(120,Pad.A); f.Advance(420,Pad.A); f.Advance(120,Pad.A);
            f.Advance(30,Pad.Left); f.Advance(1200,Pad.A); f.Advance(120,Pad.A);
            if (i is 0 or 1 or 4 or 6 or 7) f.Advance(240,Pad.A);
        }
        Assert.Equal(work,s.Memory());
        Assert.Equal(persistent,s.Memory(0));
        SaveSlot.Load(s,daySeven);
        b.Select();
        b.OpenRetreatRoutes(rom);
        b.ConfirmRetreat(rom);
        Assert.Equal(294,ReturnToOrigin(b,s,rom,11).Rice);
    }

    [Fact]
    public void NativeRetreatToYanzhou()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        var f=new Opening(s);
        void Stage(int phase,int step)
        {
            var m=s.Memory();
            Assert.Equal((phase,step),((int)m[0x500],(int)m[0x501]));
        }
        void Confirm(int phase,int step,int frames=240)
        {
            f.Advance(frames,Pad.A);
            Stage(phase,step);
        }
        f.Advance(240,Pad.B);
        b.PointAt(2,16);
        Assert.Equal(10,b.Select().ActiveSlot);
        var command=SaveSlot.Pack(s);
        var initial=s.Memory(0);
        f.Advance(30,Pad.Up);
        Confirm(6,1,120);
        Confirm(6,2);
        f.Advance(240,Pad.B);
        Assert.Equal(BattlePhase.SelectUnit,b.Current.Phase);
        Assert.Equal(initial[0x160..0x180],s.Memory(0)[0x160..0x180]);
        SaveSlot.Load(s,command);
        f.Advance(30,Pad.Up);
        Confirm(6,1,120);
        Confirm(6,2);
        Confirm(6,3);
        Confirm(6,4);
        Confirm(12,3);
        Assert.Equal(5,s.Memory(0)[0x172]);
        Confirm(13,1);
        Confirm(13,2);
        Confirm(13,3);
        Confirm(13,5);
        Assert.Equal(255,s.Memory()[0x580]);
        Confirm(13,5); // Mark the remaining officer before confirming the last column.
        Assert.Equal(0,s.Memory()[0x580]);
        f.Advance(30,Pad.Right);
        Assert.Equal(1,s.Memory()[18]);
        Confirm(13,6);
        Confirm(15,3);
        Assert.Equal(10775,s.Frame);
        Assert.Equal(new byte[]{0,0x82,0xa0,0xdf},s.Memory()[..4]);
        var ram=s.Memory(0);
        var cities=City.ReadOpening(File.ReadAllBytes(Fixture.Rom),ram);
        Assert.Equal(2,ram[0xf05]);
        Assert.Equal(new byte[]{131,5,30},ram[0x171..0x174]);
        var home=cities[11];
        var enemy=cities[4];
        Assert.Equal((1,220,324,3,2500),(home.Owner,home.Gold,home.Rice,home.Officers,home.Soldiers));
        Assert.Equal((3,270,376,4,3500),(enemy.Owner,enemy.Gold,enemy.Rice,enemy.Officers,enemy.Soldiers));
        var native=s.Memory();
        var rom=File.ReadAllBytes(Fixture.Rom);
        SaveSlot.Load(s,command);
        Assert.Equal(BattlePhase.Retreat,b.OpenRetreatRoutes(rom).Phase);
        var pending=SaveSlot.Pack(s);
        Assert.Equal(BattlePhase.SelectUnit,b.CancelRetreat().Phase);
        Assert.Equal(initial[0x160..0x180],s.Memory(0)[0x160..0x180]);
        Assert.Throws<InvalidOperationException>(()=>b.ConfirmRetreat(rom));
        SaveSlot.Load(s,pending);
        var result=b.ConfirmRetreat(rom);
        Assert.True(result.Ended);
        Assert.Equal(new AssaultResult(DefenseOutcome.Withdrawal,0,0,0,0),result.Report);
        Assert.Equal(2,result.Orders);
        Assert.Equal(home,ReturnToOrigin(b,s,rom,11));
        Assert.Equal(enemy,City.ReadOpening(rom,s.Memory(0))[4]);
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),s.Context);
        Assert.Equal(native,s.Memory());
        Assert.Equal(ram,s.Memory(0));
        var back=SaveSlot.Pack(s);
        SaveSlot.Load(s,pending);
        Assert.Equal(BattlePhase.Retreat,b.Current.Phase);
        SaveSlot.Load(s,back);
        using var action=new DomesticOrder(s,rom,Investment.Land,0);
        var receipt=action.Confirm();
        Assert.Equal(1,receipt.OrdersLeft);
        Assert.True(receipt.After.Land>home.Land);
    }

    [Fact]
    public void RetreatOneOfficerThenCommander()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        Assert.Equal(11,b.OpenRetreatRoutes(rom).ActiveSlot);
        var pending=SaveSlot.Pack(s);
        var single=b.ConfirmRetreat(rom);
        Assert.False(single.Ended);
        Assert.Null(single.Report);
        Assert.Equal((210,230,2,1800),(single.Home.Gold,single.Home.Rice,single.Home.Officers,single.Home.Soldiers));
        Assert.Equal(BattlePhase.SelectUnit,b.Current.Phase);
        var unit=Assert.Single(b.Current.Attack.Units);
        Assert.Equal(5,unit.Officer);
        var after=SaveSlot.Pack(s);
        var actual=s.Memory();
        var persistent=s.Memory(0);
        SaveSlot.Load(s,pending);
        var f=new Opening(s);
        f.Advance(240,Pad.A);
        f.Advance(240,Pad.A);
        Assert.Equal(actual,s.Memory());
        Assert.Equal(persistent,s.Memory(0));
        SaveSlot.Load(s,after);
        b.PointAt(unit.X,unit.Y);
        b.Select();
        b.OpenRetreatRoutes(rom);
        var result=b.ConfirmRetreat(rom);
        Assert.True(result.Ended);
        Assert.Equal(new AssaultResult(DefenseOutcome.Withdrawal,0,0,0,0),result.Report);
        Assert.Equal((220,324,3,2500),(result.Home.Gold,result.Home.Rice,result.Home.Officers,result.Home.Soldiers));
        Assert.Equal(10175,s.Frame);
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),s.Context);
    }

    [Theory]
    [InlineData(1,11,4,1)]
    [InlineData(1,11,4,0)]
    [InlineData(1,11,12,1)]
    [InlineData(0,2,1,1)]
    public void RetreatFirstDay(int ruler,int home,int target,int commander)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame(); f.Select(ruler); f.Confirm(); f.Browse(home);
        int[] rows=target==12 ? [1] : commander==0 ? [0,1] : [1,2];
        using var march=new ExpeditionOrder(s,rom,target,rows,commander,10,100);
        march.Confirm();
        var b=new BattleController(s);
        b.StartDeployment();
        foreach(int _ in rows) b.Place();
        var leader=b.Current.Attack.Units.First();
        b.PointAt(leader.X,leader.Y);
        b.Select();
        var route=b.OpenRetreatRoutes(rom);
        if(route.Phase==BattlePhase.RetreatChoice)
            b.ReviewRetreat(route.RetreatChoices.ToList().FindIndex(r=>r.City==home));
        var result=b.ConfirmRetreat(rom);
        Assert.True(result.Ended);
        Assert.Equal(march.Source,ReturnToOrigin(b,s,rom,home));
        Assert.Equal(march.Target,City.ReadOpening(rom,s.Memory(0))[target]);
        Assert.Equal(new PlayContext(PlayScene.Map,ruler,home),s.Context);
    }

    [Fact]
    public void TacticTargetCancelAndFireReplay()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        var before=SaveSlot.Pack(s);
        var menu=b.OpenTactics();
        Assert.Equal(new[]{0,1,2,3,4,5},menu.Tactic!.Ids);
        var start=SaveSlot.Pack(s);
        b.PickTactic(2);
        b.AimTactic();
        b.Nudge(Pad.Up);
        Assert.Equal(0,b.CancelTactic().Tactic!.Selected);
        var cancelled=b.CancelTactic();
        Assert.Equal(BattlePhase.SelectUnit,cancelled.Phase);
        Assert.Equal((14,10,94,800),(cancelled.Mobility,cancelled.Attack.Gold,cancelled.Attack.Rice,cancelled.Defense.Units[1].Troops));
        SaveSlot.Load(s,start);
        b.PickTactic(1);
        b.AimTactic();
        Assert.Throws<InvalidOperationException>(()=>b.TargetTactic());
        b.PointAt(19,14);
        var previous=s.Memory();
        Assert.Throws<InvalidOperationException>(()=>b.TargetTactic());
        Assert.Equal(previous,s.Memory());
        b.PointAt(13,13);
        Assert.Equal(BattlePhase.TacticRejected,b.TargetTactic().Phase);
        Assert.Equal(11,b.DismissTactic().ActiveSlot);
        Assert.Equal(11,b.AimTactic().ActiveSlot);
        Assert.Equal(1,b.TargetTactic().EnemySlot);
        SaveSlot.Load(s,start);
        b.AimTactic();
        b.PointAt(13,13);
        Assert.Equal(BattlePhase.TacticReady,b.TargetTactic().Phase);
        Assert.Throws<InvalidOperationException>(()=>b.CancelTactic());
        var pending=SaveSlot.Pack(s);
        var result=b.ResolveTactic();
        Assert.Equal((8,694,106,false),(result.Mobility,result.Defense.Units[1].Troops,result.Tactic!.Effect,result.Tactic.Failed));
        var outcome=SaveSlot.Pack(s);
        var end=b.DismissTactic();
        Assert.Equal((13,14,8),(end.CursorX,end.CursorY,end.Mobility));
        var ram=s.Memory();
        var persistent=s.Memory(0);
        SaveSlot.Load(s,pending);
        b.ResolveTactic(); b.DismissTactic();
        Assert.Equal(ram,s.Memory());
        SaveSlot.Load(s,outcome);
        b.DismissTactic();
        Assert.Equal(persistent,s.Memory(0));
        var rom=File.ReadAllBytes(Fixture.Rom);
        b.PointAt(2,16); b.Select(); b.OpenRetreatRoutes(rom);
        var withdrawal=b.ConfirmRetreat(rom);
        Assert.Equal(new AssaultResult(DefenseOutcome.Withdrawal,0,106,0,0),withdrawal.Report);
        SaveSlot.Load(s,before);
        var f=new Opening(s);
        f.Advance(30,Pad.Down);
        f.Advance(120,Pad.A);
        f.Advance(120,Pad.A);
        f.Advance(30,Pad.Up);
        f.Advance(120,Pad.A);
        f.Advance(480,Pad.A);
        f.Advance(240,Pad.A);
        Assert.Equal(ram,s.Memory());
        Assert.Equal(persistent,s.Memory(0));
        b.Select(); b.OpenTactics(); b.AimTactic(); b.Nudge(Pad.Up); b.TargetTactic(); b.ResolveTactic();
        Assert.Equal(2,b.DismissTactic().Mobility);
        b.Select(); b.OpenTactics();
        Assert.Throws<InvalidOperationException>(()=>b.AimTactic());
        Assert.Equal(BattlePhase.Tactics,b.Current.Phase);
        b.CancelTactic();
        b.PointAt(2,16);
        b.Select();
        Assert.Equal(new[]{0,1,2,3},b.OpenTactics().Tactic!.Ids);
    }

    [Fact]
    public void VictoryAtJizhouAndNewOrders()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        Assert.Throws<InvalidOperationException>(()=>b.ClaimVictory(rom));
        b.PrepareEndDay(); b.ConfirmEndDay();
        b.PointAt(13,14); b.Select(); b.StartMove();
        for(int i=0;i<3;i++) b.Nudge(Pad.Right);
        b.FinishMove(); b.Select(); b.OpenTactics();
        b.TacticCursor(Pad.Up); b.TacticCursor(Pad.Right); b.AimTactic();
        b.PointAt(20,14); b.TargetTactic(); b.ResolveTactic(); b.DismissTactic();
        b.Select(); b.PrepareEndDay(); b.ConfirmEndDay();
        for(int i=0;i<6;i++) b.ContinueEnemyTactic();
        b.PointAt(16,14); b.Select(); b.StartMove(); b.Nudge(Pad.Down);
        for(int i=0;i<4;i++) b.Nudge(Pad.Right);
        b.FinishMove(); b.Select(); b.Aim(); b.Nudge(Pad.Up); b.Engage();
        b.EnterFormation();
        Assert.Equal(14285,s.Frame);
        Assert.Equal(TerrainKind.Fort,b.Current.ClashGround);
        b.ChangeFormation(Pad.Right); b.ChangeFormation(Pad.Right);
        b.ConfirmFormation();
        for(int i=0;i<5;i++) b.FightRound();
        Assert.Equal(25685,s.Frame);
        int choices=0;
        for(int i=0;i<32 && !b.Current.CommanderDefeated;i++)
        {
            if (b.Current.Duel!.Step==DuelStep.Choice && ++choices>2) b.DuelCursor(Pad.Down);
            b.ContinueDuel();
        }
        Assert.Equal(5,choices);
        Assert.True(b.Current.CommanderDefeated);
        Assert.Equal(32975,s.Frame);
        var win=SaveSlot.Pack(s);
        var report=b.ClaimVictory(rom);
        Assert.Equal(new DuelPrize(30,8,new Equipment(14)),report.Prize);
        Assert.Equal((717,1000,2),(report.FriendlyLoss,report.EnemyLoss,report.Orders));
        Assert.Equal((0,1),(report.FriendlyOfficersLost,report.EnemyOfficersLost));
        Assert.Equal((1,280,371,2,783),(report.Captured.Owner,report.Captured.Gold,report.Captured.Rice,
            report.Captured.Officers,report.Captured.Soldiers));
        Assert.Equal(new PlayContext(PlayScene.Map,1,4),s.Context);
        var work=s.Memory();
        var ram=s.Memory(0);
        var map=SaveSlot.Pack(s);
        Assert.Equal(new byte[]{5,30},ram[0x91..0x93]);
        Assert.Equal(new byte[]{191,51,167},ram[0x75..0x78]);
        var roster=Opening.Roster(ram);
        Assert.Equal((3,2,"袁谭",70),(roster[1].Cities,roster[3].Cities,roster[3].Name,roster[3].Health));
        SaveSlot.Load(s,win);
        var f=new Opening(s);
        f.Advance(480,Pad.A);
        for(int i=0;i<3;i++) f.Advance(240,Pad.A);
        f.Advance(480);
        Assert.Equal(34655,s.Frame);
        Assert.Equal(work,s.Memory());
        Assert.Equal(ram,s.Memory(0));
        SaveSlot.Load(s,win);
        Assert.Equal(report,b.ClaimVictory(rom));
        SaveSlot.Load(s,map);
        using var order=new DomesticOrder(s,rom,Investment.Land,0);
        var receipt=order.Confirm();
        Assert.Equal(1,receipt.OrdersLeft);
        Assert.Equal(4,receipt.After.Id);
        Assert.True(receipt.After.Land>report.Captured.Land);
    }

    [Fact]
    public void TacticMountainAndCommander()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var b=Approach(s);
        b.PrepareEndDay();
        b.ConfirmEndDay();
        b.PointAt(13,14);
        b.Select();
        b.StartMove();
        for(int i=0;i<3;i++) b.Nudge(Pad.Right);
        b.FinishMove();
        b.Select();
        b.OpenTactics();
        Assert.Equal(9155,s.Frame);
        var menu=SaveSlot.Pack(s);
        foreach(var (id,delay,effect,failed) in new[]{
            (1,0,0,true),(1,15,7,false),(2,0,3,false),(3,0,0,true),(3,60,142,false),(5,0,59,false)})
        {
            SaveSlot.Load(s,menu);
            if (id==5) b.TacticCursor(Pad.Up);
            else if (id>=2) b.TacticCursor(Pad.Down);
            if ((id&1)==1) b.TacticCursor(Pad.Right);
            Assert.Equal(id,b.AimTactic().Tactic!.Id);
            b.PointAt(id==5 ? 20 : 19,14);
            new Opening(s).Advance(delay);
            var target=b.TargetTactic();
            Assert.Equal(BattlePhase.TacticReady,target.Phase);
            var checkpoint=SaveSlot.Pack(s);
            var result=b.ResolveTactic();
            Assert.Equal((failed,effect),(result.Tactic!.Failed,result.Tactic.Effect));
            Assert.Equal(target.Mobility-TacticState.MobilityCost(rom,id),result.Mobility);
            Assert.Equal(id==5 ? 303 : 362,result.Defense.Rice);
            Assert.Equal(id==3 ? 1000-effect : 1000,result.Defense.Units[2].Troops);
            Assert.Equal(91-(id==1 ? effect : 0),s.Memory(0)[0x624]);
            b.DismissTactic();
            var ram=s.Memory();
            var persistent=s.Memory(0);
            SaveSlot.Load(s,checkpoint);
            var f=new Opening(s);
            f.Advance(480,Pad.A); f.Advance(240,Pad.A);
            Assert.Equal(ram,s.Memory());
            Assert.Equal(persistent,s.Memory(0));
        }
        // After the last (fire arrow) sample the three garrison officers respond in succession.
        Assert.Equal(10295,s.Frame);
        b.Select();
        b.PrepareEndDay();
        var endDay=SaveSlot.Pack(s);
        var raw=new Opening(s);
        raw.Advance(540,Pad.A);
        foreach(var (slot,mobility) in new[]{(0,18),(2,9),(3,3)})
        {
            var prompt=s.Memory();
            Assert.Equal(new byte[]{8,9},prompt[0x500..0x502]);
            Assert.Equal(slot,prompt[0x509]);
            Assert.Equal(mobility,prompt[0x505]);
            raw.Advance(240,Pad.A);
            var response=s.Memory();
            Assert.Equal(new byte[]{8,11},response[0x500..0x502]);
            Assert.Equal(new byte[]{0,255},response[0x543..0x545]);
            Assert.Equal(slot,response[0x509]);
            raw.Advance(240,Pad.A);
        }
        Assert.Equal(12575,s.Frame);
        var next=b.Current;
        Assert.Equal((BattlePhase.SelectUnit,4,22,82,289),(next.Phase,next.Day,next.Mobility,next.Attack.Rice,next.Defense.Rice));
        raw.Advance(90);
        var expectedWork=s.Memory();
        var expectedSave=s.Memory(0);
        SaveSlot.Load(s,endDay);
        Assert.Equal(BattlePhase.EnemyTactic,b.ConfirmEndDay().Phase);
        var enemyStart=SaveSlot.Pack(s);
        Assert.Throws<InvalidOperationException>(()=>b.Select());
        foreach(int slot in new[]{0,2,3})
        {
            Assert.Equal(slot,b.Current.EnemySlot);
            Assert.Null(b.Current.EnemyEffect);
            var result=b.ContinueEnemyTactic();
            Assert.Equal(new EnemyTacticResult(0,true,0),result.EnemyEffect);
            b.ContinueEnemyTactic();
        }
        Assert.Equal(expectedWork,s.Memory());
        Assert.Equal(expectedSave,s.Memory(0));
        var siege=SaveSlot.Pack(s);
        Assert.Equal(3,b.Nudge(Pad.Right).CursorX);
        SaveSlot.Load(s,enemyStart);
        raw.Advance(15);
        for(int i=0;i<5;i++) b.ContinueEnemyTactic();
        Assert.Equal(new EnemyTacticResult(0,false,133),b.Current.EnemyEffect);
        Assert.Equal(667,b.Current.Attack.Units[1].Troops);
        var impact=SaveSlot.Pack(s);
        Assert.Equal(83,b.ContinueEnemyTactic().Attack.Rice);
        var work=s.Memory();
        SaveSlot.Load(s,impact);
        b.ContinueEnemyTactic();
        Assert.Equal(work,s.Memory());
        SaveSlot.Load(s,menu);
        b.PickTactic(4);
        b.AimTactic();
        b.PointAt(19,14);
        Assert.Equal(BattlePhase.TacticRejected,b.TargetTactic().Phase);
        Assert.Equal(14,b.DismissTactic().Mobility);
        SaveSlot.Load(s,siege);
        for(int day=4;day<=10;day++)
        {
            Assert.Equal(day,b.Current.Day);
            b.PointAt(16,14);
            for(int attempt=0;attempt<2;attempt++)
            {
                b.Select(); b.OpenTactics();
                b.TacticCursor(Pad.Up); b.TacticCursor(Pad.Right); b.AimTactic();
                b.PointAt(20,14); b.TargetTactic(); b.ResolveTactic(); b.DismissTactic();
            }
            if (day<10)
            {
                b.Select(); b.PrepareEndDay(); b.ConfirmEndDay();
            }
            // On day ten the second fire arrow spends the last point and yields automatically.
            Assert.Equal(BattlePhase.EnemyTactic,b.Current.Phase);
            for(int i=0;i<6;i++) b.ContinueEnemyTactic();
            if (day==8)
                Assert.Equal((81,282),(b.Current.Defense.Gold,b.Current.Defense.Rice));
        }
        Assert.Equal(11,b.Current.Day);
    }
}
