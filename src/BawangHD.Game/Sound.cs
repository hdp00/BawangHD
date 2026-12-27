using Godot;
using BawangHD;
using System;
using System.IO;
using System.Collections.Generic;
using System.Buffers.Binary;
using Cue=BawangHD.Theme;
using static System.Math;

public partial class Main
{
    enum Effect { Select, Back, Save, Step, Steel, Drum }
    readonly AudioStreamPlayer score=new(), effect=new();
    readonly Dictionary<Effect,AudioStreamWav> effects=new();
    MusicTrack? track;
    Button? musicButton,soundButton;
    bool soundMuted,seekOnLoad;
    int musicLevel=3,soundLevel=3;
    const string SettingsPath="user://sound.cfg";

    bool finishing;
    void Finish()=>Shutdown(0);

    async void Shutdown(int exitCode)
    {
        if(finishing) return;
        finishing=true;
        SetProcessInput(false);
        SetProcess(false);
        panel.Hide();
        StopPhrase();
        score.Stop();
        effect.Stop();
        score.Stream=null;
        effect.Stream=null;
        // Let the audio server retire the last voices before shutting down the scene tree.
        // Fixed-FPS checks can exhaust a scene timer before the mixer runs even once.
        ulong until=Time.GetTicksMsec()+180;
        while(Time.GetTicksMsec()<until)
        {
            if(smoke) OS.DelayMsec(5);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        }
        GetTree().Quit(exitCode);
    }

    void SetupSound(bool testing)
    {
        AddChild(score);
        AddChild(effect);
        AddChild(accent);
        foreach(var id in Enum.GetValues<Phrase>()) phrases.Add(id,MakePhrase(id));
        foreach(var id in Enum.GetValues<Effect>()) effects.Add(id,MakeEffect(id));
        if (!testing)
        {
            using var settings=new ConfigFile();
            if (settings.Load(SettingsPath)==Error.Ok)
            {
                musicLevel=Clamp(settings.GetValue("sound","music",3).AsInt32(),0,4);
                soundLevel=Clamp(settings.GetValue("sound","effects",3).AsInt32(),0,4);
                soundMuted=settings.GetValue("sound","mute",false).AsBool();
                fullscreen=settings.GetValue("display","fullscreen",false).AsBool();
                windowPreset=Clamp(settings.GetValue("display","preset",0).AsInt32(),0,widths.Length-1);
            }
        }
        SetLevels();
    }

    void SetLevels(bool save=false)
    {
        score.VolumeLinear=soundMuted?0:musicLevel*0.16f;
        accent.VolumeLinear=score.VolumeLinear;
        effect.VolumeLinear=soundMuted?0:soundLevel*0.20f;
        string Level(int n)=>soundMuted || n==0 ? "静音" : $"{n*25}%";
        if (IsInstanceValid(musicButton)) musicButton!.Text="音乐　"+Level(musicLevel);
        if (IsInstanceValid(soundButton)) soundButton!.Text="音效　"+Level(soundLevel);
        if (!save || smoke) return;
        using var settings=new ConfigFile();
        settings.SetValue("sound","music",musicLevel);
        settings.SetValue("sound","effects",soundLevel);
        settings.SetValue("sound","mute",soundMuted);
        settings.SetValue("display","fullscreen",fullscreen);
        settings.SetValue("display","preset",windowPreset);
        if (settings.Save(SettingsPath)!=Error.Ok) status.Text="音画设置仅本次生效";
    }

    void VolumeButtons(int x,int y)
    {
        void Adjust(bool music)
        {
            if (soundMuted) soundMuted=false;
            else if (music) musicLevel=(musicLevel+1)%5;
            else soundLevel=(soundLevel+1)%5;
            SetLevels(true);
            if (!music) PlayEffect(Effect.Select);
        }
        musicButton=ActionAt("",x,y,304,()=>Adjust(true),true,84);
        soundButton=ActionAt("",x+336,y,304,()=>Adjust(false),false,84);
        foreach(var button in new[]{musicButton,soundButton})
        {
            button.AddThemeFontSizeOverride("font_size",24);
            button.TooltipText="点击循环调节音量　·　M 或手柄 Back 切换全部静音";
        }
        SetLevels();
    }

