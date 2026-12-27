using BawangHD;
using System;

public partial class Main
{
    MarketOrder? market=>ActiveOrder as MarketOrder;
    int tradeRice;

    void OpenMarket(bool sell,int quantity=0)
    {
        CancelQuote();
        try
        {
            var city=City.ReadOpening(Rom,session!.Memory(0))[selectedCity];
            if(city.Owner!=session.Context.Ruler) throw new InvalidOperationException("请选择本军城池。");
            if(!CityFacilities.Has(Rom,city.Id,Facility.Merchant))
            {
                OpenService(CityFacilities.Has(Rom,city.Id,Facility.Academy)?Facility.Academy:Facility.Clinic);
                return;
            }
            var order=new MarketOrder(session!,Rom,sell);
            DrawMarket(order,Math.Min(order.Limit,quantity));
        }
        catch(InvalidOperationException e)
        {
            ShowMap(selectedCity);
            status.Text=e.Message;
        }
    }

    void CloseMarket()
    {
        CancelQuote();
        ShowMap(selectedCity);
    }

    void DrawMarket(MarketOrder order,int quantity)
    {
        commands.Current=order;
        tradeRice=quantity;
        var city=order.Source;
        Reset(Page.Market);
        TextAt("城 中 市 集　 /　 "+DateLabel(),100,74,28,gold);
        TextAt(city.Name,98,136,60,ivory,true);
        TextAt($"金　{city.Gold:N0}　　 米　{city.Rice:N0}",405,164,29,ivory);
        var buy=ActionAt("买米",104,257,382,()=>OpenMarket(false,tradeRice),!order.Sell);
        var sell=ActionAt("卖米",525,257,382,()=>OpenMarket(true,tradeRice),order.Sell);
        CommandIcon(buy,"grain");
        CommandIcon(sell,"coins");
        (order.Sell?sell:buy).GrabFocus();
        TextAt(order.Sell?$"市价　每 100 米可得 {order.Rate} 金":$"市价　每 100 金可买 {order.Rate} 米",105,385,31,gold);
        Box(104,462,800,2,"97794c");
        Resource(order.Sell?"卖出米数":"买入米数",522,order.Limit,null,()=>tradeRice,x=>tradeRice=x,"本次上限");
        ActionAt("核对交易",104,792,300,ReviewTrade,true,80);
        ActionAt("返回地图",449,792,300,CloseMarket,false,80);
        FacilityButtons(city,order.Sell?sell:buy);
        status.Text="拖动滑条选择米数，滚轮微调。核对实际金价后成交，消耗一枚命令书。";
    }

    void ReviewTrade()
    {
        if (market==null) return;
        if (tradeRice<=0) { status.Text="请先选择米数。"; return; }
        try
        {
            market.Quote(tradeRice);
            DrawTrade(market);
        }
        catch(InvalidOperationException e)
        {
            CloseMarket();
            status.Text=e.Message;
        }
    }

    void DrawTrade(MarketOrder order)
    {
        commands.Current=order;
        tradeRice=order.Quantity;
        var city=order.Source;
        Reset(Page.MarketReview);
        TextAt("核 对 交 易　 /　 "+city.Name,102,115,30,gold);
        TextAt($"{(order.Sell?"卖出":"买入")} {order.Quantity:N0} 米",98,198,62,ivory,true);
        TextAt($"{(order.Sell?"实得":"实付")}　{order.GoldChanged:N0} 金",104,328,38,gold);
        Box(104,422,800,2,"97794c");
        Balance(459,"金","coins",city.Gold,order.GoldAfter);
        Balance(544,"米","grain",city.Rice,order.RiceAfter);
        Balance(629,"命令书","scroll-unfurled",order.Orders,order.Orders-1);
        var commit=ActionAt("确认成交",449,792,300,ExecuteTrade,true,80);
        var back=ActionAt("重新选择",104,792,300,()=>OpenMarket(order.Sell,tradeRice),false,80);
        bool overflow=order.Sell?order.GoldChanged!=order.Price:order.RiceChanged!=order.Quantity;
        (order.Price==0||overflow?back:commit).GrabFocus();
        status.Text=overflow?"库存上限为 9,999，超出的部分将损失。":
            order.Price!=order.GoldChanged?$"报价 {order.Price:N0} 金，实际扣除城中全部 {order.GoldChanged:N0} 金。":
            order.Price==0?"本次数量过少，成交金额为零。仍会消耗一枚命令书。":
            order.Orders==1?"本月最后一枚命令书，成交后将推进回合。":"取消不消耗资源。";
    }

    void ExecuteTrade()
    {
        if (market==null) return;
        try
        {
            var prior=Checkpoint();
            var result=market.Confirm();
            Remember(prior);
            ShowMap(selectedCity);
            if(page==Page.Map) status.Text=$"{result.After.Name}　　{(market.Sell?"卖出":"入库")} {market.RiceChanged:N0} 米　　"+
                $"{(market.Sell?"得":"付")} {market.GoldChanged:N0} 金　　命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
