using BawangHD;
using Godot;
using System;
using System.IO;
using File=System.IO.File;

public partial class Main
{
    sealed record BehindArchive(Control Panel,Label Status,Button[] Buttons,Control? Focus);
    BehindArchive? archive;

    static string LocationName(SlotInfo info)=>info.Draft switch
    {
        DraftPage.Roster=>"城内驻将",DraftPage.Order=>"内政委任",DraftPage.Review=>"内政核对",
        DraftPage.Military=>"计划征兵",DraftPage.Allocate=>"分配兵力",
        DraftPage.Dispatch=>"城池调度",DraftPage.DispatchReview=>"调度核对",
        DraftPage.Abandon=>"撤空原城",
        DraftPage.Target=>"出征目标",DraftPage.March=>"出征选将",
        DraftPage.Supplies=>"随军辎重",DraftPage.MarchReview=>"出征核对",
        DraftPage.Record=>"月末核对",
        DraftPage.MonthAdvance=>info.HandoffFrom switch
        {
            PlayScene.CityReport=>"急报后交接",
            PlayScene.Succession=>"继任后交接",
            PlayScene.Battle or PlayScene.DefenseReport or PlayScene.Regroup=>"战后交接",
            _=>"月末进行中"
        },
        DraftPage.Search=>"搜索回报",
        DraftPage.Market=>"市集交易",DraftPage.MarketReview=>"交易核对",
        DraftPage.Academy=>"学堂",DraftPage.AcademyReview=>"进学核对",
        DraftPage.Clinic=>"医馆",DraftPage.ClinicReview=>"治疗核对",
        DraftPage.Sale=>"出售宝物",DraftPage.SaleReview=>"售宝核对",
        DraftPage.Armory=>"武器店",DraftPage.Wares=>"装备货单",DraftPage.Purchase=>"购置核对",
        DraftPage.Appoint=>"任命太守",DraftPage.ScoutReview=>"旧版侦察草稿",
        DraftPage.ScoutMap=>"侦察选城",DraftPage.ScoutReport=>"城池情报",
        DraftPage.Diplomacy=>"外交",DraftPage.AllianceReview=>"盟约核对",DraftPage.AllianceTerms=>"盟约条件",
        DraftPage.RecruitMap or DraftPage.RecruitTarget or DraftPage.RecruitAgent or DraftPage.RecruitReview=>"招揽",
        DraftPage.DiscordMap or DraftPage.DiscordTarget or DraftPage.DiscordAgent or DraftPage.DiscordReview=>"离间",
        DraftPage.Award=>"赏金",DraftPage.Gift=>"赏赐宝物",DraftPage.Relief=>"赈济百姓",
        DraftPage.AwardReview or DraftPage.GiftReview=>"赏赐核对",DraftPage.ReliefReview=>"赈济核对",
        _=>info.Legacy ? "旧版进度" : info.Context.Scene switch
        {
            PlayScene.Selection=>"选择君主",PlayScene.Realm=>"天下形势",PlayScene.Map=>"天下舆图",
            PlayScene.Battle=>"战场",PlayScene.Defense=>"守城",PlayScene.DefenseReport=>"守城战报",
            PlayScene.CityReport=>"城池急报",PlayScene.Regroup=>"余部撤离",PlayScene.Succession=>"君主继任",
            PlayScene.Unified=>"天下统一",_=>"未知进度"
        }
    };

