using Godot;
using BawangHD;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

public partial class Main
{
    const int ChartX=32,ChartY=116;
    readonly TacticalMarshals marshals=new();
    SubViewport? terrainLayer;
    TerrainInk? terrainInk;
    int terrainCity=-1;
    Action? battleNoticeMenu;
    BattleController Battle=>new(session!);
    static readonly string[] GroundNames=["林地","特殊地形","平地","水域","山地","城寨","聚落","聚落","聚落"];
    static string PhaseText(BattlePhase phase)=>phase switch
    {
        BattlePhase.Arrival=>"抵达战场",
        BattlePhase.Deployment=>"布阵",
        BattlePhase.SelectUnit=>"选择部队",
        BattlePhase.Command=>"部队指令",
        BattlePhase.Movement=>"行军",
        BattlePhase.Village=>"战场聚落",
        BattlePhase.Inspection=>"武将资料",
        BattlePhase.Ambush=>"伏兵突袭",
        BattlePhase.DayPromotion=>"武将升级",
        BattlePhase.EndDay=>"结束本日？",
        BattlePhase.Retreat=>"确认撤退？",
        BattlePhase.RetreatChoice=>"选择退路",
        BattlePhase.Tactics=>"选择计策",
        BattlePhase.TacticTarget=>"选择施计目标",
        BattlePhase.TacticReady=>"锁定目标",
        BattlePhase.TacticRejected=>"无法施计",
        BattlePhase.TacticResult=>"施计结果",
        BattlePhase.Target=>"选择攻击目标",
        BattlePhase.Contact=>"两军接战",
        BattlePhase.Incoming=>"敌军进攻",
        BattlePhase.EnemyTactic=>"敌军施计",
        BattlePhase.EnemyTacticResult=>"敌军计策结果",
        BattlePhase.EnemyRetreat=>"敌将撤退",
        BattlePhase.SiegeResult=>"战斗结束",
        BattlePhase.Formation=>"选择阵形",
        BattlePhase.Orders=>"兵种军令",
        BattlePhase.ClashTactics=>"临阵战术",
        BattlePhase.ClashResult=>"战术结果",
        BattlePhase.ClashPause=>"阵中战况",
        BattlePhase.DuelOffer=>"单挑邀战",
        BattlePhase.Withdrawal=>"武将后退",
        BattlePhase.Injury=>"撤离结果",
        BattlePhase.Fallen=>"武将败退",
        BattlePhase.Duel=>"武将单挑",
        _=>throw new ArgumentOutOfRangeException(nameof(phase))
    };

    // Keep one render target alive across formation, duel, pause and load.
    // Only a change of battlefield requires redrawing the terrain.
    BattleTerrain ShowTerrain(int city)
    {
        if(terrainLayer==null)
        {
            var size=new Vector2I(TacticalChart.Cell*BattleTerrain.Width,TacticalChart.Cell*BattleTerrain.Height);
            terrainLayer=new SubViewport {Size=size,Disable3D=true,GuiDisableInput=true,
                RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled};
            AddChild(terrainLayer);
            terrainInk=new TerrainInk {Size=size,TextureFilter=TextureFilterEnum.LinearWithMipmaps,MouseFilter=MouseFilterEnum.Ignore};
            terrainLayer.AddChild(terrainInk);
        }
        if(city!=terrainCity)
        {
            terrainInk!.Land=new BattleTerrain(Rom,city);
            var size=new Vector2I(TacticalChart.Cell*BattleTerrain.Width,TacticalChart.Cell*terrainInk.Land.Rows);
            terrainLayer.Size=size;
            terrainInk.Size=size;
            terrainCity=city;
            terrainInk.QueueRedraw();
            terrainLayer.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        }
        return terrainInk!.Land;
    }

    void ShowBattle()
    {
        var field=Battle.Current;
        ObserveBattle(field);
        DrawBattle(field,PrimaryBattle,PauseBattle);
        AfterBattleShown();
    }

    static string GrainDuration(BattleArmy army,int day)
    {
        if(day>=30) return "限日不扣米";
        if(army.Rice==0) return "已无余粮";
        return army.DaysUntilEmpty switch
        {
            null=>"日耗为零",
            1=>"仅够今日",
            int days=>$"约 {days} 日用量"
        };
    }

    void DrawBattle(Battlefield field,Action proceed,Action menu)
    {
        PrepareEnemyBriefing(field);
        battleNoticeMenu=null;
        duelStage=null;
        villageActions=field.Phase==BattlePhase.Village;
        if (field.Duel!=null) { ShowDuel(field); return; }
        if (field.Phase==BattlePhase.Formation || field.Clash!=null) { ShowClash(field); return; }
        var ram=session!.Memory(0);
        var cities=City.ReadOpening(Rom,ram);
        var rulers=Opening.Roster(ram);
        int city=field.Defense.City;
        var land=ShowTerrain(city);
        bool day=activeRound?.EndingDay==true;
        Reset(day?Page.Round:Page.Battle);
        CommandSurface(1472);
        Band(32,966,1408,114,"162d37","101f29");
        Box(32,966,1408,2,"816a48");
        status.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        status.Size=new(1390,0);
        status.AddThemeFontSizeOverride("font_size",25);
        TextAt(cities[city].Name+"之战",35,19,51,ivory,true);
        TextAt($"第 {field.Day} 日",355,42,26,gold);
        void Header(int x,string role,BattleArmy side,string color)
        {
            Box(x,20,43,43,color);
            TextAt(role,x+9,23,25,ivory,true);
            TextAt(rulers[side.Owner].Name,x+60,17,32,ivory,true);
            TextAt($"{side.Troops:N0} 兵",x+175,25,23,muted);
            TextAt($"米 {side.Rice:N0}　{GrainDuration(side,field.Day)}",x,68,22,
                field.Day<30 && side.DaysUntilEmpty<=2?new Color("ffab83"):muted);
        }
        Header(528,"攻",field.Attack,field.Defending?"9c382c":"235d7b");
        Header(866,"守",field.Defense,field.Defending?"235d7b":"9c382c");
        if(day)
        {
            DrawDay(field,land);
            return;
        }
        bool waiting=field.Defending && field.Phase is BattlePhase.Arrival or BattlePhase.Deployment;
        TextAt(waiting ? "敌军先行" : (field.EnemyTurn ? "敌军机动力　" : "机动力　")+field.Mobility,1215,39,27,gold);
        var (exposed,movementChart,tacticChart)=DrawTacticalMap(field,land,cities,ram);
        TextAt(field.Defending ? $"守卫{cities[city].Name}　·　{cities[field.Attack.City].Name}来攻" : "战 场 军 令",1508,38,24,gold);
        string caption=VillageName(field.Visit?.Service) ??
            (field.Defending && field.Phase==BattlePhase.Arrival ? "敌军来袭" : PhaseText(field.Phase));
        TextAt(caption,1504,84,47,ivory,true);
        var cursor=field.Attack.Units.Concat(field.Defense.Units)
            .FirstOrDefault(u=>u.Placed && u.X==field.CursorX && u.Y==field.CursorY);
        var site=VillageName(VillageVisit.At(Rom,city,field.CursorX,field.CursorY));
        string place=field.CursorX<0 ? "待布阵" : site ?? GroundNames[(int)land[field.CursorX,field.CursorY]];
        TextAt(cursor==null ? place : $"{OfficerName(cursor.Officer)}　{cursor.Troops} 兵　"+
            (field.RetreatChoices.Count>0 ? cities[city].Name : place),1508,160,23,muted);
        Box(1508,217,365,2,"9e754a");
        if(field.Promotion!=null || field.Ambush!=null)
        {
            DrawBattleNotice(field,proceed,menu);
            return;
        }
        if(field.Inspected is {} inspected)
        {
            InspectPanel(field,inspected,ram);
            return;
        }
        if(field.Visit is {} visit)
        {
            VillageControls(field,visit);
            return;
        }
        if (field.Tactic!=null)
        {
            TacticControls(field,land,ram,tacticChart);
            return;
        }
        bool rationCheck=field.Phase==BattlePhase.EndDay && field.Day<30;
        TextAt(rationCheck ? "次日军粮预估" : $"我军　金 {field.Friendly.Gold:N0}　　 米 {field.Friendly.Rice:N0}",1508,245,25,gold);
        if(field.Phase==BattlePhase.RetreatChoice)
        {
            RetreatCities(field,cities);
            return;
        }
        if (field.Phase is BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult)
        {
            EnemyTacticControls(field);
            return;
        }
        bool enemyReport=field.IncomingTarget!=null || field.Phase==BattlePhase.EnemyRetreat;
        if(enemyReport) DrawIncoming(field,cities);
        if(field.Phase==BattlePhase.Retreat)
        {
            DrawRetreatReview(field,cities);
            return;
        }
        var forecast=field.NextRations;
        bool attackerShort=rationCheck && forecast.Result==DefenseOutcome.AttackerOutOfRice;
        bool guardShort=rationCheck && forecast.Result==DefenseOutcome.DefenderOutOfRice;
        if(rationCheck)
        {
            void Stock(int y,string side,BattleArmy army,bool empty)
            {
                Box(1508,y,366,127,army==field.Friendly?"173d53":"542729");
                Box(1508,y,5,127,empty?"ffba47":army==field.Friendly?"72c3db":"ed9876");
                int after=army==field.Attack ? forecast.Attack : forecast.Defense;
                TextAt($"{side}　米 {army.Rice:N0} → {after:N0}",1532,y+5,26,empty?gold:ivory,true);
                TextAt($"兵力 {army.Troops:N0}　　日耗 {army.DailyRice}",1532,y+47,22,muted);
                TextAt($"按当前兵力　{GrainDuration(army,field.Day)}",1532,y+82,21,empty?gold:muted);
            }
            Stock(304,field.Defending?"守军":"我军",field.Friendly,field.Defending?guardShort:attackerShort);
            Stock(450,"敌军",field.Enemy,field.Defending?attackerShort:guardShort);
            TextAt(guardShort?(field.Defending?"我军粮尽将失守":"守军仍可行动"):
                attackerShort?(field.Defending?"敌军将粮尽撤围":"我军粮尽将撤围"):
                exposed?"城寨无人驻守":field.Defending?"次日由敌军先行":"敌军行动后结算",
                1508,624,31,gold,true);
        }
        bool picking=field.Phase is BattlePhase.SelectUnit or BattlePhase.Command;
        bool acting=field.Phase is BattlePhase.Movement or BattlePhase.Target;
        if(acting) DrawEngagement(field,cursor,ram,place);
        if(!enemyReport && !rationCheck && !acting) DrawBattleUnits(field,cursor,ram,picking);
        bool adjacentTarget=field.Enemy.Units.Any(u=>field.CanEngage(u.X,u.Y));
        bool immobilized=field.Phase==BattlePhase.Command && field.UnitEffects[field.ActiveSlot]!=0;
        DrawBattleActions(field,cities,cursor,site,picking,adjacentTarget,immobilized);
        string hint=BattleHint(field,site,adjacentTarget,immobilized,attackerShort,guardShort,exposed);
        status.Position=new Vector2(36,terrainCity==0?1006:981);
        status.Text=hint;
        if(movementChart!=null)
        {
            var label=status;
            movementChart.Preview=info=>
            {
                if(movementChart.IsInsideTree() && label==status && movementChart.GetParent()==panel)
                    label.Text=info.Length==0 ? hint : info;
            };
        }
        status.MoveToFront();
    }

