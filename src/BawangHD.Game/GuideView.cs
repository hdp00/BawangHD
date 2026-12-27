using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using BawangHD;

public partial class Main
{
    enum GuideTab { People, Search, Arrival, Treasure, Duel, Cities, Stock }
    enum GuideFilter { All, Available, Unclaimed, Current, Local, Serving, Free }
    sealed record GuideLine(string Name,string Source,string Time,string Detail,string State,
        int City,byte? Face,bool Available,bool Unclaimed,string Tags="",bool Current=false,bool Serving=false,bool Free=false);

    GuideBook guide=null!;
    GuideTab guideTab;
    GuideFilter guideFilter;
    int guidePage,guidePages;
    const int GuidePageSize=8;
    string guideQuery="";
    LineEdit guideEdit=null!;
    static readonly string[] guideTitles=["天下武将","搜索年表","随军到任","宝物与神兵","单挑战利品","城池设施"];
    int guideStockCity=-1;
    (int Page,string Query,GuideFilter Filter) beforeStock;

    bool CanLocate=>page is Page.Map or Page.CityIntel;
    int GuideCity=>page==Page.CityIntel?intelCity:selectedCity;

    void ShowYearNotice(bool newYear)
    {
        int year=Calendar.Read(session!.Memory(0)).Year;
        int count=GuideBook.AnnualSearches(Rom,year);
        if(count==0) return;
        var btn=ActionAt((newYear?"新将可寻 ":"本年可寻 ")+count,1248,28,180,
            ()=>BeginGuide(GuideTab.Search,GuideFilter.Current),newYear,62);
        btn.AddThemeFontSizeOverride("font_size",24);
        btn.TooltipText=$"{year} 年新增 {count} 名搜索人选，查看城市及寻访条件";
        // Keep map save focus indices stable, including older saves.
        buttons.Remove(btn);
    }

    void OpenGuide()=>BeginGuide(GuideTab.People,GuideFilter.All);

    void BeginGuide(GuideTab tab,GuideFilter filter)
    {
        try
        {
            bool live=session!=null && page is not (Page.Title or Page.Pick);
            var field=page==Page.Battle ? Battle.Current : activeRound?.Start;
            guide=new GuideBook(Rom,live?session!.Memory(0):null,live?(activeRound?.Context??session!.Context).Ruler:-1,field);
            guideQuery="";
            guideTab=tab;
            guideFilter=filter;
            DrawGuide(0);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            GD.PushWarning(ex.Message);
            OverlayPanel(Overlay.Guide,"天下图鉴");
            TextAt("暂时无法核对图鉴资料，请检查本机资料或返回地图再试。",216,286,29,ivory);
            ActionAt("返回",216,411,270,ExitGuide,true).GrabFocus();
        }
    }

