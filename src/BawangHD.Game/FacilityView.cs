using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    ServiceOrder? serviceOrder=>ActiveOrder as ServiceOrder;
    TreasureSale? sale=>ActiveOrder as TreasureSale;
    Facility service;
    int saleCount;

    // Append controls after the original rice editor so older drafts retain focus.
    void FacilityButtons(City city,Button entry)
    {
        const int left=1054;
        bool merchant=CityFacilities.Has(Rom,city.Id,Facility.Merchant);
        bool academy=CityFacilities.Has(Rom,city.Id,Facility.Academy);
        bool clinic=CityFacilities.Has(Rom,city.Id,Facility.Clinic);
        TextAt("城内设施",left,732,32,ivory,true);
        TextAt(merchant?$"宝物　{city.Treasures} 件":"本城无商人",left+520,742,24,muted);
        Button Choice(string caption,int i,bool available,bool active,Action visit)
        {
            bool top=i is 0 or 1 or 4;
            int x=top?left+(i==4?2:i)*278:left+i%2*418;
            var b=ActionAt(caption,x,top?802:890,top?258:396,visit,active,71);
            b.Disabled=!available;
            b.FocusNeighborLeft=entry.GetPath();
            return b;
        }
        var rice=Choice("米市",0,merchant,page==Page.Market,()=>OpenMarket(false));
        var jewel=Choice("出售宝物",1,merchant && city.Treasures>0,page==Page.Sale,()=>OpenSale(1));
        var study=Choice("学堂",2,academy,page==Page.Service && service==Facility.Academy,()=>OpenService(Facility.Academy));
        var clinicButton=Choice("医馆",3,clinic,page==Page.Service && service==Facility.Clinic,()=>OpenService(Facility.Clinic));
        var armory=Choice("武器店",4,CityFacilities.Has(Rom,city.Id,Facility.Armory),page==Page.Armory,()=>OpenArmory());
        CommandIcon(rice,"grain");
        CommandIcon(jewel,"coins");
        CommandIcon(armory,"crossed-swords");
        CommandIcon(study,"scroll-unfurled");
        foreach(var b in new[]{rice,jewel,study,clinicButton,armory})
            if(b.Disabled) b.TooltipText=b==jewel && merchant?"城中没有宝物可售":"本城未开放此设施";
        // When only diagonal choices exist, the D-pad must still reach both.
        if(merchant && (academy || clinic))
        {
            rice.FocusNeighborBottom=(academy?study:clinicButton).GetPath();
            jewel.FocusNeighborBottom=(clinic?clinicButton:study).GetPath();
            study.FocusNeighborTop=rice.GetPath();
            clinicButton.FocusNeighborTop=(jewel.Disabled?rice:jewel).GetPath();
        }
        if(merchant && !jewel.Disabled)
        {
            jewel.FocusNeighborLeft=rice.GetPath();
            rice.FocusNeighborRight=jewel.GetPath();
        }
        if(academy && clinic)
        {
            clinicButton.FocusNeighborLeft=study.GetPath();
            study.FocusNeighborRight=clinicButton.GetPath();
        }
        if(!armory.Disabled)
        {
            var previous=jewel.Disabled?rice:jewel;
            if(merchant)
            {
                previous.FocusNeighborRight=armory.GetPath();
                armory.FocusNeighborLeft=previous.GetPath();
            }
            if(clinic || academy)
            {
                armory.FocusNeighborBottom=(clinic?clinicButton:study).GetPath();
                if(clinic || !merchant) (clinic?clinicButton:study).FocusNeighborTop=armory.GetPath();
            }
        }
        var active=page==Page.Armory?armory:page==Page.Market?rice:page==Page.Sale?jewel:
            service==Facility.Academy?study:clinicButton;
        if(page!=Page.Market) entry.FocusNeighborRight=active.GetPath();
        else buttons.First(b=>b.Text=="卖米").FocusNeighborRight=active.GetPath();
    }

    void OpenService(Facility kind,int focus=-1)
    {
        CancelQuote();
        service=kind;
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        var roster=DomesticOrder.Officers(ram,selectedCity);
        bool heal=kind==Facility.Clinic;
        Reset(Page.Service);
        TextAt(city.Name+"　 /　 "+DateLabel(),104,63,26,gold);
        TextAt(heal?"医馆":"学堂",98,114,55,ivory,true);
        TextAt($"城中金　{city.Gold:N0}",651,149,29,gold);
        TextAt("驻将",109,224,25,muted);
        TextAt(heal?"体力 / 上限":"智力",464,224,25,muted);
        TextAt("费用",743,224,25,muted);
        Button? selected=null;
        for(int i=0;i<roster.Length;i++)
        {
            int row=i,y=270+i*60;
            var o=roster[i];
            int price=ServiceOrder.Fee(Rom,kind,o);
            bool enabled=price>0 && city.Gold>=price;
            string name=OfficerName(o);
            var b=ActionAt("",104,y,806,()=>ReviewService(row),false,55);
            b.Disabled=!enabled;
            int start=Portrait(name,118,y+5,43)?181:120;
            TextAt(name,start,y+6,29,enabled?ivory:muted,true);
            string stat=heal?$"{o.Health} / {CityFacilities.MaxHealth(Rom,o.Id)}":o.Intellect.ToString();
            string fee=price==0?(heal?"已满":"已结业"):price>city.Gold?"金不足":$"{price} 金";
            TextAt(stat,464,y+2,24,ivory);
            Meter(464,y+40,172,heal?o.Health:o.Intellect,heal?Math.Max(1,(int)CityFacilities.MaxHealth(Rom,o.Id)):80,
                heal?"68bda6":"78afd3");
            TextAt(fee,743,y+9,25,enabled?gold:muted);
            b.AccessibilityName=$"{name} {stat} {fee}";
            if(enabled && (selected==null || focus==row)) selected=b;
        }
        var back=ActionAt("返回地图",104,887,270,CloseMarket);
        selected??=back;
        selected.GrabFocus();
        FacilityButtons(city,selected);
        status.Text=heal?"选择受伤的武将恢复体力，每次花费 50 金。":"智力低于 80 的武将可以进学。选择武将核对费用。";
    }

    void ReviewService(int row)
    {
        try { DrawServiceReview(new ServiceOrder(session!,Rom,service,row)); }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawServiceReview(ServiceOrder order)
    {
        commands.Current=order;
        service=order.Service;
        var o=order.Recipient;
        bool heal=service==Facility.Clinic;
        Reset(Page.ServiceReview);
        TextAt(order.Source.Name+"　 /　 "+(heal?"医馆":"学堂"),104,111,28,gold);
        TextAt(heal?"治疗伤将":"武将进学",100,178,65,ivory,true);
        int left=Portrait(OfficerName(o),104,321,130)?278:104;
        TextAt(OfficerName(o),left,326,44,ivory,true);
        TextAt(heal?$"体力　{o.Health} / {CityFacilities.MaxHealth(Rom,o.Id)}":$"智力　{o.Intellect}",left,404,28,gold);
        Box(104,502,804,2,"97794c");
        Balance(543,"金","coins",order.Source.Gold,order.Source.Gold-order.Cost);
        Balance(632,"命令书","scroll-unfurled",order.Orders,order.Orders-1);
        ActionAt(heal?"确认治疗":"确认进学",104,791,330,ExecuteService,true,78).GrabFocus();
        ActionAt("重新选将",471,791,312,()=>OpenService(service,order.Row),false,78);
        status.Text=order.Orders==1?"执行后将交由其他势力行动。":"返回可重新选将，不消耗金或命令书。";
    }

    void ExecuteService()
    {
        if(serviceOrder==null) return;
        try
        {
            var prior=Checkpoint();
            bool heal=serviceOrder.Service==Facility.Clinic;
            int cost=serviceOrder.Cost;
            var result=serviceOrder.Confirm();
            Remember(prior);
            ShowMap(selectedCity);
            if(page==Page.Map) status.Text=$"{OfficerName(result.Officer)}　{(heal?"体力":"智力")} +{result.Increase}　　 金 −{cost}　　 命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }

    void OpenSale(int count,int direction=0)
    {
        CancelQuote();
        var city=City.ReadOpening(Rom,session!.Memory(0))[selectedCity];
        saleCount=Math.Clamp(count,1,city.Treasures);
        Reset(Page.Sale);
        TextAt(city.Name+"　 /　 商人",104,91,27,gold);
        TextAt("出售宝物",100,161,60,ivory,true);
        TextAt($"每件　{TreasureSale.UnitPrice(Rom)} 金　　　城中金　{city.Gold:N0}",104,285,30,ivory);
        Box(104,382,810,2,"97794c");
        TextAt($"出售件数　 /　 库存 {city.Treasures} 件",104,441,29,gold);
        var fewer=ActionAt("−1",104,521,170,()=>OpenSale(saleCount-1,-1));
        fewer.Disabled=saleCount<=1;
        var quantity=TextAt($"{saleCount} 件",274,533,31,ivory);
        quantity.Size=new(258,44);
        quantity.HorizontalAlignment=HorizontalAlignment.Center;
        var more=ActionAt("+1",532,521,170,()=>OpenSale(saleCount+1,1));
        more.Disabled=saleCount>=city.Treasures;
        TextAt($"总价　{saleCount*TreasureSale.UnitPrice(Rom):N0} 金",104,662,33,gold);
        var review=ActionAt("核对交易",104,792,300,ReviewSale,true,80);
        ActionAt("返回地图",449,792,300,CloseMarket,false,80);
        (direction>0 && !more.Disabled?more:direction<0 && !fewer.Disabled?fewer:review).GrabFocus();
        FacilityButtons(city,review);
        status.Text="每笔交易消耗一枚命令书。城中金不能超过 9,999。";
    }

    void ReviewSale()
    {
        try { DrawSaleReview(new TreasureSale(session!,Rom,saleCount)); }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawSaleReview(TreasureSale order)
    {
        commands.Current=order;
        saleCount=order.Quantity;
        Reset(Page.SaleReview);
        var city=order.Source;
        TextAt("核对交易　 /　 "+city.Name,104,108,28,gold);
        TextAt($"出售宝物　{saleCount} 件",100,187,58,ivory,true);
        int total=Math.Min(9999,city.Gold+order.Proceeds);
        TextAt($"实得　{total-city.Gold:N0} 金",104,345,37,gold);
        Box(104,433,804,2,"97794c");
        Balance(471,"金","coins",city.Gold,total);
        Balance(556,"宝物","pay-money",city.Treasures,city.Treasures-saleCount);
        Balance(641,"命令书","scroll-unfurled",order.Orders,order.Orders-1);
        var commit=ActionAt("确认成交",449,792,300,ExecuteSale,true,80);
        var edit=ActionAt("重新选择",104,792,300,()=>OpenSale(saleCount),false,80);
        bool capped=total<city.Gold+order.Proceeds;
        (capped?edit:commit).GrabFocus();
        status.Text=capped?"超过城中金上限的部分不会入库。":order.Orders==1?"执行后将推进回合。":"返回可修改数量。";
    }

    void ExecuteSale()
    {
        if(sale==null) return;
        try
        {
            var prior=Checkpoint();
            var result=sale.Confirm();
            Remember(prior);
            ShowMap(selectedCity);
            if(page==Page.Map) status.Text=$"{result.After.Name}　　宝物 −{saleCount}　　金 +{result.After.Gold-result.Before.Gold}　　命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
