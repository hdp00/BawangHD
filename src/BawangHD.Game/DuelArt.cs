using Godot;
using BawangHD;
using System;

// All poses are a function of a validated duel prompt and a local presentation clock.
public partial class DuelArt : Control
{
    public Duel Duel=null!;
    public DuelKit Kit=null!;
    public Func<bool>? Paused;
    public Action<float>? Progress;
    public Action? NextNotice;
    public Action? TogglePause;
    public bool Hold;
    bool replayHeld;
    double readingTime;
    public float Phase { get; private set; }
    public bool Playing=>CanReplay && Phase<1;
    bool Strike=>Duel.Step==DuelStep.Impact || Duel.Notice is DuelNotice.PursuitHit or DuelNotice.PursuitDefeat or DuelNotice.Evaded;
    public bool Chasing=>Duel.Attack==DuelAttack.Pursuit;
    bool Fleeing=>Duel.Notice==DuelNotice.Retreat;
    bool Heavy=>Duel.Attack==DuelAttack.Heavy;
    bool Desperate=>Duel.Attack==DuelAttack.Desperate;
    bool Meeting=>Duel.Step==DuelStep.Opening && Duel.Notice==DuelNotice.None;
    public bool CanReplay=>Strike || Duel.Step is DuelStep.Defeat or DuelStep.Surrender or DuelStep.Opening ||
        Duel.Notice!=DuelNotice.None;
    public float Contact=>Heavy?185f/285:Desperate?155f/284:Chasing?.78f:130f/253;
    // Only the presentation clock is compressed. Keep the measured contact ratios.
    float Duration=>Strike ? Heavy?1.76f:Desperate?1.48f:Chasing?2.2f:1.24f :
        Duel.Step==DuelStep.Defeat?1.1f:Fleeing?1.25f:Meeting?.45f:.84f;
    public DuelArt()
    {
        Size=new(1280,528);
        TextureFilter=TextureFilterEnum.Nearest;
        ClipContents=true;
        MouseFilter=MouseFilterEnum.Ignore;
    }

    public void Skip()=>Seek(1);
    public void Replay()
    {
        replayHeld=Hold;
        Seek(0);
    }
    void Seek(float value)
    {
        Phase=value;
        if(value>=1) replayHeld=false;
        readingTime=0;
        Progress?.Invoke(value);
        QueueRedraw();
    }
    public override void _Process(double delta)
    {
        if(Paused?.Invoke()==true || Hold && !replayHeld) return;
        if(!Hold) replayHeld=false;
        if(Playing) Seek(Math.Min(1,Phase+(float)delta/Duration));
        else if(NextNotice!=null && !Input.IsMouseButtonPressed(MouseButton.Left))
        {
            // Leave the final pose and loss visible. Never forward a mouse-down
            // to a new command while the player is holding the old button.
            readingTime+=Math.Min(.1,delta);
            if(readingTime>=(Meeting ? .12 : .44)) NextNotice();
        }
    }

    internal DuelFrame FrameAt(float t)
    {
        if(Chasing || Fleeing)
        {
            // When retreating the actor is the fugitive. The next prompt names the pursuer.
            bool toRight=Fleeing?Duel.EnemyActing:!Duel.EnemyActing;
            if(Fleeing && t<.2f) return DuelFrame.Guard;
            return toRight?DuelFrame.PursueRight:DuelFrame.PursueLeft;
        }
        if(Duel.Step==DuelStep.Defeat)
            return Duel.FriendlyHealth==0?DuelFrame.FriendlyRecoil:DuelFrame.EnemyRecoil;
        if(!Strike) return DuelFrame.Guard;
        float elapsed=(t-Contact)*Duration;
        if(elapsed<-.24f)
        {
            if(t<.09f || !(Heavy || Desperate)) return DuelFrame.Guard;
            return Duel.EnemyActing?DuelFrame.RedReady:DuelFrame.BlueReady;
        }
        if(elapsed<0) return DuelFrame.Charge;
        if(Duel.Damage==0) return elapsed<.17f?DuelFrame.Charge:DuelFrame.Guard;
        if(elapsed<.23f) return DuelFrame.Clash;
        return Duel.FriendlyHit?DuelFrame.FriendlyRecoil:DuelFrame.EnemyRecoil;
    }

    public override void _Draw()
    {
        var pose=FrameAt(Phase);
        Kit.Paint(this,pose,new Rect2(Vector2.Zero,Size));
        if(!Playing) return;
        if(pose==DuelFrame.Clash)
        {
            float u=(Phase-Contact)*Duration/.23f;
            for(int j=0;j<35;j++)
            {
                var ray=Vector2.Right.Rotated(2.4f*j);
                var offset=ray*(17+u*(46+j%7*16));
                float x=640+offset.X,y=156+.76f*offset.Y+u*u*37;
                var color=new Color(new Color(j%2==0?"fff9cf":"ffab3a"),1-u);
                DrawRect(new(4*Mathf.Round(x/4),4*Mathf.Round(y/4),4+4*(j%2),4),color);
            }
        }
        if(pose is DuelFrame.PursueLeft or DuelFrame.PursueRight or DuelFrame.Charge)
        {
            int tick=(int)(Phase*Duration*40);
            for(int j=0;j<60;j++)
            {
                int age=(tick+j*8)%21;
                int dir=pose==DuelFrame.Charge?(j%2==0?1:-1):pose==DuelFrame.PursueRight?1:-1;
                int root=pose==DuelFrame.Charge?(dir>0?210:1070):(j%2==0?300:970)-dir*107;
                float x=root-dir*(j%9*12+age*5);
                float y=473-age*(21-age)*(.12f+.09f*(j%4));
                DrawRect(new(x,y,4+j%4*4,4),new Color(new Color("ffda91"),.73f*(1-age/22f)));
            }
        }
    }
}
