using BawangHD;
using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = System.IO.File;

public partial class Main
{
    ExpeditionOrder? expedition;
    readonly SortedSet<int> marchRows=new();
    int marchTarget,commander,marchGold,marchRice;
    bool retargetingMarch;
    readonly OfficerSort marchSort=new();
    string MarchPath=>Path.Combine(Path.GetDirectoryName(SlotPath)!,"latest-march.bwh");
    byte[]? cartridge;
    byte[] Rom=>cartridge??=File.ReadAllBytes(Path.Combine(BaseDir,"local/game.nes"));

    void MarchComparison(byte[] ram,City source,City target,int x)
    {
        // ExpeditionOrder.Confirm checks defender slot zero and the total led
        // troops against the battlefield. Reserve troops do not deploy.
        var roster=DomesticOrder.Officers(ram,source.Id);
        var guards=DomesticOrder.Officers(ram,target.Id);
        bool picking=page==Page.March;
        int[] columns=picking?[0,80,151,254,388,464,540]:[0,116,218,366,560,650,740];
        string[] headers=["阵营","将数","兵力","主将","体力","武力","智力"];
        for(int i=0;i<columns.Length;i++) TextAt(headers[i],x+columns[i],picking?158:730,23,muted);
        void Side(string title,int count,int troops,Officer? leader,int y,Color color,string empty="待选")
        {
            string[] values=[title,count.ToString(),troops.ToString("N0"),
                leader==null?empty:OfficerName(leader),
                leader?.Health.ToString()??"—",leader?.Force.ToString()??"—",leader?.Intellect.ToString()??"—"];
            for(int i=0;i<columns.Length;i++)
                TextAt(values[i],x+columns[i],y,26,i is 0 or 2 or 3?color:ivory);
        }
        Side("出征",marchRows.Count,marchRows.Sum(i=>roster[i].Troops),
            commander<0?null:roster[commander],picking?210:777,gold);
        Side(target.Owner<0?"空城":"守军",guards.Length,target.Soldiers,guards.FirstOrDefault(),picking?266:827,
            target.Owner<0?muted:new Color("ffa985"),"无人驻守");
        if(picking)
        {
            var home=roster.Where((_,i)=>!marchRows.Contains(i)).ToArray();
            Side("留守",home.Length,home.Sum(o=>o.Troops),home.FirstOrDefault(),322,
                home.Length==0?new Color("ffab8c"):new Color("95d9c6"),"无人留守");
            Box(x,383,592,1,"51606a");
            var names=marchRows.OrderByDescending(i=>i==commander).Select(i=>OfficerName(roster[i]));
            string party=marchRows.Count==0?"点击左侧名单选择武将":
                string.Join("\n",names.Chunk(5).Select(row=>string.Join("　",row)));
            TextAt("随军",x,414,24,gold);
            CopyAt(party,x+83,414,510,24,ivory);
            Box(x,498,592,2,"a48a58");
            return;
        }
        Box(x,881,820,1,"51606a");
        int dx=104;
        const int portraitY=827;
        foreach(int index in marchRows.OrderByDescending(i=>i==commander))
        {
            string name=OfficerName(roster[index]);
            Portrait(name,dx+2,portraitY,68);
            var tag=TextAt(name,dx-5,portraitY+76,name.Length>3?20:22,index==commander?gold:ivory);
            tag.Size=new(82,33);
            tag.HorizontalAlignment=HorizontalAlignment.Center;
            dx+=83;
        }
    }

    void BeginMarch(int target)
    {
        marchTarget=target;
        if(!retargetingMarch || page!=Page.Target)
        {
            marchGold=marchRice=0;
            marchRows.Clear();
            commander=rosterRow;
            if(rosterRow>=0) marchRows.Add(rosterRow);
        }
        MarchRoster(Math.Max(0,2*commander));
    }

    void RetargetMarch()
    {
        ShowMap(selectedCity,true);
        if(page!=Page.Target) return;
        retargetingMarch=true;
        // A later expedition from this or another city must start fresh.
        status.TreeExiting+=()=>retargetingMarch=false;
        status.Text=$"保留 {marchRows.Count} 将、金 {marchGold:N0}、米 {marchRice:N0}　　选择新目标　·　右键取消出征";
        if(marchTarget>=0 && marchTarget<buttons.Count && !buttons[marchTarget].Disabled)
            buttons[marchTarget].GrabFocus();
    }