    IEnumerable<GuideLine> GuideLines(GuideTab tab)
    {
        if(tab is GuideTab.People or GuideTab.Search or GuideTab.Arrival)
        {
            IEnumerable<GuideOfficer> entries=guide.Officers;
            if(tab!=GuideTab.People)
            {
                var route=tab==GuideTab.Search ? EntryRoute.Search : EntryRoute.Arrival;
                entries=entries.Where(o=>o.Entry.Route==route).OrderBy(o=>o.Entry.Year)
                    .ThenBy(o=>o.Entry.City).ThenBy(o=>o.Entry.Faction);
            }
            foreach(var o in entries)
            {
                var entry=o.Entry;
                string location=entry.Route==EntryRoute.Arrival ?
                    Opening.Founder(entry.Faction)+"军主城" : City.NameOf(entry.City);
                string when=entry.Route==EntryRoute.Founding?"开局":entry.Year+" 年起";
                string route=entry.Route switch {EntryRoute.Founding=>"开局驻将",EntryRoute.Search=>"城市搜索",_=>"随军到任"};
                string kind=o.State switch {OfficerState.Free=>"在野",OfficerState.Dead=>"已故",
                    OfficerState.Serving=>o.Owner>=0?guide.Rulers[o.Owner].Name+"军":"已出仕",_=>route};
                string preference=entry.Preference>=0?"较易投"+Opening.Founder(entry.Preference)+"军":"可能需金登用";
                string source=tab==GuideTab.People?kind:tab==GuideTab.Search?location:Opening.Founder(entry.Faction)+"军";
                string detail=tab switch
                {
                    GuideTab.Search=>o.State==OfficerState.Waiting ? preference : kind,
                    GuideTab.Arrival=>"君主所在城 · 需空位",
                    _=>$"武 {o.Attributes.Force}　智 {o.Attributes.Intellect}　德 {o.Attributes.Virtue}"
                };
                if(tab==GuideTab.People && o.State==OfficerState.Waiting && entry.Route==EntryRoute.Arrival)
                    detail=location+" · 需空位";
                yield return new(o.Name,source,when,detail,o.Situation,o.Location,entry.Id,o.Available,o.Unclaimed,
                    route+" "+kind+" "+(tab==GuideTab.People?"":location),entry.Year==guide.Year,
                    o.State==OfficerState.Serving,o.State==OfficerState.Free);
            }
            yield break;
        }
        if(tab==GuideTab.Cities)
        {
            string[] townNames=["武器店","学堂","医馆","商人"];
            string[] villageNames=["米市","武器店","医馆"];
            foreach(var city in guide.Cities)
            {
                string[] services=CityFacilities.Services(Rom,city.Id).ToArray().Select(s=>townNames[s]).ToArray();
                var villages=new List<string>();
                for(int y=0;y<20;y++)
                for(int x=0;x<32;x++)
                    if(VillageVisit.At(Rom,city.Id,x,y) is {} service) villages.Add(villageNames[(int)service]);
                int count=guide.Goods.Count(s=>s.City==city.Id);
                yield return new(city.Name,string.Join(" · ",services.Take(2)),string.Join(" · ",services.Skip(2)),
                    villages.Count==0?"无村落":string.Join(" · ",villages),count==0?"无货单":$"货单 · {count}",
                    city.Id,null,false,false,string.Join(" ",guide.Goods.Where(s=>s.City==city.Id).Select(s=>s.Item.Name)));
            }
            yield break;
        }
        string ValueOf(Equipment e)=>(e.Armor?"防 ":"攻 ")+e.CombatValue(Rom);
        if(tab is GuideTab.Treasure or GuideTab.Stock)
        {
            var shops=tab==GuideTab.Treasure ? guide.Offers : guide.Goods.Where(s=>guideStockCity<0 || s.City==guideStockCity);
            foreach(var shop in shops.OrderBy(s=>s.Field))
                yield return new(shop.Item.Name,shop.Field?"战场村落":"城内武器店",shop.Item.Price+" 金",
                    shop.Buyer+"　·　"+ValueOf(shop.Item),shop.Situation,shop.City,shop.Item.Id switch {15=>38,23=>153,_=>(byte?)null},
                    shop.Available,!shop.Sold,shop.Item.Flag!=0?"限购 神兵 装备":"装备");
            if(tab==GuideTab.Stock) yield break;
            foreach(var c in guide.Cities)
            {
                bool full=c.Treasures>=99;
                string state=guide.Player<0?"开局库存":full?"已满仓":guide.MaySearch(c)?"可搜索":"需先占城";
                yield return new("普通宝物","内政搜索","随机 1–3 件",$"库存 {c.Treasures} 件 · 每件 100 金",
                    state,c.Id,null,guide.MaySearch(c) && !full,c.Treasures==0,"赏赐 出售");
            }
            yield break;
        }
        foreach(var p in guide.Prizes)
        {
            var target=p.Target is byte id ? guide.Officers[id] : null;
            yield return new(p.Item.Name,target?.Name??"其他现任君主",ValueOf(p.Item),
                p.Condition,p.Situation,target?.Location??-1,p.Target,p.Available,!p.Claimed,"战利品 单挑");
        }
    }

