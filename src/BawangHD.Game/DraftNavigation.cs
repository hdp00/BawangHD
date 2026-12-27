using BawangHD;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    CommandDraft? CurrentDraft()
    {
        static int Mask(IEnumerable<int> rows)=>rows.Aggregate(0,(mask,i)=>mask|(1<<i));
        CommandDraft? draft=page switch
        {
            Page.Roster=>new(DraftPage.Roster),
            Page.Appoint=>new(DraftPage.Appoint),
            Page.Diplomacy=>new(DraftPage.Diplomacy,First:ally),
            Page.SchemeMap=>new(schemeRecruit?DraftPage.RecruitMap:DraftPage.DiscordMap),
            Page.SchemeTarget=>new(schemeRecruit?DraftPage.RecruitTarget:DraftPage.DiscordTarget,Destination:schemeCity),
            Page.SchemeAgent=>new(schemeRecruit?DraftPage.RecruitAgent:DraftPage.DiscordAgent,Destination:schemeCity,First:schemeRow),
            Page.SchemeReview=>new(schemeRecruit?DraftPage.RecruitReview:DraftPage.DiscordReview,
                Destination:schemeCity,First:schemeRow,Officer:scheme!.AgentRow),
            Page.AllianceReview or Page.AllianceTerms=>new(page==Page.AllianceReview ?
                DraftPage.AllianceReview : DraftPage.AllianceTerms,First:ally,Officer:alliance!.EnvoyRow),
            Page.ScoutMap or Page.ScoutReport=>new(page==Page.ScoutMap ? DraftPage.ScoutMap : DraftPage.ScoutReport,
                Hundreds:requested,Destination:scout!.Target),
            Page.Reward or Page.RewardReview=>rewardPlan,
            Page.Armory=>new(DraftPage.Armory),
            Page.Wares=>new(DraftPage.Wares,First:category*4,Officer:shopper),
            Page.Purchase=>new(DraftPage.Purchase,First:category*4+purchase!.Slot,Officer:shopper),
            Page.Service=>new(service==Facility.Clinic?DraftPage.Clinic:DraftPage.Academy),
            Page.ServiceReview=>new(service==Facility.Clinic?DraftPage.ClinicReview:DraftPage.AcademyReview,Officer:serviceOrder!.Row),
            Page.Sale or Page.SaleReview=>new(page==Page.Sale?DraftPage.Sale:DraftPage.SaleReview,Treasures:saleCount),
            Page.Order=>new(DraftPage.Order,investment,firstOfficer),
            Page.Record=>new(DraftPage.Record),
            Page.MonthAdvance=>new(DraftPage.MonthAdvance),
            Page.Review=>new(DraftPage.Review,investment,chosenOfficer/5*5,chosenOfficer),
            Page.Search=>new(DraftPage.Search,investment,chosenOfficer/5*5,chosenOfficer),
            Page.Market or Page.MarketReview=>new(page==Page.Market?DraftPage.Market:DraftPage.MarketReview,
                Sell:market!.Sell,Quantity:tradeRice),
            Page.Military=>new(DraftPage.Military,Hundreds:requested),
            // Older drafts always came from military preparation (First=0).
            Page.Allocate=>new(DraftPage.Allocate,First:allocationFromMap?1:0,Hundreds:requested),
            Page.Dispatch or Page.DispatchReview=>new(page==Page.Dispatch ? DraftPage.Dispatch :
                transfer!.AwaitingAbandonment ? DraftPage.Abandon : DraftPage.DispatchReview,
                Destination:destination,Relocate:relocate,Gold:sendGold,Rice:sendRice,Mask:Mask(movingRows),Treasures:sendTreasures),
            Page.Target when retargetingMarch=>new(DraftPage.Target,
                Officer:commander,Destination:marchTarget,Gold:marchGold,Rice:marchRice,Mask:Mask(marchRows)),
            Page.Target=>new(DraftPage.Target),
            Page.March or Page.MarchReview=>new(page==Page.March ? DraftPage.March : DraftPage.MarchReview,
                First:page==Page.MarchReview?1:0,
                Officer:commander,Destination:marchTarget,Gold:marchGold,Rice:marchRice,Mask:Mask(marchRows)),
            _=>null
        };
        if(draft==null) return null;
        int focus=buttons.FindIndex(b=>b.HasFocus());
        // Keep the old supply button's slot free in saved lists. The review
        // returns to the same list for both legacy adjustment actions.
        if(page==Page.March && focus>=buttons.FindIndex(b=>b.Name=="ChangeMarchTarget")) focus++;
        if(page==Page.MarchReview && focus==1) focus=2;
        // Preserve the existing save indices after removing the scout button at index 4.
        if(page==Page.Military && focus>=4) focus++;
        if(page==Page.Review && focus>=7)
        {
            // Review keeps commit/cancel at 0–1 and projects at 2–6. Save an
            // officer by original slot (7–16), or the visible page (17–18).
            var ram=session!.Memory(0);
            var rows=councilSort.Rows(DomesticOrder.Officers(ram,selectedCity),ram);
            int position=firstOfficer+focus-7;
            focus=buttons[focus].Name=="CouncilPage"?17+firstOfficer/5:7+rows[position];
        }
        if(page==Page.Order && focus>=5)
        {
            // Five project buttons precede the five visible rows. Persist the
            // underlying officer, even if the next session uses a different sort.
            var ram=session!.Memory(0);
            var rows=councilSort.Rows(DomesticOrder.Officers(ram,selectedCity),ram);
            int position=firstOfficer+focus-5;
            if(focus<10 && position<rows.Length)
            {
                int row=rows[position];
                draft=draft with {First=row/5*5};
                focus=5+row%5;
            }
        }
        return draft with {Focus=focus,RosterRow=rosterRow};
    }

    void RestoreDraft(CommandDraft draft,CityOrder? order)
    {
        selectedCity=session!.Context.City;
        switch(draft.Page)
        {
            case DraftPage.Roster: ShowRoster(draft.RosterRow); break;
            case DraftPage.Diplomacy: Diplomacy(draft.First); break;
            case DraftPage.DiscordMap: case DraftPage.RecruitMap:
                SchemeMap(draft.Recruiting); break;
            case DraftPage.DiscordTarget: case DraftPage.RecruitTarget:
            case DraftPage.DiscordAgent: case DraftPage.RecruitAgent:
            case DraftPage.DiscordReview: case DraftPage.RecruitReview:
                schemeRecruit=draft.Recruiting;
                schemeCity=draft.Destination;
                schemeRow=draft.First;
                if(order is SchemeOrder restored) { commands.Current=restored; DrawScheme(); }
                else SchemeRoster(draft.Page is DraftPage.DiscordAgent or DraftPage.RecruitAgent);
                break;
            case DraftPage.AllianceReview:
            case DraftPage.AllianceTerms:
                ally=draft.First;
                commands.Current=(AllianceOrder)order!;
                DrawAlliance();
                break;
            case DraftPage.Appoint: DrawGovernor((GovernorOrder)order!); break;
            case DraftPage.ScoutReview:
                // Roll an unpaid legacy prompt back to its exact starting state.
                order!.Dispose();
                if(draft.Destination<0) Military(draft.Hundreds);
                else ShowMap(draft.Destination);
                return;
            case DraftPage.ScoutMap:
            case DraftPage.ScoutReport:
                requested=draft.Hundreds;
                commands.Current=(ScoutOrder)order!;
                if(draft.Page==DraftPage.ScoutMap) ShowMap(selectedCity,scouting:true);
                else DrawIntelligence();
                break;
            case DraftPage.Award:
            case DraftPage.AwardReview:
            case DraftPage.Gift:
            case DraftPage.GiftReview:
            case DraftPage.Relief:
            case DraftPage.ReliefReview:
                DrawReward(draft,(RewardOrder?)order);
                break;
            case DraftPage.Order:
                draft=RestoreOrderDraft(draft);
                break;
            case DraftPage.Record: DrawMonth((RecordOrder)order!); break;
            case DraftPage.MonthAdvance:
                var month=(RecordOrder)order!;
                Remember(month.Confirmation);
                DrawMonthAdvance(month,true);
                break;
            case DraftPage.Clinic: OpenService(Facility.Clinic); break;
            case DraftPage.Armory: OpenArmory(); break;
            case DraftPage.Wares: ShowGoods(draft.Officer,draft.First/4); break;
            case DraftPage.Purchase: DrawPurchase((PurchaseOrder)order!); break;
            case DraftPage.Academy: OpenService(Facility.Academy); break;
            case DraftPage.ClinicReview:
            case DraftPage.AcademyReview: DrawServiceReview((ServiceOrder)order!); break;
            case DraftPage.Sale: OpenSale(draft.Treasures); break;
            case DraftPage.SaleReview: DrawSaleReview((TreasureSale)order!); break;
            case DraftPage.Market: DrawMarket((MarketOrder)order!,draft.Quantity); break;
            case DraftPage.MarketReview: DrawTrade((MarketOrder)order!); break;
            case DraftPage.Search:
                investment=draft.Investment;
                firstOfficer=draft.First;
                chosenOfficer=draft.Officer;
                DrawSearch((DomesticOrder)order!);
                break;
            case DraftPage.Review:
                draft=RestoreQuoteDraft(draft,order);
                break;
            case DraftPage.Military:
                Military(draft.Hundreds);
                if(draft.Focus>=4) draft=draft with {Focus=draft.Focus==4?-1:draft.Focus-1};
                break;
            case DraftPage.Allocate:
                requested=draft.Hundreds;
                commands.Current=(RecruitOrder)order!;
                allocationFromMap=draft.First==1 && requested==0;
                Allocate();
                break;
            case DraftPage.Dispatch:
            case DraftPage.Abandon:
            case DraftPage.DispatchReview:
                (destination,relocate,sendGold,sendRice)=(draft.Destination,draft.Relocate,draft.Gold,draft.Rice);
                sendTreasures=draft.Treasures;
                movingRows.Clear();
                movingRows.UnionWith(draft.Rows);
                if (draft.Page==DraftPage.Dispatch) Dispatch();
                else DrawTransfer((TransferOrder)order!);
                break;
            case DraftPage.Target when draft.Destination<0: ShowMap(selectedCity,true); break;
            case DraftPage.Target:
            case DraftPage.March:
            case DraftPage.Supplies:
            case DraftPage.MarchReview:
                draft=RestoreMarchDraft(draft,order);
                break;
        }
        if (draft.Focus>=0 && draft.Focus<buttons.Count && !buttons[draft.Focus].Disabled)
            buttons[draft.Focus].GrabFocus();
    }

    CommandDraft RestoreOrderDraft(CommandDraft draft)
    {
        int start=draft.First;
        if(draft.Focus is >=5 and <10)
        {
            var ram=session!.Memory(0);
            var positions=councilSort.Positions(DomesticOrder.Officers(ram,selectedCity),ram);
            int row=start+draft.Focus-5;
            if(row<positions.Length)
            {
                start=positions[row]/5*5;
                draft=draft with {Focus=5+positions[row]%5};
            }
        }
        Orders(draft.Investment,start);
        return draft;
    }

    CommandDraft RestoreQuoteDraft(CommandDraft draft,CityOrder? order)
    {
        investment=draft.Investment;
        int? visiblePage=null;
        if(draft.Focus is >=7 and <17)
        {
            var ram=session!.Memory(0);
            var positions=councilSort.Positions(DomesticOrder.Officers(ram,selectedCity),ram);
            if(draft.Focus-7<positions.Length)
            {
                int position=positions[draft.Focus-7];
                visiblePage=position/5*5;
                draft=draft with {Focus=7+position%5};
            }
        }
        else if(draft.Focus is 17 or 18) visiblePage=(draft.Focus-17)*5;
        DrawQuote(draft.Officer,(DomesticOrder)order!,visiblePage);
        if(draft.Focus is 17 or 18)
            draft=draft with {Focus=buttons.FindIndex(b=>b.Name=="CouncilPage")};
        return draft;
    }

    CommandDraft RestoreMarchDraft(CommandDraft draft,CityOrder? order)
    {
        (marchTarget,commander,marchGold,marchRice)=(draft.Destination,draft.Officer,draft.Gold,draft.Rice);
        marchRows.Clear();
        marchRows.UnionWith(draft.Rows);
        if(draft.Page==DraftPage.Target)
        {
            var ram=session!.Memory(0);
            var cities=City.ReadOpening(Rom,ram);
            if((uint)marchTarget<cities.Length && MarchTarget(cities[marchTarget],cities[selectedCity],ram) &&
               (marchRows.Count==0?commander==-1:marchRows.Contains(commander))) RetargetMarch();
            else ShowMap(selectedCity,true);
        }
        else if(draft.Page==DraftPage.MarchReview)
        {
            DrawMarch((ExpeditionOrder)order!);
            if(draft.Focus==2) draft=draft with {Focus=1};
        }
        else
        {
            MarchRoster(Math.Max(0,2*commander));
            int at=buttons.FindIndex(b=>b.Name=="ChangeMarchTarget");
            int key=draft.Focus;
            if(draft.Page==DraftPage.Supplies)
            {
                // Old supplies drafts have twelve adjustment buttons,
                // then review and return. Preserve their quantities.
                key=key switch
                {
                    >=0 and <12=>at+2+4*(key/6)+(key%6<3?0:1),
                    12=>at+1,
                    _=>2*commander
                };
            }
            else if(key>=at) key=key==at?at+2:key-1;
            else if(key>=0 && buttons[key].Disabled) key-=1;
            draft=draft with {Focus=key};
        }
        return draft;
    }
}
