using BawangHD;
using Godot;
using System.Linq;

public partial class Main
{
    static string TacticHint(int id)=>id switch
    {
        0=>"焚烧林地、平地或聚落中的敌军",1=>"消耗林地或山地敌将的体力",2=>"牵制林地或山地的敌军",
        3=>"伏击林地或山地的敌军",4=>"攻击水中的敌军",5=>"瞄准敌方主将，烧毁军米",
        6=>"紧邻城寨，攻击寨中敌军",7=>"选择身旁有同伴的林地或山地敌军，一同攻击",
        8=>"争取城寨外的敌将倒戈",9=>"从山地或城寨攻击相邻的寨外敌军，消耗体力与兵力",
        10=>"牵制相连的水上敌军",11=>"在林地分出一百兵布伏，同一方只能设一处伏兵",
        12=>"攻击相连的水上敌军",13=>"从城寨射击相邻敌军",
        14=>"攻击相连且不在城寨内的敌军",15=>"使非水域、非城寨的敌军受困，换日时可能损兵",_=>""
    };

    int TacticFontSize(string text,int width,int size)
    {
        while(size>15 && body.GetStringSize(text,HorizontalAlignment.Left,-1,size).X>width) size--;
        return size;
    }

    static string TacticChoice(int id,int cost,int mobility,bool available,bool ambushFree,BattleUnit[] targets)
    {
        string detail=cost>mobility?$"机动力不足，当前仅有 {mobility} 点":
            !available?ambushFree?"须在林地且至少有 100 兵":"已有伏兵，不能重复设伏":
            id==11?"可在原地设伏":
            targets.Length==0?"范围内没有合适目标":
            targets.Length==1?"唯一目标　"+OfficerName(targets[0].Officer):
            $"可选 {targets.Length} 队";
        return $"{TacticState.Name(id)}　消耗 {cost} 点机动力　·　{detail}\n{TacticHint(id)}。";
    }

    static string TacticOutcome(int id,bool failed,int value,int health,bool enemy)
    {
        if(failed) return "计策未奏效";
        string side=enemy?"我军":"敌军";
        return id switch
        {
            1=>$"{side}武将体力 −{value}",
            2 or 10 or 15=>$"{side}目标受困　{value}",
            5=>$"{side}损失军米　{value:N0}",
            8=>$"{OfficerName((byte)value)}已倒戈",
            9=>$"兵力 −{value}　体力 −{health}",
            11=>enemy?"敌军布下伏兵":"已分出一百兵设伏",
            _=>$"{side}损失兵力　{value:N0}"
        };
    }

