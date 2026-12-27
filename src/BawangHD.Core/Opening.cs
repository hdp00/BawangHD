using System.Buffers.Binary;

namespace BawangHD;

public record Ruler(string Name, int Health, int Force, int Intellect, int Virtue, int Troops, int Cities);

/// <summary>Verified single-player opening. Never writes to RAM or to the cartridge.</summary>
public sealed class Opening(NesSession session)
{
    static readonly string[] Names = ["刘备","曹操","孙策","袁绍","马腾","刘璋","董卓"];
    public static string Founder(int ruler)=>Names[ruler];
    static readonly int[] Records = [0xe28,0x9e4,0xa38,0x420,0xc48,0xe10,0xbdc];
    static readonly int[] Factions = [4,2,3,1,6,5,0];
    public static int RulerIndex(byte faction) => Array.IndexOf(Factions, (int)faction);
    static readonly string[] Fingerprints = ["A151DB25BD6CE482","351C7B03CA505E6C","84A9D881C40A14E0",
        "A41ACBC71E73C758","A28D55B8D0758930","1E586D27D7D3F0BA","0CCABDB912956980"];

    // 1F:F368 selects a faction record via the pointer table at 1F:F379.
    public static byte RulerId(byte[] sram,int owner)
    {
        if (sram.Length!=8192 || (uint)owner>=Factions.Length) throw new InvalidDataException("未识别的势力。");
        return sram[0xf07+8*Factions[owner]];
    }

    public static Ruler[] Roster(byte[] sram)
    {
        if (sram.Length != 8192) throw new InvalidDataException("未识别的存档内存。");
        return Records.Select((offset,i)=>
        {
            int faction=Factions[i];
            string name=Names[i];
            int ruler=RulerId(sram,i);
            // A siege takes even the current ruler out of the city roster. F368
            // still identifies that officer in the faction record after succession.
            int count=Enumerable.Range(0,30).Count(city=>sram[city*32]==faction);
            if (sram[offset] is 0 or 255 && ruler<237 && count>0 &&
                sram[0x3c0+12*ruler] is >0 and <=100)
            {
                offset=0x3c0+12*ruler;
                name=Officer.NameOf((byte)ruler);
            }
            return new Ruler(name,sram[offset],sram[offset+1],sram[offset+2],sram[offset+4],
                BinaryPrimitives.ReadUInt16LittleEndian(sram.AsSpan(offset+8)),
                count);
        }).ToArray();
    }

    public int Cursor
    {
        get
        {
            var m = session.Memory();
            if (m[0x10] != 0x2b || m[0x11] != 0xda || m[0x12] >= 7 || m[0x12] != m[0x46c])
                throw new InvalidDataException("当前场景不是君主选择。");
            return m[0x12];
        }
    }

    public void Advance(int count, Pad key = Pad.None)=>Advance(count,key,false);

    void Advance(int count,Pad key,bool fingerprint)
    {
        for (int i = 0; i < count; i++) session.Step(i < 3 ? key : Pad.None,fingerprint && i==count-1);
    }

    public int Setting=>session.Memory(0)[0xf02];

    public void NewGame(int setting=0)
    {
        if((uint)setting>2) throw new ArgumentOutOfRangeException(nameof(setting));
        if (session.Frame != 0) throw new InvalidOperationException();
        Advance(500);
        Advance(90, Pad.Start,true);
        Expect("0E0E8035287D9DAA");
        Advance(90, Pad.Start,true);
        Expect("16D86512E20DC87A");
        // 0B:DBB1 records the original three-way choice, 09:D757 writes it to 6F02.
        for(int i=0;i<setting;i++) Advance(30,Pad.Down);
        if(session.Memory()[18]!=setting) throw new InvalidDataException("未识别的开局选项。");
        Advance(360, Pad.Start,true);
        Expect("FE0DDCEA9EF2EE61");
        Advance(120, Pad.A,true);
        if(Setting!=setting) throw new InvalidDataException("开局选项未生效。");
        Expect(Fingerprints[Cursor]);
        session.Context = new(PlayScene.Selection);
    }

    void Expect(string prefix)
    {
        if (!Cartridge.Hash(session.Video).StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException($"第 {session.Frame} 帧出现未识别场景，操作已停止。");
    }

    public void Select(int target)
    {
        if (target is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(target));
        for (int n = 0; n < 6; n++)
        {
            int current = Cursor;
            if (current == target) return;
            Pad direction = (current & 1) == 1 && (target & 1) == 0 ? Pad.Left :
                current / 2 != target / 2 ? Pad.Down : Pad.Right;
            Advance(30, direction,true);
            Expect(Fingerprints[Cursor]);
        }
        throw new InvalidDataException("选择君主超时。");
    }

    public void Confirm()
    {
        int selected = Cursor;
        Advance(240, Pad.A);
        if (ReadFirstTurn() != selected) throw new InvalidDataException("开局结果与选择不一致。");
        session.Context = new(PlayScene.Realm,selected);
    }

    public int CampaignRuler => session.Context.Ruler >= 0
        ? session.Context.Ruler : throw new InvalidDataException("尚未确定玩家。");

    public void Browse(int city=-1)
    {
        if (session.Context.Scene is PlayScene.Battle or PlayScene.Defense or PlayScene.CityReport or PlayScene.DefenseReport or PlayScene.Regroup or PlayScene.Succession or PlayScene.Unified)
            throw new InvalidOperationException("请先完成当前战斗或事件。");
        if (city is < -1 or >= 30) throw new ArgumentOutOfRangeException(nameof(city));
        session.Context = new(city<0 ? PlayScene.Realm : PlayScene.Map,CampaignRuler,city);
    }

    internal PlayContext InferLegacy()
    {
        try { _=Cursor; return new(PlayScene.Selection); }
        catch (InvalidDataException) { return new(PlayScene.Realm,ReadFirstTurn()); }
    }

    int ReadFirstTurn()
    {
        var m = session.Memory();
        int index = 2 * m[0x425] + m[0x424];
        if (m[0x42d] != 8 || m[0x432] != 0xb6 || m[0x424] > 1 || index >= 7)
            throw new InvalidDataException("未识别的开局状态。");
        return index;
    }
}
