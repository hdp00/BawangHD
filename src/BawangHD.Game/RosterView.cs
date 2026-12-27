using BawangHD;
using Godot;
using System.Linq;

public partial class Main
{
    // Row in the original city order. A march can later deselect this officer.
    int rosterRow=-1;
    readonly OfficerSort rosterSort=new();

    void ShowRoster(int selected=0,int command=-1)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var city=cities[selectedCity];
        var officers=DomesticOrder.Officers(ram,selectedCity);
        if(officers.Length==0 || city.Owner!=opening!.CampaignRuler)
        {
            ShowMap(selectedCity);
            return;
        }
        byte ruler=Opening.RulerId(ram,city.Owner);
        string Role(Officer o)=>o.Id==ruler?"君主":o.Id==ram[32*city.Id+17]?"太守":"驻将";
        Reset(Page.Roster);
        const int left=68,width=1008,right=1144;
        Landscape(0,385,1110);
        Box(0,382,1110,634,"091826ed");
        Box(1110,0,810,1080,"101f2d");
        Box(1110,0,2,1080,"97794c");
        MenuButton(1694,40,150);
        status.MoveToFront();
        TextAt(city.Name+"驻将",left,41,56,ivory,true);
        TextAt($"{officers.Length} 将　　带兵 {city.Soldiers:N0}　　后备 {city.Reserve:N0}",470,67,26,gold);
        TextAt(DateLabel(),right,56,26,gold);
        TextAt("武将",left+15,140,23,muted);
        void Redraw()=>ShowRoster(rosterRow);
        var resetSort=SortHead(rosterSort,"原序",left+88,130,100,Redraw);
        TextAt("身份",left+248,145,23,muted);
        string[] columns=["体力","武力","智力","德行","忠诚","带兵"];
        string[] colors=["68bda6","e08363","78afd3","c8ad76","d19784","e1bb6f"];
        Button? byForce=null;
        for(int j=0;j<columns.Length;j++)
        {
            int x=left+343+j*110;
            if(j is 0 or 3) TextAt(columns[j],x,140,23,muted);
            else
            {
                var head=SortHead(rosterSort,columns[j],x-10,130,96,Redraw);
                byForce??=head;
            }
        }
        Box(left,186,width,2,"a58251");

        var order=rosterSort.Rows(officers,ram);
        var positions=rosterSort.Positions(officers,ram);
        var rows=new Button[officers.Length];
        var actions=new Button[8];
        var markers=new ColorRect[officers.Length];
        for(int i=0;i<officers.Length;i++)
        {
            int row=i,y=198+74*positions[i];
            var officer=officers[i];
            string name=OfficerName(officer);
            var b=rows[i]=ActionAt("",left,y,width,()=>
            {
                rows[row].GrabFocus();
                actions.First(a=>!a.Disabled).GrabFocus();
            },false,68);
            int loyalty=RewardOrder.Loyalty(ram,officer.Id);
            b.AccessibilityName=$"{name}，{Role(officer)}，体力{officer.Health}，武力{officer.Force}，智力{officer.Intellect}，德行{officer.Virtue}，忠诚{loyalty}，带兵{officer.Troops}";
            markers[i]=new ColorRect {Position=new(left+4,y+4),Size=new(7,60),
                Color=gold,MouseFilter=MouseFilterEnum.Ignore,Visible=false};
            panel.AddChild(markers[i]);
            if(!Portrait(name,left+21,y+9,50))
            {
                Box(left+21,y+9,50,50,"793529");
                TextAt(name[..1],left+30,y+12,31,ivory,true);
            }
            TextAt(name,left+85,y+12,31,ivory,true);
            TextAt(Role(officer),left+248,y+17,23,Role(officer)=="驻将"?muted:gold);
            int[] values=[officer.Health,officer.Force,officer.Intellect,officer.Virtue,loyalty,officer.Troops];
            for(int j=0;j<values.Length;j++)
            {
                int x=left+343+j*110;
                TextAt(values[j].ToString("N0"),x,y+5,25,ivory);
                Meter(x,y+47,82,values[j],j==5?1000:100,colors[j]);
            }
        }

