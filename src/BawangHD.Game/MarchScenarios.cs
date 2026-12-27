using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunVillageScenario(bool marchOnly)
    {
        string start=Path.Combine(BaseDir,"local","test","defense-fire.bwh");
        async Task March(int x,int y,params Key[] moves)
        {
            await Click(54+x*44,138+BattleTerrain.Row(y)*44);
            await Press(Key.Enter);
            foreach(var move in moves) await Press(move);
            Require(Battle.Current.Phase==BattlePhase.Movement,"march to service");
            await Joy(JoyButton.A);
            Require(Battle.Current.Visit?.Step==VillageStep.Arrival,"enter village");
        }
        LoadProgress(start);
        await Frame();
        var mapFrame=session!.Frame;
        var standards=panel.GetChildren().OfType<UnitStandard>().ToArray();
        Require(standards.Length==Battle.Current.Friendly.Units.Count+Battle.Current.Enemy.Units.Count &&
            standards.Count(u=>u.Commander)==2 && standards.All(u=>u.MouseFilter==MouseFilterEnum.Ignore &&
                u.TextureFilter==CanvasItem.TextureFilterEnum.Nearest && u.Size==new Vector2(TacticalChart.Cell,TacticalChart.Cell)) &&
            standards.Any(u=>u.Garrison && u.Friendly),"battlefield standards");
        Require(dayUnits.All(t=>t.Flag.Figure==marshals.Get(t.Unit.Officer,
            Battle.Current.Friendly.Units.Contains(t.Unit),t.Unit.Slot%10==0) &&
            t.Number.Position==t.Flag.Position+t.Flag.NumberOffset),"officer costume and number follow unit");
        Require(Enumerable.Range(1,20).All(n=>body.GetStringSize(n.ToString(),HorizontalAlignment.Left,-1,
            n>9?12:14).X<=(n>9?16:10)),
            "all two-digit roster numbers fit on the tactical marker");
        Pump(new InputEventMouseMotion {Position=new(1330,798),GlobalPosition=new(1330,798)});
        await Frame();
        Require(status.Text.Contains("敌军主将") && status.Text.Contains("体力") && session.Frame==mapFrame,
            "commander hover without input");
        await CaptureForCheck("battle-standards");
        await Click(1330,798);
        Require(Battle.Current.Inspected is {Officer:51,Slot:10},"opponent data");
        await CaptureForCheck("battle-inspect");
        await Joy(JoyButton.B);
        Require(Battle.Current is {Phase:BattlePhase.SelectUnit,CursorX:29,CursorY:16,Mobility:16},"resume inspection");
        await Click(978,534);
        await Press(Key.Enter);
        int cost=Battle.Routes().Cost(17,10);
        long initialFrame=session!.Frame;
        await Click(54,138);
        Require(session.Frame==initialFrame,"reject distant destination");
        Pump(new InputEventMouseMotion {Position=new(802,578),GlobalPosition=new(802,578)});
        await Frame();
        Require(status.Text.Contains($"消耗 {cost}　剩余 {16-cost}") && session.Frame==initialFrame,
            "hover replaces previous error without spending mobility");
        Require(buttons.All(b=>b.Position.X>=1490) && status.MouseFilter==MouseFilterEnum.Ignore,
            "cost appears in the footer without buttons on the map");
        await CaptureForCheck("battle-route");
        await Click(802,578);
        Require(Battle.Current is {Phase:BattlePhase.Movement,CursorX:17,CursorY:10} moved &&
            moved.Mobility==16-cost,"multi-cell movement without committing");
        await Joy(JoyButton.B);
        Require(Battle.Current.Mobility>16-cost,"undo last step");
        if(marchOnly)
        {
            await Click(1782,843);
            Require(Battle.Current is {Phase:BattlePhase.Command,Mobility:16,ActiveSlot:0},"cancel entire march");
            var origin=session.Frame;
            var commandMemory=session.Memory();
            await Click(54,138);
            Require(session.Frame==origin && commandMemory.AsSpan().SequenceEqual(session.Memory()),"no partial command");
            var second=Battle.Current.Friendly.Units[1];
            await Click(54+44*second.X,138+44*BattleTerrain.Row(second.Y));
            Require(Battle.Current.ActiveSlot==second.Slot && Battle.Current.Mobility==16,"switch directly on map");
            await Click(978,534);
            Require(Battle.Current.ActiveSlot==0 && panel.GetChildren().OfType<TacticalChart>().Single().Routes!=null,
                "preview with no move button");
            long selected=session.Frame;
            Require(buttons.Count(b=>b.Text=="计策")==1 && buttons.All(b=>b.Position.X>=1490),
                "single fixed command area");
            Pump(new InputEventMouseButton {ButtonIndex=MouseButton.Left,Pressed=true,Position=new(802,578)});
            Pump(new InputEventMouseButton {ButtonIndex=MouseButton.Left,Pressed=false,Position=new(846,578)});
            Require(session.Frame==selected,"releasing in another cell cancels a press");
            await CaptureForCheck("field-command");
            await Click(802,578);
            Require(Battle.Current is {Phase:BattlePhase.Movement,CursorX:17,CursorY:10} &&
                movingFlags.Count+displayedSteps>=5,"one-click march follows all native steps");
            Require(panel.GetNode<Button>("FinishMarch").Position.X>=1490,"fixed confirmation area");
            await Click(1782,843);
            Require(session.Frame==selected && Battle.Current.Mobility==16,"one-click cancel restores exact frame");
            await Press(Key.Escape);
            await Click(1670,666);
            Require(Battle.Current.Phase==BattlePhase.EndDay,"end day from unit selection");
            GD.Print("BWH_MARCH_INPUT_OK preview, move, switch, animation, undo and day review");
            Finish();
            return;
        }
        await Click(802,578);
        await Joy(JoyButton.A);
        Require(Battle.Current.Visit?.Step==VillageStep.Arrival,"arrive by mouse");
        Require(GetViewport().GuiGetFocusOwner() is Button {Text:"买入军粮"},"market focus");
        await Press(Key.Enter);
        await Click(1540,701);
        Require(Battle.Current.Visit is {Quantity:893,Price:1038},"maximum buy");
        await Joy(JoyButton.B);
        await Click(1610,601);
        await Click(1810,631);
        await Click(1680,631);
        Require(Battle.Current.Visit is {Step:VillageStep.Sell,Quantity:110,Price:82},"sell quote");
        await CaptureForCheck("village-grain");
        await Click(1770,704);
        Require(Battle.Current is {Visit.Step:VillageStep.Receipt,Friendly.Gold:1120,Friendly.Rice:1099},
            "settled sale");
        await Joy(JoyButton.A);
        Require(Battle.Current.Phase==BattlePhase.SelectUnit,"return from market");
        int remaining=Battle.Current.Mobility;
        await Click(802,578);
        var revisit=panel.GetNode<Button>("RevisitVillage").GetGlobalRect().GetCenter();
        await Click((int)revisit.X,(int)revisit.Y);
        Require(Battle.Current.Visit?.Step==VillageStep.Arrival && Battle.Current.Mobility==remaining,
            "re-enter market under the selected unit by mouse");
        await Press(Key.Escape);
        await March(24,8,Key.Up);
        Require(GetViewport().GuiGetFocusOwner() is Button {Text:"离开聚落"} &&
            Battle.Current.Visit?.Service==VillageService.Clinic,"healthy visitor");
        await Press(Key.Escape);
        Require(Battle.Current.Phase==BattlePhase.SelectUnit,"leave clinic");
        LoadProgress(start);
        await Frame();
        await Click(978,534);
        await Joy(JoyButton.B);
        await Press(Key.I);
        Require(Battle.Current.Inspected is {Officer:222,Slot:0},"own officer");
        await Press(Key.Enter);
        await March(21,9,Key.Down,Key.Down,Key.Down,Key.Down,Key.Left);
        await Joy(JoyButton.A);
        Require(Battle.Current.Visit?.Goods[0].Id==0,"swords");
        await Joy(JoyButton.B);
        await Click(1760,615);
        await Click(1640,619);
        Require(Battle.Current.Visit is {Cursor:3,Price:150},"armor comparison");
        await CaptureForCheck("village-goods");
        await Click(1670,759);
        Require(Battle.Current is {Visit.Step:VillageStep.Receipt,Visit.Worn:98,Friendly.Gold:888},
            "equipped armor");
        await Press(Key.Enter);
        Require(Battle.Current.Phase==BattlePhase.SelectUnit,"return from armory");
        GD.Print("BWH_VILLAGE_INPUT_OK");
        Finish();
    }

    async Task RunSortieScenario()
    {
        void CheckMarchRows(int count)
        {
            var portraits=panel.GetChildren().OfType<TextureRect>().Where(t=>t.Texture is AtlasTexture).ToArray();
            Require(portraits.Length==count,"one portrait per officer");
            Require(buttons.Count(b=>b.Text is "核对进驻" or "核对出征")==1 &&
                buttons.All(b=>b.Text!="准备辎重"),"one march review route");
            var roster=DomesticOrder.Officers(session!.Memory(0),selectedCity);
            for(int i=0;i<count;i++)
            {
                var pick=buttons[2*i].GetRect();
                var face=portraits.Single(t=>pick.HasPoint(t.Position));
                Require(pick.Encloses(face.GetRect()) && face.Size.X==face.Size.Y && face.MouseFilter==MouseFilterEnum.Ignore,
                    $"portrait {i} stays in its row");
                Require(pick.Position.X==54 && pick.End.Y<900 && pick.Size.X>920 &&
                    buttons[2*i+1].Position.Y==pick.Position.Y && !pick.Intersects(buttons[2*i+1].GetRect()),
                    $"row {i} stays clear of the command column and footer");
                var o=roster[i];
                var numbers=panel.GetChildren().OfType<Label>().Where(l=>pick.HasPoint(l.Position) &&
                    l.Position.X>=428).OrderBy(l=>l.Position.X).Select(l=>l.Text);
                Require(numbers.SequenceEqual(new[]{o.Troops,o.Health,o.Force,o.Intellect,RewardOrder.Loyalty(session.Memory(0),o.Id)}
                    .Select(n=>n.ToString("N0"))),"aligned statistics follow original officer slots");
            }
        }
        Start(); Choose(1); Confirm();
        var start=session!.Memory(0);
        await ClickControl(buttons.Single(b=>b.Text=="出征"));
        await Click(967,426);
        Require(page==Page.March && marchTarget==4,"launch from our city");
        CheckMarchRows(3);
        long prior=session.Frame;
        Require(buttons[0].HasFocus() && buttons.Single(b=>b.Text=="核对出征").Disabled &&
            ShowsPortrait("曹操") && ShowsPortrait("于禁") && ShowsPortrait("夏侯惇"),"muster starts on first row");
        await Joy(JoyButton.DpadDown);
        Require(buttons[2].HasFocus() && buttons[3].Disabled,"next row cannot command before joining");
        await Joy(JoyButton.A);
        Require(marchRows.SetEquals([1]) && commander==1 && buttons[2].HasFocus(),"first selection commands");
        await Click(675,(int)buttons[2].GetRect().GetCenter().Y);
        Require(commander<0 && marchRows.Count==0 && session.Frame==prior,"deselect from statistics");
        await ClickControl(buttons[2]);
        await ClickControl(buttons[4]);
        await Press(Key.Right);
        Require(buttons[5].HasFocus(),"right to assign a selected officer");
        await Joy(JoyButton.A);
        Require(commander==2 && marchRows.SetEquals([1,2]) && buttons[4].HasFocus(),"change commander only");
        await ClickControl(buttons[3]);
        Require(commander==1 && buttons[3].Disabled,"mouse assignment retains the troop list");
        async Task PadNumber(string text)
        {
            var pad=panel.GetNode<Control>("AmountPad");
            var point=pad.GetChildren().OfType<Button>().Single(b=>b.Text==text).GetGlobalRect().GetCenter();
            await Click((int)point.X,(int)point.Y);
        }
        await Click(1573,620);
        await Click(1667,775);
        Require(marchGold==10 && marchRice==100 && session.Frame==prior,"single-click standard cargo");
        await Click(1482,620);
        await PadNumber("1");
        await PadNumber("1");
        await PadNumber("7");
        await CaptureForCheck("sortie-amount");
        await PadNumber("填入数量");
        Require(marchGold==117 && amountHandler==null && session.Frame==prior,"exact supplies by mouse");
        await Click(1482,775);
        await Press(Key.Key9);
        await Press(Key.Key9);
        await Press(Key.Key9);
        await Press(Key.Enter);
        await Press(Key.F1);
        Require(amountHandler!=null && marchRice==100 && archive==null,"over-limit input remains pending");
        await Press(Key.Backspace);
        await Press(Key.Enter);
        Require(amountHandler==null && marchRice==99,"keyboard exact supplies after correction");
        await Click(1482,775);
        await PadNumber("100");
        foreach(bool down in new[]{true,false})
            Pump(new InputEventMouseButton{ButtonIndex=MouseButton.Right,Pressed=down});
        await Frame();
        Require(marchRice==99 && page==Page.March && amountHandler==null,"cancel number only");
        await Click(1722,681);
        await Click(1832,845);
        Require(marchRows.SetEquals([1,2]) && commander==1 && marchGold==110 && marchRice==330 &&
            session.Frame==prior && session.Memory(0).AsSpan().SequenceEqual(start),"list and quick cargo");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
        {
            await RoundTrip(Page.March);
            var old=CurrentDraft()! with {Page=DraftPage.Supplies,Focus=12};
            var bytes=GameSave.Pack(session,old);
            Resume(GameSave.Load(session,Rom,bytes));
            await Frame();
            Require(page==Page.March && commander==1 && marchRows.SetEquals([1,2]) &&
                marchGold==110 && marchRice==330 && buttons.Single(b=>b.Text=="核对出征").HasFocus(),
                "legacy supplies load in the single list");
        }
        await CaptureForCheck("sortie-party");
        await Click(1733,995);
        Require(page==Page.MarchReview && expedition is {Gold:110,Rice:330,Troops:1500} &&
            buttons.Count==2 && buttons[1].Text=="返回调整","one review with one return");
        await CaptureForCheck("sortie-direct-review");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.MarchReview);
        await Joy(JoyButton.B);
        Require(page==Page.March && commander==1 && marchGold==110 && marchRice==330 &&
            session.Memory(0).AsSpan().SequenceEqual(start),"one step back to original muster");
        await Click(177,994);
        Require(page==Page.Target && retargetingMarch && marchTarget==4,"retarget from muster");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.Target);
        var changeTarget=Pin(City.ReadOpening(Rom,start)[10],0,122,1440);
        await Click((int)changeTarget.X,(int)changeTarget.Y);
        Require(page==Page.March && marchTarget==10 && !retargetingMarch && marchRows.SetEquals([1,2]) &&
            commander==1 && marchGold==110 && marchRice==330,"changing target preserves party and supplies");
        await Press(Key.Escape);
        await Click(967,426);
        Require(page==Page.March && marchTarget==4 && marchRows.SetEquals([1,2]) &&
            session.Memory(0).AsSpan().SequenceEqual(start),"retarget back without spending");
        await ClickControl(buttons[2]);
        await ClickControl(buttons[4]);
        await ClickControl(buttons[0]);
        Require(status.Text.Contains("于禁") && marchRows.SetEquals([0]) && buttons[3].Disabled &&
            buttons[5].Disabled,"next governor and ruler command lock");
        await ClickControl(buttons[2]);
        await ClickControl(buttons[4]);
        Require(status.Text.Contains("空城") && commander==0 && buttons[3].Disabled &&
            buttons[5].Disabled,"full sortie warning and ruler command lock");
        await Click(1722,681);
        await Click(1722,845);
        Require(marchGold==110 && marchRice==165 && session.Frame==prior,"both half-stock controls");
        await CaptureForCheck("march-sliders");
        await Click(1366,682);
        await Click(1366,845);
        Require(marchGold==0 && marchRice==0 && session.Frame==prior,"clear both supplies");
        await Click(1733,995);
        Require(page==Page.MarchReview && expedition is {AllMarch:true,Governor:null} &&
            GetViewport().GuiGetFocusOwner() is Button {Text:"留将守城"},"safe full sortie focus");
        await CaptureForCheck("full-sortie");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.MarchReview);
        await Joy(JoyButton.A);
        Require(page==Page.March && session.Memory(0).AsSpan().SequenceEqual(start),"cancel full sortie");
        await Press(Key.Escape);
        await Press(Key.Escape);
        Require(page==Page.Map && selectedCity==11,"back to departure");
        await ClickControl(buttons.Single(b=>b.Text=="出征"));
        var vacantTarget=Pin(City.ReadOpening(Rom,start)[10],0,122,1440);
        await Click((int)vacantTarget.X,(int)vacantTarget.Y);
        Require(page==Page.March && marchTarget==10 && marchRows.Count==0 && marchGold==0 && marchRice==0,
            "new expedition starts empty");
        await ClickControl(buttons[2]);
        await Click(1667,775);
        await Click(1733,995);
        Require(page==Page.MarchReview && expedition is {Unopposed:true,Rice:>0} &&
            GetViewport().GuiGetFocusOwner() is Button {Text:"进驻空城"},"vacant review");
        int stored=expedition!.StoredRice;
        await CaptureForCheck("occupy");
        await Joy(JoyButton.A);
        Require(page==Page.Map && selectedCity==10 && session.Memory(0)[0xf05]==2 &&
            City.ReadOpening(Rom,session.Memory(0))[10] is {Owner:1,Officers:1} dest &&
            dest.Rice==stored,"occupied without battle");
        await Press(Key.F8);
        Require(page==Page.MarchReview && session.Memory(0)[10*32]==7,"undo occupation");
        for(int i=0;i<3;i++) await Press(Key.Escape);
        Require(page==Page.Map && selectedCity==11,"cancel occupation");
        using(var transfer=new TransferOrder(session,Rom,14,[1,2])) transfer.Confirm();
        ShowMap(11);
        await Frame();
        Require(!buttons.Single(b=>b.Text=="出征").Disabled,"single officer map");
        await ClickControl(buttons.Single(b=>b.Text=="出征"));
        Require(page==Page.Target,"single officer roster");
        await Click(967,426);
        await ClickControl(buttons[0]);
        Require(page==Page.March && marchRows.SetEquals([0]),"single commander");
        CheckMarchRows(1);
        await CaptureForCheck("sortie-single");
        await Click(1667,775);
        await Click(1733,995);
        Require(page==Page.MarchReview && expedition is {AllMarch:true,Rice:>0},"one general review");
        await ClickControl(buttons.Single(b=>b.Text=="弃城出征"));
        Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Arrival &&
            session.Memory(0)[11*32]==7 && session.Memory(0)[0xf05]==1,"explicit vacant city");
        await Press(Key.F8);
        Require(page==Page.MarchReview && session.Memory(0)[11*32]==2 && session.Memory(0)[0xf05]==2,
            "rewind vacant city");
        Title(); Start(); Choose(3); Confirm();
        BeginMarch(11);
        await Frame();
        CheckMarchRows(4);
        await CaptureForCheck("sortie-four");
        ShowMap(4);
        RecruitGaoGan();
        BeginMarch(11);
        await Frame();
        CheckMarchRows(5);
        await CaptureForCheck("sortie-five");
        ReinforceJizhou();
        BeginMarch(11);
        await Frame();
        CheckMarchRows(10);
        var full=session.Memory(0);
        var ten=DomesticOrder.Officers(full,4);
        Require(ten.Length==10 && Enumerable.Range(0,10).Select(i=>buttons[2*i].Position.Y).Distinct().Count()==10,
            "all ten rows visible simultaneously");
        await ClickControl(panel.GetNode<Button>("Sort武力"));
        int last=marchSort.Rows(ten,full)[9];
        await Click(455,852);
        Require(marchSort.Column=="武力" && marchRows.SetEquals([last]) && commander==last &&
            buttons[2*last].HasFocus(),"last sorted row follows the original slot");
        await CaptureForCheck("sortie-full-party");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.March);
        await Joy(JoyButton.DpadUp);
        int above=marchSort.Rows(ten,full)[8];
        Require(buttons[2*above].HasFocus(),"navigate between adjacent sorted rows");
        GD.Print("BWH_SORTIE_INPUT_OK");
        Finish();
    }
}
