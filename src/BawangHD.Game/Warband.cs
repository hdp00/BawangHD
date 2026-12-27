using BawangHD;
using Godot;
using System;
using System.Collections.Generic;

/// <summary>One display surface for the 22 cartridge slots. This node never drives the emulator.</summary>
public partial class Warband : Control
{
    public Font Face=null!;
    public WarriorSprites Sprites=null!;
    public Warband()=>TextureFilter=TextureFilterEnum.LinearWithMipmaps;
    public float Time { get; private set; }
    public Skirmish? Snapshot { get; private set; }
    readonly Vector2[] positions=new Vector2[22];
    readonly Squad?[] roster=new Squad?[22];
    readonly int[] facing=new int[22];
    readonly float[] stride=new float[22];
    readonly List<(int Slot,Vector2 At,float Start,int Amount)> impacts=new();
    const float Swing=.54f, Flight=.64f, Feedback=.76f;
    static float Duration(Strike a)=>a.Arrow?Flight:Swing;
    internal int Facing(int slot)=>facing[slot];
    internal bool TakingDamage=>impacts.Count>0;
    public Action<string>? Report;
    public ClashDetail? Detail;
    internal Strike? LatestStrike=>attacks.Count==0?null:attacks[^1].Action;
    static string Unit(Squad u)=>(u.Friendly?"我军":"敌军")+(u.Corps switch {
        Corps.Officer=>"武将",Corps.Cavalry=>"骑兵",Corps.Archers=>"弓兵",_=>"步兵" });
    readonly List<(Vector2 From,Vector2 To,float Start,Strike Action)> attacks=new();
    static Vector2 Ground(Squad unit)=>new(41+83*unit.X+(unit.Friendly?8:-8),58+60*unit.Y);

    public void Animate(float delta,bool fast)
    {
        float seconds=Math.Min(delta,.1f)*(fast?4:1);
        Time+=seconds;
        // A one-cell move takes 16 native frames on either axis.
        float cells=seconds*60.1f/16;
        foreach(var unit in roster)
        {
            if(unit==null) continue;
            var p=positions[unit.Slot];
            var target=Ground(unit);
            var next=new Vector2(Mathf.MoveToward(p.X,target.X,cells*83),
                Mathf.MoveToward(p.Y,target.Y,cells*60));
            if(next.X!=p.X) facing[unit.Slot]=Math.Sign(next.X-p.X);
            stride[unit.Slot]+=p.DistanceTo(next);
            positions[unit.Slot]=next;
        }
        attacks.RemoveAll(a=>Time-a.Start>=Duration(a.Action));
        impacts.RemoveAll(a=>Time-a.Start>=Feedback);
        Detail?.Refresh(Time);
        QueueRedraw();
    }

    public bool Publish(Skirmish next,bool fast=false)
    {
        bool hit=false;
        int seen=0;
        void Impact(int slot,int loss)
        {
            if(loss<=0) return;
            hit=true;
            impacts.Add((slot,positions[slot],Time,loss));
            var victim=roster[slot]!;
            Detail?.Hurt(slot,loss,Time);
            Report?.Invoke(Unit(victim)+(victim.Corps==Corps.Officer?"  体力 −":"  兵力 −")+loss);
        }
        foreach(var squad in next.Squads)
        {
            int slot=squad.Slot;
            seen|=1<<slot;
            if(roster[slot] is {} prior) Impact(slot,prior.Strength-squad.Strength);
            else
            {
                positions[slot]=Ground(squad);
                stride[slot]=0;
                facing[slot]=squad.Friendly && next.Orders[(int)squad.Corps]!=TroopOrder.FallBack?1:-1;
            }
            // Remember a completed step through idle and vertical frames, even if fast playback snaps it.
            int dx=squad.X-(roster[slot]?.X??squad.X);
            if(dx!=0) facing[slot]=Math.Sign(dx);
            roster[slot]=squad;
            if(fast && positions[slot].DistanceSquaredTo(Ground(squad))>105*105) positions[slot]=Ground(squad);
        }
        for(int i=0;i<22;i++)
        {
            if((seen&(1<<i))!=0 || roster[i] is not {} lost) continue;
            // Leaders can leave the field without losing all their health.
            if(i%11!=0 || (lost.Friendly?next.FriendlyHealth:next.EnemyHealth)==0) Impact(i,lost.Strength);
            roster[i]=null;
        }
        if(next.Attack is {} action && action!=Snapshot?.Attack && roster[action.Attacker]!=null && roster[action.Target]!=null)
        {
            var from=positions[action.Attacker];
            var to=positions[action.Target];
            if(from.X!=to.X) facing[action.Attacker]=Math.Sign(to.X-from.X);
            attacks.RemoveAll(a=>a.Action.Attacker==action.Attacker);
            attacks.Add((from,to,Time,action));
            Detail?.Begin(roster[action.Attacker]!,roster[action.Target]!,action.Arrow,Time);
            if(!hit) Report?.Invoke(Unit(roster[action.Attacker]!)+(action.Arrow?"  射击  ":"  近击  ")+Unit(roster[action.Target]!));
        }
        Snapshot=next;
        QueueRedraw();
        return hit;
    }

