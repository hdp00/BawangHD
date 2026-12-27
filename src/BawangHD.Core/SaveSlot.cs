using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BawangHD;

public enum PlayScene : byte { Raw, Selection, Realm, Map, Battle, CityReport, Defense, DefenseReport, Regroup, Succession, Unified }
public readonly record struct PlayContext(PlayScene Scene, int Ruler=-1, int City=-1)
{
    public static readonly PlayContext Raw = new(PlayScene.Raw);
    public bool Valid => Scene switch
    {
        PlayScene.Raw or PlayScene.Selection => Ruler == -1 && City == -1,
        PlayScene.Realm => Ruler is >= 0 and < 7 && City == -1,
        PlayScene.Map or PlayScene.Battle or PlayScene.CityReport or PlayScene.Defense or PlayScene.DefenseReport or PlayScene.Regroup or PlayScene.Succession or PlayScene.Unified =>
            Ruler is >= 0 and < 7 && City is >= 0 and < 30,
        _ => false
    };
}

// All numbers little endian. The digest covers metadata as well as the core payload.
public static class SaveSlot
{
    const int LegacyHeader = 4 + 32 + 32 + 8;
    const int Header = LegacyHeader + 3;
    public static byte[] Pack(NesSession s)
    {
        var state = s.Capture();
        byte[] data = new byte[Header + state.Length + 32];
        "BWH2"u8.CopyTo(data);
        Convert.FromHexString(Cartridge.RomHash).CopyTo(data, 4);
        Convert.FromHexString(NesSession.CoreHash).CopyTo(data, 36);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(68), s.Frame);
        var context = s.Context;
        if (!context.Valid) throw new InvalidDataException("场景信息无效。");
        if (context.Scene is PlayScene.Battle or PlayScene.Defense) Battlefield.Read(s);
        if (context.Scene==PlayScene.CityReport) CityReport.Read(s);
        if (context.Scene==PlayScene.DefenseReport) DefenseReport.Read(s);
        if (context.Scene==PlayScene.Regroup) Regroup.Read(s);
        if (context.Scene==PlayScene.Succession) Succession.Read(s);
        if (context.Scene==PlayScene.Unified) Unification.Read(s);
        data[76] = (byte)context.Scene;
        data[77] = (byte)(context.Ruler+1);
        data[78] = (byte)(context.City+1);
        state.CopyTo(data, Header);
        SHA256.HashData(data.AsSpan(0, data.Length - 32), data.AsSpan(data.Length - 32));
        return data;
    }

    internal static (long Frame,PlayContext Context,bool Legacy) Inspect(ReadOnlySpan<byte> data)
    {
        bool legacy=data.StartsWith("BWH1"u8);
        if (data.Length <= Header + 32 || (!legacy && !data.StartsWith("BWH2"u8)) ||
            !data[4..36].SequenceEqual(Convert.FromHexString(Cartridge.RomHash)) ||
            !data[36..68].SequenceEqual(Convert.FromHexString(NesSession.CoreHash)) ||
            !data[^32..].SequenceEqual(SHA256.HashData(data[..^32])))
            throw new InvalidDataException("存档版本不兼容或文件损坏。");
        var frame = BinaryPrimitives.ReadInt64LittleEndian(data[68..]);
        var context=legacy ? PlayContext.Raw : new PlayContext((PlayScene)data[76],data[77]-1,data[78]-1);
        if (frame < 0 || !context.Valid) throw new InvalidDataException();
        return (frame,context,legacy);
    }

    public static void Load(NesSession s, ReadOnlySpan<byte> data)
    {
        var (frame,context,legacy)=Inspect(data);
        var backup = s.Capture();
        long previousFrame=s.Frame;
        var previous=s.Context;
        try
        {
            s.Restore(data[(legacy?LegacyHeader:Header)..^32], frame);
            s.Context=legacy ? new Opening(s).InferLegacy() : context;
            if (s.Context.Scene is PlayScene.Battle or PlayScene.Defense) Battlefield.Read(s);
            if (s.Context.Scene==PlayScene.CityReport) CityReport.Read(s);
            if (s.Context.Scene==PlayScene.DefenseReport) DefenseReport.Read(s);
            if (s.Context.Scene==PlayScene.Regroup) Regroup.Read(s);
            if (s.Context.Scene==PlayScene.Succession) Succession.Read(s);
            if (s.Context.Scene==PlayScene.Unified) Unification.Read(s);
        }
        catch (InvalidDataException) { s.Restore(backup, previousFrame); s.Context=previous; throw; }
    }

    public static void Write(NesSession s,string file)=>WritePacked(Pack(s),file);

    internal static void WritePacked(byte[] data,string file)
    {
        bool rotate=true;
        if (File.Exists(file) && File.Exists(file+".bak"))
        {
            try { rotate=GameSave.CanRotate(file); }
            catch(InvalidDataException) { rotate=false; }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(true);
            }
            if (File.Exists(file)) File.Replace(temp, file, rotate ? file + ".bak" : null);
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static bool Read(NesSession s, string file)
    {
        try { Load(s, File.ReadAllBytes(file)); return false; }
        catch (Exception e) when ((e is InvalidDataException or FileNotFoundException) && File.Exists(file + ".bak"))
        {
            Load(s, File.ReadAllBytes(file + ".bak"));
            return true;
        }
    }
}
