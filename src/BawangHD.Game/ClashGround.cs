using Godot;
using BawangHD;
using System;

/// <summary>Original HD scenery. Draw once behind the animated soldiers.</summary>
public partial class ClashGround : Control
{
    public TerrainKind Terrain;
    public bool Mirror;
    public Font Face=null!;
    const int West=6*83,East=12*83,North=4*60,South=7*60;
    internal int OuterGate=>Mirror?W-West:West;
    internal int InnerGate=>Mirror?W-East:East;
    readonly Texture2D sheet=GD.Load<Texture2D>("res://art/gate.png");
    const int W=1328,H=600;

    public override void _Draw()
    {
        var random=new Random(241);
        var (edge,center)=Terrain switch {
            TerrainKind.Fort=>("303741","796754"),
            TerrainKind.Water=>("163643","367082"),
            TerrainKind.Mountain=>("343131","776451"),
            TerrainKind.Forest=>("162f29","43603f"),
            _=>("303b30","8a7046")
        };
        for(int y=0;y<H;y+=4)
        {
            float blend=Mathf.Sin(y*Mathf.Pi/H);
            DrawRect(new Rect2(0,y,W,4),new Color(edge).Lerp(new Color(center),blend));
        }
        // Atlas cells: a wall walk with towers and a separate unoccupied field.
        if(Terrain!=TerrainKind.Water)
        {
            var shade=Terrain switch {TerrainKind.Forest=>"809973",TerrainKind.Mountain=>"998d86",_=>"c5bba4"};
            DrawTextureRectRegion(sheet,new(0,0,W,H),new(890,20,880,820),new(shade));
        }
        if(Terrain==TerrainKind.Fort) Fortress();
        else if(Terrain!=TerrainKind.Plain)
        {
            bool water=Terrain==TerrainKind.Water;
            for(int i=0;i<1350;i++)
            {
                int x=random.Next(W),y=random.Next(H);
                var c=new Color(i%2==0?"e3d88a44":"161d1a56");
                DrawLine(new(x,y),new(x+random.Next(4,water?72:28),y-1),c,random.Next(1,4));
                if(!water && i%5==0)
                {
                    DrawLine(new(x,y),new(x-4,y-6),c,2);
                    DrawLine(new(x,y),new(x+3,y-8),c,2);
                }
            }
            if(Terrain is TerrainKind.Forest or TerrainKind.Mountain)
                for(int i=0;i<32;i++)
                {
                    int x=random.Next(W),y=i%2==0?random.Next(34,94):random.Next(580,620);
                    bool tree=Terrain==TerrainKind.Forest;
                    DrawColoredPolygon([new(x-35,y),new(x-9,y-52),new(x+22,y-19),new(x+29,y)],
                        new Color(tree?"203b2d":"393536"));
                    DrawColoredPolygon([new(x-35,y),new(x-9,y-52),new(x-5,y-22),new(x-17,y-8)],
                        new Color(tree?"506540":"776b60"));
                }
        }
        DrawRect(new Rect2(0,0,W,H),new Color("b9945b"),false,3);
    }

    void Fortress()
    {
        // In local map coordinates the attacker is always on the left.
        DrawSetTransform(new(Mirror?W:0,0),0,new(Mirror?-1:1,1));
        DrawTextureRectRegion(sheet,new(East,0,W-East,H),new(120,231,429,650),new("cacac3"));
        DrawTextureRectRegion(sheet,new(West,North,East-West,South-North),new(18,287,838,343),new("fff0cc"));
        DrawRect(new(West,North,East-West,South-North),new("ffc46b45"));
        foreach(int y in new[]{North,South})
        {
            bool upper=y==North;
            int start=upper?0:y,height=upper?North:H-South;
            DrawTextureRectRegion(sheet,new(West,start,East-West,height),new(5,235,875,height*2),new("adafa9"));
            for(int x=West;x<=East;x+=East-West)
            {
                int sx=x==West?x:x-30;
                DrawRect(new(sx,start,30,height),new("1b1c23"));
                for(int i=start;i<start+height;i+=30)
                    DrawTextureRectRegion(sheet,new(sx+2,i,26,28),new(202,117,58,54));
            }
            // Wall faces stop at the lane. The roof silhouettes remain upright when defending.
            int edge=upper?y-111:y+2;
            DrawRect(new(West,edge+4,East-West,111),new("141417aa"));
            DrawTextureRectRegion(sheet,new(West,edge,East-West,111),new(0,0,885,221));
            DrawLine(new(West,y),new(East,y),new("ffdb88"),3,true);
            int ladder=10*83+41;
            for(int i=-1;i<=1;i+=2)
                DrawLine(new(ladder+16*i,y-29),new(ladder+16*i,y+29),new("321b10"),7);
            for(int i=-26;i<30;i+=9)
                DrawLine(new(ladder-16,y+i),new(ladder+16,y+i),new("dda55b"),5);
        }
        foreach(int x in new[]{West,East})
        {
            // Two open red door leaves, brass fittings and a marked threshold.
            int sign=x==West?1:-1;
            for(int i=0;i<2;i++)
            {
                int y=i==0?North+10:South-10;
                DrawLine(new(x,y),new(x+sign*97,y),new("382021"),21);
                DrawLine(new(x,y),new(x+sign*97,y),new("a03720"),13);
                for(int j=9;j<100;j+=18) DrawCircle(new(x+sign*j,y),3,new("ffcc68"));
                DrawCircle(new(x,y),12,new("3d2118"));
                DrawCircle(new(x,y),8,new("ffda7a"));
            }
            for(int y=North+31;y<South-25;y+=17)
                DrawLine(new(x,y),new(x,y+9),new("ffe1a48c"),3);
            for(int j=0;j<2;j++)
            {
                int a=x-11+j*22;
                DrawPolyline([new(a-9,311),new(a+9,330),new(a-9,349)],new("31241899"),10,true);
                DrawPolyline([new(a-9,311),new(a+9,330),new(a-9,349)],new("ffe3a3"),5,true);
            }
        }
        DrawSetTransform(Vector2.Zero);
        void Plaque(int x,string label)
        {
            DrawRect(new(x-54,75,108,43),new("141b21f5"));
            DrawRect(new(x-54,75,108,43),new("e6c085"),false,2);
            DrawString(Face,new(x-53,106),label,HorizontalAlignment.Center,106,25,new("ffe3aa"));
        }
        Plaque(OuterGate+(Mirror?-61:61),"外门");
        Plaque(InnerGate+(Mirror?61:-61),"内门");
    }
}
