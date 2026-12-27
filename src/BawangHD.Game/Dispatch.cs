using BawangHD;
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    TransferOrder? transfer=>ActiveOrder as TransferOrder;
    int destination,sendGold,sendRice,sendTreasures;
    bool relocate;
    readonly SortedSet<int> movingRows=new();

    void Resource(string label,int y,int available,int? other,Func<int> get,Action<int> set,string caption="本城",int? limit=null,Action? changed=null)
    {
        const int left=104,stepWidth=99,gap=9,numberWidth=146;
        const int stepStride=stepWidth+gap;
        CityIcon(label=="金"?"coins":label=="宝物"?"pay-money":"grain",104,y+1,36);
        TextAt(label,155,y,26,ivory);
        TextAt($"{caption} {available:N0}",330,y,25,muted);
        int maximum=limit??available;
        Label? warning=null;
        if(other.HasValue)
        {
            TextAt($"目标城 {other:N0}　可运 {maximum:N0}",548,y,25,muted);
            warning=TextAt("超额",858,y,25,new Color("ff987a"));
            warning.Visible=get()>maximum;
        }
        HSlider? slider=null;
        Button count=null!;
        count=AmountField(label,left+3*stepStride,y+51,numberWidth,61,maximum,get,SetValue);
        void Edit(int value)
        {
            set(value);
            count.Text=get().ToString("N0");
            if(warning!=null) warning.Visible=get()>maximum;
            changed?.Invoke();
        }
        slider=AmountSlider(label,left,y+116,6*stepStride+numberWidth,maximum,Math.Min(get(),maximum),Edit);
        void SetValue(int next)
        {
            if(slider!.Value==next && get()!=next) Edit(next);
            else slider.Value=next;
        }
        void Adjust(int delta)
        {
            // An old draft can exceed this destination's limit even with the thumb already at maximum.
            if(get()>maximum && delta>0) return;
            SetValue(Math.Clamp(get()+delta,0,maximum));
        }
        int[] amounts=[-100,-10,-1,1,10,100];
        for(int i=0;i<amounts.Length;i++)
        {
            int delta=amounts[i];
            int x=left+i*stepStride+(i>=3?numberWidth+gap:0);
            var b=ActionAt(delta.ToString("+0;-0"),x,y+51,stepWidth,()=>Adjust(delta),false,61);
            b.AddThemeFontSizeOverride("font_size",26);
        }
    }

    void BeginDispatch()
    {
        sendGold=sendRice=sendTreasures=0;
        destination=-1;
        relocate=false;
        movingRows.Clear();
        Dispatch();
    }

    bool DispatchTarget(City source,City target,bool move)=>
        TransferOrder.CanTarget(Rom,source,target,move);

    readonly OfficerSort dispatchSort=new();

    void Dispatch(int focus=-1)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var source=cities[selectedCity];
        int friendly=cities.Count(c=>DispatchTarget(source,c,false));
        if(friendly==0) relocate=true;
        var options=cities.Where(c=>DispatchTarget(source,c,relocate))
            .OrderBy(c=>!Adjacent(source.Id,c.Id)).ThenBy(c=>c.Owner<0).ToArray();
        if (options.Length==0) { ShowMap(selectedCity); status.Text="没有其他本军城池或相邻空城。"; return; }
        if (!options.Any(c=>c.Id==destination)) destination=(options.FirstOrDefault(c=>c.Owner==source.Owner)??options[0]).Id;
        var target=cities[destination];
        Reset(Page.Dispatch);
        TextAt("城 池 调 度　 /　 "+DateLabel(),102,60,25,gold);
        TextAt(source.Name+"　→　"+target.Name,96,115,54,ivory,true);
        TextAt(target.Owner<0?"进驻空城":"本军城池",701,140,27,gold);
        var supplies=ActionAt("运输物资",104,237,382,()=>{relocate=false;Dispatch();},!relocate);
        supplies.Disabled=friendly==0;
        if(supplies.Disabled) supplies.TooltipText="只能向其他本军城池运输物资";
        var move=ActionAt("调动武将",525,237,382,()=>{relocate=true;Dispatch();},relocate);
        CommandIcon(supplies,"grain");
        CommandIcon(move,"guards");
        if (focus==-1) (relocate ? move : supplies).GrabFocus();
        int capacity=10-target.Officers;
        var limit=CargoLimit.Between(source,target);
        int orders=Calendar.Read(ram).Orders;
        bool direct=relocate && movingRows.Count>0 && movingRows.Count<=capacity &&
            movingRows.Count<source.Officers && orders>1;
        string command="核对指令";
        Button review=null!;
        void CheckCargo()
        {
            var excess=limit.Excess(sendGold,sendRice,sendTreasures);
            review.Disabled=excess!=null;
            status.Text=excess!=null?excess+"，请调整数量或更换目标城。":
                "点数字精确输入，拖动滑条或滚轮微调。";
        }
        if (relocate)
        {
            var roster=DomesticOrder.Officers(ram,selectedCity);
            int soldiers=movingRows.Sum(row=>roster[row].Troops);
            int remaining=source.Officers-movingRows.Count;
            TextAt($"已选 {movingRows.Count} 将、{soldiers:N0} 兵　　留守 {remaining} 将、{source.Soldiers-soldiers:N0} 兵",106,319,25,gold);
            int spaces=capacity-movingRows.Count;
            TextAt(spaces<0?$"超出 {-spaces} 位":$"到达后余 {spaces} 位",723,319,24,spaces<0?new Color("ff987a"):ivory);
            SortBar(dispatchSort,104,364,802,()=>Dispatch(focus));
            var positions=dispatchSort.Positions(roster,ram);
            for(int i=0;i<roster.Length;i++)
            {
                int row=i;
                int x=104+positions[i]%2*421,y=426+positions[i]/2*76;
                bool picked=movingRows.Contains(row);
                var b=ActionAt((picked?"已选　":"")+OfficerName(roster[i])+"　"+roster[i].Troops,
                    x,y,382,()=>
                    {
                        if(!movingRows.Remove(row))
                        {
                            if(movingRows.Count>=capacity) { status.Text="目的地余位不足，请取消部分选择或改选城池。"; return; }
                            movingRows.Add(row);
                        }
                        Dispatch(row);
                    },picked,62);
                b.AddThemeFontSizeOverride("font_size",24);
                if(Portrait(OfficerName(roster[i]),x+12,y+8,46)) LeaveIconSpace(b,64);
                if (focus==row) b.GrabFocus();
            }
            if(direct)
            {
                string party=movingRows.Count==1?OfficerName(roster[movingRows.Min]):$"{movingRows.Count} 将";
                command=$"派{party}到{target.Name} · 1令";
            }
            status.Text=movingRows.Count>capacity || capacity==0?"目的地余位不足，请调整选择或更换城池。":
                movingRows.Count==source.Officers?"全员调走会失去原城，金米和后备将留在原地。":
                orders==1?"本月最后一令，核对后执行将推进回合。":
                movingRows.Count==0?"点选武将，点右侧城楼或下方按钮切换目的地。":
                $"{source.Name}留守主将　{OfficerName(roster.Where((_,i)=>!movingRows.Contains(i)).First())}　　命令书　{orders} → {orders-1}";
        }
        else
        {
            Resource("金",338,source.Gold,target.Gold,()=>sendGold,x=>sendGold=x,limit:limit.Gold,changed:CheckCargo);
            Resource("米",500,source.Rice,target.Rice,()=>sendRice,x=>sendRice=x,limit:limit.Rice,changed:CheckCargo);
            Resource("宝物",662,source.Treasures,target.Treasures,()=>sendTreasures,x=>sendTreasures=x,limit:limit.Treasures,changed:CheckCargo);
        }
        review=ActionAt(command,104,845,direct?421:322,direct?SendOfficers:ReviewDispatch,true,76);
        if(direct) review.AddThemeFontSizeOverride("font_size",26);
        if(relocate) review.Disabled=movingRows.Count==0 || movingRows.Count>capacity;
        else CheckCargo();
        ActionAt("返回地图",direct?730:461,845,direct?177:284,CloseDispatch,false,76);
        var selector=new ScrollContainer
        {
            Name="DispatchDestinations",Position=new(1054,786),Size=new(844,236),FollowFocus=true,
            HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,FocusMode=FocusModeEnum.None
        };
        var grid=new GridContainer { Columns=3 };
        grid.AddThemeConstantOverride("h_separation",15);
        grid.AddThemeConstantOverride("v_separation",16);
        panel.AddChild(selector);
        selector.AddChild(grid);
        int adjacentFriendly=cities.Count(c=>c.Owner==source.Owner && Adjacent(source.Id,c.Id));
        for(int i=0;i<options.Length;i++)
        {
            var city=options[i];
            bool active=city.Id==destination;
            void ChooseDestination()
            {
                destination=city.Id;
                Dispatch(-2);
            }
            string label=city.Name+"　"+(city.Owner<0?"空城":relocate?$"余 {10-city.Officers} 位":"本军");
            var choice=ActionAt(label,0,0,264,ChooseDestination,active,66);
            choice.Name=$"DispatchCity{city.Id}";
            choice.CustomMinimumSize=new(264,66);
            choice.AddThemeFontSizeOverride("font_size",25);
            choice.Reparent(grid,false);
            // Keep the two original target navigation slots ahead of the task controls for older saves.
            if(adjacentFriendly>1 && i<2) { buttons.Remove(choice); buttons.Insert(i,choice); }
            if(active)
            {
                move.FocusNeighborRight=choice.GetPath();
                if(focus==-2) choice.GrabFocus();
                selector.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible,choice);
            }
            var p=Pin(city,1054,230,824);
            var hit=new Button {Flat=true,Position=p-new Vector2(22,22),Size=new(44,44),AccessibilityName=label,
                FocusMode=FocusModeEnum.None,MouseDefaultCursorShape=CursorShape.PointingHand};
            hit.Pressed+=()=>choice.EmitSignal(BaseButton.SignalName.Pressed);
            panel.AddChild(hit);
        }
        // Append optional details so existing draft focus indices stay valid.
        if(direct) ActionAt("核对详情",541,845,173,ReviewDispatch,false,76);
    }

    void CloseDispatch()
    {
        ShowMap(selectedCity);
        buttons.FirstOrDefault(b=>b.Text=="调度" && !b.Disabled)?.GrabFocus();
    }

    void SendOfficers()
    {
        // Save the editable party, before preparing the native order. Undo returns
        // here without constructing an intermediate confirmation screen.
        var prior=Checkpoint();
        TransferOrder order;
        try { order=new TransferOrder(session!,Rom,destination,movingRows.ToArray()); }
        catch(InvalidOperationException e) { status.Text=e.Message; return; }
        commands.Current=order;
        if(order.AwaitingAbandonment) DrawTransfer(order);
        else ExecuteDispatch(prior);
    }

    void ReviewDispatch()
    {
        if (relocate && movingRows.Count==0) { status.Text="请先选择武将。"; return; }
        if (!relocate && sendGold+sendRice+sendTreasures==0) { status.Text="请先设置运输数量。"; return; }
        TransferOrder order;
        try
        {
            order=relocate ? new TransferOrder(session!,Rom,destination,movingRows.ToArray())
                : new TransferOrder(session!,Rom,destination,sendGold,sendRice,sendTreasures);
        }
        catch(InvalidOperationException e) { status.Text=e.Message; return; }
        DrawTransfer(order);
    }

    void DrawTransfer(TransferOrder order)
    {
        commands.Current=order;
        var src=order.Source;
        var dst=order.Destination;
        Reset(Page.DispatchReview);
        if(order.AwaitingAbandonment)
        {
            TextAt("全 员 调 动",102,106,28,gold);
            TextAt("放弃"+src.Name+"？",100,176,68,ivory,true);
            Box(104,310,806,2,"97794c");
            TextAt($"全部 {src.Officers} 名武将将带 {src.Soldiers:N0} 兵前往{dst.Name}。",104,366,32,ivory);
            TextAt($"{src.Name}将成为空城，以下物资和后备留在原地。",104,458,29,gold);
            TextAt($"金 {src.Gold:N0}　米 {src.Rice:N0}　宝物 {src.Treasures}　后备 {src.Reserve:N0}",104,534,29,ivory);
            ActionAt("返回选将",104,775,311,()=>Dispatch(),true,76).GrabFocus();
            ActionAt("放弃原城并核对",458,775,378,()=>
            {
                try { order.AcceptAbandonment(); }
                catch(InvalidOperationException e) { Dispatch(); status.Text=e.Message; return; }
                DrawTransfer(order);
            },false,76);
            status.Text="核对军令后仍可取消。";
            return;
        }
        TextAt(order.VacatesSource?"放弃"+src.Name+"　/　全员调动":relocate?"调 动 武 将":"运 输 物 资",102,106,28,gold);
        TextAt(src.Name+"　→　"+dst.Name,100,180,62,ivory,true);
        Box(104,310,806,2,"97794c");
        if (relocate)
        {
            var roster=DomesticOrder.Officers(session!.Memory(0),selectedCity);
            int index=0;
            foreach (int row in movingRows)
            {
                int x=105+index%3*262,y=340+index/3*65;
                string name=OfficerName(roster[row]);
                Portrait(name,x,y,52);
                TextAt(name,x+72,y+4,32,ivory,true);
                index++;
            }
        }
        else
        {
            TextAt($"{src.Name}留存",105,333,28,ivory,true);
            TextAt("运出",716,333,24,muted);
            Balance(384,"金","coins",src.Gold,src.Gold-sendGold);
            Balance(464,"米","grain",src.Rice,src.Rice-sendRice);
            Balance(544,"宝物","pay-money",src.Treasures,src.Treasures-sendTreasures);
        }
        Balance(641,"命令书","scroll-unfurled",order.Orders,order.Orders-1);
        ActionAt(order.VacatesSource?"确认撤空"+src.Name:"执行指令",104,775,311,()=>ExecuteDispatch(),true,76).GrabFocus();
        ActionAt("重新选择",458,775,287,()=>Dispatch(),false,76);
        status.Text=order.Orders==1?"本月最后一枚命令书，执行后将推进回合。":"取消不消耗资源。";
    }

    void ExecuteDispatch(byte[]? prior=null)
    {
        if (transfer==null) return;
        try
        {
            prior??=Checkpoint();
            var result=transfer.Confirm();
            Remember(prior);
            ShowMap(transfer.VacatesSource || transfer.Destination.Owner<0 ? result.Destination.Id : selectedCity);
            if (page!=Page.Map) return;
            status.Text=$"{result.Source.Name} → {result.Destination.Name}　　"+
                (relocate?$"调动武将 {movingRows.Count} 人":$"金 {sendGold}　米 {sendRice}　宝物 {sendTreasures}")+"　　命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
