using System.Buffers.Binary;

namespace BawangHD;

/// <summary>08:BA86 writes the surviving troop count before the 04/05 notice.</summary>
public sealed record AmbushReport(BattleUnit Target,BattleUnit? Caster,int Loss)
{
    internal static AmbushReport Read(byte[] m,byte[] ram,BattleArmy moving,BattleArmy opposing)
    {
        // The moving side determines which of the two ambush records is consumed.
        int slot=m[0x509],source=m[m[0x504]==128 ? 0x4d8 : 0x4dc];
        int loss=BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x42c));
        var target=moving.Units.SingleOrDefault(u=>u.Slot==slot);
        // A58A/A5AA can omit the name. In that case 050A repeats the victim.
        bool identified=ram[0xfa1+slot]!=255;
        var caster=identified ? opposing.Units.SingleOrDefault(u=>u.Slot==source) : null;
        if((m[0x500],m[0x501],m[0x300],m[0x304])!=(4,5,255,255) ||
            (ram[0xf8b],ram[0xf8c],ram[0xf8f])!=(255,slot,0) || slot>=20 || source>=20 ||
            target is not {Placed:true} || loss+target.Troops>1023 || m[0x42e]!=0 ||
            (identified ? caster==null || source!=m[0x50a] : m[0x50a]!=slot || m[0x52e]!=0))
            throw new InvalidDataException("无法核对伏兵战报。");
        return new(target,caster,loss);
    }

    internal bool MatchesMove(Battlefield old,Battlefield next)
    {
        if(old.ActiveSlot!=Target.Slot || old.Mobility!=next.Mobility ||
            old.Friendly.Gold!=next.Friendly.Gold || old.Friendly.Rice!=next.Friendly.Rice ||
            old.Enemy.Gold!=next.Enemy.Gold || old.Enemy.Rice!=next.Enemy.Rice ||
            !old.Enemy.Units.SequenceEqual(next.Enemy.Units)) return false;
        var before=Target with {Troops=Target.Troops+Loss};
        return old.Friendly.Units.Contains(before) && old.Friendly.Units.Select(u=>
            u.Slot==Target.Slot ? Target : u).SequenceEqual(next.Friendly.Units);
    }
}
