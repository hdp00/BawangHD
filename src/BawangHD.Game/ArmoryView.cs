using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    PurchaseOrder? purchase=>ActiveOrder as PurchaseOrder;
    int shopper,category;
    static readonly string[] GoodsTypes=["剑","刀","长兵","防具"];

    void GearPanel(byte[] ram)
    {
        var wearer=DomesticOrder.Officers(ram,selectedCity)[shopper];
        byte packed=Equipment.Worn(ram,wearer);
        TextAt(OfficerName(wearer)+"　 /　 "+(purchase==null?"当前装备":"更换后"),1054,735,32,ivory,true);
        if(purchase!=null) packed=purchase.Item.Replace(packed);
        void Line(int y,Equipment gear)
        {
            int value=gear.CombatValue(Rom);
            TextAt(gear.Name,1054,y,29,gold,true);
            TextAt((gear.Armor?"防护　":"攻击　")+value,1302,y+2,26,ivory);
            Meter(1498,y+14,361,value,gear.Armor?12:20,gear.Armor?"65b49a":"e1b172");
        }
        Line(819,Equipment.Weapon(packed));
        Line(899,Equipment.Protection(packed));
    }

    void OpenArmory(int row=0)
    {
        CancelQuote();
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        var roster=DomesticOrder.Officers(ram,city.Id);
        Reset(Page.Armory);
        TextAt(city.Name+"　 /　 "+DateLabel(),104,63,26,gold);
        TextAt("武器店",98,114,55,ivory,true);
        TextAt($"城中金　{city.Gold:N0}",651,149,29,gold);
        TextAt("驻将",109,224,25,muted);
        TextAt("武器",440,224,25,muted);
        TextAt("防具",722,224,25,muted);
        for(int i=0;i<roster.Length;i++)
        {
            int index=i,y=270+i*60;
            var officer=roster[i];
            byte worn=Equipment.Worn(ram,officer);
            var weapon=Equipment.Weapon(worn);
            var armor=Equipment.Protection(worn);
            string name=OfficerName(officer);
            var b=ActionAt("",104,y,806,()=>ShowGoods(index,weapon.Category),false,55);
            b.AccessibilityName=$"{name} {weapon.Name} {armor.Name}";
            int start=Portrait(name,118,y+5,43)?181:120;
            TextAt(name,start,y+6,29,ivory,true);
            TextAt(weapon.Name,440,y+9,25,gold);
            TextAt(armor.Name,722,y+9,25,ivory);
        }
        ActionAt("返回地图",104,887,270,CloseMarket);
        var recipient=buttons[row];
        recipient.GrabFocus();
        FacilityButtons(city,recipient);
        status.Text="选择一名驻将，查看本城的武器与防具。";
    }

    void ShowGoods(int row,int kind,int focus=-1)
    {
        CancelQuote();
        shopper=row;
        category=kind;
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        var officer=DomesticOrder.Officers(ram,city.Id)[row];
        byte equipped=Equipment.Worn(ram,officer);
        Reset(Page.Wares);
        TextAt(city.Name+"　 /　 武器店",104,62,26,gold);
        TextAt($"金　{city.Gold:N0}",681,68,28,gold);
        int left=Portrait(OfficerName(officer),104,128,114)?252:104;
        TextAt(OfficerName(officer),left,130,44,ivory,true);
        TextAt($"武力　{officer.Force}　　　 德行　{officer.Virtue}",left,201,26,muted);
        for(int i=0;i<4;i++)
        {
            int type=i;
            var tab=ActionAt(GoodsTypes[i],104+i*205,285,190,()=>ShowGoods(row,type),category==i,68);
            CommandIcon(tab,type==3?"armor-vest":"crossed-swords");
        }
        bool armor=kind==3;
        var current=armor?Equipment.Protection(equipped):Equipment.Weapon(equipped);
        TextAt($"现有　{current.Name}　　 {(armor?"防护":"攻击")}　{current.CombatValue(Rom)}",104,390,27,ivory);
        string metric=armor?"防护":"攻击";
        for(int i=0;i<4;i++)
        {
            int slot=i,y=457+89*i;
            var item=Equipment.Stock(Rom,city.Id,category,i);
            string? reason=item.Unavailable(city,officer,ram[0xfe1]);
            var b=ActionAt("",104,y,806,()=>ReviewPurchase(slot),false,76);
            b.Disabled=reason!=null;
            string note=reason??(item.Id==current.Id?"已装备":$"{metric}  {item.CombatValue(Rom)}");
            TextAt(item.Name,132,y+15,31,b.Disabled?muted:ivory,true);
            TextAt(note,448,y+20,25,muted);
            if(!b.Disabled && current.Id!=item.Id)
            {
                int change=item.CombatValue(Rom)-current.CombatValue(Rom);
                TextAt(change.ToString("+0;-0;—"),613,y+20,24,
                    change<0?new Color("ffac8e"):change>0?new Color("7fd4ae"):muted);
            }
            TextAt($"{item.Price} 金",715,y+20,26,b.Disabled?muted:gold);
            b.AccessibilityName=$"{item.Name} {note} {item.Price} 金";
        }
        ActionAt("重新选将",104,849,294,()=>OpenArmory(row));
        var first=buttons.Skip(4).Take(4).FirstOrDefault(b=>!b.Disabled);
        if(first!=null)
        {
            foreach(var tab in buttons.Take(4)) tab.FocusNeighborBottom=first.GetPath();
            first.FocusNeighborTop=buttons[category].GetPath();
        }
        (focus>=0?buttons[4+focus]:buttons[kind]).GrabFocus();
        status.Text=first==null?"这类商品暂时无法购买，可切换类别或重新选将。":"选择商品查看更换前后的差异。攻击和防护参与战斗计算。";
    }

    void ReviewPurchase(int slot)
    {
        try { DrawPurchase(new PurchaseOrder(session!,Rom,shopper,category,slot)); }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void EditPurchase()=>ShowGoods(shopper,category,purchase!.Slot);

    void DrawPurchase(PurchaseOrder order)
    {
        commands.Current=order;
        shopper=order.Row;
        var item=order.Item;
        category=item.Category;
        var old=item.Current(order.Worn);
        var city=order.Source;
        Reset(Page.Purchase);
        TextAt("核对装备　 /　 "+city.Name,104,86,27,gold);
        int left=Portrait(OfficerName(order.Recipient),104,168,129)?272:104;
        TextAt(OfficerName(order.Recipient),left,174,45,ivory,true);
        TextAt(item.Armor?"更换防具":"更换武器",left,248,28,muted);
        TextAt($"{old.Name}　 →　 {item.Name}",104,354,43,ivory,true);
        TextAt($"{(item.Armor?"防护":"攻击")}　{old.CombatValue(Rom)} → {item.CombatValue(Rom)}",104,446,28,gold);
        Box(104,518,804,2,"97794c");
        Balance(547,"金","coins",city.Gold,city.Gold-item.Price);
        Balance(636,"命令书","scroll-unfurled",order.Orders,order.Orders-1);
        var accept=ActionAt("确认购买",104,793,330,ExecutePurchase,true,78);
        var edit=ActionAt("返回货单",471,793,312,EditPurchase,false,78);
        bool repeat=old.Id==item.Id;
        bool weaker=old.CombatValue(Rom)>item.CombatValue(Rom);
        (repeat || weaker?edit:accept).GrabFocus();
        status.Text=repeat?"已装备同一件。重复购买仍扣金并消耗一枚命令书。":
            weaker?"这次更换会降低面板数值，旧装备不会保留。":
            order.Orders==1?"旧装备不会保留。购买后将推进回合。":"购买后直接替换旧装备。";
    }

    void ExecutePurchase()
    {
        if(purchase==null) return;
        try
        {
            var prior=Checkpoint();
            var result=purchase.Confirm();
            Remember(prior);
            ShowMap(selectedCity);
            if(page==Page.Map) status.Text=$"{OfficerName(result.Officer)}　装备{result.Bought.Name}　　 金 −{result.Bought.Price}　　 命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
