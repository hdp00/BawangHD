using BawangHD;
using Godot;
using System;
using System.Linq;

/// <summary>Vector terrain at map scale. Every landmark comes from the selected battle's tile table.</summary>
public partial class TacticalChart : TextureRect
{
    public const int Cell=44;
    public Action<int,int>? Pick;
    public Func<int,int,string>? Describe;
    public MarchRoutes? Routes;
    public DeploymentRoutes? Deployment;
    int Rows=>(int)Size.Y/Cell;
    public Action<string>? Preview;
    public int Mobility;
    public bool Command;
    public Func<int,int,bool>? UnitAt;
    Vector2I hover=new(-1,-1);

    public override void _Draw()
    {
        if(Deployment!=null)
        {
            var cells=Deployment.Cells.Select(p=>(p.X,Row:BattleTerrain.Row(p.Y))).ToHashSet();
            foreach(var (x,row) in cells)
            {
                var p=new Vector2(x*Cell,row*Cell);
                var q=p+new Vector2(Cell,Cell);
                var border=new Color("ffeb72");
                DrawRect(new Rect2(p+new Vector2(2,2),new Vector2(Cell-4,Cell-4)),new Color("ffd36466"));
                if(!cells.Contains((x-1,row))) DrawLine(p,new(p.X,q.Y),border,4);
                if(!cells.Contains((x+1,row))) DrawLine(new(q.X,p.Y),q,border,4);
                if(!cells.Contains((x,row-1))) DrawLine(p,new(q.X,p.Y),border,4);
                if(!cells.Contains((x,row+1))) DrawLine(new(p.X,q.Y),q,border,4);
            }
        }
        if(hover.X>=0 && hover.Y>=0 && hover.X<BattleTerrain.Width && hover.Y<Rows)
        {
            var box=new Rect2(hover.X*Cell,hover.Y*Cell,Cell,Cell);
            DrawRect(box,new Color("ffedb740"));
            DrawRect(box,new Color("fff3c4"),false,2);
        }
        if(Routes==null) return;
        Vector2 Center(int x,int row)=>new(x*Cell+Cell/2,row*Cell+Cell/2);
        var reachable=new Color("168eb26d");
        var edge=new Color("c1fbfbb0");
        for(int row=0;row<Rows;row++)
        for(int x=0;x<BattleTerrain.Width;x++)
        {
            int nativeY=BattleTerrain.NativeY(row);
            int cost=Routes.Cost(x,nativeY);
            if(cost>Mobility) continue;
            var cell=new Rect2(x*Cell+1,row*Cell+1,Cell-2,Cell-2);
            DrawRect(cell,reachable);
            DrawRect(cell,edge,false,1);
        }
        if(hover.X<0 || hover.Y<0 || hover.X>=BattleTerrain.Width || hover.Y>=Rows) return;
        int y=BattleTerrain.NativeY(hover.Y);
        if(Routes.Cost(hover.X,y)>Mobility || Command && Routes.Cost(hover.X,y)==0) return;
        foreach(var step in Routes.Steps(hover.X,y))
        {
            var to=Center(step.X,BattleTerrain.Row(step.Y));
            var from=to+Cell*(step.Direction switch
            {
                Pad.Left=>Vector2.Right,Pad.Right=>Vector2.Left,Pad.Up=>Vector2.Down,_=>Vector2.Up
            });
            DrawLine(from,to,new Color("173543"),8,true);
            DrawLine(from,to,new Color("ffe399"),4,true);
            var forward=(to-from).Normalized();
            var side=forward.Orthogonal();
            var point=to-forward*10;
            DrawPolyline([point-forward*7+side*6,point,point-forward*7-side*6],new Color("142d37"),6,true);
            DrawPolyline([point-forward*7+side*6,point,point-forward*7-side*6],new Color("ffdf89"),3,true);
        }
        var goal=Center(hover.X,hover.Y);
        DrawRect(new Rect2(goal-new Vector2(21,21),new Vector2(42,42)),new Color("452b18"),false,4);
        DrawRect(new Rect2(goal-new Vector2(21,21),new Vector2(42,42)),new Color("ffe697"),false,2);
        DrawCircle(goal,11,new Color("183541"));
        DrawCircle(goal,8,new Color("ffe399"));
        DrawCircle(goal,4,new Color("974629"));
    }

    public override void _Ready()
    {
        MouseExited+=()=>
        {
            if(hover.X<0) return;
            hover=new(-1,-1);
            Preview?.Invoke("");
            QueueRedraw();
        };
    }

    public override string _GetTooltip(Vector2 atPosition)=>Preview==null?DescribeCell(atPosition):"";

    string DescribeCell(Vector2 atPosition)
    {
        int x=(int)(atPosition.X/Cell),row=(int)(atPosition.Y/Cell);
        if (x is <0 or >=BattleTerrain.Width || row<0 || row>=Rows) return "";
        int y=BattleTerrain.NativeY(row);
        string info=Describe?.Invoke(x,y) ?? "";
        if(Routes==null || UnitAt?.Invoke(x,y)==true && (Command || Routes.Cost(x,y)!=0)) return info;
        int cost=Routes.Cost(x,y);
        return info+(cost==int.MaxValue?"　无法到达":cost==0?"　当前位置":
            cost>Mobility?$"　需要 {cost} 点机动力":$"　移至此格消耗 {cost}　剩余 {Mobility-cost}");
    }

