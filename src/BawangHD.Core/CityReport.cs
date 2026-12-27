namespace BawangHD;

/// <summary>Native reports pause after the cartridge has already applied the result.</summary>
public sealed record CityReport(int CityId,int Kind,byte? Governor,int EventId=15)
{
    public sealed record Discord(byte Officer,byte Instigator,byte Loyalty);
    public Discord? Intrigue { get; private init; }
    public ForeignMission? Mission { get; internal init; }
    public int ProtectionSpent { get; private init; }
    public Officer? Personnel { get; private init; }
    internal bool Foreign=>Intrigue!=null || Mission!=null;

    // 0A:BCCE–BD39 changes loyalty before posting F9. 1A:C97D/CC58 supply
    // the two text pages with different names. Neither page offers a choice.
    static CityReport? ReadDiscord(byte[] m,byte[] ram,int player,int phase)
    {
        byte city=m[0x38],officer=m[0x37],enemy=m[0x39],lord=m[0x3a];
        int active=Opening.RulerIndex(ram[0xf03]);
        if (!ValidDate(ram) || player<0 || active<0 || active==player ||
            m[0x400]!=9 || m[0x401]!=15 || m[0x402]!=phase || ram[0xf8b]!=0xf9 ||
            m[0x300]!=255 || m[0x304]!=255 || m[0x40c]!=0 ||
            city>=30 || officer>=237 || lord>=237 || enemy>=237 ||
            m[0x42c]!=(phase==0?lord:officer) || m[0x42d]!=enemy ||
            ram[city*32]!=m[0x3b] || Opening.RulerIndex(m[0x3b])!=player ||
            ram[0xf44]==3 || ram[0xf44]!=ram[0xf0a+8*m[0x3b]] ||
            Opening.RulerId(ram,player)!=lord || Opening.RulerId(ram,active)!=enemy ||
            !ram.AsSpan(city*32+17,10).Contains(officer)) return null;
        return new(city,0,null,0xf9) { Intrigue=new(officer,enemy,ram[0x3c3+12*officer]) };
    }

    internal static bool ValidDate(byte[] ram)=>Calendar.ValidHeader(ram);

    // 19:AF42, BDBB and 1A:C091 commit the roster change before waiting for input.
    static CityReport? ReadPersonnel(byte[] m,byte[] ram,int player)
    {
        int faction=ram[0xf03],kind=m[0x401],step=m[0x402];
        byte id=m[0x42c];
        if(faction>=7 || Opening.RulerIndex((byte)faction)!=player ||
            id>=237 || ram[0xf0a+8*faction]!=0) return null;
        int lord=ram[0xf07+8*faction],state=ram[0x3cb+12*id]&3;
        if(lord>=237 || id==lord) return null;
        int city=kind switch
        {
            10 when step is 2 or 3 && m[0x42d]==lord && state==2=>ram[0xf08+8*faction],
            11 when step==2 && m[0x40b]==lord && m[0x40a]==id && state==3=>m[0x408],
            12 when step==7 && m[0x40a]==faction && m[0x40d]==lord && state==0 &&
                ram[0x3c5+12*id]==m[0x40e]=>m[0x40e],
            _=>-1
        };
        if(city is <0 or >=30) return null;
        int owner=ram[city*32];
        var roster=ram.AsSpan(city*32+17,10);
        if(kind==10 ? owner!=faction || !roster.Contains(id) :
            roster.Contains(id) || owner!=(roster[0]==255?7:faction)) return null;
        return new(city,step,null,kind){Personnel=DomesticOrder.ReadOfficer(ram,id)};
    }

