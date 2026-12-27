using System;
using System.IO;
using Godot;
using BawangHD;
using System.Linq;
using Cue=BawangHD.Theme;
using File = System.IO.File;

public partial class Main
{
    void CheckPlaying(Cue cue)
    {
        if (track?.Theme!=cue || !score.Playing || score.Stream is not AudioStreamWav wave ||
            wave.LoopBegin!=track.LoopStart || wave.LoopEnd!=track.End ||
            wave.LoopMode!=AudioStreamWav.LoopModeEnum.Forward)
            throw new InvalidDataException($"Missing music: {cue}");
        using var playing=wave.InstantiatePlayback();
        playing.Start((track.End-256)/48000d);
        var frames=playing.MixAudio(1,2048);
        if (frames.Length!=2048 || !frames.Skip(512).Any(v=>v.LengthSquared()>0.0001f) ||
            playing.GetPlaybackPosition()>=track.End/48000d)
            throw new InvalidDataException($"Silent or broken loop: {cue}");
        playing.Stop();
    }

    // Uses the GUI event path, not the button callbacks directly. Never writes player slots.
    async void TestInputs()
    {
        try
        {
            var tree = GetTree();
            void Pump(InputEvent input) => GetViewport().PushInput(input, true);
            void Click(Vector2 where)
            {
                Pump(new InputEventMouseMotion { Position=where, GlobalPosition=where });
                foreach (bool down in new[]{true,false})
                    Pump(new InputEventMouseButton { Position=where, GlobalPosition=where, ButtonIndex=MouseButton.Left, Pressed=down });
            }
            void Require(bool success,string step)
            {
                if (!success) throw new InvalidDataException("GUI test failed: " + step);
            }
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            CheckPlaying(Cue.Title);
            Click(new Vector2(300,620));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(archive!=null && overlay==Overlay.Menu,"title settings");
            Click(new Vector2(900,591));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(overlay==Overlay.Sound,"sound options");
            Click(new Vector2(770,456));
            Click(new Vector2(1120,456));
            Require(musicLevel==4 && soundLevel==4 && effect.Playing,"mouse volume");
            foreach (bool down in new[]{true,false}) Pump(new InputEventKey { Keycode=Key.M,Pressed=down });
            Require(soundMuted && score.VolumeLinear==0 && effect.VolumeLinear==0,"keyboard mute");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventJoypadButton { Device=0, ButtonIndex=JoyButton.Back,Pressed=down });
            Require(!soundMuted && score.VolumeLinear>0 && effect.VolumeLinear>0,"joypad unmute");
            foreach(var sound in effects.Values)
            {
                using var player=sound.InstantiatePlayback();
                player.Start();
                Require(player.MixAudio(1,1024).Any(v=>v.LengthSquared()>0.0001f),"silent sound effect");
                player.Stop();
            }
            Click(new Vector2(910,810));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(GetViewport().GuiGetFocusOwner() is Button {Text:"音画设置"},"return to settings item");
            Click(new Vector2(911,365));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(archive==null && page==Page.Title,"back to title");
            Click(new Vector2(320,525));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Pick,"mouse start");
            Click(new Vector2(405,318));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(opening?.Cursor==1,"mouse select");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventKey { Keycode=Key.F5, Pressed=down });
            Require(File.Exists(SlotPath) && status.Text.StartsWith("已保存"),"keyboard save");
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(168,318));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(opening?.Cursor==0,"second selection");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventKey { Keycode=Key.F9, Pressed=down });
            Require(opening?.Cursor==1,"keyboard restore");
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            foreach (bool down in new[]{true,false})
                Pump(new InputEventJoypadButton { Device=0, ButtonIndex=JoyButton.B, Pressed=down });
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Title,"joypad cancel");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventJoypadButton { Device=0, ButtonIndex=JoyButton.A, Pressed=down });
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Pick,"joypad accept");
            foreach (JoyButton button in new[] {JoyButton.DpadRight, JoyButton.A})
            {
                foreach (bool down in new[]{true,false})
                    Pump(new InputEventJoypadButton { Device=0, ButtonIndex=button, Pressed=down });
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            }
            Require(opening?.Cursor==1,"joypad direction");
            Click(CampaignButtonCenter());
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && selectedCity==11 && session!.Frame==1430,"Cao Cao opens directly in Yanzhou");
            CheckPlaying(Cue.Realm);
            Require(!buttons.Any(b=>b.Text.Contains("保存") || b.Text.Contains("读取") || b.Text.Contains("音乐")),"no controls over map");
            foreach(var key in new[]{Key.R,Key.Q})
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventKey { Keycode=key,Pressed=down });
                await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
                Require(selectedCity==(key==Key.R?14:11) && session!.Frame==1430,"cycle owned cities");
            }
            var original=session!.Memory(0);
            Click(new Vector2(1760,850));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Roster,"officers on map");
            foreach(bool down in new[]{true,false}) Pump(new InputEventKey {Keycode=Key.Escape,Pressed=down});
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && selectedCity==11 && session.Frame==1430,"return from roster");
            Click(new Vector2(1610,768));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Order,"open council");
            Click(new Vector2(1070,419));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Review,"order confirmation");
            Click(new Vector2(1060,966));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Order && original.AsSpan().SequenceEqual(session.Memory(0)),"cancel order");
            Click(new Vector2(1070,419));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(1690,960));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Order && session.Memory(0)[11*32+8]>original[11*32+8],"execute order");
            Click(new Vector2(1060,966));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map,"close council after commission");
            var executed=session.Memory(0);
            SaveTo(0);
            Save();
            Title();
            LoadSlot();
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && session!.Memory(0).AsSpan().SequenceEqual(executed),"restore completed order");
            Click(new Vector2(1560,850));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Military,"open recruitment");
            Click(new Vector2(1644,500));
            Click(new Vector2(1640,978));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Allocate && recruitment?.Recruits==200,"quote recruitment");
            int troops=recruitment!.Troops(1);
            Click(new Vector2(1693,298));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(recruitment.Troops(0)==1000 && status.Text.Contains("已满"),"troop limit");
            Click(new Vector2(1693,354));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(recruitment.Troops(1)==troops+100,"allocate troops");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventKey { Keycode=Key.F5, Pressed=down });
            Require(page==Page.Allocate && GameSave.Inspect(SlotPath).Draft==DraftPage.Allocate,"save unfinished order");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventJoypadButton { Device=0, ButtonIndex=JoyButton.B, Pressed=down });
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Military && session.Memory(0).AsSpan().SequenceEqual(executed),"cancel recruitment");
            foreach (bool down in new[]{true,false})
                Pump(new InputEventKey { Keycode=Key.Enter, Pressed=down });
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Allocate,"confirm quantity");
            Click(new Vector2(1640,884));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && session.Memory(0)[0xf05]==executed[0xf05]-1,"commit recruitment");
            LoadProgress(FileFor(0),index:0);
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(executed.AsSpan().SequenceEqual(session.Memory(0)),"save unaffected by draft");
            CheckPlaying(Cue.Realm);
            Click(new Vector2(1570,953));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Dispatch && destination==14,"dispatch destination");
            Click(new Vector2(738,440));
            Click(new Vector2(623,600));
            Click(new Vector2(250,878));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.DispatchReview && transfer?.Gold==10 && transfer.Rice==1,"supply review");
            Click(new Vector2(186,813));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && session.Memory(0)[11*32+2]==executed[11*32+2]-10,"supply sent");
            LoadProgress(FileFor(0),index:0);
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(1570,953));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(744,268));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(744,454));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Click(new Vector2(250,878));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && movingRows.SetEquals([1]) &&
                session.Memory(0)[14*32+21]==5,"officer moved directly from the selected party");
            Click(new Vector2(832,304));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(selectedCity==2,"inspect Bingzhou");
            Pump(new InputEventMouseButton { ButtonIndex=MouseButton.Right, Pressed=true });
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && archive!=null && overlay==Overlay.Menu,"pause from map");
            Click(new Vector2(832,304));
            foreach(bool down in new[]{true,false}) Pump(new InputEventKey {Keycode=Key.R,Pressed=down});
            Require(archive!=null && selectedCity==2,"pause blocks input behind the menu");
            Click(new Vector2(940,790));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(overlay==Overlay.Quit && GetViewport().GuiGetFocusOwner() is Button {Text:"继续游戏"},"safe return to title");
            Click(new Vector2(918,568));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(archive==null && selectedCity==2,"resume same city");
            var home=buttons.Single(b=>b.Text=="返回本军主城" && !b.Disabled && b.IsVisibleInTree());
            Click(home.GetGlobalRect().GetCenter());
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && selectedCity==11,"home city");
            Click(new Vector2(1290,1001));
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Realm,"optional overview");
            foreach(bool down in new[]{true,false}) Pump(new InputEventKey {Keycode=Key.Escape,Pressed=down});
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            Require(page==Page.Map && selectedCity==11,"return to same city");
            Title();
            Start();
            Choose(2);
            Confirm();
            BeginDispatch();
            Require(page==Page.Dispatch && destination==16,"Jiangxia skips nonadjacent Jianye");
            CancelQuote();
            ShowMap(20,true);
            Require(buttons[14].HasFocus() && !buttons[14].Disabled && buttons[11].Disabled,"Jiangxia suggests Yuzhou");
            GD.Print("BWH_INPUT_OK mouse / keyboard / joypad");
            Finish();
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }
}
