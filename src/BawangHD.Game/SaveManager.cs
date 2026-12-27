using System.IO;
using BawangHD;
using Godot;

sealed class SaveManager
{
    public string? TestDirectory { get; set; }
    string Directory=>TestDirectory ?? ProjectSettings.GlobalizePath("user://saves");
    public string Manual(int index)=>Path.Combine(Directory,$"slot{index}.bwh");
    public string Quick=>Path.Combine(Directory,"quick.bwh");
    public string Suspend=>Path.Combine(Directory,"suspend.bwh");
    public string March=>Path.Combine(Directory,"latest-march.bwh");

    int observedMonth;
    long defenseArrival=-1;
    static int MonthKey(Calendar date)=>date.Year*12+date.Month-1;

    public void Reset()
    {
        observedMonth=0;
        defenseArrival=-1;
    }

    public void Resume(NesSession session,CityOrder? order)
    {
        // The calendar can change during AI orders, before the first playable map.
        observedMonth=MonthKey(order is RecordOrder {Advancing:true} month
            ? month.Start : Calendar.Read(session.Memory(0)));
        defenseArrival=session.Context.Scene==PlayScene.Defense?session.Frame:-1;
    }

    public (bool First,bool NewYear) EnterMap(NesSession session,bool restoring)
    {
        if(restoring) return (false,false);
        var date=Calendar.Read(session.Memory(0));
        int key=MonthKey(date);
        if(!date.CanIssue(session.Context.Ruler) || observedMonth==key) return (false,false);
        bool newYear=observedMonth/12!=key/12;
        observedMonth=key;
        return (true,newYear);
    }

    public bool EnterDefense(NesSession? session,bool restoring)
    {
        if(restoring || session?.Context.Scene!=PlayScene.Defense || defenseArrival==session.Frame ||
            new BattleController(session).Current.Phase!=BattlePhase.Arrival) return false;
        defenseArrival=session.Frame;
        return true;
    }
}