    static bool GuideMatch(GuideLine line,string query)
    {
        string value=string.Join(" ",line.Name,line.Source,line.Time,line.Detail,line.State,line.Tags,
            line.City<0?"":City.NameOf(line.City));
        return query.Split(' ',StringSplitOptions.RemoveEmptyEntries).All(word=>value.Contains(word,StringComparison.Ordinal));
    }

    bool GuideAccept(GuideLine line)=>guideFilter switch
    {
        GuideFilter.Available=>line.Available,
        GuideFilter.Unclaimed=>line.Unclaimed,
        GuideFilter.Current=>line.Current,
        GuideFilter.Local=>line.City==GuideCity,
        GuideFilter.Serving=>line.Serving,
        GuideFilter.Free=>line.Free,
        _=>true
    };

    void FindInGuide()
    {
        guideQuery=guideEdit.Text.Trim().Replace('　',' ');
        guideFilter=GuideFilter.All;
        if(guideQuery.Length>0 && !GuideLines(guideTab).Any(line=>GuideMatch(line,guideQuery)))
            foreach(var tab in Enum.GetValues<GuideTab>().Where(t=>t!=GuideTab.Stock))
                if(GuideLines(tab).Any(line=>GuideMatch(line,guideQuery))) { guideTab=tab; break; }
        DrawGuide(0,true);
    }

    void OpenGuideStock(int city)
    {
        beforeStock=(guidePage,guideQuery,guideFilter);
        guideTab=GuideTab.Stock;
        guideQuery="";
        guideStockCity=city;
        guideFilter=GuideFilter.All;
        DrawGuide(0);
    }

    void BackToCities()
    {
        guideTab=GuideTab.Cities;
        guideQuery=beforeStock.Query;
        guideFilter=beforeStock.Filter;
        DrawGuide(beforeStock.Page);
    }

