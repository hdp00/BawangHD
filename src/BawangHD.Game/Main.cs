using Godot;
using System;
using System.IO;
using System.Collections.Generic;
using BawangHD;

public partial class Main : Control
{
    enum Page { Title, Pick, Realm, Map, Order, Review, Military, Allocate, Dispatch, DispatchReview,
        Target, March, MarchReview, Battle, Record, Search, Market, MarketReview, Roster, CityReport, DefenseReport, Regroup, Succession,
        Reward, RewardReview, Service, ServiceReview, Sale, SaleReview, Armory, Wares, Purchase,
        Appoint, ScoutMap, ScoutReport, Unified, Diplomacy, AllianceReview, AllianceTerms,
        SchemeMap, SchemeTarget, SchemeAgent, SchemeReview, MonthAdvance, Round, CityIntel }
    Page page;
    NesSession? session;
    Opening? opening;
    Control panel = null!;
    Label status = null!;
    readonly List<Button> buttons = new();
    readonly SystemFont brush = new() { FontNames = ["KaiTi", "楷体", "STKaiti", "Microsoft YaHei"] };
    readonly SystemFont body = new() { FontNames = ["Microsoft YaHei", "微软雅黑", "SimHei"] };
    readonly Color gold = new("f1cd89"), ivory = new("fff5dc"), muted = new("cad7dc");
    bool smoke;
    int lastController=-1;
    Label? controllerNotice;
    int slot;
    string? archiveTestDirectory;
    string FileFor(int index)=>archiveTestDirectory!=null ? Path.Combine(archiveTestDirectory,$"slot{index}.bwh") :
        ProjectSettings.GlobalizePath($"user://saves/slot{index}.bwh");
    string SlotPath=>Path.Combine(Path.GetDirectoryName(FileFor(0))!,"quick.bwh");
    string? dataRoot;
    string BaseDir=>dataRoot??=ResolveDataRoot();

    static string ResolveDataRoot()
    {
        if(OS.HasFeature("editor")) return Path.GetFullPath("../..",ProjectSettings.GlobalizePath("res://"));
        var binary=Path.GetDirectoryName(OS.GetExecutablePath())!;
        // A private local installation is self-contained. Never mix its files
        // with another installation if one of its runtime assets is missing.
        var installed=Path.Combine(binary,"本机资料");
        return Directory.Exists(installed)?installed:Path.GetFullPath("../..",binary);
    }

