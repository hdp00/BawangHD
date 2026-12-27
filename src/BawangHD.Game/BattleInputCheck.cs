using Godot;
using BawangHD;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using File = System.IO.File;

public partial class Main
{
    bool ReportShows(params string[] expected)
    {
        if(archive==null || overlay!=Overlay.BattleReport) return false;
        var labels=panel.GetChildren().OfType<Label>().Select(l=>l.Text).ToArray();
        return expected.All(text=>labels.Any(l=>l.Contains(text)));
    }

    static void AdvanceToDefense(BattleController b)
    {
        for(int day=2;day<=6;day++)
        {
            if (day>2) b.Select();
            b.PrepareEndDay();
            b.ConfirmEndDay();
        }
    }

    static void ApproachFort(BattleController b)
    {
        b.PrepareEndDay(); b.ConfirmEndDay();
        b.PointAt(13,14); b.Select(); b.StartMove();
        for(int i=0;i<3;i++) b.Nudge(Pad.Right);
        b.FinishMove(); b.Select(); b.OpenTactics();
        b.TacticCursor(Pad.Up); b.TacticCursor(Pad.Right); b.AimTactic();
        b.PointAt(20,14); b.TargetTactic(); b.ResolveTactic(); b.DismissTactic();
        b.Select(); b.PrepareEndDay(); b.ConfirmEndDay();
    }

    static void FightForJizhou(BattleController b)
    {
        b.PointAt(16,14); b.Select(); b.StartMove(); b.Nudge(Pad.Down);
        for(int i=0;i<4;i++) b.Nudge(Pad.Right);
        b.FinishMove(); b.Select(); b.Aim(); b.Nudge(Pad.Up); b.Engage();
        b.EnterFormation(); b.ChangeFormation(Pad.Right); b.ChangeFormation(Pad.Right);
        b.ConfirmFormation();
        for(int i=0;i<5;i++) b.FightRound();
        int choices=0;
        for(int step=0;step<32 && !b.Current.CommanderDefeated;step++)
        {
            if (b.Current.Duel!.Step==DuelStep.Choice && ++choices>2) b.DuelCursor(Pad.Down);
            b.ContinueDuel();
        }
        if (!b.Current.CommanderDefeated) throw new InvalidDataException("未能复现冀州胜利。");
    }

    Task ClickDuelForCheck(Func<int,int,Task> click,string label)
    {
        var hit=buttons.Single(button=>button.Visible && button.Text==label).GetGlobalRect();
        if(hit.Position.Y<909 || hit.End.Y>1080 || hit.Position.X<0 || hit.End.X>1920)
            throw new InvalidDataException("单挑按钮越界 "+label+" "+hit);
        var center=hit.GetCenter();
        return click((int)center.X,(int)center.Y);
    }

