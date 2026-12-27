using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    bool ShowsPortrait(string name)
    {
        var face=PortraitTexture(name);
        return face!=null && panel.GetChildren().OfType<TextureRect>().Any(t=>
            t.Visible && t.Texture is AtlasTexture actual && actual.Atlas==face.Atlas && actual.Region==face.Region);
    }

    async void CheckPortraits()
    {
        try
        {
            const int count=237;
            if(Portraits.Count!=count || PortraitTexture("武将 255")!=null)
                throw new InvalidDataException("画像与武将编号数量不符。");
            var regions=new System.Collections.Generic.HashSet<(string,Rect2)>();
            Box(0,0,1920,1080,"091826");
            for(byte id=0;id<count;id++)
            {
                string name=OfficerName(id);
                var face=PortraitTexture(name);
                if(face?.Atlas==null || face.Atlas.GetWidth()!=face.Atlas.GetHeight() ||
                    face.Region.Size.X<156 || face.Region.Size.X!=face.Region.Size.Y ||
                    !new Rect2(Vector2.Zero,face.Atlas.GetSize()).Encloses(face.Region) ||
                    !regions.Add((face.Atlas.ResourcePath,face.Region)))
                    throw new InvalidDataException(name+"的画像缺失、重复或取景错误。");
                int x=14+id%20*95,y=10+id/20*88;
                var icon=PortraitFrame(x+13,y,62);
                icon.Texture=face;
                if(icon.MouseFilter!=MouseFilterEnum.Ignore)
                    throw new InvalidDataException(name+"的画像遮挡点击。");
                TextAt(name,x+44-name.Length*9,y+63,18,ivory);
            }
            await CaptureForCheck("officer-portraits");
            await CheckMarshalArt(count);
            GD.Print($"BWH_PORTRAITS_INPUT_OK {count}");
            Finish();
        }
        catch(Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }

    async Task CheckMarshalArt(int count)
    {
        var uniforms=new System.Collections.Generic.List<byte[]>();
        for(byte id=0;id<count;id++)
        {
            using var blue=TacticalMarshals.Paint(id,true,false);
            using var red=TacticalMarshals.Paint(id,false,false);
            red.FlipX();
            var pixels=blue.GetData();
            var opposite=red.GetData();
            if(blue.GetSize()!=new Vector2I(44,38) || blue.GetUsedRect().Size.X<34 ||
                pixels.AsSpan().SequenceEqual(opposite) || uniforms.Any(other=>other.AsSpan().SequenceEqual(pixels)))
                throw new InvalidDataException(OfficerName(id)+"的战术造型缺失或重复。");
            for(int i=3;i<pixels.Length;i+=4)
                if(pixels[i]!=opposite[i]) throw new InvalidDataException(OfficerName(id)+"换边后轮廓改变。");
            uniforms.Add(pixels);
        }
        if(DisplayServer.GetName()=="headless") return;
        Box(0,0,1920,1080,"102230");
        byte[] sample=[222,38,218,51,153,144,109,75];
        for(int i=0;i<sample.Length;i++)
        {
            int x=i%4*480,y=i/4*540;
            var texture=marshals.Get(sample[i],i%4<2,i==0 || i==3);
            panel.AddChild(new TextureRect {Texture=texture,TextureFilter=TextureFilterEnum.Nearest,
                Position=new(x+42,y+54),Size=texture.GetSize()*9,MouseFilter=MouseFilterEnum.Ignore});
            var label=TextAt(OfficerName(sample[i]),x,y+420,54,gold,true);
            label.Size=new(480,80);
            label.HorizontalAlignment=HorizontalAlignment.Center;
        }
        await CaptureForCheck("tactical-marshals");
    }

    async Task CaptureForCheck(string name)
    {
        if(DisplayServer.GetName()=="headless") return;
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using var image=GetViewport().GetTexture().GetImage();
        if(image.SavePng(Path.Combine(BaseDir,"local",name+".png"))!=Error.Ok)
            throw new IOException("截图失败。");
    }

    async void TestDrafts(bool load,bool commerce=false,bool campaign=false,bool defense=false,bool roster=false,bool dispatch=false,
        bool rewards=false,bool facilities=false,bool armory=false,bool civic=false,bool ending=false,bool alliances=false,bool schemes=false,
        bool missions=false,bool arts=false,bool challenge=false,bool personnel=false,bool spoils=false,bool garrison=false,bool village=false,
        bool promotion=false,bool loss=false,bool search=false,bool recruit=false,bool fire=false,bool monthCheck=false,bool roundCheck=false,
        bool displayCheck=false,bool sortie=false,bool clashArts=false,bool handoffCheck=false,bool aftermathCheck=false,
        bool backupCheck=false,bool marchOnly=false,bool finale=false,bool suspendCheck=false,bool dayCheck=false,bool stability=false,
        bool mouseCheck=false)
    {
        try
        {
            var tree=GetTree();
            async Task Frame()
            {
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                if(!monthCheck && !handoffCheck && !aftermathCheck && page==Page.MonthAdvance && !monthPaused && archive==null) FinishMonthForCheck();
                if(!roundCheck && !dayCheck && page==Page.Round) FinishRoundForCheck();
            }
            void Require(bool ok,string name)
            {
                if (!ok) throw new InvalidDataException($"Progress test failed: {name} ({page}, {status.Text})");
            }
            void Pump(InputEvent e)=>GetViewport().PushInput(e,true);
            async Task Click(int x,int y)
            {
                var p=new Vector2(x,y);
                Pump(new InputEventMouseMotion { Position=p,GlobalPosition=p });
                foreach(bool down in new[]{true,false})
                    Pump(new InputEventMouseButton { Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=down });
                await Frame();
            }
            async Task Press(Key key)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventKey { Keycode=key,Pressed=down });
                await Frame();
            }
            async Task Joy(JoyButton button)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventJoypadButton { Device=0,ButtonIndex=button,Pressed=down });
                await Frame();
            }
            Task TapMarch(Button button)
            {
                var p=button.GetGlobalRect().GetCenter();
                return Click((int)p.X,(int)p.Y);
            }
            async Task RoundTrip(Page expected)
            {
                await Frame();
                var draft=CurrentDraft();
                long frame=session!.Frame;
                var ram=session.Memory(0);
                var work=session.Memory();
                await Press(Key.F5);
                Require(page==expected && status.Text.StartsWith("已保存"),"save "+expected);
                await Press(Key.F9);
                Require(page==expected && status.Text.StartsWith("已读取") && CurrentDraft()==draft &&
                    session.Frame==frame && work.AsSpan().SequenceEqual(session.Memory()) &&
                    ram.AsSpan().SequenceEqual(session.Memory(0)),"restore "+expected);
            }

            void FillJizhou()
            {
                // Generate the full city only through native search and transfer orders.
                Title(); Start(); Choose(3); Confirm();
                Require(selectedCity==4,"Yuan Shao capital");
                RecruitGaoGan();
                ReinforceJizhou();
            }
            void RecruitGaoGan()
            {
                using(var find=new DomesticOrder(session!,Rom,Investment.Search,0))
                {
                    Require(find.Explore() is {Candidate.Id:68,Fee:55},"hire Gao Gan");
                    find.FinishSearch(true);
                }
            }
            void ReinforceJizhou()
            {
                foreach(int source in new[]{1,3})
                {
                    ShowMap(source);
                    using var move=new TransferOrder(session!,Rom,4,source==1?[1,2]:[1,2,3]);
                    move.Confirm();
                }
                ShowMap(4);
            }
            await Frame();
            if(loss)
            {
                await CheckLastCity(Frame,Press,Click,Require);
                Finish();
                return;
            }
            if(promotion)
            {
                Start(); Choose(1); Confirm();
                var general=new BattleUnit(10,109,732,13,14);
                var guard=new BattleUnit(0,51,885,20,14);
                var attack=new BattleArmy(2,0,500,750,732,[general]);
                var defenseArmy=new BattleArmy(4,1,650,800,885,[guard]);
                var field=new Battlefield(BattlePhase.DayPromotion,attack,defenseArmy,3,20,13,14,10)
                {
                    UnitEffects=new byte[20],
                    Promotion=new(general,new OfficerGrowth(109,56,61),4,true)
                };
                int confirmed=0,menus=0;
                void Draw(Battlefield model)=>DrawBattle(model,()=>confirmed++,()=>menus++);
                Draw(field);
                await Frame();
                Require(GetViewport().GuiGetFocusOwner() is Button {Text:"继续"},"promotion focus");
                Require(status.Text.Contains("诸葛亮") && status.Text.Contains("4 级"),"promotion level");
                Require(lastPhrase?.Id==Phrase.Promotion,"promotion sound");
                foreach(var wav in phrases.Values)
                {
                    using var player=wav.InstantiatePlayback();
                    player.Start();
                    var samples=player.MixAudio(1,4096);
                    Require(samples.Length==4096 && samples.Any(v=>v.LengthSquared()>.01f) &&
                        samples.Any(v=>Math.Abs(v.X-v.Y)>.01f),"stereo event phrase");
                    player.Stop();
                }
                StopPhrase();
                seekOnLoad=true;
                try { SignalEvent(Phrase.Promotion); }
                finally { seekOnLoad=false; }
                Require(!accent.Playing && lastPhrase==null,"no replay while restoring");
                await CaptureForCheck("battle-promotion");
                await Joy(JoyButton.B);
                Require(menus==1 && confirmed==0,"menu keeps notice");
                await Joy(JoyButton.A);
                await Press(Key.Enter);
                await Click(1620,749);
                Require(confirmed==3,"one confirmation per input");
                Draw(field with {Phase=BattlePhase.Ambush,Promotion=null,Ambush=new(general,guard,100)});
                await Frame();
                Require(status.Text.Contains("损失 100") && GetViewport().GuiGetFocusOwner() is Button {Text:"继续"},"ambush focus");
                await Joy(JoyButton.DpadDown);
                await Joy(JoyButton.A);
                Require(confirmed==3 && menus==2,"ambush menu");
                await Click(1620,749);
                Require(confirmed==4,"ambush confirm");
                GD.Print("BWH_PROMOTION_INPUT_OK");
                Finish();
                return;
            }
            if(village || marchOnly)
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
                return;
            }
            if(garrison)
            {
                Start(); Choose(1); Confirm();
                var officers=Enumerable.Range(0,20).Select(i=>new Officer((byte)i,80,80,80,500,80)).ToArray();
                var model=new Regroup(11,11,0,officers,[],-1,0,[]){Stationing=true};
                int selected=-1,toggled=-1,confirmed=0,back=0;
                void Draw(Regroup state)=>DrawRegroup(state,i=>selected=i,i=>toggled=i,()=>confirmed++,()=>back++);
                Draw(model);
                await Frame();
                Require(GetViewport().GuiGetFocusOwner() is Button {Text:"遣散武将"},"no space");
                await Joy(JoyButton.A);
                Require(selected==0,"choose release");
                var release=model with {Target=Regroup.Disperse};
                Draw(release);
                await Frame();
                await Click(168,306);
                Require(toggled<0 && confirmed==0,"ruler locked");
                await Click(610,936);
                Require(toggled==19,"last officer");
                await Click(1600,846);
                Require(back==1 && confirmed==0,"reselect");
                Draw(release with {Marked=[19],Cursor=19});
                await Frame();
                toggled=-1;
                await Press(Key.Enter);
                Require(toggled==19 && confirmed==0,"officer focus");
                await Click(1610,746);
                Require(confirmed==1,"confirm only once");
                GD.Print("BWH_GARRISON_INPUT_OK");
                Finish();
                return;
            }
            if(spoils)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","win.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                Require(page==Page.Map && selectedCity==4 && ReportShows("攻城告捷","龙牙刀"),"prize on battle report");
                await CaptureForCheck("battle-spoils");
                await Click(350,872);
                Require(archive==null && status.Text.Contains("龙牙刀"),"prize after closing report");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-challenge.bwh"));
                await Frame();
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                await ClickDuelForCheck(Click,"投降");
                Require(Battle.Current.Duel is {Step:DuelStep.Choice,Choice:3},"preview surrender");
                await ClickDuelForCheck(Click,"确认投降");
                Require(Battle.Current.Duel?.Notice==DuelNotice.OfferSurrender,"offer");
                FinishDuelNoticeForCheck();
                Require(Battle.Current.Duel?.Result is {FriendlyLost:true,Exit:DuelExit.Reserve} &&
                    duelStage?.NextNotice==null,"stop for final surrender without another offer confirmation");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit && session!.Memory(0)[0xf5b]==153 &&
                    !Battle.Current.Friendly.Units.Any(u=>u.Officer==153),"reserve");
                GD.Print("BWH_SPOILS_INPUT_OK");
                Finish();
                return;
            }
            if(personnel)
            {
                Start(); Choose(1); Confirm();
                var city=City.ReadOpening(Rom,session!.Memory(0))[11];
                var officer=DomesticOrder.Officers(session.Memory(0),11)[1];
                int clicks=0;
                void Acknowledge()=>clicks++;
                DrawPersonnel(city,officer,10,Acknowledge);
                await Frame();
                Require(GetViewport().GuiGetFocusOwner() is Button {Text:"继续回合"} &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="武力  "+officer.Force),"arrival and stats");
                await CaptureForCheck("new-officer");
                await Click(256,800);
                DrawPersonnel(city,officer,11,Acknowledge);
                await Frame();
                await Press(Key.Enter);
                DrawPersonnel(city,officer,12,Acknowledge);
                await Frame();
                await Joy(JoyButton.A);
                Require(clicks==3,"personnel prompts");
                GD.Print("BWH_PERSONNEL_INPUT_OK");
                Finish();
                return;
            }
            if(displayCheck)
            {
                await Frame();
                await Press(Key.Tab);
                await Click(780,582);
                Require(overlay==Overlay.Sound && musicButton!.HasFocus(),"audio and video");
                await Click(1120,630);
                Require(windowPreset==1 && sizeButton!.HasFocus(),"window preset");
                await Press(Key.F11);
                Require(fullscreen && sizeButton!.Disabled && modeButton!.HasFocus(),"fullscreen transfers focus");
                await Joy(JoyButton.A);
                Require(!fullscreen && !sizeButton!.Disabled && windowPreset==1,"return to window");
                Require(FitWindow(3,new(1366,728))==new Vector2I(1184,666) &&
                    FitWindow(2,new(2560,1400))==new Vector2I(1920,1080),"fit the desktop");
                await CaptureForCheck("display");
                await Press(Key.Escape);
                Require(GetViewport().GuiGetFocusOwner() is Button {Text:"音画设置"},"return to settings");
                GD.Print("BWH_DISPLAY_INPUT_OK");
                Finish();
                return;
            }

            bool timingCheck=Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--timing-check");
            if(dayCheck)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                Battle.Select();
                Battle.PrepareEndDay();
                ShowBattle();
                await Frame();
                Require(session!.Frame==352560 && Battle.Current.Phase==BattlePhase.EndDay,"day anchor");
                var dayStart=timingCheck?SaveSlot.Pack(session):null;
                await Press(Key.Enter);
                for(int i=0;i<14;i++) await Frame();
                await Joy(JoyButton.A);
                long pausedAt=session.Frame;
                Require(roundPaused && page==Page.Round && activeRound is {EndingDay:true,Elapsed:>0} &&
                    dayUnits.Count==7 && pausedAt<353100,"day controls");
                await CaptureForCheck("day-handoff");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    await RoundTrip(Page.Round);
                    Require(roundPaused && session.Frame==pausedAt && GameSave.Inspect(SlotPath).EndingDay,
                        "restore exact day frame");
                }
                await Click(1650,700);
                Require(roundFast && session.Frame==pausedAt,"speed while paused");
                await Click(1650,612);
                for(int i=0;i<24 && page==Page.Round;i++) await Frame();
                string Digest(byte[] data)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                Require(page==Page.Battle && Battle.Current is {Day:2,Phase:BattlePhase.EnemyTactic} &&
                    session.Frame==353100 && Digest(session.Memory())=="265FE610EB2C6540E542EE04B80E05304D747FDB7FDA7004B498F9182031748D" &&
                    Digest(session.Memory(0))=="DD85DB1260E99F420E2583B8340006D430B7E45EFF5B4F9916F27160492040FD",
                    "enemy tactic without extra confirmation");
                if(dayStart!=null)
                {
                    var expected=SaveSlot.Pack(session);
                    foreach(int hz in new[]{30,144})
                    {
                        SaveSlot.Load(session,dayStart);
                        var day=Battle.BeginEndDay();
                        double fraction=0;
                        for(int i=0;i<hz;i++)
                            if(day.Step(TurnBudget(ref fraction,1.0/hz,5400))!=null) break;
                        Require(expected.SequenceEqual(SaveSlot.Pack(session)),$"day result at {hz} Hz");
                    }
                    GD.Print("BWH_DAY_CLOCK_OK");
                }
                var enemyStart=SaveSlot.Pack(session);
                var native=Battle;
                for(int i=0;i<6;i++) native.ContinueEnemyTactic();
                var enemyEnd=SaveSlot.Pack(session);
                SaveSlot.Load(session,enemyStart);
                int entries=history.Count;
                void RunBriefing(int steps)
                {
                    for(int i=0;i<steps;i++)
                    {
                        if(movingFlags.Count>0) AnimateFlags(.1);
                        briefing?._Process(.1);
                    }
                }
                Require(enemyBriefingRunning && enemyNotes.Count==0,"begin enemy messages");
                await Click(1590,842);
                RunBriefing(50);
                Require(session.Frame==353100 && !enemyBriefingRunning,"pause automatic enemy notices");
                await Joy(JoyButton.Y);
                await Press(Key.Tab);
                RunBriefing(50);
                Require(archive!=null && session.Frame==353100,"menu freezes enemy notices");
                await Press(Key.Tab);
                RunBriefing(17);
                Require(enemyNotes.Count==1 && Battle.Current.Phase==BattlePhase.EnemyTacticResult,"one result logged");
                await CaptureForCheck("enemy-briefing");
                var firstResult=SaveSlot.Pack(session);
                await Click(1800,843);
                RunBriefing(50);
                Require(archive!=null && overlay==Overlay.BattleReport && firstResult.AsSpan().SequenceEqual(SaveSlot.Pack(session)),
                    "reading reports never resimulates the battle");
                await Joy(JoyButton.B);
                Require(archive==null && !enemyBriefingRunning,"review leaves the sequence paused");
                await Press(Key.Space);
                RunBriefing(250);
                Require(enemyNotes.Count==3 && !enemyBriefingRunning && history.Count==entries &&
                    enemyEnd.AsSpan().SequenceEqual(SaveSlot.Pack(session)),"three messages match manual progression");
                await Click(1620,1018);
                Require(archive!=null && overlay==Overlay.BattleReport,"read history after control returns");
                await CaptureForCheck("enemy-notes");
                await Press(Key.Escape);
                Require(MustReadTactic(Battle.Current with {EnemyEffect=new(8,false,1)}) &&
                    MustReadTactic(Battle.Current with {FallenByTactic=12}) &&
                    MustReadTactic(Battle.Current with {HealthLoss=1}),"important events stop enemy playback");
                await Press(Key.F8);
                Require(session.Frame==352560 && Battle.Current.Phase==BattlePhase.EndDay && enemyNotes.Count==0,
                    "rewind day clears future notes");
                Title(); Start(); Choose(1); Confirm(); ShowMap(11);
                using var attack=new ExpeditionOrder(session,Rom,4,[1,2],1,10,100);
                attack.Confirm();
                var commander=Battle;
                commander.StartDeployment(); commander.Place(); commander.Place();
                commander.Select(); commander.MarchTo(12,17); commander.FinishMove();
                commander.Select(); commander.PrepareEndDay();
                PresentRound(commander.BeginEndDay(),false);
                for(int i=0;i<600 && page==Page.Round && movingFlags.Count==0;i++) TickDay(.016);
                Require(page==Page.Round && movingFlags.Count>0,"native enemy movement captured");
                var movement=movingFlags.Peek();
                var marker=dayUnits.Single(t=>t.Unit.Slot==movement.Slot);
                Require(!marker.Flag.Friendly,"AI unit");
                var from=marker.Flag.Position;
                var uniform=marker.Flag.Figure;
                long at=session.Frame;
                TickDay(.048);
                Require(marker.Flag.Figure==uniform && marker.Flag.Marching &&
                    marker.Number.Position==marker.Flag.Position+marker.Flag.NumberOffset,"moving officer and number stay together");
                Require(session.Frame==at && from!=marker.Flag.Position &&
                    marker.Flag.Position!=FlagPosition(movement.X,movement.Y),"intermediate position without advancing ROM");
                await CaptureForCheck("enemy-march");
                for(int i=0;i<800 && page==Page.Round;i++) TickDay(.033);
                Require(page==Page.Battle && Battle.Current.Day==2,"control returned after playback");
                GD.Print($"BWH_DAY_INPUT_OK pause {pausedAt} / enemy tactic 353100 / rewind");
                Finish();
                return;
            }
            if(roundCheck)
            {
                foreach(int hz in new[]{30,60,144})
                {
                    double remainder=0;
                    int normal=0,fast=0;
                    for(int i=0;i<hz*10;i++) normal+=CombatBudget(ref remainder,1.0/hz,60.09982652,false,false);
                    remainder=0;
                    for(int i=0;i<hz*10;i++) fast+=CombatBudget(ref remainder,1.0/hz,60.09982652,true,false);
                    Require(normal==600 && fast==2403,"real time independent of display rate");
                }
                LoadProgress(Path.Combine(BaseDir,"local","test","offer-entry.bwh"));
                await Frame();
                Require(Battle.Current.ClashGround==TerrainKind.Fort && Battle.Current.EnemyTurn,
                    "the responder sees the mirrored wall");
                var fort=panel.GetChildren().OfType<ClashGround>().Single();
                Require(fort.OuterGate==830 && fort.InnerGate==332,"mirrored gates");
                void CheckArena(ClashGround ground,int height)
                {
                    var bounds=ground.GetGlobalRect();
                    Require(Math.Abs(bounds.Size.X-1920)<1 && Math.Abs(bounds.Size.Y-height)<1 &&
                        Math.Abs(bounds.Position.Y-108)<1 && buttons.All(b=>b.GetGlobalRect().Position.Y>=bounds.End.Y-1 &&
                        b.GetGlobalRect().End.Y<=1080 && b.GetGlobalRect().End.X<=1920),"full width arena, commands below field");
                }
                CheckArena(fort,810);
                var attackGround=new ClashGround {Terrain=TerrainKind.Fort};
                try { Require(attackGround.OuterGate==498 && attackGround.InnerGate==996,"attacking gates"); }
                finally { attackGround.Free(); }
                await CaptureForCheck("fort-orders");
                await Press(Key.Enter);
                for(int i=0;i<20 && activeRound is {Elapsed:0};i++) await Frame();
                Require(page==Page.Round && activeRound is {Elapsed:>0},"executing orders");
                await Joy(JoyButton.Start);
                long stopped=session!.Frame;
                await Frame();
                Require(archive!=null && session.Frame==stopped,"menu pauses round");
                await Joy(JoyButton.B);
                await Press(Key.F8);
                Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Orders &&
                    session.Frame==518276 && history.Count==0,"rewind to original orders");
                await Press(Key.Enter);
                for(int i=0;i<180 && activeRound is { Elapsed:<176 };i++) TickSkirmish(1.0/60);
                void CheckBattleStrength()
                {
                    var squads=warband!.Snapshot!.Squads;
                    foreach(bool ours in new[]{true,false})
                    {
                        int troops=squads.Where(s=>s.Friendly==ours && s.Corps!=Corps.Officer).Sum(s=>s.Strength);
                        Require(panel.GetNode<Label>(ours?"OurStrength":"EnemyStrength").Text==$"兵力 {troops:N0}",
                            "live strength excludes officers");
                    }
                }
                Require(!roundPaused && warband?.Snapshot?.Squads.Count>1,"visible squads during playback");
                CheckBattleStrength();
                await CaptureForCheck("battle-live-strength");
                await Click(1330,1033);
                Require(page==Page.Round && roundPaused && warband?.Snapshot?.Squads.Count>=2,"pause units");
                CheckArena(panel.GetChildren().OfType<ClashGround>().Single(),876);
                CheckBattleStrength();
                Require(!warband!.Detail!.GetParent<Control>().Visible,"pause without overlay");
                await Click(1144,1033);
                Require(warband.Detail!.GetParent<Control>().Visible,"optional close-up");
                await Click(1144,1033);
                Require(!warband.Detail.GetParent<Control>().Visible,"return to unobstructed battlefield");
                var pose=warband!.Time;
                var figures=new System.Collections.Generic.HashSet<Texture2D>();
                foreach(Corps corps in Enum.GetValues<Corps>())
                {
                    Require(panel.GetChildren().OfType<TextureRect>().Any(t=>t.Texture==Warriors[true,corps] &&
                        !t.FlipH && t.MouseFilter==MouseFilterEnum.Ignore),"readable branch images");
                    foreach(bool side in new[]{true,false})
                    foreach(WarriorSprites.Pose action in Enum.GetValues<WarriorSprites.Pose>())
                    {
                        var image=Warriors[side,corps,action];
                        Require(image.GetWidth()>200 && image.GetHeight()>250 && figures.Add(image),"individual warrior sprites");
                    }
                }
                await Frame();
                Require(warband.Time==pose,"pause movements with the battle");
                await CaptureForCheck("live-round");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    int loop=track!.LoopStart;
                    score.Seek(2f+(float)loop/MusicTrack.Rate);
                    for(int i=0;i<8;i++) await Frame();
                    await RoundTrip(Page.Round);
                    var info=GameSave.Inspect(SlotPath);
                    Require(roundPaused && history.Count==1 && info.InRound,"loaded round");
                    await Frame();
                    Require(info.Music is {Theme:BawangHD.Theme.Clash} saved && saved.Sample>loop+MusicTrack.Rate &&
                        NowPlaying() is {} live && live.Theme==saved.Theme &&
                        Math.Abs(live.Sample-saved.Sample)<MusicTrack.Rate,"resume the actual HD score");
                }
                await Click(1520,1033);
                Require(roundFast,"fast forward");
                await Click(1330,1033);
                for(int i=0;i<500 && page==Page.Round;i++) TickSkirmish(1.0/60);
                Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.DuelOffer && session.Frame==519476 &&
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory()))==
                        "08FDE37576220AEF9DDF742A6452761D061FBB6211ECA43D76BAA679F4798FED" &&
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory(0)))==
                        "21FE4AEB4497199928D164E1C99CDEF4950328348EAB66EC2D99C94168EF1A61","exact offer with no automatic reply");
                LoadProgress(Path.Combine(BaseDir,"local","test","clash-check.bwh"));
                Require(repeatOrders,"continuous orders on by default");
                await Press(Key.V);
                Require(!repeatOrders && session.Frame==8195,"toggle without advancing");
                await Press(Key.Enter);
                FinishRoundForCheck();
                Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Orders && session.Frame==10595,
                    "manual execution stops at first order prompt");
                await Joy(JoyButton.RightShoulder);
                await Press(Key.F8);
                Require(repeatOrders && session.Frame==8195,"enable with controller and rewind");
                await Press(Key.Enter);
                await Click(1520,1033);
                var initialBand=warband;
                AdvanceRound(4800);
                Require(page==Page.Round && activeRound is {Elapsed:0} && session.Frame==10595 &&
                    warband==initialBand && roundFast && history.Count==1,"continue in place, retaining speed and rewind");
                await Click(1330,1033);
                await CaptureForCheck("continuous-orders");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    await RoundTrip(Page.Round);
                    Require(roundPaused && repeatOrders && activeRound!.Start.Clash!.MidFight,
                        "save and resume a later automatic segment paused");
                }
                await Click(970,1033);
                Require(roundPaused && !repeatOrders,"turn off continuation without unpausing");
                await Press(Key.V);
                Require(roundPaused && repeatOrders,"enable from the paused playback bar");
                await Joy(JoyButton.RightShoulder);
                Require(roundPaused && !repeatOrders,"disable with the controller during playback");
                await Click(1330,1033);
                FinishRoundForCheck();
                Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Orders && session.Frame==12995,
                    "live opt-out returns to the next native prompt");
                await Click(1810,950);
                LoadProgress(Path.Combine(BaseDir,"local","test","clash-check.bwh"));
                await Press(Key.Enter);
                FinishRoundForCheck();
                Require(page==Page.Battle && Battle.Current.Duel is {Step:DuelStep.Opening,FriendlyHealth:37,EnemyHealth:92} &&
                    session.Frame==18995 && history.Count==1,"one confirmation through five segments, stop at duel");
                await Press(Key.F8);
                Require(session.Frame==8195 && Battle.Current.Phase==BattlePhase.Orders && history.Count==0,
                    "rewind the entire continuous order");
                foreach(int input in new[]{0,1,2})
                {
                    LoadProgress(Path.Combine(BaseDir,"local","test","clash-check.bwh"));
                    await Press(Key.Enter);
                    if(input==0)
                    {
                        await Click(1330,1033);
                        await Click(1520,1033);
                        Require(roundPaused && roundFast,"paused before changing orders");
                        await Click(1750,1033);
                    }
                    else if(input==1) await Press(Key.Space);
                    else await Joy(JoyButton.Y);
                    Require(activeRound is {OrdersRequested:true} && !roundFast && !roundPaused &&
                        changeOrders!.Disabled,"queue one order request at original speed");
                    for(int i=0;i<100 && page==Page.Round;i++) TickSkirmish(1.0/60);
                    Require(page==Page.Battle && Battle.Current is {Phase:BattlePhase.Orders,Clash.MidFight:true}
                        && session.Frame==8276,"return control at the first native prompt");
                }
                async Task Issue(int group,int directive)
                {
                    var point=panel.GetNode<Button>(OrderButtonName(group,directive)).GetGlobalRect().GetCenter();
                    await Click((int)point.X,(int)point.Y);
                }
                await Issue(0,1);
                Require(Battle.Current.Clash!.Orders[0]==TroopOrder.FallBack,"change general order after interruption");
                await CaptureForCheck("reissue-orders");
                long beforeRepeat=session.Frame;
                await Issue(0,1);
                Require(session.Frame==beforeRepeat,"repeat click leaves the chosen order alone");
                await Issue(1,0);
                Require(Battle.Current.Clash!.Row==1,"selecting an existing order also sets the input row");
                await Press(Key.F8);
                await Issue(-1,2);
                Require(Battle.Current.Phase==BattlePhase.Orders && Battle.Current.Clash!.Orders.All(x=>x==TroopOrder.Hold),
                    "batch hold without execution");
                await Press(Key.F8);
                Require(Battle.Current.Clash!.Orders.SequenceEqual(new[]{TroopOrder.FallBack,TroopOrder.Advance,TroopOrder.Advance,TroopOrder.Advance}),
                    "one rewind restores four orders");
                await Joy(JoyButton.X);
                Require(Battle.Current.Clash!.Orders.All(x=>x==TroopOrder.FallBack),"controller copies current directive");
                await Press(Key.F8);
                await Press(Key.F);
                Require(Battle.Current.Clash!.Orders.All(x=>x==TroopOrder.FallBack),"keyboard copies current directive");
                // In-memory display samples cover retreat in both directions, including pauses between cells.
                var probe=new Warband();
                try
                {
                    Skirmish Pair(int a,int b,int y)=>new(0,new TroopOrder[4],
                        [new(true,Corps.Cavalry,a,y,99){Slot=1},new(false,Corps.Infantry,b,y,97){Slot=12}],90,87);
                    probe.Publish(Pair(4,10,4));
                    probe.Publish(Pair(3,11,4));
                    for(int t=0;t<30;t++)
                    {
                        probe.Animate(1f/60,false);
                        Require(probe.Facing(1)==-1 && probe.Facing(12)==1,"face along retreat and stay turned");
                    }
                    probe.Publish(Pair(3,11,5));
                    probe.Animate(.08f,false);
                    Require(probe.Facing(1)==-1 && probe.Facing(12)==1,"retain facing across vertical step");
                    probe.Publish(Pair(6,9,5),true);
                    Require(probe.Facing(1)==1 && probe.Facing(12)==-1,"reverse with new horizontal motion");
                }
                finally { probe.Free(); }
                LoadProgress(Path.Combine(BaseDir,"local","test","clash-check.bwh"));
                await Press(Key.Enter);
                bool arrow=false,melee=false,damage=false;
                int delay=-1;
                string capture="";
                for(int t=0;t<5600 && page==Page.Round;t++)
                {
                    TickSkirmish(1.0/60);
                    if(warband is not {} view) continue;
                    if(view.LatestStrike is {} strike && (strike.Arrow?!arrow:!melee))
                    {
                        if(strike.Arrow) arrow=true; else melee=true;
                        Require(view.Detail!.Visible,"live attack shown in close-up");
                        delay=strike.Arrow?18:15;
                        capture=strike.Arrow?"volley":"blade";
                    }
                    if(delay==0 || !damage && view.TakingDamage)
                    {
                        roundPaused=true;
                        if(delay==0) await CaptureForCheck(capture);
                        if(view.TakingDamage && !damage)
                        {
                            await CaptureForCheck("wound");
                            damage=true;
                        }
                        roundPaused=false;
                    }
                    if(delay>=0) delay--;
                    if(arrow && melee && damage && delay<0) break;
                }
                Require(arrow && melee && damage,$"replayed both kinds of attack and loss (arrow {arrow}, melee {melee}, damage {damage})");
                GD.Print($"BWH_ACTIONS arrow {arrow}, melee {melee}, damage {damage}");
                GD.Print("BWH_ROUND_INPUT_OK 60.10 Hz / 4x fast forward / continuous orders to 18995 / mouse, space, Y at 8276");
                Finish();
                return;
            }
            if(stability)
            {
                Start(); Confirm();
                await Frame();
                Require(panel.GetChildren().OfType<TextureRect>().Any(t=>t.Texture?.ResourcePath=="res://art/terrain.png" &&
                    t.Size==new Vector2(1440,810)),"world map terrain behind cities");
                await CaptureForCheck("city-dashboard");
                long entry=session!.Frame;
                await Click(1580,770);
                await Click(1220,180);
                Require(page==Page.Order && investment==Investment.Industry && session.Frame==entry,"industry draft from council");
                await CaptureForCheck("city-industry");
                await Joy(JoyButton.B);
                Require(page==Page.Map && session.Frame==entry,"cancel without issuing order");
                await Frame();
                var game=session!;
                long start=game.Frame;
                var ram=game.Memory(0);
                int count=tree.GetNodeCount();
                var mapFocus=GetViewport().GuiGetFocusOwner();
                void Tilt(JoyAxis axis,float v)=>Pump(new InputEventJoypadMotion {Device=7,Axis=axis,AxisValue=v});
                void Focus(string title)=>Require(GetViewport().GuiGetFocusOwner() is Button b && b.Text==title,
                    "focus "+title+" actual "+(GetViewport().GuiGetFocusOwner() as Button)?.Text);
                await Press(Key.Tab);
                Tilt(JoyAxis.LeftY,.45f);
                Focus("继续游戏");
                Tilt(JoyAxis.LeftY,.78f);
                Tilt(JoyAxis.LeftX,.81f);
                for(int i=0;i<80;i++) Tilt(JoyAxis.LeftY,.69f+.002f*i);
                Focus("游戏进度");
                Tilt(JoyAxis.LeftY,.1f);
                Tilt(JoyAxis.LeftX,.1f);
                Tilt(JoyAxis.LeftY,.97f);
                Focus("音画设置");
                CloseArchive();
                ControllerChanged(7,false);
                Require(archive!=null && !sticks.ContainsKey(7),"stick disconnect");
                ControllerChanged(7,true);
                Require(archive!=null && controllerNotice!.Text.Contains("已连接"),"pad reconnect");
                CloseArchive();
                for(int i=0;i<100;i++)
                {
                    OpenMenu();
                    Focus("继续游戏");
                    SoundOptions();
                    Require(musicButton!.HasFocus(),"volume focus");
                    OpenMenu();
                    Focus("音画设置");
                    ShowHelp();
                    OpenMenu();
                    Focus("操作说明");
                    CloseArchive();
                    await Frame();
                    Require(GetViewport().GuiGetFocusOwner()==mapFocus && archive==null && tree.GetNodeCount()==count,
                        $"menu cycle {i} (nodes {count} / {tree.GetNodeCount()})");
                }
                Require(score.Playing && session==game && game.Frame==start && ram.SequenceEqual(game.Memory(0)),
                    "menu stress must not issue orders");
                GD.Print($"BWH_STABILITY_INPUT_OK 100 cycles / {count} nodes / {start} / physical={Input.GetConnectedJoypads().Count}");
                Finish();
                return;
            }
            if(suspendCheck)
            {
                archiveTestDirectory=Path.Combine(BaseDir,"local","test","exit-"+Guid.NewGuid().ToString("N"));
                Start(); Confirm();
                Orders(Investment.Industry);
                Quote(1);
                await Frame();
                var draft=CurrentDraft();
                long at=session!.Frame;
                var ram=session.Memory(0);
                Require(page==Page.Review && draft!=null && !tree.AutoAcceptQuit,"review before close");
                void CloseWindow()=>GetWindow().EmitSignal(Window.SignalName.CloseRequested);
                CloseWindow();
                var focus=GetViewport().GuiGetFocusOwner();
                Require(overlay==Overlay.Exit && focus is Button {Text:"继续游戏"},"safe default");
                CloseWindow();
                await Press(Key.F5);
                Require(focus==GetViewport().GuiGetFocusOwner() && !System.IO.File.Exists(SlotPath),"ignore repeat close and quicksave");
                await CaptureForCheck("exit-game");
                await Joy(JoyButton.B);
                Require(archive==null && CurrentDraft()==draft && at==session.Frame,"return to draft");
                Directory.CreateDirectory(archiveTestDirectory);
                string directory=archiveTestDirectory;
                archiveTestDirectory=Path.Combine(directory,"blocked");
                System.IO.File.WriteAllText(archiveTestDirectory,"not a directory");
                CloseWindow();
                await Click(900,641);
                Require(!finishing && overlay==Overlay.Menu && archive!=null && session.Frame==at,"failed write keeps session paused");
                archiveTestDirectory=directory;
                await Click(1140,790);
                Require(overlay==Overlay.Exit && TrySuspend() && System.IO.File.Exists(SuspendPath) && !System.IO.File.Exists(SlotPath) &&
                    GameSave.Inspect(MarchPath).Summary?.Kind==SaveKind.Month &&
                    !System.IO.File.Exists(MarchPath+".bak"),"suspend independent of monthly and manual slots");
                Title();
                OpenMenu();
                await Frame();
                await CaptureForCheck("resume-game");
                await Click(910,795);
                Require(page==Page.Review && archive==null && CurrentDraft()==draft && session!.Frame==at &&
                    session.Memory(0).SequenceEqual(ram),"continue pending decision from title");
                GD.Print("BWH_SUSPEND_INPUT_OK close / cancel / write failure / resume draft");
                Finish();
                return;
            }
            if(backupCheck)
            {
                archiveTestDirectory=Path.Combine(BaseDir,"local","test","archive-"+Guid.NewGuid().ToString("N"));
                Start(); Confirm();
                await Frame();
                SelectSlot(0);
                string path=FileFor(0);
                // One normal map followed by a different selection. Never touch the player's slots.
                SaveTo(0);
                var before=System.IO.File.ReadAllBytes(path);
                ShowMap(4);
                SaveTo(0);
                var latest=System.IO.File.ReadAllBytes(path);
                Require(!before.SequenceEqual(latest) && before.SequenceEqual(System.IO.File.ReadAllBytes(path+".bak")),
                    "backup rotation");
                System.IO.File.WriteAllBytes(FileFor(1)+".interrupted.tmp",before[..100]);
                System.IO.File.WriteAllBytes(FileFor(2)+".bak",before[..100]);
                Require(!System.IO.File.Exists(SlotPath) && !System.IO.File.Exists(MarchPath+".bak") &&
                    GameSave.Inspect(MarchPath).Summary is {Year:189,Month:1,Kind:SaveKind.Month},"selection must not auto-save");
                await Press(Key.F9);
                Require(selectedCity==4 && status.Text.Contains("快捷档为空"),"empty quick slot never reads a manual save");
                OpenArchive();
                await CaptureForCheck("five-slots");
                await Click(1250,831);
                Require(overlay==Overlay.Backups && buttons[0].HasFocus() && buttons[1].Disabled && buttons[2].Disabled,
                    "only complete backup available");
                await Joy(JoyButton.B);
                Require(overlay==Overlay.Archive,"back to slot list");
                await Click(1250,831);
                await Press(Key.F5);
                Require(overlay==Overlay.Backups && latest.SequenceEqual(System.IO.File.ReadAllBytes(path)),
                    "read only backup list");
                await CaptureForCheck("previous-slots");
                await Press(Key.Enter);
                Require(archive==null && page==Page.Map && selectedCity==2 && status.Text.StartsWith("已从备份恢复") &&
                    latest.SequenceEqual(System.IO.File.ReadAllBytes(path)) &&
                    before.SequenceEqual(System.IO.File.ReadAllBytes(path+".bak")),"read previous without overwriting current");
                string second=FileFor(1);
                System.IO.File.WriteAllBytes(second,latest);
                System.IO.File.WriteAllBytes(second+".bak",before);
                long restoredAt=session!.Frame;
                OpenArchive(); // Lock after drawing to exercise the read button's failure path.
                using(var locked=System.IO.File.Open(second,FileMode.Open,System.IO.FileAccess.ReadWrite,FileShare.None))
                {
                    var blocked=DescribeSlot(second);
                    Require(!blocked.Available && blocked.Name=="主档被占用" &&
                        DescribeSlot(second,backupOnly:true).Available,"locked primary requires explicit recovery");
                    await Click(1500,367);
                    Require(archive==null && status.Text.Contains("占用") && session.Frame==restoredAt && slot==0,"failed read");
                    OpenArchive();
                    await Click(1300,367);
                    Require(archive==null && status.Text.StartsWith("保存失败") && session.Frame==restoredAt && slot==0,"failed save");
                    LoadProgress(second,true);
                    Require(status.Text=="已从备份恢复" && selectedCity==2 && slot==0,"explicit backup");
                }
                await Press(Key.F5);
                Require(status.Text=="已保存至快捷档" && System.IO.File.ReadAllBytes(second).SequenceEqual(latest) &&
                    GameSave.Inspect(path).Context.City==4 && GameSave.Inspect(SlotPath).Context.City==2 &&
                    GameSave.Inspect(SlotPath).Summary?.Kind==SaveKind.Quick,"F5 independent of all manual slots");
                System.IO.File.WriteAllBytes(second,latest[..100]);
                Require(DescribeSlot(second).Detail.Contains("从备份恢复"),"broken primary");
                OpenArchive();
                await Click(1500,367);
                Require(slot==1 && status.Text=="已从备份恢复" && selectedCity==2,"read selects manual row on success");
                ShowMap(4);
                await Press(Key.F5);
                Require(GameSave.Inspect(SlotPath).Context.City==4 && GameSave.Inspect(SlotPath+".bak").Context.City==2 &&
                    !DescribeSlot(second).Name.Contains("快捷") && GameSave.InspectSlot(second).Backup,"F5 remains independent");
                OpenArchive();
                await Click(1500,707);
                Require(archive==null && selectedCity==2 && status.Text=="已读取自动存档" &&
                    !System.IO.File.Exists(MarchPath+".bak"),"automatic slot load does not rewrite it");
                await Press(Key.F9);
                Require(selectedCity==4 && status.Text=="已读取快捷档","F9 still loads the quick slot");
                GD.Print("BWH_BACKUPS_INPUT_OK rotation / interruption / damage / lock / F5 / previous map");
                Finish();
                return;
            }
            if(aftermathCheck)
            {
                // The native sequence in DefenseReplay ends at the second arrival, before deployment.
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-held.bwh"));
                await Frame();
                Require(page==Page.DefenseReport && session!.Frame==450180,"held city");
                await Press(Key.Enter);
                Require(page==Page.MonthAdvance && recordOrder?.PriorScene==PlayScene.DefenseReport,
                    "defense handed off");
                await Joy(JoyButton.A);
                long stopped=session!.Frame;
                await Frame();
                Require(monthPaused && session.Frame==stopped && stopped is >450420 and <450780,"pause defense");
                Require(recordOrder!.Recap is {From:4,City:2,Report:{FriendlyLoss:1714,EnemyLoss:1847}} &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("守城成功")) &&
                    !panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("预计入库")),"report instead of temporary stocks");
                await CaptureForCheck("after-defense");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    await RoundTrip(Page.MonthAdvance);
                    Require(monthPaused && recordOrder?.PriorScene==PlayScene.DefenseReport &&
                        GameSave.Inspect(SlotPath).HandoffFrom==PlayScene.DefenseReport,"resume paused defense");
                }
                await Click(490,800);
                Require(monthFast && monthPaused,"defense speed");
                await Click(221,803);
                FinishMonthForCheck();
                Require(page==Page.Battle && session.Frame==450780 &&
                    Battle.Current is {Phase:BattlePhase.Arrival,Defending:true,Friendly.Troops:176,Enemy.Troops:2000},
                    "stop before second siege");
                await Press(Key.F8);
                Require(page==Page.DefenseReport && session.Frame==450180,"undo to report");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-wait60.bwh"));
                await Frame();
                await Click(215,863);
                FinishMonthForCheck();
                Require(page==Page.CityReport && CityReport.Read(session)==new CityReport(2,1,null),
                    "stop at unrest");
                await Press(Key.Enter);
                FinishMonthForCheck();
                Require(page==Page.Map && Calendar.Read(session.Memory(0))==new Calendar(194,6,0,3) &&
                    City.ReadOpening(Rom,session.Memory(0))[2] is {Population:16700,Gold:1038,Rice:829},
                    "merged incident and June orders");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-elected.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                FinishMonthForCheck();
                Require(page==Page.Map && selectedCity==14 && Opening.Roster(session.Memory(0))[1].Name=="于禁",
                    "successor handoff");
                GD.Print($"BWH_AFTERMATH_INPUT_OK pause={stopped} arrival=450780 incident=June successor=5");
                Finish();
                return;
            }
            if(handoffCheck)
            {
                Start(); Confirm();
                foreach(var (work,row) in new[]{(Investment.Land,0),(Investment.Industry,1),(Investment.Population,2)})
                {
                    Orders(work);
                    Quote(row);
                    Require(page==Page.Review,"domestic quote");
                    ExecuteOrder();
                    if(row!=2) Require(page==Page.Order && pending==null && investment==work,"ready for another commission");
                }
                Require(page==Page.MonthAdvance && recordOrder is {AfterCommand:true,Advancing:true} &&
                    history.Count==3,"handoff after final order");
                long handoffFrame=session!.Frame;
                AdvanceMonth(57);
                await Joy(JoyButton.A);
                long paused=session.Frame;
                await Frame();
                Require(monthPaused && session.Frame==paused && paused==handoffFrame+57,"handoff pause");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    await RoundTrip(Page.MonthAdvance);
                    Require(monthPaused && history.Count==1 && recordOrder!.AfterCommand,"restored handoff");
                }
                await Click(490,800);
                Require(monthFast && monthPaused,"change speed while paused");
                await Click(221,803);
                for(int i=0;i<100 && page==Page.MonthAdvance;i++) await Frame();
                Require(page==Page.Map && Calendar.Read(session.Memory(0))==new Calendar(189,2,0,3),
                    "month after final order");
                // Reference captured from three synchronous DomesticOrder confirmations.
                Require(session.Frame==7520 &&
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory()))==
                        "C62DC242F79C04AA2F94907075B3650D0EE6F0966C365BBDEAB852B19C261A38" &&
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory(0)))==
                        "A654DAC1F7E98D14F031D520D73324DC5340A88B2508AF2E1AED3EDADEF6CA98",
                    "final order must preserve native timing and resources");
                GD.Print($"BWH_HANDOFF_INPUT_OK pause={paused-handoffFrame} finish={session.Frame}");
                Finish();
                return;
            }
            if(monthCheck)
            {
                foreach(int hz in new[]{30,60,144})
                foreach(int rate in new[]{1440,5760,300,5400})
                {
                    double remainder=0;
                    int total=0;
                    for(int i=0;i<hz;i++) total+=TurnBudget(ref remainder,1.0/hz,rate);
                    Require(total==rate && TurnBudget(ref remainder,2,rate)==rate/20 &&
                        TurnBudget(ref remainder,0,rate)==0,$"turn clock {rate} at {hz} Hz");
                }
                Start(); Confirm(); await Frame();
                await Press(Key.E);
                Require(page==Page.Record,"month review");
                var monthStart=timingCheck?Checkpoint():null;
                long ready=session!.Frame;
                await Click(1660,897);
                await Frame();
                Require(page==Page.MonthAdvance && session.Frame>ready && history.Count==1,"month running");
                await Joy(JoyButton.A);
                long paused=session.Frame;
                await Frame();
                Require(monthPaused && session.Frame==paused,"manual pause");
                ShowMonthNews([new RealmNotice(173,218),new RealmNotice(130,null),
                    new WarBulletin(4,11,131,false),new WarBulletin(12,14,173,true)]);
                await Frame();
                Require(monthNews[0].Visible && monthNews[0].Text.Contains("继位") &&
                    monthNews[1].Text.Contains("覆灭") && monthNews[2].Text.Contains("守住兖州") &&
                    monthNews[3].Text.Contains("攻下豫州") && latestBattle?.City==14 && !monthNews[4].Visible &&
                    !monthHint.Visible && session.Frame==paused,"automatic foreign reports");
                await CaptureForCheck("month-news");
                UpdateMonth();
                Require(monthHint.Visible && !monthNews[0].Visible,"restore guidance");
                await Click(490,800);
                Require(monthFast && session.Frame==paused,"set speed while paused");
                await Press(Key.F8);
                Require(page==Page.Record && history.Count==0 && session.Frame==ready,"rewind during month");
                await Press(Key.Enter);
                await Click(490,800);
                await Frame();
                Require(page==Page.MonthAdvance && monthFast,"accelerate");
                await Joy(JoyButton.Start);
                long menu=session.Frame;
                await Frame();
                Require(archive!=null && session.Frame==menu,"menu pauses month");
                await Joy(JoyButton.B);
                ControllerChanged(1,false);
                Require(archive==null,"unrelated controller ignored");
                ControllerChanged(0,false);
                long disconnected=session.Frame;
                await Frame();
                Require(archive!=null && controllerNotice!=null && session.Frame==disconnected,"disconnect pauses month");
                ControllerChanged(0,true);
                await Frame();
                Require(controllerNotice!.Text.Contains("已连接") && session.Frame==disconnected,"no automatic resume");
                await Press(Key.Escape);
                Require(archive==null,"resume with keyboard");
                ControllerChanged(0,false);
                Require(archive==null,"keyboard input supersedes gamepad");
                GD.Print($"BWH_CONTROLLER_EVENTS_OK physical={Input.GetConnectedJoypads().Count}");
                for(int i=0;i<18 && recordOrder!.CompletedOrders==0;i++) await Frame();
                await Click(221,803);
                Require(monthPaused && recordOrder!.CompletedOrders==1,"stop after one order");
                await CaptureForCheck("month-advance");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
                {
                    await RoundTrip(Page.MonthAdvance);
                    Require(monthPaused && history.Count==1,"load stays paused");
                    await Click(490,800);
                }
                await Click(221,803);
                for(int i=0;i<100 && page==Page.MonthAdvance;i++) await Frame();
                Require(page==Page.Map && session.Frame==6920 &&
                    Calendar.Read(session.Memory(0))==new Calendar(189,2,0,3),"stop at next decision");
                Require(GameSave.Inspect(MarchPath).Summary is {Kind:SaveKind.Month,Year:189,Month:2} &&
                    GameSave.Inspect(MarchPath+".bak").Summary?.Month==1,"one automatic save at new month");
                if(monthStart!=null)
                {
                    var expected=SaveSlot.Pack(session);
                    foreach(int hz in new[]{30,144})
                    foreach(int rate in new[]{1440,5760})
                    {
                        using var order=(RecordOrder)GameSave.Load(session,Rom,monthStart).Order!;
                        order.BeginMonth();
                        double fraction=0;
                        for(int i=0;i<5*hz;i++)
                            if(order.StepMonth(TurnBudget(ref fraction,1.0/hz,rate))) break;
                        Require(expected.SequenceEqual(SaveSlot.Pack(session)),$"month result at {hz} Hz");
                    }
                    GD.Print("BWH_MONTH_CLOCK_OK");
                }
                GD.Print("BWH_MONTH_INPUT_OK");
                Finish();
                return;
            }
            if(clashArts)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","jizhou-orders.bwh"));
                await Frame();
                Require(Battle.Current.Clash is {MidFight:true,Points:10,EffectActive:false},"mid-fight orders");
                await Joy(JoyButton.DpadLeft);
                Require(Battle.Current.Clash!.Orders[0]==TroopOrder.Tactics,"fifth officer order");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.ClashTactics && buttons.Any(b=>b.Disabled && b.Text.StartsWith("爆炎")),
                    "cannot spend twelve points");
                await Joy(JoyButton.DpadRight);
                Require(Battle.Current.Clash!.Art==1,"challenge");
                var crossbows=buttons.Single(b=>b.Text.StartsWith("强弩")).GetGlobalRect();
                Require(crossbows.Position.Y>=918 && crossbows.End.Y<=1080,"tactics remain in the command strip");
                var target=crossbows.GetCenter();
                await Click((int)target.X,(int)target.Y);
                Require(Battle.Current.Clash!.Art==2,"select crossbows");
                await CaptureForCheck("clash-arts");
                await Click(1662,958);
                Require(Battle.Current is {Phase:BattlePhase.ClashResult,Clash:{Art:2,Points:3}},"paid seven");
                await CaptureForCheck("clash-effect");
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.Orders,Clash.Points:3},"return to orders");
                await Press(Key.F8);
                await Press(Key.F8);
                Require(Battle.Current is {Phase:BattlePhase.ClashTactics,Clash.Points:10},"undo to choice");
                long choiceFrame=session!.Frame;
                foreach(bool down in new[]{true,false})
                    Pump(new InputEventMouseButton {ButtonIndex=MouseButton.Right,Pressed=down});
                await Frame();
                Require(archive!=null && overlay==Overlay.Menu && session.Frame==choiceFrame &&
                    Battle.Current.Phase==BattlePhase.ClashTactics,"right click cannot decline tactics");
                await Joy(JoyButton.B);
                Require(archive==null && Battle.Current.Phase==BattlePhase.ClashTactics && session.Frame==choiceFrame,"same tactic after pause");
                await Click(1650,1030);
                Require(Battle.Current is {Phase:BattlePhase.Orders,Clash.Points:10},"explicit pass resumes at no cost");
                await Press(Key.F8);
                Require(Battle.Current.Phase==BattlePhase.ClashTactics,"pass is one reversible action");
                await Joy(JoyButton.B);
                Require(Battle.Current is {Phase:BattlePhase.Orders,Clash.Points:10},"gamepad can still decline");
                GD.Print("BWH_CLASHARTS_INPUT_OK");
                Finish();
                return;
            }
            if(fire)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                // Baseline: the 1.1 mouse path issued these ordinary native prompts twice.
                var controller=Battle;
                void FireByHand()
                {
                    controller.CommandAt(25,10);
                    controller.OpenTactics();
                    controller.PickTactic(5);
                    controller.AimTactic();
                    controller.PointAt(29,16);
                    controller.TargetTactic();
                    controller.ResolveTactic();
                }
                FireByHand();
                var work=session!.Memory();
                var persistent=session.Memory(0);
                controller.DismissTactic();
                FireByHand();
                var finalWork=session.Memory();
                var finalPersistent=session.Memory(0);
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                await Click(1154,578);
                var beforeEnemy=SaveSlot.Pack(session!);
                await Click(1330,798);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:1,Mobility:16} &&
                    beforeEnemy.AsSpan().SequenceEqual(SaveSlot.Pack(session)) && status.Text.Contains("相邻"),
                    "distant enemy cannot switch to tactics or move the actor");
                await Click(1753,752);
                var plan=buttons.Single(b=>b.Text.StartsWith("火箭")).GetGlobalRect().GetCenter();
                await Click((int)plan.X,(int)plan.Y);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:10,Mobility:16,Tactic.Id:5} &&
                    session.Frame==353280 && CanUnlockTactic,"no payment on target preview");
                await Click(1618,752);
                Require(session.Frame==353760 && work.AsSpan().SequenceEqual(session.Memory()) &&
                    persistent.AsSpan().SequenceEqual(session.Memory(0)),"target-first tactic matches manual result");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                int clicks=0;
                async Task Hit(int x,int y)
                {
                    await Click(x,y);
                    clicks++;
                }
                await Hit(1154,578);
                await Hit(1753,752);
                Require(buttons.Any(b=>b.Text.StartsWith("火箭→主将")),"visible commander shortcut");
                var menuFrame=session.Frame;
                var menuWork=session.Memory();
                Require(status.Text.StartsWith("火计　") && status.Text.Contains("可选 2 队"),"selected tactic and legal targets");
                foreach(string label in new[]{"伪击转杀→20号","奇门遁甲→主将","敌军合计损兵 10000–20000","橙框内 20 队余 10000–20000 兵"})
                {
                    int width=label.Contains('→')?122:325;
                    int size=TacticFontSize(label,width,26);
                    Require(body.GetStringSize(label,HorizontalAlignment.Left,-1,size).X<=width,"tactic line fits "+label);
                }
                await CaptureForCheck("tactic-menu");
                async Task HoverChoice(int x,int y)
                {
                    Pump(new InputEventMouseMotion {Position=new(x,y),GlobalPosition=new(x,y)});
                    await Frame();
                }
                await HoverChoice(1790,472);
                Require(status.Text.StartsWith("火箭　") && status.Text.Contains("颜良") && status.Text.Contains("消耗 8") &&
                    Battle.Current.Tactic!.Id==0 && session.Frame==menuFrame,"hover describes only the pointed tactic");
                await CaptureForCheck("tactic-hover");
                await HoverChoice(1582,537);
                Require(status.Text.StartsWith("伪击转杀　") && status.Text.Contains("没有合适目标"),
                    "no available defenders in forts");
                await HoverChoice(1450,620);
                Require(status.Text.StartsWith("火计　") && session.Frame==menuFrame && menuWork.AsSpan().SequenceEqual(session.Memory()),
                    "leaving the menu restores the selected tactic without input");
                await Hit(1790,472);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:10,Mobility:16,Tactic.Id:5} &&
                    session.Frame==353280,"one click shows only eligible commander");
                await Hit(1618,752);
                Require(clicks==4 && Battle.Current is {Phase:BattlePhase.TacticResult,Mobility:8,Tactic.Failed:true} &&
                    session.Frame==353760 && work.AsSpan().SequenceEqual(session.Memory()) &&
                    persistent.AsSpan().SequenceEqual(session.Memory(0)),"first shot matches manual inputs");
                Require(buttons.Any(b=>b.Text.StartsWith("再用火箭")),"repeat option");
                await CaptureForCheck("tactic-repeat");
                await Hit(1650,647);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:10,Mobility:8,Tactic.Id:5} &&
                    CanUnlockTactic && session.Frame==354870,"repeat preview only");
                await Hit(1618,752);
                Require(clicks==6 && Battle.Current is {Phase:BattlePhase.TacticResult,Mobility:0,Tactic.Id:5} &&
                    session.Frame==355350 && finalWork.AsSpan().SequenceEqual(session.Memory()) &&
                    finalPersistent.AsSpan().SequenceEqual(session.Memory(0)),"second shot matches manual inputs");
                Require(!buttons.Any(b=>b.Text.StartsWith("再用") || b.Text=="另选计策"),"no follow-up without mobility");
                await Press(Key.F8);
                await Joy(JoyButton.B);
                Require(Battle.Current is {Phase:BattlePhase.TacticResult,Mobility:8} && session.Frame==353760 &&
                    work.AsSpan().SequenceEqual(session.Memory()),"cancel repeat to original result");
                await Joy(JoyButton.LeftShoulder);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,Mobility:8},"gamepad preview");
                await Press(Key.Escape);
                await Click(1640,844);
                Require(Battle.Current is {Phase:BattlePhase.Tactics,ActiveSlot:1,Mobility:8},"new tactic for same officer");
                await Click(1790,472);
                await Joy(JoyButton.B);
                Require(Battle.Current is {Phase:BattlePhase.Tactics,ActiveSlot:1,Mobility:8},"cancel direct lock to menu");
                GD.Print("BWH_FIRE_CLICKS_OK 4 + 2 / 353760 / 355350");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                clicks=0;
                await Hit(1154,578);
                await Hit(1753,752);
                var from=Battle.Current;
                var caster=from.Friendly.Units.Single(u=>u.Slot==from.ActiveSlot);
                var victims=from.Enemy.Units.Where(u=>TacticState.Eligible(0,caster,u,terrainInk!.Land,from.Enemy.Units)).ToArray();
                Require(victims.Length==2 && from.Tactic?.Id==0,"two fire targets");
                Task HitEnemy(BattleUnit victim)=>Hit(ChartX+victim.X*44+22,ChartY+BattleTerrain.Row(victim.Y)*44+22);
                await HitEnemy(victims[0]);
                Require(Battle.Current.Phase==BattlePhase.TacticReady && Battle.Current.EnemySlot==victims[0].Slot,"menu map lock");
                await Hit(1618,752);
                Require(Battle.Current is {Phase:BattlePhase.TacticResult,Mobility:10},"first fire attack");
                await CaptureForCheck("tactic-retarget");
                await HitEnemy(victims[1]);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,Mobility:10,Tactic.Id:0} &&
                    Battle.Current.EnemySlot==victims[1].Slot,"preview alternate target");
                await Hit(1618,752);
                Require(clicks==6 && Battle.Current is {Phase:BattlePhase.TacticResult,Mobility:4} &&
                    !buttons.Any(b=>b.Text.StartsWith("再用")) && buttons.Any(b=>b.Text=="另选计策"),"only cheaper tactics remain");
                await Click(1640,844);
                Require(Battle.Current.Phase==BattlePhase.Tactics && buttons.Any(b=>b.Text.StartsWith("火计") && b.Disabled &&
                    b.AccessibilityName.Contains("机动力不足")) && status.Text.Contains("机动力不足"),
                    "underfunded tactic unavailable");
                var underfundedFrame=session.Frame;
                await Click(468,333);
                Require(status.Text.Contains("机动力不足") && session.Frame==underfundedFrame,
                    "empty map click preserves the reason for missing targets");
                GD.Print("BWH_FIRE_RETARGET_OK 4 + 2");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                await Click(1154,578);
                await Joy(JoyButton.LeftShoulder);
                await Press(Key.Down);
                await Press(Key.Down);
                await Press(Key.Right);
                Require(status.Text.StartsWith("火箭　") && status.Text.Contains("瞄准敌方主将"),
                    "keyboard navigation refreshes the selected tactic");
                await Press(Key.Enter);
                Require(Battle.Current is {Phase:BattlePhase.TacticTarget,Tactic.Id:5},"aim fire arrows");
                Require(!panel.GetChildren().OfType<Label>().Any(l=>l.Text.StartsWith("成功率 ")) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="请定位敌方主将"),"no stale preview before aiming");
                await CaptureForCheck("fire-before-aim");
                await Click(1620,577);
                await CaptureForCheck("fire-range");
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:10,Enemy.Rice:480} &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("成功可烧毁 64–83 米")) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("397–416")) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("47%")),"forecast before roll");
                await CaptureForCheck("fire-ready");
                await Press(Key.Enter);
                Require(Battle.Current is {Phase:BattlePhase.TacticResult,Tactic.Failed:true,Enemy.Rice:480},"unchanged roll");
                GD.Print("BWH_FIRE_INPUT_OK");
                Finish();
                return;
            }
            if(challenge && Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--offer-input-test"))
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","offer-entry.bwh"));
                await Frame();
                await Press(Key.Enter);
                Require(Battle.Current is {Phase:BattlePhase.DuelOffer,Clash:{Row:0,FriendlyHealth:50,EnemyHealth:92}},
                    "challenge must wait for the player");
                await Click(1060,986);
                Require(Battle.Current is {Phase:BattlePhase.DuelOffer,Clash.Row:1},"decline highlighted");
                await CaptureForCheck("duel-offer");
                await Joy(JoyButton.DpadUp);
                Require(Battle.Current.Clash?.Row==0,"change mind");
                await Press(Key.Down);
                await Click(1700,986);
                Require(Battle.Current.Phase is BattlePhase.Orders or BattlePhase.Fallen or BattlePhase.Withdrawal
                    or BattlePhase.ClashPause,"back to clash after declining");
                GD.Print("BWH_OFFER_INPUT_OK");
                Finish();
                return;
            }
            if(challenge)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-challenge.bwh"));
                await Frame();
                if(duelStage!.Hold) await ClickDuelForCheck(Click,"恢复连播");
                await ClickDuelForCheck(Click,"跳过过程");
                Require(Battle.Current.Duel?.Step==DuelStep.Choice,"duel commands");
                await ClickDuelForCheck(Click,"计谋");
                Require(Battle.Current.Duel?.Step==DuelStep.Submenu &&
                    !buttons.Any(b=>b.Text.StartsWith("确认")),"duel plans without duplicate confirmation");
                await CaptureForCheck("duel-plan");
                int plans=history.Count;
                await ClickDuelForCheck(Click,"激将");
                Require(Battle.Current.Duel?.Notice==DuelNotice.Provoke && history.Count==plans+1,"provoke directly");
                FinishDuelNoticeForCheck();
                Require(Battle.Current.Duel?.Notice is DuelNotice.Provoked or DuelNotice.Unmoved,"reply");
                await Press(Key.F8);
                Require(Battle.Current.Duel is {Step:DuelStep.Submenu,Choice:0},"undo whole plan with reply");
                await Joy(JoyButton.DpadRight);
                await Joy(JoyButton.A);
                Require(Battle.Current.Duel?.Notice==DuelNotice.Provoke,"confirm selected plan by controller");

                LoadProgress(Path.Combine(BaseDir,"local","test","defense-huang-duel.bwh"));
                await Frame();
                for(int i=0;i<2;i++) await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Impact,FriendlyHit:true,EnemyActing:true},"enemy first");
                await ClickDuelForCheck(Click,"暂停连播");
                await ClickDuelForCheck(Click,"查看结果");
                Require(duelStage is {Playing:false} && Battle.Current.Duel?.Step==DuelStep.Impact,"enemy result waits");
                await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Choice,RulerCannotSurrender:true} &&
                    panel.GetChildren().OfType<Button>().Any(b=>b.Text=="投降" && b.Disabled),"ruler");
                await ClickDuelForCheck(Click,"撤离");
                Require(Battle.Current.Duel is {Step:DuelStep.Choice,Choice:1},"retreat requires confirmation");
                await Press(Key.Enter);
                Require(Battle.Current.Duel?.Notice==DuelNotice.Retreat,"retreat");
                FinishDuelNoticeForCheck();
                Require(Battle.Current.Duel?.Notice==DuelNotice.Pursuit,"pursuit");
                FinishDuelNoticeForCheck();
                Require(Battle.Current.Duel is {Notice:DuelNotice.PursuitHit,FriendlyHit:true, FriendlyHealth:<68},"pursuit hit");
                long hitFrame=session!.Frame;
                Require(duelStage!.FrameAt(.34f)==DuelFrame.PursueLeft,"enemy pursues the player to the left");
                for(int i=0;i<330 && duelStage!.Phase<.34f;i++) duelStage!._Process(1.0/120);
                await CaptureForCheck("duel-chase");
                await Press(Key.Space);
                Require(duelStage is {Playing:false,NextNotice:null} && session.Frame==hitFrame,"stop at pursuit result");
                await CaptureForCheck("duel-pursuit");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.Withdrawal,"return to skirmish");
                GD.Print("BWH_CHALLENGE_INPUT_OK");
                Finish();
                return;
            }
            if(arts)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                Require(page==Page.Battle && session!.Frame==352260,"Bingzhou fixture");
                await Click(1154,578);
                await Joy(JoyButton.LeftShoulder);
                Require(Battle.Current.Tactic?.Ids.Count==8,"Guan Yu tactics");
                await Click(1582,537);
                Require(Battle.Current is {Phase:BattlePhase.TacticTarget,Tactic.Id:6},"fort tactic");
                await Click(1286,799);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.TacticRejected,Mobility:16},"wrong terrain");
                await Press(Key.Enter);
                await Press(Key.Up);
                await Press(Key.Right);
                await Press(Key.Enter);
                await Click(1620,577);
                Require(Battle.Current is {CursorX:28,CursorY:16,Tactic.Id:7},"paired targets");
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("橙框内")) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("成功率") && l.Text.Contains('%')),"linked forecast");
                await CaptureForCheck("linked-targets");
                await Joy(JoyButton.B);
                await Press(Key.Down);
                await Press(Key.Down);
                await Press(Key.Enter);
                await CaptureForCheck("water-aim");
                await Click(1620,577);
                Require(Battle.Current is {CursorX:24,CursorY:12,Tactic.Id:4},"water target");
                long beforeLock=session!.Frame;
                var beforeRoll=session.Memory();
                await Click(ChartX+24*44+22,ChartY+12*44+22);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:11},"water lock");
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("余机动力 9")) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("敌军损兵")) &&
                    Battle.Current.Mobility==16,"tactic cost only on confirmation");
                await CaptureForCheck("water-ready");
                await Joy(JoyButton.B);
                Require(Battle.Current is {Phase:BattlePhase.TacticTarget,CursorX:24,CursorY:12} &&
                    session.Frame==beforeLock && beforeRoll.AsSpan().SequenceEqual(session.Memory()),"restore aim without spending");
                await Joy(JoyButton.A);
                await Press(Key.Enter);
                var field=Battle.Current;
                Require(field is {Phase:BattlePhase.TacticResult,Mobility:9} &&
                    field.Tactic!.Effect==4000-field.Enemy.Troops,"water loss");
                await Click(1660,748);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"return to field");
                GD.Print("BWH_ARTS_INPUT_OK");
                Finish();
                return;
            }
            if(missions)
            {
                // Presentation and choice routing only. No native AI turn or state mutation.
                Start(); Choose(1); Confirm();
                var city=City.ReadOpening(Rom,session!.Memory(0))[11];
                int replies=0;
                bool? reply=null;
                void Answer(bool? value) { replies++; reply=value; }
                DrawMission(city,new ForeignMission(173,218,true,true,114),Answer);
                await Frame();
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text==$"{city.Name}　米 {city.Rice:N0}  →  {city.Rice+114:N0}"),
                    "alliance tribute destination and amount");
                Require(GetViewport().GuiGetFocusOwner() is Button { Text:"拒绝盟约" },"safe focus");
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text.StartsWith("189 年 11 月到期")),"incoming expiry");
                await CaptureForCheck("incoming-treaty");
                await Press(Key.Escape);
                Require(archive!=null && replies==0,"no automatic reply");
                await Joy(JoyButton.B);
                await Joy(JoyButton.A);
                Require(replies==1 && reply==false,"decline");
                await Click(306,831);
                Require(replies==2 && reply==true,"accept");
                DrawMission(city,new ForeignMission(173,218,true,false,268),Answer);
                await Frame();
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text==$"{city.Name}　金 {city.Gold:N0}  →  {city.Gold+268:N0}") &&
                    replies==2,"gold transfer above 255 needs a reply");
                DrawMission(city,new ForeignMission(173,218,false),Answer);
                await Frame();
                await Press(Key.Enter);
                Require(replies==3 && reply==null,"defection notice");
                GD.Print("BWH_MISSION_INPUT_OK");
                Finish();
                return;
            }
            if(schemes)
            {
                Start(); Choose(1); Confirm();
                await Frame();
                await Click(1052,999);
                await Click(510,144);
                Require(page==Page.SchemeMap && !schemeRecruit,"discord selection");
                await Click(833,505);
                await Click(259,448);
                await Click(259,337);
                Require(page==Page.SchemeReview && scheme!.Forecast==new SchemeForecast(100,4,7) &&
                    status.Text.Contains("4 至 7"),"discord reduction");
                await Press(Key.Escape);
                await Press(Key.Escape);
                await Press(Key.Escape);
                await Press(Key.Escape);
                await Click(791,144);
                Require(page==Page.SchemeMap && schemeRecruit,"recruit selection");
                buttons[4].GrabFocus();
                await Press(Key.Enter);
                await Click(700,337);
                await Click(259,337);
                Require(page==Page.SchemeReview && scheme!.Forecast.Threshold==0 && buttons[1].HasFocus() &&
                    !buttons[0].Disabled && status.Text.Contains("无法招揽"),"warn before wasting an order");
                await Joy(JoyButton.A);
                await Press(Key.Escape);
                await Press(Key.Escape);
                Require(page==Page.SchemeMap && session!.Memory(0)[0xf05]==3,"no order spent");
                await Click(833,505);
                Require(page==Page.SchemeTarget && schemeCity==12 && buttons[0].Disabled,"Luoyang ruler excluded");
                await CaptureForCheck("scheme-target");
                await Click(259,448);
                Require(page==Page.SchemeAgent && schemeRow==2,"select Lu Bu");
                Require(OfficerName(218)=="吕布" && PortraitTexture("吕布") is {} lu &&
                    lu.Region.End.X<=lu.Atlas.GetWidth() && lu.Region.End.Y<=lu.Atlas.GetHeight(),"Lu Bu portrait");
                await Click(259,337);
                Require(page==Page.SchemeReview && scheme!.Subject.Id==218 &&
                    scheme.Forecast.Threshold is >=54 and <=60 && buttons[0].HasFocus(),"review recruitment odds");
                await Joy(JoyButton.B);
                Require(page==Page.SchemeAgent && session!.Memory(0)[0xf05]==3,"cancel without charge");
                await Press(Key.Enter);
                Require(page==Page.SchemeReview && scheme!.AgentRow==0,"resume choice");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.SchemeReview);
                await CaptureForCheck("scheme-review");
                await Joy(JoyButton.A);
                Require(page==Page.Map && DomesticOrder.Officers(session!.Memory(0),11)[^1].Id==218 &&
                    session.Memory(0)[0xf05]==2,"recruited once");
                Require(!buttons.Any(b=>b.Text=="再招揽"),"no repeat after joining");
                await Click(1052,999);
                await Click(510,144);
                await Click(833,505);
                await Click(700,337);
                await Click(259,337);
                var priorAgent=scheme!.Agent.Id;
                var priorSubject=scheme.Subject.Id;
                await Joy(JoyButton.A);
                Require(page==Page.Map && session!.Memory(0)[0xf05]==1 &&
                    buttons.Single(b=>b.Text=="再离间").HasFocus(),"follow up on the same turn");
                await CaptureForCheck("scheme-follow-up");
                await Click(650,998);
                Require(page==Page.SchemeReview && scheme!.Recruit && scheme.Subject.Id==priorSubject &&
                    scheme.Agent.Id==priorAgent && scheme.Orders==1,"fresh quote for same target and agent");
                await Press(Key.Escape);
                Require(page==Page.SchemeAgent && session!.Memory(0)[0xf05]==1,"no repeat charge on cancel");
                long agentFrame=session!.Frame;
                await Click(675,143);
                var sortedAgents=DomesticOrder.Officers(session.Memory(0),selectedCity);
                int firstAgent=agentSort.Rows(sortedAgents,session.Memory(0))[0];
                Require(agentSort.Column=="智力" && sortedAgents[firstAgent].Intellect==sortedAgents.Max(o=>o.Intellect) &&
                    session.Frame==agentFrame,"sort recruiters without issuing order");
                await Click(259,337);
                Require(scheme?.Agent.Id==sortedAgents[firstAgent].Id,"review sorted agent");
                GD.Print("BWH_SCHEME_INPUT_OK");
                Finish();
                return;
            }
            if(alliances)
            {
                Start(); Choose(1); Confirm();
                await Frame();
                await Click(1052,999);
                Require(page==Page.Diplomacy && ally==0,"diplomacy map");
                await Click(493,297);
                Require(ally==1,"select Yuan Shao");
                Require(buttons.Any(b=>b.Text.StartsWith("曹操") && b.Text.EndsWith("33%")) &&
                    session!.Memory(0)[0xf05]==3,"compare envoys before issuing an order");
                await CaptureForCheck("diplomacy");
                await Click(254,583);
                Require(page==Page.AllianceReview && alliance?.EnvoyRow==0,"envoy");
                Require(alliance?.Forecast==new AllianceForecast(33,268) &&
                    GetViewport().GuiGetFocusOwner() is Button {Text:"确认出使"},"forecast without spending");
                await CaptureForCheck("alliance-review");
                await Joy(JoyButton.B);
                Require(page==Page.Diplomacy && session!.Memory(0)[0xf05]==3,"cancel mission");
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                Require(page==Page.AllianceTerms && alliance is {Rice:true,Tribute:268},"alliance offer");
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("190 年 1 月到期")),"outgoing expiry");
                await CaptureForCheck("alliance-terms");
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves")) await RoundTrip(Page.AllianceTerms);
                await Press(Key.Escape);
                Require(archive!=null,"pending decision protected");
                await Joy(JoyButton.B);
                await Click(249,795);
                Require(page==Page.Map && AllianceOrder.Duration(session!.Memory(0),2,1)==12,"alliance");
                await Click(1052,999);
                await Click(493,297);
                await Click(251,756);
                Require(page==Page.AllianceReview && alliance is {Breaking:true} &&
                    GetViewport().GuiGetFocusOwner() is Button {Text:"返回外交"},"break guard");
                await Click(248,790);
                Require(page==Page.Map && AllianceOrder.Duration(session!.Memory(0),2,1)==0,"end agreement");
                GD.Print("BWH_ALLIANCE_INPUT_OK");
                Finish();
                return;
            }
            if(finale)
            {
                Open();
                Require(!SaveSlot.Read(session!,Path.Combine(BaseDir,"local","test","conquest-final.bwh")),"final checkpoint");
                var report=Unification.Read(session!);
                long endFrame=session!.Frame;
                ShowMap();
                Require(page==Page.Unified && selectedCity==session.Context.City && session.Frame==endFrame,
                    "map dispatch to natural unification");
                await CheckReturnToTitle(Frame,Click,Press,Joy,Require,"finale");
                GD.Print($"BWH_FINALE_INPUT_OK {endFrame} {report}");
                Finish();
                return;
            }
            if(ending)
            {
                await CheckEndings(Frame,Click,Press,Joy,Require);
                GD.Print("BWH_ENDING_INPUT_OK");
                Finish();
                return;
            }
            if(search)
            {
                Start(); Choose(1); Confirm(); ShowMap(11);
                var flow=opening!;
                flow.Advance(120,Pad.A);
                flow.Advance(120,Pad.A);
                flow.Advance(68);
                investment=Investment.Search;
                chosenOfficer=0;
                var searchStart=session!.Memory(0);
                pending=new DomesticOrder(session,Rom,Investment.Search,0);
                BeginSearch();
                Require(page==Page.Search && pending?.Report is {Candidate.Id:99,MayRefuse:true,Fee:0},"special invitation");
                await Frame();
                await CaptureForCheck("search-invitation");
                // Sample the refusal branch with two idle frames at the invitation, never write RAM.
                flow.Advance(2);
                await Click(1390,849);
                var after=session.Memory(0);
                Require(page==Page.Order && status.Text.Contains("谢绝了邀请") &&
                    after[0xf05]==searchStart[0xf05]-1 && searchStart.AsSpan(11*32,32).SequenceEqual(after.AsSpan(11*32,32)),
                    "refusal preserves stock and roster and spends an order");
                await CaptureForCheck("search-refused");
                FillJizhou();
                Orders(Investment.Search);
                var ten=DomesticOrder.Officers(session!.Memory(0),selectedCity);
                long beforeSort=session.Frame;
                await Click(1510,298);
                var sorted=councilSort.Rows(ten,session.Memory(0));
                Require(councilSort.Column=="智力" && ten[sorted[0]].Intellect==ten.Max(o=>o.Intellect) &&
                    session.Frame==beforeSort,"sort ten people across pages");
                async Task ScrollList(MouseButton direction,int x=1320)
                {
                    var point=new Vector2(x,500);
                    foreach(bool down in new[]{true,false})
                        Pump(new InputEventMouseButton {Position=point,GlobalPosition=point,ButtonIndex=direction,Pressed=down});
                    await Frame();
                }
                await ScrollList(MouseButton.WheelDown,320);
                Require(firstOfficer==0,"wheel outside list leaves page unchanged");
                await ScrollList(MouseButton.WheelDown);
                await ScrollList(MouseButton.WheelDown);
                Require(firstOfficer==5 && session.Frame==beforeSort && pending==null,"wheel clamps at page two without a quote");
                await ScrollList(MouseButton.WheelUp);
                Require(firstOfficer==0 && session.Frame==beforeSort,"wheel restores first page");
                int pos=Array.FindIndex(sorted,i=>i>=5);
                if(pos>=5) await Click(1340,961);
                await CaptureForCheck("sorted-council");
                buttons[5+pos%5].GrabFocus();
                await RoundTrip(Page.Order);
                await Press(Key.Enter);
                Require(page==Page.Review && chosenOfficer==sorted[pos],"sorted officer sent by original slot");
                await RoundTrip(Page.Review);
                var quoteAt=session.Frame;
                var quote=pending;
                int start=firstOfficer;
                await ScrollList(start==0?MouseButton.WheelDown:MouseButton.WheelUp);
                Require(firstOfficer!=start && chosenOfficer==sorted[pos] && pending==quote && session.Frame==quoteAt,
                    "scrolling review preserves the one pending quote");
                await RoundTrip(Page.Review);
                Require(firstOfficer!=start && chosenOfficer==sorted[pos] && session.Frame==quoteAt,
                    "restore another page without changing the reviewing officer");
                buttons[7].GrabFocus();
                await RoundTrip(Page.Review);
                Require(firstOfficer!=start && buttons[7].HasFocus() && pending!=null && session.Frame==quoteAt,
                    "restore review row focus by original slot");
                await Press(Key.Escape);
                Require(page==Page.Order && firstOfficer==pos/5*5 && session.Frame==beforeSort,"restore sorted page");
                GD.Print("BWH_SEARCH_INPUT_OK");
                Finish();
                return;
            }
            if(recruit)
            {
                Start(); Choose(1); Confirm(); await Frame();
                await Click(1560,854);
                Require(page==Page.Military && requested==1,"military");
                long before=session!.Frame;
                var stock=session.Memory(0);
                var origin=new Vector2(1036,420);
                var end=new Vector2(1799,420);
                Pump(new InputEventMouseMotion {Position=origin,GlobalPosition=origin});
                Pump(new InputEventMouseButton {Position=origin,GlobalPosition=origin,ButtonIndex=MouseButton.Left,Pressed=true});
                Pump(new InputEventMouseMotion {Position=end,GlobalPosition=end,Relative=end-origin,ButtonMask=MouseButtonMask.Left});
                Pump(new InputEventMouseButton {Position=end,GlobalPosition=end,ButtonIndex=MouseButton.Left});
                await Frame();
                Require(requested==11,"drag to recruitment limit");
                await Click(1005,420);
                Require(requested==0,"click to allocate only");
                var wheel=new Vector2(1020,420);
                foreach(bool down in new[]{true,false})
                    Pump(new InputEventMouseButton {Position=wheel,GlobalPosition=wheel,ButtonIndex=MouseButton.WheelUp,Pressed=down});
                await Frame();
                Require(requested==1 && session.Frame==before && stock.AsSpan().SequenceEqual(session.Memory(0)),
                    "wheel adjusts draft only");
                await Click(1288,596);
                Require(requested==11,"increase by a thousand");
                await Click(1690,596);
                await CaptureForCheck("recruitment");
                await Click(1640,978);
                Require(page==Page.Allocate && recruitment is {Recruits:1100,Cost:220},"recruit at cap");
                await Click(1770,356);
                Require(recruitment!.Troops(1)==1000 && recruitment.Reserve==900,"fill second officer");
                await Click(1402,356);
                Require(recruitment.Troops(1)==0 && recruitment.Reserve==1900,"return troops");
                await CaptureForCheck("allocation");
                await Joy(JoyButton.B);
                Require(page==Page.Military && requested==11 && session!.Memory(0)[0xf05]==3,"cancel quote");
                await Click(1498,596);
                Require(page==Page.Allocate && recruitment is {Recruits:0,Cost:0},"allocate only");
                int troopsBefore=recruitment!.Troops(0);
                await Click(1507,300);
                Require(recruitment.Troops(0)==troopsBefore-100,"transfer to reserve");
                await Click(1640,890);
                Require(page==Page.Map && session!.Memory(0)[0xf05]==2,"confirm allocation");
                var reserveCity=City.ReadOpening(Rom,session.Memory(0))[selectedCity];
                Require(reserveCity.Reserve>=100,"reserve for allocation");
                await Click(1580,850);
                await Click(1498,596);
                Require(page==Page.Allocate && !allocationFromMap && recruitment is {Recruits:0,Cost:0},
                    "allocation from military command");
                await Click(1770,300);
                Require(recruitment!.Troops(0)==troopsBefore && recruitment.Reserve==reserveCity.Reserve-100,
                    "one-click refill from reserve");
                await Click(1640,890);
                var refilled=City.ReadOpening(Rom,session.Memory(0))[selectedCity];
                Require(page==Page.Map && session.Memory(0)[0xf05]==1 && refilled.Reserve==reserveCity.Reserve-100 &&
                    refilled.Soldiers==reserveCity.Soldiers+100 && refilled.Gold==reserveCity.Gold,
                    "four clicks refill one officer and spend one order without new recruitment");
                await Press(Key.F8);
                Require(page==Page.Allocate && !allocationFromMap,"restore military allocation entry");
                await Joy(JoyButton.B);
                Require(page==Page.Military && requested==0,"back to the allocation option");
                await Joy(JoyButton.B);
                Require(page==Page.Map && session.Memory(0)[0xf05]==2 &&
                    City.ReadOpening(Rom,session.Memory(0))[selectedCity]==reserveCity,"undo allocation");
                GD.Print("BWH_RECRUITMENT_INPUT_OK");
                Finish();
                return;
            }
            if(sortie)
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
                await TapMarch(buttons.Single(b=>b.Text=="出征"));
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
                await TapMarch(buttons[2]);
                await TapMarch(buttons[4]);
                await Press(Key.Right);
                Require(buttons[5].HasFocus(),"right to assign a selected officer");
                await Joy(JoyButton.A);
                Require(commander==2 && marchRows.SetEquals([1,2]) && buttons[4].HasFocus(),"change commander only");
                await TapMarch(buttons[3]);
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
                await TapMarch(buttons[2]);
                await TapMarch(buttons[4]);
                await TapMarch(buttons[0]);
                Require(status.Text.Contains("于禁") && marchRows.SetEquals([0]) && buttons[3].Disabled &&
                    buttons[5].Disabled,"next governor and ruler command lock");
                await TapMarch(buttons[2]);
                await TapMarch(buttons[4]);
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
                await TapMarch(buttons.Single(b=>b.Text=="出征"));
                var vacantTarget=Pin(City.ReadOpening(Rom,start)[10],0,122,1440);
                await Click((int)vacantTarget.X,(int)vacantTarget.Y);
                Require(page==Page.March && marchTarget==10 && marchRows.Count==0 && marchGold==0 && marchRice==0,
                    "new expedition starts empty");
                await TapMarch(buttons[2]);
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
                await TapMarch(buttons.Single(b=>b.Text=="出征"));
                Require(page==Page.Target,"single officer roster");
                await Click(967,426);
                await TapMarch(buttons[0]);
                Require(page==Page.March && marchRows.SetEquals([0]),"single commander");
                CheckMarchRows(1);
                await CaptureForCheck("sortie-single");
                await Click(1667,775);
                await Click(1733,995);
                Require(page==Page.MarchReview && expedition is {AllMarch:true,Rice:>0},"one general review");
                await TapMarch(buttons.Single(b=>b.Text=="弃城出征"));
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
                await TapMarch(panel.GetNode<Button>("Sort武力"));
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
                return;
            }
            if(mouseCheck)
            {
                await CheckMapMouse(Frame,Click,Require);
                GD.Print("BWH_MOUSE_INPUT_OK");
                Finish();
                return;
            }
            if(civic)
            {
                await CheckCivic(Frame,Click,Press,Joy,RoundTrip,Require);
                GD.Print("BWH_CIVIC_INPUT_OK");
                Finish();
                return;
            }
            if(armory)
            {
                await CheckArmory(Frame,Click,Press,Joy,RoundTrip,Require);
                GD.Print("BWH_ARMORY_INPUT_OK");
                Finish();
                return;
            }
            if(facilities)
            {
                await CheckFacilities(Frame,Click,Press,Joy,RoundTrip,Require);
                GD.Print("BWH_FACILITY_INPUT_OK");
                Finish();
                return;
            }
            if(rewards)
            {
                await CheckRewards(Frame,Click,Press,Joy,RoundTrip,Require);
                GD.Print("BWH_REWARD_INPUT_OK");
                Finish();
                return;
            }
            if(dispatch)
            {
                await CheckDispatch(Frame,Click,Press,Joy,RoundTrip,Require,FillJizhou);
                GD.Print("BWH_DISPATCH_INPUT_OK");
                Finish();
                return;
            }
            if(roster)
            {
                Start(); Choose(1); Confirm();
                await Frame();
                long startFrame=session!.Frame;
                var startRam=session.Memory(0);
                var startWork=session.Memory();
                void Unchanged()=>Require(session.Frame==startFrame && startRam.AsSpan().SequenceEqual(session.Memory(0))
                    && startWork.AsSpan().SequenceEqual(session.Memory()),"roster changed original state");
                bool Focused(string name)=>buttons.Any(b=>b.Text==name && b.HasFocus());
                bool Labelled(string name)=>panel.GetChildren().OfType<Label>().Any(l=>l.Text==name);
                bool RoleDetail(string prefix)=>panel.GetChildren().OfType<Label>().Any(l=>
                    l.Text.StartsWith(prefix+"　 等级 ") && l.Text.Contains("兵种 "));
                await Click(1760,852);
                Require(page==Page.Roster && rosterRow==0 && buttons[0].HasFocus() && RoleDetail("兖州　·　君主"),"ruler");
                await CaptureForCheck("roster-ruler");
                await Click(1757,65);
                Require(overlay==Overlay.Menu && archive!=null,"roster menu by mouse");
                await Joy(JoyButton.B);
                await Click(164,216);
                await Joy(JoyButton.DpadLeft);
                Require(buttons[0].HasFocus(),"return from officer commands to first row");
                Pump(new InputEventMouseMotion {Position=new(205,374),GlobalPosition=new(205,374)});
                await Frame();
                Require(rosterRow==0,"pointer motion changed officer");
                await Joy(JoyButton.DpadDown);
                Require(rosterRow==1 && Labelled($"带兵　700 人　　 忠诚 {RewardOrder.Loyalty(startRam,5)}"),"Yu Jin");
                await Joy(JoyButton.A);
                Require(Focused("开垦土地"),"focus first project");
                await Joy(JoyButton.DpadLeft);
                Require(buttons[1].HasFocus(),"focus back to Yu Jin");
                await Press(Key.Down);
                Require(rosterRow==2 && Labelled("夏侯惇"),"Xiahou Dun");
                await Press(Key.Right);
                Require(Focused("开垦土地"),"keyboard project");
                await Joy(JoyButton.Start);
                await Joy(JoyButton.B);
                Require(Focused("开垦土地") && rosterRow==2,"close menu with officer");
                await RoundTrip(Page.Roster);
                Require(Focused("开垦土地") && rosterRow==2,"restore selected command");
                Unchanged();
                await CaptureForCheck("roster-seal");
                await Click(1670,697);
                Require(page==Page.Review && chosenOfficer==2 && investment==Investment.Industry &&
                    session.Memory()[0x481]==30,"commission selected officer");
                await RoundTrip(Page.Review);
                await Press(Key.Escape);
                Require(page==Page.Roster && rosterRow==2 && Focused("发展产业"),"cancel direct commission");
                Unchanged();
                await Click(163,305);
                Require(rosterRow==1 && Focused("开垦土地"),"mouse select Yu Jin");
                await Click(1700,888);
                Require(page==Page.Target && rosterRow==1,"roster to march");
                await RoundTrip(Page.Target);
                await Click(967,426);
                Require(page==Page.March && marchRows.SetEquals([1]) && commander==1,"initial march selection");
                await TapMarch(buttons[0]);
                Require(commander==0 && marchRows.SetEquals([0,1]),"selected ruler takes command");
                await TapMarch(buttons[2]);
                Require(marchRows.SetEquals([0]),"can deselect original officer");
                await RoundTrip(Page.March);
                await Click(1573,620);
                await Click(1667,775);
                await Click(1733,995);
                await RoundTrip(Page.MarchReview);
                await Joy(JoyButton.B);
                await Joy(JoyButton.B);
                await Click(1670,945);
                Require(page==Page.Roster && rosterRow==1 && Focused("出征"),"cancel target to officer");
                Unchanged();
                await Click(192,987);
                Require(page==Page.Map && selectedCity==11 && Focused("驻将"),"back to map command");
                await Press(Key.R);
                await Click(1760,850);
                Require(RoleDetail("豫州　·　太守") && Labelled("曹仁"),"governor");
                await Click(185,303);
                Require(rosterRow==1 && Labelled("夏侯渊") && RoleDetail("豫州　·　驻将"),"governor subordinate");
                await CaptureForCheck("roster-yuzhou");
                await Press(Key.Escape);
                Require(page==Page.Map && selectedCity==14 && Focused("驻将"),"keyboard close roster");
                Title(); Start(); Choose(2); Confirm(); ShowMap(20);
                await Frame();
                var beforeSearch=session.Memory(0);
                await Click(1760,850);
                await Click(1270,883);
                Require(page==Page.Review && chosenOfficer==0 && investment==Investment.Search,"direct search");
                await Press(Key.Enter);
                Require(page==Page.Search && Labelled("吕范") && pending?.Report?.Fee==57,"same native search");
                await RoundTrip(Page.Search);
                await Press(Key.Enter);
                Require(page==Page.Roster && rosterRow==0 && session.Memory(0)[0x294]==233,"hire via roster");
                await Press(Key.F8);
                await Click(1110,849);
                Require(page==Page.Roster && Focused("搜索") && beforeSearch.AsSpan().SequenceEqual(session.Memory(0)),
                    "rewind hire and cancel search");
                await Joy(JoyButton.B);
                ShowMap(17);
                await Frame();
                await Click(1760,850);
                Require(page==Page.Roster && !buttons.Single(b=>b.Text=="出征").Disabled,"vacant neighbor in Jianan");
                await Click(1700,888);
                Require(page==Page.Target && rosterRow==0,"vacant neighbor march");
                await Joy(JoyButton.B);

                FillJizhou();
                await Frame();
                var packedCity=session.Memory(0);
                Require(DomesticOrder.Officers(packedCity,4).Select(o=>(int)o.Id)
                    .SequenceEqual(new[]{8,51,191,167,68,7,27,117,9,194}),"full city after transfers");
                await Click(1760,850);
                await Click(150,893);
                Require(page==Page.Roster && rosterRow==9 && Labelled("逢纪"),"last officer");
                await CaptureForCheck("roster-full");
                await RoundTrip(Page.Roster);
                await Press(Key.Enter);
                Require(page==Page.Review && firstOfficer==5 && chosenOfficer==9 && session.Memory()[0x481]==194 &&
                    pending?.Cost==18,"last officer original quote");
                await RoundTrip(Page.Review);
                await Click(1060,966);
                Require(page==Page.Roster && rosterRow==9 && Focused("开垦土地") &&
                    packedCity.AsSpan().SequenceEqual(session.Memory(0)),"last officer rollback");
                await Joy(JoyButton.DpadLeft);
                await Joy(JoyButton.DpadDown);
                Require(Focused("返回地图"),"last row to back");
                await Joy(JoyButton.DpadUp);
                Require(buttons[9].HasFocus(),"back to last row");
                GD.Print("BWH_ROSTER_INPUT_OK");
                Finish();
                return;
            }
            if(defense)
            {
                Task CaptureDefense(string name)=>CaptureForCheck(name);
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-month.bwh"));
                await Frame();
                Require(page==Page.Map && selectedCity==2,"Bingzhou before invasion");
                await Press(Key.E);
                await Click(1660,897);
                Require(page==Page.Battle && Battle.Current is {Defending:true,Phase:BattlePhase.Arrival},"defense alert");
                Require(GameSave.Inspect(MarchPath).Summary?.Kind==SaveKind.Defense &&
                    GameSave.Inspect(MarchPath).Frame==session!.Frame,"defense automatic save before deployment");
                await Press(Key.F8);
                Require(page==Page.Record && recordOrder!=null,"undo invasion");
                await Joy(JoyButton.A);
                await RoundTrip(Page.Battle);
                await Click(1650,752);
                Require(Battle.Current is {ActiveSlot:0,CursorX:21,CursorY:9},"Liu Bei placement");
                await CaptureDefense("defense-placement");
                long placement=session!.Frame;
                await Click(626,534);
                Require(session.Frame==placement && status.Text.Contains("金色区域"),"outside placement area");
                await Click(846,534);
                // This snapshot needs one DeploymentReady frame before three 30-frame steps.
                Require(Battle.Current is { CursorX:18, CursorY:9 } && session.Frame==placement+91,$"mouse placement ({Battle.Current.CursorX},{Battle.Current.CursorY}, frames {session.Frame-placement})");
                await Press(Key.F8);
                Require(Battle.Current.CursorX==21,"undo placement");
                await Joy(JoyButton.A);
                Require(Battle.Current.ActiveSlot==1,"Guan Yu placement");
                await Click(978,534);
                Require(Battle.Current.CursorX==25 && status.Text.Contains("已有部队"),"occupied tile");
                await RoundTrip(Page.Battle);
                await Press(Key.Enter);
                Require(Battle.Current.ActiveSlot==2,"Zhang Fei placement");
                await Click(1670,752);
                Require(Battle.Current is {EnemyTurn:true,Phase:BattlePhase.EnemyTactic},"opening enemy fire");
                await Joy(JoyButton.A);
                Require(Battle.Current.Phase==BattlePhase.EnemyTacticResult,"first fire result");
                await CaptureDefense("defense-fire");
                await RoundTrip(Page.Battle);
                await Press(Key.Enter);
                await Click(1670,752);
                await Press(Key.Enter);
                Require(Battle.Current is {Day:1,EnemyTurn:false,Phase:BattlePhase.SelectUnit},"control after enemy tactics");
                // Keep the combat branch anchored to its recorded first turn regardless of deployment timing.
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                Require(session.Frame==352260 && Battle.Current is {Phase:BattlePhase.SelectUnit,Day:1},"defense combat checkpoint");
                await Click(1560,333);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:0},"select defender");
                await CaptureDefense("defense-order");
                await Press(Key.F5);
                await Joy(JoyButton.Y);
                await Joy(JoyButton.B);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"cancel end of day");
                await Press(Key.F9);
                for(int day=2;day<=4;day++)
                {
                    if(day>2) await Joy(JoyButton.A);
                    await Press(Key.E);
                    await Press(Key.Enter);
                    Require(Battle.Current.Day==day && Battle.Current.EnemyTurn,"attacker turn");
                    for(int i=0;i<(day==4?1:3);i++)
                    {
                        Require(Battle.Current.Phase==BattlePhase.EnemyTactic,"enemy fire");
                        await Press(Key.Enter);
                        await Joy(JoyButton.A);
                    }
                }
                Require(Battle.Current is {Phase:BattlePhase.Incoming,IncomingTarget.Officer:38,EnemySlot:12},"incoming target");
                var terrain=terrainLayer!.GetInstanceId();
                await CaptureDefense("defense-incoming");
                await RoundTrip(Page.Battle);
                await Click(1650,751);
                Require(Battle.Current is {Phase:BattlePhase.Formation,ActiveSlot:1},"Guan Yu defends");
                await CaptureDefense("defense-formation");
                await Joy(JoyButton.A);
                await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Opening,FriendlyHealth:49,EnemyHealth:80},"duel sides");
                await ClickDuelForCheck(Click,"跳过过程");
                Require(Battle.Current.Duel?.Step==DuelStep.Choice,"defender commands");
                await RoundTrip(Page.Battle);
                await ClickDuelForCheck(Click,"进攻");
                Require(Battle.Current.Duel is {Step:DuelStep.Impact,Damage:12,FriendlyHit:false},"defender strike");
                await CaptureDefense("defense-duel");
                for(int i=0;i<9;i++) await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Defeat,FriendlyHealth:0},"duel lost");
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.Incoming,IncomingTarget.Officer:222,Friendly.Troops:1260},"next target");
                Require(terrainLayer.GetInstanceId()==terrain && terrainCity==2,"reuse battlefield terrain");
                await CaptureDefense("defense-next");
                await Click(1660,751);
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                Require(Battle.Current.Duel is {Step:DuelStep.Opening,EnemyActing:true},"Shen Pei opens");
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                Require(Battle.Current.Duel is {Step:DuelStep.Impact,FriendlyHit:true,Damage:10},"Liu Bei hit");
                await Press(Key.Enter);
                await ClickDuelForCheck(Click,"投降");
                Require(Battle.Current.Duel is {Step:DuelStep.Choice,Choice:0,RulerCannotSurrender:true},"disabled surrender");
                await Press(Key.F5);
                await Press(Key.Down);
                await Press(Key.Right);
                long blocked=session.Frame;
                await Joy(JoyButton.A);
                Require(session.Frame==blocked && status.Text.Contains("君主不能投降"),"reject surrender");
                await Press(Key.Up);
                Require(Battle.Current.Duel?.Choice==2,"select another command");
                await CaptureDefense("defense-ruler");
                await Press(Key.F9);
                for(int i=0;i<23;i++) await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Defeat,EnemyHealth:0},"defeat Shen Pei");
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.EnemyRetreat,EnemySlot:12,EnemyRetreatCity:4},"enemy withdrawal");
                await CaptureDefense("defense-retreat");
                await RoundTrip(Page.Battle);
                await Click(1640,755);
                Require(Battle.Current is {Day:4,Phase:BattlePhase.SelectUnit,Enemy.Troops:2000} &&
                    Battle.Current.Enemy.Units[1].Officer==167,"Tian Feng remains");
                await Press(Key.F8);
                Require(Battle.Current.Phase==BattlePhase.EnemyRetreat,"undo enemy retreat");
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                await Joy(JoyButton.Y);
                await Click(1650,750);
                Require(Battle.Current is {Day:5,Phase:BattlePhase.SelectUnit},"resume next day");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-clash-pause.bwh"));
                await Frame();
                Require(Battle.Current.Phase==BattlePhase.ClashPause,"formation two pause");
                await RoundTrip(Page.Battle);
                await Click(1700,986);
                Require(Battle.Current is {Phase:BattlePhase.Orders,Clash.FriendlyHealth:47},"resume clash");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-sortie.bwh"));
                await Frame();
                await Click(1175,799);
                Require(Battle.Current is {Formation:2,Phase:BattlePhase.Orders},"select third formation");
                await Press(Key.Enter);
                Require(Battle.Current is {EnemyTurn:false,ActiveSlot:2,EnemySlot:10,
                    Duel:{Step:DuelStep.Opening,FriendlyHealth:23,EnemyHealth:91}},"sortie duel");
                Require(duelStage?.Duel.EnemyRider.Officer==51 && !ShowsPortrait("颜良") &&
                    panel.GetChildren().OfType<Label>().Any(label=>label.Text=="颜良"),"Yan Liang named in the pixel duel");
                await RoundTrip(Page.Battle);
                for(int i=0;i<30 && Battle.Current.Duel?.Step!=DuelStep.Defeat;i++)
                {
                    if(Battle.Current.Duel is {Step:DuelStep.Choice,Choice:0}) await ClickDuelForCheck(Click,"强攻");
                    else await Joy(JoyButton.A);
                }
                Require(Battle.Current.AttackerDefeated && Battle.Current.Duel?.FriendlyHealth==1,"defeat Yan Liang");
                await CaptureDefense("defense-repel");
                await RoundTrip(Page.Battle);
                await ClickDuelForCheck(Click,"查看战报");
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Outcome:DefenseOutcome.AttackerCommanderLost,Commander:51,FriendlyLoss:630,EnemyLoss:1000},
                    "sortie report");
                await CaptureDefense("defense-repelled");
                await Press(Key.F8);
                Require(page==Page.Battle && Battle.Current.AttackerDefeated,"undo sortie report");
                await Press(Key.Enter);
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(page==Page.Map && selectedCity==2 && Calendar.Read(session.Memory(0))==new Calendar(194,6,0,3),
                    "resume after sortie");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fire.bwh"));
                await Frame();
                await Click(1154,578);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:1},"Guan Yu");
                await Joy(JoyButton.LeftShoulder);
                await Press(Key.Down);
                await Press(Key.Down);
                await Press(Key.Right);
                Require(Battle.Current.Tactic?.Id==5,"select fire arrows");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.TacticTarget,"aim fire arrows");
                await CaptureDefense("defense-aim");
                await Click(1620,577);
                Require(Battle.Current is {CursorX:29,CursorY:16},"locate commander");
                await Press(Key.F8);
                Require(Battle.Current is {CursorX:25,CursorY:10},"undo locate");
                await Click(1330,798);
                Require(Battle.Current is {Phase:BattlePhase.TacticReady,EnemySlot:10},"pick commander");
                await Press(Key.Enter);
                Require(Battle.Current is {Phase:BattlePhase.TacticResult,Tactic.Failed:true,Enemy.Rice:480},"failed shot");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-scroll.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                Require(session.Frame==393322 && Battle.Current.Phase==BattlePhase.EnemyTacticResult,"wait for tactic readiness");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-low-rice.bwh"));
                await Frame();
                Require(Battle.Current is {Day:10,Enemy.Rice:3,Tactic.Effect:18},"last volley");
                await RoundTrip(Page.Battle);
                await Press(Key.Enter);
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Outcome:DefenseOutcome.AttackerOutOfRice,Day:11,Held:true},"enemy out of rice");
                await CaptureDefense("defense-grain");
                await Press(Key.F8);
                Require(Battle.Current is {Day:10,Enemy.Rice:3},"undo grain depletion");
                await Click(1620,755);
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.Arrival,Friendly.Troops:1470,Enemy.Rice:360},
                    "second attack after grain");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-shortage.bwh"));
                await Frame();
                Require(Battle.Current is {Day:3,Phase:BattlePhase.EndDay,Friendly:{Rice:2,DailyRice:7}},
                    "show insufficient rice");
                await CaptureDefense("defense-shortage");
                await Joy(JoyButton.B);
                Require(Battle.Current is {Day:3,Phase:BattlePhase.SelectUnit,Friendly.Rice:2},"cancel shortage");
                await Press(Key.F8);
                await Click(1630,755);
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Outcome:DefenseOutcome.DefenderOutOfRice,Day:4,Held:false},"out of rice");
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(DefenseReport.Read(session) is {Outcome:DefenseOutcome.DefenderOutOfRice,Eliminated:true},
                    "starvation and elimination");
                await RoundTrip(Page.DefenseReport);
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-final-day.bwh"));
                await Frame();
                Require(Battle.Current is {Day:30,Phase:BattlePhase.EndDay},"last day prompt");
                await Joy(JoyButton.B);
                Require(Battle.Current is {Day:30,Phase:BattlePhase.SelectUnit},"cancel final day");
                await Press(Key.F8);
                await Click(1640,745);
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Held:true,Eliminated:false,FriendlyLoss:1714,EnemyLoss:1847},"held city");
                await CaptureDefense("defense-held");
                await Press(Key.F8);
                Require(Battle.Current is {Day:30,Phase:BattlePhase.EndDay},"undo final day");
                await Press(Key.Enter);
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(page==Page.Battle && Battle.Current is {Day:1,Phase:BattlePhase.Arrival,
                    Friendly.Troops:176,Enemy.Troops:2000},"same month second invasion");
                await CaptureDefense("defense-second");
                await Press(Key.F8);
                Require(page==Page.DefenseReport && DefenseReport.Read(session).Held,"undo renewed siege");
                await Click(213,869);
                await RoundTrip(Page.Battle);
                await Click(1650,750);
                await Joy(JoyButton.A);
                await Press(Key.Enter);
                Require(Battle.Current is {Day:1,Phase:BattlePhase.SelectUnit,Friendly.Units.Count:2},
                    "control after second deployment");
                await Click(978,534);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:0},"first click after deployment");
                await Press(Key.Enter);
                for(int i=0;i<6;i++) await Press(Key.Left);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,CursorX:15,CursorY:9},"leave fort");
                for(int i=0;i<2;i++)
                {
                    await Press(Key.Enter);
                    await Joy(JoyButton.Y);
                    Require(status.Text.Contains("城寨无人驻守"),"empty fort warning");
                    if(i==1) await CaptureDefense("defense-empty");
                    await Click(1670,750);
                }
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Outcome:DefenseOutcome.FortTaken,FriendlyLoss:0,FriendlyOfficersLost:0},"fort captured");
                await CaptureDefense("defense-fort");
                await RoundTrip(Page.DefenseReport);
                await Press(Key.Enter);
                Require(DefenseReport.Read(session) is {Eliminated:true,Outcome:DefenseOutcome.FortTaken},
                    "eliminated after fort capture");
                foreach(int delay in new[]{60,240})
                {
                    LoadProgress(Path.Combine(BaseDir,"local","test",$"defense-wait{delay}.bwh"));
                    await Frame();
                    Require(page==Page.DefenseReport && DefenseReport.Read(session).Held,"delayed report");
                    await Click(213,869);
                    if(delay==60)
                    {
                        Require(page==Page.CityReport && CityReport.Read(session)==new CityReport(2,1,null),
                            "unrest after holding city");
                        await Press(Key.Enter);
                    }
                    Require(page==Page.Map && selectedCity==2 &&
                        Calendar.Read(session.Memory(0))==new Calendar(194,6,0,3),"map after holding city");
                    if(delay==240) await CaptureDefense("defense-june");
                    await Press(Key.E);
                    Require(page==Page.Record && recordOrder?.Orders==3,"orders available after defense");
                    await Joy(JoyButton.B);
                    Require(page==Page.Map && selectedCity==2,"cancel order after defense");
                }
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-yanzhou.bwh"));
                await Frame();
                Require(Battle.Current is {Phase:BattlePhase.Arrival,Friendly.City:11},"Yanzhou deployment");
                for(int i=0;i<4;i++) await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Day:1},"control in Yanzhou");
                await Click(1750,336);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:1},"Yu Jin commands");
                await Click(1770,846);
                Require(Battle.Current is {Phase:BattlePhase.RetreatChoice,RetreatIndex:0,RetreatChoices.Count:2},
                    "two withdrawal destinations");
                await CaptureDefense("defense-routes");
                await Joy(JoyButton.B);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"cancel withdrawal routes");
                await Press(Key.Enter);
                await Press(Key.R);
                await Press(Key.Right);
                Require(Battle.Current.RetreatIndex==1,"Xuzhou by keyboard");
                await RoundTrip(Page.Battle);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.Retreat,RetreatIndex:1},"confirm neutral city");
                await CaptureDefense("defense-neutral");
                await Press(Key.Escape);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Friendly.Troops:2500},"cancel final withdrawal");
                await Press(Key.Enter);
                await Joy(JoyButton.RightShoulder);
                await Click(1770,327);
                Require(Battle.Current is {Phase:BattlePhase.Retreat,RetreatIndex:1},"Xuzhou by mouse");
                await Press(Key.F8);
                Require(Battle.Current is {Phase:BattlePhase.RetreatChoice,RetreatIndex:0},"undo route in one step");
                var point=Pin(City.ReadOpening(Rom,session.Memory(0))[10],16,122,1440);
                await Click((int)point.X,(int)point.Y);
                Require(Battle.Current is {Phase:BattlePhase.Retreat,RetreatIndex:1},"Xuzhou on map");
                await RoundTrip(Page.Battle);
                await Click(1650,750);
                Require(Battle.Current.Friendly.Troops==1800 && City.ReadOpening(Rom,session.Memory(0))[10] is
                    {Owner:1,Officers:1,Soldiers:700},"occupy Xuzhou");
                await Press(Key.F8);
                Require(Battle.Current.Phase==BattlePhase.Retreat && City.ReadOpening(Rom,session.Memory(0))[10].Owner==-1,
                    "undo new ownership");
                await Joy(JoyButton.B);
                await Press(Key.Enter);
                await Press(Key.R);
                await Joy(JoyButton.DpadRight);
                Require(Battle.Current.RetreatIndex==1,"controller change route");
                await Joy(JoyButton.DpadLeft);
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Friendly.Troops:1800} &&
                    DomesticOrder.Officers(session.Memory(0),14)[4] is {Id:5,Troops:700},"return to Yuzhou");
                await Click(1750,336);
                Require(Battle.Current.ActiveSlot==2,"select Xiahou Dun after withdrawal");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-yanzhou.bwh"));
                await Frame();
                for(int i=0;i<5;i++) await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:0},"Cao Cao commands");
                await Click(1742,845);
                await Click(1596,328);
                Require(Battle.Current is {Phase:BattlePhase.Retreat,RetreatIndex:0},"commander to Yuzhou");
                await CaptureDefense("defense-commander");
                await Press(Key.Enter);
                Require(page==Page.DefenseReport && DefenseReport.Read(session).Destination==14,"abandon Yanzhou");
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(page==Page.Regroup && Regroup.Read(session).Choosing,"regroup menu");
                await CaptureDefense("defense-regroup");
                await RoundTrip(Page.Regroup);
                await Click(1612,722);
                Require(Regroup.Read(session).Target==Regroup.Disperse,"disperse option");
                await Joy(JoyButton.A);
                Require(Regroup.Read(session).Marked.Count==1,"select guard");
                await Joy(JoyButton.B);
                Require(Regroup.Read(session).Choosing,"unmark and change destination");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-regroup.bwh"));
                await Frame();
                await Press(Key.Enter);
                Require(Regroup.Read(session).Target==14,"keyboard choose Yuzhou");
                await Click(237,310);
                Require(Regroup.Read(session).Marked.Count==1,"pick Yu Jin");
                await CaptureDefense("defense-batch");
                await RoundTrip(Page.Regroup);
                await Click(1649,747);
                Require(Regroup.Read(session) is {Choosing:true,Officers.Count:1},"split force");
                await Press(Key.F8);
                Require(Regroup.Read(session) is {Target:14,Marked.Count:1,Officers.Count:2},"undo first batch");
                await Joy(JoyButton.DpadRight);
                await Joy(JoyButton.A);
                Require(Regroup.Read(session).Marked.Count==2,"select both guards");
                await Joy(JoyButton.DpadDown);
                await Joy(JoyButton.A);
                Require(page==Page.Map && selectedCity==14 && City.ReadOpening(Rom,session.Memory(0))[14].Officers==7,
                    "surviving city after withdrawal");
                await CaptureDefense("defense-yuzhou");
                await Press(Key.F8);
                Require(Regroup.Read(session) is {Target:14,Marked.Count:2},"undo whole batch");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-disengage.bwh"));
                await Frame();
                Require(Battle.Current is {Phase:BattlePhase.Withdrawal,EnemyWithdrawing:true},"enemy disengages");
                await CaptureDefense("defense-disengage");
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.EnemyRetreat,EnemyRetreatCity:16},"enemy regroups");
                await Click(1660,750);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Day:7,Friendly.Troops:2484},"keep Yanzhou");
                await Press(Key.Enter);
                await Joy(JoyButton.Y);
                await Press(Key.Enter);
                Require(Battle.Current is {Phase:BattlePhase.EnemyTactic,Day:8,EnemySlot:10} &&
                    panel.GetChildren().OfType<Label>().Any(label=>label.Text=="黄盖施计") &&
                    ShowsPortrait("黄盖"),
                    "Huang Gai casts after Cheng Pu leaves");
                await CaptureDefense("defense-huang-gai");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-huang-duel.bwh"));
                await Frame();
                await Press(Key.Enter);
                await Joy(JoyButton.A);
                Require(Battle.Current.Duel is {Step:DuelStep.Impact,FriendlyHit:true,Damage:2,FriendlyHealth:68},
                    "Huang Gai strikes first");
                await Press(Key.Enter);
                Require(Battle.Current.Duel is {Step:DuelStep.Choice,Choice:0},"Cao Cao can respond");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-huang-fallen.bwh"));
                await Frame();
                await RoundTrip(Page.Battle);
                await Click(1700,986);
                Require(page==Page.DefenseReport && DefenseReport.Read(session).Growth==new OfficerGrowth(131,84,86) &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="黄盖") &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="战死") &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("84 → 86")),"power on the report");
                await CaptureDefense("defense-growth");
                await Press(Key.F8);
                Require(page==Page.Battle && Battle.Current.AttackerDefeated,"undo growth");
                await Joy(JoyButton.A);
                await RoundTrip(Page.DefenseReport);
                await Click(231,865);
                Require(page==Page.Map && selectedCity==11 && session.Memory(0)[0x3c1+12*131]==86,
                    "return to Yanzhou with power");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-cao-fallen.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                Require(page==Page.DefenseReport && DefenseReport.Read(session).RemainingOfficers==2,"loss with guards");
                await Click(233,865);
                Require(Regroup.Read(session).NeedsSuccessor,"withdraw before succession");
                await Press(Key.Enter);
                await Click(253,306);
                await Click(610,306);
                await Click(1654,750);
                Require(page==Page.Succession && Succession.Read(session).Stage==SuccessionStage.Loss,"ruler fallen");
                await Press(Key.F8);
                Require(Regroup.Read(session) is {NeedsSuccessor:true,Marked.Count:2},"undo to guards");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-heir.bwh"));
                await Frame();
                await Press(Key.Enter);
                await RoundTrip(Page.Succession);
                await Click(180,308);
                Require(Succession.Read(session).Officers.Length==6,"six candidates");
                foreach(string name in new[]{"曹仁","曹洪","夏侯渊","于禁"})
                    Require(ShowsPortrait(name),name);
                await CaptureDefense("defense-candidates");
                await Joy(JoyButton.A);
                await Joy(JoyButton.B);
                Require(Succession.Read(session).Stage==SuccessionStage.Officer,"decline nomination");
                await Click(230,510);
                Require(Succession.Read(session).Candidate==5,"choose Yu Jin");
                await RoundTrip(Page.Succession);
                await Press(Key.Enter);
                Require(Succession.Read(session).Stage==SuccessionStage.Elected,"elect Yu Jin");
                await CaptureDefense("defense-elected");
                await Joy(JoyButton.A);
                Require(page==Page.Map && selectedCity==14 && Opening.Roster(session.Memory(0))[1].Name=="于禁",
                    "new ruler at Yuzhou");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-heir-attack-10.bwh"));
                await Frame();
                Require(Battle.Current.Phase==BattlePhase.Arrival &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="夏侯惇"),"new ruler in the field");
                await CaptureDefense("defense-xuzhou");
                await Click(1650,752);
                await Press(Key.Enter);
                // The UI must hand off on exactly the same frame as a single controller confirmation.
                var deploymentStart=SaveSlot.Pack(session);
                Battle.Place();
                long firstCommand=session.Frame;
                var deployedWork=session.Memory();
                var deployedRam=session.Memory(0);
                SaveSlot.Load(session,deploymentStart);
                await Joy(JoyButton.A);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Mobility:16,Day:1,EnemyTurn:false} &&
                    session.Frame==firstCommand && deployedWork.AsSpan().SequenceEqual(session.Memory()) &&
                    deployedRam.AsSpan().SequenceEqual(session.Memory(0)),"AI finishes moving before first command");
                GD.Print($"BWH_XUZHOU_CONTROL {firstCommand}");
                await Press(Key.F8);
                Require(Battle.Current is {Phase:BattlePhase.Deployment,ActiveSlot:1},"undo final deployment");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-isolated-14.bwh"));
                await Frame();
                await Click(225,863);
                Require(page==Page.Map && selectedCity==14 && session.Memory(0)[0xf17]==26,"governor lost, ruler stays");
                await Press(Key.F8);
                Require(page==Page.DefenseReport && !DefenseReport.Read(session).RulerTrapped,"undo isolated loss");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-isolated-10.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                Require(page==Page.Succession && Succession.Read(session).Trapped &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="夏侯惇被困"),"trapped ruler");
                await CaptureDefense("defense-trapped");
                await RoundTrip(Page.Succession);
                await Press(Key.Enter);
                await Click(192,311);
                await Joy(JoyButton.A);
                await Click(242,862);
                await Press(Key.Enter);
                Require(page==Page.Map && selectedCity==14 && Opening.Roster(session.Memory(0))[1].Name=="曹仁",
                    "Cao Ren takes command in Yuzhou");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-exposed.bwh"));
                await Frame();
                Require(Battle.Current is {Day:6,Phase:BattlePhase.EndDay} &&
                    panel.GetChildren().OfType<Label>().Any(label=>label.Visible && label.Text=="城寨无人驻守"),
                    "exposed Yanzhou");
                await Press(Key.Enter);
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {NeedsRegroup:true,Outcome:DefenseOutcome.FortTaken,RemainingOfficers:3},"evacuate the fort");
                await CaptureDefense("defense-evacuate");
                await RoundTrip(Page.DefenseReport);
                await Click(236,864);
                Require(page==Page.Regroup && Regroup.Read(session).CommanderPending,"choose for the commander");
                await CaptureDefense("defense-all-guards");
                await Click(1654,720);
                var disperseFrame=session.Frame;
                await Click(241,302);
                Require(session.Frame==disperseFrame && Regroup.Read(session) is
                    {Target:Regroup.Disperse,Marked.Count:0},"cannot disperse Cao Cao");
                await Joy(JoyButton.B);
                Require(Regroup.Read(session) is {Choosing:true,CommanderPending:true},"cancel dispersal");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-all-guards.bwh"));
                await Frame();
                await Joy(JoyButton.A);
                await Click(618,306);
                Require(Regroup.Read(session) is {Target:14,CommanderPending:true,Marked.Count:1},"Yu Jin first");
                await RoundTrip(Page.Regroup);
                await Click(1654,750);
                Require(Regroup.Read(session) is {Choosing:true,CommanderPending:true,Officers.Count:2},
                    "commander stays with guards");
                await Press(Key.Enter);
                await Click(273,310);
                await Click(611,310);
                Require(Regroup.Read(session) is {Target:14,CommanderPending:true,Marked.Count:2},"send ruler and guard");
                await CaptureDefense("defense-chief-last");
                await Click(1654,750);
                Require(page==Page.Map && selectedCity==14 && City.ReadOpening(Rom,session.Memory(0))[14] is
                    {Officers:7,Gold:1271,Rice:1086,Soldiers:5800},"supplies returned with commander");
                await Press(Key.F8);
                Require(page==Page.Regroup && Regroup.Read(session) is {CommanderPending:true,Marked.Count:2},
                    "undo evacuation");
                LoadProgress(Path.Combine(BaseDir,"local","test","defense-fallen.bwh"));
                await Frame();
                Require(Battle.Current is {Day:24,Phase:BattlePhase.Fallen,ActiveSlot:0},"last stand");
                await Click(1700,986);
                Require(page==Page.DefenseReport && DefenseReport.Read(session) is
                    {Eliminated:false,FriendlyLoss:1890,EnemyLoss:2111},"loss report");
                await CaptureDefense("defense-loss");
                await RoundTrip(Page.DefenseReport);
                await Joy(JoyButton.A);
                Require(page==Page.DefenseReport && DefenseReport.Read(session).Eliminated,"end of campaign");
                await CaptureDefense("defense-end");
                await Press(Key.F8);
                Require(!DefenseReport.Read(session).Eliminated,"undo city capture");
                await Click(213,869);
                Require(DefenseReport.Read(session).Eliminated,"capture replay");
                await RoundTrip(Page.DefenseReport);
                await Press(Key.Enter);
                Require(archive!=null && overlay==Overlay.ReportQuit,"return confirmation");
                await Joy(JoyButton.B);
                Require(archive==null && DefenseReport.Read(session).Eliminated,"remain on report");
                await Click(220,868);
                await Click(839,799);
                Require(page==Page.Title && session==null,"back to title");
                GD.Print("BWH_DEFENSE_INPUT_OK");
                Finish();
                return;
            }
            if (campaign)
            {
                LoadProgress(Path.Combine(BaseDir,"local","test","may-check.bwh"));
                await Frame();
                Require(page==Page.Map && session!.Frame==281426,"193 May");
                await Press(Key.E);
                await Click(1660,897);
                Require(page==Page.CityReport && CityReport.Read(session!)==new CityReport(2,1,null),"population loss");
                await Press(Key.F8);
                Require(page==Page.Record && recordOrder?.Orders==3,"undo to May");
                await Joy(JoyButton.A);
                await RoundTrip(Page.CityReport);
                await Click(224,799);
                Require(page==Page.Map && Calendar.Read(session!.Memory(0))==new Calendar(193,6,0,3),"193 June");
                await Press(Key.F8);
                Require(page==Page.CityReport && CityReport.Read(session!)==new CityReport(2,1,null),"undo to full report");
                await Joy(JoyButton.A);
                Require(page==Page.Map && City.ReadOpening(Rom,session!.Memory(0))[2].Population==19700,"resume");
                GD.Print("BWH_CAMPAIGN_INPUT_OK");
                Finish();
                return;
            }
            if (commerce)
            {
                Start(); Confirm(); ShowMap(2);
                var start=session!.Memory(0);
                await Frame();
                await Click(1782,771);
                Require(page==Page.Market && market?.Rate==86 && market.Limit==164,"open market");
                await Click(501,658);
                Require(tradeRice==82,"market half limit");
                await Click(105,658);
                Require(tradeRice==0,"market clear");
                await Click(849,618);
                Require(tradeRice==100,"choose 100 rice");
                await RoundTrip(Page.Market);
                await Click(211,825);
                Require(page==Page.MarketReview && market?.Price==116,"buy quote");
                await RoundTrip(Page.MarketReview);
                await Press(Key.Enter);
                Require(page==Page.Map && City.ReadOpening(Rom,session.Memory(0))[2].Gold==74,"purchase");
                await Press(Key.F8);
                Require(page==Page.MarketReview && market?.Quantity==100,"undo purchase");
                await Joy(JoyButton.B);
                Require(page==Page.Market && tradeRice==100,"edit trade");
                await Press(Key.Escape);
                Require(page==Page.Map && start.AsSpan().SequenceEqual(session.Memory(0)),"cancel trade");
                await Press(Key.G);
                await Joy(JoyButton.DpadRight);
                await Joy(JoyButton.A);
                Require(page==Page.Market && market?.Sell==true,"switch to sell");
                await Click(628,618);
                await Click(208,828);
                Require(page==Page.MarketReview && market?.Price==0,"zero sale warning");
                await Joy(JoyButton.A);
                Require(page==Page.Market && tradeRice==1,"safer default focus");
                await Joy(JoyButton.B);
                await Joy(JoyButton.X);
                Require(page==Page.Market && market?.Sell==false,"controller shortcut");
                await Press(Key.Escape);
                Title(); Start(); Choose(6); Confirm(); ShowMap(12);
                Orders(Investment.Search); Quote(0); ExecuteOrder();
                await Frame();
                await Click(1660,849);
                Require(page==Page.Order && session.Memory(0)[0x190]==2,"search treasure");
                await Press(Key.Escape);
                await Click(1570,954);
                Require(page==Page.Dispatch && destination==8,"route to Changan");
                await Click(624,760);
                Require(sendTreasures==1,"set treasure");
                await RoundTrip(Page.Dispatch);
                await Click(250,872);
                Require(page==Page.DispatchReview && transfer?.Treasures==1,"review cargo");
                await RoundTrip(Page.DispatchReview);
                await Joy(JoyButton.A);
                Require(page==Page.Map && session.Memory(0)[0x190]==1 && session.Memory(0)[0x110]==1,"treasure sent");
                await Press(Key.F8);
                await Joy(JoyButton.B);
                Require(page==Page.Dispatch && sendTreasures==1 && session.Memory(0)[0x190]==2,"undo cargo");
                GD.Print("BWH_MARKET_INPUT_OK");
                Finish();
                return;
            }
            if (load)
            {
                await Click(300,625);
                await Click(930,477);
                Require(archive!=null && session==null,"archive from title");
                await Click(1536,254);
                Require(page==Page.Allocate && requested==2 && recruitment?.Troops(1)==800,"restore troop allocation");
                var work=session!.Memory();
                var ram=session.Memory(0);
                await Click(1640,888);
                Require(page==Page.Map && history.Count==1,"commit after restart");
                var committed=session.Memory(0);
                await Joy(JoyButton.Start);
                Require(archive!=null,"controller archive");
                await Click(930,477);
                await Click(406,830);
                Require(page==Page.Allocate && history.Count==0 && work.AsSpan().SequenceEqual(session.Memory()) &&
                    ram.AsSpan().SequenceEqual(session.Memory(0)),"rewind recruitment");
                await Click(1640,888);
                Require(page==Page.Map && committed.AsSpan().SequenceEqual(session.Memory(0)),"replayed confirmation");
                await Press(Key.F8);
                await Joy(JoyButton.B);
                Require(page==Page.Military && session.Memory(0)[0xf05]==3,"cancel after rewind");
                GD.Print("BWH_DRAFT_LOAD_OK");
                Finish();
                return;
            }

            Start(); Choose(2); Confirm(); ShowMap(20);
            var initial=session!.Memory(0);
            await Frame();
            await Click(1580,768);
            await Click(1770,172);
            Require(page==Page.Order && investment==Investment.Search,"search by mouse");
            await Click(1070,419);
            await RoundTrip(Page.Review);
            await Joy(JoyButton.A);
            Require(page==Page.Search && pending?.Report?.Candidate?.Id==233 && pending.Report.Fee==57 &&
                panel.GetChildren().OfType<Label>().Any(l=>l.Text=="吕范"),"candidate");
            await RoundTrip(Page.Search);
            await Press(Key.Enter);
            Require(page==Page.Order && session.Memory(0)[0x294]==233 &&
                City.ReadOpening(Rom,session.Memory(0))[20].Gold==233,"hire");
            await Press(Key.F8);
            Require(page==Page.Search && pending?.Report?.Candidate?.Id==233,"rewind offer");
            await Joy(JoyButton.DpadRight);
            await Joy(JoyButton.A);
            Require(page==Page.Order && session.Memory(0)[0x294]==255 &&
                City.ReadOpening(Rom,session.Memory(0))[20].Gold==290,"decline");
            await Press(Key.F8);
            await Click(1110,849);
            Require(page==Page.Order && initial.AsSpan().SequenceEqual(session.Memory(0)),"cancel search");
            await Frame();
            Title(); Start(); Choose(1); Confirm(); ShowMap(11);
            var original=session!.Memory(0);
            await Frame();
            await Click(1590,768);
            await Click(1590,173);
            Require(page==Page.Order && investment==Investment.DisasterDefense,"disaster prevention");
            await Click(1070,419);
            await RoundTrip(Page.Review);
            await Click(1690,960);
            Require(page==Page.Order && session.Memory(0)[11*32+10]>original[11*32+10],"prevent disaster");
            await Press(Key.F8);
            await Press(Key.Escape);
            await Joy(JoyButton.DpadRight);
            await Joy(JoyButton.A);
            Require(page==Page.Order && investment==Investment.Search,"controller search");
            await Click(1070,419);
            await Press(Key.Enter);
            Require(page==Page.Search && pending?.Report?.Gold==91,"gold discovery");
            await RoundTrip(Page.Search);
            await Click(1660,849);
            Require(page==Page.Order && City.ReadOpening(Rom,session.Memory(0))[11].Gold==311,"gold gain");
            await Press(Key.F8);
            await Joy(JoyButton.B);
            await Press(Key.Escape);
            Require(page==Page.Map && original.AsSpan().SequenceEqual(session.Memory(0)),"rewind discovery");
            await Click(1760,1030);
            Require(page==Page.Record && recordOrder?.Orders==3,"month by mouse");
            await Joy(JoyButton.B);
            Require(page==Page.Map && original.AsSpan().SequenceEqual(session.Memory(0)),"cancel month");
            await Press(Key.E);
            await RoundTrip(Page.Record);
            await Click(1300,897);
            Require(page==Page.Map && history.Count==1 &&
                Calendar.Read(session.Memory(0))==new Calendar(189,1,1,2),"one record");
            await Joy(JoyButton.Y);
            Require(page==Page.Record && recordOrder?.Orders==2,"month by controller");
            await Joy(JoyButton.A);
            Require(page==Page.Map && history.Count==2 && status.Text.StartsWith("月报") &&
                Calendar.Read(session.Memory(0))==new Calendar(189,2,1,3),"finish month");
            var february=session.Memory(0);
            await Press(Key.F8);
            Require(page==Page.Record && recordOrder?.Orders==2 && history.Count==1,"rewind month");
            await Press(Key.Enter);
            Require(page==Page.Map && february.AsSpan().SequenceEqual(session.Memory(0)),"replay month");
            await Press(Key.F9);
            await Press(Key.Escape);
            Require(page==Page.Map && history.Count==0 && original.AsSpan().SequenceEqual(session.Memory(0)),
                "native records leave manual slot unchanged");
            Orders(Investment.Industry);
            await RoundTrip(Page.Order);
            Quote(1);
            await RoundTrip(Page.Review);
            await Click(1690,960);
            Require(page==Page.Order && history.Count==1,"execute investment");
            await Press(Key.F8);
            Require(page==Page.Review && pending!=null,"undo investment");
            await Press(Key.Escape);
            Require(page==Page.Order && original.AsSpan().SequenceEqual(session.Memory(0)),"cancel investment");
            ShowMap(11);
            BeginDispatch();
            sendGold=10; sendRice=1;
            movingRows.Add(1); relocate=true;
            Dispatch(1);
            await RoundTrip(Page.Dispatch);
            ReviewDispatch();
            await RoundTrip(Page.DispatchReview);
            await Joy(JoyButton.B);
            Require(relocate && movingRows.SetEquals([1]) && sendGold==10,"move roster and supply draft");
            relocate=false; Dispatch(); ReviewDispatch();
            await RoundTrip(Page.DispatchReview);
            await Press(Key.Escape);
            ShowMap(11,true);
            await RoundTrip(Page.Target);
            BeginMarch(4);
            await RoundTrip(Page.March);
            marchRows.UnionWith([1,2]); commander=1;
            marchGold=10; marchRice=100;
            MarchRoster(2*commander);
            await RoundTrip(Page.March);
            ReviewMarch();
            await RoundTrip(Page.MarchReview);
            ExecuteMarch();
            Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Arrival,"march from draft");
            await Joy(JoyButton.A);
            Require(Battle.Current.Phase==BattlePhase.Deployment,"deploy");
            await Press(Key.F8);
            Require(Battle.Current.Phase==BattlePhase.Arrival,"rewind battle");
            await Joy(JoyButton.Start);
            await Click(930,477);
            Require(archive!=null,"battle archive");
            await Click(402,830);
            Require(page==Page.MarchReview && expedition?.Troops==1500,"rewind battle to draft");
            await Press(Key.Escape);
            Require(page==Page.March && session.Memory(0).AsSpan().SequenceEqual(original),"rollback restored march");
            ShowMap(11); Military(2);
            await RoundTrip(Page.Military);
            PrepareRecruitment();
            AdjustTroops(1,true,3);
            Require(page==Page.Allocate && recruitment?.Troops(1)==800,"allocate 100");
            await Press(Key.Tab);
            Require(archive!=null,"keyboard archive");
            await Joy(JoyButton.B);
            Require(archive==null && page==Page.Allocate,"cancel archive");
            await Click(1740,70);
            await Click(930,477);
            await Click(1305,254);
            Require(archive==null && GameSave.Inspect(FileFor(0)).Draft==DraftPage.Allocate,"mouse save to slot 1");
            GD.Print("BWH_DRAFT_SAVE_OK");
            Finish();
        }
        catch(Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }
}
