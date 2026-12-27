using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunLossScenario()
    {
        await CheckLastCity(Frame,Press,Click,Require);
        Finish();
    }

    async Task RunFinaleScenario()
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
    }

    async Task RunEndingScenario()
    {
        await CheckEndings(Frame,Click,Press,Joy,Require);
        GD.Print("BWH_ENDING_INPUT_OK");
        Finish();
    }

    async Task RunDefenseScenario()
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
        Require(Battle.Current is {Phase:BattlePhase.Command,ActiveSlot:0,CursorX:15,CursorY:9},
            "leave fort with the same unit selected");
        for(int i=0;i<2;i++)
        {
            // The first confirmation already selected the unit. A new day still needs a selection.
            if(i>0) await Press(Key.Enter);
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
    }

    async Task RunCampaignScenario()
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
    }
}
