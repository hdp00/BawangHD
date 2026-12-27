namespace BawangHD.Tests;

[Collection("Emulator")]
public class SessionTests(ITestOutputHelper output)
{
    static NesSession Open()
    {
        Cartridge.Prepare(Fixture.Original, Fixture.Rom);
        return new NesSession(Fixture.Dll, Fixture.Rom);
    }

    [Fact]
    public void AllCartridgeOfficersHaveNames()
    {
        var names=Enumerable.Range(0,237).Select(i=>Officer.NameOf((byte)i)).ToArray();
        Assert.All(names,name=>Assert.InRange(name.Length,2,3));
        Assert.Equal("袁谭",names[9]);
        Assert.Equal("吴懿",names[66]);
        Assert.Equal("司马懿",names[86]);
        Assert.Equal("曹洪",names[126]);
        Assert.Equal("董茶奴",names[172]);
        Assert.Equal("糜竺",names[188]);
        Assert.Equal("糜芳",names[189]);
        Assert.Equal("吕范",names[233]);
        Assert.Equal("武将 255",Officer.NameOf(255));
    }

    [Fact]
    public void BootAndInput()
    {
        using var s = Open();
        var images = new HashSet<string>();
        bool heard = false;
        for (int i = 0; i < 1200; i++)
        {
            s.Step();
            if (i % 20 == 19) images.Add(Cartridge.Hash(s.Video));
            heard |= s.Audio.ContainsAnyExcept((short)0);
        }
        output.WriteLine($"{s.Width}x{s.Height}, {s.Fps} Hz, {s.SampleRate} audio, {images.Count} distinct, SRAM {s.Memory(0).Length}");
        Assert.Equal(2048, s.Memory().Length);
        Assert.InRange(s.Fps, 59, 61);
        Assert.True(heard);
        Assert.True(images.Count > 1);
        var idle = SaveSlot.Pack(s);
        for (int i = 0; i < 120; i++) s.Step();
        var before = s.Memory();
        SaveSlot.Load(s, idle);
        for (int i = 0; i < 120; i++) s.Step(i < 4 ? Pad.Start : Pad.None);
        Assert.NotEqual(before, s.Memory());
    }

    [Fact]
    public void SevenRulers()
    {
        using var s = Open();
        var flow = new Opening(s);
        flow.NewGame();
        var roster = Opening.Roster(s.Memory(0));
        // 1E:DDCD..DE55 copies city records and officer records before the first AI turn.
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=s.Memory(0);
        Assert.Equal(rom.AsSpan(16+0x20c00,30*32).ToArray(),ram[..0x3c0]);
        Assert.Equal(rom.AsSpan(16+0x22000,237*12).ToArray(),ram[0x3c0..0xedc]);
        var cities=City.ReadOpening(rom,ram);
        foreach(var c in cities)
        {
            Assert.Equal(rom[16+0x1c*8192+0x1ee9+c.Id],c.X);
            Assert.Equal(rom[16+0x1c*8192+0x1f07+c.Id],c.Y);
            Assert.Equal(Opening.RulerIndex(rom[16+0x20c00+32*c.Id]),c.Owner);
            var officers=DomesticOrder.Officers(ram,c.Id);
            Assert.Equal(c.Officers,officers.Length);
            Assert.Equal(c.Soldiers,officers.Sum(o=>o.Troops));
            foreach(var officer in officers)
                Assert.Equal(rom[16+0x22000+12*officer.Id+4],officer.Virtue);
        }
        Assert.Equal(new[] { 78,82,90,75,80,61,88 }, roster.Select(r => r.Health));
        Assert.Equal(new[] { 1,2,4,3,3,4,2 }, roster.Select(r => r.Cities));
        Assert.Equal(new[] { 71,84,95,70,82,39,87 }, roster.Select(r => r.Force));
        Assert.Equal(new[] { 65,89,61,52,54,44,47 }, roster.Select(r => r.Intellect));
        Assert.Equal(new[] { 99,97,90,50,84,77,11 }, roster.Select(r => r.Virtue));
        Assert.Equal(new[] { 700,1000,1000,1000,1000,1000,1000 }, roster.Select(r => r.Troops));
        foreach (int n in new[]{0,1,2,3,4,5,6,0})
        {
            flow.Select(n);
            Assert.Equal(n, flow.Cursor);
            var state = SaveSlot.Pack(s);
            flow.Confirm();
            Assert.Equal(n, flow.CampaignRuler);
            Assert.Throws<InvalidDataException>(() => flow.Cursor);
            SaveSlot.Load(s, state);
        }
    }

