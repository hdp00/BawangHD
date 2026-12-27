using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    bool villageActions;

    static string? VillageName(VillageService? service)=>service switch
    {
        VillageService.Market=>"米市", VillageService.Armory=>"武器店", VillageService.Clinic=>"医馆", _=>null
    };

    void VillageMarkers(int city)
    {
        for(int y=0;y<20;y++)
        for(int x=0;x<32;x++)
        {
            var service=VillageVisit.At(Rom,city,x,y);
            if(service==null) continue;
            int left=ChartX+x*TacticalChart.Cell,top=ChartY+BattleTerrain.Row(y)*TacticalChart.Cell;
            string mark=service switch { VillageService.Market=>"米", VillageService.Armory=>"武", _=>"医" };
            string color=service switch { VillageService.Market=>"835019", VillageService.Armory=>"773127", _=>"1a5a51" };
            if(terrainInk!.Land[x,y]<TerrainKind.Village1)
                panel.AddChild(new TextureRect {Texture=new AtlasTexture {
                    Atlas=GD.Load<Texture2D>("res://art/battle-ground.png"),Region=TerrainInk.Sprite(7)},
                    Position=new(left-2,top-3),Size=new(48,48),MouseFilter=MouseFilterEnum.Ignore,
                    ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,TextureFilter=TextureFilterEnum.LinearWithMipmaps});
            Box(left+17,top+17,28,28,"f5d493");
            Box(left+19,top+19,24,24,color);
            TextAt(mark,left+21,top+17,20,ivory,true);
        }
    }

    void VillageControls(Battlefield field,VillageVisit v)
    {
        int goldHeld=field.Friendly.Gold,rice=field.Friendly.Rice;
        TextAt($"随军金 {goldHeld:N0}　　 米 {rice:N0}",1508,242,25,gold);
        var o=v.Visitor;
        var name=OfficerName(o.Id);
        status.Position=new Vector2(36,981);
        status.MoveToFront();
        status.Text="选择服务，或离开聚落返回战场。交易使用本军携带的金米。";
        Button Row(string text,int y,Action action,bool primary=false)
        {
            var b=ActionAt(text,1508,y,366,action,primary,64);
            b.AddThemeFontSizeOverride("font_size",27);
            return b;
        }
        void ConfirmVisit()=>BattleAction(b=>b.ConfirmVillage());
        void OpenVisit(int option)=>BattleAction(b=>b.OpenVillage(option));
        Button? initial=null;
        bool receipt=v.Step==VillageStep.Receipt;
        if(receipt)
        {
            TextAt(v.Service==VillageService.Clinic?"治疗完成":"交易完成",1508,346,40,ivory,true);
            string summary=v.Service switch
            {
                VillageService.Clinic=>$"{name}　体力 {o.Health} / {v.MaxHealth}",
                VillageService.Market=>$"现有军粮　{rice:N0} 米",
                _=>Equipment.Weapon(v.Worn).Name+"　·　"+Equipment.Protection(v.Worn).Name
            };
            TextAt(summary,1508,439,26,gold);
            if(v.Service==VillageService.Market)
                TextAt($"本军当前日耗　{field.Friendly.DailyRice} 米",1508,501,24,ivory);
            status.Text="本次服务已经结算。";
        }
        else if(v.Step is VillageStep.Buy or VillageStep.Sell)
        {
            bool sell=v.Step==VillageStep.Sell;
            TextAt(sell?"卖出军粮":"买入军粮",1508,308,32,ivory,true);
            TextAt((sell?$"每百米换 {v.Rate} 金":$"每百金换 {v.Rate} 米")+$"　上限 {v.Limit}",1508,370,23,muted);
            TextAt($"{v.Quantity:N0} 米",1508,424,45,ivory,true);
            TextAt((sell?"获得":"花费")+$"　{v.Price:N0} 金",1508,493,26,gold);
            void Change(int amount,string label)
            {
                BattleAction(b=>b.SetGrain(amount));
                if(page==Page.Battle && villageActions)
                    buttons.FirstOrDefault(b=>b.Text==label && !b.Disabled)?.GrabFocus();
            }
            int[] steps=[-100,-10,-1,1,10,100];
            for(int i=0;i<steps.Length;i++)
            {
                int step=steps[i],value=Math.Clamp(v.Quantity+step,0,v.Limit);
                string label=step.ToString("+0;-0");
                var b=ActionAt(label,1508+i%3*126,550+i/3*61,114,()=>Change(value,label),false,54);
                b.AddThemeFontSizeOverride("font_size",25);
                b.Disabled=value==v.Quantity;
                if(step==1 && !b.Disabled) initial=b;
            }
            var max=ActionAt("最大",1508,680,114,()=>Change(v.Limit,"最大"),false,58);
            max.Disabled=v.Quantity==v.Limit;
            var commit=ActionAt(sell?"确认卖出":"确认买入",1634,680,240,ConfirmVisit,true,58);
            commit.Disabled=v.Quantity==0;
            initial??=buttons.FirstOrDefault(b=>!b.Disabled);
            status.Text=(sell?goldHeld+v.Price:rice+v.Quantity)>9999 ?
                "注意，超过 9,999 的部分将无法保留。":"可按 1、10 或 100 调整数量，确认后才会结算。";
        }
        else if(v.Service==VillageService.Market)
        {
            TextAt("粮草补给",1508,343,34,ivory,true);
            TextAt($"当前日耗　{field.Friendly.DailyRice} 米",1508,417,24,muted);
            var buy=Row("买入军粮",495,()=>OpenVisit(0),true);
            var sell=Row("卖出军粮",578,()=>OpenVisit(1));
            buy.Disabled=goldHeld==0;
            sell.Disabled=rice==0;
            initial=!buy.Disabled?buy:!sell.Disabled?sell:null;
        }
        else if(v.Service==VillageService.Clinic)
        {
            Portrait(name,1508,330,118);
            TextAt(name,1648,330,34,ivory,true);
            TextAt($"体力 {o.Health} / {v.MaxHealth}",1648,405,23,ivory);
            Meter(1508,476,365,o.Health,v.MaxHealth,"68bda6");
            bool ready=v.Step==VillageStep.Treatment;
            string message=o.Health>=v.MaxHealth?"体力已满":goldHeld<50?"随军金不足":"恢复 35–45 体力，最多至上限";
            TextAt(message,1508,532,23,muted);
            var heal=Row(ready?"确认治疗　50 金":"就诊　50 金",654,()=>{if(ready) ConfirmVisit();else OpenVisit(0);},true);
            heal.Disabled=goldHeld<50 || o.Health>=v.MaxHealth;
            if(!heal.Disabled && !ready) initial=heal;
            if(ready) status.Text="确认治疗将消耗 50 金。取消可直接离开医馆。";
        }
        else if(v.Step==VillageStep.Goods)
        {
            var item=v.Goods[v.Cursor];
            var old=item.Current(v.Worn);
            int before=old.CombatValue(Rom),after=item.CombatValue(Rom);
            TextAt($"现有　{old.Name}　{(item.Armor?"防护":"攻击")} {before}",1508,303,25,ivory);
            for(int i=0;i<4;i++)
            {
                int index=i;
                var gear=v.Goods[i];
                var b=Row($"{gear.Name}　　{gear.Price} 金",364+i*76,()=>BattleAction(c=>c.SelectGoods(index)),i==v.Cursor);
                if(i==v.Cursor) initial=b;
            }
            string? reason=v.Unavailable(item,goldHeld);
            TextAt(reason??$"{item.Name}　{(item.Armor?"防护":"攻击")} {before} → {after}",1508,674,24,gold);
            var buy=Row($"购入　{item.Price} 金",730,ConfirmVisit,true);
            buy.Disabled=reason!=null;
            status.Text=item.Id==old.Id?"已装备同一件物品，重复购买仍会付费。" :
                after<before?"换装后数值会下降，原装备将被替换。":"选择商品比较数值，购入后立即换装。";
        }
        else
        {
            TextAt("为"+name+"更换装备",1508,330,30,ivory,true);
            TextAt(Equipment.Weapon(v.Worn).Name+"　·　"+Equipment.Protection(v.Worn).Name,1508,397,25,muted);
            for(int i=0;i<4;i++)
            {
                int index=i;
                var tab=ActionAt(GoodsTypes[i],1508+i%2*192,491+i/2*96,174,()=>OpenVisit(index),false,76);
                CommandIcon(tab,i==3?"armor-vest":"crossed-swords");
                initial??=tab;
            }
        }
        var back=Row(receipt?"返回战场":v.Step==VillageStep.Goods?"重选类别":
            v.Step is VillageStep.Buy or VillageStep.Sell?"返回米市":"离开聚落",820,BackBattle,receipt);
        (initial??back).GrabFocus();
        Row("战场菜单",914,PauseBattle);
    }
}
