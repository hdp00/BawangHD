using BawangHD;
using System;
using Godot;

public partial class Main
{
    RecordOrder? recordOrder;
    RecordOrder? queuedHandoff;
    int reportCity;

    void ReviewMonth()
    {
        try { DrawMonth(new RecordOrder(session!,Rom)); }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawMonth(RecordOrder order)
    {
        recordOrder=order;
        Reset(Page.Record);
        var ram=session!.Memory(0);
        CityDesk(order.Source,ram,"月末核对",order.Orders);
        TextAt($"结束本月将用完 {order.Orders} 枚命令书",950,174,45,ivory,true);
        TextAt("各军将依次行动，命令书不带入下月。",953,269,29,gold);
        TextAt(order.Orders>1?"也可只记录一次，用掉一令后继续指挥。":"这是本月最后一枚命令书。",
            953,335,26,muted);
        Box(950,421,914,2,"997e50");
        TextAt(order.Source.Name+"收成预估",950,455,33,ivory,true);
        DrawIncome(order.Source,ram,954,530);
        // Keep the commit button close to, but outside, the map button's hit area.
        ActionAt("结束本月",1498,857,348,()=>ExecuteRecord(true),true,80).GrabFocus();
        if(order.Orders>1) ActionAt("记录一次",1220,857,240,()=>ExecuteRecord(false),false,80);
        ActionAt("返回地图",950,857,235,CancelMonth,false,80);
        TextAt("记录不花费金米。",950,974,24,muted);
        status.Text="返回地图可继续下达指令。";
    }

    void DrawIncome(City city,byte[] ram,int x,int y=738)
    {
        int month=Calendar.Read(ram).Month;
        var income=SeasonalIncome.Forecast(Rom,city,ram[0xf02]);
        void Resource(int left,int due,string title,CollectionEstimate estimate,string color)
        {
            int months=(due-month+11)%12+1;
            TextAt(title,left,y,32,ivory,true);
            TextAt(months==1?"下月":"还有 "+months+" 个月",left+180,y+8,22,months==1?gold:muted);
            TextAt($"预计入库　{estimate.Added:+#,0;-#,0;0}",left,y+58,26,gold);
            TextAt($"{estimate.Stock:N0}　→　{estimate.After:N0}",left,y+107,26,ivory);
            Meter(left,y+160,352,estimate.After,9999,color);
            Meter(left,y+160,352,Math.Min(estimate.Stock,estimate.After),9999,"a2afb4");
            if(estimate.Excess>0) TextAt($"超出容量　{estimate.Excess:N0}",left,y+178,22,new("f4a178"));
        }
        Resource(x,4,"四月收金",income.Gold,"e8b564");
        Resource(x+422,10,"十月收米",income.Rice,"64bd99");
        TextAt("按本城当前情况估算，金、米各可存 9,999。",x,y+244,22,muted);
    }

    void DrawTurnRecap(TurnRecap recap,byte[] ram,int x)
    {
        if(recap.Election is {} elected)
        {
            string name=OfficerName(elected.Candidate);
            int left=Portrait(name,x,752,173)?x+203:x;
            TextAt(name+"继位",left,756,42,ivory,true);
            TextAt("新君驻地　"+City.NameOf(elected.Seat),left,843,29,gold);
            return;
        }
        if(recap.Incident is {} incident)
        {
            string topic=incident.Mission is {} mission ? (mission.Offer?"使者来访":"武将离队") :
                incident.Intrigue!=null?"遭遇离间":incident.EventId switch
                {
                    8=>"旱灾",9=>"水灾",10=>"新将到任",11=>"武将去世",12=>"武将离队",_=>"民变"
                };
            TextAt(City.NameOf(recap.City)+"　·　"+topic,x,769,38,ivory,true);
            TextAt("急报已处理",x,858,29,gold);
            return;
        }
        var rulers=Opening.Roster(ram);
        var report=recap.Report;
        string result=report!=null ? (report.Held?"守城成功":"守城失利") :
            recap.Dispatch!=null?"调派结束":"战斗结束";
        TextAt($"{City.NameOf(recap.City)}之战　/　第 {recap.Day} 日　/　{result}",x,722,31,gold,true);
        void Army(int left,int owner,bool attacking,int? lost,int? fallen)
        {
            bool friendly=owner==session!.Context.Ruler;
            var name=rulers[owner].Name;
            Box(left,796,402,174,friendly?"173d53":"542729");
            Box(left,796,5,174,friendly?"72c3db":"ed9876");
            int text=Portrait(name,left+21,820,94)?left+137:left+23;
            TextAt(attacking?"攻方":"守方",text,814,22,muted);
            TextAt(name+"军",text,853,32,ivory,true);
            TextAt(lost!=null?$"损兵 {lost:N0}　　损将 {fallen}":friendly?"我军":"敌军",left+23,922,25,gold);
        }
        Army(x,recap.Defender,false,report?.FriendlyLoss,report?.FriendlyOfficersLost);
        Army(x+422,recap.Attacker,true,report?.EnemyLoss,report?.EnemyOfficersLost);
    }

    void CancelMonth()
    {
        CancelQuote();
        ShowMap(selectedCity);
    }

    void ShowCityReport()
    {
        var report=CityReport.Read(session!);
        selectedCity=session!.Context.City;
        var city=City.ReadOpening(Rom,session.Memory(0))[report.CityId];
        if(report.Personnel is { } officer)
        {
            DrawPersonnel(city,officer,report.EventId,AdvanceCityReport);
            return;
        }
        if(report.Mission is { } mission)
        {
            DrawMission(city,mission,AnswerMission);
            return;
        }
        reportCity=city.Id;
        Reset(Page.CityReport);
        SignalEvent(Phrase.Alarm);
        TextAt("城 池 急 报　 /　 "+DateLabel(),104,110,28,gold);
        if (report.Intrigue is { } plot)
        {
            string name=OfficerName(plot.Officer);
            TextAt(city.Name+"遭离间",96,183,70,ivory,true);
            TextAt($"{OfficerName(plot.Instigator)}施计，{name}的忠诚下降。",104,316,36,ivory,true);
            Box(100,406,790,2,"97794c");
            int left=Portrait(name,104,470,154)?302:104;
            TextAt(name,left,476,40,ivory,true);
            TextAt($"当前忠诚　{plot.Loyalty}",left,561,31,gold);
            ActionAt("继续回合",100,757,310,AdvanceCityReport,true,80).GrabFocus();
            status.Text="查阅报告不消耗命令书。";
            return;
        }
        string incident=report.EventId switch { 8=>"旱灾",9=>"水灾",_=>"民变" };
        TextAt(city.Name+incident,96,183,70,ivory,true);
        var (heading,detail)=report.EventId switch
        {
            8=>("旱情",$"人口　{city.Population:N0} 人　　土地　{city.Land}"),
            9=>("水情",$"人口　{city.Population:N0} 人　　产业　{city.Industry}　　米　{city.Rice:N0}"),
            _=>report.Kind switch
            {
                1=>("人口减少",$"现有人口　{city.Population:N0} 人"),
                2=>("金米损失",$"现有金　{city.Gold:N0}　　　米　{city.Rice:N0}"),
                _=>("农商受损",$"现有土地　{city.Land}　　　产业　{city.Industry}")
            }
        };
        bool disaster=report.EventId!=15;
        var caption=report.EventId switch
        {
            8=>$"防灾　{city.DisasterDefense}　　　驻将所率兵力　{city.Soldiers:N0} 人",
            9=>$"防灾　{city.DisasterDefense}",
            _=>$"统治度　{city.Control}　　　驻军　{city.TotalTroops:N0} 人"
        };
        byte governor=report.Governor??session.Memory(0)[city.Id*32+17];
        TextAt(governor<237?$"太守　{OfficerName(governor)}":heading,104,316,38,ivory,true);
        Box(100,406,790,2,"97794c");
        TextAt(!disaster ? heading+"　·　"+detail : detail,104,464,30,ivory);
        TextAt(caption,104,550,27,gold);
        string summary=report.ProtectionSpent>0?
            $"抵御了此次灾害，消耗 {report.ProtectionSpent} 点防灾。防灾 99 → {city.DisasterDefense}。":"以上为事发后的城池现状。";
        TextAt(summary,104,628,25,muted);
        ActionAt("继续回合",100,757,310,AdvanceCityReport,true,80).GrabFocus();
        status.Text="查阅报告不消耗命令书。";
    }

    void DrawPersonnel(City city,Officer officer,int eventId,Action proceed)
    {
        reportCity=city.Id;
        Reset(Page.CityReport);
        string name=OfficerName(officer.Id);
        string title=eventId switch {10=>"新将来投",11=>"武将去世",_=>"武将离队"};
        TextAt($"人 事 急 报　 /　 {DateLabel()}",104,110,28,gold);
        TextAt(title,96,183,70,ivory,true);
        bool portrait=Portrait(name,104,321,172);
        int left=portrait?312:104;
        TextAt(name,left,326,49,ivory,true);
        TextAt(eventId switch
        {
            10=>$"已加入我军，驻守{city.Name}。",
            11=>$"在{city.Name}去世。",
            _=>$"新君继位后，离开了{city.Name}。"
        },left,412,31,gold);
        Box(100,521,790,2,"97794c");
        if(eventId==10)
        {
            int[] values=[officer.Force,officer.Intellect,officer.Virtue,officer.Health];
            string[] stats=["武力","智力","德行","体力"];
            for(int i=0;i<4;i++)
            {
                int x=104+i*201;
                TextAt($"{stats[i]}  {values[i]}",x,563,27,ivory);
                Box(x,630,163,10,"304654");
                Box(x,630,Math.Clamp(values[i],0,100)*163/100,10,"cfac6a");
            }
        }
        else TextAt(city.Owner<0?"本城已无驻将，成为空城。":$"{city.Name}　驻将 {city.Officers} / 10　　 驻军 {city.Soldiers:N0} 兵",104,574,30,ivory);
        ActionAt("继续回合",100,757,310,proceed,true,80).GrabFocus();
        status.Text="查阅报告不消耗命令书。";
    }

    void DrawMission(City city,ForeignMission mission,Action<bool?> answer)
    {
        reportCity=city.Id;
        Reset(Page.CityReport);
        string ruler=OfficerName(mission.Lord),officer=OfficerName(mission.Officer);
        TextAt("外 交 急 报　 /　 "+DateLabel(),104,110,28,gold);
        TextAt(mission.Offer?"使者来访":"武将离队",96,183,70,ivory,true);
        int left=Portrait(officer,102,339,168)?309:102;
        TextAt(mission.Offer?ruler+"军使者":city.Name+"驻将",left,344,28,muted);
        TextAt(officer,left,403,50,ivory,true);
        Box(100,546,790,2,"97794c");
        if(mission.Offer)
        {
            string resource=mission.Rice?"米":"金";
            int balance=mission.Rice?city.Rice:city.Gold;
            int received=(balance+mission.Gift)&0xffff; // 0A:B811/B824, two-byte addition
            TextAt($"{ruler}愿赠{resource} {mission.Gift}，结盟十个月。",104,573,35,gold,true);
            TextAt($"{city.Name}　{resource} {balance:N0}  →  {received:N0}",104,644,31,ivory,true);
            TextAt(TreatyEnd(AllianceOrder.IncomingMonths)+"，到期前双方不能互相出征。",104,711,25,muted);
            ActionAt("接受盟约",100,793,355,()=>answer(true),true,80);
            ActionAt("拒绝盟约",496,793,355,()=>answer(false),false,80).GrabFocus();
            status.Text="请选择答复。右键或返回键可打开游戏菜单。";
        }
        else
        {
            TextAt($"{officer}已离开{city.Name}，投奔{ruler}。",104,591,35,ivory,true);
            TextAt(city.Owner<0?"城内已无驻将，成为空城。":$"本城尚有 {city.Officers} 名驻将。",104,668,26,gold);
            ActionAt("继续回合",100,793,355,()=>answer(null),true,80).GrabFocus();
            status.Text="查阅报告不消耗命令书。";
        }
    }

    void AdvanceCityReport()=>AnswerMission(null);

    void AnswerMission(bool? accept)
    {
        var prior=Checkpoint();
        try { CityReport.Acknowledge(session!,accept); }
        catch(InvalidOperationException e) { status.Text=e.Message; return; }
        Remember(prior);
        var cities=City.ReadOpening(Rom,session!.Memory(0));
        ShowMap(cities[selectedCity].Owner==session.Context.Ruler?selectedCity:null);
    }

    void ExecuteRecord(bool all)
    {
        if (recordOrder==null) return;
        if(all)
        {
            recordOrder.BeginMonth();
            Remember(recordOrder.Confirmation);
            DrawMonthAdvance(recordOrder,false);
            return;
        }
        try
        {
            var prior=Checkpoint();
            var date=recordOrder.Confirm(false);
            Remember(prior);
            FinishMonth(recordOrder,date);
        }
        catch(InvalidOperationException e)
        {
            ShowMap(selectedCity);
            status.Text=e.Message;
        }
        finally { CancelQuote(); }
    }

    bool monthPaused,monthFast;
    double monthClock;
    Label monthStatus=null!,monthCount=null!;
    Label[] monthNews=[];
    Label monthGuidance=null!,monthHint=null!;
    Node2D monthRoute=null!;
    WarBulletin? latestBattle;
    int renderedNotices;
    ColorRect monthBar=null!;
    Button pauseMonth=null!,speedMonth=null!;

    void DrawMonthAdvance(RecordOrder order,bool paused)
    {
        recordOrder=order;
        monthPaused=paused;
        monthFast=false;
        monthClock=0;
        Reset(Page.MonthAdvance);
        string stage=order.PriorScene switch
        {
            PlayScene.CityReport=>"急报后交接",
            PlayScene.Succession=>"继任后交接",
            PlayScene.DefenseReport or PlayScene.Battle or PlayScene.Regroup=>"战后交接",
            _=>"月 末"
        };
        TextAt($"{stage}　 /　 公元 {order.Start.Year} 年 {order.Start.Month} 月",102,110,28,gold);
        monthStatus=TextAt("",96,182,64,ivory,true);
        TextAt(order.AfterEvent?"等待下一次指挥":order.AfterCommand?"本月命令书已用完":"命令书",104,380,29,ivory,true);
        monthCount=TextAt("",653,373,32,gold);
        Box(104,452,790,12,"354c56");
        monthBar=new ColorRect {Position=new(104,452),Color=gold,MouseFilter=MouseFilterEnum.Ignore};
        panel.AddChild(monthBar);
        monthGuidance=TextAt(order.AfterEvent?"右侧为交接前的地图。可暂停、加速或回溯。":
            order.AfterCommand?"右侧保留最后一道命令发出前的地图。":"各军行动期间，右侧保留月末开始时的地图。",104,543,27,ivory);
        monthHint=TextAt("收到急报或敌军来袭时，将停下等候军令。",104,607,26,muted);
        monthNews=new Label[6];
        for(int i=0;i<monthNews.Length;i++)
            monthNews[i]=TextAt("",104+i%2*398,517+i/2*61,25,ivory);
        renderedNotices=-1;
        latestBattle=null;
        monthRoute=new Node2D();
        panel.AddChild(monthRoute);
        var places=City.ReadOpening(Rom,order.InitialRam);
        monthRoute.Draw+=()=>
        {
            if(latestBattle is not {} battle) return;
            var from=Pin(places[battle.Source],1054,230,824);
            var to=Pin(places[battle.City],1054,230,824);
            var color=new Color(battle.Captured?"ff875e":"fae298");
            monthRoute.DrawLine(from,to,new Color("301d17"),8,true);
            monthRoute.DrawDashedLine(from,to,color,4,10);
            monthRoute.DrawArc(to,21,0,Mathf.Tau,40,new Color("301d17"),9,true);
            monthRoute.DrawArc(to,21,0,Mathf.Tau,40,color,5,true);
        };
        pauseMonth=ActionAt("",104,765,244,()=>{monthPaused=!monthPaused;UpdateMonth();},true,80);
        speedMonth=ActionAt("",376,765,244,()=>{monthFast=!monthFast;UpdateMonth();},false,80);
        ActionAt(order.AfterEvent?"回溯至交接前":order.AfterCommand?"撤回最后一令":"回溯至月末",648,765,244,Rewind,false,80);
        pauseMonth.GrabFocus();
        UpdateMonth();
        status.Text="打开游戏菜单也会暂停。";
    }

    static string RealmHeadline(MonthNotice notice)=>notice switch
    {
        WarBulletin war=>$"{OfficerName(war.Victor)}军　{(war.Captured?"攻下":"守住")}{City.NameOf(war.City)}",
        RealmNotice {Successor:byte id} change=>$"{OfficerName(change.Former)}军　{OfficerName(id)}继位",
        RealmNotice fallen=>$"{OfficerName(fallen.Former)}军覆灭",
        _=>throw new InvalidOperationException("未识别的月末军情。")
    };

    void ShowMonthNews(System.Collections.Generic.IReadOnlyList<MonthNotice> notices)
    {
        renderedNotices=notices.Count;
        monthGuidance.Visible=monthHint.Visible=notices.Count==0;
        latestBattle=null;
        int first=Math.Max(0,notices.Count-monthNews.Length);
        for(int i=0;i<monthNews.Length;i++)
        {
            var line=monthNews[i];
            line.Visible=first+i<notices.Count;
            if(!line.Visible) continue;
            var notice=notices[first+i];
            if(notice is WarBulletin battle) latestBattle=battle;
            line.Text=RealmHeadline(notice);
            line.AddThemeColorOverride("font_color",notice switch
            {
                WarBulletin {Captured:true}=>new Color("ffab87"),
                RealmNotice {Successor:null}=>ivory,
                _=>gold
            });
        }
        monthRoute.QueueRedraw();
    }

    void UpdateMonth()
    {
        var order=recordOrder!;
        int spent=order.CompletedOrders;
        monthStatus.Text=monthPaused?(order.AfterEvent?"交接已暂停":"月末已暂停"):
            spent<order.Orders?"正在交接军令":"各军行动中";
        monthCount.Text=order.AfterEvent?(monthFast?"加速":"常速"):order.AfterCommand?"已交接":$"已用 {spent} / {order.Orders} 枚";
        if(order.AfterEvent)
        {
            // The number of AI actions is unknown. Indicate activity, not a percentage.
            monthBar.Size=new(144,12);
            monthBar.Position=new(104+646*Math.Abs(session!.Frame%1440-720)/720f,452);
        }
        else monthBar.Size=new(790f*spent/order.Orders,12);
        if(renderedNotices!=order.Notices.Count) ShowMonthNews(order.Notices);
        pauseMonth.Text=monthPaused?"继续":"暂停";
        speedMonth.Text=monthFast?"恢复常速":"加速";
    }

    public override void _Process(double delta)
    {
        if(page==Page.Battle && archive==null)
        {
            if(movingFlags.Count>0) AnimateFlags(delta);
            else signal?.Advance(delta);
        }
        if(page==Page.Round && !roundPaused && archive==null)
        {
            Safe(()=>
            {
                if(activeRound!.EndingDay) TickDay(delta);
                else TickSkirmish(delta);
            });
            return;
        }
        if(page!=Page.MonthAdvance || monthPaused || archive!=null) return;
        int budget=TurnBudget(ref monthClock,delta,monthFast?5760:1440);
        if(budget>0) Safe(()=>AdvanceMonth(budget));
    }

    void AdvanceMonth(int budget)
    {
        var order=recordOrder!;
        try
        {
            if(order.StepMonth(budget))
            {
                recordOrder=null;
                FinishMonth(order,Calendar.Read(session!.Memory(0)));
            }
            else UpdateMonth();
        }
        catch(Exception e) when(e is InvalidOperationException or System.IO.InvalidDataException)
        {
            if(history.Count>0) history.RemoveAt(history.Count-1);
            order.Dispose();
            recordOrder=null;
            Resume(new(null,null));
            status.Text=e.Message;
        }
    }

    void FinishMonth(RecordOrder order,Calendar date)
    {
        var start=order.Start;
        var city=order.Source;
        if(order.AfterEvent && session!.Context.Scene==PlayScene.Map)
        {
            var ram=session.Memory(0);
            var cities=City.ReadOpening(Rom,ram);
            if(cities[selectedCity].Owner!=session.Context.Ruler)
                selectedCity=Home(cities,ram,session.Context.Ruler);
        }
        ShowMap(selectedCity);
        if (page is Page.CityReport or Page.Battle or Page.Succession or Page.Unified) return;
        var now=City.ReadOpening(Rom,session!.Memory(0))[selectedCity];
        if(order.AfterEvent)
        {
            status.Text=$"轮到我军　　{now.Name}　　金 {now.Gold:N0}　　米 {now.Rice:N0}　　命令书 {date.Orders} 枚";
            if(order.Notices.Count>0) status.Text+="\n"+RealmHeadline(order.Notices[^1]);
            return;
        }
        string heading=date.Year!=start.Year ? "新岁" : date.Month!=start.Month ? "月报" : "已记录";
        status.Text=$"{heading}　{city.Name}　　金 {city.Gold} → {now.Gold}　　米 {city.Rice} → {now.Rice}　　命令书 {date.Orders} 枚";
        if(order.Notices.Count>0)
            status.Text+=$"\n{RealmHeadline(order.Notices[^1])}"+(order.Notices.Count>1?$"　等 {order.Notices.Count} 条军情":"");
    }
}
