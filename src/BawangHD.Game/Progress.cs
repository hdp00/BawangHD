using BawangHD;
using Godot;
using System;
using System.IO;

public partial class Main
{
    readonly HistoryManager history=new();
    bool CanUnlockTactic=>history.CanUnlockTactic;

    byte[] Checkpoint()=>GameSave.Pack(session!,CurrentDraft(),ActiveOrder,activeRound,NowPlaying());

    void Remember(byte[] prior,bool beforeTacticLock=false,bool marchStart=false)=>
        history.Add(new(prior,beforeTacticLock,marchStart,battleRecord,dispatched));

    void Rewind()=>RewindTo(history.Count-1);

    void RewindTo(int index)
    {
        CloseArchive();
        if (session==null || index<0 || index>=history.Count) { status.Text="本次游戏暂无可回溯的操作"; return; }
        ResumedGame loaded;
        try { (loaded,battleRecord,dispatched)=history.Restore(session,Rom,index); }
        catch(InvalidDataException) { status.Text="无法回溯，已保留当前进度"; return; }
        Resume(loaded);
        PlayEffect(Effect.Back);
        status.Text=$"已回溯一步　　还可回溯 {history.Count} 步";
    }

    void AfterMapShown()
    {
        var (first,newYear)=saves.EnterMap(session!,seekOnLoad);
        ShowYearNotice(newYear);
        if(first) AutoSave(SaveKind.Month);
    }

    void AfterBattleShown()
    {
        if(saves.EnterDefense(session,seekOnLoad)) AutoSave(SaveKind.Defense);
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
        var notes=(loaded.Round?.Context??session!.Context).Scene is PlayScene.Battle or PlayScene.Defense or PlayScene.DefenseReport or PlayScene.Regroup
            ? ReadBattleNote(path,loaded.Backup) : null;
        battleRecord=notes?.Battle;
        dispatched=notes?.Lines ?? [];
        Resume(loaded,notes?.Undo);
        if(index.HasValue) SelectSlot(index.Value);
        PlayEffect(Effect.Save);
        status.Text=loaded.Backup ? "已从备份恢复" : path==SuspendPath ? "已继续上次暂存的游戏" :
            path==MarchPath ? "已读取自动存档" : path==SlotPath?"已读取快捷档":$"已读取第 {slot+1} 档";
    }

    void Resume(ResumedGame loaded,OrderUndo? undo=null)
    {
        // The old transaction owns a rollback snapshot of another timeline. Do not dispose it
        // over the newly verified state. A failed load leaves those references entirely intact.
        commands.Detach();
        allocationFromMap=false;
        rosterRow=loaded.Draft?.RosterRow ?? -1;
        ClearRound();
        StopPhrase();
        seekOnLoad=true;
        saves.Resume(session!,loaded.Order);
        savedMusic=loaded.Music;
        try
        {
            if(loaded.Round is {} round)
            {
                selectedCity=round.Start.Friendly.City;
                PresentRound(round,true,undo);
                return;
            }
            if (loaded.Draft is { } draft)
            {
                RestoreDraft(draft,loaded.Order);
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