    public override void _Ready()
    {
        foreach (var (action, button) in new[] {
            ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B),
            ("ui_left", JoyButton.DpadLeft), ("ui_right", JoyButton.DpadRight),
            ("ui_up", JoyButton.DpadUp), ("ui_down", JoyButton.DpadDown) })
        {
            var input = new InputEventJoypadButton { Device = -1, ButtonIndex = button };
            if (!InputMap.ActionHasEvent(action, input)) InputMap.ActionAddEvent(action, input);
        }
        var args=OS.GetCmdlineUserArgs();
        smoke=Array.Exists(args,a=>a.EndsWith("-test") || a is "--preview" or "--smoke");
        if(smoke)
        {
            const string prefix="--check-run=";
            string? token=Array.Find(args,a=>a.StartsWith(prefix,StringComparison.Ordinal))?[prefix.Length..];
            bool pairedLoad=Array.Exists(args,a=>a is "--battle-load-test" or "--draft-load-test");
            if(token==null ? pairedLoad : !Guid.TryParseExact(token,"N",out _))
            {
                GD.PrintErr("Use --check-run=<GUID N> for paired save/load checks.");
                GetTree().Quit(1);
                return;
            }
            archiveTestDirectory=Path.Combine(BaseDir,"local","test","check-"+(token??Guid.NewGuid().ToString("N")));
        }
        var bg = new TextureRect { Texture = GD.Load<Texture2D>("res://art/title.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = new(1920,1080), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(bg);
        panel = new Control { Size = new(1920,1080) };
        AddChild(panel);
        SetupSound(smoke);
        if(!smoke) ApplyDisplay(false);
        Input.JoyConnectionChanged+=ControllerChanged;
        GetTree().AutoAcceptQuit=false;
        GetWindow().CloseRequested+=RequestExit;
        GetWindow().FocusExited+=PauseWhenUnfocused;
        Title();
        if (Array.Exists(args,a=>a=="--guide-input-test")) { TestGuide(); return; }
        if (Array.Exists(args,a=>a=="--display-input-test")) { TestDrafts(false,displayCheck:true); return; }
        if (Array.Exists(args,a=>a=="--portraits-input-test")) { CheckPortraits(); return; }
        if (Array.Exists(args,a=>a=="--backups-input-test")) { TestDrafts(false,backupCheck:true); return; }
        if (Array.Exists(args,a=>a=="--suspend-input-test")) { TestDrafts(false,suspendCheck:true); return; }
        if (Array.Exists(args,a=>a=="--day-input-test")) { TestDrafts(false,dayCheck:true); return; }
        if (Array.Exists(args,a=>a=="--stability-input-test")) { TestDrafts(false,stability:true); return; }
        if (Array.Exists(args,a=>a=="--input-test")) { TestInputs(); return; }
        if (Array.Exists(args,a=>a=="--roster-input-test")) { TestDrafts(false,roster:true); return; }
        if (Array.Exists(args,a=>a=="--dispatch-input-test")) { TestDrafts(false,dispatch:true); return; }
        if (Array.Exists(args,a=>a=="--reward-input-test")) { TestDrafts(false,rewards:true); return; }
        if (Array.Exists(args,a=>a=="--facility-input-test")) { TestDrafts(false,facilities:true); return; }
        if (Array.Exists(args,a=>a=="--armory-input-test")) { TestDrafts(false,armory:true); return; }
        if (Array.Exists(args,a=>a=="--search-input-test")) { TestDrafts(false,search:true); return; }
        if (Array.Exists(args,a=>a=="--civic-input-test")) { TestDrafts(false,civic:true); return; }
        if (Array.Exists(args,a=>a=="--mouse-input-test")) { TestDrafts(false,mouseCheck:true); return; }
        if (Array.Exists(args,a=>a=="--sortie-input-test")) { TestDrafts(false,sortie:true); return; }
        if (Array.Exists(args,a=>a=="--recruitment-input-test")) { TestDrafts(false,recruit:true); return; }
        if (Array.Exists(args,a=>a=="--ending-input-test")) { TestDrafts(false,ending:true); return; }
        if (Array.Exists(args,a=>a=="--finale-input-test")) { TestDrafts(false,finale:true); return; }
        if (Array.Exists(args,a=>a=="--alliance-input-test")) { TestDrafts(false,alliances:true); return; }
        if (Array.Exists(args,a=>a=="--scheme-input-test")) { TestDrafts(false,schemes:true); return; }
        if (Array.Exists(args,a=>a=="--mission-input-test")) { TestDrafts(false,missions:true); return; }
        if (Array.Exists(args,a=>a=="--arts-input-test")) { TestDrafts(false,arts:true); return; }
        if (Array.Exists(args,a=>a=="--clasharts-input-test")) { TestDrafts(false,clashArts:true); return; }
        if (Array.Exists(args,a=>a=="--challenge-input-test")) { TestDrafts(false,challenge:true); return; }
        if (Array.Exists(args,a=>a=="--offer-input-test")) { TestDrafts(false,challenge:true); return; }
        if (Array.Exists(args,a=>a=="--fire-input-test")) { TestDrafts(false,fire:true); return; }
        if (Array.Exists(args,a=>a=="--month-input-test")) { TestDrafts(false,monthCheck:true); return; }
        if (Array.Exists(args,a=>a=="--handoff-input-test")) { TestDrafts(false,handoffCheck:true); return; }
        if (Array.Exists(args,a=>a=="--aftermath-input-test")) { TestDrafts(false,aftermathCheck:true); return; }
        if (Array.Exists(args,a=>a=="--round-input-test")) { TestDrafts(false,roundCheck:true); return; }
        if (Array.Exists(args,a=>a=="--personnel-input-test")) { TestDrafts(false,personnel:true); return; }
        if (Array.Exists(args,a=>a=="--spoils-input-test")) { TestDrafts(false,spoils:true); return; }
        if (Array.Exists(args,a=>a=="--garrison-input-test")) { TestDrafts(false,garrison:true); return; }
        if (Array.Exists(args,a=>a=="--village-input-test")) { TestDrafts(false,village:true); return; }
        if (Array.Exists(args,a=>a=="--march-input-test")) { TestDrafts(false,marchOnly:true); return; }
        if (Array.Exists(args,a=>a=="--promotion-input-test")) { TestDrafts(false,promotion:true); return; }
        if (Array.Exists(args,a=>a=="--loss-input-test")) { TestDrafts(false,loss:true); return; }
        if (Array.Exists(args,a=>a=="--market-input-test")) { TestDrafts(false,true); return; }
        if (Array.Exists(args,a=>a=="--campaign-input-test")) { TestDrafts(false,campaign:true); return; }
        if (Array.Exists(args,a=>a=="--defense-input-test")) { TestDrafts(false,defense:true); return; }
        if (Array.Exists(args,a=>a is "--draft-save-test" or "--draft-load-test"))
        {
            TestDrafts(Array.Exists(args,a=>a=="--draft-load-test"));
            return;
        }
        string? scenario=Array.Find(args,a=>a is "--duel-input-test" or "--tactic-input-test" or "--retreat-input-test" or "--incoming-input-test" or "--siege-input-test" or "--routes-input-test" or "--deployment-input-test" or "--melee-input-test");
        if (scenario!=null)
        {
            slot=1;
            TestBattleInputs(false,scenario);
            return;
        }
        if (Array.Exists(args,a=>a is "--battle-input-test" or "--battle-load-test"))
        {
            slot=2;
            TestBattleInputs(Array.Exists(args,a=>a=="--battle-load-test"));
            return;
        }
        if (Array.Exists(args,a=>a=="--atlas-test")) { Preview(true); return; }
        if (Array.Exists(args,a=>a=="--preview")) { Preview(); return; }
        if (Array.Exists(args,a=>a=="--startup-test")) CheckOpening(bg,true);
        else if (Array.Exists(args,a=>a=="--smoke")) CheckOpening(bg);
    }

    async void CheckOpening(TextureRect bg,bool startupOnly=false)
    {
        try
        {
            // Let queued audio starts and frees run between simulated user actions.
            var tree=GetTree();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            if (bg.Texture == null) throw new IOException("标题画面未导入");
            Start();
            Choose(5);
            if (opening!.Cursor != 5) throw new InvalidDataException();
            if(startupOnly)
            {
                Confirm();
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                if(page!=Page.Map || selectedCity!=26 || opening.CampaignRuler!=5 ||
                    GetViewport().GuiGetFocusOwner() is not Button {Text:"内政"})
                    throw new InvalidDataException("开局地图或焦点错误。");
                GD.Print("BWH_STARTUP_OK title / select / map");
                Finish();
                return;
            }
            Save();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Choose(0);
            LoadSlot();
            if (opening!.Cursor != 5) throw new InvalidDataException();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Confirm();
            Save();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Title();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            LoadSlot();
            if (page != Page.Map || opening!.CampaignRuler != 5 || selectedCity!=26) throw new InvalidDataException();
            var snapshot=session!.Memory();
            ShowMap();
            if (page!=Page.Map || buttons.Count<30 || !snapshot.AsSpan().SequenceEqual(session.Memory()))
                throw new InvalidDataException("地图载入失败。");
            ShowMap(27);
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Save();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Title();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            LoadSlot();
            if (page!=Page.Map || selectedCity!=27 || opening!.CampaignRuler!=5)
                throw new InvalidDataException("未恢复已选择的城池。");
            Title();
            Start();
            Save();
            int[] capitals=[2,11,20,4,6,26,12];
            void CheckArt(Control root,int size,int expected)
            {
                int count=0;
                foreach(var child in root.GetChildren())
                    if(child is TextureRect art && (art.Material!=null || art.Texture is AtlasTexture))
                    {
                        if(art.Texture==null || art.Size!=new Vector2(size,size) || art.MouseFilter!=MouseFilterEnum.Ignore)
                            throw new InvalidDataException("图标尺寸或点击区域异常。");
                        count++;
                    }
                if(count!=expected) throw new InvalidDataException("头像或图标数量不符。");
            }
            for(int i=0;i<capitals.Length;i++)
            {
                LoadSlot();
                Choose(i);
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                int portraits=0;
                foreach(var child in panel.GetChildren())
                    if(child is TextureRect face && face.Texture is AtlasTexture)
                    {
                        if(face.Texture is not AtlasTexture {Atlas:not null} || face.Size.X!=face.Size.Y ||
                            face.Size.X is not (64 or 139)) throw new InvalidDataException("选将头像布局异常。");
                        portraits++;
                    }
                if(portraits!=8) throw new InvalidDataException("选将头像不全。");
                Confirm();
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                CheckArt(panel,113,1);
                foreach(var button in buttons)
                    if(button.Text is "内政" or "设施" or "军备" or "驻将" or "调度" or "出征")
                        CheckArt(button,41,1);
                if(page!=Page.Map || selectedCity!=capitals[i] || opening!.CampaignRuler!=i ||
                   GetViewport().GuiGetFocusOwner() is not Button {Text:"内政"})
                    throw new InvalidDataException($"君主 {i} 开局定位或焦点错误，当前城市 {selectedCity}。");
            }
            var cities=City.ReadOpening(Rom,session!.Memory(0));
            int edges=0;
            foreach(var a in cities)
                foreach(var b in cities)
                    if(Adjacent(a.Id,b.Id))
                    {
                        if(a.Id==b.Id || !Adjacent(b.Id,a.Id)) throw new InvalidDataException("相邻城市校验失败。");
                        edges++;
                    }
            if(edges!=128 || !Adjacent(11,4) || Adjacent(11,2)) throw new InvalidDataException($"城池通路数 {edges}");
            GD.Print("BWH_SMOKE_OK title / select / restore / campaign / reload / seven capitals");
            Finish();
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }

    async void Preview(bool atlas=false)
    {
        try
        {
            byte[]? approach=null;
            foreach (string name in new[] { "title", "pick", "realm", "map", "month", "orders", "review", "archive", "result", "military", "allocate", "search", "hire",
                "market", "trade", "transport", "move", "target", "march", "supplies", "marchReview", "arrival", "deploy", "battle", "pause", "tactics", "tacticAim", "tacticResult", "retreat", "returnMap", "incoming", "response", "enemyTactic", "enemyResult", "victory", "captured", "aim", "formation", "ordersBattle", "clash", "duel", "strike" })
            {
                if (name == "pick") { Start(); if(atlas) Choose(2); }
                if (name == "realm") { Confirm(); Realm(); }
                if (name == "map") ShowMap();
                if (atlas && name=="result")
                {
                    CloseArchive();
                    CancelQuote();
                    ShowMap(selectedCity,true);
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(Path.Combine(BaseDir,"local/target.png"));
                    break;
                }
                if (name == "month") ReviewMonth();
                if (name == "orders") Orders();
                if (name == "review") Quote(0);
                if (name == "archive") { if(atlas) OpenMenu(); else OpenArchive(); }
                if (name == "result") { CloseArchive(); ExecuteOrder(); }
                if (name == "military") Military();
                if (name == "allocate") PrepareRecruitment();
                if (name == "search") { Title(); Start(); Confirm(); ShowMap(2); Orders(Investment.Search); Quote(1); ExecuteOrder(); }
                if (name == "hire") { Title(); Start(); Choose(2); Confirm(); ShowMap(20); Orders(Investment.Search); Quote(0); ExecuteOrder(); }
                if (name == "market") { Title(); Start(); Confirm(); ShowMap(2); OpenMarket(false,100); }
                if (name == "trade") ReviewTrade();
                if (name == "transport") { Title(); Start(); Choose(1); Confirm(); ShowMap(); BeginDispatch(); }
                if (name == "move") { relocate=true; movingRows.Add(1); Dispatch(); }
                if (name == "target") ShowMap(11,true);
                if (name == "march") { BeginMarch(4); marchRows.UnionWith([1,2]); commander=1; MarchRoster(); }
                if (name == "supplies") { marchGold=10; marchRice=100; MarchRoster(2*commander); }
                if (name == "marchReview") ReviewMarch();
                if (name == "arrival") ExecuteMarch();
                if (name == "deploy") PrimaryBattle();
                if (name == "battle") { PrimaryBattle(); PrimaryBattle(); PrimaryBattle(); PrimaryBattle(); MoveCursor(Pad.Right); }
                if (name == "pause") PauseBattle();
                if (name == "tactics")
                {
                    CloseArchive();
                    var b=Battle;
                    b.Nudge(Pad.Right);
                    b.Nudge(Pad.Up);
                    b.FinishMove();
                    b.Select();
                    b.PrepareEndDay();
                    b.ConfirmEndDay();
                    b.PointAt(13,17);
                    b.Select();
                    b.StartMove();
                    b.Nudge(Pad.Up);
                    b.Nudge(Pad.Up);
                    b.FinishMove();
                    b.Select();
                    approach=SaveSlot.Pack(session!);
                    b.OpenTactics();
                    ShowBattle();
                }
                if (name == "tacticAim") { Battle.AimTactic(); Battle.PointAt(13,13); ShowBattle(); }
                if (name == "tacticResult") { Battle.TargetTactic(); Battle.ResolveTactic(); ShowBattle(); }
                if (name == "retreat")
                {
                    SaveSlot.Load(session!,approach!);
                    Battle.CancelCommand(); Battle.PointAt(2,16); Battle.Select(); Battle.OpenRetreatRoutes(Rom); ShowBattle();
                }
                if (name == "returnMap") PrimaryBattle();
                if (name == "incoming")
                {
                    SaveSlot.Load(session!,approach!);
                    AdvanceToDefense(Battle);
                    ShowBattle();
                }
                if (name == "response")
                {
                    Battle.Respond(); Battle.ConfirmFormation(); Battle.ChangeOrder(Pad.Left);
                    Battle.FightRound(); ShowBattle();
                }
                if (name == "enemyTactic")
                {
                    SaveSlot.Load(session!,approach!);
                    ApproachFort(Battle); ShowBattle();
                }
                if (name == "enemyResult") { Battle.ContinueEnemyTactic(); ShowBattle(); }
                if (name == "victory")
                {
                    for(int i=0;i<5;i++) Battle.ContinueEnemyTactic();
                    FightForJizhou(Battle); ShowBattle();
                }
                if (name == "captured") PrimaryBattle();
                if (name == "aim")
                {
                    SaveSlot.Load(session!,approach!);
                    var b=Battle;
                    b.Aim();
                    b.PointAt(13,13);
                    ShowBattle();
                }
                if (name == "formation") { Battle.Engage(); Battle.EnterFormation(); ShowBattle(); }
                if (name == "ordersBattle") { Battle.ConfirmFormation(); ShowBattle(); }
                if (name == "clash") { Battle.FightRound(); ShowBattle(); }
                if (name == "duel")
                {
                    for(int i=0;i<4;i++) Battle.FightRound();
                    Battle.ContinueDuel(); Battle.ContinueDuel(); ShowBattle();
                }
                if (name == "strike") { Battle.ContinueDuel(); ShowBattle(); }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var picture = GetViewport().GetTexture().GetImage();
                if (picture.SavePng(Path.Combine(BaseDir,"local",name+".png")) != Error.Ok)
                    throw new IOException("截图失败。");
            }
            Finish();
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }

    ColorRect Box(int x, int y, int w, int h, string color)
    {
        var rect=new ColorRect { Position = new(x,y), Size = new(w,h), Color = new(color), MouseFilter = MouseFilterEnum.Ignore };
        panel.AddChild(rect);
        return rect;
    }

    Label TextAt(string text, int x, int y, int size, Color color, bool ink = false)
    {
        var label = new Label { Text = text, Position = new(x,y), MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", ink ? brush : body);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new Color("030811b0"));
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        panel.AddChild(label);
        return label;
    }

    Button ActionAt(string text, int x, int y, int w, Action action, bool primary = false, int h = 68)
    {
        var b = new Button { Text = text, Position = new(x,y), Size = new(w,h), MouseDefaultCursorShape = CursorShape.PointingHand };
        bool heading=page is Page.Title or Page.Pick;
        b.AddThemeFontOverride("font", heading?brush:body);
        // The narrowest existing actions are sized for a compact calligraphic face.
        b.AddThemeFontSizeOverride("font_size", heading?32:28);
        StyleAction(b,primary);
        b.Pressed += () => { if (b!=musicButton && b!=soundButton) PlayEffect(Effect.Select); Safe(action); };
        panel.AddChild(b);
        buttons.Add(b);
        return b;
    }

    void Safe(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            GD.PrintErr(e.ToString());
            Title();
            status.Text = "操作已停止  ·  " + e.Message;
        }
    }

    void Reset(Page next)
    {
        viewGeneration++;
        ResetFlags();
        page = next;
        startCampaign=null;
        musicButton=soundButton=null;
        MusicForPage();
        foreach (Node child in panel.GetChildren()) { panel.RemoveChild(child); child.QueueFree(); }
        buttons.Clear();
        if(page is Page.Pick or Page.Realm or Page.Roster) Band(0,0,1920,1080,"182e3a","0a1621",true);
        else if(page!=Page.Title)
        {
            Band(0,0,1020,1080,"162d3afc","07131dfd",true);
            Box(0,0,1020,6,"b9a16c");
            Band(80,948,904,118,"1c3443","12243000");
            Box(80,948,5,118,"caa565");
        }
        if(page is not (Page.Map or Page.Target or Page.Battle or Page.Round or Page.Title or Page.Pick or Page.Realm or Page.Regroup or
            Page.Roster or Page.ScoutMap or Page.SchemeMap or Page.ScoutReport or Page.CityIntel or Page.Unified or Page.DefenseReport)) CommandMap();
        status = TextAt("", 104, 970, 23, gold);
        if(page==Page.Title) TextAt("1.5 单人版",1710,1000,22,ivory);
        else if (page is not (Page.Map or Page.Target or Page.Battle or Page.Round or Page.Regroup or Page.Roster or Page.ScoutMap or Page.SchemeMap or Page.ScoutReport or Page.CityIntel or Page.Unified or Page.DefenseReport)) MenuButton(1694,40,150);
    }

    void Title()
    {
        StopPhrase();
        ClearRound();
        rosterRow=-1;
        CloseArchive();
        history.Clear();
        battleRecord=null;
        dispatched=[];
        recordOrder?.Dispose();
        recordOrder=null;
        queuedHandoff=null;
        CancelQuote();
        session?.Dispose();
        session = null;
        opening = null;
        Reset(Page.Title);
        TextAt("三   国   志    ·    贰", 140, 148, 32, gold, true);
        TextAt("霸王的大陆", 116, 209, 118, ivory, true);
        Box(135,380,516,2,"bf965ab0");
        Box(669,353,58,58,"982e22");
        TextAt("HD",679,362,27,ivory);
        ActionAt("开 始 游 戏",140,485,418,Start,true,80).GrabFocus();
        ActionAt("系 统 菜 单",140,586,418,OpenMenu,false,80);
        ActionAt("退 出 游 戏",140,687,418,Finish,false,80);
        status.Text = "方向键 / 左摇杆选择　　回车 / A 确认　　Tab / Start 打开菜单";
    }

    void Open()
    {
        session?.Dispose();
        session = new NesSession(Path.Combine(BaseDir,".tools/fceumm/fceumm_libretro.dll"), Path.Combine(BaseDir,"local/game.nes"),captureMedia:false);
        // Direct fixture builders issue several commands sequentially with no UI loop.
        if(!smoke || Array.Exists(OS.GetCmdlineUserArgs(),a=>a is "--handoff-input-test" or "--aftermath-input-test"))
            session.OnHandoff=order=>queuedHandoff=order;
        opening = new Opening(session);
    }

    void Start() { Open(); opening!.NewGame(); Pick(); }

    Button? startCampaign;

    // HD labels for the three native settings, in the same order as 6F02.
    static readonly string[] DifficultyNames=["轻松","标准","困难"];

    void ChangeSetting(int setting)
    {
        if(opening!.Setting==setting) return;
        int target=opening.Cursor;
        Open();
        opening!.NewGame(setting);
        opening.Select(target);
        Pick(true);
    }

    void Pick(bool focusSetting=false)
    {
        var ram=session!.Memory(0);
        var rulers=Opening.Roster(ram);
        int n=opening!.Cursor;
        Reset(Page.Pick);
        Territory(n,true);
        TextAt("群 雄 逐 鹿　 /　 189 年",104,62,27,gold);
        TextAt("选择君主",98,112,66,ivory,true);
        for(int i=0;i<7;i++)
        {
            int index=i;
            int x=104+i%2*243,y=246+i/2*95;
            var b=ActionAt(rulers[i].Name,x,y,222,()=>Choose(index),i==n,80);
            Box(x+6,y+8,6,64,Banner[i]);
            Portrait(rulers[i].Name,x+18,y+8,64);
            LeaveIconSpace(b,78);
            if(i==n) b.GrabFocus();
        }
        var r=rulers[n];
        TextAt(r.Name+"　　"+r.Troops+" 兵",700,874,35,ivory,true);
        int j=0;
        foreach(var (name,value) in new[]{("体力",r.Health),("武力",r.Force),("智力",r.Intellect),("德行",r.Virtue)})
        {
            int x=1050+j++*211;
            TextAt($"{name}　{value}",x,874,25,ivory);
            Meter(x,927,171,value,100,"e5b669");
        }
        var cities=City.ReadOpening(Rom,ram);
        var capital=cities[Home(cities,ram,n)];
        int difficulty=opening.Setting;
        var forecast=SeasonalIncome.Forecast(Rom,capital,difficulty);
        TextAt("战役难度",104,634,28,gold,true);
        TextAt("影响收成和敌军施计",346,639,22,muted);
        for(int i=0;i<DifficultyNames.Length;i++)
        {
            int index=i;
            var button=ActionAt(DifficultyNames[i],104+159*i,696,147,()=>ChangeSetting(index),i==difficulty,68);
            button.AddThemeFontSizeOverride("font_size",29);
            if(i==difficulty)
            {
                Box(121+159*i,756,113,3,"edc47d");
                if(focusSetting) button.GrabFocus();
            }
            var preview=SeasonalIncome.Forecast(Rom,capital,i);
            button.TooltipText=$"{capital.Name}预计收金 {preview.Gold.Added:N0}，收米 {preview.Rice.Added:N0}。切换难度保留当前君主。";
        }
        startCampaign=ActionAt("以"+r.Name+"开局",104,807,465,Confirm,true,80);
        ActionAt("返回标题",104,907,465,Title);
        TextAt($"{capital.Name}预计入库",700,973,25,muted);
        TextAt($"四月收金　{forecast.Gold.Added:N0}　　 十月收米　{forecast.Rice.Added:N0}",1050,970,28,gold);
        status.Position=new(104,1005);
        status.Text="选择君主和难度，再确认开局。";
    }

    void Choose(int target)
    {
        if(target==opening!.Cursor) { startCampaign!.GrabFocus(); return; }
        opening.Select(target);
        Pick();
    }

    void Confirm()
    {
        opening!.Confirm();
        observedMonth=0;
        defenseArrival=-1;
        var ram=session!.Memory(0);
        ShowMap(Home(City.ReadOpening(Rom,ram),ram,opening.CampaignRuler));
    }

    void Realm()
    {
        var roster=Opening.Roster(session!.Memory(0));
        int player=opening!.CampaignRuler;
        Reset(Page.Realm);
        Territory(player,false);
        TextAt("天下形势",93,125,62,ivory,true);
        TextAt("势力　　　　 城池　　　君主兵力",100,249,25,gold);
        for(int i=0;i<7;i++)
        {
            int y=315+i*64;
            if(i==player) Box(78,y-9,524,57,"374535");
            Box(92,y,10,37,Banner[i]);
            TextAt(roster[i].Name,120,y,29,ivory,true);
            TextAt(roster[i].Cities.ToString(),310,y,27,gold);
            TextAt(i==player?roster[i].Troops.ToString():"—",465,y,27,ivory);
        }
        ActionAt("返回地图",92,835,452,()=>ShowMap(selectedCity),true,79).GrabFocus();
        status.Text="高亮为本军。选城可查看城况、物资与驻将，不消耗命令书。";
    }

    void PauseWhenUnfocused()
    {
        if(!smoke && session!=null && archive==null &&
           (page is Page.MonthAdvance or Page.Round || page==Page.Battle && (enemyBriefingRunning || duelStage!=null)))
            OpenMenu();
    }

    void ControllerChanged(long device,bool connected)
    {
        sticks.Remove((int)device);
        if(connected)
        {
            if(archive!=null && overlay==Overlay.Menu && IsInstanceValid(controllerNotice))
                controllerNotice!.Text="已连接手柄，请选择继续游戏。";
            return;
        }
        if(device!=lastController || lastController<0) return;
        lastController=-1;
        if(session==null || archive!=null || page==Page.Title) return;
        OpenMenu();
        controllerNotice=TextAt("手柄已断开，可改用鼠标或键盘。",640,248,25,ivory);
    }

    // One step per tilt, even if a device sends dozens of intermediate readings.
    readonly Dictionary<int,(Vector2 Direction,bool Held)> sticks=new();
    void NavigateStick(InputEventJoypadMotion motion)
    {
        var (v,held)=sticks.GetValueOrDefault(motion.Device);
        if(motion.Axis==JoyAxis.LeftX) v.X=motion.AxisValue;
        else v.Y=motion.AxisValue;
        float magnitude=Math.Max(Math.Abs(v.X),Math.Abs(v.Y));
        sticks[motion.Device]=(v,held?magnitude>.34f:magnitude>=.65f);
        if(held || magnitude<.65f) return;
        var direction=Math.Abs(v.X)>Math.Abs(v.Y)
            ? v.X>0?JoyButton.DpadRight:JoyButton.DpadLeft
            : v.Y>0?JoyButton.DpadDown:JoyButton.DpadUp;
        foreach(bool down in new[]{true,false})
            GetViewport().PushInput(new InputEventJoypadButton { Device=motion.Device,ButtonIndex=direction,Pressed=down },true);
    }

    public override void _Input(InputEvent e)
    {
        if(SuppressSecondClick(e)) { GetViewport().SetInputAsHandled(); return; }
        if(e is InputEventJoypadMotion {Axis:JoyAxis.LeftX or JoyAxis.LeftY} axis)
        {
            if(amountHandler==null) NavigateStick(axis);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(e is InputEventJoypadButton {Pressed:true}) lastController=e.Device;
        else if(e is InputEventKey {Pressed:true} or InputEventMouseButton {Pressed:true}) lastController=-1;
        if(archive==null && AmountInput(e)) return;
        if(archive==null && page is Page.Order or Page.Review && CouncilWheel(e)) { GetViewport().SetInputAsHandled(); return; }
        if(e is InputEventKey {Keycode:Key.F11,Pressed:true,Echo:false})
        {
            GetViewport().SetInputAsHandled();
            ToggleFullscreen();
            return;
        }
        if(e is InputEventKey {Keycode:Key.F1,Pressed:true,Echo:false})
        {
            GetViewport().SetInputAsHandled();
            if(archive==null || overlay==Overlay.Menu) OpenGuide();
            else if(overlay==Overlay.Guide) ExitGuide();
            return;
        }
        if(archive!=null && overlay==Overlay.Guide && GuideInput(e)) return;
        if (e is InputEventKey { Keycode:Key.M, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Back, Pressed:true })
        {
            soundMuted=!soundMuted;
            SetLevels(true);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (ProgressInput(e)) return;
        if(e is InputEventKey {Keycode:Key.V,Pressed:true} or
            InputEventJoypadButton {ButtonIndex:JoyButton.RightShoulder,Pressed:true} &&
            page is Page.Battle or Page.Round && panel.GetNodeOrNull<Button>("ContinuousOrders") is {} toggle)
        {
            GetViewport().SetInputAsHandled();
            if(!e.IsEcho()) toggle.EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (page==Page.Round && archive==null && activeRound is {EndingDay:false} &&
            e is InputEventKey {Keycode:Key.Space,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.Y,Pressed:true})
        {
            GetViewport().SetInputAsHandled();
            if(!e.IsEcho()) RequestNewOrders();
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.Q or Key.R, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.LeftShoulder or JoyButton.RightShoulder, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            CycleCity(e is InputEventKey { Keycode:Key.Q } or InputEventJoypadButton {ButtonIndex:JoyButton.LeftShoulder} ? -1 : 1);
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.G, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.X, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            Safe(()=>OpenMarket(false));
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.E, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Y, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            Safe(ReviewMonth);
            return;
        }
        if (page==Page.Battle && BattleInput(e)) return;
        if (page!=Page.Title && (e.IsActionPressed("ui_cancel") || e is InputEventMouseButton { ButtonIndex:MouseButton.Right, Pressed:true }))
        {
            GetViewport().SetInputAsHandled();
            PlayEffect(Effect.Back);
            if (page is Page.Review or Page.Search) ReturnFromOrder();
            else if (page==Page.Record) CancelMonth();
            else if (page is Page.MonthAdvance or Page.Round) OpenMenu();
            else if (page is Page.CityReport or Page.DefenseReport or Page.Unified or Page.AllianceTerms) OpenMenu();
            else if (page==Page.Diplomacy) CloseDiplomacy();
            else if (page is Page.SchemeMap or Page.SchemeTarget or Page.SchemeAgent or Page.SchemeReview) BackFromScheme();
            else if (page==Page.AllianceReview) Diplomacy(ally,alliance!.EnvoyRow);
            else if (page==Page.Regroup) BackRegroup();
            else if (page==Page.Succession) BackSuccession();
            else if (page is Page.Market or Page.Sale or Page.Service or Page.Armory) CloseMarket();
            else if (page==Page.Purchase) EditPurchase();
            else if (page==Page.Wares) OpenArmory(shopper);
            else if (page==Page.SaleReview) OpenSale(saleCount);
            else if (page==Page.ServiceReview) OpenService(service,serviceOrder!.Row);
            else if (page==Page.Reward) CloseReward();
            else if (page==Page.RewardReview) EditReward();
            else if (page==Page.MarketReview) OpenMarket(market!.Sell,tradeRice);
            else if (page==Page.Allocate) BackFromAllocation();
            else if (page==Page.DispatchReview) Dispatch();
            else if (page==Page.Roster) ShowMap(selectedCity,focusRoster:true);
            else if (page==Page.Appoint) ShowRoster(rosterRow,7);
            else if (page==Page.ScoutReport) ScoutAgain();
            else if (page==Page.CityIntel) CloseCityIntel();
            else if (page==Page.ScoutMap) EndScouting();
            else if (page==Page.Target) CancelTarget();
            else if (page==Page.MarchReview) BackFromMarchReview();
            else if (page==Page.March) RetargetMarch();
            else if (page==Page.Dispatch) CloseDispatch();
            else if (page is Page.Order or Page.Military or Page.Realm) ShowMap(selectedCity);
            else if (page==Page.Map) OpenMenu();
            else Title();
        }
    }
    public override void _ExitTree()
    {
        Input.JoyConnectionChanged-=ControllerChanged;
        GetWindow().CloseRequested-=RequestExit;
        GetWindow().FocusExited-=PauseWhenUnfocused;
        session?.Dispose();
    }
}