    void DrawGuide(int requestedPage,bool focusResult=false)
    {
        OverlayPanel(Overlay.Guide,"天下图鉴");
        var rows=GuideLines(guideTab).Where(line=>GuideAccept(line) && GuideMatch(line,guideQuery)).ToArray();
        if(rows.Any(row=>row.Name==guideQuery)) rows=rows.Where(row=>row.Name==guideQuery).ToArray();
        guidePages=Math.Max(1,(rows.Length+GuidePageSize-1)/GuidePageSize);
        guidePage=Math.Clamp(requestedPage,0,guidePages-1);
        bool preview=guide.Player<0;
        Button ButtonAt(string name,int x,int y,int w,Action action,bool selected=false,int h=58,int size=25)
        {
            var button=ActionAt(name,x,y,w,action,selected,h);
            button.AddThemeFontOverride("font",body);
            button.AddThemeFontSizeOverride("font_size",size);
            return button;
        }
        TextAt(preview?"开局资料":guide.Year+" 年",510,115,28,gold);
        guideEdit=new LineEdit {Position=new(689,98),Size=new(511,65),Text=guideQuery,
            PlaceholderText="输入武将、城池、年份或物品",MaxLength=30,ClearButtonEnabled=true};
        guideEdit.AddThemeFontOverride("font",body);
        guideEdit.AddThemeFontSizeOverride("font_size",26);
        guideEdit.AddThemeColorOverride("font_color",ivory);
        guideEdit.AddThemeColorOverride("font_placeholder_color",muted);
        foreach(string state in new[]{"normal","focus"})
        {
            var style=new StyleBoxFlat {BgColor=new("102333"),BorderColor=state=="focus"?gold:new("536e7a"),DrawCenter=state=="normal"};
            style.SetBorderWidthAll(2);
            style.SetCornerRadiusAll(6);
            style.ContentMarginLeft=16;
            guideEdit.AddThemeStyleboxOverride(state,style);
        }
        guideEdit.TextSubmitted+=_=>FindInGuide();
        panel.AddChild(guideEdit);
        ButtonAt("查找",1214,99,129,FindInGuide,true,63);
        ButtonAt("清空",1356,99,126,()=>{guideQuery="";guideFilter=GuideFilter.All;DrawGuide(0);},false,63);
        ButtonAt(guideFromMenu?"返回菜单":"关闭图鉴",1496,99,208,ExitGuide,false,63);

        Button? focus=null;
        for(int i=0;i<guideTitles.Length;i++)
        {
            var tab=(GuideTab)i;
            bool current=guideTab==tab || guideTab==GuideTab.Stock && tab==GuideTab.Cities;
            var button=ButtonAt(guideTitles[i],216+250*i,195,238,()=>
            {
                if(guideTab==GuideTab.Stock && tab==GuideTab.Cities) { BackToCities();return; }
                guideTab=tab;
                guideFilter=GuideFilter.All;
                DrawGuide(0);
            },current,64,28);
            if(current) focus=button;
        }

        int x=216;
        void Filter(GuideFilter filter,string name,int width)
        {
            var btn=ButtonAt(name,x,278,width,()=>{guideFilter=filter;DrawGuide(0);},guideFilter==filter,49,22);
            if(guideFilter==filter && filter!=GuideFilter.All) focus=btn;
            x+=width+12;
        }
        if(guideTab==GuideTab.Stock)
        {
            focus=ButtonAt("返回城市",216,278,155,BackToCities,false,49,22);
            TextAt(City.NameOf(guideStockCity)+"货单",395,283,25,gold);
            x=583;
        }
        Filter(GuideFilter.All,"全部",107);
        if(!preview && guideTab!=GuideTab.Cities) Filter(GuideFilter.Available,"仅看当前可获得",203);
        if(guideTab is not (GuideTab.Cities or GuideTab.Stock)) Filter(GuideFilter.Unclaimed,"仅看未获得",175);
        if(guideTab is GuideTab.Search or GuideTab.Arrival) Filter(GuideFilter.Current,"本年新增",150);
        if(guideTab==GuideTab.People)
        {
            Filter(GuideFilter.Serving,"已出仕",130);
            if(!preview) Filter(GuideFilter.Free,"在野",106);
        }
        if(CanLocate && guideTab!=GuideTab.Stock) Filter(GuideFilter.Local,City.NameOf(GuideCity),147);
        var total=TextAt($"共 {rows.Length} 条",1445,285,23,muted);
        total.Size=new(252,39);
        total.HorizontalAlignment=HorizontalAlignment.Right;
        string[] titles=guideTab switch
        {
            GuideTab.People=>["武将","势力 / 途径","初登场","能力或条件","本局状态","所在 / 预计"],
            GuideTab.Search=>["武将","搜索城市","最早年份","登用 / 现况","本局状态","现址 / 预计"],
            GuideTab.Arrival=>["武将","初始势力","最早年份","到任条件","本局状态","现址 / 预计"],
            GuideTab.Treasure or GuideTab.Stock=>["物品","途径","价格 / 数量","资格与攻防 / 库存","本局状态","城市"],
            GuideTab.Cities=>["城市","城内设施","","战场村落","武器店","定位"],
            _=>["物品","对手","攻防","单挑条件","本局状态","对手所在"]
        };
        int[] columns=[299,485,710,908,1264,1500];
        for(int i=0;i<titles.Length;i++)
            TextAt(preview && i==4 && guideTab!=GuideTab.Cities?"开局状态":titles[i],columns[i],345,23,gold);
        Box(216,388,1488,2,"9b8358");
        if(rows.Length==0)
        {
            TextAt("没有符合条件的记录",740,545,44,ivory,true);
            TextAt("可清空筛选条件，或切换上方栏目。",729,627,26,muted);
            focus=ButtonAt("清空筛选",801,704,318,()=>{guideQuery="";guideFilter=GuideFilter.All;DrawGuide(0);},true);
        }

        int index=0;
        Button? firstResult=null;
        foreach(var line in rows.Skip(guidePage*GuidePageSize).Take(GuidePageSize))
        {
            int y=398+63*index++;
            Box(216,y,1488,60,index%2==1?"182e3c":"112330");
            if(line.Face is byte id) Portrait(OfficerName(id),232,y+7,46);
            else Box(245,y+15,6,30,line.Available?"71c9ac":"af925c");
            TextAt(line.Name,columns[0],y+10,29,ivory,true);
            TextAt(line.Source,columns[1],y+13,24,ivory);
            TextAt(line.Time,columns[2],y+13,24,muted);
            TextAt(line.Detail,columns[3],y+13,24,ivory);
            if(guideTab==GuideTab.Cities && line.State!="无货单")
            {
                var stock=ButtonAt(line.State,1241,y+5,186,()=>OpenGuideStock(line.City),false,50,23);
                firstResult??=stock;
            }
            else TextAt(line.State,columns[4],y+13,24,line.Available?new("83dfc4"):muted);
            string city=line.City>=0?City.NameOf(line.City):"—";
            if(CanLocate && line.City>=0)
            {
                var go=ButtonAt(city,1474,y+5,206,()=>
                {
                    CloseArchive();
                    ShowMap(line.City);
                },false,50,24);
                go.TooltipText="在天下舆图定位"+city;
                go.AccessibilityName=$"{line.Name}，{line.State}，定位至{city}";
                firstResult??=go;
            }
            else TextAt(city,columns[5],y+13,24,muted);
        }

        if(rows.Length==1 && rows[0].Face is byte officer &&
            guideTab is GuideTab.People or GuideTab.Search or GuideTab.Arrival)
            GuideProfile(guide.Officers[officer]);

        string note=guideTab switch
        {
            GuideTab.People=>"可按姓名查找。未出仕者显示预计位置，离城或已故者不标旧驻地。未获得包含在野和待登场武将。",
            GuideTab.Search=>"年份是最早出现时间。同城按顺序寻访，需留驻将空位，搜索与登用都可能失败。",
            GuideTab.Arrival=>"达到年份后随本势力君主到任。若主城已有十将，需先留出空位。",
            GuideTab.Treasure=>"神兵全局限购一次。普通宝物随机入库，最多 99 件。未获得筛选列出未售神兵及无库存的城市。",
            GuideTab.Cities=>"按城名或设施查找。点货单可核对城内、战场两处武器店的价格、攻防和购买条件。",
            GuideTab.Stock=>"城内花费城中金，战场花费随军金。攻防取自装备数值，实际伤害还取决于武将和战况。",
            _=>"单挑击杀才有机会获得，投降无效。其他君主不含前四人。当前可获得仅列本次单挑的机会。"
        };
        if(guideFilter==GuideFilter.Available && guideTab==GuideTab.Treasure)
            note="按本军城池、驻将和金筛选。战场按参战武将及随军金筛选，须行军至村落。宝物仍需搜索。";
        TextAt(note,220,911,23,gold);

        ButtonAt("上一页",216,965,169,()=>DrawGuide(guidePage-1,true),false,59).Disabled=guidePage==0;
        var count=TextAt($"{guidePage+1} / {guidePages}",393,975,26,ivory);
        count.Size=new(151,45);
        count.HorizontalAlignment=HorizontalAlignment.Center;
        ButtonAt("下一页",552,965,169,()=>DrawGuide(guidePage+1,true),false,59).Disabled=guidePage+1>=guidePages;
        TextAt(CanLocate?"选城定位　·　滚轮 / LB / RB 翻页　·　Esc / B 返回":"战略地图可定位　·　滚轮 / LB / RB 翻页　·　Esc / B 返回",
            865,979,23,muted);
        (focusResult?firstResult??focus:focus)?.GrabFocus();
    }

