using BawangHD;
using System;
using Godot;

public partial class Main
{
    Investment investment;
    readonly OfficerSort councilSort=new();
    int firstOfficer,chosenOfficer;
    DomesticOrder? pending;
    readonly string[] projects=["开垦土地","发展产业","增加人口","防灾","搜索"];

    string DateLabel()
    {
        var date=Calendar.Read(session!.Memory(0));
        return $"公元 {date.Year} 年　{date.Month} 月";
    }

    static string OfficerName(Officer officer) => OfficerName(officer.Id);
    static string OfficerName(byte id) => Officer.NameOf(id);

    void CancelQuote()
    {
        reward?.Dispose();
        reward=null;
        market?.Dispose();
        market=null;
        serviceOrder?.Dispose();
        serviceOrder=null;
        sale?.Dispose();
        sale=null;
        purchase?.Dispose();
        purchase=null;
        governor?.Dispose();
        governor=null;
        scout?.Dispose();
        scout=null;
        alliance?.Dispose();
        alliance=null;
        scheme?.Dispose();
        scheme=null;
        // A city command's finally block releases its quote after ShowMap.
        // The new handoff owns the session until the next human decision.
        if(page!=Page.MonthAdvance || recordOrder is not {AfterCommand:true,Advancing:true})
        {
            recordOrder?.Dispose();
            recordOrder=null;
        }
        pending?.Dispose();
        pending=null;
        recruitment?.Dispose();
        recruitment=null;
        allocationFromMap=false;
        transfer?.Dispose();
        transfer=null;
        expedition?.Dispose();
        expedition=null;
    }

    // Keep the map in view while the right-hand list stays in place through quotes.
    void CityDesk(City city,byte[] ram,string title,int orders)
    {
        TextAt(city.Name,47,34,58,ivory,true);
        TextAt(DateLabel(),345,59,28,gold);
        TextAt(title,953,38,49,ivory,true);
        CityIcon("scroll-unfurled",1397,53,42);
        TextAt($"本月余令　{orders}",1455,55,26,gold);
        CityIcon("coins",48,148,37);
        TextAt($"金  {city.Gold:N0}",101,146,28,ivory);
        CityIcon("grain",318,148,37);
        TextAt($"米  {city.Rice:N0}",370,146,28,ivory);
        TextAt($"统治度  {city.Control}",613,146,28,ivory);
        var cities=City.ReadOpening(Rom,ram);
        const int y=226,w=900;
        Landscape(0,y,w);
        Roads(cities,0,y,w,city.Id);
        foreach(var c in cities)
        {
            var p=Pin(c,0,y,w);
            if(c.Id==city.Id) continue;
            Box((int)p.X-7,(int)p.Y-7,14,14,"e8dbb8");
            Box((int)p.X-6,(int)p.Y-6,12,12,Banner[c.Owner<0?7:c.Owner]);
        }
        Stronghold(Pin(city,0,y,w),city.Owner,true,true,.8f);
        string label=page==Page.Allocate?"分配前":"驻将  "+city.Officers+" 人";
        TextAt($"{label}　　 带兵  {city.Soldiers:N0}　　 后备  {city.Reserve:N0}",49,784,28,ivory);
        TextAt($"人口  {city.Population:N0}　　 土地  {city.Land}　　 产业  {city.Industry}　　 防灾  {city.DisasterDefense}",49,855,25,muted);
        Band(42,942,820,110,"1c3443","12243000");
        Box(42,942,5,110,"caa565");
        status.Position=new(62,965);
        status.Size=new(785,0);
        status.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        status.MoveToFront();
    }

    void Orders(Investment? selection=null,int first=0,bool focusRelief=false)
    {
        rosterRow=-1;
        CancelQuote();
        if(selection.HasValue) investment=selection.Value;
        CouncilList(first,focusRelief);
    }

    static readonly Rect2 CouncilTable=new(948,273,924,482);

