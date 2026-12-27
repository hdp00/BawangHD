namespace BawangHD;

// 09:CF60 records the slot and attributes of 6D before the per-day effect.
// 0C:BD41 only announces a promotion for a visible officer after the scan.
public sealed record DayPromotion(BattleUnit Unit,OfficerGrowth Growth,int Level,bool ExtraPage)
{
    // 09:D4AA and D509. Levels displayed in the roster are one-based.
    public string Tactics=>Level switch
    {
        4=>TacticState.Name(10)+"、"+TacticState.Name(11),
        5=>TacticState.Name(12)+"、"+TacticState.Name(13),
        6=>TacticState.Name(14),
        7=>TacticState.Name(15),
        _=>""
    };

    internal static DayPromotion Read(byte[] m,byte[] ram,ReadOnlySpan<byte> rom,bool defending,BattleArmy army)
    {
        const byte id=0x6d;
        int slot=m[0x52f],at=0x3c0+12*id;
        var unit=army.Units.SingleOrDefault(u=>u.Slot==slot);
        if(unit is not {Officer:id,Placed:true} || slot>=20 || ram[0xfa1+slot]!=255 ||
            (m[0x504],m[0x509],m[0x50f])!=(128,20,defending?3:0) || m[0x506] is <2 or >30 ||
            m[0x42c]!=id || m[0x52e]==0 || (ram[at+11]&3)==3 || rom.Length!=Cartridge.Size)
            throw new InvalidDataException("无法核对换日时的武将。");
        var growth=OfficerGrowth.ReadPrompt(m,ram,rom);
        int level=(ram[at+11]>>4)+1;
        if(level!=(m[0x52c]>>4)+2 || level>8)
            throw new InvalidDataException("无法核对换日时的等级。");
        return new(unit,growth,level,m[0x42d]==0);
    }
}

public sealed partial class BattleController
{
    public Battlefield AcknowledgeDayPromotion()=>Transition(BattlePhase.DayPromotion,Pad.A,240,
        (old,next)=>next.Phase!=BattlePhase.DayPromotion && DefenseAction(old,next),()=>
        {
            // BD84 changes 042D to FF before showing the second informational page.
            // Both messages are presented together, so one explicit confirmation closes them.
            var first=Current.Promotion!;
            if(!first.ExtraPage) return;
            flow.Advance(180,Pad.A);
            if(Current.Promotion!=(first with {ExtraPage=false}))
                throw new InvalidOperationException("无法核对升级后的计策提示。");
        });
}
