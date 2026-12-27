using BawangHD;
using Godot;
using System.Collections.Generic;
using System.Linq;

// Routes sit below every tower, seal and hit area. Ownership and treaties affect
// orders, never the road network. The cartridge has two entries for each road.
internal partial class CityRoads : Node2D
{
    internal readonly List<(int From,int To)> Links=new();
    internal Vector2[] Pins=[];
    internal int Selected;
    internal float Unit;
    internal bool Strategic;

    // On the full map selection changes only the ink. Keep the compact
    // overview's stronger contrast at its much smaller scale.
    internal (Color Ink,float Width,Color Edge,float EdgeWidth) Stroke(bool active)
    {
        if(Strategic)
            return (new Color(active?"f5d176c4":"e7dbc780"),2.5f*Unit,new Color("2a241b65"),4*Unit);
        return (new Color(active?"ffdf65":"ebd4a0dc"),(active?4.5f:2.5f)*Unit,
            new Color(active?"47270e":"271d15ce"),(active?8:5)*Unit);
    }

    public override void _Draw()
    {
        foreach(bool active in new[]{false,true})
        foreach(var (a,b) in Links)
        {
            if(active!=(a==Selected || b==Selected)) continue;
            var from=Pins[a];
            var to=Pins[b];
            Vector2[] path=[from,to];
            var stroke=Stroke(active);
            if(active && !Strategic) DrawPolyline(path,new Color("ffb62a50"),13*Unit,true);
            DrawPolyline(path,stroke.Edge,stroke.EdgeWidth,true);
            DrawPolyline(path,stroke.Ink,stroke.Width,true);
        }
    }
}

public partial class Main
{
    void Roads(City[] cities,int left,int top,int width,int selected=-1)
    {
        var layer=new CityRoads {
            Selected=selected,Unit=width/1440f,
            Strategic=page is Page.Map or Page.Target or Page.SchemeMap or Page.ScoutMap,
            Pins=cities.Select(c=>Pin(c,left,top,width)).ToArray()
        };
        for(int i=0;i<cities.Length;i++)
            for(int j=i+1;j<cities.Length;j++)
                if(Adjacent(i,j)) layer.Links.Add((i,j));
        panel.AddChild(layer);
    }
}