    MusicPosition? savedMusic;

    MusicPosition? NowPlaying()
    {
        if(track==null || !score.Playing) return null;
        double seconds=score.GetPlaybackPosition();
        if(!double.IsFinite(seconds) || seconds<0) return null;
        int sample=(int)Round(seconds*MusicTrack.Rate);
        if(sample>=track.End) sample=track.LoopStart+(sample-track.End)%(track.End-track.LoopStart);
        return new(track.Theme,sample);
    }

    void MusicForPage()
    {
        // UI pages are stable checkpoints. Never play sound while the core is probing a menu.
        var clock=session==null ? null : MusicClock.Read(session.Memory());
        Cue? cue=page==Page.Title?Cue.Title:clock?.Theme;
        if (!cue.HasValue)
        {
            score.Stop();
            return;
        }
        try
        {
            if (cue!=track?.Theme)
            {
                score.Stop();
                track=null;
                string path=Path.Combine(BaseDir,"local","music",cue+".bwm");
                if(!File.Exists(path)) return;
                track=MusicTrack.Read(path,cue.Value);
                score.Stream=new AudioStreamWav { MixRate=MusicTrack.Rate,Stereo=true,
                    Format=AudioStreamWav.FormatEnum.Format16Bits,Data=track.Stereo,
                    LoopMode=AudioStreamWav.LoopModeEnum.Forward,LoopBegin=track.LoopStart,LoopEnd=track.End };
            }
            if (savedMusic is {} position && position.Theme==track.Theme)
            {
                score.Stop();
                score.Play((float)position.Sample/MusicTrack.Rate);
            }
            else if (seekOnLoad && clock.HasValue && track.FrameAt(clock.Value) is int frame)
            {
                score.Stop();
                score.Play((float)(frame/MusicTrack.Fps));
            }
            else if (!score.Playing) score.Play();
        }
        catch(Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            score.Stop();
            track=null;
            GD.PushWarning($"无法载入重制乐曲 {cue}。{ex.Message}");
        }
    }

    void PlayEffect(Effect id)
    {
        if (soundMuted || soundLevel==0) return;
        effect.Stream=effects[id];
        effect.Play();
    }

    static AudioStreamWav MakeEffect(Effect id)
    {
        int rate=MusicTrack.Rate;
        int n=id switch { Effect.Save or Effect.Steel=>rate/2,Effect.Drum=>rate/3,_=>rate/9 };
        byte[] bytes=new byte[n*2];
        var random=new Random(591);
        double Sine(double hz,double t)=>Sin(Tau*hz*t);
        for(int i=0;i<n;i++)
        {
            double t=i/(double)rate;
            double air=random.NextDouble()*2-1;
            double tone=id switch
            {
                Effect.Save=>Sine(587,t)*Exp(-11*t)+(t>0.09?Sine(880,t-0.09)*Exp(-9*(t-0.09)):0),
                Effect.Steel=>(Sine(1261,t)+0.7*Sine(2064,t)+0.45*Sine(3373,t))*Exp(-10*t)*0.65+air*Exp(-45*t),
                Effect.Drum=>(Sine(80,t)+0.54*Sine(137,t)+0.5*air*Exp(-45*t))*Exp(-12*t),
                Effect.Step=>(Sine(218,t)+air)*Exp(-50*t),
                Effect.Back=>(Sine(327,t)+0.4*Sine(516,t))*Exp(-37*t),
                _=>(Sine(784,t)+0.48*Sine(1201,t)+0.36*air)*Exp(-46*t)
            };
            double env=Min(1,i/80d)*Min(1,(n-i)/360d);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2*i),(short)(9100*env*tone));
        }
        return new AudioStreamWav { Format=AudioStreamWav.FormatEnum.Format16Bits,MixRate=rate,Data=bytes };
    }
}
