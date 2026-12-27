using System;
using System.Linq;
using BawangHD;
using Godot;

public partial class Main
{
    // Keep strategic coordinates independent of drawing and input scale.
    static Vector2 Pin(City c,int left,int top,int width)=>
        new(left+(int)((c.X+4)*width/256f),top+(int)(((c.Y+1)/8*8+4)*width*9/2560f));

    void Landscape(int x,int y,int w)
    {
        var texture=GD.Load<Texture2D>("res://art/terrain.png");
        panel.AddChild(new TextureRect { Position=new(x,y),Size=new(w,w*9/16),
            Texture=texture,ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,MouseFilter=MouseFilterEnum.Ignore });
        Box(x,y,w,w*9/16,"1018191a");
        Box(x,y,w,2,"c4a469");
        Box(x,y+w*9/16-2,w,2,"c4a469");
    }

    static int Home(City[] cities,byte[] ram,int player)
    {
        var owned=cities.Where(c=>c.Owner==player).ToArray();
        return (owned.FirstOrDefault(c=>ram[32*c.Id+17]==ram[0xf07+8*ram[32*c.Id]]) ??
            owned.FirstOrDefault() ?? cities[0]).Id;
    }

    void Meter(int x,int y,int w,int value,int limit,string fill)
    {
        Box(x,y,w,8,"384751");
        Box(x,y,Math.Clamp(w*value/limit,0,w),8,fill);
    }

    void Territory(int player,bool choosing)
    {
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        int capital=Home(cities,ram,player);
        const int left=700,top=190,width=1180;
        Landscape(left,top,width);
        Roads(cities,left,top,width,capital);
        foreach (var c in cities.Where(c=>c.Owner!=player))
        {
            var pt=Pin(c,left,top,width);
            Box((int)pt.X-7,(int)pt.Y-7,14,14,"221f1d");
            Box((int)pt.X-5,(int)pt.Y-5,10,10,c.Owner<0?"a39d83":Banner[c.Owner]);
        }
        foreach (var c in cities.Where(c=>c.Owner==player))
        {
            var pt=Pin(c,left,top,width);
            Stronghold(pt,player,c.Id==capital,true,.78f);
        }
        string location=choosing?"起兵之地":"本军治所";
        bool shown=Portrait(Opening.Roster(ram)[player].Name,left,25,139);
        TextAt(location+"　"+cities[capital].Name,left+(shown?172:0),71,40,ivory,true);
        TextAt($"领有　{cities.Count(c=>c.Owner==player)} 城",1640,110,26,gold);
    }

