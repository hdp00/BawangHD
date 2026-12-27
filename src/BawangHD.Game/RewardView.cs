using BawangHD;
using Godot;
using System;

public partial class Main
{
    RewardOrder? reward=>ActiveOrder as RewardOrder;
    CommandDraft rewardPlan=new(DraftPage.Relief);

    void BeginRelief(City city)=>DrawReward(new(DraftPage.Relief,investment,firstOfficer,
        Gold:Math.Min(50,RewardOrder.Limit(city.Gold)),Rice:Math.Min(50,RewardOrder.Limit(city.Rice))));

    void BeginAward(City city)=>DrawReward(city.Gold>=10
        ? new(DraftPage.Award,Gold:10,RosterRow:rosterRow)
        : new(DraftPage.Gift,RosterRow:rosterRow));

    void CloseReward()
    {
        if(rosterRow>=0) ShowRoster(rosterRow,6);
        else Orders(rewardPlan.Investment,rewardPlan.First,true);
    }

    void EditReward()
    {
        CancelQuote();
        DraftPage step=rosterRow<0?DraftPage.Relief:rewardPlan.Page==DraftPage.GiftReview?DraftPage.Gift:DraftPage.Award;
        DrawReward(rewardPlan with {Page=step});
    }

    void ReviewReward()
    {
        var plan=rewardPlan;
        bool gift=plan.Page==DraftPage.Gift;
        try
        {
            var order=rosterRow<0?RewardOrder.Relief(session!,Rom,plan.Gold,plan.Rice):
                RewardOrder.Award(session!,Rom,rosterRow,plan.Gold,gift);
            DrawReward(plan with {Page=rosterRow<0?DraftPage.ReliefReview:
                gift?DraftPage.GiftReview:DraftPage.AwardReview},order);
        }
        catch(InvalidOperationException e) { status.Text=e.Message; }
    }

    void DrawReward(CommandDraft plan,RewardOrder? order=null,string focus="")
    {
        commands.Current=order;
        rewardPlan=plan;
        var ram=session!.Memory(0);
        var city=City.ReadOpening(Rom,ram)[selectedCity];
        bool award=rosterRow>=0,gift=plan.Page is DraftPage.Gift or DraftPage.GiftReview;
        Reset(order==null?Page.Reward:Page.RewardReview);
        TextAt(city.Name+"　 /　 "+DateLabel(),104,73,27,gold);
        TextAt(order!=null?"核对指令":award?"赏赐驻将":"赈济百姓",99,132,61,ivory,true);
        Box(104,239,809,2,"97794c");
        if(award)
        {
            var officer=DomesticOrder.Officers(ram,city.Id)[rosterRow];
            string name=OfficerName(officer);
            int left=Portrait(name,104,282,112)?244:104;
            TextAt(name,left,281,44,ivory,true);
            TextAt($"带兵　{officer.Troops:N0} 人",left,354,25,muted);
            int loyalty=RewardOrder.Loyalty(ram,officer.Id);
            TextAt("忠诚　"+loyalty,584,292,29,gold);
            Meter(584,358,328,loyalty,100,"e1b172");
        }
        else
        {
            TextAt("统治度　"+city.Control,104,278,37,ivory,true);
            Meter(104,354,809,city.Control,100,"65b49a");
        }
        if(order!=null)
        {
            TextAt(gift?"赏赐宝物　1 件":award?$"赏金　{plan.Gold}":$"赈济　金 {plan.Gold}　　米 {plan.Rice}",104,465,40,ivory,true);
            TextAt(gift?$"城中宝物　{city.Treasures} → {city.Treasures-1}":
                $"城中金　{city.Gold:N0} → {city.Gold-plan.Gold:N0}"+
                (award?"":$"　　 米　{city.Rice:N0} → {city.Rice-plan.Rice:N0}"),104,568,29,muted);
            TextAt($"命令书　{order.Orders} → {order.Orders-1}",104,662,29,gold);
            ActionAt(award?"确认赏赐":"确认赈济",104,822,339,ExecuteReward,true,77).GrabFocus();
            ActionAt("调整物资",481,822,320,EditReward,false,77);
            status.Text=order.Orders==1?"本月最后一枚命令书，执行后将推进回合。":"取消不消耗物资和命令书。";
            return;
        }

        var bottom=new System.Collections.Generic.List<Button>();
        void AmountRow(bool rice,int y)
        {
            int stock=rice?city.Rice:city.Gold;
            int amount=rice?plan.Rice:plan.Gold;
            string label=rice?"米":"金";
            TextAt($"{label}　{amount}",104,y,33,ivory,true);
            TextAt($"库存　{stock:N0}　　 留存　{stock-amount:N0}",432,y+6,25,muted);
            for(int i=0;i<=10;i++)
            {
                int n=i*10;
                var button=ActionAt(n.ToString(),104+74*i,y+68,68,()=>
                    DrawReward(rice?plan with {Rice=n}:plan with {Gold=n},focus:label),amount==n,65);
                button.AddThemeFontSizeOverride("font_size",25);
                button.AccessibilityName=label+" "+n;
                button.Disabled=n>RewardOrder.Limit(stock) || award && n==0;
                if(rice || award) bottom.Add(button);
                if(n==amount && !button.Disabled && (focus==label ||
                    focus=="" && (!rice || city.Gold<10))) button.GrabFocus();
            }
        }
        if(award)
        {
            var money=ActionAt("赏金",104,454,383,()=>DrawReward(plan with
                {Page=DraftPage.Award,Gold=Math.Max(10,plan.Gold)},focus:"money"),!gift,76);
            var jewel=ActionAt($"宝物　{city.Treasures} 件",520,454,392,()=>
                DrawReward(plan with {Page=DraftPage.Gift,Gold=0},focus:"gift"),gift,76);
            money.Disabled=city.Gold<10;
            jewel.Disabled=city.Treasures==0;
            if(focus=="money") money.GrabFocus();
            if(focus=="gift" || gift) jewel.GrabFocus();
            if(gift)
            {
                TextAt("赠予 1 件宝物",104,600,36,ivory,true);
                TextAt($"城中将剩余 {city.Treasures-1} 件宝物。",104,680,27,muted);
            }
            else AmountRow(false,585);
        }
        else
        {
            AmountRow(false,419);
            AmountRow(true,605);
        }
        var review=ActionAt("核对指令",104,822,339,ReviewReward,true,77);
        review.Disabled=!gift && plan.Gold+plan.Rice==0;
        var back=ActionAt(award?"返回驻将":"返回内政",481,822,320,CloseReward,false,77);
        foreach(var b in bottom) b.FocusNeighborBottom=(review.Disabled?back:review).GetPath();
        status.Text=award?"忠诚低于 90 的驻将可以受赏，每次消耗一枚命令书。":
            review.Disabled?"请选择发放的金或米。":"金米可分别发放。数量较少时，统治度可能不变。";
    }

    void ExecuteReward()
    {
        if(reward==null) return;
        try
        {
            var prior=Checkpoint();
            var result=reward.Confirm();
            Remember(prior);
            ShowMap(selectedCity);
            if(page!=Page.Map) return;
            string subject=result.Recipient is byte id?OfficerName(id)+"　忠诚":result.After.Name+"　统治度";
            status.Text=$"{subject}　{result.Previous} → {result.Current}　　 命令书 −1";
        }
        catch(InvalidOperationException e) { ShowMap(selectedCity); status.Text=e.Message; }
        finally { CancelQuote(); }
    }
}
