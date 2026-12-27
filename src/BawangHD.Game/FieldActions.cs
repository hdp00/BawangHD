using BawangHD;
using Godot;
using System;

public partial class Main
{
    // The free prompt and the chosen action are one gesture. On failure restore the
    // original prompt, including its cursor and mobility, before showing the error.
    void CombinedBattleAction(Func<BattleController,Battlefield> operation)=>BattleAction(b=>
    {
        var before=SaveSlot.Pack(session!);
        try { return operation(b); }
        catch { SaveSlot.Load(session!,before); throw; }
    });

    // A stable confirmation lives in the command column. No controls cover terrain.
    void ActionGuide(string title,string detail)
    {
        Band(1508,642,366,61,"152d39","183744");
        Box(1508,642,4,61,"70c4b7");
        TextAt(title,1522,653,24,ivory);
        var note=TextAt(detail,1645,654,22,gold);
        note.Size=new(214,38);
        note.HorizontalAlignment=HorizontalAlignment.Right;
    }
}
