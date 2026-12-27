using System.Buffers.Binary;

namespace BawangHD;

public sealed record TradeReceipt(City Before,City After,int OrdersLeft);

/// <summary>Read the local market and its exact quote before accepting a rice trade.</summary>
public sealed class MarketOrder : CityOrder
{
    public bool Sell { get; }
    public int Quantity { get; private set; }
    public int Rate { get; }
    public int Limit { get; }
    public int Price { get; private set; }
    // PRG 1C:C345/C420 clears a borrowed balance. DDDC caps the receiving balance.
    public static (int Gold,int Rice) Balance(bool sell,int gold,int rice,int price,int quantity)=>
        sell?(Math.Min(9999,gold+price),Math.Max(0,rice-quantity)):
            (Math.Max(0,gold-price),Math.Min(9999,rice+quantity));
    public int GoldAfter=>Balance(Sell,before.Gold,before.Rice,Price,Quantity).Gold;
    public int RiceAfter=>Balance(Sell,before.Gold,before.Rice,Price,Quantity).Rice;
    public int GoldChanged=>Math.Abs(GoldAfter-before.Gold);
    public int RiceChanged=>Math.Abs(RiceAfter-before.Rice);

    public MarketOrder(NesSession session,byte[] rom,bool sell,int? quantity=null) : base(session,rom)
    {
        try
        {
            Sell=sell;
            VisitFacility(Facility.Merchant);
            Enter(120,0xc1b8,"商人");
            Require(session.Memory()[18]==0,"交易种类");
            Enter(120,0xc2bc,"米市");
            if (sell) flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==(sell?1:0),"交易方向");
            flow.Advance(120,Pad.A);
            var m=session.Memory();
            Require(m[16]==0x76 && m[17]==3 && Word(m,0x48e)==0,"交易数量");
            Rate=ReadRate(m);
            Limit=Word(m,0x490);
            Require(Rate>0,"米价");
            if (quantity.HasValue) Quote(quantity.Value);
        }
        catch { Dispose(); throw; }
    }

    public void Quote(int quantity)
    {
        CheckPending();
        if (Quantity!=0) throw new InvalidOperationException("本次交易已核价。");
        try
        {
            if (quantity<=0 || quantity>Limit)
                throw new InvalidOperationException($"本城此次最多可{(Sell?"卖":"买")} {Limit} 米，请核对数量。");
            Amount(quantity,0);
            var m=session.Memory();
            Require((m[16],m[17],m[18])==(0x41,0xd6,0) && Word(m,0x48e)==quantity,"交易确认");
            Quantity=quantity;
            Price=Word(m,0x42c);
            var ram=session.Memory(0);
            Require(City.ReadOpening(rom,ram)[before.Id]==before && ram[0xf05]==orders &&
                Price==(Sell?quantity*Rate/100:quantity*100/Rate),"交易前金米与报价");
        }
        catch { Dispose(); throw; }
    }

    // C23C/C258 write a single byte. $0493 may still hold an earlier menu entry.
    internal static int ReadRate(ReadOnlySpan<byte> m)=>m[0x492];

    static int Word(byte[] ram,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(ram.AsSpan(offset));

    public TradeReceipt Confirm()
    {
        CheckPending();
        if (Quantity==0) throw new InvalidOperationException("请先核对交易数量。");
        try
        {
            flow.Advance(600,Pad.A);
            var m=session.Memory();
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6,"交易结果页");
            var ram=session.Memory(0);
            var city=City.ReadOpening(rom,ram)[before.Id];
            Require(ram[0xf05]==orders-1 && city==before with
            {
                Gold=GoldAfter,
                Rice=RiceAfter
            },"交易金米与命令书");
            flow.Advance(120,Pad.A);
            Finish();
            return new TradeReceipt(before,city,orders-1);
        }
        finally { Dispose(); }
    }
}