    async void TestBattleInputs(bool resume,string? scenario=null)
    {
        try
        {
            var tree=GetTree();
            async Task Frame()
            {
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                if(page==Page.Round) FinishRoundForCheck();
            }
            void Pump(InputEvent input)=>GetViewport().PushInput(input,true);
            async Task Click(int x,int y)
            {
                var p=new Vector2(x,y);
                Pump(new InputEventMouseMotion { Position=p,GlobalPosition=p });
                foreach(bool down in new[]{true,false})
                    Pump(new InputEventMouseButton { Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=down });
                await Frame();
            }
            Task ClickButton(Button button)
            {
                var center=button.GetGlobalRect().GetCenter();
                return Click((int)center.X,(int)center.Y);
            }
            async Task Press(Key key)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventKey {Keycode=key,Pressed=down});
                await Frame();
            }
            async Task GovernCity()
            {
                var button=buttons.Find(b=>b.Text=="内政" && !b.Disabled)
                    ?? throw new InvalidDataException("战后未找到内政入口。");
                var center=button.GetGlobalRect().GetCenter();
                await Click((int)center.X,(int)center.Y);
            }
            async Task PadPress(JoyButton button)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventJoypadButton {Device=0,ButtonIndex=button,Pressed=down});
                await Frame();
            }
            void Require(bool ok,string step)
            {
                if (!ok) throw new InvalidDataException($"Battle GUI failed at {step} ({page}, {status.Text})");
            }
            async Task SendSurvivorHome()
            {
                Require(page==Page.Regroup && Regroup.Read(session!) is {Attacking:true,Officers.Count:1},"survivor");
                await Press(Key.Enter);
                Require(archive==null && Regroup.Read(session!).Choosing,"continue from report");
                await PadPress(JoyButton.A);
                await Click(240,309);
                await Click(1670,750);
                Require(page==Page.Map && selectedCity==11 && ReportShows("撤离完成","撤至兖州"),"survivor home");
                await PadPress(JoyButton.A);
                Require(archive==null,"resume after withdrawal");
            }
            await Frame();
            if(scenario=="--deployment-input-test")
            {
                Start(); Choose(1); Confirm(); ShowMap(11);
                using var attack=new ExpeditionOrder(session!,Rom,4,[1,2],1,10,100);
                attack.Confirm();
                ShowBattle();
                await Frame();
                await PadPress(JoyButton.A);
                const int cell=TacticalChart.Cell;
                Task Pick(int x,int y)=>Click(ChartX+x*cell+cell/2,ChartY+BattleTerrain.Row(y)*cell+cell/2);
                Require(Battle.Current is {Phase:BattlePhase.Deployment,CursorX:2,CursorY:16},"automatic position");
                long before=session!.Frame;
                await Pick(12,13);
                Require(session.Frame==before,"outside zone");
                await Pick(9,13);
                Require(Battle.Current is {ActiveSlot:10,CursorX:9,CursorY:13},"cross row gap");
                await Press(Key.Left);
                Require(Battle.Current is {CursorX:8,CursorY:13},"fine adjustment");
                await Pick(8,13);
                Require(Battle.Current is {Phase:BattlePhase.Deployment,ActiveSlot:10},"repeat click never deploys");
                await Click(1681,756);
                Require(Battle.Current is {ActiveSlot:11,CursorX:2,CursorY:16},"reuse vacated position");
                Require(panel.GetChildren().OfType<Label>().Any(l=>l.Text=="已布阵　1 / 2 队"),"only confirmed units count");
                await CaptureForCheck("attack-placement");
                before=session.Frame;
                await Pick(8,13);
                Require(session.Frame==before,"occupied position");
                await PadPress(JoyButton.A);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"finish deployment");
                await Pick(8,13);
                await Press(Key.E);
                Require(Battle.Current.Phase==BattlePhase.EndDay &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text=="我军　米 100 → 94"),"daily rice forecast");
                await CaptureForCheck("deployment-rations");
                await PadPress(JoyButton.B);
                Require(Battle.Current is {Phase:BattlePhase.SelectUnit,Attack.Rice:100},"cancel without consuming rice");
                GD.Print("BWH_DEPLOYMENT_INPUT_OK");
                Finish();
                return;
            }
            if(scenario=="--routes-input-test")
            {
                Start(); Choose(1); Confirm(); ShowMap(11);
                using var march=new ExpeditionOrder(session!,Rom,12,[1,2],1,10,100);
                march.Confirm();
                var battle=Battle;
                battle.StartDeployment(); battle.Place(); battle.Place();
                var leader=battle.Current.Attack.Units[0];
                var wing=battle.Current.Attack.Units[1];
                battle.PointAt(leader.X,leader.Y);
                battle.Select();
                ShowBattle();
                await Frame();
                await Press(Key.R);
                var routes=battle.Current.RetreatChoices;
                int empty=routes.ToList().FindIndex(r=>r.Neutral);
                Require(battle.Current.Phase==BattlePhase.RetreatChoice && empty>=0,"open neutral route");
                await CaptureForCheck("attack-routes");
                await PadPress(JoyButton.B);
                Require(battle.Current.Phase==BattlePhase.SelectUnit,"cancel route");
                await Press(Key.Enter);
                await PadPress(JoyButton.RightShoulder);
                await Click(1584+empty%2*192,330+empty/2*73);
                Require(battle.Current is {Phase:BattlePhase.Retreat,ActiveSlot:10} &&
                    battle.Current.RetreatIndex==empty,$"confirm route {battle.Current.ActiveSlot} / {battle.Current.RetreatIndex} vs {empty}");
                Require(battle.Current.Followers==1 && battle.Current.SeatsAfterCommander==routes.Sum(r=>10-r.Officers)-1 &&
                    panel.GetChildren().OfType<Label>().Any(l=>l.Text.StartsWith("余部 1 将")),"room after retreat");
                await CaptureForCheck("retreat-space");
                await Press(Key.Enter);
                Require(page==Page.Regroup && ReportShows("出征战败","撤至"+City.NameOf(routes[empty].City),
                    OfficerName(leader.Officer),"待撤"),"assign remaining officers");
                await CaptureForCheck("battle-report-retreat");
                await PadPress(JoyButton.B);
                await Press(Key.F5);
                await Press(Key.F9);
                Require(page==Page.Regroup && battleRecord?.People[leader.Officer].Destination==routes[empty].City,
                    "retain confirmed commander destination through save and load");
                var group=Regroup.Read(session!);
                int origin=group.Routes.ToList().FindIndex(r=>r.City==11);
                Require(origin>=0 && group.Officers.Count==1 && group.Officers[0].Id==wing.Officer,"garrison");
                await Click(1584+origin%2*192,325+origin/2*78);
                await Click(240,309);
                await Click(1670,750);
                var data=session!.Memory(0);
                int city=routes[empty].City;
                Require(page==Page.Map && data[city*32]==data[11*32] &&
                    data.AsSpan(city*32+17,10).Contains(leader.Officer) &&
                    data.AsSpan(11*32+17,10).Contains(wing.Officer),"split across cities");
                Require(ReportShows("撤至"+City.NameOf(city),"撤至兖州",OfficerName(leader.Officer),
                    OfficerName(wing.Officer),$"{leader.Troops:N0} 兵",$"{wing.Troops:N0} 兵"),"confirm separate destinations");
                await CaptureForCheck("battle-report-routes");
                await Press(Key.Enter);
                GD.Print("BWH_ROUTES_INPUT_OK");
                Finish();
                return;
            }
            if (scenario!=null)
            {
                Start(); Choose(1); Confirm(); ShowMap(11);
                using var march=new ExpeditionOrder(session!,Rom,4,[1,2],1,10,100);
                march.Confirm();
                var b=Battle;
                b.StartDeployment(); b.Place(); b.Place();
                b.Select(); b.StartMove();
                b.Nudge(Pad.Right); b.Nudge(Pad.Right); b.Nudge(Pad.Up);
                b.FinishMove(); b.Select(); b.PrepareEndDay(); b.ConfirmEndDay();
                b.PointAt(13,17); b.Select(); b.StartMove();
                b.Nudge(Pad.Up); b.Nudge(Pad.Up);
                if(scenario=="--melee-input-test")
                {
                    var marchState=SaveSlot.Pack(session!);
                    ShowBattle();
                    await Frame();
                    int remaining=b.Current.Mobility;
                    await CaptureForCheck("melee-approach");
                    await Click(626,710);
                    Require(marchState.AsSpan().SequenceEqual(SaveSlot.Pack(session!)),"enemy click does not commit a move");
                    await ClickButton(panel.GetNode<Button>("FinishMarch"));
                    Require(b.Current is {Phase:BattlePhase.Command,CursorX:13,CursorY:14} &&
                        b.Current.Mobility==remaining,"landing keeps the actor selected without attack");
                    await Press(Key.F8);
                    Require(b.Current.Phase==BattlePhase.Movement && marchState.AsSpan().SequenceEqual(SaveSlot.Pack(session!)),
                        "rewind approach as one gesture");
                }
                b.FinishMove();
                b.Select();
                if (scenario=="--melee-input-test")
                {
                    ShowBattle();
                    await Frame();
                    var before=b.Current;
                    Require(before.CanEngage(13,13),"legal target");
                    Pump(new InputEventMouseMotion { Position=new(626,710),GlobalPosition=new(626,710) });
                    await Frame();
                    Require(status.Text.Contains("点击选为攻击目标"),"adjacent enemy still discoverable on hover");
                    await Click(626,710);
                    Require(b.Current is {Phase:BattlePhase.Target,CursorX:13,CursorY:13} &&
                        b.Current.Mobility==before.Mobility,"aim directly without cost");
                    long aimed=session!.Frame;
                    foreach(bool down in new[]{true,false})
                        Pump(new InputEventMouseButton { ButtonIndex=MouseButton.Left,DoubleClick=down,Pressed=down,
                            Position=new(626,710),GlobalPosition=new(626,710) });
                    await Frame();
                    Require(b.Current.Phase==BattlePhase.Target && session.Frame==aimed,"double click cannot issue an attack");
                    await Click(626,710);
                    Require(session.Frame==aimed && panel.GetNode<Button>("AttackTarget").Position.X>=1490 &&
                        buttons.All(button=>button.Position.X>=1490),"repeated target clicks cannot attack or overlay the map");
                    await Click(670,710);
                    Require(aimed==session.Frame,"ignore diagonal");
                    await PadPress(JoyButton.B);
                    Require(b.Current.Phase==BattlePhase.SelectUnit && b.Current.Mobility==before.Mobility,"cancel target");
                    await Click(626,754);
                    Require(b.Current.Phase==BattlePhase.Command,"return to the acting unit");
                    await Press(Key.X);
                    Require(b.Current.Phase==BattlePhase.Target,"keyboard attack");
                    await Press(Key.Up);
                    Require(b.Current.CanEngage(b.Current.CursorX,b.Current.CursorY),"keyboard aim");
                    await CaptureForCheck("melee-target");
                    await PadPress(JoyButton.A);
                    Require(b.Current.Phase==BattlePhase.Formation && b.Current.Mobility==before.Mobility-2,"spend two once");
                    await Press(Key.F8);
                    Require(b.Current.Phase==BattlePhase.Target && b.Current.Mobility==before.Mobility,"rewind attack as one gesture");
                    await PadPress(JoyButton.B);
                    await Click(626,754);
                    var start=SaveSlot.Pack(session);
                    b.AimAt(13,13); b.Engage(); b.EnterFormation(); b.ChangeFormation(Pad.Right); b.ConfirmFormation();
                    var ordered=SaveSlot.Pack(session);
                    SaveSlot.Load(session,start);
                    await Click(626,710);
                    await ClickButton(panel.GetNode<Button>("AttackTarget"));
                    Require(b.Current.Phase==BattlePhase.Formation && b.Current.Mobility==before.Mobility-2,"direct to formation");
                    await CaptureForCheck("melee-formation");
                    Require(buttons.Count(button=>button.AccessibilityName.StartsWith("采用阵形"))==4 &&
                        buttons.All(button=>button.Text!="确认阵形"),"one control per formation");
                    await ClickButton(panel.GetNode<Button>("Formation1"));
                    Require(ordered.AsSpan().SequenceEqual(SaveSlot.Pack(session)),"same native orders and frame after three clicks");
                    var orderedFrame=session.Frame;
                    await ClickButton(buttons.Single(button=>button.Text=="执行军令"));
                    Require(session.Frame>orderedFrame,"execute on fourth click");
                    GD.Print("BWH_MELEE_INPUT_OK 4 clicks");
                    Finish();
                    return;
                }
                if (scenario=="--siege-input-test")
                {
                    ApproachFort(b);
                    ShowBattle();
                    Require(b.Current.Phase==BattlePhase.EnemyTactic,"enemy tactic prompt");
                    await Press(Key.F5);
                    await Click(1620,750);
                    Require(b.Current.EnemyEffect is { Id:0,Failed:true },"enemy fire");
                    await PadPress(JoyButton.A);
                    Require(b.Current.EnemySlot==2,"next enemy");
                    await Press(Key.F9);
                    Require(b.Current.EnemySlot==0 && !enemyBriefingRunning && enemyNotes.Count==0,
                        "restored enemy prompt is paused and clears the future");
                    for(int i=0;i<5;i++) await Press(Key.Enter);
                    Require(b.Current.EnemyEffect!=null && b.Current.EnemySlot==3,"third fire");
                    await Press(Key.F5);
                    await Click(1620,750);
                    Require(b.Current is {Day:4,Phase:BattlePhase.SelectUnit},"next day");
                    await Press(Key.F9);
                    Require(!enemyBriefingRunning && enemyNotes.Count==1,"restore the visible result without replaying it");
                    await PadPress(JoyButton.A);
                    await Press(Key.Right);
                    Require(b.Current.CursorX==3,"scroll settled");
                    await Press(Key.F9);
                    await Press(Key.Enter);
                    FightForJizhou(b);
                    ShowBattle();
                    await Press(Key.F5);
                    await ClickDuelForCheck(Click,"结算胜利");
                    Require(page==Page.Map && selectedCity==4 && ReportShows("攻下冀州","717","1,000","战死",
                        "袁绍","撤至青州","颜良、田丰、文丑"),"capture Jizhou");
                    await CaptureForCheck("battle-report-victory");
                    await Click(350,872);
                    Require(archive==null && status.Text.Contains("攻下冀州"),"dismiss report");
                    var victory=session!.Memory(0);
                    await Press(Key.F9);
                    Require(page==Page.Battle && b.Current.CommanderDefeated,"restore duel victory");
                    await PadPress(JoyButton.A);
                    Require(page==Page.Map && ReportShows("攻城告捷") && victory.AsSpan().SequenceEqual(session.Memory(0)),"replay victory");
                    await PadPress(JoyButton.A);
                    await Press(Key.F5);
                    await Press(Key.F9);
                    Require(page==Page.Map && selectedCity==4,"load new city");
                    await GovernCity();
                    Require(page==Page.Order,"govern new city");
                    GD.Print("BWH_SIEGE_INPUT_OK");
                    Finish();
                    return;
                }
                if (scenario=="--incoming-input-test")
                {
                    AdvanceToDefense(b);
                    ShowBattle();
                    Require(b.Current is {Phase:BattlePhase.Incoming,EnemyTurn:true,Day:6},"enemy contact");
                    await Press(Key.F5);
                    await Click(1630,746);
                    Require(b.Current is {Phase:BattlePhase.Formation,ActiveSlot:10,EnemySlot:1},"defend");
                    await PadPress(JoyButton.DpadRight);
                    await Press(Key.Enter);
                    Require(b.Current is {Phase:BattlePhase.Orders,Formation:1},"response formation");
                    await ClickButton(panel.GetNode<Button>(OrderButtonName(0,1)));
                    Require(b.Current.Clash!.Orders[0]==TroopOrder.FallBack,"responding orders");
                    await PadPress(JoyButton.A);
                    Require(b.Current.Phase==BattlePhase.Withdrawal,"back away");
                    await Press(Key.Enter);
                    Require(b.Current is {Phase:BattlePhase.Incoming,Mobility:12},"renewed enemy contact");
                    await Press(Key.F9);
                    Require(b.Current is {Phase:BattlePhase.Incoming,Mobility:14},"load enemy contact");
                    await PadPress(JoyButton.A);
                    await ClickButton(panel.GetNode<Button>("Formation0"));
                    Require(b.Current.Phase==BattlePhase.Orders,"select formation after loading incoming attack");
                    await Press(Key.Right);
                    await Press(Key.Enter);
                    await Click(1700,1005);
                    Require(b.Current.Clash?.FriendlyHealth==71,"defending losses");
                    await PadPress(JoyButton.A);
                    Require(b.Current is {Phase:BattlePhase.Incoming,Mobility:12},"another attack");
                    await Press(Key.F9);
                    await Press(Key.Enter);
                    await Press(Key.Enter);
                    await PadPress(JoyButton.A);
                    Require(b.Current.Phase==BattlePhase.Fallen,"lost commander");
                    await Press(Key.F5);
                    await Press(Key.Enter);
                    Require(page==Page.Regroup && ReportShows("战死","于禁","259","700","待撤"),"defeat report");
                    await CaptureForCheck("battle-report-defeat");
                    await Press(Key.F9);
                    Require(page==Page.Battle && b.Current.Phase==BattlePhase.Fallen,"restore outcome");
                    await Click(1700,1005);
                    Require(page==Page.Regroup && ReportShows("700","259"),"survivors");
                    await SendSurvivorHome();
                    GD.Print("BWH_INCOMING_INPUT_OK");
                    Finish();
                    return;
                }
                if (scenario=="--retreat-input-test")
                {
                    ShowBattle();
                    await Press(Key.R);
                    Require(b.Current is { Phase:BattlePhase.Retreat,ActiveSlot:11 },"retreat officer");
                    await PadPress(JoyButton.B);
                    Require(b.Current.Phase==BattlePhase.SelectUnit,"cancel retreat");
                    await Click(1568,331);
                    await Click(1777,844);
                    Require(b.Current is { Phase:BattlePhase.Retreat,ActiveSlot:10 },"retreat army");
                    await Click(1618,844);
                    await Click(1568,331);
                    await PadPress(JoyButton.RightShoulder);
                    Require(b.Current.Phase==BattlePhase.Retreat,"gamepad retreat");
                    await PadPress(JoyButton.A);
                    Require(page==Page.Regroup && ReportShows("战败","撤至兖州","损兵"),"retreat report");
                    await SendSurvivorHome();
                    await GovernCity();
                    Require(page==Page.Order,"city command after battle");
                    GD.Print("BWH_RETREAT_INPUT_OK");
                    Finish();
                    return;
                }
                if (scenario=="--tactic-input-test")
                {
                    ShowBattle();
                    await Press(Key.C);
                    Require(b.Current.Tactic?.Ids.Count==6,"tactic menu");
                    await PadPress(JoyButton.DpadDown);
                    Require(b.Current.Tactic?.Id==2,"navigate tactics");
                    await Press(Key.Enter);
                    await Click(626,710);
                    await PadPress(JoyButton.B);
                    Require(b.Current.Phase==BattlePhase.Tactics,"cancel target");
                    await Click(1568,844);
                    Require(b.Current is { Phase:BattlePhase.SelectUnit,Mobility:14 },"cancel tactic");
                    await Click(626,755);
                    await PadPress(JoyButton.LeftShoulder);
                    await Press(Key.Right);
                    Require(b.Current.Tactic?.Id==1,"trap");
                    await Click(1618,752);
                    await Click(626,710);
                    await Press(Key.Enter);
                    Require(b.Current.Phase==BattlePhase.TacticRejected,"plain rejects trap");
                    await Press(Key.Enter);
                    Require(b.Current.Tactic?.Id==0,"retry fire");
                    await Press(Key.Escape);
                    await Click(626,755);
                    await Click(1753,752);
                    await PadPress(JoyButton.A);
                    await Press(Key.Up);
                    await Click(1618,752);
                    Require(b.Current.Phase==BattlePhase.TacticReady,"lock on");
                    var forecast=panel.GetChildren().OfType<Label>().Select(label=>label.Text).ToArray();
                    Require(forecast.Any(text=>text.StartsWith("成功率 ") && text.EndsWith('%')) &&
                        forecast.Any(text=>text.Contains("敌军损兵")),"show percentage and loss before paying");
                    await Press(Key.F5);
                    await PadPress(JoyButton.A);
                    Require(b.Current is {Phase:BattlePhase.TacticResult,Mobility:8},"result");
                    var expected=session!.Memory();
                    await Press(Key.F9);
                    await Click(1618,752);
                    Require(expected.AsSpan().SequenceEqual(session.Memory()),"tactic replay");
                    await Click(1618,752);
                    Require(b.Current is {Phase:BattlePhase.SelectUnit,Mobility:8},"field after tactic");
                    GD.Print("BWH_TACTIC_INPUT_OK");
                    Finish();
                    return;
                }
                b.Aim(); b.PointAt(13,13); b.Engage();
                b.EnterFormation(); b.ConfirmFormation();
                ShowBattle();
                await Press(Key.Enter);
                Require(b.Current.Duel?.Step==DuelStep.Opening,"duel opening");
                CheckPlaying(BawangHD.Theme.Duel);
                int priorEntries=history.Count;
                Require(!buttons.Any(c=>c.Text=="继续"),"opening needs no confirmation");
                FinishDuelNoticeForCheck();
                FinishDuelNoticeForCheck();
                Require(b.Current.Duel?.Step==DuelStep.Choice && history.Count==priorEntries &&
                    duelStage?.NextNotice==null,"automatic opening stops at player command");
                var order=buttons.Where(button=>Moves.Contains(button.Text)).OrderBy(button=>button.Position.X).ToList();
                Require(order.Count==7 && order.Select(button=>button.Position.Y).Distinct().Count()==1 &&
                    order[0].HasFocus() && order.Zip(order.Skip(1)).All(p=>p.First.GetRect().End.X<p.Second.Position.X),
                    "one unobstructed row with the current choice focused");
                await CaptureForCheck("duel-command");
                long chooseAt=session!.Frame;
                var context=session.Context;
                if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--deny-duel-save"))
                {
                    GameSave.Write(session,SlotPath);
                    using var locked=File.Open(SlotPath,FileMode.Open,System.IO.FileAccess.ReadWrite,FileShare.None);
                    await Press(Key.F5);
                }
                else await Press(Key.F5);
                Require(status.Text.StartsWith("已保存"),"duel F5 failed: "+status.Text);
                var savedDuel=GameSave.Inspect(SlotPath);
                Require(savedDuel.Frame==chooseAt && savedDuel.Context==context,"duel save frame and scene");
                await ClickDuelForCheck(Click,"查看");
                Require(b.Current.Duel is {Step:DuelStep.Inspect,Choice:0},"one click to inspect");
                await PadPress(JoyButton.DpadDown);
                Require(b.Current.Duel is { Step:DuelStep.Inspect,Choice:1 },"enemy profile");
                await PadPress(JoyButton.B);
                Require(b.Current.Duel?.Step==DuelStep.Choice,"close profile");
                await Press(Key.F9);
                Require(status.Text.StartsWith("已读取") && page==Page.Battle && session.Frame==chooseAt &&
                    session.Context==context && b.Current.Duel is {Step:DuelStep.Choice,Choice:0},"this run's duel choice");
                async Task DuelContact(string name)
                {
                    var scene=duelStage!;
                    CheckDuelArt(scene);
                    if(name=="duel-heavy")
                    {
                        for(int t=0;t<400 && scene.Phase<.47f;t++) scene._Process(1.0/120);
                        await CaptureForCheck("duel-windup");
                    }
                    for(int t=0;t<900 && scene.Phase<scene.Contact;t++) scene._Process(1.0/120);
                    Require(scene.Phase>=scene.Contact,"reach contact on "+name);
                    await CaptureForCheck(name);
                    if(name!="duel-strike")
                    {
                        scene.Skip();
                        await CaptureForCheck(name+"-result");
                    }
                }
                await ClickDuelForCheck(Click,"舍身");
                Require(b.Current.Duel is {Step:DuelStep.Choice,Choice:6},"desperate attack needs confirmation");
                await Press(Key.F8);
                Require(b.Current.Duel is {Step:DuelStep.Choice,Choice:0} && session.Frame==chooseAt,"one gesture to rewind");
                await Press(Key.Left);
                Require(b.Current.Duel is {Step:DuelStep.Choice,Choice:6} &&
                    buttons.Any(b=>b.Text=="确认舍身" && b.Visible),"wrap to last command without attacking");
                await CaptureForCheck("duel-risk");
                await PadPress(JoyButton.A);
                Require(b.Current.Duel is {Step:DuelStep.Impact,Attack:DuelAttack.Desperate,SelfHit:true,
                    FriendlyBefore:37,FriendlyHealth:21},"failed lunge costs own health");
                await DuelContact("duel-desperate");
                await Press(Key.F9);
                await ClickDuelForCheck(Click,"强攻");
                Require(b.Current.Duel is {Step:DuelStep.Impact,Attack:DuelAttack.Heavy,EnemyHealth:65},"one click heavy attack");
                await DuelContact("duel-heavy");
                await Press(Key.F8);
                Require(session.Frame==chooseAt,"rewind attack and cursor together");
                await ClickDuelForCheck(Click,"进攻");
                Require(b.Current.Duel is {Step:DuelStep.Impact,EnemyHealth:84,Attack:DuelAttack.Normal},"one click strike");
                var art=duelStage!;
                Require(art.CanReplay && art.Playing && art.Contact is >0 and <1,"replayable strike");
                long struckAt=session.Frame;
                var struckWork=session.Memory();
                var struckRam=session.Memory(0);
                int entries=history.Count;
                await Press(Key.Tab);
                float frozen=art.Phase;
                await Frame();
                Require(archive!=null && art.Phase==frozen,"menu pauses the action");
                await PadPress(JoyButton.B);
                await Press(Key.Space);
                bool LossShown()=>panel.GetChildren().OfType<Label>().Any(l=>l.Text=="− 8");
                Require(!art.Playing && LossShown(),"skip to accurate health");
                await PadPress(JoyButton.X);
                Require(art.Playing && !LossShown(),"replay starts before hit");
                await DuelContact("duel-strike");
                Require(LossShown(),"damage at contact");
                Require(buttons.Count(x=>x.Text.StartsWith("跳过"))==1 && buttons.Any(x=>x.Text=="跳过过程"),
                    "one skip control during autoplay");
                await ClickDuelForCheck(Click,"暂停连播");
                await ClickDuelForCheck(Click,"查看结果");
                Require(!art.Playing && buttons.Any(x=>x.Text=="重看动作"),"mouse skips to result");
                await ClickDuelForCheck(Click,"重看动作");
                Require(art.Playing && session.Frame==struckAt && history.Count==entries &&
                    struckWork.AsSpan().SequenceEqual(session.Memory()) && struckRam.AsSpan().SequenceEqual(session.Memory(0)),
                    "replay doesn't change time, RAM or history");
                await Press(Key.F5);
                await Press(Key.Enter);
                var manualFrame=session.Frame;
                var manualWork=session.Memory();
                var manualRam=session.Memory(0);
                await Press(Key.F9);
                for(int i=0;i<60;i++) duelStage!._Process(.05);
                Require(duelStage is { Hold:true } && session.Frame==struckAt,"read back waits at this strike");
                await PadPress(JoyButton.Y);
                FinishDuelNoticeForCheck();
                Require(b.Current.Duel is {EnemyActing:true,Attack:DuelAttack.Heavy,Damage:0} &&
                    session.Frame==manualFrame && manualWork.AsSpan().SequenceEqual(session.Memory()) &&
                    manualRam.AsSpan().SequenceEqual(session.Memory(0)),"same first enemy attack as manual advance");
                CheckDuelArt(duelStage!);
                await ClickDuelForCheck(Click,"暂停连播");
                float pausedAt=duelStage!.Phase;
                for(int i=0;i<60;i++) duelStage!._Process(.05);
                Require(duelStage.Phase==pausedAt && session.Frame==manualFrame,"paused sequence holds position");
                await Press(Key.P);
                FinishDuelNoticeForCheck();
                Require(b.Current.Duel is {EnemyActing:true,Attack:DuelAttack.Heavy,FriendlyHealth:2},"second enemy attack");
                for(int i=0;i<6;i++) await PadPress(JoyButton.A);
                for(int i=0;i<60;i++) duelStage!._Process(.05);
                Require(b.Current.Duel?.Step==DuelStep.Defeat && duelStage?.NextNotice==null,"wait at duel result");
                await ClickDuelForCheck(Click,"返回战场");
                Require(b.Current.Phase==BattlePhase.SelectUnit && b.Current.Attack.Units.Count==1,"field after duel");
                await DuelGalleryForCheck();
                GD.Print("BWH_DUEL_INPUT_OK direct attacks / automatic notices / inspect / risk / pause / replay / defeat");
                Finish();
                return;
            }
            if (resume)
            {
                await Click(292,621);
                Require(archive!=null && overlay==Overlay.Menu,"system menu");
                await Click(930,477);
                Require(overlay==Overlay.Archive && File.Exists(SlotPath),"quick slot");
                await Click(1536,591);
                Require(page==Page.Battle && status.Text.StartsWith("已读取") &&
                    Battle.Current is { Phase:BattlePhase.Movement,ActiveSlot:11,CursorX:12,CursorY:17,Mobility:7 },"restore march");
                await PadPress(JoyButton.B);
                Require(Battle.Current.Mobility==13,"undo restored path");
                await Press(Key.Right);
                await Press(Key.Up);
                Require(Battle.Current is { CursorX:13, CursorY:17 },"march to contact");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"finish move");
                await Press(Key.Enter);
                await PadPress(JoyButton.Y);
                Require(Battle.Current.Phase==BattlePhase.EndDay,"end day prompt");
                await PadPress(JoyButton.B);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit && Battle.Current.Day==1,"cancel end day");
                await Press(Key.Enter);
                await Press(Key.E);
                await Click(1660,761);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit && Battle.Current.Day==2,"return after defense");
                await Click(626,842);
                await Press(Key.Enter);
                await Press(Key.Up);
                await Press(Key.Up);
                await Press(Key.Enter);
                await Press(Key.Enter);
                await PadPress(JoyButton.X);
                Require(Battle.Current is {Phase:BattlePhase.Target,CursorX:13,CursorY:14},"aim");
                await PadPress(JoyButton.B);
                await Press(Key.Enter);
                await Click(626,710);
                Require(Battle.Current is {Phase:BattlePhase.Target,CursorX:13,CursorY:13},"mouse target");
                await Click(1684,760);
                Require(Battle.Current.Phase==BattlePhase.Formation,"choose formation");
                await Press(Key.F5);
                await Click(1620,804);
                Require(Battle.Current is {Formation:3,Phase:BattlePhase.Orders},"fourth formation directly opens orders");
                await Press(Key.F9);
                Require(Battle.Current.Formation==0,"restore first formation");
                await PadPress(JoyButton.A);
                Require(Battle.Current.Phase==BattlePhase.Orders,"orders");
                CheckPlaying(BawangHD.Theme.Clash);
                await PadPress(JoyButton.DpadDown);
                await PadPress(JoyButton.DpadRight);
                Require(Battle.Current.Clash!.Orders[1]==TroopOrder.FallBack,"right selects the next visible cavalry order");
                await ClickButton(panel.GetNode<Button>(OrderButtonName(1,0)));
                Require(Battle.Current.Clash!.Orders[1]==TroopOrder.Advance,"change cavalry in one click");
                await ClickButton(panel.GetNode<Button>(OrderButtonName(0,1)));
                Require(Battle.Current.Clash!.Orders[0]==TroopOrder.FallBack,"withdraw");
                await Click(1670,1016);
                Require(Battle.Current.Phase==BattlePhase.Withdrawal,"withdraw prompt");
                await Press(Key.Enter);
                Require(Battle.Current.Phase==BattlePhase.Injury,"withdraw result");
                await PadPress(JoyButton.A);
                Require(Battle.Current.Phase==BattlePhase.SelectUnit,"return from combat");
                await PadPress(JoyButton.Start);
                Require(page==Page.Battle && archive!=null && overlay==Overlay.Menu,"gamepad menu");
                await Click(930,477);
                await Click(1536,706);
                Require(page==Page.Map && selectedCity==11 && session!.Memory(0)[0xf05]==3,"return to pre-battle autosave");
                GD.Print("BWH_BATTLE_LOAD_OK");
                Finish();
                return;
            }
            await Click(315,520);
            await Click(404,316);
            await ClickCampaignButton(Click);
            Require(page==Page.Map && selectedCity==11,"Yanzhou");
            var original=session!.Memory(0);
            await ClickButton(buttons.Single(b=>b.Text=="出征"));
            Require(page==Page.Target,"target");
            await Click(832,304);
            Require(page==Page.Target && selectedCity==11,"nonadjacent Bingzhou rejected before supplies");
            await Click(967,426);
            Require(page==Page.March && marchTarget==4,"Jizhou");
            await ClickButton(buttons[2]);
            await ClickButton(buttons[4]);
            Require(marchRows.SetEquals([1,2]) && commander==1,"officers");
            await Click(1573,620);
            await Click(1667,775);
            Require(marchGold==10 && marchRice==100,"set supplies");
            await ClickButton(buttons.Single(b=>b.Text=="核对出征"));
            Require(page==Page.MarchReview,"review");
            await PadPress(JoyButton.B);
            Require(page==Page.March && session.Memory(0).AsSpan().SequenceEqual(original),"cancel");
            await ClickButton(buttons.Single(b=>b.Text=="核对出征"));
            await ClickButton(buttons.Single(b=>b.Text=="确认出征"));
            Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Arrival && File.Exists(MarchPath),"arrival");
            Require(GameSave.Inspect(MarchPath).Summary?.Kind==SaveKind.March &&
                GameSave.Inspect(MarchPath).Context.Scene==PlayScene.Map,"automatically saved pre-battle map");
            CheckPlaying(BawangHD.Theme.Field);
            await PadPress(JoyButton.A);
            Require(Battle.Current.Phase==BattlePhase.Deployment,"deploy");
            await Click(186,798);
            Require(Battle.Current.CursorX==3,"deploy on adjacent cell");
            await Press(Key.Left);
            await Press(Key.Enter);
            Require(Battle.Current.ActiveSlot==11,"second officer");
            await Click(1681,756);
            Require(Battle.Current.Phase==BattlePhase.SelectUnit,"deployed");
            await Click(1542,335);
            Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:10},"choose first");
            await PadPress(JoyButton.B);
            await Click(537,882);
            Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:11},"choose second");
            await Press(Key.Enter);
            Require(Battle.Current.Phase==BattlePhase.Movement,"move");
            await PadPress(JoyButton.DpadRight);
            await Click(582,842);
            Require(Battle.Current is {CursorX:12,CursorY:17,Mobility:7},"movement cost");
            await Press(Key.F5);
            Require(status.Text.StartsWith("已保存"),"save");
            await Press(Key.Up);
            Require(Battle.Current.Mobility==1,"step");
            await Press(Key.F9);
            Require(Battle.Current.Mobility==7,"reload");
            await Press(Key.Tab);
            Require(page==Page.Battle && archive!=null && overlay==Overlay.Menu,"open menu");
            await Press(Key.Escape);
            Require(page==Page.Battle && archive==null,"unpause");
            GD.Print("BWH_BATTLE_INPUT_OK");
            Finish();
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }
}
