using BawangHD;
using System;

public partial class Main
{
    RecruitOrder? recruitment=>ActiveOrder as RecruitOrder;
    bool allocationFromMap; // Legacy saves opened from the former map shortcut.
    int requested;

    void Military(int? hundreds=null)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        int limit=RecruitOrder.Limit(city.Gold,city.Reserve);
        Reset(Page.Military);
        CityDesk(city,ram,"军备",Calendar.Read(ram).Orders);
        TextAt("征兵与分兵",1003,160,44,ivory,true);
        void Stock(int x,string icon,string caption,int amount)
        {
            Box(x,275,254,108,"152b3b");
            CityIcon(icon,x+17,305,47);
            TextAt(caption,x+85,286,22,muted);
            TextAt(amount.ToString("N0"),x+85,318,33,ivory);
        }
        Stock(1004,"coins","城中金",city.Gold);
        Stock(1278,"guards","带兵",city.Soldiers);
        Stock(1552,"pikeman","后备",city.Reserve);
        TextAt("计划征兵",1004,472,34,ivory,true);
        var count=TextAt("",1376,471,30,gold);
        var price=TextAt("",1005,685,27,ivory);
        void ShowAmount(int value)
        {
            requested=Math.Clamp(value,0,limit);
            count.Text=requested==0 ? "只分兵" : $"{requested*100:N0} 人";
            price.Text=$"每百人 20 金　　将花费 {requested*20:N0} 金　　本城可征 {limit*100:N0} 人";
        }
        ShowAmount(hundreds??1);
        var slider=AmountSlider("计划征兵（百人）",1004,400,799,limit,requested,ShowAmount);
        void SetAmount(int value)=>slider.Value=Math.Clamp(value,0,limit);
        ActionAt("− 100",1215,460,144,()=>SetAmount(requested-1));
        ActionAt("+ 100",1580,460,144,()=>SetAmount(requested+1));
        ActionAt("核算并分兵",1492,938,312,PrepareRecruitment,true,78).GrabFocus();
        ActionAt("返回地图",1004,938,275,()=>ShowMap(selectedCity),false,78);
        ActionAt("− 1,000",1004,560,180,()=>SetAmount(requested-10));
        ActionAt("+ 1,000",1210,560,180,()=>SetAmount(requested+10));
        ActionAt("只分兵",1416,560,180,()=>{ SetAmount(0); PrepareRecruitment(); });
        ActionAt("征至上限",1622,560,180,()=>SetAmount(limit));
        TextAt("只分兵可直接调配现有兵力，不另花金。",1005,751,26,muted);
        status.Text="征兵或只分兵均需一枚命令书。下一步可分配兵力，取消不消耗资源。";
    }

    void BackFromAllocation()
    {
        if(allocationFromMap)
        {
            CancelQuote();
            ShowMap(selectedCity);
        }
        else Military(requested);
    }

    void PrepareRecruitment()
    {
        try
        {
            commands.Current=new RecruitOrder(session!,Rom,requested);
            Allocate();
        }
        catch(InvalidOperationException e)
        {
            Military(requested);
            status.Text=e.Message;
        }
    }

    void Allocate(int focus=0)
    {
        var order=recruitment!;
        Reset(Page.Allocate);
        CityDesk(order.Source,session!.Memory(0),order.Recruits==0?"只分兵":$"征兵 {order.Recruits:N0} 人",order.Orders);
        TextAt($"后备　{order.Reserve:N0}",1583,137,30,gold);
        TextAt($"金　{order.Source.Gold} → {order.Source.Gold-order.Cost}　　 命令书　{order.Orders} → {order.Orders-1}",1004,143,27,gold);
        Box(1004,206,806,2,"97794c");
        TextAt("驻城武将",1010,226,25,muted);
        TextAt("带兵",1246,226,25,muted);
        TextAt("调回后备",1419,226,25,muted);
        TextAt("补充兵力",1664,226,25,muted);
        for(int i=0;i<order.Roster.Count;i++)
        {
            int row=i, y=278+i*56;
            string name=OfficerName(order.Roster[i]);
            Portrait(name,1010,y+4,40);
            TextAt(name,1066,y+4,28,ivory,true);
            int troops=order.Troops(i);
            StatCell(1239,y,99,troops,1000,"d9b471");
            for(int k=0;k<2;k++)
            {
                bool increase=k==1;
                int index=i*2+k;
                int change=RecruitOrder.Adjustment(troops,order.Reserve,increase);
                string label=change==0 ? "—" : change>0 ? $"+ {change}" : $"− {-change}";
                var b=ActionAt(label,1465+150*k,y,104,()=>AdjustTroops(row,increase,index),false,48);
                b.AddThemeFontSizeOverride("font_size",24);
                if (index==focus) b.GrabFocus();
            }
        }
        ActionAt(order.Recruits==0?"确认分兵":"确认征兵",1492,854,312,CommitRecruitment,true,72);
        ActionAt(allocationFromMap?"取消分兵":"重新选择",1004,854,273,BackFromAllocation,false,72);
        if(order.Orders==1) TextAt("本月最后一令，确认后将推进回合。",1360,962,25,new Godot.Color("ffb28e"));
        // Keep the indices of existing controls for drafts written before bulk adjustment.
        for(int i=0;i<order.Roster.Count;i++)
        for(int k=0;k<2;k++)
        {
            int row=i,index=buttons.Count;
            bool increase=k==1;
            var b=ActionAt(increase?"补满":"调回",1365+k*365,278+row*56,90,
                ()=>AdjustTroops(row,increase,index,true),false,48);
            b.AddThemeFontSizeOverride("font_size",23);
            b.TooltipText=increase?"尽量补满这位武将的兵力":"尽量将这位武将的兵力调回后备";
            if(index==focus) b.GrabFocus();
        }
        status.Text=(order.Recruits<requested*100?"已按可征人数调整。":"")+
            (order.Orders==1?"本月最后一枚命令书，确认后将推进回合。":"可保留后备兵。取消将撤回全部分配。");
    }

    void AdjustTroops(int row,bool increase,int focus,bool all=false)
    {
        try
        {
            var order=recruitment!;
            if(!order.Adjust(row,increase))
            {
                status.Text=increase?"武将兵力已满或后备不足。":"该武将无法再调出兵力。";
                return;
            }
            while(all && RecruitOrder.Adjustment(order.Troops(row),order.Reserve,increase)!=0)
                if(!order.Adjust(row,increase)) break;
            Allocate(focus);
        }
        catch(InvalidOperationException e) { BackFromAllocation(); status.Text=e.Message; }
    }

    void CommitRecruitment()
    {
        if (recruitment==null) return;
        try
        {
            var prior=Checkpoint();
            var result=recruitment.Confirm();
            Remember(prior);
            int amount=recruitment.Recruits;
            ShowMap(selectedCity);
            string action=amount==0?"分兵完成":$"征兵 {amount:N0} 人";
            status.Text=$"{result.After.Name}　{action}　　后备 {result.After.Reserve} 人　　花费 {result.Gold} 金　　命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
