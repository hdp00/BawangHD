namespace BawangHD;

public enum Investment { Land, Industry, Population, DisasterDefense, Search }

// 1B:A40D and ABCE check the cap before the officer menu. No random draws in previews.
public readonly record struct InvestmentQuote(bool Full,int Minimum,int Maximum)
{
    public bool Available(int gold)=>!Full && gold>=Minimum;

    public static InvestmentQuote Read(ReadOnlySpan<byte> rom,City city,Investment project,int intellect)
    {
        bool full=project switch
        {
            Investment.Land=>city.Land>=999,
            Investment.Industry=>city.Industry>=999,
            Investment.Population=>city.Population>=999900,
            Investment.DisasterDefense=>city.DisasterDefense>=99,
            Investment.Search=>false,
            _=>throw new ArgumentOutOfRangeException(nameof(project))
        };
        if(full || project==Investment.Search) return new(full,0,0);
        int tier=intellect>=81?2:intellect>=51?1:0;
        if(project==Investment.DisasterDefense)
        {
            int start=10+tier*3;
            return new(false,start,start+3);
        }
        // 19:BA82 rejects draws above four. BADF holds the nine possible charges.
        int at=16+0x19*8192+0x1adf+2*tier;
        return new(false,rom[at],rom[at+4]);
    }
}

public sealed record Officer(byte Id,int Health,int Force,int Intellect,int Troops,int Virtue)
{
    static readonly string[] Names=ReadNames();

    static string[] ReadNames()
    {
        using var input=typeof(Officer).Assembly.GetManifestResourceStream("BawangHD.OfficerNames")
            ?? throw new InvalidDataException("缺少武将姓名表。");
        using var reader=new StreamReader(input);
        var names=new string[237];
        for(int i=0;i<names.Length;i++)
        {
            string? line=reader.ReadLine();
            if(line is not {Length:6 or 7} || !line.StartsWith($"{i:000} ",StringComparison.Ordinal))
                throw new InvalidDataException($"武将姓名表第 {i+1} 行错误。");
            names[i]=line[4..];
        }
        if(!reader.EndOfStream) throw new InvalidDataException("武将姓名表条数错误。");
        return names;
    }

    public static string NameOf(byte id)=>id<Names.Length ? Names[id] : $"武将 {id:000}";
}
public sealed record Receipt(City Before, City After, int Gold, int OrdersLeft);
public readonly record struct Calendar(int Year,int Month,int Active,int Orders)
{
    // 1B:A0B3 tests the sign bit before checking for zero.
    public bool CanIssue(int player)=>player>=0 && Active==player && Orders is >0 and <128;

    // 19:A058-A065 increments a byte after month 11. 6F02 stores the three-way
    // opening option. The last year reached by an old replay is not a limit.
    public static bool ValidHeader(ReadOnlySpan<byte> ram) =>
        ram.Length>0xf02 && ram[0xf00]>=89 && ram[0xf01]<12 && ram[0xf02]<3;

    public static Calendar Read(byte[] ram) => new(100+ram[0xf00],1+ram[0xf01],Opening.RulerIndex(ram[0xf03]),ram[0xf05]);
}

/// <summary>One city command. Stop at the ROM's confirmation prompt, then commit or roll back.</summary>
public sealed partial class DomesticOrder : CityOrder
{
    readonly int index;
    readonly Investment action;
    internal bool Matches(CommandDraft draft)=>draft.Investment==action && draft.Officer==index &&
        (draft.Page==DraftPage.Search)==(Report!=null) && (Report==null || draft.First==index/5*5);
    public int Cost { get; private set; }
    public static Officer[] Officers(byte[] ram, int city)
    {
        if (city is <0 or >=30 || ram.Length!=8192) throw new InvalidDataException();
        return ram.AsSpan(32*city+17,10).ToArray().Where(i=>i!=255).Select(i=>ReadOfficer(ram,i)).ToArray();
    }

    public static Officer ReadOfficer(byte[] ram,byte id)
    {
        int offset=0x3c0+id*12;
        return new Officer(id,ram[offset],ram[offset+1],ram[offset+2],ram[offset+8]|ram[offset+9]<<8,ram[offset+4]);
    }

