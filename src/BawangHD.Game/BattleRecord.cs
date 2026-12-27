using BawangHD;
using System.Collections.Immutable;
using System.Linq;

public partial class Main
{
    // The battle removes fallen officers from their slots. Remember identities, never
    // estimate casualties from the change in headcount (withdrawals change it too).
    sealed record Participant(byte Id,bool Friendly,string Event="",int Destination=-1,int Troops=-1);
    sealed record CampaignBattle(int City,int Origin,int Player,bool Defending,string Date,
        string Ours,string Theirs,ImmutableDictionary<byte,Participant> People)
    {
        public byte? OurCommander { get; init; }
        public byte? TheirCommander { get; init; }
        public CampaignBattle Note(Participant person)=>this with {People=People.SetItem(person.Id,person)};
    }
    CampaignBattle? battleRecord;

    void ObserveBattle(Battlefield field)
    {
        if(battleRecord is not {} record || field.Phase==BattlePhase.Arrival ||
            (record.City,record.Origin,record.Player,record.Defending)!=
            (field.Defense.City,field.Attack.City,field.Friendly.Owner,field.Defending))
        {
            var rulers=Opening.Roster(session!.Memory(0));
            record=new(field.Defense.City,field.Attack.City,field.Friendly.Owner,field.Defending,DateLabel(),
                rulers[field.Friendly.Owner].Name,rulers[field.Enemy.Owner].Name,ImmutableDictionary<byte,Participant>.Empty)
            {
                OurCommander=field.Friendly.Units.FirstOrDefault(u=>u.Slot==(field.Defending?0:10))?.Officer,
                TheirCommander=field.Enemy.Units.FirstOrDefault(u=>u.Slot==(field.Defending?10:0))?.Officer
            };
        }
        foreach(var army in new[]{field.Friendly,field.Enemy})
            foreach(var unit in army.Units)
                if(!record.People.ContainsKey(unit.Officer))
                    record=record.Note(new(unit.Officer,army==field.Friendly));

        void Loss(byte id,bool friendly,DuelExit exit)
        {
            string fate=exit switch { DuelExit.Reserve=>"投降",DuelExit.ChangeSides=>"转投",_=>"战死" };
            record=record.Note(new(id,friendly,fate));
        }
        if(field.TacticLoss is {} tactic)
        {
            bool friendly=tactic.Slot==(field.Defending?0:10);
            Loss(tactic.Officer,friendly,tactic.Exit);
            record=friendly?record with {OurCommander=tactic.Officer}:record with {TheirCommander=tactic.Officer};
        }
        else if(field.FallenByTactic is byte id)
            Loss(id,field.Phase==BattlePhase.EnemyTacticResult,DuelExit.Fallen);
        else if(field.Phase==BattlePhase.TacticResult && field.Tactic is {Id:8,Failed:false} converted)
            Loss((byte)converted.Effect,false,DuelExit.ChangeSides);
        else if(field.EnemyEffect is {Id:8,Failed:false} lost)
            Loss((byte)lost.Effect,true,DuelExit.ChangeSides);
        if(field.CombatResult is {} result)
        {
            var loser=result.FriendlyLost ? field.Friendly.Units.FirstOrDefault(u=>u.Slot==field.ActiveSlot) :
                field.Enemy.Units.FirstOrDefault(u=>u.Slot==field.EnemySlot);
            if(loser!=null) Loss(loser.Officer,result.FriendlyLost,result.Exit);
        }
        battleRecord=record;
    }

    void RecordWithdrawal(Battlefield field,bool friendly,int city)
    {
        var army=friendly?field.Friendly:field.Enemy;
        var unit=army.Units.FirstOrDefault(u=>u.Slot==(friendly?field.ActiveSlot:field.EnemySlot));
        if(unit!=null) battleRecord=battleRecord?.Note(new(unit.Officer,friendly,"撤至",city,unit.Troops));
    }

    // Only report a destination already occupied by this participant. A defeated
    // commander's ruler city and the expedition origin are not retreat orders.
    CampaignBattle CheckRoster(CampaignBattle record,byte[] ram)
    {
        var locations=Enumerable.Range(0,30)
            .SelectMany(city=>DomesticOrder.Officers(ram,city).Select(o=>(o.Id,city))).ToLookup(p=>p.Id,p=>p.city);
        foreach(var person in record.People.Values)
        {
            if(person.Destination>=0) continue;
            if(Regroup.FallenRecord(ram,person.Id))
                record=record.Note(person with {Event="战死"});
            else if(person.Event=="" && locations[person.Id].FirstOrDefault(-1) is >=0 and var city && city!=record.City)
                record=record.Note(person with {Event="撤至",Destination=city,Troops=DomesticOrder.ReadOfficer(ram,person.Id).Troops});
        }
        return record;
    }

    CampaignBattle DefenseRoster(DefenseReport report,byte[] ram,string ours,string theirs)
    {
        var record=battleRecord is {Defending:true} seen && seen.City==report.City ? seen :
            new CampaignBattle(report.City,-1,session!.Context.Ruler,true,DateLabel(),ours,theirs,ImmutableDictionary<byte,Participant>.Empty);
        if(report.Commander is >=0 and <237)
        {
            byte id=(byte)report.Commander;
            bool friendly=report.Outcome is not (DefenseOutcome.EnemyWithdrawal or DefenseOutcome.AttackerCommanderLost);
            record=friendly?record with {OurCommander=id}:record with {TheirCommander=id};
            if(report.Outcome is DefenseOutcome.EnemyWithdrawal or DefenseOutcome.Withdrawal)
                record=record.Note(new(id,friendly,"撤至",report.Destination,DomesticOrder.ReadOfficer(ram,id).Troops));
            else if(!record.People.ContainsKey(id))
                record=record.Note(new(id,friendly));
        }
        return CheckRoster(record,ram);
    }

    void FinishAssault(Battlefield field,AssaultResult loss,bool won,string reason,DuelPrize? prize=null,OfficerGrowth? growth=null)
    {
        var record=CheckRoster(battleRecord!,session!.Memory(0));
        var group=session!.Context.Scene==PlayScene.Regroup?Regroup.Read(session):null;
        battleRecord=group!=null?record:null;
        if(group!=null) ShowRegroup();
        else ShowMap(session.Context.City);
        if(page is Page.Map or Page.Regroup)
        {
            SignalEvent(won?Phrase.Victory:Phrase.Defeat);
            status.Text=PrizeText(prize)+GrowthText(growth)+reason+$"　我军损兵 {loss.FriendlyLost:N0}，敌军损兵 {loss.EnemyLost:N0}。";
        }
        OverlayPanel(Overlay.BattleReport,"");
        string pending=group==null?"":group.Stationing?"请调派超出驻军上限的武将。":$"还有 {group.Officers.Count} 将待撤，可分批安排去向。";
        DrawBattleReport(record,field.Day,won,won?"攻城告捷":"出征战败",reason,loss,pending,prize,growth);
        ActionAt(group==null?"确认战报":group.Stationing?"调派驻将":"安排撤离",205,836,330,CloseArchive,true,80).GrabFocus();
    }
}
