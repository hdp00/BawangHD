namespace BawangHD;

public sealed record TransferReceipt(City Source,City Destination,int OrdersLeft);

public readonly record struct CargoLimit(int Gold,int Rice,int Treasures)
{
    // 19:B8DA-B963 takes the minimum of source stock and free space per item.
    public static CargoLimit Between(City source,City target)=>new(
        Math.Min(source.Gold,Math.Max(0,9999-target.Gold)),
        Math.Min(source.Rice,Math.Max(0,9999-target.Rice)),
        Math.Min(source.Treasures,Math.Max(0,99-target.Treasures)));

    public string? Excess(int gold,int rice,int treasures)=>
        gold>Gold?$"金最多可运 {Gold:N0}":rice>Rice?$"米最多可运 {Rice:N0}":
        treasures>Treasures?$"宝物最多可运 {Treasures}":null;
}

/// <summary>Two city commands with different map cursors. Stop at the original confirmation.</summary>
public sealed class TransferOrder : CityOrder
{
    public static bool CanTarget(ReadOnlySpan<byte> rom,City source,City target,bool relocate,bool allowDistantDispatch=true)=>
        source.Owner>=0 && source.Id!=target.Id && (target.Owner==source.Owner
            ? allowDistantDispatch || City.Adjacent(rom,source.Id,target.Id)
            : relocate && target.Owner<0 && City.Adjacent(rom,source.Id,target.Id));

    public City Destination { get; }
    public int Gold { get; }
    public int Rice { get; }
    public int Treasures { get; }
    public bool VacatesSource=>moving.Length>0 && moving.Length==stationed.Length;
    public bool AwaitingAbandonment { get; private set; }
    readonly byte[] moving;
    readonly byte[] stationed;
    readonly byte[] receiving;

    public TransferOrder(NesSession session,byte[] rom,int city,int gold,int rice,int treasures=0) :
        this(session,rom,city,gold,rice,treasures,[]) {}

    public TransferOrder(NesSession session,byte[] rom,int city,int[] officerRows) :
        this(session,rom,city,0,0,0,officerRows) {}

    TransferOrder(NesSession session,byte[] rom,int city,int gold,int rice,int treasures,int[] rows) : base(session,rom)
    {
        try
        {
            var start=session.Memory(0);
            if (city is <0 or >=30) throw new ArgumentOutOfRangeException(nameof(city));
            Destination=City.ReadOpening(rom,start)[city];
            if (!CanTarget(rom,before,Destination,rows.Length>0,session.AllowsDistantDispatch))
                throw new InvalidOperationException(rows.Length==0?"运输只能选择其他本军城池。":"请选择其他本军城池或相邻空城。");
            Gold=gold;
            Rice=rice;
            Treasures=treasures;
            stationed=Ids(start,before);
            receiving=Ids(start,Destination);
            if (rows.Distinct().Count()!=rows.Length || rows.Any(i=>i<0 || i>=stationed.Length))
                throw new InvalidOperationException("请核对调动武将。");
            moving=rows.Order().Select(i=>stationed[i]).ToArray();
            if (moving.Length==0)
            {
                if (CargoLimit.Between(before,Destination).Excess(gold,rice,treasures) is {} excess)
                    throw new InvalidOperationException(excess+"，请调整数量或更换目标城。");
                if (gold<0 || rice<0 || treasures<0 || gold+rice+treasures==0)
                    throw new InvalidOperationException("请选择有效的运输数量。");
                flow.Advance(30,Pad.Right);
                flow.Advance(30,Pad.Right);
                Enter(120,0xb815,"运输菜单");
                flow.Advance(120,Pad.A);
                Navigate(Destination,m=>(m[0],m[1],m[2],m[3],m[4])==(0,0x5e,0xb7,0x1e,0xb8));
                flow.Advance(120,Pad.A);
                CheckCity();
                Amount(gold,0);
                Amount(rice,2);
                Amount(treasures,4);
            }
            else
            {
                if (moving.Length+receiving.Length>10)
                    throw new InvalidOperationException($"目标城还能容纳 {10-receiving.Length} 名武将。");
                Enter(120,0xa355,"城内菜单");
                flow.Advance(30,Pad.Right);
                flow.Advance(120,Pad.A);
                Navigate(Destination,m=>(m[0],m[1],m[2],m[3],m[4])==(0,0x9a,0xa2,0xec,0xa6));
                Enter(120,0xd758,"调动武将列表");
                CheckCity();
                SelectOfficers(stationed,rows);
                AwaitingAbandonment=VacatesSource;
                Enter(120,AwaitingAbandonment?0xa81b:0xd641,"调动确认");
            }
            var m=session.Memory();
            Require(AwaitingAbandonment
                ? (m[0x400],m[0x401],m[18])==(2,9,0) && m.AsSpan(0x481,moving.Length).SequenceEqual(moving)
                : (m[16],m[17],m[18])==(0x41,0xd6,0),"调度确认");
            var ram=session.Memory(0);
            Require(ram[0xf05]==orders && ram.AsSpan(0,960).SequenceEqual(start.AsSpan(0,960)),"调度前状态");
        }
        catch { Dispose(); throw; }
    }

