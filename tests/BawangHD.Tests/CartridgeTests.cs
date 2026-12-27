global using Xunit;

namespace BawangHD.Tests;

internal static class Fixture
{
    internal static readonly string Root = Path.GetFullPath("../../../../../", AppContext.BaseDirectory);
    internal static string Original => Path.Combine(Root, "..", "霸王的大陆.exe");
    internal static string Rom => Path.Combine(Root, "local", "game.nes");
    internal static string Dll => Path.Combine(Root, ".tools", "fceumm", "fceumm_libretro.dll");
}

public class CartridgeTests
{
    [Fact]
    public void OriginalMatchesKnownResource()
    {
        Cartridge.Prepare(Fixture.Original, Fixture.Rom);
        var data = File.ReadAllBytes(Fixture.Rom);
        Assert.Equal(524304, data.Length);
        Assert.Equal(Cartridge.RomHash, Cartridge.Hash(data));
        Assert.Equal(19, (data[6] >> 4) | (data[7] & 240));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(65536)]
    [InlineData(524303)]
    public void RejectsChangedByte(int offset)
    {
        var data = Cartridge.Extract(File.ReadAllBytes(Fixture.Original));
        data[offset] ^= 0x10;
        Assert.Throws<InvalidDataException>(() => Cartridge.Verify(data));
    }

    [Fact]
    public void RejectsWrongVersionAndTruncation()
    {
        Assert.Throws<InvalidDataException>(() => Cartridge.Extract(new byte[909312]));
        Assert.Throws<InvalidDataException>(() => Cartridge.Verify("NES"u8));
    }
}
