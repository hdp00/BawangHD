using BawangHD;
using System;
using System.Linq;

public partial class Main
{
    // Playback preferences survive page changes. Time and repetition counters
    // belong to one human order, even when it spans several native rounds.
    sealed class BattlePresenter
    {
        double combatFrames;
        public bool Repeat { get; set; }=true;
        public int Unchanged { get; private set; }
        public int Segments { get; private set; }

        public void Reset()
        {
            combatFrames=0;
            Unchanged=Segments=0;
        }

        public int Budget(double delta,double fps,bool fast,bool waiting)=>
            CombatBudget(ref combatFrames,delta,fps,fast,waiting);

        public byte[] Resume(BattleRound round,OrderUndo? undo)
        {
            if(undo is {Anchor:not null,Unchanged:0 or 1} && round.AcceptsUndo(undo.Anchor,undo.Segments))
            {
                Segments=undo.Segments;
                Unchanged=undo.Unchanged;
                return undo.Anchor;
            }
            return round.Before;
        }

        public static int CombatBudget(ref double remainder,double delta,double fps,bool fast,bool waiting)
        {
            // Catch up only the idle padding of a legacy replay after a native prompt.
            remainder+=Math.Min(delta,.1)*(waiting?1680:fps*(fast?4:1));
            int frames=(int)remainder;
            remainder-=frames;
            return frames;
        }

        public bool CanRepeatOrders(BattleRound round,Battlefield next,out string? reason)
        {
            reason=null;
            // FinishRound has already checked that this is still the same pair.
            // Only repeat an unchanged order, never an answer to a different prompt.
            if(!Repeat || round.OrdersRequested || round.Start.Phase!=BattlePhase.Orders ||
                next.Phase!=BattlePhase.Orders || next.Clash is not {MidFight:true} clash ||
                clash.Orders[0]==TroopOrder.Tactics || clash.OfficerAlone && clash.Orders[0]==TroopOrder.Hold ||
                !round.Start.Clash!.Orders.SequenceEqual(clash.Orders)) return false;
            var prior=round.Start.Clash!;
            bool still=prior.FriendlyHealth==clash.FriendlyHealth && prior.EnemyHealth==clash.EnemyHealth &&
                prior.Squads.SequenceEqual(clash.Squads);
            Unchanged=still?Unchanged+1:0;
            if(Unchanged>=2) reason="双方位置和兵力连续未变，请调整军令。";
            else if(++Segments>64) reason="交战已久，请重新确认军令。";
            return reason==null;
        }
    }
}
