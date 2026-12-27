using System;
using System.Collections.Generic;
using System.Linq;
using BawangHD;
using Godot;

public partial class Main
{
    readonly Queue<FieldMove> movingFlags=new();
    double flagProgress;
    Line2D? movementTrail;
    int trailSlot=-1;
    int displayedSteps;
    FieldSignal? signal;
    static Vector2 FlagPosition(int x,int y)=>new(ChartX+x*TacticalChart.Cell,ChartY+BattleTerrain.Row(y)*TacticalChart.Cell);

    void ResetFlags()
    {
        dayUnits.Clear();
        movingFlags.Clear();
        flagProgress=0;
        movementTrail=null;
        trailSlot=-1;
        displayedSteps=0;
        signal=null;
    }

    void AddFieldSignal(Battlefield field)
    {
        bool enemy=field.Phase is BattlePhase.Incoming or BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult
            or BattlePhase.EnemyRetreat;
        if(!enemy && field.Phase is not (BattlePhase.Contact or BattlePhase.Target or BattlePhase.TacticResult
            or BattlePhase.Ambush)) return;
        var actor=enemy ? field.Enemy.Units.FirstOrDefault(u=>u.Slot==field.EnemySlot) :
            field.Friendly.Units.FirstOrDefault(u=>u.Slot==field.ActiveSlot);
        var target=field.IncomingTarget ?? field.EnemyTacticTarget ?? field.Ambush?.Target;
        if(field.Phase==BattlePhase.Target && !field.CanEngage(field.CursorX,field.CursorY)) return;
        if(actor==null && target==null) return;
        var origin=actor??target!;
        var from=FlagPosition(origin.X,origin.Y);
        var to=target!=null ? FlagPosition(target.X,target.Y) :
            enemy ? from : FlagPosition(field.CursorX,field.CursorY);
        signal=new FieldSignal {
            MouseFilter=MouseFilterEnum.Ignore,Position=new(ChartX,ChartY),Size=terrainLayer!.Size,ClipContents=true,
            Source=from+new Vector2(22-ChartX,22-ChartY),Destination=to+new Vector2(22-ChartX,22-ChartY),
            Hostile=enemy,Failed=field.EnemyEffect?.Failed==true || field.Tactic?.Failed==true,
            Tactic=field.EnemyEffect?.Id ?? field.Tactic?.Id ?? -1
        };
        panel.AddChild(signal);
    }

    // Skip transient records that did not survive a prompt, including a
    // removed officer, a cancelled operation or the start of a new battle.
    void PlayFieldMoves(IReadOnlyList<FieldMove> moves)
    {
        if(dayUnits.Count==0 || moves.Count==0) return;
        var valid=new HashSet<int>();
        foreach(var group in moves.GroupBy(m=>m.Slot))
        {
            var last=group.Last();
            if(!dayUnits.Any(t=>t.Unit.Slot==last.Slot && t.Unit.Officer==last.Officer &&
                (t.Unit.X,t.Unit.Y)==(last.X,last.Y))) continue;
            valid.Add(last.Slot);
            PlaceFlag(group.First(),0);
        }
        foreach(var move in moves)
            if(valid.Contains(move.Slot)) movingFlags.Enqueue(move);
    }