    (bool Exposed,TacticalChart? Movement,TacticalChart? Tactic) DrawTacticalMap(
        Battlefield field,BattleTerrain land,City[] cities,byte[] ram)
    {
        int city=field.Defense.City;
        bool exposed=false;
        TacticalChart? movementChart=null,tacticChart=null;
        string UnitSummary(BattleUnit u)
        {
            bool ours=field.Friendly.Units.Contains(u);
            string squad=(ours?"我军":"敌军")+(u.Slot%10==0?"主将":"部队");
            int health=ram[0x3c0+12*u.Officer];
            return $"{squad}　{OfficerName(u.Officer)}　{u.Troops:N0} 兵　体力 {health}"+EffectLabel(field,u);
        }
        if(field.RetreatChoices.Count>0)
            WithdrawalMap(cities,field.Defense.City,field.RetreatChoices,field.RetreatIndex,
                field.Phase==BattlePhase.RetreatChoice ? i=>BattleAction(b=>b.ReviewRetreat(i)) : null);
        else
        {
            var chart=new TacticalChart
            {
                Position=new(ChartX,ChartY),Size=terrainLayer!.Size,Texture=terrainLayer.GetTexture(),
                Command=field.Phase==BattlePhase.Command,
                UnitAt=(x,y)=>field.Attack.Units.Concat(field.Defense.Units).Any(u=>(u.X,u.Y)==(x,y)),
                Routes=field.Phase==BattlePhase.Movement ||
                    field.Phase==BattlePhase.Command && field.UnitEffects[field.ActiveSlot]==0 ? Battle.Routes() : null,
                Mobility=field.Mobility,
                Deployment=field.Phase is BattlePhase.Arrival or BattlePhase.Deployment ? new DeploymentRoutes(Rom,field) : null,
                Pick=PickCell,ClipContents=true,MouseDefaultCursorShape=CursorShape.Cross
            };
            panel.AddChild(chart);
            if(field.Tactic!=null) tacticChart=chart;
            if(field.Phase is BattlePhase.Command or BattlePhase.Movement or BattlePhase.SelectUnit or BattlePhase.Target or BattlePhase.Deployment)
                movementChart=chart;
            chart.Describe=(x,y)=>
            {
                var u=field.Attack.Units.Concat(field.Defense.Units).FirstOrDefault(t=>t.X==x && t.Y==y);
                string text=VillageName(VillageVisit.At(Rom,city,x,y)) ?? GroundNames[(int)land[x,y]];
                if(chart.Routes?.CanApproach(x,y)==true) text+="　邻敌，已留攻击所需 2 点";
                if(u==null) return text;
                bool enemy=field.Enemy.Units.Contains(u);
                string action=field.Phase switch
                {
                    BattlePhase.SelectUnit=>enemy?"点击查看敌将":"点击选择部队",
                    BattlePhase.Command or BattlePhase.Target when field.CanEngage(x,y)=>"点击选为攻击目标",
                    BattlePhase.Command when enemy=>field.Mobility<2?"攻击需要 2 点机动力":"需要先移到相邻格",
                    BattlePhase.Command when u.Slot!=field.ActiveSlot=>"点击换将",
                    BattlePhase.Movement=>"请先确认落点或取消行军",
                    _=>""
                };
                return $"{text}　"+UnitSummary(u)+(action==""?"":"　"+action);
            };
            VillageMarkers(city);
            exposed=DrawArmies(field,land);
            AddFieldSignal(field);
        }
        return (exposed,movementChart,tacticChart);
    }

    void DrawBattleNotice(Battlefield field,Action proceed,Action menu)
    {
        void Notice(string message)
        {
            battleNoticeMenu=menu;
            ActionAt("继续",1508,722,366,proceed,true,70).GrabFocus();
            ActionAt("战场菜单",1508,914,366,menu,false,66);
            status.Position=new(36,terrainCity==0?1006:981);
            status.Text=message;
            status.MoveToFront();
        }
        if(field.Promotion is {} promoted)
        {
            SignalEvent(Phrase.Promotion);
            string name=OfficerName(promoted.Unit.Officer);
            var growth=promoted.Growth;
            Box(1508,267,366,170,"173d53");
            int left=Portrait(name,1520,282,138)?1673:1535;
            TextAt(name,left,298,37,ivory,true);
            TextAt($"等级 {promoted.Level-1} → {promoted.Level}",left,371,25,gold);
            TextAt($"武力　{growth.PreviousPower} → {growth.Power}",1508,475,31,ivory,true);
            if(promoted.Tactics.Length>0)
            {
                TextAt("新习得计策",1508,556,24,muted);
                TextAt(promoted.Tactics,1508,602,31,gold,true);
            }
            Notice($"第 {field.Day} 日，{name}升至 {promoted.Level} 级。"+(field.Defending?"接下来由敌军行动。":"请继续指挥我军。"));
            return;
        }
        if(field.Ambush is {} ambush)
        {
            var victim=ambush.Target;
            string officer=OfficerName(victim.Officer);
            string source=ambush.Caster==null ? "伏兵" : OfficerName(ambush.Caster.Officer)+"的伏兵";
            TextAt(field.EnemyTurn?"敌军中伏":"我军中伏",1508,270,31,gold,true);
            Box(1508,338,366,151,field.EnemyTurn?"542729":"173d53");
            int left=Portrait(officer,1520,353,120)?1660:1535;
            TextAt(officer,left,358,36,ivory,true);
            TextAt($"损失 {ambush.Loss:N0} 兵",left,420,24,gold);
            TextAt($"剩余　{victim.Troops:N0} 兵",1508,546,29,ivory);
            Notice($"{officer}遭遇{source}，损失 {ambush.Loss:N0} 兵。");
            return;
        }
    }