    internal static CityReport? TryRead(byte[] m,byte[] ram,int player)
    {
        if (m[0x400]==9) return ReadDiscord(m,ram,player,0) ?? ForeignMission.Decode(m,ram,player);
        // 19:AB15 dispatches phases 2 and 3. AC68 and ACAB test the A button only
        // after text has finished. The blinking arrow alone is not a scene identifier.
        if (m[0x400]!=10 ||
            m[0x300]!=255 || m[0x304]!=255 || !ValidDate(ram)) return null;
        if(m[0x401] is 10 or 11 or 12) return ReadPersonnel(m,ram,player);
        if(m[0x402] is not (2 or 3)) return null;
        int city=m[0x472],kind=m[0x470];
        if (city>=30 || player<0 || Opening.RulerIndex(ram[city*32])!=player ||
            ram[0xf44]!=ram[0xf0a+8*ram[city*32]] || ram[0xf44]==3) return null;
        byte governor=m[0x471];
        bool match=governor<237 && governor==ram[city*32+17];
        if (m[0x401] is 8 or 9)
        {
            // 19:A85F / AADE. A fully protected city (10) has a follow-up text page (0).
            int row=m[0x403];
            // A8C0 and A8D0 each end in FF. The event loop skips that last slot.
            if (m[0x402]!=3 || row>=15 || m[0x42d+row]!=city || m[0x42c]!=city || !match ||
                kind is not (0 or 2 or 4 or 6 or 8 or 10)) return null;
            // A888 / AB07 reuse zero on the second page. Only full protection
            // spends 10..15 from 99. A rank-zero city has no defense to spend.
            int defense=ram[city*32+10];
            bool protectedPage=kind is 0 or 10 && defense is >=84 and <=89;
            if(kind==10 && !protectedPage || kind==0 && defense!=0 && !protectedPage) return null;
            return new(city,kind,governor,m[0x401]) { ProtectionSpent=protectedPage?99-defense:0 };
        }
        if (m[0x401]!=15 || m[0x403]!=city || m[0x44c]!=city || kind is <1 or >3 ||
            ram[city*32+27]!=6) return null;
        if (m[0x402]==2)
            return m[0x4a0]==0 && m[0x140]==0 && m[0x471]==255 ? new(city,kind,null) : null;
        return match ? new(city,kind,governor) : null;
    }

    public static CityReport Read(NesSession session)
    {
        if (session.Context.Scene!=PlayScene.CityReport) throw new InvalidDataException("当前没有城池急报。");
        return TryRead(session.Memory(),session.Memory(0),session.Context.Ruler)
            ?? throw new InvalidDataException("无法核对城池急报。");
    }

    // Only these three notifications have a second read-only page for the same event.
    internal bool HasDetails=>EventId switch
    {
        10=>Kind==2 && Personnel!=null,
        15=>Governor==null,
        8 or 9=>Kind==10,
        _=>false
    };

    internal bool AllowsNext(CityReport? next)
    {
        if(!HasDetails) return next!=this;
        return EventId switch
        {
            10=>next==this with {Kind=3},
            15=>next?.Governor!=null && next with {Governor=null}==this,
            _=>next==this with {Kind=0}
        };
    }

    // Keep single-page stepping for native comparisons and old intermediate saves.
    public static void Continue(NesSession session,bool? accept=null)=>Advance(session,accept,false);
    public static void Acknowledge(NesSession session,bool? accept=null)=>Advance(session,accept,true);

    static void Advance(NesSession session,bool? accept,bool includeDetails)
    {
        var report=Read(session);
        if ((report.Mission?.Offer==true)!=accept.HasValue)
            throw new InvalidOperationException("请明确答复盟约。");
        var date=Calendar.Read(session.Memory(0));
        var backup=SaveSlot.Pack(session);
        var origin=includeDetails ? new TurnOrigin(session,backup) : null;
        try
        {
            var flow=new Opening(session);
            var next=AdvancePage(report,accept);
            if(includeDetails && report.HasDetails) AdvancePage(next!,null);

            CityReport? AdvancePage(CityReport page,bool? reply)
            {
                flow.Advance(120,Pad.A);
                page.Mission?.Respond(session,flow,reply);
                if (page.Intrigue!=null)
                {
                    for(int i=0;i<5 && session.Memory()[0x304]!=255;i++) flow.Advance(60);
                    if (ReadDiscord(session.Memory(),session.Memory(0),session.Context.Ruler,1)!=page)
                        throw new InvalidOperationException("无法核对离间结果，已恢复至报告页。");
                    flow.Advance(120,Pad.A);
                }
                if(origin!=null && !page.HasDetails)
                {
                    origin.Continue(session);
                    return null;
                }
                CityOrder.WaitForTurn(session,flow,true,3);
                var now=Calendar.Read(session.Memory(0));
                var following=session.Context.Scene==PlayScene.CityReport ? Read(session) : null;
                int elapsed=(now.Year-date.Year)*12+now.Month-date.Month;
                if (elapsed<0 || elapsed>(page.Foreign?1:0) ||
                    (session.Context.Scene==PlayScene.Map && !now.CanIssue(session.Context.Ruler)) ||
                    !page.AllowsNext(following))
                    throw new InvalidOperationException("未能核对后续回合，已恢复至报告页。");
                return following;
            }
        }
        catch
        {
            SaveSlot.Load(session,backup);
            throw;
        }
    }
}
