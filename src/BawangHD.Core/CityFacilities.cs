namespace BawangHD;

public enum Facility : byte { Armory, Academy, Clinic, Merchant }

public static class CityFacilities
{
    // 1C:C017 reads a city type. C098 maps its menu slots to the service IDs.
    const int Bank=16+0x1c*8192;

    internal static byte Kind(ReadOnlySpan<byte> rom,int city)
    {
        if((uint)city>=30) throw new ArgumentOutOfRangeException(nameof(city));
        byte kind=rom[Bank+0x25+city];
        return kind<10?kind:throw new InvalidDataException("未识别的城内设施。");
    }

    public static ReadOnlySpan<byte> Services(ReadOnlySpan<byte> rom,int city)
    {
        int kind=Kind(rom,city);
        return rom.Slice(Bank+0x10e+kind*4,kind<6?2:kind<9?3:4);
    }

    public static bool Has(ReadOnlySpan<byte> rom,int city,Facility facility)=>
        Services(rom,city).Contains((byte)facility);

    // 1F:F387 gets a base record from 11:8000, separate from the current army.
    public static int MaxHealth(ReadOnlySpan<byte> rom,byte id)=>
        id<237?rom[16+0x11*8192+id*12]:throw new ArgumentOutOfRangeException(nameof(id));
}
