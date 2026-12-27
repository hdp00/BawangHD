namespace BawangHD;

// 0D:C782 indexes the disposition table using the low three bits of 0515/0517.
public enum DuelExit { Fallen=2, Reserve=3, ChangeSides=4 }

public sealed record DuelResult(bool FriendlyLost,DuelExit Exit)
{
    internal BattleUnit Loser(Battlefield field)=>FriendlyLost ?
        field.Friendly.Units.Single(u=>u.Slot==field.ActiveSlot) :
        field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);

    internal bool Confirm(Battlefield field,byte[] m,byte[] ram)
    {
        var loser=Loser(field);
        bool lostAttack=FriendlyLost!=field.Defending;
        return MatchesSlot(Exit,loser.Slot,loser.Officer,lostAttack,m,ram);
    }

    internal static bool MatchesSlot(DuelExit exit,int index,byte id,bool lostAttack,byte[] m,byte[] ram)
    {
        var slot=m[0x664+index];
        return exit switch
        {
            DuelExit.ChangeSides=>slot==id && m[0x628+index]!=255 && m[0x628+index]>>7==(lostAttack?0:1),
            DuelExit.Fallen=>slot==255,
            DuelExit.Reserve=>slot==255 && ram.AsSpan(lostAttack?0xf47:0xf5b,20).Contains(id),
            _=>false
        };
    }
}

public sealed record DuelPrize(byte Recipient,byte Defeated,Equipment Item)
{
    // 18:C35D..C44C. The cartridge has already rolled and equipped the item.
    internal static DuelPrize? Read(byte[] m,byte[] ram)
    {
        if((m[0x500],m[0x501],m[0x540],m[0x541],m[0x4a8],m[0x4a9])!=(3,3,5,2,14,3))
            return null;
        int offset=m[0x4bd];
        if((m[0],m[1])!=(0x61,0xd1) || offset is not (0 or 2) || m[0x515+offset]!=2 ||
            m[0x514]!=m[0x4ad] || m[0x516]!=m[0x4ae]) throw InvalidPrize();
        byte loser=m[0x514+offset],winner=m[0x514+(offset^2)];
        if(winner>=237 || loser>=237 || winner==loser || winner!=m[0x42c]) throw InvalidPrize();
        int address=0x3c0+12*winner;
        int expected=loser switch
        {
            131=>6,
            173=>ram[address+11]<0x20 ? 7 : -1,
            182=>5,
            222=>31,
            _ when (ram[0xfe1]&1)!=0 && Enumerable.Range(0,7).Any(i=>ram[0xf07+8*i]==loser)=>14,
            _=>-1
        };
        var packed=ram[address+10];
        var item=expected==31 ? Equipment.Protection(packed) : Equipment.Weapon(packed);
        if(item.Id!=expected) throw InvalidPrize();
        return new(winner,loser,item);
    }

    static InvalidDataException InvalidPrize()=>new("无法核对单挑所得装备。");
}

public sealed partial class BattleController
{
    DuelPrize? AcknowledgePrize(Battlefield field)
    {
        if(field.Duel?.Result is not {Exit:DuelExit.Fallen} result) return null;
        var prize=DuelPrize.Read(session.Memory(),session.Memory(0));
        if(prize!=null)
        {
            if(prize.Defeated!=result.Loser(field).Officer)
                throw new InvalidDataException("单挑战利品与落败武将不符。");
            flow.Advance(240,Pad.A);
        }
        return prize;
    }
}
