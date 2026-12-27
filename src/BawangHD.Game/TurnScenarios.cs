using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunAftermathScenario()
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
    }

    async Task RunHandoffScenario()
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
    }

    async Task RunMonthScenario()
    {
        bool timingCheck=Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--timing-check");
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
            // The calendar advances before the map accepts the next order.
            for(int i=0;i<250 && page==Page.MonthAdvance && Calendar.Read(session.Memory(0)).Month==1;i++)
                AdvanceMonth(30);
            Require(page==Page.MonthAdvance && Calendar.Read(session.Memory(0)).Month==2,"February before command");
            await RoundTrip(Page.MonthAdvance);
            Require(GameSave.Inspect(MarchPath).Summary?.Month==1,"loading a transition must not save");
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
    }
}