    public DomesticOrder(NesSession session, byte[] rom, Investment action, int officer) : base(session,rom)
    {
        try
        {
            if (!Enum.IsDefined(action) || officer<0 || officer>=before.Officers)
                throw new InvalidOperationException("只能委任本城武将。");
            this.action=action;
            index=officer;
            Quote(Officers(session.Memory(0),before.Id)[officer]);
        }
        catch { Dispose(); throw; }
    }

    void Quote(Officer officer)
    {
        var range=InvestmentQuote.Read(rom,before,action,officer.Intellect);
        if(range.Full) throw new InvalidOperationException("本城该项已达上限。");
        if(!range.Available(before.Gold)) throw new InvalidOperationException($"至少需要 {range.Minimum} 金。");
        Enter(150,0xa355,"城内菜单");
        var m=session.Memory();
        Require(m[18]==0,"内政入口");
        bool direct=action is Investment.DisasterDefense or Investment.Search;
        if (direct)
        {
            flow.Advance(30,Pad.Down);
            if (action==Investment.DisasterDefense) flow.Advance(30,Pad.Right);
            Require(session.Memory()[18]==(action==Investment.Search?2:3),"城内项目");
        }
        else
        {
            Enter(90,0xa463,"内政菜单");
            for(int i=0;i<(int)action;i++) flow.Advance(60,Pad.Down);
            Require(session.Memory()[18]==(int)action,"内政项目");
        }
        Enter(direct?150:90,0xd758,"武将列表");
        for(int i=0;i<index;i++) flow.Advance(direct?30:50,Pad.Down);
        Require(session.Memory()[18]==index,"武将位置");
        flow.Advance(90,Pad.A);
        m=session.Memory();
        Require(m[0x481]==officer.Id,"执行武将");
        if (action!=Investment.Search)
        {
            Require(m[17]==0xd7,"费用提示");
            Cost=m[0x472];
            Require(Cost>=range.Minimum && Cost<=range.Maximum,"内政费用范围");
            if (Cost>before.Gold) throw new InvalidOperationException($"需 {Cost} 金，本城仅有 {before.Gold} 金。");
            Require(Cost>0,"所需金");
            flow.Advance(90,Pad.A);
            if (!direct && session.Memory()[17]!=0xd6) flow.Advance(90,Pad.A);
        }
        m=session.Memory();
        Require(m[16]==0x41 && m[17]==0xd6 && m[18]==0 && m[0x472]==Cost,"确认提示");
        if (direct) Require(m[0x470]==(action==Investment.Search?2:3),"城内指令");
        var ram=session.Memory(0);
        Require(ram[0xf05]==orders,"剩余命令书");
        var quoted=City.ReadOpening(rom,ram)[before.Id];
        Require(quoted.Owner==before.Owner && quoted.Gold==before.Gold,"本城归属和金额");
    }

    public Receipt Confirm()
    {
        CheckPending();
        if (action==Investment.Search) throw new InvalidOperationException("请先查看搜索结果。");
        try
        {
            flow.Advance(590,Pad.A);
            var ram=session.Memory(0);
            var after=City.ReadOpening(rom,ram)[before.Id];
            Require(after.Gold==before.Gold-Cost && ram[0xf05]==orders-1,"开支与命令书");
            Require(action switch {
                Investment.Land=>after.Land>=before.Land,
                Investment.Industry=>after.Industry>=before.Industry,
                Investment.Population=>after.Population>=before.Population,
                Investment.DisasterDefense=>after.DisasterDefense>=before.DisasterDefense,
                _=>false
            },"内政结果");
            var result=session.Memory();
            // The two screen layouts place the confirmation arrow on opposite sides.
            Require(result[16] is 0x7b or 0x7f && result[17]==0xb6,"结果页");
            flow.Advance(action==Investment.DisasterDefense?120:100,Pad.A);
            Finish();
            return new Receipt(before,after,Cost,ram[0xf05]);
        }
        finally { Dispose(); }
    }
}
