using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    // HD captions describe the actions dispatched by 17:B47E.
    static readonly string[] Moves=["进攻","撤离","强攻","投降","计谋","查看","舍身"];
    static readonly string[] DuelPlans=["劝降","激将"];
    static readonly string[] MoveHints=[
        "普通攻击，伤害较低。",
        "尝试脱离单挑。对手可能追击，撤离时仍可能落败。",
        "全力攻击，可能落空。",
        "投降会将武将交给对方，转入对方后备。",
        "劝降对手，或用激将法限制对方计谋。",
        "查看双方的能力与兵力，返回后可继续下令。",
        "命中时伤害加倍，失手会自损 10 至 30 点体力，可能落败。"
    ];

    // Button order is independent of the two-column native menu.
    static readonly int[] MoveOrder=[0,2,4,5,1,3,6];
    DuelArt? duelStage;
    string lastDuelNote="";

    // Only cartridge prompts with no choice and no final result can be chained.
    // BB89 has already written pursuit damage. Leave its outcome for the player.
    static bool AutomaticDuelNotice(Battlefield field)=>field.Duel is {Result:null,Leaving:false} d &&
        !field.CommanderDefeated && !field.AttackerDefeated && !field.FriendlyCommanderLost &&
        (d.Step is DuelStep.Impact or DuelStep.Opening ||
         d.Step==DuelStep.Dialogue && d.Notice is DuelNotice.Retreat or DuelNotice.Pursuit or DuelNotice.OfferSurrender);

    Button DuelSequence(DuelArt art,string detail)
    {
        long frame=session!.Frame;
        art.Hold=seekOnLoad;
        var playback=DuelButton("",1136,954,232,78,()=>
        {
            if(art.Hold && art.CanReplay) ToggleDuelPlayback();
            else SkipDuelNotices();
        },true);
        var pause=DuelButton("",1395,954,232,78,()=>art.TogglePause?.Invoke());
        void Caption()
        {
            pause.Text=art.Hold?"恢复连播":"暂停连播";
            bool single=art.Hold && art.CanReplay;
            playback.Text=single?(art.Playing?"查看结果":"重看动作"):"跳过过程";
            playback.TooltipText=single?"空格 / 手柄 X":"快进至下次选择或战果　·　F / 手柄 RB";
        }
        art.TogglePause=()=>{ art.Hold=!art.Hold; Caption(); };
        Caption();
        pause.TooltipText="P / 手柄 Y";
        playback.GrabFocus();
        art.NextNotice=()=>
        {
            if(archive!=null || duelStage!=art || page!=Page.Battle || session?.Frame!=frame) return;
            if(art.Duel.Step!=DuelStep.Opening || art.Duel.Notice!=DuelNotice.None)
                lastDuelNote=detail;
            // ContinueDuel validates each prompt, including consecutive attacks
            // by the same rider. Only actual decisions contribute undo entries.
            Safe(()=>BattleAction(b=>b.ContinueDuel(),remember:false));
            if(duelStage==art)
            {
                art.Hold=true;
                Caption();
            }
        };
        return playback;
    }

    void SkipDuelNotices()
    {
        // Re-read eligibility after each native transition. A long sequence or
        // a rejected step must yield rather than entering a retry loop.
        for(int i=0;i<16 && duelStage is { NextNotice:{} next } scene;i++)
        {
            next();
            if(duelStage==scene) break;
        }
    }

    Button DuelButton(string text,int x,int y,int w,int h,Action action,bool selected=false,bool danger=false)
    {
        var button=ActionAt(text,x,y,w,action,selected,h);
        foreach(string key in new[]{"normal","hover","pressed","focus","hover_pressed","disabled"})
        {
            bool focus=key=="focus",off=key=="disabled",hot=key=="hover" || key.EndsWith("pressed");
            string edge=off?"404761":selected||focus||hot?"f5c972":danger?"a2615e":"69799a";
            string fill=off?"191d2e":hot?"51412b":selected?"473223":danger?"402531":"1e2c4a";
            var style=new StyleBoxFlat {BgColor=new(fill),DrawCenter=!focus,BorderColor=new(edge)};
            style.SetBorderWidthAll(focus?4:3);
            style.SetContentMarginAll(3);
            button.AddThemeStyleboxOverride(key,style);
            button.AddThemeColorOverride(key=="normal"?"font_color":"font_"+key+"_color",
                new Color(off?"8993a5":selected||hot?"ffe298":danger?"ffb394":"f6e9d6"));
        }
        button.AddThemeFontSizeOverride("font_size",29);
        if(selected)
            for(int i=0;i<3;i++) Box(x+17+5*i,y+h/2-12+4*i,5,24-i*8,"ffce6d");
        return button;
    }

    void ShowDuel(Battlefield field)
    {
        Reset(Page.Battle);
        Band(0,0,1920,1080,"182e3b","08131d",true);
        var ram=session!.Memory(0);
        var duel=field.Duel!;
        bool automatic=AutomaticDuelNotice(field);
        if(seekOnLoad || duel is {Step:DuelStep.Opening,Notice:DuelNotice.None}) lastDuelNote="";
        var ours=field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot);
        var theirs=field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);
        string friendly=OfficerName(ours.Officer),enemy=OfficerName(theirs.Officer);
        string actor=duel.EnemyActing?enemy:friendly,other=duel.EnemyActing?friendly:enemy;
        bool choice=duel.Step==DuelStep.Choice,sub=duel.Step==DuelStep.Submenu,info=duel.Step==DuelStep.Inspect;
        bool strike=duel.Step==DuelStep.Impact || duel.Notice is DuelNotice.PursuitHit or DuelNotice.PursuitDefeat or DuelNotice.Evaded;
        string move=duel.Attack switch
        {
            DuelAttack.Normal=>"进攻",DuelAttack.Heavy=>"强攻",DuelAttack.Desperate=>"舍身",
            DuelAttack.Pursuit=>"追击",_=>"交锋"
        };
        string caption=duel.Notice switch
        {
            DuelNotice.Retreat or DuelNotice.Withdraw=>"撤离",
            DuelNotice.Pursuit or DuelNotice.PursuitHit or DuelNotice.PursuitDefeat or DuelNotice.Evaded=>"追击",
            DuelNotice.Provoke or DuelNotice.Provoked or DuelNotice.Unmoved=>"激将",
            DuelNotice.Persuade or DuelNotice.Refused or DuelNotice.WonOver or DuelNotice.Disengage=>"劝降",
            DuelNotice.OfferSurrender=>"投降",
            _=>duel.Step switch
            {
                DuelStep.Opening=>"两将相迎",DuelStep.Choice=>"选择军令",DuelStep.Submenu=>"选择计谋",
                DuelStep.Inspect=>"武将情报",DuelStep.Surrender=>"投降",DuelStep.Defeat=>"胜负已分",
                DuelStep.Impact=>move,_=>"阵前对话"
            }
        };
        var art=duelStage=NewDuelArt(field);
        art.Paused=()=>archive!=null;
        art.TreeExiting+=()=>duelStage=null;
        art.Position=new(0,117);
        art.Scale=new(1.5f,1.5f);
        panel.AddChild(art);
        Band(0,0,960,114,"172f55","11162a");
        Band(960,0,960,114,"11162a","542831");
        Box(0,113,1920,4,"d9aa63");
        Box(0,909,1920,171,"12182c");
        Box(0,909,1920,4,"d6a55c");
        var title=TextAt("武 将 单 挑",780,9,41,gold,true);
        title.Size=new(360,54);
        title.HorizontalAlignment=HorizontalAlignment.Center;
        var day=TextAt($"第 {field.Day} 日  ·  {(field.EnemyTurn?"敌军机动力":"机动力")} {field.Mobility}",780,66,23,muted);
        day.Size=new(360,36);
        day.HorizontalAlignment=HorizontalAlignment.Center;

        Action<float> RiderInfo(DuelRider rider,int x,int before,int after,bool left)
        {
            int at=0x3c0+rider.Officer*12;
            var tint=new Color(left?"9bdaff":"ffac93");
            var name=TextAt(OfficerName(rider.Officer),left?x:x+528,9,39,ivory,true);
            name.Size=new(180,59);
            name.HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right;
            var stats=TextAt($"武力  {ram[at+1]}　　 智力  {ram[at+2]}",x+158,20,25,tint);
            stats.Size=new(392,40);
            stats.HorizontalAlignment=HorizontalAlignment.Center;
            int place=left?x+565:x;
            TextAt("体力",place,24,24,tint);
            var health=TextAt("",place+67,10,37,ivory);
            var loss=TextAt("",left?234:1472,192,60,new("ffdc87"));
            loss.AddThemeColorOverride("font_outline_color",new("35182b"));
            loss.AddThemeConstantOverride("outline_size",10);
            const int width=708;
            Box(x-4,72,width+8,26,"7180a0");
            Box(x-2,74,width+4,22,"090d1e");
            var trail=Box(x,76,width,18,"ffd793");
            var bar=Box(x,76,width,18,left?"55b9fc":"f77450");
            var glint=Box(x,76,width,4,left?"ceffff":"ffe2ac");
            for(int i=1;i<20;i++) Box(x+width*i/20,76,3,18,"101524");
            void Fill(ColorRect strip,float hp)
            {
                float length=Mathf.Round(width*Math.Clamp(hp,0,100)/100f);
                strip.Size=new(length,strip.Size.Y);
                strip.Position=new(left?x:x+width-length,strip.Position.Y);
            }
            int last=-1;
            return amount=>
            {
                int hp=amount<0?before:after;
                if(hp!=last)
                {
                    health.Text=hp.ToString();
                    Fill(bar,hp);
                    Fill(glint,hp);
                    last=hp;
                }
                loss.Text=before>after && amount>=0?"− "+(before-after):"";
                loss.Position=new(loss.Position.X,193-40*Mathf.Clamp(amount,0,1));
                Fill(trail,Mathf.Lerp(before,after,Mathf.Clamp(amount,0,1)));
            };
        }
        var leftHp=RiderInfo(duel.FriendlyRider,34,strike?duel.FriendlyBefore:duel.FriendlyHealth,duel.FriendlyHealth,true);
        var rightHp=RiderInfo(duel.EnemyRider,1178,strike?duel.EnemyBefore:duel.EnemyHealth,duel.EnemyHealth,false);
        string detail=duel.Step switch
        {
            DuelStep.Opening=>$"{friendly}　对阵　{enemy}",
            DuelStep.Choice when duel.Choice==3 && duel.RulerCannotSurrender=>"君主不能投降，请选择其他军令。",
            DuelStep.Choice when duel.Choice==4 && duel.Provoked=>"受到激将，暂时不能使用计谋。",
            DuelStep.Choice=>MoveHints[duel.Choice],
            DuelStep.Submenu=>duel.Choice==0?"尝试令对手退却、停战或归降。对手也可能拒绝。":"激怒对手，使其暂时无法使用计谋。对手的攻击也会发生变化。",
            DuelStep.Inspect=>"上下切换武将，确认或取消返回军令。",
            DuelStep.Defeat=>(duel.FriendlyHealth==0?friendly:enemy)+"落败。",
            DuelStep.Surrender=>actor+"投降，离开战场并转入对方后备。",
            DuelStep.Impact when duel.SelfHit=>$"{actor}舍身失手，损失 {duel.Damage} 点体力。",
            DuelStep.Impact when duel.Damage>0=>$"{actor}{move}命中，{other}受到 {duel.Damage} 点伤害。",
            DuelStep.Impact=>$"{actor}{move}，未造成伤害。",
            _=>"双方对峙。"
        };
        detail=duel.Notice switch
        {
            DuelNotice.Retreat=>actor+"试图撤离单挑。",
            DuelNotice.Pursuit=>actor+"追击"+other+"。",
            DuelNotice.PursuitHit=>other+"遭到追击，剩余体力 "+(duel.FriendlyHit?duel.FriendlyHealth:duel.EnemyHealth)+"。",
            DuelNotice.PursuitDefeat=>other+"在撤离时落败。",
            DuelNotice.Evaded=>other+"避开了追击。",
            DuelNotice.OfferSurrender=>actor+"决定投降。",
            DuelNotice.Provoke=>actor+"对"+other+"使出激将法。",
            DuelNotice.Provoked=>actor+"被激怒，暂时无法使用计谋。",
            DuelNotice.Unmoved=>actor+"不为所动。",
            DuelNotice.Persuade=>actor+"试图劝降"+other+"。",
            DuelNotice.Refused=>actor+"拒绝归降。",
            DuelNotice.Withdraw=>actor+"决定退出交锋。",
            DuelNotice.Disengage=>"双方停止单挑。",
            DuelNotice.WonOver=>duel.Reply ? actor+"同意归降。" : other+"归降，在原地转投对方。",
            _=>detail
        };
        bool blocked=choice && (duel.Choice==3 && duel.RulerCannotSurrender || duel.Choice==4 && duel.Provoked);
        bool risk=choice && duel.Choice is 1 or 3 or 6;
        var message=choice||sub?status:TextAt(detail,38,972,28,ivory);
        Button? playback=null;
        status.Position=new(42,1019);
        status.Text=choice||sub?detail:"";
        if(choice)
        {
            if(lastDuelNote.Length>0)
            {
                Band(0,831,1920,78,"0c132200","0c1322ef",true);
                var note=TextAt(lastDuelNote,120,849,28,ivory);
                note.Size=new(1680,52);
                note.HorizontalAlignment=HorizontalAlignment.Center;
            }
            // Leave one shared line for a command hint or a controller/save notification.
            string lastHint=detail;
            void Hint(string text)
            {
                if(message.Text!=lastHint) return;
                message.Text=lastHint=text;
            }
            for(int col=0;col<MoveOrder.Length;col++)
            {
                int k=MoveOrder[col];
                bool selected=k==duel.Choice;
                int x=32+col*228+(col>=4?16:0);
                var button=DuelButton(Moves[k],x,929,211,72,()=>SelectDuelChoice(k),selected,k is 1 or 3 or 6);
                button.Disabled=k==3 && duel.RulerCannotSurrender || k==4 && duel.Provoked;
                string tip=button.Disabled?(k==3?"君主不能投降。":"受到激将，暂时不能使用计谋。"):MoveHints[k];
                button.MouseEntered+=()=>Hint(tip);
                button.MouseExited+=()=>Hint(detail);
                if(selected && !blocked) button.GrabFocus();
            }
            DuelButton("战场菜单",1662,929,224,72,PauseBattle);
            if(risk && !blocked)
                DuelButton("确认"+Moves[duel.Choice],1578,1010,308,60,PrimaryBattle,false,true);
            else TextAt("撤离、投降、舍身需确认",1595,1020,24,new("eebaa3"));
        }
        else if(sub)
        {
            for(int i=0;i<2;i++)
            {
                int k=i;
                var button=DuelButton(DuelPlans[k],32+k*375,929,351,72,()=>SelectDuelChoice(k),duel.Choice==k);
                button.TooltipText=k==0?"尝试令对手退却、停战或归降。":"尝试限制对方计谋，也会影响对方攻击。";
                if(duel.Choice==k) button.GrabFocus();
            }
            DuelButton("返回军令",794,929,288,72,BackBattle);
            DuelButton("战场菜单",1640,929,246,72,PauseBattle);
        }
        else if(info)
        {
            var local=DuelButton("我军",32,923,195,68,()=>SelectDuelChoice(0),duel.Choice==0);
            var rival=DuelButton("敌军",32,1000,195,68,()=>SelectDuelChoice(1),duel.Choice==1);
            (duel.Choice==0?local:rival).GrabFocus();
            var u=duel.Choice==0?ours:theirs;
            int at=0x3c0+12*u.Officer;
            var rider=duel.Choice==0?duel.FriendlyRider:duel.EnemyRider;
            TextAt(OfficerName(u.Officer),286,926,37,ivory,true);
            TextAt($"{rider.Weapon.Name}　·　{rider.Armor.Name}",534,935,26,gold);
            TextAt($"武力  {ram[at+1]}　　 智力  {ram[at+2]}　　 忠诚  {ram[at+3]}　　 德行  {ram[at+4]}　　 兵力  {u.Troops}",286,986,27,ivory);
            status.Position=new(286,1034);
            message.Visible=false;
            DuelButton("返回军令",1570,923,316,68,PrimaryBattle);
            DuelButton("战场菜单",1570,1000,316,68,PauseBattle);
        }
        else
        {
            string speaker=duel.Step==DuelStep.Defeat?(duel.FriendlyHealth==0?enemy:friendly):actor;
            TextAt(speaker+"   ·   "+caption,38,919,32,gold,true);
            if(automatic)
            {
                playback=DuelSequence(art,detail);
                DuelButton("战场菜单",1654,954,232,78,PauseBattle);
            }
            else
            {
                string label=field.AttackerDefeated || field.DefenderDuelLost || field.AttackingCommanderLost ? "查看战报" :
                    field.CommanderDefeated ? "结算胜利" : duel.Leaving && duel.Result==null?"返回交锋":"返回战场";
                DuelButton(label,1570,923,316,72,PrimaryBattle,true).GrabFocus();
                DuelButton("战场菜单",1570,1004,316,64,PauseBattle);
            }
            status.Position=new(38,1021);
            status.Text=field.AttackerDefeated ? "敌军主将落败，守城成功。确认后查看战报。" :
                field.DefenderDuelLost ? "守军主将落败。确认后查看战报。" :
                field.AttackingCommanderLost ? "出征主将落败。确认后查看战报。" :
                field.CommanderDefeated ? "守军主将落败。确认后核对战报并进入新占城池。" : "";
        }

        if(!art.CanReplay)
        {
            leftHp(1); rightHp(1);
            status.MoveToFront();
            return;
        }
        // The presentation consumes the two authoritative HP samples at the contact cue.
        if(playback==null)
        {
            playback=DuelButton("跳过动作",1260,923,278,72,ToggleDuelPlayback);
            playback.TooltipText="空格 / 手柄 X";
            TextAt("空格　/　手柄 X",1312,1020,22,muted);
        }
        var line=Box(0,908,0,5,"ffe095");
        Label? chaseResult=null;
        if(art.Chasing && strike)
        {
            chaseResult=TextAt(duel.Notice switch
            {
                DuelNotice.PursuitDefeat=>"追击得胜",
                DuelNotice.PursuitHit=>"追击命中",
                _=>"避开追击"
            },0,423,68,ivory,true);
            chaseResult.Size=new(1920,108);
            chaseResult.HorizontalAlignment=HorizontalAlignment.Center;
            chaseResult.AddThemeColorOverride("font_outline_color",new Color("2c1b11"));
            chaseResult.AddThemeConstantOverride("outline_size",10);
        }
        bool sounded=false;
        void Display(float progress)
        {
            float amount=progress>=1?1:(progress-art.Contact)/.18f;
            leftHp(amount);
            rightHp(amount);
            if(!automatic || art.Hold) playback.Text=progress>=1?"重看动作":automatic?"查看结果":"跳过动作";
            line.Size=new(progress*1920,5);
            if(chaseResult!=null)
                chaseResult.Modulate=new(1,1,1,Mathf.SmoothStep(art.Contact-.065f,art.Contact+.025f,progress));
            if(!strike) return;
            message.Text=amount>=0?detail:$"{actor}　·　{move}";
            if(amount<0) sounded=false;
            else if(!sounded)
            {
                sounded=true;
                if(progress<1) PlayEffect(duel.Damage>0?Effect.Steel:Effect.Step);
            }
        }
        art.Progress=Display;
        chaseResult?.MoveToFront();
        Display(art.Playing?0:1);
        status.MoveToFront();
    }

    void ToggleDuelPlayback()
    {
        if(duelStage is not {CanReplay:true} art || archive!=null) return;
        if(art.Playing) art.Skip(); else art.Replay();
    }

    // Keep the world-map shortcuts from firing in the middle of a duel.
    bool DuelInput(InputEvent e)
    {
        if(e is InputEventKey {Keycode:Key.Space,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.X,Pressed:true})
            ToggleDuelPlayback();
        else if(e is InputEventKey {Keycode:Key.P,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.Y,Pressed:true})
            duelStage?.TogglePause?.Invoke();
        else if(e is InputEventKey {Keycode:Key.F,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.RightShoulder,Pressed:true})
            SkipDuelNotices();
        else if(e.IsActionPressed("ui_cancel") || e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true})
            BackBattle();
        else if(e.IsActionPressed("ui_accept"))
        {
            if(duelStage?.NextNotice is {} next) next();
            else PrimaryBattle();
        }
        else
        {
            Pad dir=e.IsActionPressed("ui_left")?Pad.Left:e.IsActionPressed("ui_right")?Pad.Right:
                e.IsActionPressed("ui_up")?Pad.Up:e.IsActionPressed("ui_down")?Pad.Down:Pad.None;
            if(dir==Pad.None) return false;
            var duel=Battle.Current.Duel!;
            bool vertical=dir is Pad.Up or Pad.Down;
            if(duel.Step==DuelStep.Choice)
            {
                if(vertical)
                {
                    // Up/down still toggles the native pair. The last entry has no partner.
                    if(duel.Choice!=6) MoveCursor(dir==Pad.Up?Pad.Left:Pad.Right);
                }
                else
                {
                    int col=Array.IndexOf(MoveOrder,duel.Choice);
                    int target=MoveOrder[(col+(dir==Pad.Left?-1:1)+MoveOrder.Length)%MoveOrder.Length];
                    if(duel.Choice==0 && target==6) MoveCursor(Pad.Up);
                    else SelectDuelChoice(target,false);
                }
            }
            else if(duel.Step switch
            {
                DuelStep.Submenu=>!vertical,
                DuelStep.Inspect=>vertical,
                _=>false
            }) MoveCursor(dir);
        }
        GetViewport().SetInputAsHandled();
        return true;
    }

    // One mouse gesture, one undo entry. Traverse the same directions as 1.2.
    void SelectDuelChoice(int target,bool execute=true)
    {
        var d=Battle.Current.Duel!;
        if(d.Step==DuelStep.Submenu)
        {
            CombinedBattleAction(b=>
            {
                if(d.Choice!=target) b.DuelCursor(Pad.Right);
                return b.ContinueDuel();
            });
            return;
        }
        bool direct=execute && d.Step==DuelStep.Choice && target is 0 or 2 or 4 or 5;
        if(target==d.Choice && !direct) return;
        if(d.Step==DuelStep.Inspect) { MoveCursor(Pad.Down); return; }
        CombinedBattleAction(b=>
        {
            var current=b.Current;
            if((d.Choice&1)!=0 && (target&1)==0) current=b.DuelCursor(Pad.Left);
            for(int i=0;i<3 && current.Duel!.Choice/2!=target/2;i++) current=b.DuelCursor(Pad.Down);
            if(current.Duel!.Choice!=target) current=b.DuelCursor(Pad.Right);
            if(current.Duel!.Choice!=target) throw new InvalidOperationException("单挑军令已改变，请重新选择。");
            return direct?b.ContinueDuel():current;
        });
    }
}
