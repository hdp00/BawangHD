namespace BawangHD;

public sealed partial class BattleController
{
    static void VisitCheck(bool ok)
    {
        if(!ok) throw new InvalidOperationException("未能核对聚落操作，已撤回。");
    }

    static bool SameVisitor(Battlefield old,Battlefield next)=>old.Visit!=null && next.Visit!=null &&
        old.ActiveSlot==next.ActiveSlot && old.Visit.Visitor.Id==next.Visit.Visitor.Id &&
        old.Visit.Service==next.Visit.Service && old.Mobility==next.Mobility &&
        old.Friendly.Units.SequenceEqual(next.Friendly.Units) && old.Enemy.Units.SequenceEqual(next.Enemy.Units) &&
        old.Enemy.Gold==next.Enemy.Gold && old.Enemy.Rice==next.Enemy.Rice;

    static bool Browsing(Battlefield old,Battlefield next)=>SameVisitor(old,next) && Unspent(old,next) &&
        old.Visit!.Worn==next.Visit!.Worn && old.Visit.Visitor==next.Visit.Visitor && old.Visit.Flags==next.Visit.Flags;

    // 09:C7C8 asks whether to visit. Make the player's choice of service the affirmative input.
    public Battlefield OpenVillage(int choice=0)
    {
        var v=Current.Visit ?? throw new InvalidOperationException("部队尚未进入聚落。");
        var expected=v.Service switch
        {
            VillageService.Market when v.Step is VillageStep.Arrival or VillageStep.Trade && choice is 0 or 1
                =>choice==0 ? VillageStep.Buy : VillageStep.Sell,
            VillageService.Armory when v.Step is VillageStep.Arrival or VillageStep.Category && (uint)choice<4
                =>VillageStep.Goods,
            VillageService.Clinic when v.Step==VillageStep.Arrival && choice==0 && v.Visitor.Health<v.MaxHealth
                =>VillageStep.Treatment,
            _=>throw new InvalidOperationException("本次无法选择该服务。")
        };
        return Transition(BattlePhase.Village,Pad.A,240,(old,next)=>
            Browsing(old,next) && next.Visit!.Step==expected &&
            (expected!=VillageStep.Goods || next.Visit.Goods[0].Category==choice),()=>
        {
            if(v.Step==VillageStep.Arrival)
            {
                flow.Advance(180,Pad.A);
                var m=session.Memory();
                VisitCheck(m[0x500]==9 && m[0x501]==(v.Service switch
                    {VillageService.Market=>0,VillageService.Armory=>5,_=>3}) && m[0x300]==255 && m[0x304]==255);
            }
            if(v.Service==VillageService.Clinic) return;
            if(choice>=2) flow.Advance(30,Pad.Down);
            if((choice&1)!=0) flow.Advance(30,Pad.Right);
            VisitCheck(session.Memory()[18]==choice);
        });
    }

    public Battlefield SelectGoods(int index)
    {
        var v=Current.Visit;
        if(v?.Step!=VillageStep.Goods || (uint)index>=4) throw new InvalidOperationException("请先选择装备类别。");
        if(v.Cursor==index) return Current;
        return Transition(BattlePhase.Village,Pad.None,1,(old,next)=>
            Browsing(old,next) && next.Visit!.Step==VillageStep.Goods &&
            next.Visit.Cursor==index && next.Visit.Goods.SequenceEqual(v.Goods),()=>
        {
            if(v.Cursor/2!=index/2) flow.Advance(30,index<2?Pad.Up:Pad.Down);
            if(v.Cursor%2!=index%2) flow.Advance(30,index%2==0?Pad.Left:Pad.Right);
        });
    }

    public Battlefield SetGrain(int amount)
    {
        var v=Current.Visit;
        if(v?.Step is not (VillageStep.Buy or VillageStep.Sell) || amount<0 || amount>v.Limit)
            throw new InvalidOperationException("请核对军粮数量。");
        if(v.Quantity==amount) return Current;
        return Transition(BattlePhase.Village,Pad.None,1,(old,next)=>
            Browsing(old,next) && next.Visit!.Step==v.Step && next.Visit.Quantity==amount,()=>
        {
            // Decrease digits before increasing others, so 99 -> 100 never exceeds the quote.
            int cursor=v.Cursor;
            foreach(int sign in new[]{-1,1})
            for(int pos=3,place=1;pos>=0;pos--,place*=10)
            {
                int diff=(amount/place%10-v.Quantity/place%10)*sign;
                if(diff<=0) continue;
                while(cursor!=pos)
                {
                    flow.Advance(30,cursor>pos ? Pad.Left : Pad.Right);
                    cursor+=Math.Sign(pos-cursor);
                    VisitCheck(session.Memory()[17]==cursor);
                }
                for(int i=0;i<diff;i++) flow.Advance(30,sign<0?Pad.Down:Pad.Up);
            }
        });
    }

    public Battlefield ConfirmVillage()
    {
        var field=Current;
        var v=field.Visit ?? throw new InvalidOperationException("请先选择聚落服务。");
        int gold=field.Friendly.Gold,rice=field.Friendly.Rice;
        byte worn=v.Worn,flags=v.Flags;
        switch(v.Step)
        {
            case VillageStep.Goods:
                var gear=v.Goods[v.Cursor];
                if(v.Unavailable(gear,gold) is string reason) throw new InvalidOperationException(reason);
                worn=gear.Replace(worn);
                flags|=(byte)gear.Flag;
                gold-=gear.Price;
                break;
            case VillageStep.Treatment when gold>=50 && v.Visitor.Health<v.MaxHealth:
                gold-=50;
                break;
            case VillageStep.Buy when v.Quantity>0:
                gold-=v.Price;
                rice=Math.Min(9999,rice+v.Quantity);
                break;
            case VillageStep.Sell when v.Quantity>0:
                gold=Math.Min(9999,gold+v.Price);
                rice-=v.Quantity;
                break;
            default: throw new InvalidOperationException("尚未选定服务或辎重不足。");
        }
        return Transition(BattlePhase.Village,Pad.A,240,(old,next)=>
        {
            if(!SameVisitor(old,next) || next.Visit is not {Step:VillageStep.Receipt} receipt ||
                receipt.Worn!=worn || receipt.Flags!=flags || next.Friendly.Gold!=gold || next.Friendly.Rice!=rice)
                return false;
            if(v.Step!=VillageStep.Treatment) return receipt.Visitor==v.Visitor;
            return v.MatchesTreatment(receipt.Visitor,session.Memory()[0x42c]);
        });
    }

    public Battlefield LeaveVillage()
    {
        var visit=Current.Visit ?? throw new InvalidOperationException("当前没有聚落服务。");
        return Transition(BattlePhase.Village,visit.Step==VillageStep.Receipt?Pad.A:Pad.B,240,(old,next)=>
        {
            if(visit.Step is VillageStep.Buy or VillageStep.Sell)
                return Browsing(old,next) && next.Visit!.Step==VillageStep.Trade;
            if(visit.Step==VillageStep.Goods)
                return Browsing(old,next) && next.Visit!.Step==VillageStep.Category;
            return old.Mobility==0 ? DefenseAction(old,next) : next.Phase==BattlePhase.SelectUnit && Unspent(old,next);
        });
    }
}
