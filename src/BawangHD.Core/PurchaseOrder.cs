using System.Buffers.Binary;

namespace BawangHD;

public readonly record struct Equipment(byte Id,int Price=0)
{
    // Transcribed from the 32 name records addressed by 10:9B12.
    static readonly string[] Names=[
        "短剑","飞剑","长剑","破斩剑","大剑","青釭剑","倚天剑","七星宝剑",
        "薙刀","眉尖刀","三尖刀","钩镰刀","偃月刀","凤嘴刀","龙牙刀","关王刀",
        "矛","双戟","单钩枪","战斧","双钩枪","方天画戟","狼牙枪","蛇矛",
        "纶巾","笼手","兜","硬皮","鳞铠","甲胄","圣者之衣","黄金铠"
    ];
    public string Name=>Names[Id];
    public int Category=>Id/8;
    public bool Armor=>Id>=24;
    public int Flag=>Id switch {15=>2,23=>4,22=>8,30=>16,_=>0};

    public static byte Worn(byte[] ram,Officer officer)=>ram[0x3c0+12*officer.Id+10];
    public static Equipment Weapon(byte packed)=>new((byte)(packed&31));
    public static Equipment Protection(byte packed)=>new((byte)(24+(packed>>5)));
    public Equipment Current(byte packed)=>Armor?Protection(packed):Weapon(packed);
    public byte Replace(byte packed)=>(byte)(Armor ? (packed&31)|((Id-24)<<5) : (packed&224)|Id);

    // 0F:CA0C and CA17 use different tables from the duel initiative code.
    public int CombatValue(ReadOnlySpan<byte> rom)=>rom[16+15*8192+0xa1f+Id];
    public int DuelWeight(ReadOnlySpan<byte> rom)=>rom[16+23*8192+0x12c0+Id];

    public string? Unavailable(City city,Officer officer,byte flags)
    {
        if(city.Gold<Price) return "金不足";
        return Id switch
        {
            15 when officer.Id!=38=>"限关羽",
            23 when officer.Id!=153=>"限张飞",
            22 when officer.Force<91=>"武力需达 91",
            30 when officer.Virtue<91=>"德行需达 91",
            _ when (flags&Flag)!=0=>"已售出",
            _=>null
        };
    }

    public static Equipment Stock(ReadOnlySpan<byte> rom,int city,int category,int slot)
    {
        if(!CityFacilities.Has(rom,city,Facility.Armory)) throw new InvalidOperationException("本城没有武器店。");
        if((uint)category>=4 || (uint)slot>=4) throw new InvalidOperationException("请选择本店商品。");
        const int bank=16+9*8192;
        int tier=rom[16+28*8192+0x801+city];
        int first=bank+0x8de+tier*16+category*4;
        byte id=rom[first+slot];
        int price=BinaryPrimitives.ReadUInt16LittleEndian(rom.Slice(bank+0x89e+id*2,2));
        if(city==27 && rom[first]==16 && slot==3) return new(23,400);
        return new(id,price);
    }
}

public sealed record PurchaseReceipt(City After,Officer Officer,Equipment Bought,int OrdersLeft);

public sealed class PurchaseOrder : CityOrder
{
    public int Row { get; }
    public int Slot { get; }
    public Officer Recipient { get; }
    public Equipment Item { get; }
    public byte Worn { get; }
    readonly byte flags;

    public PurchaseOrder(NesSession s,byte[] rom,int row,int category,int slot):base(s,rom)
    {
        try
        {
            Row=row;
            Slot=slot;
            var ram=s.Memory(0);
            var list=DomesticOrder.Officers(ram,before.Id);
            if((uint)row>=list.Length) throw new InvalidOperationException("请选择本城驻将。");
            Recipient=list[row];
            Worn=Equipment.Worn(ram,Recipient);
            flags=ram[0xfe1];
            Item=Equipment.Stock(rom,before.Id,category,slot);
            if(Item.Unavailable(before,Recipient,flags) is string reason) throw new InvalidOperationException(reason);
            VisitFacility(Facility.Armory);
            Enter(150,0xd758,"武器店选将");
            for(int i=0;i<row;i++) flow.Advance(30,Pad.Down);
            Require(s.Memory()[18]==row,"装备人选");
            Enter(150,0xc7f4,"装备类别");
            Require(s.Memory()[0x481]==Recipient.Id,"佩戴者");
            Pick(category);
            Enter(180,0xc9c5,"商店货单");
            var m=s.Memory();
            for(int i=0;i<4;i++)
            {
                var item=Equipment.Stock(rom,before.Id,category,i);
                Require(m[0x44c+i]==item.Id && m[0x42c+i*3]+256*m[0x42d+i*3]==item.Price &&
                    m[0x42e+i*3]==0,"货物与标价");
            }
            Pick(slot);
            Enter(180,0xd641,"购置确认");
            m=s.Memory();
            Require((m[0x400],m[0x401],m[18])==(5,23,0) && m[0x44c]==Item.Id && m[0x472]==Item.Flag &&
                m[0x42c]+256*m[0x42d]==Item.Price && ram.AsSpan(0,0xf06).SequenceEqual(s.Memory(0).AsSpan(0,0xf06)),
                "装备与费用");
        }
        catch { Dispose(); throw; }
    }

    void Pick(int index)
    {
        if(index>=2) flow.Advance(30,Pad.Down);
        if(index%2!=0) flow.Advance(30,Pad.Right);
        Require(session.Memory()[18]==index,"货单位置");
    }

    public PurchaseReceipt Confirm()
    {
        CheckPending();
        try
        {
            flow.Advance(600,Pad.A);
            var m=session.Memory();
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            Require(m[0x401]==17 && m[16] is 0x7b or 0x7f && m[17]==0xb6 && ram[0xf05]==orders-1 &&
                city==before with {Gold=before.Gold-Item.Price} && Equipment.Worn(ram,Recipient)==Item.Replace(Worn) &&
                ram[0xfe1]==(flags|Item.Flag) && DomesticOrder.ReadOfficer(ram,Recipient.Id)==Recipient,
                "装备、金与命令书");
            flow.Advance(120,Pad.A);
            Finish();
            return new(city,Recipient,Item,orders-1);
        }
        finally { Dispose(); }
    }
}
