using BawangHD;

// Only one city transaction owns the live session. A final command can
// queue the next turn before its own confirmation callback has returned.
sealed class CityController
{
    public CityOrder? Current { get; set; }
    RecordOrder? handoff;
    public bool HasHandoff=>handoff!=null;
    public void QueueHandoff(RecordOrder order)=>handoff=order;

    public RecordOrder? TakeHandoff()
    {
        var next=handoff;
        handoff=null;
        return next;
    }

    public void Cancel(bool advancing=false)
    {
        // ShowMap may already have installed the new turn before the
        // previous command reaches its finally block.
        if(advancing && Current is RecordOrder {AfterCommand:true,Advancing:true}) return;
        Current?.Dispose();
        Current=null;
    }

    // Loading has already replaced the live state. Disposal would roll it back.
    public void Detach()
    {
        Current=null;
        handoff=null;
    }
}

public partial class Main
{
    readonly CityController commands=new();
    CityOrder? ActiveOrder=>commands.Current;
}
