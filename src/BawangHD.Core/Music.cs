using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BawangHD;

public enum Theme { Title, Realm, Field, Clash, Duel }

/// <summary>Only the sequencer voices are considered. Sound effects occupy earlier slots.</summary>
public readonly record struct MusicClock(Theme Theme, ulong Key)
{
    public static (int Intro,int Period) Timing(Theme theme) => theme switch
    {
        Theme.Title => (14,1792),
        Theme.Realm => (136,1536),
        Theme.Field => (12,2304),
        Theme.Clash => (12,1536),
        Theme.Duel => (192,2232),
        _ => throw new ArgumentOutOfRangeException(nameof(theme))
    };

    public static MusicClock? Read(ReadOnlySpan<byte> ram)
    {
        if (ram.Length!=2048 || ram[0x7f2]==0) return null;
        int count=ram[0x7f3];
        if (count is <5 or >7 || count!=ram[0x7f4]) return null;
        var voices=ram.Slice(0x700+(11-count)*22,count*22);
        Theme? theme=(count,BinaryPrimitives.ReadUInt16LittleEndian(voices[2..])) switch
        {
            (5,0x8304) => Theme.Title,
            (6,0x99d9) => Theme.Realm,
            (7,0x8e37) => Theme.Field,
            (5,0x84cd) => Theme.Clash,
            (6,0x8740) => Theme.Duel,
            _ => null
        };
        if (theme==null) return null;
        ulong key=14695981039346656037UL;
        for (int i=0;i<voices.Length;i+=22)
        {
            key=unchecked((key^voices[i])*1099511628211UL);
            key=unchecked((key^voices[i+8])*1099511628211UL);
            key=unchecked((key^voices[i+11])*1099511628211UL);
        }
        return new(theme.Value,key);
    }
}

/// <summary>Locally rendered stereo tracks with a lookup from stable cartridge state to musical time.</summary>
public sealed class MusicTrack
{
    public const int Rate=48000;
    public const double Fps=60.099827;
    public static int Samples(int frame)=>(int)Math.Round(frame*Rate/Fps);
    public static int SampleCount(Theme theme)
    {
        var (intro,period)=MusicClock.Timing(theme);
        return Samples(intro+2*period);
    }
    public Theme Theme { get; }
    public int LoopStart { get; }
    public int End { get; }
    public byte[] Stereo { get; }
    readonly Dictionary<ulong,int> positions=new();

    public MusicTrack(Theme theme,ulong[] keys,byte[] stereo)
    {
        Theme=theme;
        var (intro,period)=MusicClock.Timing(theme);
        LoopStart=Samples(intro+period);
        End=SampleCount(theme);
        if (keys.Length!=intro+period || stereo.Length!=4*End) throw new InvalidDataException("曲目长度不符。");
        for(int i=0;i<keys.Length;i++)
            if (!positions.TryAdd(keys[i],i)) throw new InvalidDataException("曲目时序不唯一。");
        Stereo=stereo;
    }

    public int? FrameAt(MusicClock clock) =>
        clock.Theme==Theme && positions.TryGetValue(clock.Key,out int frame) ? frame : null;

    public void Write(BinaryWriter output)
    {
        output.Write("BWM1"u8);
        output.Write((byte)Theme);
        foreach(var pair in positions.OrderBy(p=>p.Value)) output.Write(pair.Key);
        output.Write(Stereo);
    }

    public static MusicTrack Read(string path,Theme theme)
    {
        var (intro,period)=MusicClock.Timing(theme);
        int length=5+(intro+period)*8+SampleCount(theme)*4;
        using var input=File.OpenRead(path);
        if (input.Length!=length+32) throw new InvalidDataException("音乐文件长度不符。");
        using var reader=new BinaryReader(input);
        byte[] body=reader.ReadBytes(length);
        if (!SHA256.HashData(body).AsSpan().SequenceEqual(reader.ReadBytes(32)) ||
            !body.AsSpan(0,4).SequenceEqual("BWM1"u8) || body[4]!=(byte)theme)
            throw new InvalidDataException("音乐文件损坏。");
        var keys=new ulong[intro+period];
        for (int i=0;i<keys.Length;i++) keys[i]=BinaryPrimitives.ReadUInt64LittleEndian(body.AsSpan(5+i*8));
        return new(theme,keys,body[(5+8*keys.Length)..]);
    }
}
