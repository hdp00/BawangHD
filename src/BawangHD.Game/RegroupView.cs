using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;

public partial class Main
{
    void RegroupAction(Action<BattleController> action,Regroup? dispatch=null)
    {
        var prior=Checkpoint();
        try { action(Battle); }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException)
        {
            status.Text=e.Message;
            return;
        }
        Remember(prior);
        if(dispatch!=null) RecordDispatch(dispatch);
        if(session!.Context.Scene==PlayScene.Regroup) { ShowRegroup(); return; }
        var record=battleRecord;
        var lines=dispatched;
        battleRecord=null;
        dispatched=[];
        if(session.Context.Scene==PlayScene.Succession) ShowSuccession();
        else ShowMap(session.Context.City);
        if(dispatch!=null) ShowDispatchReport(dispatch.City,dispatch.Stationing,record,lines);
    }

    void BackRegroup()
    {
        if(Regroup.Read(session!).Choosing) OpenMenu();
        else RegroupAction(b=>b.ChangeRegroup(Rom));
    }

    void ShowRegroup()
    {
        var group=Regroup.Read(session!);
        DrawRegroup(group,i=>RegroupAction(b=>b.ChooseRegroup(i)),i=>RegroupAction(b=>b.ToggleRegroup(i)),
            ()=>RegroupAction(b=>b.DispatchRegroup(Rom),group),BackRegroup);
    }

    void DrawRegroup(Regroup group,Action<int> choose,Action<int> toggle,Action dispatch,Action backToRoutes)
    {
        var cities=City.ReadOpening(Rom,session!.Memory(0));
        selectedCity=group.City;
        Reset(Page.Regroup);
        Box(0,0,1920,1080,"0a1722");
        Box(1472,0,448,1080,"112331");
        Box(1472,0,2,1080,"96744a");
        TextAt(cities[group.City].Name+(group.Stationing?"驻军":group.Attacking?"撤围":"失守"),35,21,49,ivory,true);
        string command=group.Stationing ? $"驻将上限 10 人　需调出 {group.Officers.Count-10} 人" :
            group.Attacking ? "出发城　"+cities[group.Home].Name :
            group.NeedsSuccessor ? $"君主{OfficerName((byte)group.RulerId)}战死" :
            group.CommanderLost ? $"君主驻地　{cities[group.Home].Name}" :
            group.CommanderPending ? $"主将{OfficerName((byte)group.CommanderId)}尚未撤离" :
            $"主将已撤至{cities[group.Home].Name}";
        TextAt($"{DateLabel()}　　 {command}",386,41,26,gold);
        TextAt((group.Stationing?"胜军":"待撤")+$"　{group.Officers.Count} 将　{group.Officers.Sum(o=>o.Troops):N0} 兵",1000,40,27,ivory);
        MenuButton(1738,31,128);
        TextAt(group.Stationing?"调派驻将":group.Attacking?"出征军撤离":group.CommanderPending?"守军撤离":"余部撤离",1508,38,27,gold);
        status.MoveToFront();
        status.Position=new(36,981);

        if(group.Choosing)
        {
            int first=Enumerable.Range(0,group.Routes.Count).FirstOrDefault(i=>!group.Routes[i].Full,-1);
            int seats=RetreatDestination.OpenSeats(group.Routes);
            int need=group.Officers.Count-(group.Stationing?10:0);
            // Only show a gold destination after choosing. Directional focus belongs to the buttons.
            WithdrawalMap(cities,group.City,group.Routes,-2,choose);
            TextAt("选择去向",1506,125,47,ivory,true);
            TextAt(group.Stationing?"余下十将以内自动留守":group.CommanderPending?"剩余金米随主将撤离":"可分批撤往不同城池",1508,210,24,muted);
            for(int i=0;i<group.Routes.Count;i++)
            {
                int index=i;
                var route=group.Routes[i];
                string spaces=route.Full ? "已满" : route.Neutral ? "空城" : $"余 {10-route.Officers} 位";
                var button=ActionAt($"{cities[route.City].Name}  {spaces}",1508+(i%2)*192,293+(i/2)*78,
                    174,()=>choose(index),false,64);
                button.AddThemeFontSizeOverride("font_size",22);
                button.Disabled=route.Full;
                if(i==first) button.GrabFocus();
            }
            if(seats<need)
                TextAt($"邻城余 {seats} 位，缺 {need-seats} 位",1508,607,24,new Color("ff9d78"));
            else TextAt($"邻城共可接纳 {seats} 将",1508,607,23,muted);
            Box(1508,655,366,2,"96744a");
            var release=ActionAt("遣散武将",1508,690,366,()=>choose(group.Routes.Count));
            if(first<0) release.GrabFocus();
            TextAt("被遣散的武将将离开我军。",1508,790,23,gold);
            TextAt("君主不可遣散。",1508,835,23,muted);
            status.Text=first<0?"邻城已无空位，请选择要遣散的武将。":
                group.Stationing?"选择邻城，再勾选调出的武将。留守人数降至十人或以下时结束调派。":"点击城楼或右侧目的地，再勾选要撤往该处的武将。";
            return;
        }

        bool disperse=group.Target==Regroup.Disperse;
        string target=disperse?"遣散武将":(group.Stationing?"调往":"撤往")+cities[group.Target].Name;
        WithdrawalMap(cities,group.City,group.Routes,0,null);
        int rows=(group.Officers.Count+1)/2;
        int step=rows<=8 ? 85 : 70;
        Box(58,165,860,116+rows*step,"0a1a29f5");
        TextAt("选择武将",92,191,38,ivory,true);
        TextAt("已选武将再次点击可取消",575,208,22,muted);
        var choices=new Button[group.Officers.Count];
        for(int i=0;i<group.Officers.Count;i++)
        {
            int index=i, x=92+i%2*406, y=277+i/2*step;
            var officer=group.Officers[i];
            bool marked=group.Marked.Contains(i);
            string flag=marked ? "已选" : officer.Id==group.RulerId ? "君主" : "待选";
            var button=ActionAt($"{flag}　{OfficerName(officer)}　{officer.Troops:N0} 兵",x,y,384,
                ()=>toggle(index),marked,68);
            button.AddThemeFontSizeOverride("font_size",24);
            button.Disabled=!group.CanToggle(i);
            choices[i]=button;
            if(Portrait(OfficerName(officer),x+10,y+9,50)) LeaveIconSpace(button,60);
        }
        TextAt(target,1506,125,47,ivory,true);
        int n=group.Marked.Count, troops=group.Marked.Sum(i=>group.Officers[i].Troops);
        TextAt($"已选　{n} 将　{troops:N0} 兵",1508,233,27,gold);
        if(disperse)
        {
            TextAt("所选武将将离开我军，",1508,326,25,ivory);
            TextAt("不会进驻我方城池。",1508,374,25,ivory);
        }
        else
        {
            int current=10-group.Capacity;
            TextAt($"撤入后驻将　{current+n} / 10",1508,326,25,ivory);
            for(int i=0;i<10;i++)
                Box(1508+i*36,397,30,14,i<current?"71abc0":i<current+n?"ffdb86":"07121f");
            if(group.Routes[0].Neutral) TextAt("进驻后此城归我军。",1508,458,23,gold);
        }
        int left=group.Officers.Count-n;
        var neighbors=RetreatDestination.Neighbors(Rom,cities,group.City,session.Context.Ruler);
        int available=RetreatDestination.OpenSeats(neighbors,disperse?0:n);
        bool stranded=!group.Stationing && available<left;
        TextAt(group.Stationing ? left>10 ? $"仍需调出 {left-10} 将。" : $"确认后留下 {left} 将守城。" :
            stranded?$"空位不足，{left-available} 将无法安置。":
            left>0?$"其余 {left} 将可另选去向。":group.NeedsSuccessor?"撤离后推举新君。":"本批撤离后继续回合。",
            1508,605,23,stranded?new Color("ff9d78"):muted);
        var confirm=ActionAt(disperse?$"确认遣散 {n} 将":"确认"+target,1508,716,366,
            dispatch,true,76);
        confirm.Disabled=n==0;
        var back=ActionAt("重选去向",1508,820,366,backToRoutes);
        var next=confirm.Disabled ? back : confirm;
        var focused=choices[group.Cursor].Disabled ? choices.FirstOrDefault(b=>!b.Disabled) : choices[group.Cursor];
        for(int i=0;i<choices.Length;i++)
        {
            if(i+2>=choices.Length || choices[i+2].Disabled)
                choices[i].FocusNeighborBottom=choices[i].GetPathTo(next);
        }
        if(focused!=null)
        {
            next.FocusNeighborTop=next.GetPathTo(focused);
            next.FocusNeighborLeft=next.GetPathTo(focused);
            focused.GrabFocus();
        }
        else back.GrabFocus();
        status.Text="勾选武将后确认本批。右键、Esc 或手柄 B 清空勾选并重选去向。";
    }
}
