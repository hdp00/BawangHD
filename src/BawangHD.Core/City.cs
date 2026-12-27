using System.Buffers.Binary;

namespace BawangHD;

public sealed record City(int Id, byte X, byte Y, int Owner, int Gold, int Rice, int Population,
    int Land, int Industry, int DisasterDefense, int Control, int Officers, int Soldiers, int Reserve,
    int Treasures=0)
{
    public int TotalTroops => Soldiers + Reserve;
    public string Name=>NameOf(Id);
    // Simplified transcription of 1D:B683. The final glyph has three 日 components.
    static readonly string[] Names=[
        "辽东","幽州","并州","青州","冀州","西安阳","凉州","安定","长安","西平关",
        "徐州","兖州","洛阳","新野","豫州","建业","扬州","建安","交州","郁林",
        "江夏","荆州","衡阳","长沙","零陵","汉中","成都","涪陵","云南","永晶"
    ];
    public static string NameOf(int id)=>(uint)id<Names.Length ? Names[id] : $"城池 {id+1:00}";

    // 1C:DD79 scans the selected row of 10:9D72 on the verified cartridge.
    public static bool Adjacent(ReadOnlySpan<byte> rom,int from,int to)
    {
        if ((uint)from>=30 || (uint)to>=30 || from==to) return false;
        foreach(byte id in rom.Slice(16+0x10*8192+0x1d72+from*8,8))
        {
            if(id==0xff) break;
            if(id==to) return true;
        }
        return false;
    }

    public static City[] ReadOpening(ReadOnlySpan<byte> rom, byte[] ram)
    {
        Cartridge.Verify(rom);
        if (ram.Length != 8192) throw new InvalidDataException("无效城池数据。");
        int Word(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(ram.AsSpan(offset));
        var result = new City[30];
        for (int i=0; i<result.Length; i++)
        {
            int start=i*32;
            if (ram[start]>7) throw new InvalidDataException("城池归属异常。");
            int officers=0, soldiers=0;
            foreach (byte id in ram.AsSpan(start+17,10))
            {
                if (id==0xff) continue;
                officers++;
                soldiers+=Word(0x3c8+id*12);
            }
            result[i] = new City(i,rom[0x39ef9+i],rom[0x39f17+i],Opening.RulerIndex(ram[start]),
                Word(start+2),Word(start+4),Word(start+6)*100,Word(start+8),Word(start+14),
                ram[start+10],ram[start+11],officers,soldiers,Word(start+12),ram[start+16]);
        }
        return result;
    }
}