    void MarchRoster(int focus=0)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var source=cities[selectedCity];
        var target=cities[marchTarget];
        var roster=DomesticOrder.Officers(ram,selectedCity);
        byte ruler=Opening.RulerId(ram,source.Owner);
        bool fixedLeader=commander>=0 && roster[commander].Id==ruler;
        Reset(Page.March);
        TextAt("出征准备",54,35,49,ivory,true);
        Box(285,40,2,54,"a48a58");
        TextAt(source.Name+"　→　"+target.Name,329,39,41,gold,true);
        CityIcon("scroll-unfurled",825,43,40);
        TextAt($"本月余令　{Calendar.Read(ram).Orders}",882,46,27,ivory);
        TextAt("兵力配置",1288,39,39,ivory,true);
        Box(54,118,1140,2,"a48a58");
        Box(1288,118,592,2,"a48a58");
        TextAt($"已选 {marchRows.Count} / {roster.Length} 将　{marchRows.Sum(i=>roster[i].Troops):N0} 兵",54,134,28,gold);
        string command=fixedLeader?"君主亲征，统领全军。":marchRows.Count<2?"首位入选者担任主将。":"可指定随军武将为主将。";
        TextAt("点击整行切换随军和留守。"+command,573,138,24,muted);
        void Redraw()=>MarchRoster(focus);
        TextAt("武将",67,199,23,muted);
        var original=SortHead(marchSort,"原序",184,190,110,Redraw);
        TextAt("安排",339,199,23,muted);
        var troops=SortHead(marchSort,"带兵",428,190,110,Redraw);
        TextAt("体力",572,199,23,muted);
        var force=SortHead(marchSort,"武力",663,190,99,Redraw);
        var intellect=SortHead(marchSort,"智力",773,190,99,Redraw);
        var loyalty=SortHead(marchSort,"忠诚",883,190,99,Redraw);
        TextAt("主将",1078,199,23,muted);
        Box(54,245,1140,2,"826f4e");

        // Store the two controls for each officer in native slot order. Sorting
        // changes only their vertical positions and the keyboard neighbours.
        var positions=marchSort.Positions(roster,ram);
        var rows=new (Button Pick, Button Lead)[roster.Length];
        int pitch=Math.Min(92,634/roster.Length);
        for(int i=0;i<roster.Length;i++)
        {
            int index=i,place=positions[i],y=256+place*pitch,height=pitch-6;
            var officer=roster[i];
            string name=OfficerName(officer);
            bool chosen=marchRows.Contains(i),leader=i==commander;
            int trust=RewardOrder.Loyalty(ram,officer.Id);
            void Toggle()
            {
                if(marchRows.Add(index))
                {
                    if(commander<0 || officer.Id==ruler) commander=index;
                }
                else
                {
                    marchRows.Remove(index);
                    if(commander==index) commander=marchRows.Count==0?-1:marchRows.Min;
                }
                MarchRoster(2*index);
            }
            var pick=ActionAt(name,54,y,947,Toggle,chosen,height);
            pick.Alignment=HorizontalAlignment.Left;
            pick.AddThemeFontSizeOverride("font_size",27);
            int face=Math.Min(66,height-8);
            Portrait(name,67,y+(height-face)/2,face);
            LeaveIconSpace(pick,96);
            int middle=y+height/2;
            if(officer.Id==ruler) TextAt("君主",263,middle-15,21,gold);
            TextAt(chosen?"随军":"留守",339,middle-17,24,chosen?gold:muted);
            int bar=middle-23;
            StatCell(445,bar,80,officer.Troops,1000,"d8ae62");
            StatCell(561,bar,78,officer.Health,100,"83bb91");
            StatCell(674,bar,78,officer.Force,100,"e08363");
            StatCell(784,bar,78,officer.Intellect,100,"78afd3");
            StatCell(894,bar,78,trust,100,"d19784");
            pick.AccessibilityName=$"{name}，{(leader?"主将":chosen?"随军":"留守")}，带兵{officer.Troops}，体力{officer.Health}，武力{officer.Force}，智力{officer.Intellect}，忠诚{trust}";
            pick.TooltipText=chosen?"改为留守":"加入出征队伍";
            var lead=ActionAt("设为主将",1017,y,177,()=>
            {
                commander=index;
                MarchRoster(2*index);
            },false,height);
            lead.AddThemeFontSizeOverride("font_size",24);
            lead.AccessibilityName="任命"+name+"为主将";
            lead.Visible=chosen && !leader && !fixedLeader;
            lead.Disabled=!lead.Visible;
            if(leader)
            {
                Box(1017,y,177,height,"493b26");
                Box(1017,y,5,height,"d6af60");
                TextAt("主将",1078,middle-20,28,gold,true);
            }
            rows[place]=(pick,lead);
            if(focus/2==i) (focus%2==1 && !lead.Disabled?lead:pick).GrabFocus();
        }
        Box(54,932,1140,2,"8d754e");
        Box(1288,932,592,2,"8d754e");
        var back=ActionAt("重选目标",54,963,234,RetargetMarch,false,76);
        back.Name="ChangeMarchTarget";
        var review=ActionAt(target.Owner<0?"核对进驻":"核对出征",1576,963,304,ReviewMarch,true,76);
        review.Disabled=commander<0;
        MarchComparison(ram,source,target,1288);
        TextAt("随军辎重",1288,523,35,ivory,true);
        TextAt("点数字输入，滚轮微调",1585,533,24,muted);
        var goldStart=MarchCargo(598,"携金","coins",source.Gold,marchGold,n=>marchGold=n);
        var riceStart=MarchCargo(761,"军米","grain",source.Rice,marchRice,n=>marchRice=n);