        Landscape(right,140,740);
        Box(right,142,740,412,"0b1827aa");
        Box(right,388,740,166,"0b1827e5");
        var face=PortraitFrame(right+38,184,170);
        var seal=TextAt("",right+38,184,54,new Color("832b1b"),true);
        seal.Size=new(170,170);
        seal.HorizontalAlignment=HorizontalAlignment.Center;
        seal.VerticalAlignment=VerticalAlignment.Center;
        seal.AddThemeColorOverride("font_shadow_color",Colors.Transparent);
        var role=TextAt("",right+251,185,27,gold);
        var person=TextAt("",right+245,228,64,ivory,true);
        var troops=TextAt("",right+251,318,25,ivory);
        var stats=new Label[4];
        for(int j=0;j<4;j++)
        {
            int x=right+53+j*176;
            TextAt(columns[j],x,414,23,muted);
            stats[j]=TextAt("",x,457,41,ivory,true);
            if(j!=0) Box(x-44,424,1,77,"7e714f");
        }
        var equipment=TextAt("",right+52,511,22,muted);

        TextAt("下达指令",right,590,36,ivory,true);
        var date=Calendar.Read(ram);
        string resources=date.Active==city.Owner?$"金 {city.Gold:N0}　　命令书 {date.Orders}":$"金 {city.Gold:N0}　　米 {city.Rice:N0}";
        TextAt(resources,right+402,601,25,gold);
        var estimates=new Label[projects.Length];
        for(int i=0;i<projects.Length;i++)
        {
            int index=i;
            actions[i]=ActionAt(projects[i],right+i%2*380,665+i/2*94,360,()=>
            {
                investment=(Investment)index;
                firstOfficer=rosterRow/5*5;
                Quote(rosterRow);
            },false,76);
            var action=actions[i];
            action.Alignment=HorizontalAlignment.Left;
            LeaveIconSpace(action,18);
            var cost=estimates[i]=TextAt("",(int)action.Position.X+196,(int)action.Position.Y+19,23,gold);
            cost.HorizontalAlignment=HorizontalAlignment.Right;
            cost.Size=new(143,38);
        }
        var march=actions[5]=ActionAt("出征",right+380,853,360,()=>ShowMap(selectedCity,true),false,76);
        march.Disabled=!cities.Any(c=>MarchTarget(c,city,ram));
        CommandIcon(march,"crossed-swords");
        if(march.Disabled)
        {
            march.TooltipText="没有相邻空城或可攻打的敌城";
        }
        else if(officers.Length==1) march.TooltipText="唯一的驻将出征后，本城将成为空城";
        var back=ActionAt("返回地图",left,960,244,()=>ShowMap(selectedCity,focusRoster:true));
        // Append after Back so old BWH5 command focus indices stay intact.
        var award=actions[6]=ActionAt("赏赐",right,946,360,()=>BeginAward(city),false,76);
        CommandIcon(award,"pay-money");
        var appoint=actions[7]=ActionAt("任命太守",right+380,946,360,ReviewGovernor,false,76);
        appoint.Disabled=!GovernorOrder.Available(ram,city);
        appoint.TooltipText=appoint.Disabled?"君主所在城由君主管理":"交换太守与所选驻将的次序，不消耗命令书";
        status.Position=new(350,980);
        status.Text="点列名排序，再点反向。选择武将后可下令。";

