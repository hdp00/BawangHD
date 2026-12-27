using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    SchemeOrder? scheme=>ActiveOrder as SchemeOrder;
    bool schemeRecruit;
    int schemeCity,schemeRow;
    string SchemeName=>schemeRecruit?"招揽":"离间";

    void SchemeMap(bool recruit)
    {
        schemeRecruit=recruit;
        ShowMap(selectedCity,scheming:true);
    }

    void BackFromScheme()
    {
        switch(page)
        {
            case Page.SchemeReview: SchemeRoster(true,scheme!.AgentRow); break;
            case Page.SchemeAgent: SchemeRoster(false,schemeRow); break;
            case Page.SchemeTarget:
                SchemeMap(schemeRecruit);
                buttons[schemeCity].GrabFocus();
                break;
            case Page.SchemeMap:
                Diplomacy();
                buttons.FirstOrDefault(b=>b.Text==SchemeName)?.GrabFocus();
                break;
        }
    }

    readonly OfficerSort targetSort=new(),agentSort=new();

    void SchemeRoster(bool own,int focus=-1)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var city=cities[own?selectedCity:schemeCity];
        var people=DomesticOrder.Officers(ram,city.Id);
        Reset(own?Page.SchemeAgent:Page.SchemeTarget);
        TextAt(SchemeName+"　/　"+city.Name,86,60,28,gold);
        TextAt(own?"派遣武将":"选择目标",81,110,55,ivory,true);
        if(own)
        {
            var subject=DomesticOrder.Officers(ram,schemeCity)[schemeRow];
            TextAt($"目标　{OfficerName(subject)}　忠诚 {RewardOrder.Loyalty(ram,subject.Id)}",87,211,27,ivory);
        }
        else TextAt("请选择君主以外的驻将",87,211,26,muted);
        TextAt(own?"智力 / 德行":"智力 / 忠诚",736,215,24,gold);
        var sort=own?agentSort:targetSort;
        SortBar(sort,407,120,548,()=>SchemeRoster(own,focus));
        var positions=sort.Positions(people,ram);
        Button? preferred=null;
        int firstPosition=int.MaxValue;
        for(int i=0;i<people.Length;i++)
        {
            int index=i,x=86+positions[i]%2*451,y=291+positions[i]/2*109;
            var o=people[i];
            bool eligible=own || SchemeOrder.Eligible(ram,cities[selectedCity],city,i);
            string name=OfficerName(o);
            string stats=eligible?$"{o.Intellect} / {(own?o.Virtue:RewardOrder.Loyalty(ram,o.Id))}":"君主";
            var b=ActionAt($"{name}　　 {stats}",x,y,426,()=>
            {
                if(own) ReviewScheme(index);
                else { schemeRow=index; SchemeRoster(true); }
            },false,93);
            b.AddThemeFontSizeOverride("font_size",26);
            if(Portrait(name,x+10,y+9,75)) LeaveIconSpace(b,85);
            b.Disabled=!eligible;
            if(eligible && (focus==index || positions[i]<firstPosition))
            {
                preferred=b;
                firstPosition=focus==index?-1:positions[i];
            }
        }
        var back=ActionAt(own?"重选目标":"重选城池",86,875,285,BackFromScheme,false,65);
        (preferred??back).GrabFocus();
        status.Text=preferred==null?"本城没有可选武将，请选择其他城池。":
            own?"选好执行武将后，可核对本次行动。":
            schemeRecruit?"忠诚达到 76 的武将无法招揽，可先尝试离间。":"忠诚越低，越容易离间。";
    }

    void ReviewScheme(int row)
    {
        try
        {
            commands.Current=new SchemeOrder(session!,Rom,schemeRecruit,schemeCity,schemeRow,row);
            DrawScheme();
        }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawScheme()
    {
        var order=scheme!;
        Reset(Page.SchemeReview);
        TextAt(order.Source.Name+"　 /　 "+DateLabel(),86,60,26,gold);
        TextAt("确认"+SchemeName,81,110,55,ivory,true);
        void Person(Officer officer,int y,string role,string detail)
        {
            string name=OfficerName(officer);
            int x=Portrait(name,90,y,149)?276:100;
            TextAt(role,x,y+8,25,muted);
            TextAt(name,x,y+58,46,ivory,true);
            TextAt(detail,552,y+71,29,gold);
        }
        Person(order.Agent,245,"执行武将",$"智力 {order.Agent.Intellect}　德行 {order.Agent.Virtue}");
        Box(90,438,856,2,"917749");
        Person(order.Subject,481,order.Target.Name+"驻将",$"忠诚 {order.Loyalty}");
        var forecast=order.Forecast;
        bool impossible=forecast.Threshold==0;
        TextAt("命令书　"+order.Orders+"　→　"+(order.Orders-1),100,697,31,gold);
        TextAt((order.Recruit?"招揽成功率":"离间初判")+$"　{Chance(forecast.Threshold)}",525,674,30,ChanceColor(forecast.Threshold));
        Meter(525,735,390,Math.Min(100,forecast.Threshold),100,ChanceTint(forecast.Threshold));
        var confirm=ActionAt("确认"+SchemeName,95,801,390,ResolveScheme,true,82);
        var revise=ActionAt("重选武将",525,801,390,BackFromScheme,false,82);
        (impossible?revise:confirm).GrabFocus();
        string hint=impossible ? order.Recruit && order.Loyalty>=76
            ? "忠诚达到 76，无法招揽，可先尝试离间。" : $"本次{SchemeName}必定失败。"
            : order.Recruit ? "招揽成功后，目标武将加入本城。"
            : forecast.LeastLoss==forecast.GreatestLoss ? $"初判通过后，忠诚降低 {forecast.LeastLoss} 点。"
            : $"初判通过后，忠诚降低 {forecast.LeastLoss} 至 {forecast.GreatestLoss} 点。";
        status.Text=hint+"失败也会消耗一枚命令书。";
    }

    void ResolveScheme()
    {
        var prior=Checkpoint();
        var order=scheme!;
        try
        {
            var result=order.Confirm();
            Remember(prior);
            commands.Current=null;
            ShowMap(selectedCity);
            if(page!=Page.Map) return;
            string name=OfficerName(order.Subject);
            status.Text=!result.Success?$"{SchemeName}{name}失败，已消耗一枚命令书。":
                schemeRecruit?$"{name}已加入{order.Source.Name}，忠诚 {result.Loyalty}。"+
                    (result.Vacated?$"{order.Target.Name}已成为空城。":""):
                $"离间成功，{name}的忠诚 {order.Loyalty} → {result.Loyalty}。";
            if(order.Orders>1 && !(order.Recruit && result.Success))
                OfferNextScheme(order,result,name);
        }
        catch(InvalidOperationException e)
        {
            Resume(GameSave.Load(session!,Rom,prior));
            status.Text=e.Message;
        }
    }

    // Only this map render keeps the shortcuts. Rebuild the quote on every click.
    void OfferNextScheme(SchemeOrder last,SchemeResult result,string name)
    {
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var source=cities[selectedCity];
        var target=cities[last.Target.Id];
        if(source.Id!=last.Source.Id || source.Owner!=last.Source.Owner || target.Owner!=last.Target.Owner ||
            ram[0xf05]!=last.Orders-1) return;
        int agent=Array.FindIndex(DomesticOrder.Officers(ram,source.Id),o=>o.Id==last.Agent.Id);
        int row=Array.FindIndex(DomesticOrder.Officers(ram,target.Id),o=>o.Id==last.Subject.Id);
        if(agent<0 || !SchemeOrder.Eligible(ram,source,target,row)) return;
        void Review(bool recruit)
        {
            schemeRecruit=recruit;
            schemeCity=target.Id;
            schemeRow=row;
            ReviewScheme(agent);
        }
        status.Text=result.Success?$"{name}忠诚 {last.Loyalty} → {result.Loyalty}":$"{SchemeName}{name}失败　令 −1";
        var incite=ActionAt(last.Recruit?"改用离间":"再离间",402,970,162,()=>Review(false),false,66);
        var invite=ActionAt(last.Recruit?"再招揽":"改用招揽",578,970,162,()=>Review(true),false,66);
        invite.Disabled=source.Officers>=10;
        incite.TooltipText=$"由{OfficerName(last.Agent)}离间{name}，确认前可取消";
        invite.TooltipText=invite.Disabled?"驻将已满":$"由{OfficerName(last.Agent)}招揽{name}，确认前可取消";
        foreach(var b in new[]{incite,invite}) b.AddThemeFontSizeOverride("font_size",25);
        (last.Recruit && !invite.Disabled?invite:incite).GrabFocus();
    }
}