        for(int i=0;i<rows.Length;i++)
        {
            var (pick,lead)=rows[i];
            var above=i==0?force:rows[i-1].Pick;
            var below=i+1<rows.Length?rows[i+1].Pick:review.Disabled?back:review;
            var cargo=pick.Position.Y<720?goldStart:riceStart;
            pick.FocusNeighborTop=lead.FocusNeighborTop=above.GetPath();
            pick.FocusNeighborBottom=lead.FocusNeighborBottom=below.GetPath();
            pick.FocusNeighborRight=(lead.Disabled?cargo:lead).GetPath();
            lead.FocusNeighborLeft=pick.GetPath();
            lead.FocusNeighborRight=cargo.GetPath();
        }
        foreach(var head in new[]{original,troops,force,intellect,loyalty})
            head.FocusNeighborBottom=rows[0].Pick.GetPath();
        review.FocusNeighborLeft=back.GetPath();
        back.FocusNeighborTop=review.FocusNeighborTop=rows[^1].Pick.GetPath();
        var garrison=roster.Where((_,i)=>!marchRows.Contains(i)).ToArray();
        status.Position=new(326,980);
        status.Size=new(884,64);
        status.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        status.Text=garrison.Length==0?$"全军离开后，{source.Name}将成为空城。点击任一行留将守城。":
            commander<0?"请先选择出征武将。君主亲征时自动担任主将。":
            $"留守主将　{OfficerName(garrison[0])}　　{garrison.Length} 将、{garrison.Sum(o=>o.Troops):N0} 兵";
    }

    Button MarchCargo(int y,string label,string icon,int stock,int current,Action<int> set)
    {
        const int x=1288;
        CityIcon(icon,x,y+2,37);
        TextAt(label,x+50,y,27,ivory);
        HSlider? slider=null;
        var count=AmountField(label,x+119,y-7,116,51,stock,()=>current,n=>slider!.Value=n);
        count.TooltipText=$"点数字输入，城中现有 {stock:N0}";
        var balance=TextAt("",x+431,y,25,muted);
        balance.Size=new(161,40);
        balance.HorizontalAlignment=HorizontalAlignment.Right;
        void Update(int amount)
        {
            current=amount;
            set(amount);
            count.Text=amount.ToString("N0");
            balance.Text=$"城余 {stock-amount:N0}";
        }
        Update(current);
        slider=AmountSlider(label,x+76,y+65,233,stock,current,Update);
        Button Adjust(string text,int offset,int width,Func<double> next)
        {
            var b=ActionAt(text,x+offset,y+55,width,()=>slider.Value=Math.Clamp(next(),0,stock),false,60);
            b.AddThemeFontSizeOverride("font_size",25);
            b.AccessibilityName=label+"　"+text;
            b.Disabled=stock==0;
            return b;
        }
        var first=Adjust("−",0,61,()=>slider.Value-1);
        Adjust("+",324,61,()=>slider.Value+1);
        Adjust("半数",398,90,()=>stock/2);
        Adjust("全部",501,91,()=>stock);
        // Extra mouse shortcuts have no impact on saved +/- and half/all focus.
        foreach(int step in new[]{10,100})
        {
            var add=ActionAt("+"+step,x+(step==10?246:334),y-7,step==10?78:91,
                ()=>slider.Value=Math.Min(stock,slider.Value+step),false,51);
            add.AccessibilityName=label+"增加"+step;
            add.AddThemeFontSizeOverride("font_size",23);
            add.FocusMode=FocusModeEnum.None;
            add.Disabled=stock==0;
            buttons.Remove(add);
        }
        return first;
    }

    void ReviewMarch()
    {
        try { expedition=new ExpeditionOrder(session!,Rom,marchTarget,marchRows.ToArray(),commander,marchGold,marchRice); }
        catch (InvalidOperationException e) { status.Text=e.Message; return; }
        DrawMarch(expedition);
    }

    void BackFromMarchReview()=>MarchRoster(Math.Max(0,2*commander));

    void DrawMarch(ExpeditionOrder order)
    {
        expedition=order;
        Reset(Page.MarchReview);
        TextAt("出 征　 /　 核 对 军 令",103,78,26,gold);
        TextAt(order.Unopposed?"进驻"+order.Target.Name:order.Target.Name+"之战",97,155,65,ivory,true);
        TextAt($"自{order.Source.Name}出发　　主将　{OfficerName(order.Commander)}",104,296,33,ivory);
        Box(104,385,800,2,"97794c");
        TextAt($"出征　{marchRows.Count} 将　　 兵力　{order.Troops:N0}",104,429,31,ivory);
        CityIcon("coins",104,516,41);
        TextAt($"携金　{order.Gold:N0}",163,513,30,ivory);
        CityIcon("grain",464,516,41);
        TextAt($"军米　{order.Rice:N0}",525,513,30,order.Rice==0 && !order.Unopposed?new Color("ffac8e"):ivory);
        TextAt($"命令书　{order.Orders} → {order.Orders-1}",104,603,29,gold);
        if(order.Governor is byte guard)
        {
            TextAt($"{order.Source.Name}留守主将　{OfficerName(guard)}　　留守 {order.GarrisonTroops:N0} 兵",104,707,27,ivory);
        }
        else
        {
            Box(104,685,8,102,"ce6142");
            TextAt($"全军出征后，{order.Source.Name}将成为空城",133,680,32,new("ffb18b"),true);
            TextAt($"城内将留下金 {order.Source.Gold-order.Gold:N0}、米 {order.Source.Rice-order.Rice:N0}。",133,740,26,ivory);
        }
        string sendText=order.Unopposed?(order.AllMarch?"弃城进驻":"进驻空城"):(order.AllMarch?"弃城出征":"确认出征");
        // The review and final command never share a hit area.
        var send=ActionAt(sendText,1576,895,304,()=>ExecuteMarch(order.AllMarch),true,66);
        if(order.AllMarch) StyleAction(send,false,destructive:true);
        var change=ActionAt(order.AllMarch?"留将守城":"返回调整",1288,895,264,BackFromMarchReview,false,66);
        if(order.AllMarch) change.GrabFocus();
        else send.GrabFocus();
        status.Text=order.AllMarch?$"选择「留将守城」返回名单。只有「{sendText}」会正式下令。":"确认前可调整阵容和辎重。";
        if(order.Orders==1) status.Text="本月最后一令。　"+status.Text;
        status.Size=new(856,88);
        status.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        if(!order.Unopposed && order.Rice==0) status.Text="本次未携带军米。　"+status.Text;
        if(order.Unopposed)
        {
            bool loss=order.Target.Gold+order.Gold>order.StoredGold || order.Target.Rice+order.Rice>order.StoredRice;
            TextAt($"入城后　金 {order.StoredGold:N0}　米 {order.StoredRice:N0}",500,603,25,ivory);
            if(loss) status.Text="注意　金米各限 9,999，超出部分将损失。　"+status.Text;
        }
    }

    void ExecuteMarch(bool vacateCity=false)
    {
        if (expedition==null) return;
        try
        {
            var prior=Checkpoint();
            if(expedition.Unopposed)
            {
                var receipt=expedition.Occupy(vacateCity);
                rosterRow=-1;
                Remember(prior);
                ShowMap(receipt.Destination.Id);
                if(page==Page.Map) status.Text=$"已进驻{receipt.Destination.Name}　　守军 {receipt.Destination.Soldiers:N0} 人";
                return;
            }
            expedition.Confirm(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--preview") ? null : MarchPath,vacateCity,datedSave:true);
            rosterRow=-1;
            Remember(prior);
        }
        catch(Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowMap(selectedCity);
            status.Text="出征已撤回　"+e.Message;
            return;
        }
        finally { CancelQuote(); }
        ShowBattle();
    }
}