    public override void _Draw()
    {
        if(Snapshot==null || Snapshot.Squads.Count==0)
        {
            DrawString(Face,new(0,310),"列 阵",HorizontalAlignment.Center,1328,38,new("ffdd91"));
            return;
        }
        foreach(var u in Snapshot.Squads)
        {
            Vector2 p=positions[u.Slot];
            bool walking=Ground(u).DistanceSquaredTo(p)>1;
            float cycle=stride[u.Slot]/(u.Corps is Corps.Officer or Corps.Cavalry?13:8);
            float swing=walking?Mathf.Sin(cycle):0;
            float thrust=0,tilt=0,flash=0;
            int face=facing[u.Slot];
            foreach(var a in attacks)
            {
                if(a.Action.Attacker!=u.Slot || walking) continue;
                var dir=(a.To-a.From).Normalized();
                float t=(Time-a.Start)/Duration(a.Action);
                float wind=Mathf.SmoothStep(0,.25f,t)-Mathf.SmoothStep(.25f,.48f,t);
                thrust=Mathf.SmoothStep(.22f,.44f,t)-Mathf.SmoothStep(.63f,1,t);
                p+=dir*(a.Action.Arrow?-4*wind:22*thrust-8*wind);
                tilt=face*(.12f*thrust-.17f*wind);
                if(a.Action.Arrow) thrust=Mathf.SmoothStep(0,.19f,t)-Mathf.SmoothStep(.49f,.78f,t);
                DrawArc(p-new Vector2(0,24),34,-.7f,4.9f,27,new(1,.85f,.47f,1-t),2,true);
            }
            foreach(var burst in impacts)
            {
                if(burst.Slot!=u.Slot) continue;
                float t=Mathf.Clamp((Time-burst.Start)/.27f,0,1);
                flash=Mathf.Sin(t*Mathf.Pi);
                if(!walking) { p.X-=face*9*flash; tilt-=face*.21f*flash; }
            }
            if(walking)
                for(int i=0;i<4;i++)
                {
                    float age=(stride[u.Slot]/55+i*.25f)%1;
                    var trail=p+(p-Ground(u)).Normalized()*(12+age*37);
                    DrawCircle(trail-new Vector2(0,age*10),3+age*6,new(.93f,.82f,.61f,.42f*(1-age)));
                }
            var pose=thrust>.21f?WarriorSprites.Pose.Attack:
                walking && swing>-.55f?WarriorSprites.Pose.Moving:WarriorSprites.Pose.Ready;
            var sprite=Sprites[u.Friendly,u.Corps,pose];
            bool mounted=u.Corps is Corps.Officer or Corps.Cavalry;
            float height=u.Corps==Corps.Officer?62:mounted?58:56;
            // Keep the bodies at the same scale when a weapon is extended.
            if(pose!=WarriorSprites.Pose.Ready && mounted) height-=5;
            if(pose==WarriorSprites.Pose.Attack && u.Corps==Corps.Infantry) height-=6;
            float width=height*sprite.GetWidth()/sprite.GetHeight();
            float anchor=pose==WarriorSprites.Pose.Attack && u.Corps!=Corps.Officer?.41f:.5f;
            if(u.Corps==Corps.Officer)
            {
                DrawSetTransform(p,0,new(29,6));
                DrawCircle(Vector2.Zero,1,new("ffd579"));
            }
            DrawSetTransform(p,0,new(mounted?26:17,4));
            DrawCircle(Vector2.Zero,1,new(u.Corps==Corps.Officer?"4e341a":"0a101990"));
            float lift=walking?3.5f*(1+swing):Mathf.Sin(Time*3+u.Slot);
            DrawSetTransform(new(p.X,Math.Max(height,p.Y-lift)),tilt,new(face,1));
            DrawTextureRect(sprite,new Rect2(-width*anchor,-height,width,height),false,new(1.18f+flash,1.18f-.38f*flash,1.18f-.5f*flash));
            DrawSetTransform(Vector2.Zero);
        }
        // Follow the interpolated figure, using the strength of the current native sample.
        foreach(var squad in Snapshot.Squads)
        {
            bool officer=squad.Corps==Corps.Officer;
            var tint=new Color(officer?"ffdc82":squad.Friendly?"8eeaff":"ffb297");
            var p=positions[squad.Slot]+new Vector2(squad.Friendly?-48:17,-58);
            p.Y=Math.Max(1,p.Y);
            p.X=Math.Clamp(p.X,1,1296);
            DrawRect(new Rect2(p,new(31,22)),new(squad.Friendly?"041937ed":"390b0aed"));
            if(officer) DrawRect(new Rect2(p,new(31,22)),tint,false,2);
            DrawString(Face,p+new Vector2(0,16),squad.Strength.ToString(),HorizontalAlignment.Center,31,16,tint);
            DrawRect(new Rect2(p+new Vector2(1,19),new(.29f*squad.Strength,2)),tint);
        }
        foreach(var (from,to,start,attack) in attacks)
        {
            float phase=(Time-start)/Duration(attack);
            var d=(to-from).Normalized();
            if(d==Vector2.Zero) continue;
            var origin=from-new Vector2(0,27);
            var dest=to-new Vector2(0,24);
            if(attack.Arrow)
            {
                if(phase<.25f || phase>.88f) continue;
                float t=(phase-.25f)/.63f;
                float rise=Mathf.Min(54,Mathf.Min(origin.Y,dest.Y)-6);
                Vector2 Path(float k)=>origin.Lerp(dest,k)-Vector2.Down*(rise*4*k*(1-k));
                var p=Path(t);
                var dir=(p-Path(t-.04f)).Normalized();
                var tail=p-dir*36;
                var n=dir.Orthogonal();
                DrawLine(Path(Mathf.Max(0,t-.23f)),p,new("ffd57875"),7,true);
                DrawLine(tail,p,new("2b1b12"),6,true);
                DrawLine(tail,p,new("fff2bf"),3,true);
                DrawColoredPolygon([p+dir*8,p-dir*6+n*6,p-dir*6-n*6],new("ffcf5f"));
            }
            else if(phase>.22f && phase<.82f)
            {
                float t=(phase-.22f)/.60f;
                float r=origin.DistanceTo(dest)*.74f;
                float end=d.Angle()+t*2.22f-.95f;
                DrawArc(origin,r,end-1.08f,end,20,new(1,.61f,.18f,.83f*(1-t)),11,true);
                DrawArc(origin,r,end-.77f,end,20,new(1,.96f,.8f,1-t),4,true);
            }
        }
        foreach(var (_,at,start,loss) in impacts)
        {
            float t=(Time-start)/Feedback;
            var p=at-new Vector2(0,22);
            if(t<.56f)
                for(int i=0;i<9;i++)
                {
                    var dir=Vector2.Right.Rotated(i*2.4f);
                    DrawLine(p+dir*(6+52*t),p+dir*(28+20*t),new(1,.79f,.29f,1-t),3,true);
                }
            const int width=92;
            var pos=new Vector2(Math.Clamp(p.X-width/2,0,Size.X-width),Math.Max(30,p.Y-36-36*t));
            var text="−"+loss;
            DrawStringOutline(Face,pos,text,HorizontalAlignment.Center,width,27,6,new("320e0b"));
            DrawString(Face,pos,text,HorizontalAlignment.Center,width,27,new("ffdfa2"));
        }
    }
}
