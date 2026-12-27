using System.Buffers.Binary;

namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class MusicTests
{
    static string PathFor(Theme theme)=>Path.Combine(Fixture.Root,"local","music",theme+".bwm");

    [Fact]
    public void SuppressingOriginalMediaCopiesKeepsTheSameFrameAndState()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        static (long Frame,byte[] Work,byte[] Ram,MusicClock? Music) AtTitle(bool capture)
        {
            using var s=new NesSession(Fixture.Dll,Fixture.Rom,capture);
            var flow=new Opening(s);
            flow.NewGame();
            flow.Select(2);
            Assert.False(s.Video.IsEmpty);
            flow.Confirm();
            Assert.Equal(capture,!s.Audio.IsEmpty);
            Assert.Equal(capture,!s.Video.IsEmpty);
            return (s.Frame,s.Memory(),s.Memory(0),MusicClock.Read(s.Memory()));
        }
        var reference=AtTitle(true);
        var hd=AtTitle(false);
        Assert.Equal(reference.Frame,hd.Frame);
        Assert.Equal(reference.Work,hd.Work);
        Assert.Equal(reference.Ram,hd.Ram);
        Assert.Equal(reference.Music,hd.Music);
    }

    [Fact]
    public void PlaybackPositionIsBoundedAndChecksummedWithTheOriginalState()
    {
        var original="BWH2-test"u8.ToArray();
        Assert.Null(GameSave.ReadMusic(original));
        foreach(var theme in Enum.GetValues<Theme>())
        {
            var (intro,period)=MusicClock.Timing(theme);
            int begin=MusicTrack.Samples(intro+period);
            int end=MusicTrack.Samples(intro+2*period);
            var loop=new MusicPosition(theme,begin);
            Assert.Equal(loop,GameSave.ReadMusic(GameSave.WithMusic(original,loop)));
            var last=new MusicPosition(theme,end-1);
            var wrapped=GameSave.WithMusic(original,last);
            Assert.Equal(last,GameSave.ReadMusic(wrapped));
            Assert.Equal(original,wrapped[9..^32]);
            Assert.Throws<InvalidDataException>(()=>GameSave.WithMusic(wrapped,last));
            Assert.Throws<InvalidDataException>(()=>GameSave.WithMusic(original,new(theme,end)));
            Assert.Throws<InvalidDataException>(()=>GameSave.WithMusic(original,new(theme,-1)));
            wrapped[6]^=1;
            Assert.Throws<InvalidDataException>(()=>GameSave.ReadMusic(wrapped));
        }
        Assert.Throws<InvalidDataException>(()=>GameSave.WithMusic(original,new((Theme)255,0)));
    }

    [Fact]
    public void MusicClockSurvivesSaveAndDoesNotAdvanceTheCore()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        var title=MusicTrack.Read(PathFor(Theme.Title),Theme.Title);
        var realm=MusicTrack.Read(PathFor(Theme.Realm),Theme.Realm);
        Assert.Null(MusicClock.Read(s.Memory()));
        flow.NewGame();
        var cursor=MusicClock.Read(s.Memory())!.Value;
        Assert.Equal(448,title.FrameAt(cursor));
        Assert.Null(realm.FrameAt(cursor));
        flow.Select(1);
        flow.Confirm();
        var position=SaveSlot.Pack(s);
        var clock=MusicClock.Read(s.Memory())!.Value;
        Assert.Equal(215,realm.FrameAt(clock));
        Assert.Equal(position,SaveSlot.Pack(s));
        flow.Advance(1536);
        Assert.Equal(clock,MusicClock.Read(s.Memory()));
        flow.Advance(73);
        var after=MusicClock.Read(s.Memory());
        Assert.Equal(288,realm.FrameAt(after!.Value));
        SaveSlot.Load(s,position);
        Assert.Equal(clock,MusicClock.Read(s.Memory()));
        flow.Advance(73);
        Assert.Equal(after,MusicClock.Read(s.Memory()));
    }

    [Fact]
    public void LocalScoreHasStereoDynamicsAndSeamlessLoops()
    {
        foreach(var theme in Enum.GetValues<Theme>())
        {
            var track=MusicTrack.Read(PathFor(theme),theme);
            Assert.InRange(track.End-track.LoopStart,24*MusicTrack.Rate,39*MusicTrack.Rate);
            int Sample(int i,int ch)=>BinaryPrimitives.ReadInt16LittleEndian(track.Stereo.AsSpan(i*4+2*ch));
            for(int c=0;c<2;c++)
                Assert.InRange(Math.Abs(Sample(track.End-1,c)-Sample(track.LoopStart,c)),0,4000);
            double total=0,width=0;
            int peak=0;
            for(int i=0;i<track.End;i+=13)
            {
                int l=Sample(i,0),r=Sample(i,1);
                peak=Math.Max(peak,Math.Max(Math.Abs(l),Math.Abs(r)));
                total+=(double)l*l+(double)r*r;
                width+=(double)(l-r)*(l-r);
            }
            Assert.InRange(peak,9000,30000);
            Assert.InRange(Math.Sqrt(total*13/(track.End*2)),3000,6500);
            Assert.True(width>total*0.002);
        }
    }

    [Fact]
    public void ScoreRejectsDamagedTracksAndUnknownVoices()
    {
        Assert.Null(MusicClock.Read([]));
        Assert.Null(MusicClock.Read(new byte[2048]));
        string file=Path.Combine(Fixture.Root,"local","test","damaged.bwm");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes=File.ReadAllBytes(PathFor(Theme.Title));
        bytes[^100]^=1;
        File.WriteAllBytes(file,bytes);
        Assert.Throws<InvalidDataException>(()=>MusicTrack.Read(file,Theme.Title));
        File.WriteAllBytes(file,bytes[..90]);
        Assert.Throws<InvalidDataException>(()=>MusicTrack.Read(file,Theme.Title));
    }
}
