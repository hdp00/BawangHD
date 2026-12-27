using System.Buffers.Binary;

namespace BawangHD;

public enum VillageService { Market, Armory, Clinic }
public enum VillageStep { Trade=0, Buy, Sell, Treatment=4, Category, Goods=7, Receipt, Arrival }

public sealed record VillageVisit(VillageService Service,VillageStep Step,Officer Visitor,int MaxHealth,byte Worn,byte Flags)
{
    public int Quantity { get; init; }
    public int Limit { get; init; }
    public int Rate { get; init; }
    public int Gold { get; init; }
    public int Cursor { get; init; }
    public IReadOnlyList<Equipment> Goods { get; init; }=[];
    internal bool MatchesTreatment(Officer after,int reported)
    {
        int missing=MaxHealth-Visitor.Health;
        return Step==VillageStep.Treatment && missing>0 && reported>=Math.Min(35,missing) &&
            reported<=Math.Min(45,missing) && after==Visitor with {Health=Visitor.Health+reported};
    }
    public int Price=>Step switch
    {
        VillageStep.Buy=>Math.Min(Quantity*100/Rate,Gold),
        VillageStep.Sell=>Quantity*Rate/100,
        VillageStep.Treatment=>50,
        VillageStep.Goods=>Goods[Cursor].Price,
        _=>0
    };

    // 0C:A4E2 uses the three pairs in 11:9BA4, independent of the landscape tile.
    public static VillageService? At(ReadOnlySpan<byte> rom,int city,int x,int y)
    {
        if((uint)city>=30 || (uint)x>=32 || (uint)y>=20 || y==15) return null;
        int first=16+17*8192+0x1ba4+6*city;
        for(int i=0;i<3;i++)
            if(rom[first+2*i]==x && rom[first+2*i+1]==y) return (VillageService)i;
        return null;
    }

    // C4F9 uses the field shop's own tier table, including its special stock.
    internal static Equipment Item(ReadOnlySpan<byte> rom,int city,int category,int index)
    {
        if((uint)city>=30 || (uint)category>=4 || (uint)index>=4) throw new ArgumentOutOfRangeException();
        const int bank=16+9*8192;
        int tier=rom[bank+0x525+city];
        byte id=rom[bank+0x8de+16*tier+4*category+index];
        if(id>=32 || id/8!=category) throw new InvalidDataException("无法识别军中装备。");
        return new(id,BinaryPrimitives.ReadUInt16LittleEndian(rom[(bank+0x89e+2*id)..]));
    }

    // C73B checks 90 here. The city shop has a different threshold.
    public string? Unavailable(Equipment gear,int gold)=>gear switch
    {
        _ when gold<gear.Price=>"金不足",
        {Id:15} when Visitor.Id!=38=>"限关羽",
        {Id:23} when Visitor.Id!=153=>"限张飞",
        {Id:22} when Visitor.Force<90=>"武力需达 90",
        {Id:30} when Visitor.Virtue<90=>"德行需达 90",
        _ when (gear.Flag&Flags)!=0=>"已售出",
        _=>null
    };

    static void Check(bool ok)
    {
        if(!ok) throw new InvalidDataException("无法核对战场聚落。");
    }

    internal static VillageVisit Read(ReadOnlySpan<byte> rom,byte[] m,byte[] ram,int city,int x,int y,BattleArmy army)
    {
        int Word(int at)=>BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(at));
        var service=(VillageService)m[0x470];
        var step=(VillageStep)m[0x501];
        Check(rom.Length==Cartridge.Size && m[0x500]==9 && m[0x50f]==0 &&
            (m[0x300],m[0x304])==(255,255) && At(rom,city,x,y)==service);
        var unit=army.Units.SingleOrDefault(u=>u.Slot==m[0x509]);
        Check(unit!=null && unit.X==x && unit.Y==y && unit.Officer<237);
        var officer=DomesticOrder.ReadOfficer(ram,unit!.Officer);
        var visit=new VillageVisit(service,step,officer,CityFacilities.MaxHealth(rom,officer.Id),
            Equipment.Worn(ram,officer),ram[0xfe1]);
        int cursor=m[18];
        switch(step)
        {
            case VillageStep.Arrival: Check(Word(16)==0xc848 && cursor==0); break;
            case VillageStep.Trade: Check(service==VillageService.Market && Word(16)==0xc1e2 && cursor==0); break;
            case VillageStep.Buy:
            case VillageStep.Sell:
                bool sell=step==VillageStep.Sell;
                int rate=rom[16+16*8192+0xfc0+2*city+(sell?0:1)];
                int limit=sell?army.Rice:(army.Gold*rate+99)/100;
                Check(service==VillageService.Market && m[16]==0x76 && m[17]<=3 &&
                    rate>0 && m[0x492]==rate && Word(0x490)==limit && Word(0x48e)<=limit);
                return visit with {Rate=rate,Limit=limit,Gold=army.Gold,Quantity=Word(0x48e),Cursor=m[17]};
            case VillageStep.Treatment:
                Check(service==VillageService.Clinic && Word(16)==0xc4af && cursor==0 && Word(0x42c)==50 &&
                    officer.Health<visit.MaxHealth);
                break;
            case VillageStep.Category: Check(service==VillageService.Armory && Word(16)==0xc518 && cursor==0); break;
            case VillageStep.Goods:
                Check(service==VillageService.Armory && Word(16)==0xc72e && cursor<4 && m[0x44c]<32);
                var stock=new Equipment[4];
                for(int i=0;i<4;i++)
                {
                    stock[i]=Item(rom,city,m[0x44c]/8,i);
                    Check(stock[i].Id==m[0x44c+i] && stock[i].Price==Word(0x42c+i*3));
                }
                return visit with {Goods=stock,Cursor=cursor};
            case VillageStep.Receipt: break;
            default: Check(false); break;
        }
        return visit;
    }
}