    static byte[] Ids(byte[] ram,City c) => DomesticOrder.Officers(ram,c.Id).Select(o=>o.Id).ToArray();

    // 1B:A7BA asks about vacating the city before D5BD can take the final order.
    public void AcceptAbandonment()
    {
        CheckPending();
        if(!AwaitingAbandonment) throw new InvalidOperationException("当前没有待决定的撤空指令。");
        try
        {
            var start=session.Memory(0);
            Enter(120,0xd641,"撤空后的调动确认");
            var m=session.Memory();
            var ram=session.Memory(0);
            Require((m[0x400],m[0x401],m[18])==(2,10,0) && ram[0xf05]==orders &&
                m.AsSpan(0x481,moving.Length).SequenceEqual(moving) &&
                ram.AsSpan(0,960).SequenceEqual(start.AsSpan(0,960)),"撤空前状态");
            AwaitingAbandonment=false;
        }
        catch { Dispose(); throw; }
    }

    void CheckCity()
    {
        var m=session.Memory();
        if (m[0x470]!=before.Id || m[0x471]!=Destination.Id)
            throw new InvalidOperationException("此路线当前不可用，请改选目的地。");
    }

    public TransferReceipt Confirm()
    {
        CheckPending();
        if(AwaitingAbandonment) throw new InvalidOperationException("请先决定是否放弃原城。");
        try
        {
            flow.Advance(810,Pad.A);
            var m=session.Memory();
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6,"调度结果");
            var ram=session.Memory(0);
            var cities=City.ReadOpening(rom,ram);
            var src=cities[before.Id];
            var dst=cities[Destination.Id];
            Require(src.Owner==(VacatesSource?-1:before.Owner) && dst.Owner==before.Owner &&
                ram[0xf05]==orders-1,"调度归属与命令书");
            Require(src.Gold==before.Gold-Gold && src.Rice==before.Rice-Rice &&
                dst.Gold==Destination.Gold+Gold && dst.Rice==Destination.Rice+Rice,"两城金米");
            Require(src.Treasures==before.Treasures-Treasures &&
                dst.Treasures==Destination.Treasures+Treasures,"两城宝物");
            var expected=receiving.Concat(moving).ToArray();
            int ruler=Array.IndexOf(expected,Opening.RulerId(ram,before.Owner));
            if(moving.Length>0 && ruler>=0)
            {
                (expected[0],expected[ruler])=(expected[ruler],expected[0]);
                Require(ram[0xf08+8*ram[dst.Id*32]]==dst.Id,"君主驻地");
            }
            Require(Ids(ram,src).SequenceEqual(stationed.Except(moving)) && Ids(ram,dst).SequenceEqual(expected) &&
                src.Reserve==before.Reserve && dst.Reserve==Destination.Reserve &&
                src.TotalTroops+dst.TotalTroops==before.TotalTroops+Destination.TotalTroops,"两城驻将与兵力");
            flow.Advance(120,Pad.A);
            if(VacatesSource || Destination.Owner<0) session.Context=session.Context with { City=dst.Id };
            Finish();
            return new TransferReceipt(src,dst,orders-1);
        }
        finally { Dispose(); }
    }
}
