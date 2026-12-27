using BawangHD;
using Godot;
using System;
using System.IO;

public partial class Main
{
    void OpenSiegeReport()
    {
        if(Battle.Current.AttackResult!=null)
        {
            try
            {
                var field=Battle.Current;
                ObserveBattle(field);
                var result=Battle.ResolveAttackSiege(Rom);
                string reason=result.Outcome switch
                {
                    DefenseOutcome.TimeLimit=>"坚守三十日，未能攻下城池，我军撤围。",
                    DefenseOutcome.AttackerOutOfRice=>"我军粮尽，撤围。",
                    DefenseOutcome.DefenderOutOfRice=>"守军粮尽，攻城成功。",
                    _=>"我军占领城寨，攻城成功。"
                };
                FinishAssault(field,result,result.Outcome is DefenseOutcome.DefenderOutOfRice or DefenseOutcome.FortTaken,reason);
                PlayEffect(Effect.Drum);
            }
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException)
            {
                ShowBattle();
                status.Text=e.Message;
            }
            return;
        }
        try { Battle.ResolveSiege(Rom); }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException)
        {
            ShowBattle();
            status.Text=e.Message;
            return;
        }
        ShowDefenseReport();
        PlayEffect(Effect.Drum);
    }

    void ShowDefenseReport()
    {
        var report=DefenseReport.Read(session!);
        selectedCity=report.City;
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        var rulers=Opening.Roster(ram);
        string ours=rulers[session.Context.Ruler].Name, enemy=rulers[report.Attacker].Name;
        bool ended=report.Eliminated;
        bool withdrawing=report.Outcome==DefenseOutcome.Withdrawal;
        Reset(Page.DefenseReport);
        SignalEvent(report.Held?Phrase.Victory:Phrase.Defeat);
        Landscape(0,0,1920);
        Box(0,0,1920,1080,"06101acd");
        MenuButton(1694,24,150);
        string reason=withdrawing ? $"主将{OfficerName((byte)report.Commander)}已撤往{City.NameOf(report.Destination)}，{city.Name}将归{enemy}军。" :
            report.Outcome==DefenseOutcome.AttackerOutOfRice ? $"{enemy}军粮尽撤围，{city.Name}仍由我军控制。" :
            report.Outcome==DefenseOutcome.EnemyWithdrawal ? $"敌军主将{OfficerName((byte)report.Commander)}撤围，{city.Name}仍由我军控制。" :
            report.Outcome==DefenseOutcome.AttackerCommanderLost ? $"敌军主将{OfficerName((byte)report.Commander)}落败，{city.Name}仍由我军控制。" :
            report.Held ? $"坚守三十日，{enemy}军撤围。{city.Name}仍由我军控制。" :
            ended ? $"{city.Name}已归{enemy}军，本次战役结束。" :
            report.RulerTrapped ? $"君主{ours}被困{city.Name}，守军已无退路。请在余下城池推举新君。" :
            report.SurvivingCity>=0 ? $"{city.Name}守军无路可退。{ours}仍在{City.NameOf(report.SurvivingCity)}领军。" :
            report.Outcome==DefenseOutcome.CommanderLost && report.Destination>=0 ?
                $"守将{OfficerName((byte)report.Commander)}落败，君主仍在{City.NameOf(report.Destination)}领军。" :
            report.NeedsRegroup && report.Outcome==DefenseOutcome.CommanderLost ?
                $"君主{OfficerName((byte)report.Commander)}战死，"+
                (report.RemainingOfficers>0?$"请先安排余部撤离{city.Name}。":"请在其他城池推举新君。") :
            report.NeedsRegroup ? (report.Outcome==DefenseOutcome.FortTaken ? $"{enemy}军占领城寨" : "守军粮尽")+
                $"，请安排主将{OfficerName((byte)report.Commander)}等{report.RemainingOfficers}人撤离{city.Name}。" :
            report.Outcome==DefenseOutcome.DefenderOutOfRice ? "守军粮尽，周边已无可撤往的城池。" :
            report.Outcome==DefenseOutcome.FortTaken ? $"{enemy}军占领城寨，守军已无退路。" :
            $"主将{ours}落败，周边已无可撤往的城池。";
        var record=DefenseRoster(report,ram,ours,enemy);
        battleRecord=record;
        string pending=report.RemainingOfficers>0?$"还有 {report.RemainingOfficers} 将待撤，可分批安排去向。":"";
        DrawBattleReport(record,report.Day,report.Held,report.Held?"守城成功":ended?ours+"军覆灭":"守城战败",
            reason,new(report.Outcome,report.FriendlyLoss,report.EnemyLoss,report.FriendlyOfficersLost,
                report.EnemyOfficersLost),pending,report.Prize,report.Growth);
        if(ended)
            TextAt($"城中驻军 {city.Soldiers:N0} 兵　　 金 {city.Gold:N0}　　 米 {city.Rice:N0}",580,823,25,gold);
        if(report.NeedsRegroup)
        {
            bool last=report.RemainingOfficers==0;
            bool elect=last && report.Outcome==DefenseOutcome.CommanderLost && report.Destination<0;
            ActionAt(elect?"推举新君":last?"继续回合":withdrawing?"继续撤离":"安排撤离",205,836,330,
                ()=>RegroupAction(b=>b.BeginRegroup(Rom)),true,80).GrabFocus();
            status.Text=last ? "没有待撤武将。" : $"还有 {report.RemainingOfficers} 将待撤，可分批安排去向。";
            return;
        }
        ActionAt(ended?"返回标题":report.Held?"继续回合":"确认失守",205,836,330,
            ended?ConfirmTitle:()=>ContinueDefenseReport(report),true,80).GrabFocus();
        status.Text=report.Held?"敌军回合尚未结束，仍可能再次来袭。":ended?"可从菜单查看游戏进度。":"确认后查看战后局势。";
    }

    void ContinueDefenseReport(DefenseReport report)
    {
        var prior=Checkpoint();
        try
        {
            if(report.Held) Battle.ConfirmDefense();
            else if(report.SurvivingCity>=0) Battle.ConfirmIsolatedLoss();
            else Battle.ConfirmLastStand(Rom);
        }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException)
        {
            status.Text=e.Message;
            return;
        }
        Remember(prior);
        if(session!.Context.Scene is not (PlayScene.Regroup or PlayScene.DefenseReport)) battleRecord=null;
        if(session!.Context.Scene==PlayScene.Regroup) ShowRegroup();
        else if(session.Context.Scene==PlayScene.Succession) ShowSuccession();
        else if(session.Context.Scene==PlayScene.DefenseReport) ShowDefenseReport();
        else ShowMap(session.Context.City);
    }
}