    [Fact]
    public void MapAndBingzhouCommands()
    {
        using var s=Open();
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        var cities=City.ReadOpening(File.ReadAllBytes(Fixture.Rom),s.Memory(0));
        Assert.Equal(30,cities.Select(c=>(c.X,c.Y)).Distinct().Count());
        Assert.Equal(11,cities.Count(c=>c.Owner<0));
        var home=Assert.Single(cities,c=>c.Owner==0);
        Assert.Equal(new City(2,144,31,0,190,280,21000,30,35,40,45,3,2100,100),home);
        Assert.Equal(2200,home.TotalTroops);
        flow.Advance(120,Pad.A);
        flow.Advance(120,Pad.A);
        flow.Advance(180,Pad.A);
        Assert.Equal(1820,s.Frame);
        Assert.Equal(home.X,s.Memory()[0x0c]);
        Assert.Equal(home.Y+1,s.Memory()[0x0a]);
        flow.Advance(180,Pad.A);
        Assert.StartsWith("160D01A896B0411A",Cartridge.Hash(s.Video));
        flow.Advance(60,Pad.A);
        Assert.StartsWith("5BAFA8C5C967624F",Cartridge.Hash(s.Video));
        Assert.Equal(home, City.ReadOpening(File.ReadAllBytes(Fixture.Rom),s.Memory(0))[2]);
        flow.Advance(60,Pad.Down);
        Assert.Equal(2,s.Memory()[0x12]);
        flow.Advance(60,Pad.Right);
        Assert.Equal(3,s.Memory()[0x12]);
        flow.Advance(60,Pad.B);
        Assert.StartsWith("160D01A896B0411A",Cartridge.Hash(s.Video));
    }

    [Fact]
    public void SaveMigrationAndContext()
    {
        static byte[] Legacy(byte[] data)
        {
            byte[] old=[..data[..76],..data[79..]];
            old[3]=(byte)'1';
            System.Security.Cryptography.SHA256.HashData(old.AsSpan(0,old.Length-32)).CopyTo(old,old.Length-32);
            return old;
        }
        byte[] checkpoint;
        using(var s=Open())
        {
            var flow=new Opening(s);
            flow.NewGame();
            flow.Select(2);
            SaveSlot.Load(s,Legacy(SaveSlot.Pack(s)));
            Assert.Equal(PlayScene.Selection,s.Context.Scene);
            Assert.Equal(2,flow.Cursor);
            flow.Confirm();
            SaveSlot.Load(s,Legacy(SaveSlot.Pack(s)));
            Assert.Equal(new PlayContext(PlayScene.Realm,2),s.Context);
            flow.Browse(17);
            checkpoint=SaveSlot.Pack(s);
        }
        using var resumed=Open();
        SaveSlot.Load(resumed,checkpoint);
        Assert.Equal(new PlayContext(PlayScene.Map,2,17),resumed.Context);
        foreach (int i in new[]{76,77,78})
        {
            var bad=checkpoint.ToArray();
            bad[i]=255;
            System.Security.Cryptography.SHA256.HashData(bad.AsSpan(0,bad.Length-32)).CopyTo(bad,bad.Length-32);
            Assert.Throws<InvalidDataException>(()=>SaveSlot.Load(resumed,bad));
            Assert.Equal(new PlayContext(PlayScene.Map,2,17),resumed.Context);
        }
    }

    [Fact]
    public void EveryCursorRoute()
    {
        using var s = Open();
        var flow = new Opening(s);
        flow.NewGame();
        for (int from=0; from<7; from++)
        {
            flow.Select(from);
            var initial = SaveSlot.Pack(s);
            for (int to=0; to<7; to++)
            {
                SaveSlot.Load(s, initial);
                flow.Select(to);
                Assert.Equal(to, flow.Cursor);
            }
        }
    }

    [Fact]
    public void ReplayAndDiskRecovery()
    {
        string file = Path.Combine(Fixture.Root, "local", "test", Guid.NewGuid() + ".bwh");
        using var s = Open();
        for (int i = 0; i < 1200; i++) s.Step();
        SaveSlot.Write(s, file);
        string[] Replay()
        {
            var hashes = new string[240];
            for (int i = 0; i < hashes.Length; i++)
            {
                s.Step(i < 3 ? Pad.Start : (i is >= 140 and < 143 ? Pad.Down : Pad.None));
                hashes[i] = Cartridge.Hash(s.Memory()) + Cartridge.Hash(s.Memory(0)) + Cartridge.Hash(s.Video);
            }
            return hashes;
        }
        var expected = Replay();
        Assert.False(SaveSlot.Read(s, file));
        Assert.Equal(1200, s.Frame);
        Assert.Equal(expected, Replay());
        SaveSlot.Write(s, file);
        var original = File.ReadAllBytes(file);
        foreach (int offset in new[] { 3, 4, 36, 68, 80, original.Length - 1 })
        {
            byte[] bad = (byte[])original.Clone();
            bad[offset] ^= 1;
            Assert.Throws<InvalidDataException>(() => SaveSlot.Load(s, bad));
            Assert.Equal(1440, s.Frame);
        }
        File.WriteAllBytes(file, original[..20]);
        Assert.True(SaveSlot.Read(s, file));
        Assert.Equal(1200, s.Frame);
        File.Delete(file);
        File.Delete(file + ".bak");
    }
}