    void GuideProfile(GuideOfficer person)
    {
        var entry=person.Entry;
        var stats=person.Attributes;
        Band(216,488,1488,360,"1b3543","102133");
        Box(216,488,6,360,"c29a60");
        Portrait(person.Name,263,529,274);
        TextAt(person.Name,586,519,58,ivory,true);
        string place=person.Location>=0?"　·　"+City.NameOf(person.Location):"";
        TextAt(person.Situation+place,840,545,26,gold);
        (string Caption,int Value,string Color)[] abilities=[
            ("体力",stats.Health,"68bda6"),("武力",stats.Force,"e08363"),
            ("智力",stats.Intellect,"78afd3"),("德行",stats.Virtue,"c8ad76")];
        for(int i=0;i<abilities.Length;i++)
        {
            var ability=abilities[i];
            int x=590+i*267;
            TextAt(ability.Caption,x,626,25,muted);
            TextAt(ability.Value.ToString(),x+103,618,35,ivory,true);
            Meter(x,679,203,ability.Value,100,ability.Color);
        }
        string origin=entry.Route switch
        {
            EntryRoute.Search=>$"{entry.Year} 年起　{City.NameOf(entry.City)}搜索"+
                (entry.Preference>=0?"　·　较易加入"+Opening.Founder(entry.Preference)+"军":""),
            EntryRoute.Arrival=>$"{entry.Year} 年起　随{Opening.Founder(entry.Faction)}军君主到任，驻城需有空位",
            _=>$"开局　{Opening.Founder(entry.Faction)}军　·　驻守{City.NameOf(entry.City)}"
        };
        TextAt(origin,590,716,26,gold);
        string detail=person.State switch
        {
            OfficerState.Free=>"在野武将可能在本城或相邻城市被发现，本城年表中的人选优先。",
            OfficerState.Waiting when entry.Route==EntryRoute.Search=>"本城按顺序发现武将。请留出驻将空位，搜索和登用都可能失败。",
            OfficerState.Waiting=>"到任地点随该势力的君主移动，无需派人搜索。",
            OfficerState.Serving=>"当前带兵　"+stats.Troops.ToString("N0")+" 人",
            _=>"该武将已经去世。"
        };
        TextAt(detail,590,772,25,muted);
    }

