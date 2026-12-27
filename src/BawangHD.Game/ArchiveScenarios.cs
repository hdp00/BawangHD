using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunDisplayScenario()
    {
        await Frame();
        await Press(Key.Tab);
        await Click(780,582);
        Require(overlay==Overlay.Sound && musicButton!.HasFocus(),"audio and video");
        await Click(1120,630);
        Require(windowPreset==1 && sizeButton!.HasFocus(),"window preset");
        await Press(Key.F11);
        Require(fullscreen && sizeButton!.Disabled && modeButton!.HasFocus(),"fullscreen transfers focus");
        await Joy(JoyButton.A);
        Require(!fullscreen && !sizeButton!.Disabled && windowPreset==1,"return to window");
        Require(FitWindow(3,new(1366,728))==new Vector2I(1184,666) &&
            FitWindow(2,new(2560,1400))==new Vector2I(1920,1080),"fit the desktop");
        await CaptureForCheck("display");
        await Press(Key.Escape);
        Require(GetViewport().GuiGetFocusOwner() is Button {Text:"音画设置"},"return to settings");
        GD.Print("BWH_DISPLAY_INPUT_OK");
        Finish();
    }

    async Task RunStabilityScenario()
    {
        var tree=GetTree();
        Start(); Confirm();
        await Frame();
        Require(panel.GetChildren().OfType<TextureRect>().Any(t=>t.Texture?.ResourcePath=="res://art/terrain.png" &&
            t.Size==new Vector2(1440,810)),"world map terrain behind cities");
        await CaptureForCheck("city-dashboard");
        long entry=session!.Frame;
        await Click(1580,770);
        await Click(1220,180);
        Require(page==Page.Order && investment==Investment.Industry && session.Frame==entry,"industry draft from council");
        await CaptureForCheck("city-industry");
        await Joy(JoyButton.B);
        Require(page==Page.Map && session.Frame==entry,"cancel without issuing order");
        await Frame();
        var game=session!;
        long start=game.Frame;
        var ram=game.Memory(0);
        int count=tree.GetNodeCount();
        var mapFocus=GetViewport().GuiGetFocusOwner();
        void Tilt(JoyAxis axis,float v)=>Pump(new InputEventJoypadMotion {Device=7,Axis=axis,AxisValue=v});
        void Focus(string title)=>Require(GetViewport().GuiGetFocusOwner() is Button b && b.Text==title,
            "focus "+title+" actual "+(GetViewport().GuiGetFocusOwner() as Button)?.Text);
        await Press(Key.Tab);
        Tilt(JoyAxis.LeftY,.45f);
        Focus("继续游戏");
        Tilt(JoyAxis.LeftY,.78f);
        Tilt(JoyAxis.LeftX,.81f);
        for(int i=0;i<80;i++) Tilt(JoyAxis.LeftY,.69f+.002f*i);
        Focus("游戏进度");
        Tilt(JoyAxis.LeftY,.1f);
        Tilt(JoyAxis.LeftX,.1f);
        Tilt(JoyAxis.LeftY,.97f);
        Focus("音画设置");
        CloseArchive();
        ControllerChanged(7,false);
        Require(archive!=null && !inputRouter.HasStick(7),"stick disconnect");
        ControllerChanged(7,true);
        Require(archive!=null && controllerNotice!.Text.Contains("已连接"),"pad reconnect");
        CloseArchive();
        for(int i=0;i<100;i++)
        {
            OpenMenu();
            Focus("继续游戏");
            SoundOptions();
            Require(musicButton!.HasFocus(),"volume focus");
            OpenMenu();
            Focus("音画设置");
            ShowHelp();
            OpenMenu();
            Focus("操作说明");
            CloseArchive();
            await Frame();
            Require(GetViewport().GuiGetFocusOwner()==mapFocus && archive==null && tree.GetNodeCount()==count,
                $"menu cycle {i} (nodes {count} / {tree.GetNodeCount()})");
        }
        Require(score.Playing && session==game && game.Frame==start && ram.SequenceEqual(game.Memory(0)),
            "menu stress must not issue orders");
        GD.Print($"BWH_STABILITY_INPUT_OK 100 cycles / {count} nodes / {start} / physical={Input.GetConnectedJoypads().Count}");
        Finish();
    }

    async Task RunSuspendScenario()
    {
        var tree=GetTree();
        saves.TestDirectory=Path.Combine(BaseDir,"local","test","exit-"+Guid.NewGuid().ToString("N"));
        Start(); Confirm();
        Orders(Investment.Industry);
        Quote(1);
        await Frame();
        var draft=CurrentDraft();
        long at=session!.Frame;
        var ram=session.Memory(0);
        Require(page==Page.Review && draft!=null && !tree.AutoAcceptQuit,"review before close");
        void CloseWindow()=>GetWindow().EmitSignal(Window.SignalName.CloseRequested);
        CloseWindow();
        var focus=GetViewport().GuiGetFocusOwner();
        Require(overlay==Overlay.Exit && focus is Button {Text:"继续游戏"},"safe default");
        CloseWindow();
        await Press(Key.F5);
        Require(focus==GetViewport().GuiGetFocusOwner() && !System.IO.File.Exists(SlotPath),"ignore repeat close and quicksave");
        await CaptureForCheck("exit-game");
        await Joy(JoyButton.B);
        Require(archive==null && CurrentDraft()==draft && at==session.Frame,"return to draft");
        Directory.CreateDirectory(saves.TestDirectory);
        string directory=saves.TestDirectory;
        saves.TestDirectory=Path.Combine(directory,"blocked");
        System.IO.File.WriteAllText(saves.TestDirectory,"not a directory");
        CloseWindow();
        await Click(900,641);
        Require(!finishing && overlay==Overlay.Menu && archive!=null && session.Frame==at,"failed write keeps session paused");
        saves.TestDirectory=directory;
        await Click(1140,790);
        Require(overlay==Overlay.Exit && TrySuspend() && System.IO.File.Exists(SuspendPath) && !System.IO.File.Exists(SlotPath) &&
            GameSave.Inspect(MarchPath).Summary?.Kind==SaveKind.Month &&
            !System.IO.File.Exists(MarchPath+".bak"),"suspend independent of monthly and manual slots");
        Title();
        OpenMenu();
        await Frame();
        await CaptureForCheck("resume-game");
        await Click(910,795);
        Require(page==Page.Review && archive==null && CurrentDraft()==draft && session!.Frame==at &&
            session.Memory(0).SequenceEqual(ram),"continue pending decision from title");
        GD.Print("BWH_SUSPEND_INPUT_OK close / cancel / write failure / resume draft");
        Finish();
    }

    async Task RunBackupScenario()
    {
        saves.TestDirectory=Path.Combine(BaseDir,"local","test","archive-"+Guid.NewGuid().ToString("N"));
        Start(); Confirm();
        await Frame();
        SelectSlot(0);
        string path=FileFor(0);
        // One normal map followed by a different selection. Never touch the player's slots.
        SaveTo(0);
        var before=System.IO.File.ReadAllBytes(path);
        ShowMap(4);
        SaveTo(0);
        var latest=System.IO.File.ReadAllBytes(path);
        Require(!before.SequenceEqual(latest) && before.SequenceEqual(System.IO.File.ReadAllBytes(path+".bak")),
            "backup rotation");
        System.IO.File.WriteAllBytes(FileFor(1)+".interrupted.tmp",before[..100]);
        System.IO.File.WriteAllBytes(FileFor(2)+".bak",before[..100]);
        Require(!System.IO.File.Exists(SlotPath) && !System.IO.File.Exists(MarchPath+".bak") &&
            GameSave.Inspect(MarchPath).Summary is {Year:189,Month:1,Kind:SaveKind.Month},"selection must not auto-save");
        await Press(Key.F9);
        Require(selectedCity==4 && status.Text.Contains("快捷档为空"),"empty quick slot never reads a manual save");
        OpenArchive();
        await CaptureForCheck("five-slots");
        await Click(1250,831);
        Require(overlay==Overlay.Backups && buttons[0].HasFocus() && buttons[1].Disabled && buttons[2].Disabled,
            "only complete backup available");
        await Joy(JoyButton.B);
        Require(overlay==Overlay.Archive,"back to slot list");
        await Click(1250,831);
        await Press(Key.F5);
        Require(overlay==Overlay.Backups && latest.SequenceEqual(System.IO.File.ReadAllBytes(path)),
            "read only backup list");
        await CaptureForCheck("previous-slots");
        await Press(Key.Enter);
        Require(archive==null && page==Page.Map && selectedCity==2 && status.Text.StartsWith("已从备份恢复") &&
            latest.SequenceEqual(System.IO.File.ReadAllBytes(path)) &&
            before.SequenceEqual(System.IO.File.ReadAllBytes(path+".bak")),"read previous without overwriting current");
        string second=FileFor(1);
        System.IO.File.WriteAllBytes(second,latest);
        System.IO.File.WriteAllBytes(second+".bak",before);
        long restoredAt=session!.Frame;
        OpenArchive(); // Lock after drawing to exercise the read button's failure path.
        using(var locked=System.IO.File.Open(second,FileMode.Open,System.IO.FileAccess.ReadWrite,FileShare.None))
        {
            var blocked=DescribeSlot(second);
            Require(!blocked.Available && blocked.Name=="主档被占用" &&
                DescribeSlot(second,backupOnly:true).Available,"locked primary requires explicit recovery");
            await Click(1500,367);
            Require(archive==null && status.Text.Contains("占用") && session.Frame==restoredAt && slot==0,"failed read");
            OpenArchive();
            await Click(1300,367);
            Require(archive==null && status.Text.StartsWith("保存失败") && session.Frame==restoredAt && slot==0,"failed save");
            LoadProgress(second,true);
            Require(status.Text=="已从备份恢复" && selectedCity==2 && slot==0,"explicit backup");
        }
        await Press(Key.F5);
        Require(status.Text=="已保存至快捷档" && System.IO.File.ReadAllBytes(second).SequenceEqual(latest) &&
            GameSave.Inspect(path).Context.City==4 && GameSave.Inspect(SlotPath).Context.City==2 &&
            GameSave.Inspect(SlotPath).Summary?.Kind==SaveKind.Quick,"F5 independent of all manual slots");
        System.IO.File.WriteAllBytes(second,latest[..100]);
        Require(DescribeSlot(second).Detail.Contains("从备份恢复"),"broken primary");
        OpenArchive();
        await Click(1500,367);
        Require(slot==1 && status.Text=="已从备份恢复" && selectedCity==2,"read selects manual row on success");
        ShowMap(4);
        await Press(Key.F5);
        Require(GameSave.Inspect(SlotPath).Context.City==4 && GameSave.Inspect(SlotPath+".bak").Context.City==2 &&
            !DescribeSlot(second).Name.Contains("快捷") && GameSave.InspectSlot(second).Backup,"F5 remains independent");
        OpenArchive();
        await Click(1500,707);
        Require(archive==null && selectedCity==2 && status.Text=="已读取自动存档" &&
            !System.IO.File.Exists(MarchPath+".bak"),"automatic slot load does not rewrite it");
        await Press(Key.F9);
        Require(selectedCity==4 && status.Text=="已读取快捷档","F9 still loads the quick slot");
        GD.Print("BWH_BACKUPS_INPUT_OK rotation / interruption / damage / lock / F5 / previous map");
        Finish();
    }
}