    void CommandMap()
    {
        if(page is Page.Order or Page.Review or Page.Search or Page.Record or Page.Military or Page.Allocate)
        {
            CommandSurface(900);
            return;
        }
        if(page==Page.March)
        {
            // The roster and cargo share the canvas. Show the route on review.
            CommandSurface(1248);
            return;
        }
        // During AI moves the live city records may be halfway through a transfer.
        var ram=page==Page.MonthAdvance ? recordOrder!.InitialRam : session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var recap=page==Page.MonthAdvance ? recordOrder!.Recap : null;
        int origin=recap is {From:>=0} ? recap.From : recap?.City ?? (page==Page.CityReport?reportCity:selectedCity);
        int destinationId=page switch
        {
            Page.MonthAdvance when recap is {From:>=0}=>recap.City,
            Page.MarchReview=>marchTarget,
            Page.Dispatch or Page.DispatchReview=>destination,
            Page.SchemeTarget or Page.SchemeAgent or Page.SchemeReview=>schemeCity,
            _=>-1
        };
        var city=cities[origin];
        const int x=1054,y=230,width=824;
        Band(1020,0,900,1080,"1e3641","0c1924",true);
        Band(1023,0,897,125,"304959","1a323f00",true);
        Box(1022,0,898,6,"cfb275");
        Band(1041,713,857,311,"122734","12273400",true);
        Box(1041,713,857,2,"997e50");
        Box(1020,0,2,1080,"8d754e");
        if(page is Page.Dispatch or Page.Market)
        {
            int available=Calendar.Read(ram).Orders;
            CityIcon("scroll-unfurled",x,51,42);
            TextAt($"本月余令　{available}",x+62,51,27,ivory);
        }
        TextAt(destinationId<0?city.Name:city.Name+"　→　"+cities[destinationId].Name,x,142,42,gold,true);
        Landscape(x,y,width);
        Roads(cities,x,y,width);
        foreach(var c in cities.Where(c=>c.Id!=origin && c.Id!=destinationId))
        {
            var p=Pin(c,x,y,width);
            if(page==Page.Dispatch && DispatchTarget(city,c,relocate))
            {
                Stronghold(p,c.Owner,false,false,.64f);
                continue;
            }
            Box((int)p.X-7,(int)p.Y-7,14,14,"e8dbb8");
            Box((int)p.X-6,(int)p.Y-6,12,12,Banner[c.Owner<0?7:c.Owner]);
        }
        var from=Pin(city,x,y,width);
        if(destinationId>=0)
        {
            var to=Pin(cities[destinationId],x,y,width);
            var route=new Node2D();
            panel.AddChild(route);
            route.Draw+=()=>
            {
                route.DrawLine(from,to,new Color("41261b"),7,true);
                route.DrawDashedLine(from,to,new Color("ffdf77"),4,11);
            };
            Stronghold(to,recap?.Defender ?? cities[destinationId].Owner,true,false,.78f);
        }
        Stronghold(from,recap is {From:>=0}?recap.Attacker:city.Owner,destinationId<0,true,.78f);
        if(recap!=null) DrawTurnRecap(recap,ram,x);
        else if(page is Page.Diplomacy or Page.AllianceReview or Page.AllianceTerms)
        {
            int owner=Opening.RulerIndex((byte)ally);
            foreach(var c in cities.Where(c=>c.Owner==owner)) Stronghold(Pin(c,x,y,width),owner,false,false,.64f);
            string name=OfficerName(ram[0xf07+8*ally]);
            int dx=Portrait(name,x,766,130)?x+158:x;
            TextAt(name+"军",dx,776,40,ivory,true);
            TextAt($"领有 {cities.Count(c=>c.Owner==owner)} 城",dx,850,26,gold);
        }
        else if(page==Page.Dispatch)
        {
            TextAt("选择目的地",x,721,32,ivory,true);
            TextAt(relocate?"本军城池及相邻空城":"仅限本军城池",x+473,728,24,muted);
        }
        else if(page is Page.SchemeTarget or Page.SchemeAgent or Page.SchemeReview)
        {
            TextAt(SchemeName+"　·　"+Opening.Roster(ram)[cities[destinationId].Owner].Name+"军",x,755,35,ivory,true);
            TextAt(schemeRecruit?"成功后武将将加入"+city.Name+"。":"动摇对方武将的忠诚，以便日后招揽。",x,824,28,muted);
        }
        else if(page==Page.MarchReview)
            MarchComparison(ram,city,cities[destinationId],x);
        else if(destinationId>=0)
        {
            TextAt(page is Page.Dispatch or Page.DispatchReview?"城间调度":"进军方向",x,755,35,ivory,true);
            TextAt("出发　"+city.Name+"　　　目的地　"+cities[destinationId].Name,x,824,28,muted);
        }
        else if(page==Page.MonthAdvance) DrawIncome(city,ram,x);
        else if(page is Page.Wares or Page.Purchase) GearPanel(ram);
        else if(page is not (Page.Market or Page.Service or Page.Sale or Page.Armory))
        {
            TextAt("城防与民情",x,755,34,ivory,true);
            TextAt($"统治度　{city.Control}",x,827,26,muted);
            TextAt($"防灾　{city.DisasterDefense}",x+412,827,26,muted);
            Meter(x,885,333,city.Control,100,"65b49a");
            Meter(x+412,885,333,city.DisasterDefense,99,"e1b172");
        }
    }

    void CycleCity(int step)
    {
        var own=City.ReadOpening(Rom,session!.Memory(0)).Where(c=>c.Owner==opening!.CampaignRuler)
            .Select(c=>c.Id).ToArray();
        if (own.Length==0) return;
        int n=Array.IndexOf(own,selectedCity);
        ShowMap(own[n<0 ? 0 : (n+step+own.Length)%own.Length]);
    }
}
