using Godot;
using System.Linq;
using BawangHD;

public partial class Main
{
    int selectedCity;
    static readonly string[] Banner = ["216345","235483","a23a24","713e77","925325","23656b","693431","4a4a43"];

    bool Adjacent(int from,int to)=>City.Adjacent(Rom,from,to);

    bool MarchTarget(City c,City origin,byte[] ram)=>ExpeditionOrder.CanTarget(Rom,ram,origin,c);

    void CancelTarget()
    {
        if(rosterRow>=0) ShowRoster(rosterRow,5);
        else ShowMap(selectedCity);
    }

    void ShowMap(int? id=null,bool targeting=false,bool focusRoster=false,bool scouting=false,bool scheming=false)
    {
        targeting|=scheming;
        if(!targeting) rosterRow=-1;
        if(queuedHandoff is {} handoff)
        {
            queuedHandoff=null;
            selectedCity=session!.Context.City;
            DrawMonthAdvance(handoff,false);
            return;
        }
        if(session!.Context.Scene==PlayScene.Unified) { ShowUnification(); return; }
        if(session.Context.Scene==PlayScene.Succession) { ShowSuccession(); return; }
        if(session.Context.Scene==PlayScene.Defense)
        {
            selectedCity=session.Context.City;
            ShowBattle();
            return;
        }
        if(session.Context.Scene==PlayScene.CityReport) { ShowCityReport(); return; }
        var m=session.Memory(0);
        var rulers=Opening.Roster(m);
        var cities=City.ReadOpening(Rom,m);
        int player=opening!.CampaignRuler;
        int home=Home(cities,m,player);
        selectedCity=id ?? home;
        opening.Browse(selectedCity);
        var current=cities[selectedCity];
        bool ours=current.Owner==player;
        bool browsing=!targeting && !scouting;
        Reset(scheming?Page.SchemeMap:scouting?Page.ScoutMap:targeting?Page.Target:Page.Map);
        CommandSurface(1440);
        Landscape(0,122,1440);
        Box(0,124,1440,806,"0b1e2b46");
        Roads(cities,0,122,1440,selectedCity);
        Band(26,952,716,104,"1a3441","101e2900");
        Box(26,952,5,104,"d4af6c");
        TextAt("天下舆图",42,25,49,ivory,true);
        Box(295,31,2,58,"816747");
        TextAt(DateLabel(),332,42,26,gold);
        var date=Calendar.Read(m);
        if(date.Active==player)
        {
            TextAt("命令书",669,42,25,muted);
            for(int i=0;i<System.Math.Min(5,date.Orders);i++)
            {
                int x=773+26*i;
                Box(x,44,19,33,"c9a369");
                Box(x+3,47,13,27,"e7c891");
                Box(x+2,59,15,4,"a64129");
            }
            TextAt(date.Orders.ToString(),920,37,32,gold);
        }
        Box(1000,37,8,46,Banner[player]);
        TextAt($"{rulers[player].Name}军 · {rulers[player].Cities}城",1020,40,26,ivory,true);
        MenuButton(1712,35,145);
        TextAt(scheming?SchemeName+"选城":scouting?"侦察城池":targeting?"出征目标":ours?"本军城池":current.Owner<0?"无人驻守":"他军城池",1494,44,26,gold);

        bool Candidate(City c)=>scheming ? c.Owner>=0 && c.Owner!=player : MarchTarget(c,current,m);
        var nearest=targeting ? cities.Where(Candidate)
            .OrderBy(c=>System.Math.Abs(c.X-current.X)+System.Math.Abs(c.Y-current.Y)).FirstOrDefault() : null;
        var targetName=!browsing?TextAt("",1496,scouting?608:444,40,ivory,true):null;
        foreach(var c in cities)
        {
            int index=c.Id;
            bool friendly=c.Owner==player;
            bool blocked=scouting ? c.Owner<0 : targeting && !Candidate(c);
            var center=Pin(c,0,122,1440);
            int x=(int)center.X,y=(int)center.Y;
            // One hit area covers the gate and its seal. Adjacent centres are
            // separated by at least 90 horizontally or 81 vertically.
            var b=ActionAt("",x-39,y-45,88,()=>
            {
                if(scouting) InspectCity(index);
                else if(scheming) { schemeCity=index; SchemeRoster(false); }
                else if(targeting) BeginMarch(index);
                else ShowMap(index);
            },false,80);
            foreach(var key in new[]{"normal","disabled","focus","hover","pressed","hover_pressed"})
            {
                var style=new StyleBoxFlat { DrawCenter=false,BorderColor=new Color("ffeb97") };
                style.SetCornerRadiusAll(14);
                style.SetBorderWidthAll(key is "normal" or "disabled" or "hover"?0:3);
                b.AddThemeStyleboxOverride(key,style);
            }
            b.AccessibilityName=c.Name+"　"+(c.Owner<0?"空城":rulers[c.Owner].Name+"军");
            if(c.Owner>=0 && !friendly && AllianceOrder.Duration(m,m[home*32],m[c.Id*32]) is >0 and var months)
                b.AccessibilityName+=$"　盟约余 {months} 个月";
            Stronghold(center,c.Owner,index==selectedCity,friendly);
            if(targeting && !blocked)
            {
                var halo=new Node2D {Position=center};
                panel.AddChild(halo);
                halo.Draw+=()=>halo.DrawArc(Vector2.Zero,39,0,Mathf.Tau,48,c.Owner<0?gold:new Color("ff6041"),5,true);
            }
            if(c.Owner>=0) CitySeal(center,c.Owner,rulers[c.Owner].Name,index==selectedCity);
            if(blocked) { b.Disabled=true; b.FocusMode=FocusModeEnum.None; continue; }
            if(targetName!=null)
                b.FocusEntered+=()=>targetName.Text=c.Name+" · "+(c.Owner<0?"空城":rulers[c.Owner].Name);
            if(targeting?c==nearest:c.Id==selectedCity) b.GrabFocus();
        }

        if(browsing && ours && rulers[player].Cities>1)
        {
            foreach(int step in new[]{-1,1})
            {
                var arrow=ActionAt(step<0?"‹":"›",step<0?1458:1667,125,55,()=>CycleCity(step),false,62);
                arrow.AccessibilityName=arrow.TooltipText=step<0?"上一座本军城池":"下一座本军城池";
                arrow.AddThemeFontSizeOverride("font_size",40);
            }
            var title=TextAt(current.Name,1513,119,current.Name.Length==2?56:46,ivory,true);
            title.Size=new(154,80);
            title.HorizontalAlignment=HorizontalAlignment.Center;
            title.VerticalAlignment=VerticalAlignment.Center;
        }
        else TextAt(current.Name,1491,119,58,ivory,true);
        bool otherGovernor=!targeting && !scouting && !ours && current.Owner>=0 && current.Officers>0;
        TextAt(current.Owner<0?"空城":rulers[current.Owner].Name+" 军"+(home==selectedCity?"　·　主城":""),1498,otherGovernor?196:213,26,muted);
        Box(1498,282,356,2,"97794c");
        status.Position=new Vector2(50,974);
        status.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        status.Size=new(targeting||scouting?1330:690,0);
        status.MoveToFront();
        status.AddThemeFontSizeOverride("font_size",24);
        if(scouting)
        {
            TextAt("已用命令书　1 枚",1498,355,27,gold);
            TextAt("点选有驻军的城池",1498,441,28,ivory);
            TextAt("继续查看不额外扣令",1498,499,24,muted);
            ActionAt("结束侦察",1498,915,348,EndScouting,false,75);
            status.Text="选择城池查看情报　　·　　右键结束本次侦察";
            return;
        }
        if(scheming)
        {
            TextAt("选择其他势力的城池",1496,355,27,gold);
            TextAt("不限相邻城池",1496,583,27,muted);
            TextAt("君主不可选",1496,637,27,muted);
            ActionAt("返回外交",1498,915,348,BackFromScheme,false,75);
            status.Text="点选红圈城池查看驻将　　·　　确认执行时消耗一枚命令书";
            return;
        }
        if(targeting)
        {
            TextAt("选择相邻敌城或空城",1496,355,27,gold);
            TextAt($"本城驻将　{current.Officers} 人",1496,580,27,muted);
            TextAt($"本城带兵　{current.Soldiers:N0} 人",1496,640,27,muted);
            if(rosterRow>=0)
            {
                var chosen=DomesticOrder.Officers(m,selectedCity)[rosterRow];
                TextAt($"预选　{OfficerName(chosen)}　{chosen.Troops:N0} 兵",1496,727,26,gold);
                TextAt("选城后仍可调整阵容",1496,778,23,muted);
            }
            ActionAt("取消出征",1498,915,348,CancelTarget,false,75);
            status.Text="红圈攻打敌城　　·　　金圈携金米进驻空城　　·　　右键取消";
            return;
        }
        ActionAt("势力概览",1205,970,196,Realm,false,66).AddThemeFontSizeOverride("font_size",26);
        if(ours && selectedCity!=home) ActionAt("回主城",765,970,194,()=>ShowMap(home),false,66).AddThemeFontSizeOverride("font_size",26);
        if(ours)
        {
            var diplomacy=ActionAt("外交",985,970,194,()=>Diplomacy(),false,66);
            diplomacy.AddThemeFontSizeOverride("font_size",26);
            diplomacy.Disabled=!Enumerable.Range(0,7).Any(i=>AllianceOrder.Eligible(m,m[32*selectedCity],i));
        }
        if(current.Owner>=0 && current.Officers>0)
        {
            string governorName=OfficerName(m[32*selectedCity+17]);
            Portrait(governorName,1732,130,113);
            if(otherGovernor) TextAt("太守　"+governorName,1498,234,23,gold);
        }
        void Tile(int col,int row,string title,int value)
        {
            int x=1480+209*col,y=298+81*row;
            Band(x,y,194,73,"1c3544","142935");
            TextAt(title,x+12,y+17,23,muted);
            var number=TextAt(value.ToString("N0"),x+62,y+14,26,row==0?gold:ivory);
            number.Size=new(120,42);
            number.HorizontalAlignment=HorizontalAlignment.Right;
        }
        Tile(0,0,"金",current.Gold);
        Tile(1,0,"米",current.Rice);
        Tile(0,1,"人口",current.Population);
        Tile(1,1,"宝物",current.Treasures);
        Tile(0,2,"土地",current.Land);
        Tile(1,2,"产业",current.Industry);
        Band(1480,546,403,70,"132531","192f3c");
        TextAt($"统治度　{current.Control}",1498,552,23,ivory);
        TextAt($"防灾　{current.DisasterDefense}",1688,552,23,ivory);
        Meter(1498,594,155,current.Control,100,"5cae96");
        Meter(1688,594,155,current.DisasterDefense,99,"d1a55c");
        void Force(int x,string title,int count)
        {
            TextAt(title,x,633,22,muted);
            TextAt(count.ToString("N0"),x,668,28,ivory);
        }
        Force(1498,"驻将",current.Officers);
        Force(1610,"带兵",current.Soldiers);
        Force(1760,"后备",current.Reserve);
        if(ours)
        {
            var domestic=ActionAt("内政",1498,734,166,()=>Orders(Investment.Land),true,73);
            CommandIcon(domestic,"scroll-unfurled");
            domestic.GrabFocus();
            var facilities=ActionAt("设施",1680,734,166,()=>OpenMarket(false),false,73);
            facilities.TooltipText="米市、出售宝物、武器店、学堂与医馆，按本城设施开放";
            CommandIcon(facilities,"coins");
            CommandIcon(ActionAt("军备",1498,822,166,()=>Military(),false,73),"armor-vest");
            var roster=ActionAt("驻将",1680,822,166,()=>ShowRoster(),false,73);
            CommandIcon(roster,"guards");
            if(focusRoster) roster.GrabFocus();
            var dispatch=ActionAt("调度",1498,910,166,BeginDispatch,false,73);
            dispatch.Disabled=!cities.Any(c=>(c.Owner==player || c.Owner<0) && Adjacent(selectedCity,c.Id));
            CommandIcon(dispatch,"cavalry");
            if(dispatch.Disabled) dispatch.TooltipText="没有相邻的本军城池或空城";
            var march=ActionAt("出征",1680,910,166,()=>ShowMap(selectedCity,true),false,73);
            march.Disabled=current.Officers==0 || !cities.Any(Candidate);
            CommandIcon(march,"crossed-swords");
            if(march.Disabled) march.TooltipText="没有相邻空城或可攻打的敌城，盟约期内不能攻打盟军";
            else if(current.Officers==1) march.TooltipText="唯一的驻将出征后，本城将成为空城";
            ActionAt("结束本月",1498,1004,348,ReviewMonth,true,60).AddThemeFontSizeOverride("font_size",27);
            status.Text="点城楼选城，在右侧下令。";
        }
        else
        {
            bool enemy=current.Owner>=0;
            ActionAt(enemy?"查看驻将":"城池详情",1480,724,190,()=>ShowCityIntel(current.Id),true,68).GrabFocus();
            ActionAt("返回本军主城",1684,724,199,()=>ShowMap(home),false,68).AddThemeFontSizeOverride("font_size",25);
            if(enemy && AllianceOrder.Duration(m,m[home*32],m[current.Id*32]) is >0 and var remaining)
                TextAt($"盟约余 {remaining} 个月",1498,829,26,gold);
            status.Text="选择本军城池可下令。";
        }
        AfterMapShown();
    }

}
