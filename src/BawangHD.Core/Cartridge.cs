using System.Security.Cryptography;

namespace BawangHD;

public static class Cartridge
{
    public const string ExeHash = "288B22669D6739696B32585C7AF81DBF8ACAFDB63CB38484765890F0710E61EA";
    public const string RomHash = "0586B01EE3835C92A398F5DFEEA1318E022F588A7788D6ADBB053E09EC597786";
    public const int Size = 524304;
    public static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));

    public static void Verify(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != Size || !rom[..4].SequenceEqual("NES\x1a"u8) ||
            rom[4] != 16 || rom[5] != 32 || (rom[6] & 4) != 0 ||
            ((rom[6] >> 4) | (rom[7] & 0xf0)) != 19 || Hash(rom) != RomHash)
            throw new InvalidDataException("ROM 版本不匹配或数据损坏。");
    }

    public static byte[] Extract(ReadOnlySpan<byte> exe)
    {
        // Only this exact PE resource layout is supported.
        if (Hash(exe) != ExeHash) throw new InvalidDataException("未识别的汉化版 EXE。");
        var rom = exe.Slice(0x55098, Size);
        Verify(rom);
        return rom.ToArray();
    }

    public static void Prepare(string exePath, string romPath)
    {
        byte[] rom = Extract(File.ReadAllBytes(exePath));
        if (File.Exists(romPath)) { Verify(File.ReadAllBytes(romPath)); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(romPath))!);
        using var output = new FileStream(romPath, FileMode.CreateNew, FileAccess.Write);
        output.Write(rom);
    }
}
