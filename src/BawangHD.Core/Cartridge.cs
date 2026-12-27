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

    internal static byte[] WithDistantDispatch(byte[] original)
    {
        var patched=(byte[])original.Clone();
        const int bankSize=8192;
        Span<byte> At(int bank,int address,int length)=>patched.AsSpan(16+bank*bankSize+(address&0x1fff),length);

        // Keep DD79 on the successful path so adjacent dispatch uses the same
        // instructions as an existing save. Only its rejection can try a distant city.
        void RouteRejection(int address,byte message,byte handler)
        {
            var code=At(0x1b,address,5);
            if(!code.SequenceEqual(new byte[]{0xa9,message,0x4c,0x6d,0xf2}))
                throw new InvalidDataException("调度入口版本不匹配。");
            code[0]=0x4c;
            code[1]=handler;
            code[2]=0xf6;
        }
        ReadOnlySpan<byte> retry=[
            // F680 and F698. Only a negative 0402 means adjacency rejected the target.
            0xad,0x02,0x04, 0x10,0x08,             // LDA $0402; BPL move_error
            0x20,0xb0,0xf6, 0xb0,0x03,             // JSR distant_city; BCS move_error
            0x4c,0x0c,0xa7,                        // JMP $A70C (continue moving officers)
            0xa9,0x2f, 0x4c,0x6d,0xf2,            // move_error: LDA #$2F; JMP $F26D
            0xff,0xff,0xff,0xff,0xff,0xff,
            0xad,0x02,0x04, 0x10,0x08,             // LDA $0402; BPL cargo_error
            0x20,0xb0,0xf6, 0xb0,0x03,             // JSR distant_city; BCS cargo_error
            0x4c,0x51,0xb8,                        // JMP $B851 (continue shipping cargo)
            0xa9,0x55, 0x4c,0x6d,0xf2,            // cargo_error: LDA #$55; JMP $F26D
            0xff,0xff,0xff,0xff,0xff,0xff,
            // F6B0. Resolve the cursor again, reject self and invalid tiles, and
            // use DDA0 to look up ownership. The original settlement still runs.
            0x20,0xba,0xde, 0xc0,0x1e, 0xb0,0x16,  // JSR $DEBA; CPY #30; BCS invalid
            0x98, 0xcd,0x70,0x04, 0xf0,0x10, 0x48, // TYA; CMP $0470; BEQ invalid; PHA
            0x20,0xa0,0xdd, 0xcd,0x03,0x6f,        // JSR $DDA0; CMP $6F03
            0xd0,0x06,                             // BNE other_owner
            0x68, 0x8d,0x02,0x04, 0x18,0x60,       // PLA; STA $0402; CLC; RTS
            0x68, 0x38,0x60];                      // other_owner: PLA; invalid: SEC; RTS
        var space=At(0x1f,0xf680,retry.Length);
        if(space.IndexOfAnyExcept((byte)0xff)>=0) throw new InvalidDataException("调度扩展区版本不匹配。");
        retry.CopyTo(space);
        RouteRejection(0xa777,0x2f,0x80);
        RouteRejection(0xb864,0x55,0x98);
        return patched;
    }
}
