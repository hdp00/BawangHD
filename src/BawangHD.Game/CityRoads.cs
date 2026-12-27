using BawangHD;
using Godot;
using System.Collections.Generic;
using System.Linq;

// Routes sit below every tower, seal and hit area. Ownership and treaties affect
// orders, never the road network. The cartridge has two entries for each road.
internal partial class CityRoads : Node2D
{
    internal IReadOnlyList<(int From,int To)> Links=[];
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
        DrawRoads(false);
        DrawRoads(true);
    }

    void DrawRoads(bool active)
    {
        var stroke=Stroke(active);
        Vector2[] path=new Vector2[2];
        foreach(var (a,b) in Links)
        {
            if(active!=(a==Selected || b==Selected)) continue;
            path[0]=Pins[a];
            path[1]=Pins[b];
            if(active && !Strategic) DrawPolyline(path,new Color("ffb62a50"),13*Unit,true);
            DrawPolyline(path,stroke.Edge,stroke.EdgeWidth,true);
            DrawPolyline(path,stroke.Ink,stroke.Width,true);
        }
    }
}

public partial class Main
{
    // Only topology is fixed by the verified cartridge. Pins, highlighting
    // and permission to issue a command still depend on the current view.
    IReadOnlyList<(int From,int To)>? roadLinks;
    IReadOnlyList<(int From,int To)> ReadRoadLinks(int count)
    {
        var links=new List<(int From,int To)>();
        for(int i=0;i<count;i++)
            for(int j=i+1;j<count;j++)
                if(Adjacent(i,j)) links.Add((i,j));
        return links.AsReadOnly();
    }

    void Roads(City[] cities,int left,int top,int width,int selected=-1)
    {
        var layer=new CityRoads {
            Links=roadLinks??=ReadRoadLinks(cities.Length),
            Selected=selected,Unit=width/1440f,
            Strategic=page is Page.Map or Page.Target or Page.SchemeMap or Page.ScoutMap,
            Pins=cities.Select(c=>Pin(c,left,top,width)).ToArray()
        };
        panel.AddChild(layer);
    }
}
