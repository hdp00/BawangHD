using BawangHD;
using Godot;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using static System.Math;

public partial class Main
{
    enum Phrase { Victory, Defeat, United, Promotion, Alarm }
    readonly AudioStreamPlayer accent=new();
    readonly Dictionary<Phrase,AudioStreamWav> phrases=new();
    (long Frame,Phrase Id)? lastPhrase;

    void SignalEvent(Phrase id)
    {
        if(session==null || seekOnLoad || lastPhrase==(session.Frame,id)) return;
        lastPhrase=(session.Frame,id);
        if(musicLevel==0 || soundMuted) return;
        accent.Stream=phrases[id];
        accent.Play();
    }

    void StopPhrase()
    {
        accent.Stop();
        accent.Stream=null;
        lastPhrase=null;
    }

    // Original short pentatonic phrases. A plucked lead, bronze overtones and a low drum.
    // Pitch and duration are separate from the cartridge's time and random stream.
    static AudioStreamWav MakePhrase(Phrase id)
    {
        (int[] notes,double beat)=id switch
        {
            Phrase.United=>(new[]{50,57,62,64,66,69,66,69,74},.235),
            Phrase.Victory=>(new[]{57,62,66,69,74},.163),
            Phrase.Defeat=>(new[]{62,57,55,50},.265),
            Phrase.Promotion=>(new[]{69,71,74,78},.105),
            _=>(new[]{50,57,50},.147)
        };
        const int rate=MusicTrack.Rate;
        int count=(int)(rate*(beat*(notes.Length-1)+1.05));
        var data=new byte[4*count];
        var mix=new double[2*count];
        for(int j=0;j<notes.Length;j++)
        {
            double hz=440*Pow(2,(notes[j]-69)/12d);
            bool last=j==notes.Length-1;
            int onset=(int)(j*beat*rate);
            double pan=j%2==0?.15:-.15;
            for(int i=onset;i<count;i++)
            {
                double t=(i-onset)/(double)rate;
                double phase=Tau*hz*t;
                double ring=Exp(-(last?4.8:9)*t)*(Sin(phase)+.31*Sin(2.005*phase)+.15*Sin(3.012*phase));
                double strike=.23*Sin(4.37*phase)*Exp(-25*t);
                double drum=(j==0 || last) && id!=Phrase.Promotion?
                    .84*Exp(-11*t)*Sin(Tau*(73*t+2*(1-Exp(-20*t)))):0;
                double envelope=Min(1,t*260)*Min(1,(count-i)/2200d);
                mix[i*2]+=envelope*((ring+strike)*(1-pan)+drum);
                mix[i*2+1]+=envelope*((ring+strike)*(1+pan)+drum);
            }
        }
        for(int i=0;i<mix.Length;i++)
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i*2),(short)(21000*Tanh(mix[i]*.63)));
        return new AudioStreamWav { Format=AudioStreamWav.FormatEnum.Format16Bits,MixRate=rate,Stereo=true,Data=data };
    }
}
