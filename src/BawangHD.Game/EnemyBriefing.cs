using BawangHD;
using Godot;
using System;
using System.Collections.Generic;

public partial class Main
{
    sealed record EnemyNote(long Frame,int Day,string Action,string Outcome);
    readonly List<EnemyNote> enemyNotes=new();
    EnemyBriefingClock? briefing;
    bool pauseBriefing;
    bool enemyBriefingRunning=>briefing?.Running==true && archive==null;

    void PrepareEnemyBriefing(Battlefield field)
    {
        briefing=null;
        if(seekOnLoad || field.Phase==BattlePhase.Arrival) enemyNotes.Clear();
        if(field.Phase is not (BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult))
            pauseBriefing=false;
        else if(seekOnLoad) pauseBriefing=true;
    }

    static bool MustReadTactic(Battlefield field)=>field.FallenByTactic.HasValue ||
        field.TacticLoss!=null || field.FriendlyCommanderLost || field.HealthLoss>0 ||
        field.EnemyEffect is {Failed:false,Id:8} ||
        field.EnemyEffect is {Failed:false,Id:5} && field.Friendly.Rice<=field.Friendly.DailyRice;

    bool EnemyBriefingInput(InputEvent e)
    {
        if(briefing==null) return false;
        if(e is InputEventKey {Keycode:Key.Space,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.Y,Pressed:true})
        {
            briefing.Toggle?.Invoke();
            return true;
        }
        if(e is InputEventKey {Keycode:Key.H,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.X,Pressed:true})
        {
            if(enemyNotes.Count>0) ShowEnemyNotes();
            return true;
        }
        return false;
    }

    void EnemyHistoryButton(int x,int y,int width,int height)
    {
        var read=ActionAt($"回看敌计 · {enemyNotes.Count}",x,y,width,()=>ShowEnemyNotes(),false,height);
        read.Name="ReadEnemyNotes";
        read.AddThemeFontSizeOverride("font_size",23);
        read.Disabled=enemyNotes.Count==0;
    }

    void ShowEnemyNotes(int first=-1)
    {
        const int count=6;
        if(first<0) first=(enemyNotes.Count-1)/count*count;
        if(enemyBriefingRunning) briefing!.Toggle?.Invoke();
        OverlayPanel(Overlay.BattleReport,"");
        Box(297,111,1326,858,"b69759");
        Band(300,114,1320,852,"203e49","0a1822",true);
        TextAt("敌军施计记录",366,149,49,gold,true);
        TextAt("按发生顺序展示　·　回看不推进战局",887,179,26,muted);
        Box(366,248,1188,2,"8d7444");
        for(int i=0;i<count && first+i<enemyNotes.Count;i++)
        {
            var row=enemyNotes[first+i];
            int y=273+i*88;
            if(i%2==0) Box(350,y,1220,76,"071a245e");
            TextAt($"第 {row.Day} 日",370,y+16,25,muted);
            TextAt(row.Action,535,y+13,TacticFontSize(row.Action,534,28),ivory);
            TextAt(row.Outcome,1097,y+14,TacticFontSize(row.Outcome,448,27),gold);
        }
        ActionAt("上一页",365,847,200,()=>ShowEnemyNotes(first-count),false,68).Disabled=first==0;
        TextAt($"{first/count+1} / {(enemyNotes.Count+count-1)/count}",606,864,26,ivory);
        ActionAt("下一页",734,847,200,()=>ShowEnemyNotes(first+count),false,68).Disabled=first+count>=enemyNotes.Count;
        ActionAt("返回战场",1220,847,332,CloseArchive,true,68).GrabFocus();
    }

    void EnemyBriefingControls(Battlefield field,string actor,BattleUnit? target,string note)
    {
        var frame=session!.Frame;
        if(field.EnemyEffect is {} result && (enemyNotes.Count==0 || enemyNotes[^1].Frame!=frame))
        {
            string who=target==null || result.Id==11 ? "" : $" → {OfficerName(target.Officer)}";
            enemyNotes.Add(new(frame,field.Day,$"{actor}　{TacticState.Name(result.Id)}{who}",note));
        }
        bool stop=MustReadTactic(field);
        var clock=new EnemyBriefingClock();
        panel.AddChild(clock);
        briefing=clock;
        var play=ActionAt("",1508,810,176,()=>clock.Toggle?.Invoke(),false,64);
        play.Name="PauseEnemyBriefing";
        play.AddThemeFontSizeOverride("font_size",23);
        EnemyHistoryButton(1697,810,177,64);
        var meter=Box(1508,790,366,4,"c7b36b");
        void Update()
        {
            clock.Running=!stop && !pauseBriefing;
            play.Disabled=stop;
            play.Text=stop?"等待确认":pauseBriefing?"继续连播":"暂停连播";
            meter.Visible=clock.Running;
            status.Text=stop ? "重要战况，已停止连播。请确认结果。" :
                (clock.Running ? "敌军施计连播中" : "连播已暂停")+
                "　·　空格 / 手柄 Y 暂停或继续　　H / 手柄 X 回看";
        }
        if(!stop) clock.Toggle=()=>{ pauseBriefing=!pauseBriefing; Update(); };
        Update();
        double remaining=1,period=field.EnemyEffect==null?1.2:2.6;
        clock.Tick=delta=>
        {
            if(archive!=null || page!=Page.Battle || briefing!=clock || movingFlags.Count>0 ||
               Input.IsMouseButtonPressed(MouseButton.Left)) return;
            remaining-=Math.Min(delta,.1)/period;
            meter.Size=new(366f*(float)Math.Max(0,remaining),4);
            if(remaining>0) return;
            clock.Running=false;
            if(session?.Frame!=frame) return;
            Safe(()=>BattleAction(b=>b.ContinueEnemyTactic(),remember:false));
            if(briefing==clock)
            {
                // A rejected transition must not become a retry loop.
                var reason=status.Text;
                pauseBriefing=true;
                Update();
                status.Text=reason;
            }
        };
    }
}

// Owned by the visible prompt, so replacing the panel also cancels the timer.
internal partial class EnemyBriefingClock : Node
{
    public bool Running;
    public Action? Toggle;
    public Action<double>? Tick;
    public override void _Process(double delta)
    {
        if(Running) Tick?.Invoke(delta);
    }
}