    bool GuideInput(InputEvent e)
    {
        if(guideTab==GuideTab.Stock && (e.IsActionPressed("ui_cancel") ||
            e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Right}))
        {
            GetViewport().SetInputAsHandled();
            BackToCities();
            return true;
        }
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.WheelUp or MouseButton.WheelDown} ||
           e is InputEventJoypadButton {Pressed:true,ButtonIndex:JoyButton.LeftShoulder or JoyButton.RightShoulder} ||
           e is InputEventKey {Pressed:true,Keycode:Key.Pageup or Key.Pagedown})
        {
            GetViewport().SetInputAsHandled();
            bool back=e is InputEventMouseButton {ButtonIndex:MouseButton.WheelUp} or
                InputEventJoypadButton {ButtonIndex:JoyButton.LeftShoulder} or InputEventKey {Keycode:Key.Pageup};
            int next=guidePage+(back?-1:1);
            if(IsInstanceValid(guideEdit) && guideEdit.IsInsideTree() && next>=0 && next<guidePages)
                DrawGuide(next,true);
            return true;
        }
        if(!IsInstanceValid(guideEdit) || !guideEdit.IsInsideTree()) return false;
        if(e is InputEventKey {Pressed:true,CtrlPressed:true,Keycode:Key.F})
        {
            GetViewport().SetInputAsHandled();
            guideEdit.GrabFocus();
            guideEdit.SelectAll();
            return true;
        }
        // Let LineEdit and the IME consume text, including M, without invoking game shortcuts.
        return guideEdit.HasFocus() && e is InputEventKey {Keycode:not (Key.Escape or Key.Tab or Key.F5 or Key.F8 or Key.F9)};
    }
}
