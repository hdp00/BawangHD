using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunDayScenario()
    {
        bool timingCheck=Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--timing-check");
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
            // A withdrawn officer is no longer visible on the tactical map.
            var absent=Enumerable.Range(0,237).Select(i=>(byte)i).First(id=>!battleRecord!.People.ContainsKey(id));
            var withdrawn=new Participant(absent,true,"撤至",2,1099);
            battleRecord=battleRecord!.Note(withdrawn);
            Require(!new BattleNote("",battleRecord.Note(withdrawn with {Troops=1100}),[]).Valid(),"reject impossible troops");
            await RoundTrip(Page.Round);
            Require(battleRecord!.People.TryGetValue(absent,out var savedOfficer) && savedOfficer==withdrawn &&
                GameSave.Inspect(SlotPath).Summary?.Kind==SaveKind.Quick,"day roster and summary");
            await Press(Key.F1);
            Require(archive!=null && guide?.Player==activeRound!.Start.Friendly.Owner && session.Frame==pausedAt,
                "day guide is read-only");
            await Press(Key.F1);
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
    }

    async Task RunRoundScenario()
    {
        foreach(int hz in new[]{30,60,144})
        {
            double remainder=0;
            int normal=0,fast=0;
            for(int i=0;i<hz*10;i++) normal+=BattlePresenter.CombatBudget(ref remainder,1.0/hz,60.09982652,false,false);
            remainder=0;
            for(int i=0;i<hz*10;i++) fast+=BattlePresenter.CombatBudget(ref remainder,1.0/hz,60.09982652,true,false);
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
            Require(roundPaused && history.Count==1 && info.InRound && info.Summary?.Kind==SaveKind.Quick,"loaded round");
            await Press(Key.F1);
            Require(guide?.Player==activeRound!.Start.Friendly.Owner && session.Frame==info.Frame,"live clash guide");
            await Press(Key.F1);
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
        Require(playback.Repeat,"continuous orders on by default");
        await Press(Key.V);
        Require(!playback.Repeat && session.Frame==8195,"toggle without advancing");
        await Press(Key.Enter);
        FinishRoundForCheck();
        Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Orders && session.Frame==10595,
            "manual execution stops at first order prompt");
        Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory()))==
                "86BDBEEA8087FF6CEF530EF688524B173E16206AE7DA72620501F51C5632A493" &&
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(session.Memory(0)))==
                "9BC95FB3A9DB4E222276CE105A9936A96C840C0FE45BA861C7698CA79383F5E3",
            "display sampling preserves both memory regions at the first prompt");
        await Joy(JoyButton.RightShoulder);
        await Press(Key.F8);
        Require(playback.Repeat && session.Frame==8195,"enable with controller and rewind");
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
            Require(roundPaused && playback.Repeat && activeRound!.Start.Clash!.MidFight,
                "save and resume a later automatic segment paused");
        }
        await Click(970,1033);
        Require(roundPaused && !playback.Repeat,"turn off continuation without unpausing");
        await Press(Key.V);
        Require(roundPaused && playback.Repeat,"enable from the paused playback bar");
        await Joy(JoyButton.RightShoulder);
        Require(roundPaused && !playback.Repeat,"disable with the controller during playback");
        await Click(1330,1033);
        FinishRoundForCheck();
        Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Orders && session.Frame==12995,
            "live opt-out returns to the next native prompt");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves"))
        {
            await Press(Key.F8);
            Require(history.Count==0 && session.Frame==8195 && Battle.Current.Phase==BattlePhase.Orders,
                "loaded continuation rewinds to the original player order");
        }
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
    }

    async Task RunClashArtsScenario()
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
    }

    async Task RunOfferScenario()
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
    }

    async Task RunChallengeScenario()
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
    }

    async Task RunArtsScenario()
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
    }
}
