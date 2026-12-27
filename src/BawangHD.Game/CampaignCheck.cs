using BawangHD;
using Godot;
using System;
using System.Threading.Tasks;

public partial class Main
{
    Vector2 CampaignButtonCenter()=>startCampaign!.GetGlobalRect().GetCenter();

    // Long-route checks have no input during these intervals. Drain the same frame stream.
    void FinishMonthForCheck()
    {
        while(page==Page.MonthAdvance && !monthPaused && archive==null) AdvanceMonth(4096);
    }

    Task ClickCampaignButton(Func<int,int,Task> click)
    {
        var point=CampaignButtonCenter();
        return click((int)point.X,(int)point.Y);
    }

    // Explicit terminal acceptance only. Play continuously through the HD handlers.
    // No fixture loading, retries, rewind or edits to the cartridge state.
    async Task CheckLastCity(Func<Task> frame,Func<Key,Task> press,Func<int,int,Task> click,
        Action<bool,string> require)
    {
        require(page==Page.Title && session==null,"fresh title");
        await press(Key.Enter);
        require(page==Page.Pick && opening!.Cursor==0,"Liu Bei");
        await ClickCampaignButton(click);
        require(page==Page.Map && selectedCity==2,"Bingzhou");
        var game=session!;
        for(int month=1;month<=64;month++)
        {
            ReviewMonth();
            require(page==Page.Record,"prepare month "+month);
            ExecuteRecord(true);
            FinishMonthForCheck();
            if(month==53)
            {
                require(page==Page.CityReport && CityReport.Read(game)==new CityReport(2,1,null),"unrest");
                AdvanceCityReport();
            }
            if(month==56)
            {
                require(page==Page.CityReport && CityReport.Read(game)==new CityReport(2,4,222,8),"drought");
                AdvanceCityReport();
            }
            require(page==Page.Map && Calendar.Read(game.Memory(0))==new Calendar(189+month/12,1+month%12,0,3),
                $"month {month}, frame {game.Frame}");
            if(month%12==0) GD.Print($"BWH_LOSS_YEAR {189+month/12} frame={game.Frame}");
            await frame();
        }
        OpenMarket(true,1193);
        ReviewTrade();
        require(page==Page.MarketReview && market!.Quantity==1193,"sell grain");
        ExecuteTrade();
        require(page==Page.Map && City.ReadOpening(Rom,game.Memory(0))[2].Rice==16,"garrison supplies");
        ReviewMonth();
        ExecuteRecord(true);
        FinishMonthForCheck();
        require(page==Page.Battle && Battle.Current is {Phase:BattlePhase.Arrival,Defending:true,
            Friendly:{Rice:16,Troops:1890},Enemy.Troops:4000},"siege");
        PrimaryBattle();
        for(int i=0;i<3;i++) PrimaryBattle();
        for(int day=1;day<=3;day++)
        {
            for(int i=0;i<16 && Battle.Current.Phase!=BattlePhase.SelectUnit;i++)
            {
                if(Battle.Current.Phase is BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult)
                    PrimaryBattle();
                else
                {
                    require(Battle.Current.Phase==BattlePhase.Incoming,"incoming attack");
                    PrimaryBattle();
                    PrimaryBattle();
                    // The HD order strip advances to the right, unlike the native cursor.
                    MoveCursor(Pad.Right);
                    require(Battle.Current.Clash!.Orders[0]==TroopOrder.FallBack,"select withdrawal");
                    PrimaryBattle();
                    FinishRoundForCheck();
                    require(Battle.Current.Phase==BattlePhase.Withdrawal,"withdrawal");
                    PrimaryBattle();
                    if(Battle.Current.Phase==BattlePhase.Injury) PrimaryBattle();
                }
            }
            require(Battle.Current is {Phase:BattlePhase.SelectUnit} current && current.Day==day &&
                current.Friendly.Rice==16-7*(day-1),"rations on day "+day);
            BattleAction(b=>b.PointAt(21,9));
            PrimaryBattle();
            BattleAction(b=>b.PrepareEndDay());
            require(Battle.Current.Phase==BattlePhase.EndDay,"end day "+day);
            PrimaryBattle();
            await frame();
        }
        require(page==Page.DefenseReport && DefenseReport.Read(game) is
            {Day:4,Held:false,Eliminated:false,Outcome:DefenseOutcome.DefenderOutOfRice},"defeat");
        await press(Key.Enter);
        var ram=game.Memory(0);
        require(ReferenceEquals(game,session) && page==Page.DefenseReport && DefenseReport.Read(game).Eliminated &&
            Opening.Roster(ram)[0].Cities==0 && City.ReadOpening(Rom,ram)[2] is
            {Owner:3,Gold:2329,Rice:432,Soldiers:4000},"last city captured");
        long finalFrame=game.Frame;
        await press(Key.Enter);
        require(archive!=null && overlay==Overlay.ReportQuit,"end confirmation");
        await click(839,799);
        require(page==Page.Title && session==null && history.Count==0,"title after defeat");
        GD.Print($"BWH_LOSS_INPUT_OK Liu Bei / Bingzhou / day 4 / title, frame={finalFrame}");
    }
}
