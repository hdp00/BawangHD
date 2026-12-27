using BawangHD;
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    void ReportPaper()
    {
        Box(144,94,1640,902,"030a13a6");
        Box(152,88,1616,888,"ae905b");
        Band(154,90,1612,884,"1a323e","0b1723",true);
        Box(154,90,1612,6,"edce91");
        Band(154,96,1612,215,"294554","1a323e00",true);
        Box(205,808,1510,2,"64593e");
    }

    void DrawBattleReport(CampaignBattle record,int day,bool won,string headline,string reason,AssaultResult loss,
        string pending,DuelPrize? prize,OfficerGrowth? growth)
    {
        ReportPaper();
        string city=City.NameOf(record.City);
        TextAt($"{record.Date}　 /　 {city}之战　 /　 第 {Math.Min(day,30)} 日",205,126,25,gold);
        TextAt(headline,200,163,66,ivory,true);
        TextAt(reason,206,258,28,ivory);
        Box(1482,149,230,68,won?"235955":"753b34");
        TextAt("战 役 结 算",1500,161,34,new("ffe4ac"),true);

        void Army(int x,bool friendly,string name,int troops,int officers)
        {
            string accent=friendly?"81d3ec":"ffab89";
            bool victory=won==friendly;
            Box(x,334,740,435,"091722");
            Band(x,334,740,150,friendly?"204b61":"5b302e",friendly?"173242":"3c2528");
            Box(x,334,740,5,accent);
            int left=Portrait(name,x+28,358,104)?x+153:x+32;
            TextAt(name+"军",left,353,39,ivory,true);
            TextAt((friendly?"我军":"敌军")+"  ·  "+(friendly==record.Defending?"守方":"攻方"),left,419,23,new(accent));
            TextAt("损兵",x+412,361,24,muted);
            TextAt($"{troops:N0}",x+412,402,38,ivory);
            TextAt("损将",x+591,361,24,muted);
            TextAt($"{officers} 人",x+591,402,35,ivory);

            var entries=record.People.Values.Where(o=>o.Friendly==friendly).OrderBy(o=>o.Id).ToArray();
            var rows=new List<(string Title,string Names)>();
            void Add(string title,IEnumerable<Participant> people)
            {
                string line="";
                foreach(var p in people)
                {
                    string officer=OfficerName(p.Id);
                    if(line.Length+officer.Length>17) { rows.Add((title,line)); line=""; title=""; }
                    line+=line.Length==0?officer:"、"+officer;
                }
                if(line.Length>0) rows.Add((title,line));
            }
            if((friendly?record.OurCommander:record.TheirCommander) is byte commander)
                rows.Add(("主将",OfficerName(commander)));
            var dead=entries.Where(p=>p.Event=="战死").ToArray();
            if(dead.Length>0) Add("战死",dead);
            else rows.Add(("战死",officers==0?"无":"暂无可核实名单"));
            foreach(string fate in new[]{"投降","转投"})
                Add(fate,entries.Where(o=>o.Event==fate));
            foreach(var g in entries.Where(o=>o.Destination>=0).GroupBy(o=>o.Destination))
                Add("撤至"+City.NameOf(g.Key),g);
            var remaining=entries.Where(o=>o.Destination<0 && o.Event=="").ToArray();
            if(friendly && pending!="" && remaining.Length>0)
                Add(victory?"待调派":"待撤离",remaining);
            else if(victory && remaining.Length>0)
                Add("驻守"+city,remaining);
            else if(entries.All(p=>p.Destination<0))
                rows.Add(("去向",victory?$"驻守{city}":pending!="" && friendly?"待安排":
                    entries.Length>0 && remaining.Length==0?"无待撤部队":"暂无已确认的撤往城池"));
            int step=Math.Min(59,248/rows.Count);
            int size=Math.Min(27,Math.Max(16,step-5));
            for(int i=0;i<rows.Count;i++)
            {
                int y=509+i*step;
                var row=rows[i];
                TextAt(row.Title,x+31,y,size,row.Title=="战死" && dead.Length>0?new("ffac94"):new(accent));
                TextAt(row.Names,x+210,y,Math.Min(size,500/Math.Max(1,row.Names.Length)),ivory);
            }
        }
        Army(205,true,record.Ours,loss.FriendlyLost,loss.FriendlyOfficersLost);
        Army(975,false,record.Theirs,loss.EnemyLost,loss.EnemyOfficersLost);
        string reward=PrizeText(prize);
        if(growth!=null) reward+=$"{OfficerName(growth.Officer)}　战后成长　武力　{growth.PreviousPower} → {growth.Power}";
        if(reward!="") TextAt(reward,580,823,25,gold,true);
        status=TextAt(pending,580,reward.Length>0 || page==Page.DefenseReport?875:860,24,muted);
    }

    // A commander and the remaining officers can leave for different cities.
    // Append only after dispatch succeeded, so previews and cancelled orders stay out.
    sealed record DispatchLine(string Route,string Names,int Troops);
    DispatchLine[] dispatched=[];

    void RecordDispatch(Regroup group)
    {
        var officers=group.Marked.Select(i=>group.Officers[i]).ToArray();
        string route=group.Target==Regroup.Disperse?"遣散":(group.Stationing?"调往":"撤至")+City.NameOf(group.Target);
        dispatched=[..dispatched,new(route,string.Join("、",officers.Select(OfficerName)),officers.Sum(o=>o.Troops))];
    }

    void ShowDispatchReport(int city,bool stationing,CampaignBattle? record,DispatchLine[] lines)
    {
        OverlayPanel(Overlay.BattleReport,"");
        var earlier=record?.People.Values.Where(o=>o.Friendly && o.Destination>=0)
            .OrderBy(o=>o.Id).Select(o=>new DispatchLine("撤至"+City.NameOf(o.Destination),OfficerName(o.Id),o.Troops)) ?? [];
        var rows=earlier.Concat(lines).GroupBy(l=>l.Route).Select(g=>new DispatchLine(g.Key,
            string.Join("、",g.Select(l=>l.Names)),g.Any(l=>l.Troops<0)?-1:g.Sum(l=>l.Troops))).ToList();
        int step=Math.Min(87,550/rows.Count),height=300+step*rows.Count,top=(1080-height)/2;
        Box(235,top+10,1470,height,"030a13a6");
        Box(240,top,1440,height,"ae905b");
        Band(242,top+2,1436,height-4,"1a323e","0b1723",true);
        Box(242,top+2,1436,5,"edce91");
        TextAt(City.NameOf(city)+"之战　 /　 部队去向",298,top+30,25,gold);
        TextAt(stationing?"调派完成":"撤离完成",294,top+71,51,ivory,true);
        TextAt("随行兵力",1460,top+94,24,muted);
        int y=top+158;
        foreach(var row in rows)
        {
            Box(298,y,1324,step-5,"0a1926");
            Box(298,y,5,step-5,row.Route=="遣散"?"dc8667":"72bfd7");
            int baseline=y+Math.Max(4,(step-44)/2);
            TextAt(row.Route,327,baseline,Math.Min(30,step-13),gold);
            TextAt(row.Names,550,baseline,Math.Min(Math.Min(29,step-13),870/Math.Max(1,row.Names.Length)),ivory);
            if(row.Troops>=0) TextAt($"{row.Troops:N0} 兵",1460,baseline,Math.Min(27,step-13),ivory);
            y+=step;
        }
        status=TextAt("",645,y+52,24,muted);
        ActionAt("确认去向",298,y+29,305,CloseArchive,true,75).GrabFocus();
    }
}