    void EnemyTacticControls(Battlefield field)
    {
        var result=field.EnemyEffect;
        Box(1508,317,366,211,"462a2b");
        Box(1508,317,5,211,"cb7856");
        var target=field.EnemyTacticTarget;
        var caster=field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);
        string actor=OfficerName(caster.Officer);
        TextAt(result==null ? (actor.Length<=3 ? actor : "敌将")+"施计" : TacticState.Name(result.Id),1534,339,43,ivory,true);
        if(result==null) Portrait(actor,1785,333,65);
        if(target!=null)
        {
            TextAt($"{OfficerName(target.Officer)}　余 {target.Troops:N0} 兵",1534,409,24,ivory);
            Portrait(OfficerName(target.Officer),1785,333,65);
        }
        string note=result==null ? "等待施计结果" :
            field.FallenByTactic is byte fallen ? OfficerName(fallen)+"已战死" :
            TacticOutcome(result.Id,result.Failed,result.Effect,field.HealthLoss,true);
        TextAt(note,1534,target==null?440:466,25,gold);
        TextAt(result?.Id==5 ? $"我军余米　{field.Friendly.Rice:N0}" : $"我军剩余　{field.Friendly.Troops:N0} 兵",1508,575,25,ivory);
        TextAt($"敌军米　{field.Enemy.Rice:N0}",1508,629,24,muted);
        ActionAt(result==null ? "查看结果" : field.FriendlyCommanderLost ? "查看战报" : "继续",1508,722,366,PrimaryBattle,true,70);
        ActionAt("战场菜单",1508,914,366,PauseBattle,false,66);
        status.Position=new Vector2(36,terrainCity==0?1006:981);
        EnemyBriefingControls(field,actor,target,note);
        status.MoveToFront();

    }

    bool CanContinueTactics(Battlefield field)=>field.Phase==BattlePhase.TacticResult &&
        field.TacticLoss==null && field.Tactic!.Ids.Any(id=>TacticState.MobilityCost(Rom,id)<=field.Mobility);

    BattleUnit? RepeatTarget(Battlefield field,BattleTerrain land)=>!CanContinueTactics(field) ||
        TacticState.MobilityCost(Rom,field.Tactic!.Id)>field.Mobility ? null :
        field.Enemy.Units.FirstOrDefault(target=>target.Slot==field.EnemySlot &&
            TacticState.Eligible(field.Tactic.Id,field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot),
                target,land,field.Enemy.Units));

    static string SpanText(EffectRange bounds)=>bounds.Minimum==bounds.Maximum?
        bounds.Minimum.ToString():$"{bounds.Minimum}–{bounds.Maximum}";

    static string LeftText(int stock,EffectRange loss)=>SpanText(new(stock-loss.Maximum,stock-loss.Minimum));

    static (string Main,string Detail) PreviewText(int id,TacticPreview effect,int count,int hp,int soldiers,int rice)
    {
        string troops=SpanText(effect.Soldiers);
        string health=SpanText(effect.Health);
        string status=SpanText(effect.Status);
        return id switch
        {
            1=>($"成功时敌将体力 −{health}",$"剩余体力 {LeftText(hp,effect.Health)}"+(effect.Health.Maximum>=hp?"，有战死风险":"")),
            2=>($"敌军受困　计数 {status}","受困期间无法移动"),
            5=>($"成功可烧毁 {SpanText(effect.Rice)} 米",$"军粮 {rice} → {LeftText(rice,effect.Rice)} 米"),
            7 or 12 or 14=>($"敌军合计损兵 {troops}",$"橙框内 {count} 队余 {LeftText(effect.Hits.Sum(h=>h.Unit.Troops),effect.Soldiers)} 兵"),
            8 when effect.Roll.Threshold==0=>("无法笼络","目标忠诚达到 71"),
            8=>("成功后敌将倒戈","所部一同加入我军"),
            9 when effect.Health.Minimum>=hp=>("成功时敌将战死",$"敌将体力 −{health}"),
            9=>($"成功时敌军损兵 {troops}",$"余兵 {LeftText(soldiers,effect.Soldiers)}　体力 −{health}"),
            10=>($"敌军受困　计数 {status}",$"橙框内 {count} 队无法移动"),
            11=>($"中伏预计损兵 {troops}","至多扣除该队现有兵力"),
            15=>($"敌军受困　计数 {status}",effect.NextDay is {} loss?
                $"换日预计损兵 {SpanText(loss)}":"当前换日条件下无兵损"),
            _=>($"成功时敌军损兵 {troops}",$"兵力 {soldiers} → {LeftText(soldiers,effect.Soldiers)}")
        };
    }

    void TacticControls(Battlefield field,BattleTerrain land,byte[] ram,TacticalChart? chart)
    {
        var t=field.Tactic!;
        var unit=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        string name=TacticState.Name(t.Id);
        string actor=OfficerName(unit.Officer);
        int cost=TacticState.MobilityCost(Rom,t.Id);
        bool menu=field.Phase==BattlePhase.Tactics;
        bool aiming=field.Phase==BattlePhase.TacticTarget;
        var targets=field.Enemy.Units.Where(u=>TacticState.Eligible(t.Id,unit,u,land,field.Enemy.Units)).ToArray();
        bool ready=field.Phase==BattlePhase.TacticReady;
        var repeat=RepeatTarget(field,land);
        var marked=targets.FirstOrDefault(u=>(u.X,u.Y)==(field.CursorX,field.CursorY));
        string breakdown="";
        string range=t.Id is 6 or 9 or 13?"上下左右 1 格":"射程 5 格";
        bool canAmbush=t.Id!=11 || TacticState.Eligible(11,unit,unit,land,field.Enemy.Units,field.AmbushAvailable);
        string selectedHint="";
        if (menu)
        {
            // The heading names the actual selection. A mouse preview must not move
            // the cartridge cursor, change the highlighted targets or issue an order.
            TextAt("当前　"+name,1508,249,26,gold);
            TextAt("消耗 "+cost+" 点",1760,252,22,ivory);
            var footer=status;
            int pitch=t.Ids.Count>10 ? 49 : 66;
            for(int i=0;i<t.Ids.Count;i++)
            {
                int id=t.Ids[i],price=TacticState.MobilityCost(Rom,id);
                var valid=field.Enemy.Units.Where(u=>TacticState.Eligible(id,unit,u,land,field.Enemy.Units)).ToArray();
                var only=valid.Length==1 ? valid[0] : null;
                string label=TacticState.Name(id);
                if(only!=null) label+=only.Slot%10==0 ? "→主将" : $"→{UnitNumber(field,only)}号";
                bool available=id!=11 || TacticState.Eligible(11,unit,unit,land,field.Enemy.Units,field.AmbushAvailable);
                int x=1508+192*(i%2),y=313+pitch*(i/2);
                var button=ActionAt(label,x,y,174,
                    ()=>BattleAction(b=>b.PreviewTactic(id,only)),i==t.Selected,pitch-6);
                button.Alignment=HorizontalAlignment.Left;
                foreach(string state in new[]{"normal","hover","pressed","hover_pressed","disabled"})
                {
                    var style=button.GetThemeStylebox(state);
                    style.ContentMarginLeft=10;
                    style.ContentMarginRight=41;
                }
                button.AddThemeFontSizeOverride("font_size",TacticFontSize(label,122,23));
                button.Size=new(174,pitch-6);
                button.Disabled=price>field.Mobility || !available;
                var fee=TextAt(price.ToString(),x+134,y,21,button.Disabled?muted:gold);
                fee.Size=new(32,pitch-6);
                fee.HorizontalAlignment=HorizontalAlignment.Center;
                fee.VerticalAlignment=VerticalAlignment.Center;
                var hint=TacticChoice(id,price,field.Mobility,available,field.AmbushAvailable,valid);
                if(i==t.Selected) selectedHint=hint;
                button.AccessibilityName=hint;
                // Only motion counts. Rebuilding this page after a key press can
                // create a fresh button under a stationary mouse.
                button.GuiInput+=e=>
                {
                    if(e is InputEventMouseMotion) footer.Text=hint;
                };
                button.MouseExited+=()=>
                {
                    if(footer==status && footer.Text==hint) footer.Text=selectedHint;
                };
            }
            if (t.Ids.Count<=10)
            {
                Box(1508,650,365,2,"9e754a");
                TextAt("箭头指预览目标，右侧数字为消耗",1508,662,21,muted);
            }
        }
        else
        {
            TextAt(aiming ? $"{range}　　消耗 {cost} 机动力" :
                actor+"　　"+unit.Troops.ToString("N0")+" 兵",1508,249,26,gold);
            Box(1508,329,365,191,"1d3744");
            Box(1508,329,5,191,"bf9454");
            // A sole legal target need not be the current cursor (notably fire arrows).
            var aim=t.Id==11 && ready?unit:marked;
            bool preview=(aiming || ready) && aim!=null;
            TextAt(name,1531,344,name.Length>3?34:42,ivory,true);
            string note=field.Phase switch
            {
                BattlePhase.TacticRejected when t.Id==5=>"火箭只能瞄准敌方主将",
                BattlePhase.TacticRejected=>"目标不符合施计条件",
                BattlePhase.TacticTarget when t.Id==5=>targets.Length>0 ? "请定位敌方主将" : "敌方主将在射程外",
                BattlePhase.TacticTarget=>targets.Length>0?$"可选目标　{targets.Length} 队":"射程内没有合适目标",
                BattlePhase.TacticResult when field.FallenByTactic is byte fallen=>OfficerName(fallen)+"已战死",
                BattlePhase.TacticResult=>TacticOutcome(t.Id,t.Failed,t.Effect,field.HealthLoss,false),
                _=>$"消耗机动力　{cost}"
            };
            if(!preview || aim==null) TextAt(note,1534,446,24,gold);
            else
            {
                var effect=TacticPreview.Read(Rom,ram,field,land,unit,aim,t.Id);
                int count=t.Id==10?TacticState.Affected(t.Id,aim,land,field.Enemy.Units).Count:effect.Hits.Count;
                var (benefit,detail)=PreviewText(t.Id,effect,count,ram[0x3c0+12*aim.Officer],aim.Troops,field.Enemy.Rice);
                int chance=effect.Roll.Threshold;
                if(t.Id!=11)
                    TextAt("成功率 "+Chance(chance),1701,356,23,ChanceColor(chance));
                else TextAt("原地设伏",1733,356,21,muted);
                TextAt(benefit,1531,417,TacticFontSize(benefit,325,26),chance==0?new Color("ffa586"):gold);
                TextAt(detail,1531,466,TacticFontSize(detail,325,22),muted);
                if(ready)
                {
                    string target=t.Id==11?$"分出 100 兵，余 {unit.Troops-100:N0} 兵":
                        $"{OfficerName(aim.Officer)}　　距离 {effect.Roll.Distance} 格";
                    TextAt(target,1508,549,24,ivory);
                    TextAt($"消耗 {cost}　　余机动力 {field.Mobility-cost}",1508,611,24,muted);
                }
                if(effect.Hits.Count>1)
                {
                    string Hits(int start)=>string.Join("　",effect.Hits.Skip(start).Take(5)
                        .Select(h=>$"{OfficerName(h.Unit.Officer)} −{SpanText(h.Loss)}"));
                    breakdown="预计损兵　"+Hits(0);
                    if(effect.Hits.Count>5) breakdown+="\n"+Hits(5);
                    if(effect.Hits.Count>10) breakdown+="　其余见战场";
                    if(chart!=null)
                    {
                        var previous=chart.Describe;
                        chart.Describe=(x,y)=>
                        {
                            var hit=effect.Hits.FirstOrDefault(h=>h.Unit.X==x && h.Unit.Y==y);
                            return (previous?.Invoke(x,y)??"")+(hit.Unit==null?"":$"　预计损兵 {SpanText(hit.Loss)}，余 {LeftText(hit.Unit.Troops,hit.Loss)} 兵");
                        };
                    }
                }
            }
            if (aiming)
            {
                if(targets.Length>0)
                {
                    int at=System.Array.FindIndex(targets,u=>(u.X,u.Y)==(field.CursorX,field.CursorY));
                    var target=targets[(at+1)%targets.Length];
                    bool locked=at>=0 && targets.Length==1;
                    var locate=ActionAt((locked?"已瞄准　":at>=0?"下一队　":"定位　")+OfficerName(target.Officer),1508,545,366,
                        ()=>BattleAction(b=>b.PointAt(target.X,target.Y)),false,65);
                    locate.Disabled=locked;
                    locate.AddThemeFontSizeOverride("font_size",26);
                }
                foreach(var (dir,label,i) in new[]{(Pad.Left,"←",0),(Pad.Up,"↑",1),(Pad.Down,"↓",2),(Pad.Right,"→",3)})
                    ActionAt(label,1508+i*96,641,78,()=>MoveCursor(dir),false,58).AddThemeFontOverride("font",body);
            }
            else if(CanContinueTactics(field))
            {
                TextAt($"敌军米 {field.Enemy.Rice:N0}　我军金 {field.Friendly.Gold:N0}",1508,541,24,muted);
                if(repeat!=null)
                {
                    string target=OfficerName(repeat.Officer);
                    var again=ActionAt($"再用{name} · {target}  {cost}",1508,613,366,
                        ()=>BattleAction(b=>b.ContinueTactics(repeat)),true,72);
                    again.AddThemeFontSizeOverride("font_size",TacticFontSize(again.Text,342,24));
                    again.TooltipText="预览同一目标与消耗，确认施计后才扣机动力。";
                }
                ActionAt("另选计策",1508,814,366,()=>BattleAction(b=>b.ContinueTactics()),repeat==null,60);
            }
            else if(!ready)
            {
                TextAt($"敌军米　{field.Enemy.Rice:N0}",1508,555,24,muted);
                TextAt($"我军金　{field.Friendly.Gold:N0}",1508,609,24,muted);
            }
        }
        string primary=field.Phase switch
        {
            BattlePhase.Tactics=>cost>field.Mobility ? "机动力不足" : !canAmbush?"无法设伏":t.Id==11?"原地设伏":"选择目标",
            BattlePhase.TacticTarget=>"确认目标",
            BattlePhase.TacticReady=>"施计",
            BattlePhase.TacticRejected=>"重选计策",
            BattlePhase.TacticResult when field.TacticLoss!=null=>field.Defending?"查看战报":"结算胜利",
            BattlePhase.TacticResult when field.Mobility==0=>"交由敌军行动",
            _=>"返回战场"
        };
        ActionAt(primary,1508,722,366,PrimaryBattle,!CanContinueTactics(field),70).Disabled=menu && (cost>field.Mobility || !canAmbush);
        if (menu || aiming) ActionAt(menu?"返回选将":"重选计策",1508,814,366,BackBattle,false,60);
        if(ready && CanUnlockTactic) ActionAt("撤销锁定",1508,814,366,BackBattle,false,60);
        ActionAt("战场菜单",1508,914,366,PauseBattle,false,66);
        TextAt("Tab　/　手柄 Start",1555,1001,21,muted);
        status.Position=new Vector2(36,terrainCity==0?1006:981);
        status.Text=field.Phase switch
        {
            BattlePhase.Tactics=>selectedHint,
            BattlePhase.TacticTarget when marked!=null=>TacticHint(t.Id)+"。　点金框或按确认锁定，右键或 B 重选。",
            BattlePhase.TacticTarget when targets.Length==0=>TacticHint(t.Id)+"。　范围内没有合适目标，右键或 B 重选。",
            BattlePhase.TacticTarget=>TacticHint(t.Id)+"。　金框提示目标，右键或 B 重选。",
            BattlePhase.TacticReady when CanUnlockTactic=>t.Id==11?"确认后将分出一百兵。右键或 B 重选计策。":"确认后施计，失败也会消耗机动力。右键或 B 撤销锁定。",
            BattlePhase.TacticReady=>t.Id==11?"确认后将分出一百兵。":"目标已锁定。确认后施计。",
            BattlePhase.TacticRejected=>"未消耗机动力。确认返回计策列表。",
            BattlePhase.TacticResult when field.TacticLoss!=null=>"敌军主将已离开原阵营。确认后查看战果。",
            BattlePhase.TacticResult when field.Mobility==0=>"机动力已耗尽。确认后由敌军行动。",
            BattlePhase.TacticResult when repeat!=null && targets.Length>1=>"点金框更换目标，或点「再用」预览原目标。确认后才扣机动力。",
            BattlePhase.TacticResult when repeat!=null=>"点「再用」或按 C / 手柄 LB 预览同一目标。确认后才扣机动力。",
            BattlePhase.TacticResult when CanContinueTactics(field)=>"点「另选计策」或按 C / 手柄 LB 为本将选择其他计策。",
            _=>"确认返回战场，继续下达军令。"
        };
        if(breakdown.Length>0)
        {
            status.AddThemeFontSizeOverride("font_size",22);
            status.Text=breakdown+(breakdown.Contains('\n')?"":aiming?
                "\n点金框或按确认锁定，右键或 B 重选。":"\n确认后扣除机动力，失败也会消耗。");
        }
        status.MoveToFront();

    }
}
