using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    GovernorOrder? governor=>ActiveOrder as GovernorOrder;
    ScoutOrder? scout=>ActiveOrder as ScoutOrder;
    readonly OfficerSort intelSort=new();

    void ReviewGovernor()
    {
        try { DrawGovernor(new GovernorOrder(session!,Rom,rosterRow)); }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawGovernor(GovernorOrder order)
    {
        commands.Current=order;
        Reset(Page.Appoint);
        TextAt(order.Source.Name+"　 /　 驻将",104,103,26,gold);
        TextAt("任命太守",98,174,58,ivory,true);
        bool same=order.Candidate==order.Previous;
        void OfficerCard(Officer o,int y,string title)
        {
            int x=Portrait(OfficerName(o),104,y,134)?280:104;
            TextAt(title,x,y,26,gold);
            TextAt(OfficerName(o),x,y+48,43,ivory,true);
            TextAt($"带兵 {o.Troops:N0}　　 体力 {o.Health}",484,y+7,26,ivory);
            TextAt($"武 {o.Force}　　智 {o.Intellect}　　德 {o.Virtue}",484,y+65,26,gold);
        }
        OfficerCard(order.Previous,310,"现任太守");
        OfficerCard(order.Candidate,503,"拟任太守");
        TextAt("任命不耗令。敌军来袭时，首位驻将担任守城主将。",104,699,27,gold);
        var ok=ActionAt("确认任命",104,792,330,Appoint,true,78);
        var back=ActionAt("返回驻将",471,792,312,()=>ShowRoster(rosterRow,7),false,78);
        (same?back:ok).GrabFocus();
        status.Text=same?"这名武将已是太守。":"所选武将将与原太守交换驻将顺序。";
    }

    void Appoint()
    {
        if(governor==null) return;
        try
        {
            var prior=Checkpoint();
            var name=OfficerName(governor.Candidate);
            governor.Confirm();
            Remember(prior);
            ShowRoster();
            status.Text=$"{name} 担任太守，命令书未变";
        }
        catch(InvalidOperationException e) { ShowRoster(rosterRow); status.Text=e.Message; }
    }

    // Only previously paid missions restored from old saves enter these screens.
    void ScoutStep(Action<ScoutOrder> action,Action draw)
    {
        if(scout==null) return;
        var prior=Checkpoint();
        try
        {
            action(scout);
            draw();
            Remember(prior);
        }
        catch(InvalidOperationException e)
        {
            Resume(GameSave.Load(session!,Rom,prior));
            status.Text=e.Message;
        }
    }

    void InspectCity(int id)=>ScoutStep(s=>s.Inspect(id),DrawIntelligence);
    void ScoutAgain()=>ScoutStep(s=>s.ChooseAgain(),()=>ShowMap(selectedCity,scouting:true));
    void EndScouting()=>ScoutStep(s=>s.End(),()=>
    {
        commands.Current=null;
        ShowMap(selectedCity);
    });

    void CloseCityIntel()=>ShowMap(selectedCity);

    // This view never creates a ScoutOrder. Browsing another city also leaves
    // the original map selection intact until the player explicitly locates it.
    int intelCity;
    void ShowCityIntel(int id,int step=0)
    {
        intelCity=id;
        DrawCityIntel(id,false,step);
    }
    void DrawIntelligence()=>DrawCityIntel(scout!.Target,true,0);

    void DrawCityIntel(int id,bool paid,int step)
    {
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var city=cities[id];
        var officers=DomesticOrder.Officers(ram,id);
        Reset(paid?Page.ScoutReport:Page.CityIntel);
        Box(0,0,1920,1080,"091826");
        Landscape(0,135,680);
        Box(0,134,680,386,"10253588");
        Roads(cities,0,135,680,id);
        foreach(var other in cities.Where(c=>c.Id!=id))
        {
            var p=Pin(other,0,135,680);
            Box((int)p.X-6,(int)p.Y-6,12,12,Adjacent(id,other.Id)?"ffdf65":"e8dbb8");
            Box((int)p.X-4,(int)p.Y-4,8,8,Banner[other.Owner<0?7:other.Owner]);
        }
        Stronghold(Pin(city,0,135,680),city.Owner,true,city.Owner==session.Context.Ruler,.72f);
        TextAt(city.Name,55,32,55,ivory,true);
        TextAt($"{id+1:D2}　/　{cities.Length} 城",429,53,24,muted);
        if(city.Owner>=0 && officers.Length>0)
        {
            TextAt("君主　"+OfficerName(Opening.RulerId(ram,city.Owner)),55,541,30,ivory,true);
            TextAt("太守　"+OfficerName(officers[0]),353,541,30,ivory,true);
        }
        else TextAt("空城　·　无人驻守",55,541,30,ivory,true);
        Box(55,600,560,2,"51606a");
        (string Title,int Value)[] fields=[
            ("金",city.Gold),("米",city.Rice),("人口",city.Population),("宝物",city.Treasures),
            ("土地",city.Land),("产业",city.Industry),("统治度",city.Control),("防灾",city.DisasterDefense),
            ("带兵",city.Soldiers),("后备",city.Reserve)];
        for(int i=0;i<fields.Length;i++)
        {
            int x=55+300*(i%2),y=614+i/2*48;
            TextAt(fields[i].Title,x,y,24,muted);
            var number=TextAt(fields[i].Value.ToString("N0"),x+87,y-2,27,i<2?gold:ivory);
            number.Size=new(173,40);
            number.HorizontalAlignment=HorizontalAlignment.Right;
        }
        Box(680,0,1240,1080,"101f2d");
        bool vacant=officers.Length==0 && !paid;
        var headings=vacant ? IntelNeighbors(ram,cities,id) :
            IntelRoster(ram,officers,()=>DrawCityIntel(id,paid,step));
        if(paid)
        {
            var next=ActionAt("继续侦察",55,915,265,ScoutAgain,true,74);
            var end=ActionAt("结束侦察",350,915,263,EndScouting,false,74);
            next.FocusNeighborTop=end.FocusNeighborTop=headings[0].GetPath();
            foreach(var button in headings) button.FocusNeighborBottom=next.GetPath();
            next.GrabFocus();
        }
        else
        {
            var prev=ActionAt("上一城",55,866,265,()=>ShowCityIntel((id+cities.Length-1)%cities.Length,-1));
            var next=ActionAt("下一城",350,866,263,()=>ShowCityIntel((id+1)%cities.Length,1));
            var back=ActionAt("返回地图",55,952,265,CloseCityIntel,true);
            if(id!=selectedCity) ActionAt("定位此城",350,952,263,()=>ShowMap(id));
            prev.FocusNeighborTop=next.FocusNeighborTop=headings[0].GetPath();
            if(vacant) headings[^1].FocusNeighborBottom=next.GetPath();
            else foreach(var button in headings) button.FocusNeighborBottom=next.GetPath();
            (step<0?prev:step>0?next:back).GrabFocus();
        }
        MenuButton(1694,40,150);
        status.MoveToFront();
        status.Position=new(737,954);
        status.Text=paid?"继续选城不额外消耗命令书":vacant?"选择相邻城池查看城况与驻将。":"金色姓名为太守。查看城况与驻将不消耗命令书。";
    }

    Button[] IntelNeighbors(byte[] ram,City[] cities,int id)
    {
        var nearby=cities.Where(c=>Adjacent(id,c.Id)).ToArray();
        var rulers=Opening.Roster(ram);
        var rows=new Button[nearby.Length];
        TextAt($"相邻城池　{nearby.Length} 座",728,52,32,gold,true);
        int[] xs=[768,990,1220,1380,1560,1715];
        string[] columns=["城池","势力","驻将","带兵","金","米"];
        for(int j=0;j<columns.Length;j++) TextAt(columns[j],xs[j],144,23,muted);
        for(int i=0;i<nearby.Length;i++)
        {
            var city=nearby[i];
            int y=197+89*i;
            var row=ActionAt("",724,y,1140,()=>ShowCityIntel(city.Id),false,75);
            row.AccessibilityName="查看"+city.Name;
            string faction=city.Owner<0?"空城":rulers[city.Owner].Name+"军";
            string[] cells=[city.Name,faction,city.Officers.ToString(),city.Soldiers.ToString("N0"),
                city.Gold.ToString("N0"),city.Rice.ToString("N0")];
            Box(741,y+16,8,43,Banner[city.Owner<0?7:city.Owner]);
            for(int j=0;j<cells.Length;j++) TextAt(cells[j],xs[j],y+17,26,j==0?gold:ivory,j==0);
            rows[i]=row;
        }
        return rows;
    }

    Button[] IntelRoster(byte[] ram,Officer[] officers,Action redraw)
    {
        TextAt($"驻将　{officers.Length} 人",728,52,32,gold,true);
        var headings=SortBar(intelSort,993,49,560,redraw);
        var order=intelSort.Rows(officers,ram);
        string[] labels=["武将","兵种","等级","体力","武力","智力","德行","忠诚","带兵","经验","武器","防具"];
        int[] xs=[729,898,974,1050,1126,1202,1278,1354,1430,1520,1596,1740];
        for(int j=0;j<xs.Length;j++) TextAt(labels[j],xs[j],144,23,muted);
        for(int i=0;i<officers.Length;i++)
        {
            int y=207+i*71;
            var o=officers[order[i]];
            byte gear=Equipment.Worn(ram,o);
            var name=OfficerName(o);
            Box(724,y-14,1150,1,"526375");
            int start=Portrait(name,727,y-3,45)?782:729;
            TextAt(name,start,y,26,order[i]==0?gold:ivory,true);
            var stats=ScoutOrder.Attributes(ram,o);
            string[] row=[ScoutOrder.TroopType(ram,o),stats.Level.ToString(),o.Health.ToString(),o.Force.ToString(),o.Intellect.ToString(),o.Virtue.ToString(),
                stats.Loyalty==100?"—":stats.Loyalty.ToString(),o.Troops.ToString(),stats.Experience.ToString(),
                Equipment.Weapon(gear).Name,Equipment.Protection(gear).Name];
            for(int j=0;j<row.Length;j++) TextAt(row[j],xs[j+1]+(j==0?11:0),y+2,j>=9?22:24,j==0?gold:ivory);
        }
        return headings;
    }
}