        void Select(int row)
        {
            rosterRow=row;
            var o=officers[row];
            for(int i=0;i<projects.Length;i++)
            {
                var quote=InvestmentQuote.Read(Rom,city,(Investment)i,o.Intellect);
                var button=actions[i];
                button.Disabled=!quote.Available(city.Gold);
                button.FocusMode=button.Disabled?FocusModeEnum.None:FocusModeEnum.All;
                button.Text=projects[i]+(quote.Full?" · 已满":button.Disabled?" · 金不足":"");
                estimates[i].Text=button.Disabled?"":quote.Maximum==0?"免费":$"{quote.Minimum}–{quote.Maximum} 金";
                button.TooltipText=quote.Full?"本城已达上限":quote.Maximum==0?"搜索无需用金":
                    $"预计用金 {quote.Minimum}–{quote.Maximum}，选择后查看实际费用";
            }
            rows[row].FocusNeighborRight=actions.First(a=>!a.Disabled).GetPath();
            string name=OfficerName(o);
            face.Texture=PortraitTexture(name);
            face.Visible=face.Texture!=null;
            seal.Visible=!face.Visible;
            seal.Text=string.Join("\n",name.ToCharArray());
            seal.AddThemeFontSizeOverride("font_size",name.Length==2?54:36);
            person.Text=name;
            var info=ScoutOrder.Attributes(ram,o);
            role.Text=$"{city.Name}　·　{Role(o)}　 等级 {info.Level}　 兵种 {ScoutOrder.TroopType(ram,o)}";
            byte gear=Equipment.Worn(ram,o);
            equipment.Text=$"武器　{Equipment.Weapon(gear).Name}　　 防具　{Equipment.Protection(gear).Name}　　 经验　{info.Experience}";
            troops.Text=$"带兵　{o.Troops:N0} 人";
            int loyalty=RewardOrder.Loyalty(ram,o.Id);
            award.Disabled=!RewardOrder.CanAward(city,loyalty);
            award.MouseFilter=award.Disabled?Control.MouseFilterEnum.Ignore:Control.MouseFilterEnum.Stop;
            award.GetChild<TextureRect>(0).Modulate=award.Disabled?new Color("ffffff66"):Colors.White;
            award.TooltipText=loyalty>=90?$"忠诚 {loyalty}　无需赏赐":award.Disabled?"金或宝物不足":$"忠诚 {loyalty}　可以受赏";
            troops.Text+=$"　　 忠诚 {loyalty}";
            if(!appoint.Disabled)
            {
                actions[5].FocusNeighborBottom=appoint.GetPath();
                actions[3].FocusNeighborBottom=(march.Disabled?appoint:march).GetPath();
                appoint.FocusNeighborTop=(march.Disabled?actions[3]:march).GetPath();
                appoint.FocusNeighborLeft=(award.Disabled?rows[row]:award).GetPath();
            }
            actions[4].FocusNeighborBottom=(award.Disabled?actions[4]:award).GetPath();
            award.FocusNeighborTop=actions[4].GetPath();
            stats[0].Text=o.Health.ToString();
            stats[1].Text=o.Force.ToString();
            stats[2].Text=o.Intellect.ToString();
            stats[3].Text=o.Virtue.ToString();
            for(int i=0;i<rows.Length;i++) markers[i].Visible=i==row;
            foreach(int i in new[]{0,2,4,6}) actions[i].FocusNeighborLeft=rows[row].GetPath();
            back.FocusNeighborTop=rows[row].GetPath();
        }
        for(int i=0;i<order.Length;i++)
        {
            int row=order[i];
            rows[row].FocusEntered+=()=>Select(row);
            rows[row].FocusNeighborTop=(i>0?rows[order[i-1]]:byForce??resetSort).GetPath();
            rows[row].FocusNeighborBottom=(i+1<order.Length?rows[order[i+1]]:back).GetPath();
        }
        foreach(var b in actions) b.FocusNeighborBottom=b.GetPath();
        for(int i=0;i<4;i++)
            if(!actions[i+2].Disabled) actions[i].FocusNeighborBottom=actions[i+2].GetPath();
        Select(selected);
        (command>=0 && !actions[command].Disabled ? actions[command] : rows[selected]).GrabFocus();
    }
}
