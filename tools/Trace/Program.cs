using BawangHD;
using System.Buffers.Binary;
using System.IO.Compression;

var root = Path.GetFullPath("../../../../../", AppContext.BaseDirectory);
var rom = Path.Combine(root, "local/game.nes");
Cartridge.Prepare(Path.Combine(root, "../霸王的大陆.exe"), rom);
var dir = Path.Combine(root, "local/trace");
Directory.CreateDirectory(dir);
using var s = new NesSession(Path.Combine(root, ".tools/fceumm/fceumm_libretro.dll"), rom,
    captureMedia:args.FirstOrDefault()!="--conquest");
if(args is ["--checkpoint-test"])
{
    CheckpointCheck.Run(s);
    return;
}
if(args is ["--conquest"] or ["--conquest","--resume"] or ["--conquest","--resume","--expand",_])
{
    new Conquest(s,File.ReadAllBytes(rom)).Run(root,args.Length>=2,args.Length==4?int.Parse(args[3]):0);
    return;
}
if (args is ["--sortie-save"] or ["--sortie-load"])
{
    DefenseReplay.Sortie(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--sortie-save");
    return;
}
if (args is ["--grain-save"] or ["--grain-load"])
{
    DefenseReplay.Grain(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--grain-save");
    return;
}
if (args is ["--evacuate-save"] or ["--evacuate-load"])
{
    DefenseReplay.Evacuate(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--evacuate-save");
    return;
}
if (args is ["--xuzhou-save"] or ["--xuzhou-load"])
{
    DefenseReplay.Xuzhou(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--xuzhou-save");
    return;
}
if (args is ["--succession-save"] or ["--succession-load"])
{
    DefenseReplay.SuccessionReplay(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--succession-save");
    return;
}
if (args is ["--counter-save"] or ["--counter-load"])
{
    DefenseReplay.Counterattack(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--counter-save");
    return;
}
if (args is ["--routes-save"] or ["--routes-load"])
{
    DefenseReplay.Routes(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--routes-save");
    return;
}
if (args is ["--defense-save"] or ["--defense-load"])
{
    DefenseReplay.Run(s,File.ReadAllBytes(rom),Path.Combine(root,"local","test"),args[0]=="--defense-save");
    return;
}
if (args is ["--campaign-save"] or ["--campaign-load"])
{
    var data=File.ReadAllBytes(rom);
    var checkpoint=Path.Combine(root,"local","test","campaign-check.bwh");
    if (args[0]=="--campaign-save")
    {
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        for(int month=1;month<=53;month++)
        {
            if (month==53) GameSave.Write(s,Path.Combine(root,"local","test","may-check.bwh"));
            using var record=new RecordOrder(s,data);
            var date=record.Confirm(true);
            if(date.Year!=189+month/12 || date.Month!=1+month%12 ||
                (month<53 && (s.Context.Scene!=PlayScene.Map || date.Active!=0 || date.Orders!=3)))
                throw new InvalidDataException($"Unexpected turn {month} at {s.Frame}");
            if (month%12==0) Console.Error.WriteLine($"Year {date.Year} frame {s.Frame}");
        }
        GameSave.Write(s,checkpoint);
    }
    else if (GameSave.Read(s,data,checkpoint).Backup) throw new InvalidDataException("Stale campaign checkpoint");
    if (s.Frame!=286286 || CityReport.Read(s)!=new CityReport(2,1,null) ||
        City.ReadOpening(data,s.Memory(0))[2].Population!=19700)
        throw new InvalidDataException($"Unexpected report at {s.Frame}");
    CityReport.Continue(s);
    if (CityReport.Read(s)!=new CityReport(2,1,222)) throw new InvalidDataException("Unexpected governor");
    CityReport.Continue(s);
    if (Calendar.Read(s.Memory(0))!=new Calendar(193,6,0,3) || s.Context.Scene!=PlayScene.Map)
        throw new InvalidDataException("Month handover failed");
    for(int month=54;month<=64;month++)
    {
        using var next=new RecordOrder(s,data);
        next.Confirm(true);
        if (month==56)
        {
            var city=City.ReadOpening(data,s.Memory(0))[2];
            if (CityReport.Read(s)!=new CityReport(2,4,222,8) ||
                (city.Population,city.Land,city.DisasterDefense,city.Soldiers)!=(17800,28,34,1890))
                throw new InvalidDataException("Drought result mismatch");
            var report=GameSave.Pack(s);
            CityReport.Continue(s);
            var expected=s.Memory(0);
            GameSave.Load(s,data,report);
            CityReport.Continue(s);
            if (!s.Memory(0).AsSpan().SequenceEqual(expected)) throw new InvalidDataException("Drought replay mismatch");
        }
        if (s.Context.Scene!=PlayScene.Map || Calendar.Read(s.Memory(0))!=new Calendar(189+month/12,month%12+1,0,3))
            throw new InvalidDataException($"Unexpected month {month}");
    }
    if(args[0]=="--campaign-save") GameSave.Write(s,Path.Combine(root,"local","test","defense-month.bwh"));
    var prior=GameSave.Pack(s);
    DefenseReplay.Arrive(s,data);
    GameSave.Load(s,data,prior);
    using var order=new DomesticOrder(s,data,Investment.Land,0);
    if(order.Confirm().OrdersLeft!=2) throw new InvalidDataException("Next order failed");
    Console.WriteLine($"CAMPAIGN {Cartridge.Hash(s.Memory(0))}");
    return;
}
if (args is ["--audio", _, ..])
{
    Console.WriteLine(FormattableString.Invariant($"Hz={s.SampleRate} fps={s.Fps:F6}"));
    foreach (var token in args.Skip(1))
    {
        var parts = token.Split('/');
        int frames = int.Parse(parts[0]);
        if (frames <= 0) throw new ArgumentOutOfRangeException(nameof(frames));
        var key = parts.Length > 1 ? Enum.Parse<Pad>(parts[1], true) : Pad.None;
        long onset = -1, pairs = 0;
        int peak = 0;
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256);
        for (int i = 0; i < frames; i++)
        {
            s.Step(i < 3 ? key : Pad.None);
            var pcm = s.Audio;
            if (pcm.Length % 2 != 0) throw new InvalidDataException("Incomplete stereo sample");
            pairs += pcm.Length / 2;
            hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm));
            foreach (short value in pcm) peak = Math.Max(peak, Math.Abs((int)value));
            if (onset < 0 && peak >= 256) onset = s.Frame;
        }
        Console.WriteLine($"{token} end={s.Frame} pairs={pairs} peak={peak} onset={onset} pcm={Convert.ToHexString(hash.GetHashAndReset())[..16]} video={Cartridge.Hash(s.Video)[..16]}");
    }
    return;
}
if (args is ["--battle-save"] or ["--battle-load"])
{
    BattleReplay.Run(s,rom,Path.Combine(root,"local","test","battle-check.bwh"),args[0]=="--battle-save");
    return;
}
string clashSlot=Path.Combine(root,"local","test","clash-check.bwh");
if (args is ["--clash-save"] or ["--clash-load"])
{
    BattleReplay.Run(s,rom,clashSlot,args[0]=="--clash-save",true);
    return;
}
if (args is ["--from-clash" or "--from-approach", ..])
{
    if (args[0]=="--from-approach") clashSlot=Path.Combine(root,"local","test","approach-check.bwh");
    if (SaveSlot.Read(s,clashSlot)) throw new InvalidDataException("Stale clash checkpoint.");
    args=args[1..];
}
foreach (var token in args)
{
    var parts = token.Split('/');
    int count = int.Parse(parts[0]);
    var key = parts.Length > 1 ? Enum.Parse<Pad>(parts[1], true) : Pad.None;
    for (int i = 0; i < count; i++) s.Step(i < 3 ? key : Pad.None);
    string path = Path.Combine(dir, s.Frame.ToString());
    Console.WriteLine($"{s.Frame} {key} {Cartridge.Hash(s.Video)[..16]}");
    File.WriteAllBytes(path + ".ram", s.Memory());
    File.WriteAllBytes(path + ".sav", s.Memory(0));
    // A developer-only PNG of the libretro framebuffer. Not referenced by the game.
    using var image = File.Create(path + ".png");
    image.Write(new byte[]{137,80,78,71,13,10,26,10});
    void Chunk(string id, byte[] bytes)
    {
        Span<byte> n = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(n, bytes.Length);
        image.Write(n);
        uint crc = uint.MaxValue;
        foreach (var b in System.Text.Encoding.ASCII.GetBytes(id).Concat(bytes))
        {
            image.WriteByte(b);
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320);
        }
        BinaryPrimitives.WriteUInt32BigEndian(n, ~crc);
        image.Write(n);
    }
    byte[] header = new byte[13];
    BinaryPrimitives.WriteInt32BigEndian(header, s.Width);
    BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), s.Height);
    header[8] = 8;
    header[9] = 2;
    Chunk("IHDR", header);
    using var buffer = new MemoryStream();
    using (var zip = new ZLibStream(buffer, CompressionLevel.Fastest, true))
    {
        var video = s.Video;
        for (int y = 0; y < s.Height; y++)
        {
            zip.WriteByte(0);
            for (int x = 0; x < s.Width; x++)
            {
                int index = y * s.Width + x;
                if (s.PixelFormat == 1)
                {
                    for (int c = 2; c >= 0; c--) zip.WriteByte(video[4 * index + c]);
                    continue;
                }
                int value = BinaryPrimitives.ReadUInt16LittleEndian(video[(2*index)..]);
                bool rgb565 = s.PixelFormat == 2;
                zip.WriteByte((byte)((value >> (rgb565 ? 11 : 10) & 31) * 255 / 31));
                int mask = rgb565 ? 63 : 31;
                zip.WriteByte((byte)((value >> 5 & mask) * 255 / mask));
                zip.WriteByte((byte)((value & 31) * 255 / 31));
            }
        }
    }
    Chunk("IDAT", buffer.ToArray());
    Chunk("IEND", []);
}
