using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunPromotionScenario()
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
    }

    async Task RunGarrisonScenario()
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
    }

    async Task RunSpoilsScenario()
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
    }

    async Task RunPersonnelScenario()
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
    }

    async Task RunFireScenario()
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
    }

    async Task RunMissionsScenario()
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
    }

    async Task RunSchemesScenario()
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
    }

    async Task RunAlliancesScenario()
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
    }
}
