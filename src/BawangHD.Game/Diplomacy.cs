using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    static string Chance(int threshold)=>$"{Math.Clamp(threshold,0,100)}%";
    static string ChanceTint(int threshold)=>threshold>=70?"80dbac":threshold>=35?"f3cd79":"ff9988";
    static Color ChanceColor(int threshold)=>new(ChanceTint(threshold));
    readonly OfficerSort envoySort=new();
    int ally;
    AllianceOrder? alliance=>ActiveOrder as AllianceOrder;

    string TreatyEnd(int months)
    {
        var (year,month)=AllianceOrder.Expires(Calendar.Read(session!.Memory(0)),months);
        return $"{year} 年 {month} 月到期";
    }

    void CloseDiplomacy()
    {
        ShowMap(selectedCity);
        buttons.Single(b=>b.Text=="外交").GrabFocus();
    }

    void Diplomacy(int target=-1,int row=-1)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        int source=ram[selectedCity*32];
        var candidates=Enumerable.Range(0,7).Where(i=>AllianceOrder.Eligible(ram,source,i)).ToArray();
        if(candidates.Length==0) { ShowMap(selectedCity); status.Text="没有其他在位君主。"; return; }
        ally=candidates.Contains(target)?target:candidates[0];
        Reset(Page.Diplomacy);
        TextAt(City.NameOf(selectedCity)+"　 /　 "+DateLabel(),86,60,26,gold);
        TextAt("外交",81,107,58,ivory,true);
        ActionAt("离间",385,110,278,()=>SchemeMap(false),false,72);
        var hire=ActionAt("招揽",684,110,278,()=>SchemeMap(true),false,72);
        hire.Disabled=City.ReadOpening(Rom,ram)[selectedCity].Officers>=10;
        if(hire.Disabled) hire.Text="招揽 · 驻将已满";
        TextAt("结盟与解盟　/　选择势力",87,209,27,muted);
        for(int i=0;i<candidates.Length;i++)
        {
            int id=candidates[i], x=86+i%3*299,y=261+i/3*92;
            int months=AllianceOrder.Duration(ram,source,id);
            string name=OfficerName(ram[0xf07+8*id]);
            var button=ActionAt(name+(months>0?$"  盟 {months}月":""),x,y,278,()=>Diplomacy(id),id==ally,76);
            button.AddThemeFontSizeOverride("font_size",months>0?22:28);
            if(Portrait(name,x+10,y+9,58)) LeaveIconSpace(button,66);
            if(id==ally) button.GrabFocus();
        }
        Box(86,459,878,2,"917749");
        int time=AllianceOrder.Duration(ram,source,ally);
        if(time>0)
        {
            TextAt($"盟约尚余 {time} 个月",87,515,40,ivory,true);
            TextAt(TreatyEnd(time)+"，到期前双方不能互相出征。",87,597,27,gold);
            TextAt("提前解盟消耗一枚命令书。",87,652,25,muted);
            ActionAt("解除盟约",86,720,375,()=>ReviewAlliance(-1),false,80);
            status.Text="确认解除前可返回。";
        }
        else
        {
            TextAt("选择使者",86,498,29,gold,true);
            TextAt("智力 / 德行　议价通过率",670,502,23,muted);
            SortBar(envoySort,378,902,583,()=>Diplomacy(ally,row));
            var people=DomesticOrder.Officers(ram,selectedCity);
            var positions=envoySort.Positions(people,ram);
            var estimates=people.Select(o=>AllianceForecast.Read(Rom,ram,source,ally,o)).ToArray();
            int best=estimates.Max(e=>e.Threshold);
            for(int i=0;i<people.Length;i++)
            {
                int index=i, x=86+positions[i]%2*451,y=557+positions[i]/2*64;
                var o=people[i];
                string name=OfficerName(o);
                var f=estimates[i];
                var b=ActionAt($"{name}　 {o.Intellect} / {o.Virtue}　 {Chance(f.Threshold)}",x,y,426,()=>ReviewAlliance(index),false,56);
                b.AddThemeFontSizeOverride("font_size",22);
                Portrait(name,x+8,y+5,46);
                LeaveIconSpace(b,54);
                Meter(x+286,y+45,116,Math.Min(100,f.Threshold),100,ChanceTint(f.Threshold));
                if(best>0 && f.Threshold==best) Box(x+2,y+3,4,50,"D7AF68");
                if(i==row) b.GrabFocus();
            }
            status.Text=best>0?"金线标出议价通过率最高的使者。选择使者可查看可能索取的金米。":
                "本城使者均无法促成谈判。可以换城出使。";
        }
        ActionAt("返回地图",86,897,259,CloseDiplomacy,false,57);
    }

    void ReviewAlliance(int row)
    {
        try
        {
            commands.Current=new AllianceOrder(session!,Rom,ally,row);
            DrawAlliance();
        }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawAlliance()
    {
        var order=alliance!;
        var ram=session!.Memory(0);
        string name=OfficerName(ram[0xf07+8*ally]);
        Reset(order.Offered?Page.AllianceTerms:Page.AllianceReview);
        TextAt(order.Source.Name+"　 /　 外交",100,96,27,gold);
        TextAt(order.Offered?"盟约条件":order.Breaking?"解除盟约":"派遣使者",95,174,61,ivory,true);
        TextAt($"对方　{name}军",103,314,35,ivory);
        if(order.Offered)
        {
            string resource=order.Rice?"米":"金";
            int stock=order.Rice?order.Source.Rice:order.Source.Gold;
            CityIcon(order.Rice?"grain":"coins",105,423,43);
            TextAt($"对方要求　{resource} {order.Tribute:N0}",171,421,39,gold,true);
            TextAt($"本城现有　{resource} {stock:N0}",103,510,29,ivory);
            Meter(504,529,354,stock,Math.Max(1,(int)order.Tribute),order.Affordable?"65b49a":"d98265");
            TextAt(order.Affordable?$"同意后余 {stock-order.Tribute:N0}，盟约 {TreatyEnd(AllianceOrder.OutgoingMonths)}。":
                "本城不足以支付，无法达成盟约。",103,595,27,muted);
            var accept=ActionAt("接受条件",103,764,355,()=>ResolveAlliance(true),true,78);
            var decline=ActionAt("拒绝条件",498,764,355,()=>ResolveAlliance(false),false,78);
            (order.Affordable?accept:decline).GrabFocus();
            status.Text="出使已用一枚命令书。请答复对方，取消键打开菜单。";
            return;
        }
        if(order.Breaking)
        {
            TextAt($"尚余 {order.Months} 个月，确认后双方盟约立即终止。",103,439,30,gold);
            TextAt($"命令书　{order.Orders} → {order.Orders-1}",103,591,30,gold);
        }
        else
        {
            var officer=DomesticOrder.Officers(ram,selectedCity)[order.EnvoyRow];
            string envoy=OfficerName(officer);
            int left=Portrait(envoy,103,397,107)?237:103;
            TextAt($"使者　{envoy}　　 智力 {officer.Intellect}　 德行 {officer.Virtue}",left,426,29,ivory);
            var f=order.Forecast!.Value;
            TextAt($"命令书　{order.Orders} → {order.Orders-1}",103,545,29,gold);
            TextAt($"议价通过率　{Chance(f.Threshold)}",511,531,28,ChanceColor(f.Threshold));
            Meter(511,584,347,Math.Min(100,f.Threshold),100,ChanceTint(f.Threshold));
            if(f.Threshold>0)
            {
                TextAt($"若愿谈判，需 {f.Tribute} 金或 {f.Tribute} 米，盟期十二个月。",103,636,28,ivory);
                TextAt($"本城　金 {order.Source.Gold:N0}　　 米 {order.Source.Rice:N0}",103,689,25,muted);
            }
            else TextAt("本次出使无法达成盟约，可返回另选使者。",103,649,28,gold);
        }
        var confirm=ActionAt(order.Breaking?"确认解盟":"确认出使",103,764,355,()=>ResolveAlliance(null),true,78);
        var back=ActionAt("返回外交",498,764,355,()=>Diplomacy(ally,order.EnvoyRow),false,78);
        bool shortGold=order.Forecast?.Tribute>order.Source.Gold, shortRice=order.Forecast?.Tribute>order.Source.Rice;
        (order.Breaking || order.Forecast?.Threshold==0 || shortGold && shortRice?back:confirm).GrabFocus();
        status.Text=order.Breaking?"解除盟约不返还结盟费用。":
            (order.Forecast?.Threshold==0?"对方将拒绝谈判。":shortGold && shortRice?"金米均不足，无法缔约。":
            shortGold?"若对方索取金，本城不足以支付。":shortRice?"若对方索取米，本城不足以支付。":
            "对方可能拒绝谈判，提出条件后可自行决定是否接受。")+"出使消耗一枚命令书。";
    }

    void ResolveAlliance(bool? answer)
    {
        var prior=Checkpoint();
        try
        {
            var result=answer.HasValue?alliance!.Answer(answer.Value):alliance!.Send();
            Remember(prior);
            if(result==AllianceResult.Offered) { DrawAlliance(); return; }
            string name=OfficerName(session!.Memory(0)[0xf07+8*ally]);
            commands.Current=null;
            ShowMap(selectedCity);
            if(page!=Page.Map) return;
            status.Text=result switch
            {
                AllianceResult.Agreed=>$"已与{name}军结盟，盟期十二个月。",
                AllianceResult.Cancelled=>$"已解除与{name}军的盟约。",
                AllianceResult.Declined=>"已拒绝条件，未支付金米。",
                AllianceResult.Insufficient=>"金米不足，未达成盟约。",
                _=>$"{name}军拒绝了结盟请求。"
            };
        }
        catch(InvalidOperationException e)
        {
            Resume(GameSave.Load(session!,Rom,prior));
            status.Text=e.Message;
        }
    }
}