    bool CouncilWheel(InputEvent e)
    {
        if(e is not InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.WheelUp or MouseButton.WheelDown} mouse ||
            !CouncilTable.HasPoint(mouse.Position) || panel.GetNodeOrNull<Button>("CouncilPage") is not {} turn)
            return false;
        if((mouse.ButtonIndex==MouseButton.WheelDown)==(firstOfficer==0))
            turn.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    void CouncilList(int first,bool focusRelief=false,int recent=-1)
    {
        var ram=session!.Memory(0);
        var order=pending;
        var city=order?.Source ?? City.ReadOpening(Rom,ram)[selectedCity];
        var officers=DomesticOrder.Officers(ram,selectedCity);
        var rows=councilSort.Rows(officers,ram);
        firstOfficer=first=first==5 && officers.Length>5?5:0;
        int available=order?.Orders ?? Calendar.Read(ram).Orders;
        Reset(order==null?Page.Order:Page.Review);
        CityDesk(city,ram,"城池内政",available);
        const int x=950,width=920;
        Button? execute=null;
        // Keep the original two review indices for existing saves.
        if(order!=null)
        {
            string name=OfficerName(officers[chosenOfficer]);
            execute=ActionAt(investment==Investment.Search?$"派{name}搜索":$"委任{name}",
                1525,927,345,ExecuteOrder,true,80);
            ActionAt(rosterRow>=0?"返回驻将":"取消委任",x,927,254,ReturnFromOrder,false,80);
            Band(x,772,width,131,"163e46","142b3b");
            Box(x,772,5,131,"7fd4ae");
            TextAt($"{name}　·　{projects[(int)investment]}",x+22,783,30,ivory,true);
            TextAt(investment==Investment.Search?"搜索不收金，登用另计":$"费用 {order.Cost} 金　　库存 {city.Gold:N0} → {city.Gold-order.Cost:N0}",
                x+22,844,25,ivory);
            TextAt($"命令书  {available} → {available-1}",1590,786,26,gold);
            if(available==1) TextAt("末令将交接回合",1590,845,25,new Color("ffb28e"));
            status.Text="点击其他武将重新核价。取消委任不花费金或命令书。";
        }
        string[] current=[$"{city.Land:N0}",$"{city.Industry:N0}",$"{city.Population:N0}",$"{city.DisasterDefense}","0 金"];
        for(int i=0;i<projects.Length;i++)
        {
            var kind=(Investment)i;
            int left=x+i*186;
            var button=ActionAt(projects[i],left,133,176,()=>
            {
                if(kind==investment) return;
                if(rosterRow>=0)
                {
                    CancelQuote();
                    investment=kind;
                    Quote(rosterRow);
                    return;
                }
                Orders(kind,first);
            },kind==investment,116);
            button.AddThemeFontSizeOverride("font_size",27);
            foreach(string state in new[]{"normal","hover","pressed","hover_pressed","disabled"})
                button.GetThemeStylebox(state).ContentMarginBottom=51;
            Box(left+20,194,136,2,kind==investment?"e7bd80":"547287");
            var amount=TextAt(current[i],left,202,25,gold);
            amount.HorizontalAlignment=HorizontalAlignment.Center;
            amount.Size=new(176,38);
            button.AccessibilityName=projects[i]+" "+current[i];
            if(kind==investment && order==null) button.GrabFocus();
        }
        TextAt("委任武将",x,277,31,ivory,true);
        void Resort()
        {
            int selected=order==null?recent:chosenOfficer;
            int start=selected<0?0:councilSort.Positions(officers,ram)[selected]/5*5;
            CouncilList(start,recent:recent);
        }
        SortBar(councilSort,1165,276,705,Resort);
        TextAt("姓名",x+14,340,24,muted);
        TextAt("体力",x+300,340,24,muted);
        TextAt("武力",x+444,340,24,muted);
        TextAt("智力",x+588,340,24,muted);
        TextAt("预计用金",x+759,340,24,muted);
        bool full=InvestmentQuote.Read(Rom,city,investment,0).Full;
        for(int i=first;i<Math.Min(first+5,officers.Length);i++)
        {
            int row=rows[i];
            var o=officers[row];
            int y=389+(i-first)*74;
            bool active=order!=null && row==chosenOfficer;
            var button=ActionAt(OfficerName(o),x,y,width,()=>Quote(row),active,66);
            button.Name="CouncilOfficer"+row;
            Portrait(OfficerName(o),x+14,y+6,54);
            LeaveIconSpace(button,85);
            button.Alignment=HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size",27);
            if(active || row==recent) TextAt(active?"已选":"上次",x+211,y+15,23,gold);
            StatCell(x+300,y+6,98,o.Health,100,"68bda6");
            StatCell(x+444,y+6,98,o.Force,100,"e08363");
            StatCell(x+588,y+6,98,o.Intellect,100,"78afd3");
            var range=InvestmentQuote.Read(Rom,city,investment,o.Intellect);
            button.Disabled=!range.Available(city.Gold);
            if(button.Disabled) button.FocusMode=Control.FocusModeEnum.None;
            string cost=full?"已满":range.Maximum==0?"0 金":$"{range.Minimum}–{range.Maximum}";
            TextAt(cost,x+759,y+13,25,button.Disabled?muted:gold);
            button.TooltipText=full?"本城该项已达上限":button.Disabled?"城中金不足":$"委任{OfficerName(o)}，核对指令";
            button.AccessibilityName=$"{OfficerName(o)}，体力{o.Health}，武力{o.Force}，智力{o.Intellect}，预计用金{cost}";
            if(row==recent && !button.Disabled) button.GrabFocus();
            if(active) execute!.FocusNeighborTop=button.GetPath();
        }
        if(order==null) ActionAt("返回地图",x,927,254,()=>ShowMap(selectedCity),false,80);
        if(officers.Length>5)
        {
            var turn=ActionAt(first==0?"下一页":"上一页",1230,927,249,()=>
            {
                CouncilList(first==0?5:0,recent:recent);
                panel.GetNode<Button>("CouncilPage").GrabFocus();
            },false,80);
            turn.Name="CouncilPage";
            turn.TooltipText="在名单上滚动鼠标滚轮可翻页";
            if(first>0 && recent<0 && order==null) turn.GrabFocus();
            TextAt(first==0?"1 / 2":"2 / 2",x+145,285,22,gold);
        }
        if(order!=null)
        {
            execute!.GrabFocus();
            return;
        }
        var relief=ActionAt("赈济百姓",1525,927,345,()=>BeginRelief(city),false,80);
        relief.Disabled=!RewardOrder.CanRelieve(city);
        relief.TooltipText=city.Control>=100?"统治度已满":relief.Disabled?"金或米至少需要 10":"发放金米，提高统治度";
        CommandIcon(relief,"grain");
        if(focusRelief && !relief.Disabled) relief.GrabFocus();
        Band(x,772,width,131,"193640","142b3b");
        TextAt(full?"该项目已满":recent>=0?"点选同一位或另一位武将继续委任":
            investment==Investment.Search?"点选武将准备搜索":"点击武将查看实际费用",x+22,788,28,ivory);
        TextAt(investment==Investment.Search?"搜索消耗一令，遇到人才可选择是否登用。":"确认委任消耗一令。预计费用超过库存时，以核价为准。",
            x+22,845,24,muted);
        status.Text=full?"本城该项已达上限，请切换其他内政项目。":"选择项目和执行武将。切换人选、排序或取消均不扣令。";
    }