    public override void _GuiInput(InputEvent e)
    {
        if((Routes!=null || Preview!=null) && e is InputEventMouseMotion motion)
        {
            var next=new Vector2I((int)(motion.Position.X/Cell),(int)(motion.Position.Y/Cell));
            if((uint)next.X>=BattleTerrain.Width || (uint)next.Y>=Rows) return;
            if(next!=hover)
            {
                hover=next;
                Preview?.Invoke(DescribeCell(motion.Position));
                MouseDefaultCursorShape=UnitAt?.Invoke(next.X,BattleTerrain.NativeY(next.Y))==true ||
                    Routes!=null && Routes.Cost(next.X,BattleTerrain.NativeY(next.Y))<=Mobility ?
                    CursorShape.PointingHand : CursorShape.Cross;
                QueueRedraw();
            }
        }
        if (e is not InputEventMouseButton { ButtonIndex:MouseButton.Left } click) return;
        int x=(int)(click.Position.X/Cell),row=(int)(click.Position.Y/Cell);
        AcceptEvent();
        if(click.Pressed)
        {
            pressedCell=new(x,row);
            return;
        }
        var origin=pressedCell;
        pressedCell=null;
        if(origin==new Vector2I(x,row) && new Rect2(Vector2.Zero,Size).HasPoint(click.Position))
            Pick?.Invoke(x,BattleTerrain.NativeY(row));
    }

    Vector2I? pressedCell;
}

internal partial class UnitStandard : Control
{
    public bool Friendly,Commander,Garrison,Trapped;
    public int Troops;
    public bool Selected,Marching,WideNumber;
    public required ImageTexture Figure;

    // A single digit fits in front of the brow. Wide numbers sit above
    // the trailing cape, away from the face even for an officer in a scarf.
    int PlateWidth=>WideNumber?18:12;
    int PlateLeft=>Friendly!=WideNumber?TacticalChart.Cell-PlateWidth:0;
    public Vector2 NumberOffset=>new(PlateLeft+PlateWidth/2-11,WideNumber?-1:-2);

    public override void _Draw()
    {
        Color ink=new("101624"),gold=new("ffcf62"),shine=new(Friendly?"8cedff":"ff996b");
        if(Selected || Marching)
        {
            var rim=Marching?shine:new Color("ffdf79");
            DrawRect(new(0,0,44,44),new Color("19223380"));
            DrawRect(new(0,0,44,44),rim,false,2);
        }
        DrawRect(new(6,35,32,3),new Color("09162091"));
        DrawTexture(Figure,new(Friendly?-1:1,0));
        if(Trapped) DrawRect(new(1,1,42,36),new Color("ef99ff"),false,2);

        DrawRect(new(PlateLeft,0,PlateWidth,15),Commander?gold:ink);
        DrawRect(new(PlateLeft+1,1,PlateWidth-2,13),new Color(Friendly?"0e325b":"671f2c"));
        if(Garrison)
        {
            int x=Friendly?0:33;
            DrawRect(new(x,29,11,9),ink);
            DrawRect(new(x+1,33,9,3),gold);
            for(int i=1;i<=7;i+=3) DrawRect(new(x+i,30,2,3),gold);
        }
        DrawRect(new(2,38,40,6),ink);
        int bar=Math.Clamp((int)Math.Ceiling(36*Troops/1000d),0,36);
        if(bar>0) DrawRect(new(4,39,bar,3),new Color(Troops<300?"ff994f":"b7e490"));
    }
}

internal partial class TerrainInk : Control
{
    const int Cell=TacticalChart.Cell;
    public BattleTerrain Land=null!;
    static readonly Color Jade=new("428893"), Light=new("e1d5a2");
    readonly Texture2D sprites=GD.Load<Texture2D>("res://art/battle-ground.png");

    // Padded atlas regions retain transparent silhouettes, even at the smallest window scale.
    public static Rect2 Sprite(int index)=>new Rect2((index%3)*420,index/3*413,416,409);

    void Landmark(int index,Vector2 p,float w,float h)
    {
        DrawTextureRectRegion(sprites,new Rect2(p-new Vector2(w/2,h/2),new Vector2(w,h)),Sprite(index));
    }
    static Vector2 Center(int column,int row)=>new(column*Cell+Cell/2,row*Cell+Cell/2);

