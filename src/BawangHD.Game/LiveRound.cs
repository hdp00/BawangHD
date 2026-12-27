using BawangHD;
using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public partial class Main
{
    BattleRound? activeRound;
    bool roundPaused,roundFast;
    bool repeatOrders=true;
    int unchangedOrders,continuedOrders;
    Action<Skirmish>? refreshForces;
    Warband? warband;
    double combatFrames;
    Button? changeOrders;

    void RequestNewOrders()
    {
        if(activeRound is not {EndingDay:false,OrdersRequested:false} round || changeOrders==null) return;
        round.RequestOrders();
        roundPaused=false;
        roundFast=false;
        refreshRoundControls?.Invoke();
    }

    Action? refreshRoundControls;

    static int CombatBudget(ref double remainder,double delta,double fps,bool fast,bool waiting)
    {
        // Catch up only the idle padding of a legacy replay after a native prompt.
        remainder+=Math.Min(delta,.1)*(waiting?1680:fps*(fast?4:1));
        int frames=(int)remainder;
        remainder-=frames;
        return frames;
    }

    void TickSkirmish(double delta)
    {
        int budget=CombatBudget(ref combatFrames,delta,session!.Fps,roundFast,activeRound!.WaitingAtPrompt);
        warband!.Animate((float)delta,roundFast);
        if(budget>0) AdvanceRound(budget);
    }

    void UpdateSquads(Skirmish current)
    {
        if(current.Squads.Count==0 || warband!.Snapshot==current) return;
        bool hit=warband.Publish(current,roundFast);
        refreshForces?.Invoke(current);
        if(hit && !roundFast && !effect.Playing) PlayEffect(Effect.Steel);
    }

    void ClearRound()
    {
        dayTrack?.Dispose();
        dayTrack=null;
        dayClock=0;
        dayUnits.Clear();
        warband=null;
        changeOrders=null;
        refreshRoundControls=null;
        combatFrames=0;
        unchangedOrders=continuedOrders=0;
        refreshForces=null;
        activeRound=null;
    }

    void PresentRound(BattleRound round,bool paused)
    {
        ClearRound();
        ObserveBattle(round.Start);
        activeRound=round;
        roundPaused=paused;
        roundFast=false;
        Remember(round.Before);
        if(round.EndingDay) DrawBattle(round.Start,PrimaryBattle,PauseBattle);
        else ShowClash(round.Start);
        if(!paused) PlayEffect(Effect.Drum);
    }

    readonly List<(BattleUnit Unit,UnitStandard Flag,Label Number)> dayUnits=new();

    void DrawDay(Battlefield field,BattleTerrain land)
    {
        panel.AddChild(new TextureRect {Position=new(ChartX,ChartY),Size=terrainLayer!.Size,
            Texture=terrainLayer.GetTexture(),MouseFilter=MouseFilterEnum.Ignore});
        VillageMarkers(field.Defense.City);
        DrawArmies(field,land);
        TextAt("军 令 交 接",1506,62,46,ivory,true);
        TextAt("本日军粮",1508,189,28,gold);
        Box(1508,243,360,2,"96744a");
        void Supply(BattleArmy army,string title,int y)
        {
            TextAt(title+"　"+GrainDuration(army,field.Day),1508,y,25,ivory);
            TextAt($"米 {army.Rice:N0}　　日耗 {army.DailyRice}",1508,y+43,24,muted);
        }
        Supply(field.Friendly,"我军",279);
        Supply(field.Enemy,"敌军",406);
        status.Position=new(36,field.Defense.City==0?1006:981);
        RoundControls(field);
        dayStatus=TextAt("等待敌方行动",1508,128,26,new Color("ffa57b"));
        dayTrack=new FieldTrack(session!,field);
        dayTrack.ReadCurrent();
        foreach(var move in dayTrack.Moves)
            PlaceFlag(move,1);
        dayIndex=dayTrack.Moves.Count;
    }

    FieldTrack? dayTrack;
    Label? dayStatus;
    double dayClock;
    int dayIndex;

    // Preserve the former 60 Hz pace. Discard stalls beyond 50 ms instead of building up debt.
    static int TurnBudget(ref double remainder,double delta,int rate)
    {
        remainder+=Math.Clamp(delta,0,.05)*rate;
        int frames=(int)(remainder+1e-9);
        remainder-=frames;
        return frames;
    }

    void TickDay(double delta)
    {
        if(movingFlags.Count>0)
        {
            AnimateFlags(roundFast?10:delta);
            if(movingFlags.Count>0) return;
        }
        int frames=TurnBudget(ref dayClock,delta,roundFast?5400:300);
        if(frames==0) return;
        if(roundFast) { AdvanceRound(frames); return; }
        // Stop the presentation clock when a slot moves. No input is
        // injected while the marker covers the recorded step.
        for(int i=0;i<frames && activeRound!=null && movingFlags.Count==0;i++)
            AdvanceRound(1);
    }

    void UpdateDay()
    {
        while(dayIndex<dayTrack!.Moves.Count)
        {
            var move=dayTrack.Moves[dayIndex++];
            if(roundFast) PlaceFlag(move,1);
            else movingFlags.Enqueue(move);
            dayStatus!.Text=$"{OfficerName(move.Officer)}　行军中";
        }
    }

    bool showClashDetail;

    void RepeatControl(int x,int y,int w,int h)
    {
        Button toggle=null!;
        void Refresh()
        {
            toggle.Text=repeatOrders?"连战 · 开":"连战 · 关";
            StyleAction(toggle,repeatOrders);
        }
        toggle=ActionAt("",x,y,w,()=>{ repeatOrders=!repeatOrders; Refresh(); },false,h);
        toggle.Name="ContinuousOrders";
        toggle.AddThemeFontSizeOverride("font_size",24);
        toggle.TooltipText="自动沿用本次军令。要求改令、单挑或战术提示时停下。";
        Refresh();
    }

    void RoundControls(Battlefield field)
    {
        if(field.Phase==BattlePhase.EndDay)
        {
            DayControls();
            return;
        }

        // The close-up is optional. Keep sampling strikes even when the magnifier is tucked away.
        var inset=new Control {Position=new(1492,132),Size=new(400,282),Visible=showClashDetail,
            MouseFilter=MouseFilterEnum.Ignore};
        var detail=new ClashDetail {Size=inset.Size,Face=body,Sprites=Warriors,Visible=false,
            ClipContents=true,MouseFilter=MouseFilterEnum.Ignore};
        panel.AddChild(inset);
        inset.AddChild(detail);
        var soldiers=warband!;
        soldiers.Detail=detail;
        for(int i=0;i<4;i++)
        {
            int x=26+i*164;
            BranchIcon((Corps)i,x,993,32,true);
            TextAt(Branches[i],x+46,990,22,ivory);
            TextAt(Directives[(int)field.Clash!.Orders[i]],x+109,990,22,gold);
        }
        var log=TextAt("等待交锋",26,1034,23,ivory);
        soldiers.Report=text=>log.Text=text;
        status.Position=new(350,1034);
        status.Size=new(326,0);
        Button zoom=null!,pause=null!,speed=null!;
        zoom=ActionAt("",1063,1000,174,ToggleDetail,false,66);
        zoom.TooltipText="显示或收起当前出手双方的交手特写";
        pause=ActionAt("",1249,1000,173,TogglePause,false,66);
        speed=ActionAt("",1434,1000,188,ToggleSpeed,false,66);
        changeOrders=ActionAt("",1634,1000,257,RequestNewOrders,true,66);
        changeOrders.TooltipText="空格 / 手柄 Y　当前动作结束后改令";
        ActionAt("菜单",695,1000,95,PauseBattle,false,66);
        ActionAt("回溯",800,1000,95,Rewind,false,66);
        RepeatControl(905,1000,146,66);
        void ToggleDetail() { showClashDetail=!showClashDetail; Refresh(); }
        void TogglePause() { roundPaused=!roundPaused; Refresh(); }
        void ToggleSpeed() { roundFast=!roundFast; Refresh(); }
        void Refresh()
        {
            bool requested=activeRound!.OrdersRequested;
            inset.Visible=showClashDetail;
            zoom.Text=showClashDetail?"收起特写":"开启特写";
            pause.Text=roundPaused?"继续交战":"暂停";
            speed.Text=roundFast?"恢复原速":"加速 ×4";
            changeOrders!.Text=requested?"等待军令时机":"重新下令";
            changeOrders.Disabled=requested;
            status.Text=(roundPaused?"已暂停":roundFast?"四倍速":"原速")+
                (requested?"　等待改令时机":"　空格 / 手柄 Y 改令");
        }
        refreshRoundControls=Refresh;
        pause.GrabFocus();
        Refresh();
        status.MoveToFront();
    }

    void DayControls()
    {
        Button pause=null!,speed=null!;
        pause=ActionAt("",1484,576,386,TogglePause,true,74);
        speed=ActionAt("",1484,667,386,ToggleSpeed,false,70);
        void TogglePause() { roundPaused=!roundPaused; Refresh(); }
        void ToggleSpeed() { roundFast=!roundFast; Refresh(); }
        void Refresh()
        {
            pause.Text=roundPaused?"继续行动":"暂停";
            speed.Text=roundFast?"恢复常速":"加速";
            status.Text=roundPaused?"战场已暂停。":"正在交接军令。遇到应战、计策或战报时会自动停下。";
        }
        ActionAt("回溯上一步",1484,758,386,Rewind,false,70);
        ActionAt("战场菜单",1484,849,386,PauseBattle,false,70);
        pause.GrabFocus();
        Refresh();
        status.MoveToFront();
    }

    bool CanRepeatOrders(BattleRound round,Battlefield next,out string? reason)
    {
        reason=null;
        // FinishRound has already checked that this is still the same pair.
        // Only repeat an unchanged order, never an answer to a different prompt.
        if(!repeatOrders || round.OrdersRequested || round.Start.Phase!=BattlePhase.Orders ||
            next.Phase!=BattlePhase.Orders || next.Clash is not {MidFight:true} clash ||
            clash.Orders[0]==TroopOrder.Tactics || clash.OfficerAlone && clash.Orders[0]==TroopOrder.Hold ||
            !round.Start.Clash!.Orders.SequenceEqual(clash.Orders)) return false;
        var prior=round.Start.Clash!;
        bool still=prior.FriendlyHealth==clash.FriendlyHealth && prior.EnemyHealth==clash.EnemyHealth &&
            prior.Squads.SequenceEqual(clash.Squads);
        unchangedOrders=still?unchangedOrders+1:0;
        if(unchangedOrders>=2) reason="双方位置和兵力连续未变，请调整军令。";
        else if(++continuedOrders>64) reason="交战已久，请重新确认军令。";
        return reason==null;
    }

    void AdvanceRound(int budget)
    {
        var round=activeRound!;
        try
        {
            var next=round.Step(budget);
            if(next==null)
            {
                if(round.EndingDay) UpdateDay();
                else UpdateSquads(round.Display);
                return;
            }
            if(CanRepeatOrders(round,next,out var reason))
            {
                // Each segment still has a native restore point for saving. Keep
                // the display, controls and one rewind entry for the player's order.
                UpdateSquads(next.Clash!);
                activeRound=Battle.BeginRound();
                return;
            }
            ClearRound();
            if(next.Phase==BattlePhase.SiegeResult) { OpenSiegeReport(); return; }
            ShowBattle();
            if(reason!=null) status.Text=reason;
            if(next.Phase is BattlePhase.DuelOffer or BattlePhase.Duel) PlayEffect(Effect.Drum);
        }
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException)
        {
            if(history.Count>0 && ReferenceEquals(history[^1].Bytes,round.Before)) history.RemoveAt(history.Count-1);
            ClearRound();
            ShowBattle();
            status.Text=ex.Message;
        }
    }

    void FinishRoundForCheck()
    {
        while(page==Page.Round && !roundPaused && archive==null) AdvanceRound(4800);
    }
}