    void ReturnFromOrder()
    {
        if(rosterRow>=0) ShowRoster(rosterRow,(int)investment);
        else
        {
            CancelQuote();
            var ram=session!.Memory(0);
            var people=DomesticOrder.Officers(ram,selectedCity);
            int position=councilSort.Positions(people,ram)[chosenOfficer];
            Orders(null,position/5*5);
        }
    }

    void Quote(int index)
    {
        if(pending!=null && chosenOfficer==index) { buttons[0].GrabFocus(); return; }
        // A native quote owns a rollback snapshot. Restore the original map before
        // opening another quote, even when the second officer cannot afford it.
        CancelQuote();
        try { pending=new DomesticOrder(session!,Rom,investment,index); }
        catch(InvalidOperationException e)
        {
            if(page==Page.Review) ReturnFromOrder();
            status.Text=e.Message;
            return;
        }
        if(rosterRow>=0) rosterRow=index;
        DrawQuote(index,pending);
    }

    void DrawQuote(int index,DomesticOrder order,int? visiblePage=null)
    {
        pending=order;
        chosenOfficer=index;
        var ram=session!.Memory(0);
        var people=DomesticOrder.Officers(ram,selectedCity);
        int position=councilSort.Positions(people,ram)[index];
        CouncilList(visiblePage??position/5*5);
    }

    void AfterCommission(string message)
    {
        int remaining=pending!.Orders-1;
        int previous=chosenOfficer;
        if(remaining<=0 || queuedHandoff!=null || session!.Context.Scene!=PlayScene.Map ||
            !Calendar.Read(session.Memory(0)).CanIssue(session.Context.Ruler))
        {
            ShowMap(selectedCity);
            if(page==Page.Map) status.Text=message;
            return;
        }
        CancelQuote();
        if(rosterRow>=0) ShowRoster(previous,(int)investment);
        else
        {
            var ram=session.Memory(0);
            var people=DomesticOrder.Officers(ram,selectedCity);
            int position=councilSort.Positions(people,ram)[previous];
            CouncilList(position/5*5,recent:previous);
        }
        status.Text=message;
    }

    void ExecuteOrder()
    {
        if (pending==null) return;
        if (investment==Investment.Search)
        {
            BeginSearch();
            return;
        }
        try
        {
            var prior=Checkpoint();
            var result=pending.Confirm();
            Remember(prior);
            int Value(City c)=>investment switch {Investment.Land=>c.Land,Investment.Industry=>c.Industry,
                Investment.DisasterDefense=>c.DisasterDefense,_=>c.Population};
            AfterCommission($"{result.After.Name}　{projects[(int)investment]}　{Value(result.Before):N0} → {Value(result.After):N0}　　花费 {result.Gold} 金　　命令书 −1");
        }
        catch(InvalidOperationException e)
        {
            ShowMap(selectedCity);
            status.Text=e.Message;
        }
        finally { CancelQuote(); }
    }
}
