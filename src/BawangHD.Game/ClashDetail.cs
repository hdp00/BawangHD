using Godot;
using BawangHD;
using System;

// Magnify the real pair in the command rail. No estimated hits or synthetic combat turns.
public partial class ClashDetail : Control
{
    public ClashDetail()=>TextureFilter=TextureFilterEnum.LinearWithMipmaps;
    public Font Face=null!;
    public WarriorSprites Sprites=null!;
    Squad attacker=null!,defender=null!;
    float start,now,impact;
    int damage;
    bool ranged;
    readonly Texture2D landscape=GD.Load<Texture2D>("res://art/duel/pass.png");

    public void Begin(Squad from,Squad to,bool arrow,float time)
    {
        attacker=from;
        defender=to;
        ranged=arrow;
        start=now=time;
        damage=0;
        Visible=true;
        QueueRedraw();
    }

    public void Hurt(int slot,int loss,float time)
    {
        if(!Visible || slot!=defender.Slot) return;
        damage+=loss;
        impact=time;
        QueueRedraw();
    }

    public void Refresh(float time)
    {
        if(!Visible) return;
        now=time;
        Visible=now-start<1.15f || damage>0 && now-impact<.51f;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if(!Visible || attacker==null) return;
        float age=now-start;
        DrawTextureRect(landscape,new(-125,0,650,282),false,new("b4afa5"));
        DrawRect(new(0,0,400,49),new("0d1c29ef"));
        DrawRect(new(0,231,400,51),new("0d1c29ef"));
        void Caption(string text,int x,int y,int width,Color tint,int size=24)=>
            DrawString(Face,new(x,y),text,HorizontalAlignment.Center,width,size,tint);
        Caption(ranged?"弓箭射击":"近身交锋",0,34,400,new("f2d396"));
        int sign=attacker.Friendly?1:-1;
        float draw=Mathf.SmoothStep(0,.12f,age)-Mathf.SmoothStep(.12f,.24f,age);
        float drive=Mathf.SmoothStep(.11f,.25f,age)-Mathf.SmoothStep(.36f,.64f,age);
        float reaction=damage>0?Mathf.Sin(Mathf.Pi*Mathf.Clamp((now-impact)/.31f,0,1)):0;
        void Fighter(Squad unit,bool acts)
        {
            int look=unit.Friendly?1:-1;
            float x=200-look*(ranged?119:92);
            var pose=WarriorSprites.Pose.Ready;
            if(acts)
            {
                if(ranged) { if(age<.31f) pose=WarriorSprites.Pose.Attack; }
                else
                {
                    x+=look*(drive*44-draw*13);
                    if(drive>.47f) pose=WarriorSprites.Pose.Attack;
                    else if(draw>.45f || drive>.1f) pose=WarriorSprites.Pose.Moving;
                }
            }
            else x-=look*reaction*16;
            var image=Sprites[unit.Friendly,unit.Corps,pose];
            bool mounted=unit.Corps is Corps.Officer or Corps.Cavalry;
            float height=mounted?145:132;
            if(pose!=WarriorSprites.Pose.Ready && mounted) height-=14;
            float w=height*image.GetWidth()/image.GetHeight();
            float angle=acts?look*(drive*.07f-draw*.13f):-look*reaction*.19f;
            DrawSetTransform(new(x,220),0,new(51,7));
            DrawCircle(Vector2.Zero,1,new("170e0ab0"));
            DrawSetTransform(new(x,220),angle,new(look,1));
            float anchor=pose==WarriorSprites.Pose.Attack?.40f:.5f;
            DrawTextureRect(image,new(-w*anchor,-height,w,height),false,acts?Colors.White:new(1+reaction,1-reaction*.4f,1-reaction*.4f));
            DrawSetTransform(Vector2.Zero);
            string type=unit.Corps switch {Corps.Officer=>"武将",Corps.Cavalry=>"骑兵",Corps.Infantry=>"步兵",_=>"弓兵"};
            Caption((unit.Friendly?"我军":"敌军")+" "+type,unit.Friendly?0:200,265,200,new(unit.Friendly?"9aebff":"ffb6a4"));
        }
        Fighter(defender,false);
        Fighter(attacker,true);
        if(ranged && age is >=.17f and <.45f)
        {
            float t=(age-.17f)/.28f;
            var p=new Vector2(200+sign*(-70+165*t),141-30*Mathf.Sin(t*Mathf.Pi));
            var d=new Vector2(sign,-.55f*Mathf.Cos(t*Mathf.Pi)).Normalized();
            DrawLine(p-d*56,p,new("331e10"),6,true);
            DrawLine(p-d*56,p,new("ffecbb"),3,true);
            DrawColoredPolygon([p+d*10,p-d.Orthogonal()*6,p+d.Orthogonal()*6],new("fff4ca"));
        }
        if(!ranged && age is >.13f and <.39f)
        {
            float t=(age-.13f)/.26f;
            DrawSetTransform(new(200-sign*37,152),0,new(sign,1));
            DrawArc(Vector2.Zero,113,-1.97f+2.08f*t,-.96f+2.08f*t,24,new(1,.91f,.65f,1-t),8,true);
            DrawSetTransform(Vector2.Zero);
        }
        if(damage>0)
        {
            var pos=new Vector2(140+sign*95,111-36*Mathf.Clamp((now-impact)*2,0,1));
            DrawStringOutline(Face,pos,"−"+damage,HorizontalAlignment.Center,120,36,8,new("2b1210"));
            DrawString(Face,pos,"−"+damage,HorizontalAlignment.Center,120,36,new("ffe08d"));
        }
        DrawRect(new(0,0,400,282),new("b09b6a"),false,2);
    }
}
