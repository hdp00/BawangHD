namespace BawangHD;

/// <summary>1C:C17F / C4A8. The cartridge computes proceeds only after accepting the order.</summary>
public sealed class TreasureSale : CityOrder
{
    public int Quantity { get; }
    public int Proceeds { get; }
    public static int UnitPrice(ReadOnlySpan<byte> rom)=>rom[16+0x1c*8192+0x4b5];

    public TreasureSale(NesSession session,byte[] rom,int quantity):base(session,rom)
    {
        try
        {
            if(quantity<=0 || quantity>before.Treasures) throw new InvalidOperationException("请核对出售的宝物数量。");
            Quantity=quantity;
            Proceeds=quantity*UnitPrice(rom);
            var ram=session.Memory(0);
            VisitFacility(Facility.Merchant);
            Enter(120,0xc1b8,"商人入口");
            flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==1,"出售宝物");
            flow.Advance(120,Pad.A);
            var m=session.Memory();
            Require(m[0x401]==8 && m[0x48e]==0 && m[0x490]==before.Treasures,"宝物上限");
            Amount(quantity,0);
            m=session.Memory();
            Require((m[16],m[17],m[18])==(0x41,0xd6,0) && m[0x401]==9 && m[0x48e]==quantity &&
                ram.AsSpan(0,0xf06).SequenceEqual(session.Memory(0).AsSpan(0,0xf06)),"出售确认");
        }
        catch { Dispose(); throw; }
    }

    public TradeReceipt Confirm()
    {
        CheckPending();
        try
        {
            flow.Advance(600,Pad.A);
            var m=session.Memory();
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6 && m[0x401]==17 &&
                (m[0x42c]|m[0x42d]<<8)==Proceeds && ram[0xf05]==orders-1 &&
                city==before with {Gold=Math.Min(9999,before.Gold+Proceeds),Treasures=before.Treasures-Quantity},
                "出售实收与库存");
            flow.Advance(120,Pad.A);
            Finish();
            return new(before,city,orders-1);
        }
        finally { Dispose(); }
    }
}