    void AnimateFlags(double delta)
    {
        flagProgress+=delta;
        while(movingFlags.TryPeek(out var move))
        {
            var from=FlagPosition(move.FromX,move.FromY);
            var to=FlagPosition(move.X,move.Y);
            double duration=Math.Clamp(from.DistanceTo(to)/320.0,activeRound?.EndingDay==true ? .21 : .10,.74);
            float t=(float)Math.Min(1,flagProgress/duration);
            if(trailSlot!=move.Slot)
            {
                movementTrail?.QueueFree();
                bool ours=dayUnits.Any(t=>t.Unit.Slot==move.Slot && t.Flag.Friendly);
                movementTrail=new Line2D {Width=6,DefaultColor=new Color(ours?"89f5ff":"ff6f45"),
                    JointMode=Line2D.LineJointMode.Round,Antialiased=true,ZIndex=1};
                panel.AddChild(movementTrail);
                movementTrail.AddPoint(from+new Vector2(22,22));
                movementTrail.AddPoint(from+new Vector2(22,22));
                trailSlot=move.Slot;
                if(!effect.Playing) PlayEffect(Effect.Step);
            }
            movementTrail!.SetPointPosition(movementTrail.GetPointCount()-1,from.Lerp(to,t)+new Vector2(22,22));
            PlaceFlag(move,t);
            if(t<1) return;
            movementTrail.AddPoint(to+new Vector2(22,22));
            movingFlags.Dequeue();
            displayedSteps++;
            flagProgress-=duration;
        }
        flagProgress=0;
        if(dayStatus!=null && activeRound?.EndingDay==true) dayStatus.Text="敌军行动";
        movementTrail?.QueueFree();
        movementTrail=null;
        trailSlot=-1;
    }

    void PlaceFlag(FieldMove move,float t)
    {
        foreach(var (unit,flag,number) in dayUnits)
        {
            if(unit.Slot!=move.Slot || unit.Officer!=move.Officer) continue;
            var from=FlagPosition(move.FromX,move.FromY);
            var to=FlagPosition(move.X,move.Y);
            flag.Position=from.Lerp(to,t)-new Vector2(0,Mathf.Sin(t*Mathf.Pi)*5);
            flag.ZIndex=number.ZIndex=t<1?3:0;
            flag.Marching=t<1;
            number.Position=flag.Position+flag.NumberOffset;
            flag.Garrison=t>=1 && terrainInk!.Land[move.X,move.Y]==TerrainKind.Fort;
            flag.QueueRedraw();
            return;
        }
    }

}

// An incoming order pulses on its actual actor. Effects and target markers
// use only the result already revealed to the player by the controller.
internal partial class FieldSignal : Control
{
    public Vector2 Source,Destination;
    public bool Hostile,Failed;
    public int Tactic;
    float time;

    public void Advance(double delta)
    {
        time+=Math.Min((float)delta,.05f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float beat=time%1;
        Color accent=new(Hostile?"ff603f":"6eeaff");
        var ray=Destination-Source;
        var dir=ray.Normalized();
        if(ray.Length()>42)
        {
            var a=Source+dir*16;
            var b=Destination-dir*17;
            DrawLine(a,b,new Color("301c15d0"),7,true);
            DrawLine(a,b,accent,4,true);
            var tip=a.Lerp(b,Math.Min(1,beat*1.5f));
            var cross=dir.Orthogonal()*7;
            DrawColoredPolygon([tip+dir*6,tip-dir*6+cross,tip-dir*6-cross],new Color("fff5bd"));
        }
        DrawArc(Source,24+beat*14,0,Mathf.Tau,48,new Color(accent,1-beat),4,true);
        if(Tactic<0 || time<.25f || time>1.35f) return;
        float phase=(time-.25f)/1.1f;
        Color impact=new(Failed?"b8c4ca":Tactic switch
        {
            0 or 5 or 14=>"ff751b",4 or 12=>"7ceaff",2 or 10 or 15=>"ee9fff",_=>"ffe8a8"
        });
        float fade=1-phase;
        DrawArc(Destination,21+phase*29,0,Mathf.Tau,48,new Color(impact,fade),4,true);
        if(Failed) return;
        for(int i=0;i<16;i++)
        {
            float progress=(phase*2+i*.27f)%1;
            var p=Vector2.Right.Rotated(i*2.4f)*(18+progress*20);
            p.Y-=progress*(Tactic is 0 or 5 or 14?48:15);
            DrawCircle(Destination+p,2+(1-progress)*5,new Color(impact,fade));
        }
    }
}
