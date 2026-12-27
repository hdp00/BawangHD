using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using File=System.IO.File;

public partial class Main
{
    readonly List<(byte[] Bytes,bool BeforeTacticLock,bool MarchStart,CampaignBattle? Record,DispatchLine[] Dispatches)> history=new();
    bool CanUnlockTactic=>history.Count>0 && history[^1].BeforeTacticLock;
    CityOrder? ActiveOrder=>pending ?? (CityOrder?)recruitment ?? transfer ?? (CityOrder?)expedition ??
        recordOrder ?? (CityOrder?)market ?? reward ?? (CityOrder?)serviceOrder ?? sale ?? (CityOrder?)purchase ??
        governor ?? (CityOrder?)scout ?? (CityOrder?)alliance ?? scheme;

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

    byte[] Checkpoint()=>GameSave.Pack(session!,CurrentDraft(),ActiveOrder,activeRound,NowPlaying());

    void Remember(byte[] prior,bool beforeTacticLock=false,bool marchStart=false)
    {
        const int capacity=24;
        if (history.Count==capacity) history.RemoveAt(0);
        history.Add((prior,beforeTacticLock,marchStart,battleRecord,dispatched));
    }

    void Rewind()=>RewindTo(history.Count-1);

    void RewindTo(int index)
    {
        CloseArchive();
        if (session==null || index<0 || index>=history.Count) { status.Text="本次游戏暂无可回溯的操作"; return; }
        ResumedGame loaded;
        try { loaded=GameSave.Load(session,Rom,history[index].Bytes); }
        catch(InvalidDataException) { status.Text="无法回溯，已保留当前进度"; return; }
        (battleRecord,dispatched)=(history[index].Record,history[index].Dispatches);
        history.RemoveRange(index,history.Count-index);
        Resume(loaded);
        PlayEffect(Effect.Back);
        status.Text=$"已回溯一步　　还可回溯 {history.Count} 步";
    }

    int observedMonth;
    long defenseArrival=-1;

    // Detect real decision boundaries. Reopening the map, changing the selected
    // city, loading a slot or rewinding a command must never rotate the auto slot.
    static int MonthKey(Calendar date)=>date.Year*12+date.Month-1;

    void AfterMapShown()
    {
        var date=Calendar.Read(session!.Memory(0));
        int key=MonthKey(date);
        bool first=!seekOnLoad && date.CanIssue(session.Context.Ruler) && observedMonth!=key;
        ShowYearNotice(first && observedMonth/12!=key/12);
        if(!first) return;
        observedMonth=key;
        AutoSave(SaveKind.Month);
    }

    void AfterBattleShown()
    {
        if(session?.Context.Scene!=PlayScene.Defense || seekOnLoad || defenseArrival==session.Frame ||
           Battle.Current.Phase!=BattlePhase.Arrival) return;
        defenseArrival=session.Frame;
        AutoSave(SaveKind.Defense);
    }

