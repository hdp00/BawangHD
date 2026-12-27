using BawangHD;
using System;

public partial class Main
{
    void BeginSearch()
    {
        try
        {
            pending!.Explore();
            DrawSearch(pending);
        }
        catch(InvalidOperationException e)
        {
            CancelQuote();
            ShowMap(selectedCity);
            status.Text=e.Message;
        }
    }

    static string Discovery(SearchReport report)=>report switch
    {
        { FullStockKind:1 or 3 }=>"寻得金，金库已满",
        { FullStockKind:2 }=>"寻得米，粮仓已满",
        { FullStockKind:4 }=>"寻得宝物，宝库已满",
        { Gold: >0 }=>$"寻得金 {report.Gold}",
        { Rice: >0 }=>$"寻得米 {report.Rice}",
        { Treasures: >0 }=>$"寻得宝物 {report.Treasures} 件",
        _=>"此行无所获"
    };

    void DrawSearch(DomesticOrder order)
    {
        commands.Current=order;
        var report=order.Report!;
        var city=order.Source;
        var ram=session!.Memory(0);
        var officer=DomesticOrder.Officers(ram,selectedCity)[chosenOfficer];
        Reset(Page.Search);
        CityDesk(city,ram,"搜索回报",order.Orders);
        TextAt(report.Candidate!=null?"寻得人才":Discovery(report),996,176,60,ivory,true);
        TextAt($"出访　{city.Name}　·　{OfficerName(officer)}",1004,302,33,ivory,true);
        Box(1000,392,796,2,"97794c");
        if (report.Candidate is { } candidate)
        {
            int left=Portrait(OfficerName(candidate),1004,426,126)?1160:1004;
            TextAt(OfficerName(candidate),left,424,46,ivory,true);
            TextAt(report.MayRefuse?"可能谢绝邀请":report.Fee==0?"愿意效力":$"需 {report.Fee} 金",left,506,26,gold);
            void Stat(string name,int value,int y,string color)
            {
                TextAt(name,1451,y,25,muted);
                Meter(1534,y+14,190,value,100,color);
                TextAt(value.ToString(),1750,y,24,ivory);
            }
            Stat("体力",candidate.Health,420,"73c2ab");
            Stat("武力",candidate.Force,472,"d98561");
            Stat("智力",candidate.Intellect,524,"8ebfdf");
            Box(1000,596,796,2,"97794c");
            TextAt($"本城金 {city.Gold}　　 登用需 {report.Fee} 金　　 驻将 {city.Officers} / 10",1004,630,28,gold);
            var yes=ActionAt("登用",1275,808,242,()=>ResolveSearch(true),true,80);
            var no=ActionAt("谢绝",1550,808,242,()=>ResolveSearch(false),false,80);
            yes.Disabled=city.Gold<report.Fee || city.Officers>=10;
            if(yes.Disabled) TextAt(city.Officers>=10?"本城驻将已满。":"本城金不足。",1004,700,24,muted);
            (yes.Disabled?no:yes).GrabFocus();
        }
        else
        {
            Balance(418,"金","coins",city.Gold,city.Gold+report.Gold,900);
            Balance(497,"米","grain",city.Rice,city.Rice+report.Rice,900);
            Balance(576,"宝物","pay-money",city.Treasures,city.Treasures+report.Treasures,900);
            Balance(655,"命令书","scroll-unfurled",order.Orders,order.Orders-1,900);
            ActionAt("收讫",1550,808,242,()=>ResolveSearch(null),true,80).GrabFocus();
        }
        ActionAt("撤销搜索",1000,808,242,ReturnFromOrder,false,80);
        if(order.Orders==1) TextAt("本月最后一令，结算后将推进回合。",1000,940,25,gold);
        status.Text="本次搜索消耗一枚命令书。撤销可恢复到发令前。";
    }

    void ResolveSearch(bool? hire)
    {
        if (pending?.Report is not { } report) return;
        try
        {
            var prior=Checkpoint();
            var result=pending.FinishSearch(hire);
            Remember(prior);
            string message=hire switch
            {
                true when result.Refused=>$"{OfficerName(report.Candidate!)}谢绝了邀请　未花费金　驻将 {result.After.Officers} 人",
                true=>$"登用{OfficerName(report.Candidate!)}　花费 {result.Gold} 金　驻将 {result.After.Officers} 人",
                false=>"已谢绝登用",
                null=>Discovery(report)
            };
            AfterCommission($"{result.After.Name}　　{message}　　命令书 −1");
        }
        catch(InvalidOperationException e)
        {
            ShowMap(selectedCity);
            status.Text=e.Message;
        }
        finally { CancelQuote(); }
    }
}
