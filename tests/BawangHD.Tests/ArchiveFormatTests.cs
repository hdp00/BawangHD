using System.Buffers.Binary;
using System.Security.Cryptography;
using Xunit;

namespace BawangHD.Tests;

// Metadata only. No filesystem, emulator, or player saves.
public sealed class ArchiveFormatTests
{
    static byte[] Seal(byte[] bytes)
    {
        SHA256.HashData(bytes.AsSpan()[..^32],bytes.AsSpan()[^32..]);
        return bytes;
    }

    static byte[] State(long frame,PlayScene scene=PlayScene.Map,byte city=4,bool legacy=false)
    {
        var bytes=new byte[(legacy?76:79)+8+32];
        (legacy?"BWH1"u8:"BWH2"u8).CopyTo(bytes);
        Convert.FromHexString(Cartridge.RomHash).CopyTo(bytes,4);
        Convert.FromHexString(NesSession.CoreHash).CopyTo(bytes,36);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(68),frame);
        if(!legacy)
        {
            bytes[76]=(byte)scene;
            bytes[77]=7;
            bytes[78]=(byte)(city+1);
        }
        return Seal(bytes);
    }

    [Fact]
    public void OldSlotsKeepTheirOwnMetadata()
    {
        Assert.Equal(new SlotInfo(PlayContext.Raw,null,90,true),GameSave.InspectPacket(State(90,legacy:true)));
        Assert.Equal(new SlotInfo(new(PlayScene.Map,6,4),null,91,false),GameSave.InspectPacket(State(91)));
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(State(-1)));
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(State(92,city:30)));
        var unsupported=State(92);
        unsupported[3]=(byte)'X';
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(unsupported)));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public void BattleTimeCannotWrap(int version)
    {
        var packet=new byte[72+State(0).Length+32];
        "BWH6"u8.CopyTo(packet);
        packet[3]=(byte)('0'+version);
        packet[4]=23;
        State(100,PlayScene.Battle).CopyTo(packet,72);
        var info=GameSave.InspectPacket(Seal(packet));
        Assert.True(info.InRound);
        Assert.Equal(123,info.Frame);
        State(long.MaxValue,PlayScene.Battle).CopyTo(packet,72);
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(packet)));
    }

    [Fact]
    public void OrderRequestCannotBeInTheFuture()
    {
        var state=State(8195,PlayScene.Battle);
        var packet=new byte[80+state.Length+32];
        "BWHB"u8.CopyTo(packet);
        state.CopyTo(packet,80);
        packet[4]=43;
        packet[72]=42;
        Assert.Equal(8238,GameSave.InspectPacket(Seal(packet)).Frame);
        packet[72]=44;
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(packet)));
        packet[72]=0;
        packet[76]=2;
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(packet)));
    }

    [Fact]
    public void DayPacketHasSeparateTimingAndLabel()
    {
        var state=State(100,PlayScene.Defense);
        var packet=new byte[72+state.Length+32];
        "BWHA"u8.CopyTo(packet);
        state.CopyTo(packet,72);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4),539);
        var info=GameSave.InspectPacket(Seal(packet));
        Assert.True(info.EndingDay);
        Assert.Equal(639,info.Frame);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4),1620);
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(packet)));
    }

    [Fact]
    public void MusicAndHandoffValidateEachLayer()
    {
        var prior=State(90,PlayScene.DefenseReport,2);
        var start=State(120);
        var handoff=GameSave.PackHandoff(prior,start,State(121),0);
        var music=new MusicPosition(Theme.Realm,123);
        var packet=GameSave.WithMusic(handoff,music);
        var info=GameSave.InspectPacket(packet);
        Assert.Equal(PlayScene.DefenseReport,info.HandoffFrom);
        Assert.Equal(music,info.Music);
        Assert.Equal(121,info.Frame);
        packet[5]^=1;
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(packet));
        handoff[^33]^=1;
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(GameSave.WithMusic(Seal(handoff),music)));
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(handoff[..13]));
        Assert.Throws<InvalidDataException>(()=>GameSave.PackHandoff(prior,start,State(119),0));
        Assert.Throws<InvalidDataException>(()=>GameSave.PackHandoff(prior,start,State(121,city:3),0));
        BinaryPrimitives.WriteInt32LittleEndian(handoff.AsSpan(5),int.MaxValue);
        Assert.Throws<InvalidDataException>(()=>GameSave.InspectPacket(Seal(handoff)));
    }
}
