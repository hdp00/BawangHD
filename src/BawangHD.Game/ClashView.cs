using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    static readonly string[] Branches=["武将","骑兵","弓兵","步兵"];
    WarriorSprites? warriors;
    WarriorSprites Warriors=>warriors??=new();
    void BranchIcon(Corps corps,int x,int y,int size,bool friendly)
    {
        int margin=size<50?6:0;
        panel.AddChild(new TextureRect {
            SelfModulate=new(1.25f,1.25f,1.25f),
            Texture=Warriors[friendly,corps],StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,FlipH=!friendly,
            Position=new(x-margin,y-margin),Size=new(size+2*margin,size+2*margin),
            TextureFilter=TextureFilterEnum.LinearWithMipmaps,MouseFilter=MouseFilterEnum.Ignore });
    }
    static readonly string[] Directives=["前进","后退","待机","包围","战术"];
    static readonly string[] ClashArtNames=["咒缚","挑衅","强弩","士气提升","火矢","爆炎"];
    static readonly (int X,int Y)[][] Diagrams=
    [
        [(1,5),(2,1),(2,2),(2,3),(3,4),(3,5),(3,6),(4,7),(4,8),(3,9),(5,9)],
        [(1,5),(2,4),(2,6),(3,3),(3,7),(4,2),(4,4),(4,6),(4,8),(5,1),(5,9)],
        [(1,5),(2,2),(2,4),(2,6),(2,8),(3,3),(3,5),(3,7),(4,4),(4,6),(5,5)],
        [(1,5),(2,4),(2,6),(3,3),(3,5),(3,7),(4,4),(4,6),(5,3),(5,5),(5,7)]
    ];

    const int ClashTop=108, OrderStrip=918, PlaybackStrip=984;
    static readonly string[] FormationNames=["一","二","三","四"];

    void ShowClash(Battlefield field)
    {
        PrepareEnemyBriefing(field);
        bool live=activeRound!=null;
        Reset(live?Page.Round:Page.Battle);
        int foot=live?PlaybackStrip:OrderStrip;
        var clash=activeRound?.Display??field.Clash;
        var friendly=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        var enemy=field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);
        var ram=session!.Memory(0);
        Band(0,0,1920,1080,"152c30","08181b",true);
        Band(0,0,778,ClashTop,"113b4c","0b2028");
        Band(1142,0,778,ClashTop,"201d24","4c2725");
        Box(0,ClashTop-3,1920,3,"c29b5b");
        Box(778,15,2,74,"745e40");
        Box(1140,15,2,74,"745e40");
        string arena=field.ClashGround switch
        {
            TerrainKind.Fort=>field.EnemyTurn?"城墙守卫":"攻城突击",
            TerrainKind.Forest=>"林间遭遇",
            TerrainKind.Water=>"水上交锋",
            TerrainKind.Mountain=>"山地交锋",
            _=>"平野交锋"
        };
        void Center(string text,int y,int size,Color color,bool ink=false)
        {
            var label=TextAt(text,780,y,size,color,ink);
            label.Size=new(360,0);
            label.HorizontalAlignment=HorizontalAlignment.Center;
        }
        Center(arena+" · 阵形"+FormationNames[field.Formation],6,34,gold,true);
        Center($"第 {field.Day} 日    "+(field.EnemyTurn?"敌军机动力 ":"机动力 ")+field.Mobility,56,23,ivory);

        void Forces(BattleUnit unit,bool ours)
        {
            int x=ours?126:1166,face=ours?24:1812;
            int at=0x3c0+12*unit.Officer;
            int hp=clash==null?-1:ours?clash.FriendlyHealth:clash.EnemyHealth;
            if(hp<0) hp=ram[at];
            string shade=ours?"83daf4":"ffab94";
            string name=OfficerName(unit.Officer);
            if(!Portrait(name,face,10,84)) BranchIcon(Corps.Officer,face,10,84,ours);
            TextAt(name,x+(ours?0:469),2,33,ivory,true);
            TextAt($"武力 {ram[at+1]}    智力 {ram[at+2]}",x+(ours?199:172),12,23,muted);
            var health=TextAt($"体力  {hp}",x+(ours?493:0),6,27,new(shade));
            Box(x,88,628,8,"020f15");
            var meter=Box(x,88,0,8,shade);
            void ShowHealth(int value)
            {
                if(value is <0 or >100) return;
                health.Text=$"体力  {value}";
                int width=628*value/100;
                meter.Size=new(width,8);
                meter.Position=new(ours?x:x+628-width,88);
            }
            ShowHealth(hp);
            if(live) refreshForces+=s=>ShowHealth(ours?s.FriendlyHealth:s.EnemyHealth);
            var count=TextAt($"兵力 {unit.Troops:N0}",x,48,24,gold);
            count.Name=ours?"OurStrength":"EnemyStrength";
            if(clash==null || !live && clash.Squads.Count==0) return;
            void ShowStrength(Skirmish snapshot)
            {
                // The officer's value is health, never part of the troop count.
                if(snapshot.Squads.Count>0)
                    count.Text=$"兵力 {snapshot.Squads.Where(s=>s.Friendly==ours && s.Corps!=Corps.Officer).Sum(s=>s.Strength):N0}";
            }
            ShowStrength(clash);
            if(live) refreshForces+=ShowStrength;
            for(int i=1;i<=3;i++)
            {
                int left=x+146+(i-1)*166,branch=i;
                BranchIcon((Corps)i,left,49,30,ours);
                var total=TextAt(Branches[i]+"  …",left+39,48,22,ivory);
                void ShowTotal(Skirmish snapshot)
                {
                    int remaining=snapshot.Squads.Where(p=>p.Friendly==ours && (int)p.Corps==branch).Sum(p=>p.Strength);
                    total.Text=$"{Branches[branch]}  {remaining}";
                }
                if(clash.Squads.Count>0) ShowTotal(clash);
                if(live) refreshForces+=ShowTotal;
            }
        }
        Forces(friendly,true);
        Forces(enemy,false);

        Band(0,foot,1920,1080-foot,"183631","0a1a20",true);
        Box(0,foot,1920,3,"c8a468");
        status.Position=new(28,1046);
        status.Size=new(1864,0);
        status.AddThemeFontSizeOverride("font_size",21);
        if(field.Phase==BattlePhase.Formation)
        {
            ClashFormations(field);
            return;
        }

        // Ground and figures use the same logical 16 x 10 board. No cropped edges or changed cell coordinates.
        var terrain=field.ClashGround??TerrainKind.Plain;
        var size=new Vector2(1328,600);
        var scale=new Vector2(1920/size.X,(foot-ClashTop)/size.Y);
        var origin=new Vector2(0,ClashTop);
        panel.AddChild(new ClashGround {Face=body,Terrain=terrain,Mirror=field.EnemyTurn,Position=origin,Size=size,
            Scale=scale,ClipContents=true,MouseFilter=MouseFilterEnum.Ignore});
        if(!live && clash!.Squads.Count==0 && field.Phase==BattlePhase.Orders)
        {
            // B548 has not initialized the squads yet. Only illustrate the selected formation.
            bool solo=friendly.Troops==0;
            int w=terrain==TerrainKind.Fort && field.EnemyTurn?416:562;
            string hint=solo?"武将独战":"阵形"+FormationNames[field.Formation]+"  ·  示意";
            Band(30,218,w,70,"081b24ee","10252285");
            TextAt(hint,54,226,33,gold,true);
            if(solo) BranchIcon(Corps.Officer,132,427,176,true);
            else Diagram(field.Formation,25,277,w/6,52);
            Band(30,804,w,57,"081b24ee","10252285");
            TextAt(solo?"兵力耗尽，请向武将下令":"执行军令后列阵",52,814,24,ivory);
        }
        else
        {
            var soldiers=new Warband {Sprites=Warriors,Face=body,Position=origin,Size=size,Scale=scale,
                ClipContents=true,MouseFilter=MouseFilterEnum.Ignore};
            panel.AddChild(soldiers);
            if(live)
            {
                warband=soldiers;
                UpdateSquads(clash!);
                RoundControls(field);
                return;
            }
            soldiers.Publish(clash!);
        }
        switch(field.Phase)
        {
            case BattlePhase.Orders: ClashOrders(field); break;
            case BattlePhase.ClashTactics: ClashArts(field,friendly,enemy); break;
            default: ClashMessage(field); break;
        }
        status.MoveToFront();
    }

    void Diagram(int formation,int x,int y,int dx,int dy)
    {
        foreach(var (a,b) in Diagrams[formation])
        {
            int left=x+a*dx,top=y+b*dy;
            if(a==1) BranchIcon(Corps.Officer,left-25,top-24,84,true);
            else
            {
                Box(left,top,34,34,"143d54e6");
                Box(left,top+32,34,2,"f1d291");
                TextAt("◆",left+5,top-2,23,new("a4e2ff"));
            }
        }
    }

    void ClashFormations(Battlefield field)
    {
        TextAt("选择我军阵形",42,146,41,gold,true);
        TextAt("点击阵图采用该阵形，随后分配军令。",498,168,25,muted);
        for(int i=0;i<4;i++)
        {
            int k=i,x=40+i*462;
            bool selected=field.Formation==i;
            void Choose()=>CombinedBattleAction(b=>
            {
                var f=b.Current;
                for(int j=0;j<3 && f.Formation!=k;j++) f=b.ChangeFormation(Pad.Right);
                if(f.Formation!=k) throw new InvalidOperationException("无法核对所选阵形。");
                return b.ConfirmFormation();
            });
            var choose=ActionAt("",x,228,446,Choose,selected,632);
            choose.Name="Formation"+k;
            choose.AccessibilityName="采用阵形"+FormationNames[i];
            Diagram(i,x-5,224,74,52);
            var name=TextAt("阵形"+FormationNames[i],x,757,34,ivory,true);
            name.Size=new(446,48);
            name.HorizontalAlignment=HorizontalAlignment.Center;
            if(selected) choose.GrabFocus();
        }
        TextAt("骑将标示武将位置。选择阵形后，执行军令才开战。",42,952,26,ivory);
        ActionAt("战场菜单",1588,944,306,PauseBattle,false,78);
        status.Text="方向键选择阵形，回车或手柄 A 确认。";
        status.MoveToFront();
    }

    // Each column is an independent order. Changing one does not change the meaning of
    // any other control, and a uniform order is still one atomic undo.
    void ClashOrders(Battlefield field)
    {
        var clash=field.Clash!;
        bool uniform=clash.Orders.All(v=>v==clash.Orders[0]);
        bool special=clash.Orders[0]==TroopOrder.Tactics;
        bool blocked=special && clash.EffectActive;
        for(int row=-1;row<4;row++)
        {
            int k=row,left=22+(row+1)*312;
            string group=row<0?"全军":Branches[row];
            int current=row>=0?(int)clash.Orders[row]:uniform?(int)clash.Orders[0]:-1;
            bool focused=row==clash.Row;
            if(row>=0) BranchIcon((Corps)row,left+8,929,35,true);
            TextAt(row<0?"全军同令":group,left+(row<0?7:55),927,25,row<0?gold:ivory,true);
            var summary=TextAt(current<0?"分兵种":Directives[current],left+150,931,21,current<0?muted:gold);
            summary.Size=new(144,32);
            summary.HorizontalAlignment=HorizontalAlignment.Right;
            if(focused) Box(left,920,297,3,"edc674");
            if(row<3) Box(left+303,932,1,104,"57706f");
            for(int i=0;i<4;i++)
            {
                int command=i;
                var button=ActionAt(Directives[i],left+i*75,973,71,()=>
                {
                    if(command!=current || (k>=0 && !focused)) ChooseOrder(k,command);
                },current==i,64);
                button.Name=OrderButtonName(k,i);
                button.AccessibilityName=group+" · "+Directives[i];
                button.AddThemeFontSizeOverride("font_size",23);
                if(current==i)
                {
                    Box(left+i*75+8,1031,55,3,"efd289");
                    if(focused) button.GrabFocus();
                }
            }
        }
        ActionAt("菜单",1588,928,118,PauseBattle,false,50).AddThemeFontSizeOverride("font_size",23);
        RepeatControl(1714,928,180,50);
        if(clash.MidFight && !special)
        {
            var arts=ActionAt(clash.EffectActive?"战术生效中":$"战术 {clash.Points} 点",
                1588,985,140,()=>BattleAction(b=>b.OpenClashTactics()),false,66);
            arts.Disabled=clash.EffectActive;
            arts.AddThemeFontSizeOverride("font_size",21);
            arts.TooltipText="武将临阵战术";
        }
        bool wide=!clash.MidFight || special;
        var primary=ActionAt(special?"选择战术":"执行军令",wide?1588:1736,985,wide?306:158,PrimaryBattle,true,66);
        primary.Disabled=blocked;
        if(special && !blocked) primary.GrabFocus();
        status.Text=blocked?"本方战术仍在生效，请先改选武将军令。":
            clash.OfficerAlone && clash.Orders[0]==TroopOrder.Hold?"只剩武将，当前待机。请在武将栏选择前进或后退。":
            "点兵种下方的军令即可改令。全军同令会覆盖四列，点「执行军令」后交战。";
    }

    static string OrderButtonName(int row,int command)=>$"Order{row+1}_{command}";

    void ClashArts(Battlefield field,BattleUnit friendly,BattleUnit enemy)
    {
        var art=field.Clash!;
        int cost=Skirmish.Cost(art.Art);
        // Keep the two-column arrangement in sync with the cartridge cursor.
        for(int i=0;i<6;i++)
        {
            int id=i,fee=Skirmish.Cost(i);
            var pick=ActionAt($"{ClashArtNames[i]}　{fee}",28+i%2*245,927+i/2*50,234,
                ()=>BattleAction(b=>b.SelectClashArt(id)),i==art.Art,44);
            pick.AddThemeFontSizeOverride("font_size",23);
            pick.Disabled=fee>art.Points;
            if(i==art.Art && !pick.Disabled) pick.GrabFocus();
        }
        var preview=ClashPreview.Read(session!.Memory(0),friendly.Officer,enemy.Officer,field.EnemyTurn,field.ClashGround);
        (string benefit,string detail)=art.Art switch
        {
            0=>("咒缚敌军　成功率 "+Chance(50),"成功后限制敌军行动"),
            1=>("邀战单挑　成功率 "+Chance(preview.Challenge),
                preview.Challenge==0?"攻城方无法挑衅城内守将":"成功后进入单挑"),
            2=>("增强弓兵攻击","损失由后续交锋决定"),
            3=>("我军士气提升 5 至 9","效果结束后恢复原值"),
            4=>("弓兵发射火矢","损失由后续交锋决定"),
            _=>("爆炎 · 落点周围一格",$"步弓 −{SpanText(preview.Foot)}　骑 −{SpanText(preview.Cavalry)}　武将体力 −{SpanText(preview.Officer)}")
        };
        TextAt(benefit,548,925,27,art.Art<=1?ChanceColor(art.Art==0?50:preview.Challenge):ivory);
        TextAt(art.Points<cost?"战术点不足":$"战术点　{art.Points} → {art.Points-cost}",1030,925,25,gold);
        TextAt(detail,548,972,24,ivory);
        status.Position=new(548,1021);
        status.Size=new(900,0);
        status.Text=(art.Art==5?"爆炎可能落空，命中按余量扣减。":"确认后扣战术点。")+"右键暂停　Esc / B 不施展，待机继续交战。";
        ActionAt("施展"+ClashArtNames[art.Art],1484,931,405,PrimaryBattle,true,61).Disabled=cost>art.Points;
        ActionAt("不施展，继续交战",1484,1001,405,BackBattle,false,61);
        ActionAt("菜单",1309,931,151,PauseBattle,false,61);
    }

    void ClashMessage(Battlefield field)
    {
        var clash=field.Clash!;
        if(field.Phase==BattlePhase.ClashResult)
        {
            string message=clash.Art switch
            {
                0=>clash.Bound?"咒缚成功":"咒缚失败",
                1=>clash.DuelAccepted?"挑战成功，进入单挑":"对方拒绝单挑",
                _=>ClashArtNames[clash.Art]+"已施展"
            };
            TextAt(clash.OpposingArt?"敌方战术":"我方战术",33,952,33,gold,true);
            TextAt(message,262,953,30,ivory);
            TextAt($"我方战术点　{clash.Points}",979,960,25,gold);
        }
        else if(field.Phase==BattlePhase.DuelOffer)
        {
            string challenger=OfficerName(session!.Memory()[0x42c]);
            TextAt(challenger+"发起单挑",33,941,35,gold,true);
            TextAt("应战后武将单挑，拒绝则继续当前军令。",33,998,24,ivory);
            ActionAt("接受单挑",626,948,285,()=>BattleAction(b=>b.SelectDuelOffer(true)),clash.Row==0,76);
            ActionAt("继续交战",925,948,285,()=>BattleAction(b=>b.SelectDuelOffer(false)),clash.Row==1,76);
            status.Text="选择是否应战，回车或手柄 A 确认。";
        }
        else
        {
            string note=field.Phase switch
            {
                BattlePhase.Withdrawal=>field.EnemyWithdrawing ? "敌将已撤出交战区域。" : "我军武将已撤出交战区域。",
                BattlePhase.Injury when field.EnemyWithdrawing && clash.EnemyHealth==0=>"敌将撤离时负伤，体力耗尽。　确认后查看战果。",
                BattlePhase.Injury when !field.EnemyWithdrawing && clash.FriendlyHealth==0=>"我将撤离时负伤，体力耗尽。　确认后查看战果。",
                BattlePhase.Injury when field.EnemyWithdrawing=>$"敌将剩余体力 {clash.EnemyHealth}。　确认后返回战场。",
                BattlePhase.ClashPause=>$"我将体力　{clash.FriendlyHealth}　敌将体力　{clash.EnemyHealth}　　继续执行当前军令。",
                BattlePhase.Injury=>$"我军武将剩余体力 {clash.FriendlyHealth}。　确认后返回战场。",
                BattlePhase.Fallen when field.EnemySurrendered=>field.CommanderDefeated || field.AttackerDefeated ?
                    "敌军主将投降。　确认后查看战报。" : "敌将投降，退出交战。　确认后返回战场。",
                BattlePhase.Fallen when field.AttackerDefeated=>"敌军主将落败，守城成功。　确认后查看战报。",
                BattlePhase.Fallen when field.Defending && field.ActiveSlot==0 && clash.FriendlyHealth==0=>
                    "守城主将落败。　确认后查看战报。",
                BattlePhase.Fallen when field.AttackingCommanderLost=>
                    "我军主将落败。　确认后结算损失，余部撤军。",
                _=>clash.FriendlyHealth==0 ? "我军武将战败。" : "敌军武将战败。"
            };
            TextAt(PhaseText(field.Phase),33,949,35,gold,true);
            CopyAt(note,277,955,956,26,ivory);
        }
        string label=field.Phase switch
        {
            BattlePhase.ClashResult=>clash.DuelAccepted?"进入单挑":"继续交战",
            BattlePhase.ClashPause=>"继续交战",
            BattlePhase.DuelOffer=>clash.Row==0?"确认应战":"确认拒绝",
            BattlePhase.Withdrawal=>"继续",
            BattlePhase.Injury when clash.FriendlyHealth==0 || clash.EnemyHealth==0=>"查看战果",
            BattlePhase.Fallen when field.AttackerDefeated=>"查看战报",
            BattlePhase.Fallen when field.CommanderDefeated=>"结算胜利",
            BattlePhase.Fallen when field.Defending && field.ActiveSlot==0 && clash.FriendlyHealth==0=>"查看战报",
            BattlePhase.Fallen when field.AttackingCommanderLost=>"结算战败",
            _=>"返回战场"
        };
        ActionAt("战场菜单",1247,948,275,PauseBattle,false,76);
        ActionAt(label,1538,948,351,PrimaryBattle,true,76).GrabFocus();
    }

    void ApplyCurrentOrder()
    {
        var clash=Battle.Current.Clash!;
        int command=(int)clash.Orders[clash.Row];
        if(command>=4) { status.Text="临阵战术只限武将使用。"; return; }
        ChooseOrder(-1,command);
    }

    // One undo for the whole selection, including the return to the original row.
    void ChooseOrder(int row,int command)
    {
        BattleAction(b=>
        {
            var f=b.Current;
            int original=f.Clash!.Row;
            var prior=SaveSlot.Pack(session!);
            try
            {
                void SelectRow(int i)
                {
                    for(int j=0;j<3 && f.Clash!.Row!=i;j++) f=b.ChangeOrder(Pad.Down);
                }
                for(int n=0;n<(row<0?4:1);n++)
                {
                    int k=row<0?(original+n)%4:row;
                    if(row<0 && (int)f.Clash!.Orders[k]==command) continue;
                    SelectRow(k);
                    int count=f.Clash!.OrderCount(k);
                    for(int j=0;j<count && (int)f.Clash!.Orders[k]!=command;j++) f=b.ChangeOrder(Pad.Left);
                    if(f.Clash!.Row!=k || (int)f.Clash.Orders[k]!=command)
                        throw new InvalidOperationException("无法核对军令，已取消选择。");
                }
                if(row<0) SelectRow(original);
                return f;
            }
            catch { SaveSlot.Load(session!,prior); throw; }
        });
    }
}