    void AutoSave(SaveKind kind)
    {
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a is "--preview" or "--atlas-test")) return;
        try { GameSave.WriteSlot(session!,MarchPath,kind,music:NowPlaying()); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            GD.PushWarning(e.Message);
            TextAt("自动存档失败，请手动保存",104,900,24,new Color("ffac8c"));
        }
    }

    void Save()=>SaveTo(null);

    void SaveTo(int? index)
    {
        CloseArchive();
        if (session==null) return;
        try
        {
            var path=index.HasValue?FileFor(index.Value):SlotPath;
            GameSave.WriteSlot(session,path,
                index.HasValue?SaveKind.Manual:SaveKind.Quick,CurrentDraft(),ActiveOrder,activeRound,NowPlaying());
            SaveBattleNote(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            status.Text="保存失败，当前进度已保留";
            GD.PushWarning(ex.Message);
            return;
        }
        PlayEffect(Effect.Save);
        if(index.HasValue) SelectSlot(index.Value);
        status.Text=index.HasValue?$"已保存至第 {slot+1} 档":"已保存至快捷档";
    }

    void LoadSlot()=>LoadProgress(SlotPath);

    void LoadProgress(string path,bool backupOnly=false,int? index=null)
    {
        CloseArchive();
        if (session==null) Open();
        ResumedGame loaded;
        try { loaded=backupOnly ? GameSave.ReadBackup(session!,Rom,path) : GameSave.Read(session!,Rom,path); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            if (page==Page.Title) Title();
            status.Text=e is FileNotFoundException or DirectoryNotFoundException?(path==SlotPath?"快捷档为空，请先按 F5 保存":"此存档位为空"):
                e is IOException && (e.HResult&0xffff) is 32 or 33?"存档被占用，当前进度已保留":"读取失败，当前进度已保留";
            if(e is not (FileNotFoundException or DirectoryNotFoundException)) GD.PushWarning(e.Message);
            return;
        }
        history.Clear();
        var notes=session!.Context.Scene is PlayScene.Battle or PlayScene.Defense or PlayScene.DefenseReport or PlayScene.Regroup
            ? ReadBattleNote(path,loaded.Backup) : null;
        battleRecord=notes?.Battle;
        dispatched=notes?.Lines ?? [];
        Resume(loaded);
        if(index.HasValue) SelectSlot(index.Value);
        PlayEffect(Effect.Save);
        status.Text=loaded.Backup ? "已从备份恢复" : path==SuspendPath ? "已继续上次暂存的游戏" :
            path==MarchPath ? "已读取自动存档" : path==SlotPath?"已读取快捷档":$"已读取第 {slot+1} 档";
    }

    void Resume(ResumedGame loaded)
    {
        // The old transaction owns a rollback snapshot of another timeline. Do not dispose it
        // over the newly verified state. A failed load leaves those references entirely intact.
        reward=null;
        sale=null;
        serviceOrder=null;
        purchase=null;
        governor=null;
        scout=null;
        alliance=null;
        scheme=null;
        pending=null;
        queuedHandoff=null;
        recordOrder=null;
        market=null;
        recruitment=null;
        allocationFromMap=false;
        transfer=null;
        expedition=null;
        rosterRow=loaded.Draft?.RosterRow ?? -1;
        ClearRound();
        StopPhrase();
        seekOnLoad=true;
        observedMonth=MonthKey(Calendar.Read(session!.Memory(0)));
        defenseArrival=session.Context.Scene==PlayScene.Defense?session.Frame:-1;
        savedMusic=loaded.Music;
        try
        {
            if(loaded.Round is {} round)
            {
                selectedCity=round.Start.Friendly.City;
                PresentRound(round,true);
                return;
            }
            if (loaded.Draft is { } draft)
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
                        if(loaded.Order is SchemeOrder restored) { scheme=restored; DrawScheme(); }
                        else SchemeRoster(draft.Page is DraftPage.DiscordAgent or DraftPage.RecruitAgent);
                        break;
                    case DraftPage.AllianceReview:
                    case DraftPage.AllianceTerms:
                        ally=draft.First;
                        alliance=(AllianceOrder)loaded.Order!;
                        DrawAlliance();
                        break;
                    case DraftPage.Appoint: DrawGovernor((GovernorOrder)loaded.Order!); break;
                    case DraftPage.ScoutReview:
                        // Roll an unpaid legacy prompt back to its exact starting state.
                        loaded.Order!.Dispose();
                        if(draft.Destination<0) Military(draft.Hundreds);
                        else ShowMap(draft.Destination);
                        return;
                    case DraftPage.ScoutMap:
                    case DraftPage.ScoutReport:
                        requested=draft.Hundreds;
                        scout=(ScoutOrder)loaded.Order!;
                        if(draft.Page==DraftPage.ScoutMap) ShowMap(selectedCity,scouting:true);
                        else DrawIntelligence();
                        break;
                    case DraftPage.Award:
                    case DraftPage.AwardReview:
                    case DraftPage.Gift:
                    case DraftPage.GiftReview:
                    case DraftPage.Relief:
                    case DraftPage.ReliefReview:
                        DrawReward(draft,(RewardOrder?)loaded.Order);
                        break;
                    case DraftPage.Order:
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
                        break;
                    case DraftPage.Record: DrawMonth((RecordOrder)loaded.Order!); break;
                    case DraftPage.MonthAdvance:
                        var month=(RecordOrder)loaded.Order!;
                        Remember(month.Confirmation);
                        DrawMonthAdvance(month,true);
                        break;
                    case DraftPage.Clinic: OpenService(Facility.Clinic); break;
                    case DraftPage.Armory: OpenArmory(); break;
                    case DraftPage.Wares: ShowGoods(draft.Officer,draft.First/4); break;
                    case DraftPage.Purchase: DrawPurchase((PurchaseOrder)loaded.Order!); break;
                    case DraftPage.Academy: OpenService(Facility.Academy); break;
                    case DraftPage.ClinicReview:
                    case DraftPage.AcademyReview: DrawServiceReview((ServiceOrder)loaded.Order!); break;
                    case DraftPage.Sale: OpenSale(draft.Treasures); break;
                    case DraftPage.SaleReview: DrawSaleReview((TreasureSale)loaded.Order!); break;
                    case DraftPage.Market: DrawMarket((MarketOrder)loaded.Order!,draft.Quantity); break;
                    case DraftPage.MarketReview: DrawTrade((MarketOrder)loaded.Order!); break;
                    case DraftPage.Search:
                        investment=draft.Investment;
                        firstOfficer=draft.First;
                        chosenOfficer=draft.Officer;
                        DrawSearch((DomesticOrder)loaded.Order!);
                        break;
                    case DraftPage.Review:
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
                        DrawQuote(draft.Officer,(DomesticOrder)loaded.Order!,visiblePage);
                        if(draft.Focus is 17 or 18)
                            draft=draft with {Focus=buttons.FindIndex(b=>b.Name=="CouncilPage")};
                        break;
                    case DraftPage.Military:
                        Military(draft.Hundreds);
                        if(draft.Focus>=4) draft=draft with {Focus=draft.Focus==4?-1:draft.Focus-1};
                        break;
                    case DraftPage.Allocate:
                        requested=draft.Hundreds;
                        recruitment=(RecruitOrder)loaded.Order!;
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
                        else DrawTransfer((TransferOrder)loaded.Order!);
                        break;
                    case DraftPage.Target when draft.Destination<0: ShowMap(selectedCity,true); break;
                    case DraftPage.Target:
                    case DraftPage.March:
                    case DraftPage.Supplies:
                    case DraftPage.MarchReview:
                        (marchTarget,commander,marchGold,marchRice)=(draft.Destination,draft.Officer,draft.Gold,draft.Rice);
                        marchRows.Clear();
                        marchRows.UnionWith(draft.Rows);
                        if(draft.Page==DraftPage.Target)
                        {
                            var ram=session.Memory(0);
                            var cities=City.ReadOpening(Rom,ram);
                            if((uint)marchTarget<cities.Length && MarchTarget(cities[marchTarget],cities[selectedCity],ram) &&
                               (marchRows.Count==0?commander==-1:marchRows.Contains(commander))) RetargetMarch();
                            else ShowMap(selectedCity,true);
                        }
                        else if(draft.Page==DraftPage.MarchReview)
                        {
                            DrawMarch((ExpeditionOrder)loaded.Order!);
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
                        break;
                }
                if (draft.Focus>=0 && draft.Focus<buttons.Count && !buttons[draft.Focus].Disabled)
                    buttons[draft.Focus].GrabFocus();
                return;
            }
            switch(session!.Context.Scene)
            {
                case PlayScene.Selection: Pick(); break;
                case PlayScene.Map: ShowMap(session.Context.City); break;
                case PlayScene.CityReport: ShowCityReport(); break;
                case PlayScene.DefenseReport: ShowDefenseReport(); break;
                case PlayScene.Regroup: ShowRegroup(); break;
                case PlayScene.Succession: ShowSuccession(); break;
                case PlayScene.Unified: ShowUnification(); break;
                case PlayScene.Realm: ShowMap(); break;
                case PlayScene.Defense:
                case PlayScene.Battle: selectedCity=session.Context.City; ShowBattle(); break;
                default: throw new InvalidDataException("该快照没有可用的游戏界面。");
            }
        }
        finally { seekOnLoad=false; savedMusic=null; }
    }

    bool ProgressInput(InputEvent e)
    {
        if (archive!=null && (e.IsActionPressed("ui_cancel") ||
            e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true}))
        {
            if(overlay==Overlay.Backups) OpenArchive();
            else if(overlay==Overlay.Guide) ExitGuide();
            else if (overlay is Overlay.Menu or Overlay.ReportQuit or Overlay.Exit or Overlay.BattleReport) CloseArchive(); else OpenMenu();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (e is InputEventKey {Keycode:Key.Tab,Pressed:true,Echo:false}
            or InputEventJoypadButton {ButtonIndex:JoyButton.Start,Pressed:true})
        {
            if (archive!=null) CloseArchive(); else OpenMenu();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (e is InputEventKey {Pressed:true,Echo:false} key && key.Keycode is Key.F5 or Key.F8 or Key.F9)
        {
            GetViewport().SetInputAsHandled();
            if(archive!=null && overlay is Overlay.Backups or Overlay.Exit) return true;
            if (key.Keycode==Key.F5) Safe(Save);
            if (key.Keycode==Key.F8) Safe(Rewind);
            if (key.Keycode==Key.F9) Safe(LoadSlot);
            return true;
        }
        return archive!=null;
    }
}