    public override void _Draw()
    {
        var rng=new Random(1459);
        TerrainKind At(int x,int row)=>Land[x,BattleTerrain.NativeY(row)];
        bool Water(int x,int row)=>x>=0 && row>=0 && x<BattleTerrain.Width && row<Land.Rows &&
                                   At(x,row)==TerrainKind.Water;
        void Each(Action<int,int,Vector2> draw)
        {
            for(int y=0;y<Land.Rows;y++)
            for(int x=0;x<BattleTerrain.Width;x++) draw(x,y,Center(x,y));
        }

        DrawRect(new Rect2(Vector2.Zero,Size),new Color("c8bf83"));
        // Broad drifts of ochre and meadow green continue across tile boundaries.
        for(int i=0;i<1100;i++)
        {
            var p=new Vector2(rng.Next((int)Size.X),rng.Next((int)Size.Y));
            DrawCircle(p,rng.Next(14,102),new Color(i%2==0?"6d8e3b14":"ffe3a214"));
        }
        Each((x,y,p)=>
        {
            float grain=(float)(Math.Sin(x*.58+y*.51)+Math.Cos(y*.75-x*.21))*.038f;
            var tint=At(x,y)==TerrainKind.Type1 ? new Color("bd86525e") : new Color(.25f,.36f,.16f,.13f+grain);
            DrawRect(new Rect2(p-new Vector2(22,22),new Vector2(Cell,Cell)),tint);
            if(At(x,y)!=TerrainKind.Water)
            {
                for(int j=-1;j<=1;j++)
                for(int i=-1;i<=1;i++)
                {
                    if(!Water(x+i,y+j)) continue;
                    var bank=p+new Vector2(21*i,21*j);
                    DrawCircle(bank,22,new Color("4c925119"));
                    DrawCircle(bank,14,new Color("4c823719"));
                }
            }
            for(int i=0;i<6;i++)
            {
                var q=p+new Vector2(rng.Next(-20,18),rng.Next(-19,20));
                DrawLine(q,q+new Vector2(rng.Next(2,8),-1),new Color("675c372b"),1.2f,true);
            }
            if (At(x,y)==TerrainKind.Plain && rng.Next(4)==0)
            {
                var q=p+new Vector2(rng.Next(-12,12),rng.Next(-12,12));
                for(int k=-1;k<=1;k++)
                    DrawLine(q,q+new Vector2(4*k,rng.Next(-7,-2)),new Color("71693192"),1.6f,true);
            }
        });

        // Paint connected banks first, then the channel. The center of every water cell stays water.
        foreach(var (width,color) in new[]{(46f,new Color("807e50")),(43f,Light),(39f,new Color("6aaba0")),
                     (35f,Jade),(24f,new Color("28647c"))})
        {
            Each((x,y,p)=>
            {
                if (!Water(x,y)) return;
                DrawCircle(p,width/2,color);
                foreach(var d in new Vector2I[]{Vector2I.Right,Vector2I.Down,Vector2I.Left,Vector2I.Up})
                {
                    int nx=x+d.X,ny=y+d.Y;
                    if (Water(nx,ny) || nx<0 || ny<0 || nx>=BattleTerrain.Width || ny>=Land.Rows)
                        DrawLine(p,p+new Vector2(d.X,d.Y)*Cell*.51f,color,width);
                }
                if (Water(x+1,y) && Water(x,y+1) && Water(x+1,y+1))
                    DrawRect(new Rect2(p,new Vector2(Cell,Cell)),color);
            });
        }
        Each((x,y,p)=>
        {
            switch(At(x,y))
            {
                case TerrainKind.Water:
                    int ripples=rng.Next(1,4);
                    for(int i=0;i<ripples;i++)
                    {
                        var q=p+new Vector2(rng.Next(-11,6),i*8-10+rng.Next(3));
                        DrawPolyline([q,q+new Vector2(4,1),q+new Vector2(9,-1),q+new Vector2(13,0)],new Color("d6ead86b"),1.3f,true);
                    }
                    break;
                case TerrainKind.Forest:
                    DrawCircle(p+new Vector2(1,5),21,new Color("33462866"));
                    Landmark(rng.Next(3,6),p-new Vector2(0,2),rng.Next(48,56),rng.Next(46,54));
                    break;
                case TerrainKind.Mountain:
                    DrawCircle(p+new Vector2(0,5),23,new Color("4b4e3e48"));
                    Landmark(rng.Next(3),p-new Vector2(0,4),rng.Next(55,64),rng.Next(52,64));
                    break;
                case TerrainKind.Village1 or TerrainKind.Village2 or TerrainKind.Village3:
                    Landmark(7,p,48,48);
                    break;
            }
        });
        for(int x=1;x<BattleTerrain.Width;x++) DrawLine(new(x*Cell,0),new(x*Cell,Size.Y),new Color("32290732"),1.15f);
        for(int y=1;y<Land.Rows;y++) DrawLine(new(0,y*Cell),new(Size.X,y*Cell),new Color("32290732"),1.15f);
        Each((x,y,p)=>
        {
            if(At(x,y)!=TerrainKind.Fort) return;
            DrawCircle(p,44,new Color("552f1966"));
            DrawArc(p,42,0,Mathf.Tau,60,new Color("ffe699"),3,true);
            Landmark(6,p-new Vector2(0,8),94,88);
            DrawRect(new Rect2(p.X-22,p.Y-22,44,44),new Color("ffe890"),false,2);
        });
        DrawRect(new Rect2(Vector2.Zero,Size),new Color("8d7045"),false,4);
    }
}
