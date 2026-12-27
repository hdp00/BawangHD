namespace BawangHD;

/// <summary>The native campaign report, before A leaves for the ending sequence.</summary>
public sealed record Unification(int Year,int Month,int Years,int Setting,byte Ruler,byte Adviser,int Score)
{
    // 1A:C60D compares the low byte even though the printed score occupies three bytes.
    public int Ending => (Score & 255) switch { >=70=>1, >=40=>2, _=>3 };

    public static Unification Decode(byte[] work,byte[] ram,int player)
    {
        int Number(int address)=>work[address] | work[address+1]<<8 | work[address+2]<<16;
        if(work.Length!=2048 || ram.Length!=8192 || (uint)player>=7 || !Calendar.ValidHeader(ram) ||
            !ReportReady(work) ||
            Opening.RulerIndex(ram[0xf03])!=player || work[0x42c]>=237 || work[0x42d]>=237 ||
            Opening.RulerId(ram,player)!=work[0x42c] ||
            Number(0x42f)!=100+ram[0xf00] || Number(0x432)!=1+ram[0xf01] ||
            Number(0x44c)!=ram[0xf00]-89 || Number(0x44f)!=1+ram[0xf02])
            throw new InvalidDataException("无法核对统一战报。");
        // 1C:DDBF checks ownership. 1A:C626 chooses the last officer tied for highest intellect.
        int best=-1,adviser=-1;
        for(int city=0;city<30;city++)
        {
            int at=city*32;
            if((ram[at]&7)!=ram[0xf03]) throw new InvalidDataException("尚未统一三十城。");
            for(int i=17;i<27;i++)
            {
                byte id=ram[at+i];
                if(id==255) continue;
                if(id>=237) throw new InvalidDataException("无法核对统一时的驻将。");
                int intellect=ram[0x3c2+id*12];
                if(intellect<best) continue;
                best=intellect;
                adviser=id;
            }
        }
        if(adviser!=work[0x42d]) throw new InvalidDataException("无法核对统一时的智将。");
        return new(Number(0x42f),Number(0x432),Number(0x44c),Number(0x44f),
            work[0x42c],work[0x42d],Number(0x435));
    }

    public static Unification Read(NesSession session)
    {
        if(session.Context.Scene!=PlayScene.Unified || !session.Context.Valid)
            throw new InvalidDataException("当前没有统一战报。");
        return Decode(session.Memory(),session.Memory(0),session.Context.Ruler);
    }

    internal static bool ReportReady(byte[] work) =>
        (work[0x400],work[0x401],work[0x300],work[0x304])==(15,2,255,255);

    internal static PlayContext Enter(byte[] work,byte[] ram,PlayContext prior)
    {
        Decode(work,ram,prior.Ruler);
        return prior with {Scene=PlayScene.Unified};
    }

    internal static bool TryEnter(NesSession session,Opening flow)
    {
        if(session.Memory()[0x400]!=15) return false;
        foreach(var p in EntryFrames(session)) session.Step(p);
        return true;
    }

    internal static IEnumerable<Pad> EntryFrames(NesSession session)
    {
        var m=session.Memory();
        // Wait only for the native statistics and text. Never send A here.
        for(int i=0;i<60 && !ReportReady(m);i++)
        {
            for(int frame=0;frame<15;frame++) yield return Pad.None;
            m=session.Memory();
        }
        try { session.Context=Enter(m,session.Memory(0),session.Context); }
        catch(InvalidDataException e) { throw new InvalidOperationException(e.Message,e); }
    }
}