    void DrawIncoming(Battlefield field,City[] cities)
    {
        void ShowCombatant(BattleUnit unit,int y,bool friendly,string role)
        {
            string name=OfficerName(unit.Officer);
            Box(1508,y,366,139,friendly?"173d53":"542729");
            Box(1508,y,5,139,friendly?"72c3db":"ed9876");
            TextAt(role,1530,y+14,21,gold);
            TextAt(name,1530,y+48,32,ivory,true);
            TextAt($"{unit.Troops:N0} 兵",1530,y+96,22,ivory);
            if(!Portrait(name,1746,y+21,96))
                TextAt($"第 {UnitNumber(field,unit)} 队",1746,y+54,24,muted);
        }
        var attacker=field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);
        ShowCombatant(attacker,312,false,field.IncomingTarget==null?"撤离":"来袭");
        if(field.IncomingTarget is { } defender) ShowCombatant(defender,474,true,"迎战");
        else
        {
            var destination=cities[field.EnemyRetreatCity];
            Box(1508,474,366,139,"1d3744");
            TextAt("退往",1530,490,21,gold);
            TextAt(destination.Name,1530,533,38,ivory,true);
        }
    }

    void DrawRetreatReview(Battlefield field,City[] cities)
    {
        bool all=!field.Defending && field.ActiveSlot==10;
        bool commander=field.Defending && field.ActiveSlot==0;
        var returning=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        Box(1508,317,366,275,"1d3744");
        Box(1508,317,5,275,"bf9454");
        TextAt(commander || all ? "主将撤退" : "本队撤退",1534,340,43,ivory,true);
        var target=cities[field.RetreatChoices[field.RetreatIndex].City];
        string action=target.Owner<0?"进驻空城":"撤回";
        TextAt($"{action}　{target.Name}",1534,422,26,gold);
        TextAt($"{OfficerName(returning.Officer)}　{returning.Troops:N0} 兵",1534,477,25,ivory);
        TextAt(commander ? $"撤退将失去{cities[field.Defense.City].Name}" : all ? "主将撤退将判为战败" : "其余部队继续作战",1534,533,23,gold);
        bool shortage=field.Followers>field.SeatsAfterCommander;
        if(field.Followers>0)
        {
            int seats=field.SeatsAfterCommander;
            TextAt($"余部 {field.Followers} 将　邻城余 {seats} 位",1508,611,25,ivory);
            string note=seats==0?"无空位，余部将失去退路":shortage?
                $"至少 {field.Followers-seats} 将无法安置":"可分批撤往不同城池";
            TextAt(note,1508,652,23,shortage?new Color("ff9d78"):gold);
        }
        ActionAt(commander ? "确认放弃守城" : all ? "确认撤围" : "确认本队撤退",1508,722,366,PrimaryBattle,true,70);
        ActionAt("返回选将",1508,814,366,BackBattle,false,60);
        ActionAt("战场菜单",1508,914,366,PauseBattle,false,66);
        TextAt("Tab　/　手柄 Start",1555,1001,21,muted);
        status.Position=new Vector2(36,terrainCity==0?1006:981);
        status.Text=shortage?"主将撤离后空位不足，未能安置的余部会离队。右键、Esc 或 B 取消。":"确认后立即撤退。右键、Esc 或 B 取消。";
        status.MoveToFront();
    }

    void DrawBattleUnits(Battlefield field,BattleUnit? cursor,byte[] ram,bool picking)
    {
        var units=field.Friendly.Units;
        for(int i=0;i<units.Count;i++)
        {
            var unit=units[i];
            bool compact=units.Count>10;
            int x=1508+192*(i%2),y=(compact?276:309)+(compact?36:62)*(i/2);
            string name=OfficerName(unit.Officer).Replace("武将 ","#");
            var b=ActionAt($"{UnitNumber(field,unit)}  {name}",x,y,174,()=>PickCell(unit.X,unit.Y),
                unit.Slot==field.ActiveSlot || unit==cursor,compact?33:51);
            b.Disabled=!picking || !unit.Placed;
            b.AddThemeFontSizeOverride("font_size",compact?20:23);
            if(!compact && Portrait(OfficerName(unit.Officer),x+7,y+6,39)) LeaveIconSpace(b,49);
            b.TooltipText=$"{OfficerName(unit.Officer)}　{unit.Troops:N0} 兵"+EffectLabel(field,unit);
        }
        if (units.Count<=6)
        {
            Band(1490,506,398,120,"17303e","192e38");
            Box(1490,506,398,2,"947549");
            if(field.Phase is BattlePhase.Arrival or BattlePhase.Deployment)
            {
                TextAt("主将　"+OfficerName(units[0].Officer),1508,531,23,gold);
                int confirmed=units.Count(u=>u.Placed && (field.Phase!=BattlePhase.Deployment || u.Slot!=field.ActiveSlot));
                TextAt($"已布阵　{confirmed} / {units.Count} 队",1508,580,23,muted);
            }
            else
            {
                var watch=cursor ?? units.FirstOrDefault(u=>u.Slot==field.ActiveSlot) ?? units[0];
                string side=field.Friendly.Units.Contains(watch)?"我军":"敌军";
                string name=OfficerName(watch.Officer);
                int left=Portrait(name,1510,527,85)?1614:1508;
                int hp=ram[0x3c0+12*watch.Officer];
                TextAt($"{side}{(watch.Slot%10==0?"主将":"部队")}　{name}",left,522,23,gold);
                TextAt($"{watch.Troops:N0} 兵　 体力 {hp}",left,561,22,ivory);
                Meter(left,603,1873-left,hp,CityFacilities.MaxHealth(Rom,watch.Officer),"8fbe8b");
            }
        }
    }

    void DrawEngagement(Battlefield field,BattleUnit? cursor,byte[] ram,string place)
    {
        var actor=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        void Card(BattleUnit unit,bool ours,int y)
        {
            var name=OfficerName(unit.Officer);
            Band(1508,y,366,134,ours?"164559":"622e2b",ours?"122b39":"332127");
            Box(1508,y,4,134,ours?"83cde3":"f4a18b");
            Portrait(name,1526,y+17,96);
            TextAt((ours?"我方　":"目标　")+name,1634,y+18,25,ivory);
            TextAt($"{unit.Troops:N0} 兵　体力 {ram[0x3c0+12*unit.Officer]}",1634,y+73,23,gold);
        }
        Card(actor,true,311);
        if(field.Phase==BattlePhase.Target && cursor!=null && field.CanEngage(cursor.X,cursor.Y))
            Card(cursor,false,462);
        else if(field.Phase==BattlePhase.Movement)
        {
            TextAt("当前落点",1508,477,24,muted);
            TextAt(place,1508,521,36,ivory,true);
        }
    }

    void DrawBattleActions(Battlefield field,City[] cities,BattleUnit? cursor,string? site,bool picking,bool adjacentTarget,bool immobilized)
    {
        string primary=field.Phase switch
        {
            BattlePhase.Arrival=>"开始布阵",
            BattlePhase.Deployment=>$"部署第 {field.ActiveSlot%10+1} 队",
            BattlePhase.Movement when site!=null=>"进入"+site,
            BattlePhase.Target when !adjacentTarget=>"没有相邻敌军",
            BattlePhase.Target=>field.CanEngage(field.CursorX,field.CursorY)?"攻击"+OfficerName(cursor!.Officer)+" · 2 点":"请选择相邻敌军",
            BattlePhase.Contact=>"进入阵形选择",
            BattlePhase.Incoming=>"应战 · 选择阵形",
            BattlePhase.EnemyRetreat=>field.EnemyCommanderRetreating?"确认战果":"继续",
            BattlePhase.SiegeResult=>"查看战报",
            BattlePhase.EndDay=>"确认结束本日",
            _=>"确认落点"
        };
        bool command=field.Phase==BattlePhase.Command;
        if(picking)
        {
            var end=ActionAt("结束本日",1508,641,366,RequestEndDay,false,58);
            end.TooltipText="先核对军粮，再确认交接";
            if(command)
            {
                bool revisit=site!=null && !immobilized;
                var plans=ActionAt("计策",1508,722,revisit?174:366,()=>BattleAction(b=>b.OpenTactics()),false,70);
                plans.Name="TacticsMenu";
                if(revisit)
                    ActionAt("进入"+site,1700,722,174,()=>CombinedBattleAction(b=>
                    {
                        b.StartMove();
                        return b.FinishMove();
                    }),true,70).Name="RevisitVillage";
                ActionAt("返回选将",1508,814,174,BackBattle,false,60);
            }
            else
            {
                TextAt("点蓝色武将下令",1520,738,29,ivory,true);
                if(cursor!=null && field.Friendly.Units.Contains(cursor))
                    ActionAt("武将资料",1508,814,366,()=>BattleAction(b=>b.InspectUnit()),false,60);
            }
        }
        else
        {
            if(field.Phase==BattlePhase.Movement)
                ActionGuide("机动力",$"还剩 {field.Mobility} 点");
            if(field.Phase==BattlePhase.Target)
                ActionGuide("近战",!adjacentTarget?"先返回选将":
                    field.CanEngage(field.CursorX,field.CursorY)?$"机动力  {field.Mobility} → {field.Mobility-2}":"点相邻敌军");
            var action=ActionAt(primary,1508,722,366,PrimaryBattle,true,70);
            if(field.Phase==BattlePhase.Target)
            {
                action.Name="AttackTarget";
                action.Disabled=!field.CanEngage(field.CursorX,field.CursorY);
            }
            if(field.Phase==BattlePhase.Movement)
            {
                action.Name="FinishMarch";
                ActionAt("撤回一步",1508,814,174,BackBattle,false,60).Disabled=!Battle.CanUndoMarch;
                ActionAt("取消行军",1700,814,174,CancelMarch,false,60).Disabled=MarchStart<0;
            }
            else if(field.Phase is BattlePhase.EndDay or BattlePhase.Target)
                ActionAt("返回选将",1508,814,366,BackBattle,false,60);
        }
        string? retreatBlock=null;
        if(command)
        {
            var routes=RetreatDestination.Neighbors(Rom,cities,field.Defense.City,field.Friendly.Owner);
            if(routes.Count==0) retreatBlock="没有相邻本军城或空城";
            else if(RetreatDestination.OpenSeats(routes)==0) retreatBlock="相邻城池驻将已满";
            var retreat=ActionAt("撤退",1700,814,174,OpenRetreat,false,60);
            StyleAction(retreat,false,true);
            retreat.Disabled=retreatBlock!=null;
            if(retreatBlock!=null) retreat.TooltipText=retreatBlock;
        }
        ActionAt("战场菜单",1508,914,366,PauseBattle,false,66);
        if(enemyNotes.Count>0)
            EnemyHistoryButton(1508,995,366,56);
        else TextAt("Tab　/　手柄 Start",1555,1001,21,muted);
    }

    static string BattleHint(Battlefield field,string? site,bool adjacentTarget,bool immobilized,
        bool attackerShort,bool guardShort,bool exposed)
    {
        return field.Phase switch
        {
            BattlePhase.Arrival when field.Defending=>"蓝方为我军。请在金色区域布阵，守住城寨。敌军占领城寨即告失守。",
            BattlePhase.Arrival=>"蓝方为我军，红方为守军。开始布阵后，依次在金色区域内选位。",
            BattlePhase.Deployment=>"点金色区域内的空格摆放，点右侧部署本队。",
            BattlePhase.SelectUnit=>"点蓝色武将选队，点红色武将查看敌情。",
            BattlePhase.Command when immobilized=>"这支部队受困，暂时不能移动。可换将或使用其他军令。",
            BattlePhase.Command when adjacentTarget=>"点相邻敌军选择攻击目标，点青色格移动。",
            BattlePhase.Command when !field.CanAttack=>"点青色格移动。近战需要 2 点机动力。",
            BattlePhase.Command=>"点青色格移动，悬停可查看机动力消耗。点友军可换将。",
            BattlePhase.Movement when site!=null=>$"确认后进入{site}。右键撤回一步。",
            BattlePhase.Movement=>"点青色格继续移动，点右侧确认落点。右键撤回一步。",
            BattlePhase.Target when !adjacentTarget=>"没有相邻敌军，返回选将后先行军。",
            BattlePhase.Target=>"点相邻敌军选择目标。点右侧攻击才扣机动力。",
            BattlePhase.Contact=>"已接敌。确认后选择阵形。",
            BattlePhase.Incoming=>"敌军发起攻击。确认后为迎战部队选择阵形，敌军仍可能再次进攻。",
            BattlePhase.EnemyRetreat when field.EnemyCommanderRetreating=>field.Defending?
                "敌军主将撤围，我军守城成功。":"守军主将撤离，我军攻城成功。",
            BattlePhase.EnemyRetreat=>"敌将正率部撤离。确认后继续战斗。",
            BattlePhase.EndDay when field.Defending && field.Day==30=>"这是守城的最后一日。确认结束后结算战果。右键或 B 取消。",
            BattlePhase.EndDay when field.Day==30=>"这是攻城的最后一日。若敌军行动后仍未攻克城池，我军将撤围。",
            BattlePhase.EndDay when !field.Defending && attackerShort=>"按当前兵力，次日军粮不足，我军将撤围。右键或 B 取消。",
            BattlePhase.EndDay when !field.Defending && guardShort=>"守军仍可反击。守住主将，若换日时守军粮尽，我军即可占城。",
            BattlePhase.EndDay when field.Defending && attackerShort && field.Defense.Rice<=field.Defense.DailyRice=>
                "双方军粮都不足。换日先扣攻方军粮，敌军将先撤围。",
            BattlePhase.EndDay when attackerShort=>
                $"敌军余米 {field.Enemy.Rice}，日耗 {field.Enemy.DailyRice}。结束本日后敌军将粮尽撤围。",
            BattlePhase.EndDay when guardShort=>
                $"守军余米 {field.Friendly.Rice}，日耗 {field.Friendly.DailyRice}。结束本日将粮尽失守，右键或 B 可取消。",
            BattlePhase.EndDay when exposed=>"城寨无人驻守，敌军占领即告失守。右键或 B 可取消结束本日。",
            BattlePhase.EndDay=>"确认后将交由敌军行动。右键或 B 取消。",
            BattlePhase.SiegeResult=>"战斗已经结束。",
            _=>"点击青色范围内的格子行军，点右侧确认落点。方向键逐格移动，右键或 B 撤回一步。"
        };
    }

    void InspectPanel(Battlefield field,BattleUnit unit,byte[] ram)
    {
        var officer=DomesticOrder.ReadOfficer(ram,unit.Officer);
        var info=ScoutOrder.Attributes(ram,officer);
        byte gear=Equipment.Worn(ram,officer);
        bool friendly=field.Friendly.Units.Contains(unit);
        string name=OfficerName(unit.Officer);
        Box(1508,255,366,151,friendly?"173d53":"542729");
        int left=Portrait(name,1520,271,119)?1660:1536;
        TextAt(friendly?"本军":"敌军",left,273,23,gold);
        TextAt(name,left,319,39,ivory,true);
        string[] labels=["等级","兵种","体力","带兵","武力","智力","德行","忠诚","武器","防具"];
        string[] values=[info.Level.ToString(),ScoutOrder.TroopType(ram,officer),officer.Health.ToString(),
            unit.Troops.ToString(),officer.Force.ToString(),officer.Intellect.ToString(),officer.Virtue.ToString(),
            info.Loyalty==100?"—":info.Loyalty.ToString(),Equipment.Weapon(gear).Name,Equipment.Protection(gear).Name];
        for(int i=0;i<labels.Length;i++)
        {
            int x=1508+192*(i%2),y=427+72*(i/2);
            TextAt(labels[i],x,y,22,muted);
            TextAt(values[i],x+62,y-3,i<8?28:24,ivory);
        }
        TextAt($"经验　{info.Experience}",1508,778,24,gold);
        ActionAt("返回选将",1508,837,366,PrimaryBattle,true,65);
        ActionAt("战场菜单",1508,923,366,PauseBattle,false,66);
        status.Position=new(36,terrainCity==0?1006:981);
        status.Text="查看武将不消耗机动力。确认或返回继续指挥。";
        status.MoveToFront();
    }

    void OpenRetreat()=>BattleAction(b=>b.OpenRetreatRoutes(Rom));

    void WithdrawalMap(City[] cities,int source,IReadOnlyList<RetreatDestination> options,int focus,Action<int>? select)
    {
        const int x=16,y=122,width=1440;
        Landscape(x,y,width);
        var origin=cities[source];
        var from=Pin(origin,x,y,width);
        bool choosing=select!=null;
        foreach(var c in cities.Where(c=>c.Id!=origin.Id && options.All(o=>o.City!=c.Id)))
        {
            var p=Pin(c,x,y,width);
            Box((int)p.X-7,(int)p.Y-7,14,14,"ead9b8");
            Box((int)p.X-6,(int)p.Y-6,12,12,Banner[c.Owner<0?7:c.Owner]);
        }
        var routes=new Node2D();
        panel.AddChild(routes);
        routes.Draw+=()=>
        {
            for(int i=0;i<options.Count;i++)
            {
                bool selected=i==focus;
                if(options[i].Full || (!choosing && !selected)) continue;
                var to=Pin(cities[options[i].City],x,y,width);
                routes.DrawLine(from,to,new Color("41261b"),selected?9:6,true);
                routes.DrawDashedLine(from,to,new Color(selected?"ffdf77":"faf0cb"),selected?5:3,13);
            }
        };
        var visible=options.Where((_,i)=>choosing || i==focus)
            .Select(o=>cities[o.City]).Prepend(origin);
        var occupied=visible.Select(c=>Pin(c,x,y,width))
            .Select(p=>new Rect2I((int)p.X-38,(int)p.Y-41,80,80)).ToList();
        var bounds=new Rect2I(x,y,width,width*9/16);
        void Mark(City city,int index)
        {
            var pt=Pin(city,x,y,width);
            bool selected=index==focus;
            int cx=(int)pt.X,cy=(int)pt.Y;
            Stronghold(pt,city.Owner,selected,index<0);
            int w=city.Name.Length==3 ? 100 : 80;
            var candidates=new Rect2I[]{
                new(cx-w/2,cy+39,w,36),new(cx-w/2,cy-79,w,36),
                new(cx+44,cy-18,w,36),new(cx-w-61,cy-18,w,36)};
            var labelBox=candidates.Where(bounds.Encloses).OrderBy(box=>occupied.Count(r=>r.Intersects(box)))
                .FirstOrDefault(candidates[0]);
            occupied.Add(labelBox);
            int left=labelBox.Position.X,top=labelBox.Position.Y;
            Box(left,top,w,36,selected?"f5cf78":"101c29");
            var label=TextAt(city.Name,left,top,24,selected?new Color("2d2115"):ivory);
            label.Size=new(w,36);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            if(index<0 || !choosing || options[index].Full) return;
            void SelectRoute()=>select!(index);
            foreach(var area in new[]{new Rect2I(cx-36,cy-36,72,72),labelBox})
            {
                var hit=ActionAt("",area.Position.X,area.Position.Y,area.Size.X,SelectRoute,false,area.Size.Y);
                hit.Flat=true;
                hit.FocusMode=FocusModeEnum.None;
                foreach(var state in new[]{"normal","hover","pressed","hover_pressed"})
                    hit.AddThemeStyleboxOverride(state,new StyleBoxEmpty());
                hit.TooltipText=city.Name+"　"+(city.Owner<0?"空城":$"驻将 {city.Officers} / 10");
            }
        }
        Mark(origin,-1);
        for(int i=0;i<options.Count;i++)
            if(choosing || i==focus) Mark(cities[options[i].City],i);
    }

    void RetreatCities(Battlefield field,City[] cities)
    {
        for(int i=0;i<field.RetreatChoices.Count;i++)
        {
            int index=i;
            var route=field.RetreatChoices[i];
            var city=cities[route.City];
            string state=route.Full ? "已满" : route.Neutral ? "空城" : "本军";
            var button=ActionAt(city.Name+"  "+state,1508+(i%2)*192,301+(i/2)*73,174,
                ()=>BattleAction(b=>b.ReviewRetreat(index)),field.RetreatIndex==i,59);
            button.AddThemeFontSizeOverride("font_size",22);
            button.Disabled=route.Full;
        }
        var target=field.RetreatChoices[field.RetreatIndex];
        var guard=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        if(field.RetreatChoices.Count<=4)
        {
            var city=cities[target.City];
            Box(1508,455,366,127,"1d3744");
            TextAt($"{city.Name}　驻将 {city.Officers} / 10",1528,470,26,ivory,true);
            for(int i=0;i<10;i++)
                Box(1528+i*33,537,27,13,i<target.Officers?"71abc0":i==target.Officers?"ffdb86":"10222c");
        }
        TextAt($"{OfficerName(guard.Officer)}　{guard.Troops:N0} 兵　→　{cities[target.City].Name}",1508,606,25,ivory);
        TextAt(target.Full?"驻将已满，请另选城池。":target.Neutral?"撤入后此城归我军。":
            $"城内已有 {target.Officers} 将，还能接纳 {10-target.Officers} 将。",1508,655,23,gold);
        ActionAt("核对退路",1508,722,366,PrimaryBattle,true,70).Disabled=target.Full;
        ActionAt("返回选将",1508,814,366,BackBattle,false,60);
        ActionAt("战场菜单",1508,914,366,PauseBattle,false,66);
        status.Position=new Vector2(36,terrainCity==0?1006:981);
        status.Text="点选地图上的目标城，或用方向键选择、回车或手柄 A 核对。确认前可取消。";
        status.MoveToFront();
    }

    static int UnitNumber(Battlefield field,BattleUnit unit)=>
        (unit.Slot<10)==field.Defense.Units.Contains(unit) ? unit.Slot%10+1 : unit.Slot%10+11;

    string EffectLabel(Battlefield field,BattleUnit unit)
    {
        var state=TacticStatus.Read(field.UnitEffects[unit.Slot]);
        if(state.Remaining==0) return "";
        if(!state.Qimen) return $"　受困 {state.Remaining}　无法移动";
        string label=$"　奇门遁甲 {state.Remaining}　无法移动";
        if(field.NextRations.Result!=null || !field.ProcessesQimen) return label;
        var next=state.NextDay(Rom,unit.Troops,field.ProcessesQimen);
        string loss=next.Minimum==next.Maximum?$"{next.Minimum}":$"{next.Minimum} 至 {next.Maximum}";
        return label+$"　换日预计损兵 {loss}";
    }

    bool DrawArmies(Battlefield field,BattleTerrain land)
    {
        const int cell=TacticalChart.Cell;
        bool exposed=false;
        if(field.Tactic is {} tactic && tactic.Id!=11 && field.Mobility>=TacticState.MobilityCost(Rom,tactic.Id) &&
            (field.Phase is BattlePhase.Tactics or BattlePhase.TacticTarget || CanContinueTactics(field)))
        {
            var caster=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
            int row=BattleTerrain.Row(caster.Y);
            int left=Math.Max(0,caster.X-5),right=Math.Min(BattleTerrain.Width-1,caster.X+5);
            int top=Math.Max(0,row-5),bottom=Math.Min(land.Rows-1,row+5);
            int x=ChartX+left*cell,y=ChartY+top*cell,w=(right-left+1)*cell,h=(bottom-top+1)*cell;
            if(tactic.Id is 6 or 9 or 13)
            {
                foreach(var (dx,dy) in new[]{(-1,0),(1,0),(0,-1),(0,1)})
                    if(caster.X+dx>=0 && caster.X+dx<BattleTerrain.Width && row+dy>=0 && row+dy<land.Rows)
                        Box(ChartX+(caster.X+dx)*cell,ChartY+(row+dy)*cell,cell,cell,"ffda6570");
            }
            else
            {
                Box(x,y,w,h,"ffda6533");
                foreach(int i in new[]{0,1})
                {
                    Box(x,y+i*(h-3),w,3,"ffe886");
                    Box(x+i*(w-3),y,3,h,"ffe886");
                }
            }
            foreach(var target in field.Enemy.Units.Where(u=>TacticState.Eligible(tactic.Id,caster,u,land,field.Enemy.Units)))
            {
                int tx=ChartX+target.X*cell,ty=ChartY+BattleTerrain.Row(target.Y)*cell;
                Box(tx-4,ty-4,cell+6,cell+6,"ffda65");
                if(tactic.Id!=5) continue;
                foreach(int offset in new[]{-1,1})
                {
                    int markerRow=BattleTerrain.Row(target.Y)+offset;
                    if(markerRow<0 || markerRow>=land.Rows ||
                        field.Attack.Units.Concat(field.Defense.Units).Any(u=>u.Placed &&
                        Math.Abs(target.X-u.X)<=1 && BattleTerrain.Row(u.Y)==markerRow)) continue;
                    int label=ChartY+markerRow*cell+4;
                    int markerX=Math.Clamp(tx-10,ChartX,ChartX+BattleTerrain.Width*cell-63);
                    Box(markerX,label,63,34,"571f18");
                    TextAt("主将",markerX+9,label+1,22,ivory);
                    break;
                }
            }
        }
        void MarkArea(int id,BattleUnit aim,BattleArmy army)
        {
            foreach(var victim in TacticState.Affected(id,aim,land,army.Units))
                Box(ChartX+victim.X*cell-4,ChartY+BattleTerrain.Row(victim.Y)*cell-4,cell+6,cell+6,"ff8047");
        }
        if(field.Phase is BattlePhase.TacticTarget or BattlePhase.TacticReady or BattlePhase.TacticResult &&
            field.Tactic is {Id:7 or 10 or 12 or 14,Failed:false} area)
        {
            var caster=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
            var aim=field.Enemy.Units.FirstOrDefault(u=>(u.X,u.Y)==(field.CursorX,field.CursorY));
            if(aim!=null && TacticState.Eligible(area.Id,caster,aim,land,field.Enemy.Units))
                MarkArea(area.Id,aim,field.Enemy);
        }
        if(field.EnemyEffect is {Id:7 or 10 or 12 or 14,Failed:false} hit && field.EnemyTacticTarget is {} ours)
            MarkArea(hit.Id,ours,field.Friendly);
        if(field.Defending)
        {
            for(int row=0;row<BattleTerrain.Height;row++)
            for(int col=0;col<BattleTerrain.Width;col++)
            {
                int y=BattleTerrain.NativeY(row);
                if(land[col,y]!=TerrainKind.Fort || field.Defense.Units.Any(u=>u.X==col && u.Y==y)) continue;
                exposed=true;
                int x=ChartX+cell*col,top=ChartY+cell*row;
                foreach(int offset in new[]{0,cell-3})
                {
                    Box(x,top+offset,cell,3,"a7331b");
                    Box(x+offset,top,3,cell,"a7331b");
                }
            }
        }
        foreach(var u in field.Defense.Units.Concat(field.Attack.Units).Where(u=>u.Placed))
        {
            int x=ChartX+cell*u.X,y=ChartY+cell*BattleTerrain.Row(u.Y);
            if(u==field.EnemyTacticTarget || u==field.IncomingTarget) Box(x-3,y-3,49,49,"ff942e");
            int n=UnitNumber(field,u);
            bool friendly=field.Friendly.Units.Contains(u),commander=u.Slot%10==0;
            var flag=new UnitStandard
            {
                Position=new(x,y),Size=new(cell,cell),MouseFilter=MouseFilterEnum.Ignore,
                Friendly=friendly,Commander=commander,Figure=marshals.Get(u.Officer,friendly,commander),
                TextureFilter=TextureFilterEnum.Nearest,WideNumber=n>9,
                Selected=u.Slot==field.ActiveSlot && field.Phase is BattlePhase.Command or BattlePhase.Movement or BattlePhase.Deployment,
                Garrison=land[u.X,u.Y]==TerrainKind.Fort,Trapped=field.UnitEffects[u.Slot]!=0,Troops=u.Troops
            };
            panel.AddChild(flag);
            var number=TextAt(n.ToString(),x,y,n>9?12:14,ivory);
            number.Position=flag.Position+flag.NumberOffset;
            number.Size=new(22,24);
            number.HorizontalAlignment=HorizontalAlignment.Center;
            dayUnits.Add((u,flag,number));
        }
        if (field.CursorX<0 || activeRound?.EndingDay==true) return exposed;
        int cx=ChartX+cell*field.CursorX,cy=ChartY+cell*BattleTerrain.Row(field.CursorY);
        // Place the cursor just outside the tile so neither mirrored number plate
        // nor the lower strength bar is painted over by a corner.
        foreach(int i in new[]{0,1})
        foreach(int j in new[]{0,1})
        {
            int x=cx-3+i*(cell+3),y=cy-3+j*(cell+3);
            Box(x-i*8-1,y-1,13,5,"422614");
            Box(x-1,y-j*8-1,5,13,"422614");
            Box(x-i*8,y,11,3,"ffeb72");
            Box(x,y-j*8,3,11,"ffeb72");
        }
        return exposed;
    }

    string PrizeText(DuelPrize? prize)=>prize==null ? "" : $"{OfficerName(prize.Recipient)}获得并装备了{prize.Item.Name}。　";

    string GrowthText(OfficerGrowth? growth)=>growth==null ? "" : OfficerName(growth.Officer)+
        (growth.PreviousPower==growth.Power ? "升级。　" : $"升级，武力 {growth.PreviousPower} → {growth.Power}。　");

    void BattleAction(Func<BattleController,Battlefield> operation,bool remember=true)
    {
        try
        {
            var before=Battle.Current;
            var prior=remember?Checkpoint():null;
            long frame=session!.Frame;
            using var track=new FieldTrack(session,before);
            var next=operation(Battle);
            track.Dispose();
            if (prior!=null && session.Frame!=frame) Remember(prior,next.Phase==BattlePhase.TacticReady &&
                before.Phase is BattlePhase.Tactics or BattlePhase.TacticTarget or BattlePhase.TacticResult,
                before.Phase==BattlePhase.Command && next.Phase==BattlePhase.Movement);
            if(before.Phase==BattlePhase.EnemyRetreat) RecordWithdrawal(before,false,before.EnemyRetreatCity);
            if(next.Phase==BattlePhase.SiegeResult)
            {
                // Fold the cartridge's informational message into the report.
                OpenSiegeReport();
                return;
            }
            ShowBattle();
            PlayFieldMoves(track.Moves);
            if(next.Prize!=null || next.Growth!=null)
                status.Text=PrizeText(next.Prize)+GrowthText(next.Growth)+status.Text;
            // The duel stage plays its own impact sound on contact.
            if(next.Duel?.Step==DuelStep.Impact || next.Duel?.Notice is DuelNotice.PursuitHit or DuelNotice.PursuitDefeat) return;
            PlayEffect(next.Phase is BattlePhase.Contact or BattlePhase.TacticResult ||
                next.Phase==BattlePhase.Formation && before.Phase==BattlePhase.Target ||
                before.Phase==BattlePhase.Orders && next.Phase!=BattlePhase.Orders ? Effect.Drum :
                before.Phase==next.Phase ? Effect.Step : Effect.Select);
        }
        catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
        {
            status.Text=e.Message;
        }
    }

    void MoveCursor(Pad direction)
    {
        BattleAction(b=>b.Current.Phase switch
        {
            BattlePhase.Formation=>b.ChangeFormation(direction is Pad.Up or Pad.Left ? Pad.Left : Pad.Right),
            // Native Left increments the order index. On screen the indices increase to the right.
            BattlePhase.Orders=>b.ChangeOrder(direction switch {Pad.Left=>Pad.Right,Pad.Right=>Pad.Left,_=>direction}),
            BattlePhase.ClashTactics=>b.MoveClashArt(direction),
            BattlePhase.DuelOffer=>b.SelectDuelOffer(direction is Pad.Up or Pad.Left),
            BattlePhase.Tactics=>b.TacticCursor(direction),
            BattlePhase.RetreatChoice=>b.PointRetreat(Math.Clamp(b.Current.RetreatIndex+(direction switch
                {Pad.Left=>-1,Pad.Right=>1,Pad.Up=>-2,_=>2}),0,b.Current.RetreatChoices.Count-1)),
            BattlePhase.Duel=>b.DuelCursor(direction),
            _=>b.Nudge(direction)
        });
    }

    void RequestEndDay()=>BattleAction(b=>
    {
        var f=b.Current;
        if(f.Phase==BattlePhase.SelectUnit)
        {
            var at=f.Friendly.Units.FirstOrDefault(u=>u.X==f.CursorX && u.Y==f.CursorY) ?? f.Friendly.Units[0];
            return b.CommandAt(at.X,at.Y,true);
        }
        return b.PrepareEndDay();
    });

    // A confirmed move ends at the same unit. Keep it selected for another command,
    // unless a visit, ambush, turn change or other native interruption takes priority.
    void ConfirmMarch()=>CombinedBattleAction(b=>
    {
        var before=b.Current;
        var next=b.FinishMove();
        if(next.Phase!=BattlePhase.SelectUnit || next.EnemyTurn || next.Day!=before.Day || next.Mobility<=0 ||
           !next.Friendly.Units.Any(u=>u.Slot==before.ActiveSlot && u.X==next.CursorX && u.Y==next.CursorY)) return next;
        return b.Select();
    });

    void PickCell(int x,int y)
    {
        var f=Battle.Current;
        if(f.Phase==BattlePhase.Target || f.Phase==BattlePhase.Command && f.Enemy.Units.Any(u=>u.X==x && u.Y==y))
        {
            if(!f.CanEngage(x,y))
            {
                status.Text=f.Mobility<Battlefield.AttackCost?"近战需要 2 点机动力。":"近战只能攻击上下左右相邻的敌军。";
                return;
            }
            if(f.Phase!=BattlePhase.Target || (x,y)!=(f.CursorX,f.CursorY))
                BattleAction(b=>b.AimAt(x,y));
            return;
        }
        if(f.Phase==BattlePhase.Command)
        {
            var other=f.Friendly.Units.FirstOrDefault(u=>u.X==x && u.Y==y);
            if(other==null) BattleAction(b=>b.MarchTo(x,y));
            else if(other.Slot!=f.ActiveSlot) BattleAction(b=>b.CommandAt(x,y));
            return;
        }
        if(f.Phase is BattlePhase.Tactics or BattlePhase.TacticTarget || CanContinueTactics(f))
        {
            int id=f.Tactic!.Id;
            // Keep the reason shown in the footer when there are no gold markers.
            if(TacticState.MobilityCost(Rom,id)>f.Mobility) return;
            var caster=f.Friendly.Units.Single(u=>u.Slot==f.ActiveSlot);
            bool Eligible(BattleUnit target)=>TacticState.Eligible(id,caster,target,terrainInk!.Land,f.Enemy.Units);
            var enemy=f.Enemy.Units.FirstOrDefault(u=>(u.X,u.Y)==(x,y));
            if(enemy!=null && Eligible(enemy))
                BattleAction(b=>f.Phase==BattlePhase.TacticResult ? b.ContinueTactics(enemy) : b.PreviewTactic(id,enemy));
            else if(f.Phase==BattlePhase.TacticTarget)
            {
                if(enemy!=null && (x,y)==(f.CursorX,f.CursorY)) PrimaryBattle();
                else BattleAction(b=>b.PointAt(x,y));
            }
            else if(f.Enemy.Units.Any(Eligible)) status.Text="请点击金框目标，或选择其他计策。";
            return;
        }
        if (f.Phase==BattlePhase.SelectUnit)
        {
            if(f.Friendly.Units.Any(u=>u.X==x && u.Y==y))
            {
                BattleAction(b=>b.CommandAt(x,y));
                return;
            }
            BattleAction(b=>b.PointAt(x,y));
            if (Battle.Current.CursorX==x && Battle.Current.CursorY==y &&
                f.Friendly.Units.Concat(f.Enemy.Units).Any(u=>u.X==x && u.Y==y)) PrimaryBattle();
            return;
        }
        if (f.Phase is not (BattlePhase.Deployment or BattlePhase.Movement)) return;
        if ((x,y)==(f.CursorX,f.CursorY)) return;
        if(f.Phase==BattlePhase.Movement && f.Enemy.Units.Any(u=>u.X==x && u.Y==y))
        {
            status.Text="请先确认落点，再选择攻击目标。";
            return;
        }
        BattleAction(b=>f.Phase==BattlePhase.Movement ? b.MarchTo(x,y) : b.PositionUnit(Rom,x,y));
    }

    void PrimaryBattle()
    {
        var field=Battle.Current;
        if(field.Phase==BattlePhase.Movement) { ConfirmMarch(); return; }
        if(field.Phase==BattlePhase.Target)
        {
            CombinedBattleAction(b=>{ b.Engage(); return b.EnterFormation(); });
            return;
        }
        if(field.Phase==BattlePhase.EndDay)
        {
            PresentRound(Battle.BeginEndDay(),false);
            return;
        }
        if(field.Phase==BattlePhase.Orders && field.Clash!.Orders[0]==TroopOrder.Tactics)
        {
            BattleAction(b=>b.OpenClashTactics());
            return;
        }
        if(field.Phase==BattlePhase.ClashTactics) { BattleAction(b=>b.UseClashArt()); return; }
        if(field.Phase is BattlePhase.Orders or BattlePhase.ClashPause or BattlePhase.DuelOffer or BattlePhase.ClashResult)
        {
            PresentRound(Battle.BeginRound(),false);
            return;
        }
        if(field.Phase==BattlePhase.SiegeResult) { OpenSiegeReport(); return; }
        if(field.Phase==BattlePhase.SelectUnit && field.Enemy.Units.Any(u=>u.X==field.CursorX && u.Y==field.CursorY))
        {
            BattleAction(b=>b.InspectUnit());
            return;
        }
        bool defeat=field.FriendlyCommanderLost;
        if (!field.CommanderDefeated && !field.AttackerDefeated && !defeat && !field.EnemyCommanderRetreating && field.Phase!=BattlePhase.Retreat)
        {
            BattleAction(AdvanceBattle);
            return;
        }
        try
        {
            var prior=Checkpoint();
            if(field.EnemyCommanderRetreating)
            {
                var won=Battle.ResolveEnemyWithdrawal();
                Remember(prior);
                if(field.Defending) ShowDefenseReport();
                else
                {
                    RecordWithdrawal(field,false,field.EnemyRetreatCity);
                    FinishAssault(field,won,true,$"敌军主将撤至{City.NameOf(field.EnemyRetreatCity)}，我军攻下{City.NameOf(field.Defense.City)}。");
                }
                return;
            }
            if (field.CommanderDefeated)
            {
                var victory=Battle.ClaimVictory(Rom);
                Remember(prior);
                FinishAssault(field,new(DefenseOutcome.CommanderLost,victory.FriendlyLoss,victory.EnemyLoss,
                    victory.FriendlyOfficersLost,victory.EnemyOfficersLost),true,
                    $"敌军主将落败，我军攻下{victory.Captured.Name}。"+
                    (victory.PendingGarrison?"":$"城中驻军 {victory.Captured.Soldiers:N0} 兵。"),victory.Prize,victory.Growth);
                return;
            }
            if (field.AttackerDefeated || defeat && field.Defending)
            {
                var report=field.AttackerDefeated ? Battle.RepelAttack() : Battle.ResolveLastStand(Rom);
                Remember(prior);
                ShowDefenseReport();
                if(report.Prize!=null) status.Text=PrizeText(report.Prize)+status.Text;
                if(field.TacticLoss!=null && report.Growth!=null) status.Text=GrowthText(report.Growth)+status.Text;
                PlayEffect(Effect.Drum);
                return;
            }
            if (defeat)
            {
                var report=Battle.ResolveDefeat(Rom);
                Remember(prior);
                FinishAssault(field,new(DefenseOutcome.AttackerCommanderLost,report.FriendlyLoss,report.EnemyLoss,
                    report.FriendlyOfficersLost,report.EnemyOfficersLost),false,$"我军主将落败，未能攻下{report.Target.Name}。",report.Prize);
                return;
            }
            if(field.Defending && field.ActiveSlot==0)
            {
                Battle.WithdrawCommander(Rom);
                Remember(prior);
                ShowDefenseReport();
                return;
            }
            if(field.Defending)
            {
                var target=Battle.WithdrawDefender(Rom);
                Remember(prior);
                RecordWithdrawal(field,true,target.Id);
                ShowBattle();
                status.Text=$"部队已进驻{target.Name}，城中现有 {target.Officers} 将、{target.Soldiers:N0} 兵。请继续指挥守军。";
                return;
            }
            var result=Battle.ConfirmRetreat(Rom);
            Remember(prior);
            RecordWithdrawal(field,true,result.Home.Id);
            if (result.Ended)
                FinishAssault(field,result.Report!,false,$"我军撤围，主将已撤至{result.Home.Name}。");
            else
            {
                ShowBattle();
                status.Text=$"部队已撤回{result.Home.Name}。请继续指挥其他部队。";
            }
        }
        catch (Exception e) when (e is InvalidOperationException or InvalidDataException) { status.Text=e.Message; }
    }

    static Battlefield AdvanceBattle(BattleController b)=>b.Current.Phase switch
    {
        BattlePhase.Arrival=>b.StartDeployment(),
        BattlePhase.Deployment=>b.Place(),
        BattlePhase.SelectUnit=>b.Select(),
        BattlePhase.Inspection=>b.CloseInspection(),
        BattlePhase.Ambush=>b.AcknowledgeAmbush(),
        BattlePhase.DayPromotion=>b.AcknowledgeDayPromotion(),
        BattlePhase.Command=>b.StartMove(),
        BattlePhase.RetreatChoice=>b.ReviewRetreat(),
        BattlePhase.Tactics=>b.AimTactic(),
        BattlePhase.TacticTarget=>b.TargetTactic(),
        BattlePhase.TacticReady=>b.ResolveTactic(),
        BattlePhase.TacticResult or BattlePhase.TacticRejected=>b.DismissTactic(),
        BattlePhase.Contact=>b.EnterFormation(),
        BattlePhase.Incoming=>b.Respond(),
        BattlePhase.EnemyRetreat=>b.AcknowledgeEnemyRetreat(),
        BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult=>b.ContinueEnemyTactic(),
        BattlePhase.Formation=>b.ConfirmFormation(),
        BattlePhase.Duel=>b.ContinueDuel(),
        BattlePhase.Withdrawal=>b.AcknowledgeWithdrawal(),
        BattlePhase.Injury or BattlePhase.Fallen=>b.ReturnToField(),
        _=>throw new InvalidOperationException("此操作暂不可用。")
    };

    int MarchStart=>history.MarchStart;

    void CancelMarch()
    {
        if(MarchStart<0) { status.Text="本次行军开始前的进度已不在回溯记录中。"; return; }
        RewindTo(MarchStart);
    }

    void BackBattle()
    {
        switch(Battle.Current.Phase)
        {
            case BattlePhase.Village: BattleAction(b=>b.LeaveVillage()); break;
            case BattlePhase.ClashTactics: PresentRound(Battle.BeginRound(),false); break;
            case BattlePhase.Inspection: BattleAction(b=>b.CloseInspection()); break;
            case BattlePhase.Duel when Battle.Current.Duel!.Step is DuelStep.Inspect or DuelStep.Submenu:
                BattleAction(b=>b.CloseDuelPanel()); break;
            case BattlePhase.Movement:
                if(Battle.CanUndoMarch) BattleAction(b=>b.UndoStep());
                else CancelMarch();
                break;
            case BattlePhase.Tactics:
            case BattlePhase.TacticTarget: BattleAction(b=>b.CancelTactic()); break;
            case BattlePhase.TacticReady when CanUnlockTactic: Rewind(); break;
            case BattlePhase.Target: BattleAction(b=>b.CancelAim()); break;
            case BattlePhase.Command: BattleAction(b=>b.CancelCommand()); break;
            case BattlePhase.EndDay: BattleAction(b=>b.CancelEndDay()); break;
            case BattlePhase.RetreatChoice:
            case BattlePhase.Retreat: BattleAction(b=>b.CancelRetreat()); break;
            default: PauseBattle(); break;
        }
    }

    bool BattleInput(InputEvent e)
    {
        if (e is InputEventKey { Echo:true }) { GetViewport().SetInputAsHandled(); return true; }
        if(EnemyBriefingInput(e)) { GetViewport().SetInputAsHandled(); return true; }
        if(duelStage!=null) return DuelInput(e);
        if(battleNoticeMenu!=null)
        {
            if(e.IsActionPressed("ui_cancel") || e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true }
                or InputEventKey {Keycode:Key.Tab,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.Start,Pressed:true})
            {
                GetViewport().SetInputAsHandled();
                battleNoticeMenu();
                return true;
            }
            return false;
        }
        if (e is InputEventKey { Keycode:Key.Tab, Pressed:true } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Start, Pressed:true }) PauseBattle();
        else if (villageActions)
        {
            if (e.IsActionPressed("ui_cancel") || e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true})
                BackBattle();
            else return false;
        }
        else if ((e is InputEventKey {Keycode:Key.F,Pressed:true} or
            InputEventJoypadButton {ButtonIndex:JoyButton.X,Pressed:true}) &&
            Battle.Current.Phase==BattlePhase.Orders) ApplyCurrentOrder();
        else if (e is InputEventKey { Keycode:Key.C, Pressed:true } or
            InputEventJoypadButton { ButtonIndex:JoyButton.LeftShoulder, Pressed:true })
        {
            var field=Battle.Current;
            if(field.Phase==BattlePhase.TacticResult)
            {
                if(CanContinueTactics(field))
                    BattleAction(b=>b.ContinueTactics(RepeatTarget(field,terrainInk!.Land)));
            }
            else BattleAction(b=>b.Current.Phase==BattlePhase.Orders?b.OpenClashTactics():b.OpenTactics());
        }
        else if (e is InputEventKey { Keycode:Key.I, Pressed:true } ||
            e is InputEventJoypadButton { ButtonIndex:JoyButton.X, Pressed:true } && Battle.Current.Phase==BattlePhase.SelectUnit)
            BattleAction(b=>b.InspectUnit());
        else if (e is InputEventKey { Keycode:Key.X, Pressed:true } or
            InputEventJoypadButton { ButtonIndex:JoyButton.X, Pressed:true }) BattleAction(b=>b.Aim());
        else if (e is InputEventKey { Keycode:Key.E, Pressed:true } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Y, Pressed:true }) RequestEndDay();
        else if (e is InputEventKey { Keycode:Key.R, Pressed:true } or
            InputEventJoypadButton { ButtonIndex:JoyButton.RightShoulder, Pressed:true }) OpenRetreat();
        else if(e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true} &&
                Battle.Current.Phase==BattlePhase.ClashTactics) PauseBattle();
        else if (e.IsActionPressed("ui_cancel") || e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true}) BackBattle();
        else if (e.IsActionPressed("ui_accept")) PrimaryBattle();
        else if (e.IsActionPressed("ui_left")) MoveCursor(Pad.Left);
        else if (e.IsActionPressed("ui_right")) MoveCursor(Pad.Right);
        else if (e.IsActionPressed("ui_up")) MoveCursor(Pad.Up);
        else if (e.IsActionPressed("ui_down")) MoveCursor(Pad.Down);
        else return false;
        GetViewport().SetInputAsHandled();
        return true;
    }

    void PauseBattle()=>OpenMenu();
}
