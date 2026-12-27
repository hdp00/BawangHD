using System.Buffers.Binary;

namespace BawangHD;

// Numeric codes from the cartridge. MarchRoutes previews costs, the cartridge executes the move.
public enum TerrainKind : byte { Forest, Type1, Plain, Water, Mountain, Fort, Village1, Village2, Village3 }

public sealed class BattleTerrain
{
    public const int Width=32, Height=19;
    readonly TerrainKind[,] tiles;
    public int Rows=>tiles.GetLength(1);

    // The cartridge skips hardware row 15 when scrolling between name tables.
    public static int Row(int y)=>y switch
    {
        >=0 and <15=>y,
        >=16 and <=20=>y-1,
        _=>throw new ArgumentOutOfRangeException(nameof(y))
    };

    public static int NativeY(int row)=>row switch
    {
        >=0 and <15=>row,
        >=15 and <=Height=>row+1,
        _=>throw new ArgumentOutOfRangeException(nameof(row))
    };

    public TerrainKind this[int x,int y]=>x is >=0 and <Width && Row(y)<Rows ? tiles[x,Row(y)] :
        throw new ArgumentOutOfRangeException();

    public BattleTerrain(ReadOnlySpan<byte> rom,int city)
    {
        if (city is <0 or >=30) throw new ArgumentOutOfRangeException(nameof(city));
        Cartridge.Verify(rom);
        // Only Liaodong has an automatic attacking position below the normal cursor area.
        tiles=new TerrainKind[Width,city==0?Height+1:Height];
        for(int row=0;row<Rows;row++)
        for(int x=0;x<Width;x++)
        {
            int y=NativeY(row);
            int quadrant=(x>>4)+2*(y>>4);
            int index=rom[0x31f96+4*city+quadrant];
            int bank=rom[0x118cb+index]-0x20;
            int address=BinaryPrimitives.ReadUInt16LittleEndian(rom[(0x117db+index*2)..]);
            int start=16+bank*8192+address-0x8000;
            int tile=rom[start+(y&15)*16+(x&15)];
            int type=tile<128 ? rom[0x1175b+tile] : 0;
            if (type>8) throw new InvalidDataException("未知战场地形。");
            tiles[x,row]=(TerrainKind)type;
        }
    }
}