    static (string Name,string Detail,bool Available) DescribeSlot(string path,bool expanded=false,bool backupOnly=false)
    {
        try
        {
            var (info,backup)=GameSave.InspectSlot(path,backupOnly);
            string when=File.GetLastWriteTime(backup?path+".bak":path).ToString("yyyy-MM-dd  HH:mm");
            string type=backupOnly?"上次备份":backup?"从备份恢复":info.Draft is null or DraftPage.Roster or DraftPage.MonthAdvance?"已存进度":"指令准备中";
            string name=info.EndingDay?"战场换日中":info.InRound?"近战进行中":LocationName(info);
            if (expanded && info.Context.Ruler>=0)
            {
                if(info.Summary is { } stamp)
                {
                    var leader=stamp.Leader<237?OfficerName(stamp.Leader):"待继任";
                    name=$"{stamp.Year}年{stamp.Month}月　{leader}　·　"+(stamp.Kind switch
                    {
                        SaveKind.Month=>"月初",
                        SaveKind.March=>"出征前",
                        SaveKind.Defense=>"守城前",
                        _=>name
                    });
                }
                else name+="　·　"+Opening.Founder(info.Context.Ruler)+"开局";
                if (info.Context.City>=0) name+="　"+City.NameOf(info.Context.City);
            }
            return (name,$"{when}　 ·　 {type}",true);
        }
        catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException) {}
        catch(InvalidDataException) { return ("无法读取","文件损坏或版本不兼容",false); }
        catch(UnauthorizedAccessException) { return ("无法读取","没有读取权限",false); }
        catch(IOException ex)
        {
            string name=backupOnly?"备份":"主档";
            return ((ex.HResult&0xffff) is 32 or 33?name+"被占用":name+"无法读取",
                backupOnly?"请稍后重试":"请稍后重试，或选择「查看备份」",false);
        }
        return backupOnly ? ("暂无备份","覆盖存档后会保留上一份",false) : ("空档位","尚未保存进度",false);
    }

    enum Overlay { Menu, Archive, Sound, Help, Quit, ReportQuit, Backups, Exit, Guide, BattleReport }
    Overlay overlay;
    bool guideFromMenu;

    void ExitGuide()
    {
        if(guideFromMenu) OpenMenu(); else CloseArchive();
    }
    void SelectSlot(int index)=>slot=index;

    void MenuButton(int x,int y,int width=166)
    {
        var button=ActionAt("菜单",x,y,width,OpenMenu,false,54);
        button.AddThemeFontSizeOverride("font_size",25);
        button.TooltipText="游戏菜单　·　Tab 或手柄 Start";
        buttons.Remove(button);
    }

    void OverlayPanel(Overlay next,string title)
    {
        if(next==Overlay.Guide && (archive==null || overlay!=Overlay.Guide))
            guideFromMenu=archive!=null && overlay==Overlay.Menu;
        if (archive==null)
        {
            archive=new(panel,status,buttons.ToArray(),GetViewport().GuiGetFocusOwner());
            panel.FocusBehaviorRecursive=FocusBehaviorRecursiveEnum.Disabled;
            panel.MouseBehaviorRecursive=MouseBehaviorRecursiveEnum.Disabled;
        }
        else { RemoveChild(panel); panel.QueueFree(); }
        musicButton=soundButton=null;
        overlay=next;
        panel=new Control { Size=new(1920,1080), ZIndex=10, MouseFilter=MouseFilterEnum.Stop };
        AddChild(panel);
        buttons.Clear();
        bool wide=next is Overlay.Archive or Overlay.Backups or Overlay.Guide;
        Box(0,0,1920,1080,wide?"07121ff7":"07121fa8");
        if (next==Overlay.BattleReport) return;
        if (wide) { TextAt(title,218,88,64,ivory,true); return; }
        Box(530,85,860,910,"060c134d");
        Box(550,105,820,870,"af945e");
        Band(552,107,816,866,"182e39","0c1823",true);
        Band(552,107,816,168,"345057","172d3900",true);
        Box(552,107,816,6,"debb77");
        Box(640,275,640,2,"987f52");
        TextAt(title,640,163,58,ivory,true);
    }

    void OpenMenu()
    {
        controllerNotice=null;
        var previous=archive!=null?overlay:Overlay.Menu;
        bool playing=session!=null;
        OverlayPanel(Overlay.Menu,playing?"游戏暂停":"系统菜单");
        ActionAt(playing?"继续游戏":"返回标题",640,330,640,CloseArchive,true,82).GrabFocus();
        void Item(Overlay kind,string label,int y,Action action)
        {
            var button=ActionAt(label,640,y,640,action,false,82);
            if(previous==kind) button.GrabFocus();
        }
        Item(Overlay.Archive,"游戏进度",437,OpenArchive);
        Item(Overlay.Sound,"音画设置",544,SoundOptions);
        var guide=ActionAt("游戏帮助 · 图鉴",640,651,338,OpenGuide,false,82);
        guide.TooltipText="F1　武将、宝物与城市";
        var controls=ActionAt("操作说明",994,651,286,ShowHelp,false,82);
        if(previous==Overlay.Guide) guide.GrabFocus();
        if(previous==Overlay.Help) controls.GrabFocus();
        if(playing)
        {
            var title=ActionAt("返回标题",640,758,308,ConfirmTitle,false,82);
            ActionAt("退出游戏",972,758,308,RequestExit,false,82);
            if(previous==Overlay.Quit) title.GrabFocus();
        }
        else
        {
            var saved=DescribeSlot(SuspendPath,true);
            if(saved.Available)
            {
                ActionAt("继续上次暂存",640,758,640,()=>LoadProgress(SuspendPath),false,74);
                TextAt(saved.Name,640,841,22,gold);
            }
        }
        TextAt("Esc  /  B　返回",640,886,24,muted);
    }

    string SuspendPath=>Path.Combine(Path.GetDirectoryName(SlotPath)!,"suspend.bwh");

    void RequestExit()
    {
        if(finishing) return;
        if(session==null) { Finish(); return; }
        if(archive!=null && overlay==Overlay.Exit) return;
        OverlayPanel(Overlay.Exit,"退出游戏？");
        TextAt("暂存不占手动档位，会替换上一次暂存。",640,335,28,ivory);
        TextAt("下次从标题的「系统菜单」继续。",640,394,25,muted);
        ActionAt("继续游戏",640,490,640,CloseArchive,true,80).GrabFocus();
        ActionAt("暂存并退出",640,600,640,()=>{ if(TrySuspend()) Finish(); },false,80);
        ActionAt("放弃未保存的进度并退出",640,740,640,Finish,false,80);
        TextAt("Esc  /  B　取消退出",640,875,24,muted);
    }

    bool TrySuspend()
    {
        // Restore the actual selection before packing a command draft.
        CloseArchive();
        try
        {
            GameSave.WriteSlot(session!,SuspendPath,SaveKind.Suspend,CurrentDraft(),ActiveOrder,activeRound,NowPlaying());
            SaveBattleNote(SuspendPath);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            OpenMenu();
            TextAt("暂存失败，已取消退出。请检查存储空间。",640,247,23,ivory);
            GD.PushWarning(e.Message);
            return false;
        }
    }

    void SoundOptions()
    {
        OverlayPanel(Overlay.Sound,"音画设置");
        TextAt("背景音乐",640,337,28,gold);
        TextAt("操作音效",976,337,28,gold);
        VolumeButtons(640,410);
        musicButton!.GrabFocus();
        TextAt("显示模式",640,535,28,gold);
        TextAt("窗口大小",976,535,28,gold);
        DisplayButtons();
        TextAt("音量每次调整 25%　·　M / 手柄 Back 静音",640,703,24,muted);
        ActionAt("返回菜单",640,778,640,OpenMenu);
    }

    void ShowHelp()
    {
        OverlayPanel(Overlay.Help,"操作说明");
        string[] lines=["点城楼查看城况，选本军城池后下令。",
            "从出发城选择调度或出征，再选目标城。",
            "方向键 / 十字键 / 左摇杆　选择　　回车 / A　确认",
            "右键 / Esc / B　返回　　Tab / Start　菜单","Q、R / LB、RB　切换本军城池",
            "地图上按 G / X 交易，按 E / Y 结束本月。","交锋时 V / RB 切换连战，空格 / Y 重新下令。",
            "F1 图鉴　　F5 快存　　F9 快读　　F8 回溯"];
        for(int i=0;i<lines.Length;i++) TextAt(lines[i],636,303+54*i,25,i==0?gold:ivory);
        ActionAt("返回菜单",640,754,640,OpenMenu,true).GrabFocus();
        TextAt("图标  Lorc、Delapouite  /  Game-icons.net  /  CC BY 3.0",635,858,21,muted);
        TextAt("人物  《三国演义》《晚笑堂竹庄画传》 / Wikimedia Commons",635,900,20,muted);
    }

    void ConfirmTitle()
    {
        OverlayPanel(archive==null && page is Page.DefenseReport or Page.Unified or Page.Succession ? Overlay.ReportQuit : Overlay.Quit,"返回标题？");
        TextAt("尚未保存的进度将丢失。",640,380,33,ivory);
        ActionAt("继续游戏",640,535,640,CloseArchive,true,80).GrabFocus();
        ActionAt("游戏进度",640,649,640,OpenArchive,false,80);
        ActionAt("放弃进度并返回标题",640,763,640,Title,false,80);
    }

    void OpenArchive()=>ShowSlots(false);

    void ShowSlots(bool backups)
    {
        OverlayPanel(backups?Overlay.Backups:Overlay.Archive,backups?"上一份备份":"游戏进度");
        TextAt(backups?"只读　·　读取备份不会覆盖现有存档":"三份手动档　 /　 独立快捷档与自动档",1080,122,26,gold);
        Box(216,184,1488,2,"b99761");
        string[] names=["手动一","手动二","手动三","快捷档","自动档"];
        Button? focus=null;
        for(int i=0;i<names.Length;i++)
        {
            int row=i,y=202+113*i;
            bool manual=i<3,auto=i==4;
            string path=manual?FileFor(i):auto?MarchPath:SlotPath;
            var info=DescribeSlot(path,true,backups);
            bool current=manual && i==slot;
            string accent=manual?"dbbb7a":auto?"81c7aa":"89bfed";
            Box(216,y,1488,102,current?"233e4b":"132735");
            Box(216,y,5,102,accent);
            TextAt(names[i],252,y+27,32,new Color(accent),true);
            Box(402,y+16,2,70,"435766");
            TextAt(info.Name,439,y+11,info.Name.Length>23?25:29,ivory,true);
            TextAt(info.Detail,440,y+57,22,muted);
            if(backups)
            {
                var restore=ActionAt("读取此备份",1240,y+17,420,()=>LoadProgress(path,true),false,68);
                restore.Disabled=!info.Available;
                if(info.Available && (focus==null || current)) focus=restore;
                continue;
            }
            if(!auto)
            {
                var write=ActionAt(manual?"保存":"快存  F5",1220,y+17,197,()=>SaveTo(row<3?row:null),current && session!=null,68);
                write.Disabled=session==null;
                if(current && session!=null) focus=write;
            }
            else TextAt("游戏自动保存",1235,y+34,24,muted);
            var read=ActionAt(i==3?"快读  F9":"读取",1440,y+17,220,()=>LoadProgress(path,index:row<3?row:null),false,68);
            read.Disabled=!info.Available;
            if(session==null && info.Available && (focus==null || current)) focus=read;
        }
        Box(216,774,1488,2,"96744a");
        if(backups)
        {
            var back=ActionAt("返回游戏进度",1290,795,414,OpenArchive,false,78);
            TextAt("选择任一栏的上一份完整存档。读取后可另选手动档保存。",218,817,26,muted);
            TextAt("Esc 或手柄 B 返回游戏进度",217,966,23,muted);
            (focus ?? back).GrabFocus();
            return;
        }
        var rewind=ActionAt($"回溯一步　·　{history.Count}",216,795,377,Rewind,false,78);
        rewind.Disabled=history.Count==0;
        TextAt("自动保存于月初、出征前和守城前",640,816,25,muted);
        ActionAt("查看备份",1144,795,236,()=>ShowSlots(true),false,78);
        var menu=ActionAt("返回菜单",1408,795,296,OpenMenu,false,78);
        TextAt("覆盖存档会保留上一份备份。读取或回溯会放弃未保存的更改。",217,918,25,ivory);
        TextAt("F5 快速保存　　 F9 快速读取　　 F8 回溯　　 Esc 或手柄 B 返回",217,970,23,muted);
        (focus??menu).GrabFocus();
    }

    void CloseArchive()
    {
        if (archive==null) return;
        RemoveChild(panel);
        panel.QueueFree();
        panel=archive.Panel;
        status=archive.Status;
        buttons.Clear();
        buttons.AddRange(archive.Buttons);
        var focus=archive.Focus;
        archive=null;
        musicButton=soundButton=null;
        panel.FocusBehaviorRecursive=FocusBehaviorRecursiveEnum.Inherited;
        panel.MouseBehaviorRecursive=MouseBehaviorRecursiveEnum.Inherited;
        if (IsInstanceValid(focus)) focus!.GrabFocus();
    }
}
