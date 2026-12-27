namespace BawangHD;

public enum DuelStep { Opening, Choice, Submenu, Inspect, Impact, Dialogue, Defeat, Surrender }
public enum DuelAttack { None, Normal, Heavy, Desperate, Pursuit }
public readonly record struct DuelRider(byte Officer,Equipment Weapon,Equipment Armor)
{
    internal static DuelRider Read(byte officer,ReadOnlySpan<byte> ram)
    {
        // 17:B232 reads gear from offset 0A of the actual duellist's record.
        if(officer>=237) throw new InvalidDataException("无法核对单挑武将。");
        byte packed=ram[0x3ca+12*officer];
        var weapon=Equipment.Weapon(packed);
        if(weapon.Armor) throw new InvalidDataException("无法核对单挑武器。");
        return new(officer,weapon,Equipment.Protection(packed));
    }
}
public enum DuelNotice
{
    None, Retreat, Pursuit, PursuitHit, PursuitDefeat, Evaded, OfferSurrender,
    Provoke, Provoked, Unmoved, Persuade, Refused, Withdraw, Disengage, WonOver
}

/// <summary>The current rider's prompt. During a hit the in-duel counters lead the officer records.</summary>
public sealed record Duel(DuelStep Step,int Choice,int FriendlyHealth,int EnemyHealth,bool EnemyActing,
    int Damage,bool FriendlyHit)
{
    public bool RulerCannotSurrender { get; init; }
    public bool Provoked { get; init; }
    public DuelNotice Notice { get; init; }
    public DuelRider FriendlyRider { get; init; }
    public DuelRider EnemyRider { get; init; }
    public DuelAttack Attack { get; init; }
    public int FriendlyBefore { get; init; }=FriendlyHealth;
    public int EnemyBefore { get; init; }=EnemyHealth;
    public bool SelfHit=>Attack==DuelAttack.Desperate && Damage>0 && FriendlyHit!=EnemyActing;
    // 09/03 still has the responder in 04AA. 18:C1B0 restores the speaker before 07/03.
    public DuelResult? Result=>Step switch
    {
        DuelStep.Defeat when (FriendlyHealth==0)!=(EnemyHealth==0)=>new(FriendlyHealth==0,DuelExit.Fallen),
        DuelStep.Surrender=>new(!EnemyActing,DuelExit.Reserve),
        DuelStep.Dialogue when Notice==DuelNotice.WonOver=>new(EnemyActing,DuelExit.ChangeSides),
        DuelStep.Dialogue when Notice==DuelNotice.PursuitDefeat=>new(FriendlyHit,DuelExit.Fallen),
        _=>null
    };
    public bool Leaving=>Notice is DuelNotice.PursuitHit or DuelNotice.PursuitDefeat or
        DuelNotice.Evaded || Result?.Exit==DuelExit.ChangeSides ||
        Step==DuelStep.Opening && Reply && Notice is DuelNotice.Withdraw or DuelNotice.Disengage;
    public bool Reply { get; init; }

    // 0F:CDCF restores the two officers, then CDF0 resumes 0E:A030 at 00/01.
    // 01 and 02 resolve the ongoing melee. A new 05 must go through the dialogue checks.
    internal static bool ResumingMelee(ReadOnlySpan<byte> m)=>
        (m[0x500],m[0x501])==(3,3) && (m[0x540],m[0x541]) switch
        {
            (0,1) or (1 or 2,_)=>true,
            (5,2)=>m[0x4a8] is 14 or 15,
            _=>false
        };

    // C15F/C19C test both message queues before D13D draws the input prompt.
    internal static bool WaitingForDialogue(byte[] m)
    {
        if((m[0x500],m[0x501],m[0x540])!=(3,3,5)) return false;
        // 0F:CD59 waits for the scene change. Only CD6B clears the previous duel's phase.
        if(m[0x541]<2) return true;
        if(m[0x541]!=2) return false;
        return (m[0x4a8],m[0x4a9]) switch
        {
            (0,_) or (9,0 or 1)=>true,
            (9,2 or 3)=>m[0x304]!=255 || m[0x300]!=255 || (m[0],m[1])!=(0x61,0xd1),
            _=>false
        };
    }

    // 17:B5A2 maps the two subcommands to 7/8. Both use the opening dialogue renderer.
    internal static DuelNotice ReadNotice(byte[] m)=>(m[0x4a8],m[0x4a9]) switch
    {
        (4,1)=>DuelNotice.Retreat,
        (4,4)=>DuelNotice.Pursuit,
        (4,7)=>DuelNotice.PursuitHit,
        (4,8)=>DuelNotice.PursuitDefeat,
        (4,9)=>DuelNotice.Evaded,
        (6,1)=>DuelNotice.OfferSurrender,
        (7,3)=>DuelNotice.WonOver,
        (9,2) when m[0x4bd]==0x2d=>DuelNotice.Provoke,
        (9,2) when m[0x4bd] is >=0x2f and <=0x33=>DuelNotice.Persuade,
        (9,3) when m[0x4bd]==0x2d=>m[0x4be]==0x2e ? DuelNotice.Provoked : DuelNotice.Unmoved,
        (9,3) when m[0x4bd] is >=0x2f and <=0x33=>m[0x4bf] switch
        {
            2=>DuelNotice.Withdraw,3=>DuelNotice.Disengage,4=>DuelNotice.WonOver,_=>DuelNotice.Refused
        },
        _=>DuelNotice.None
    };

    internal static Duel Read(byte[] m,byte[] ram,bool responding)
    {
        // 0F:AD74 swaps the combatants for a human responder. Duel records
        // always put the single player first, unlike the preceding skirmish.
        int player=responding ? 1 : 0;
        int cpu=1-player;
        if (m[0x562+player]!=0 || m[0x562+cpu]!=3 ||
            m[0x4ab]!=0 || m[0x4ac]!=0x80 || m[0x4ad]!=m[0x560+player] || m[0x4ae]!=m[0x560+cpu] ||
            m[0x4aa]>1 || m[0x4b1]>100 || m[0x4b2]>100)
            throw new InvalidDataException("无法核对单挑双方。");
        var (step,index)=(m[0],m[1],m[0x4a8],m[0x4a9]) switch
        {
            (0x61,0xd1,9,2 or 3)=>(DuelStep.Opening,-1),
            (0x79,0xb4,1,2) when (m[16],m[17])==(0x6b,0xb4) && m[18]<7 && m[0x4aa]==0
                =>(DuelStep.Choice,(int)m[18]),
            (0xc3,0xb5,1,5) when (m[16],m[17])==(0xbf,0xb5) && m[18]<2
                =>(DuelStep.Submenu,(int)m[18]),
            (0,0x9d,5,2) or (0xd4,0x9b,5,2) when m[0x4be]<2
                =>(DuelStep.Inspect,(int)m[0x4be]),
            (0x61,0xd1,3,1)=>(DuelStep.Impact,-1),
            (0x61,0xd1,4,1 or 4 or 7 or 8 or 9) or (0x61,0xd1,6,1) or
                (0x61,0xd1,7,3)=>(DuelStep.Dialogue,-1),
            (0x61,0xd1,13,3) when m[0x4b1]==0 || m[0x4b2]==0=>(DuelStep.Defeat,-1),
            (0x61,0xd1,6,5)=>(DuelStep.Surrender,-1),
            _=>throw new InvalidDataException($"尚未识别单挑阶段 {m[0x4a8]:X2} {m[0x4a9]:X2}，已撤回操作。")
        };
        var friendly=DuelRider.Read(m[0x4ad],ram);
        var enemyRider=DuelRider.Read(m[0x4ae],ram);
        int friendlyBefore=m[0x4b1],enemyBefore=m[0x4b2];
        var notice=ReadNotice(m);
        // B909 checks the actual action. 04BF is also used for dialogue, so
        // never interpret it as an attack outside the impact prompt.
        var attack=step==DuelStep.Impact ? m[0x4bf] switch
        {
            0=>DuelAttack.Normal,2=>DuelAttack.Heavy,6=>DuelAttack.Desperate,_=>DuelAttack.None
        } : notice is DuelNotice.Pursuit or DuelNotice.PursuitHit or DuelNotice.PursuitDefeat or DuelNotice.Evaded ?
            DuelAttack.Pursuit : DuelAttack.None;
        int damage=0;
        bool friendlyHit=false;
        if (step==DuelStep.Impact)
        {
            friendlyBefore=ram[0x3c0+12*friendly.Officer];
            enemyBefore=ram[0x3c0+12*enemyRider.Officer];
            int own=friendlyBefore-m[0x4b1];
            int enemy=enemyBefore-m[0x4b2];
            friendlyHit=own>0;
            int loss=Math.Max(own,enemy);
            bool defeated=(friendlyHit ? m[0x4b1] : m[0x4b2])==0;
            // B940–B95C changes the actor's HP without updating 042C.
            // Even on lethal self-damage that register can contain a stale ID.
            if(attack==DuelAttack.Desperate && loss>0 && friendlyHit==(m[0x4aa]==0))
                damage=loss;
            else if (loss>0 && m[0x42d]==0 && (m[0x42c]==loss || defeated && m[0x42c]>=loss))
                damage=m[0x42c];
        }
        int friendlyHealth=m[0x4b1],enemyHealth=m[0x4b2];
        if(notice is DuelNotice.PursuitHit or DuelNotice.PursuitDefeat)
        {
            // BB89 already wrote the officer record. 04B1/2 still contain the earlier duel values.
            friendlyHit=m[0x4aa]==1;
            int health=ram[0x3c0+12*m[friendlyHit?0x4ad:0x4ae]];
            if(friendlyHit) friendlyHealth=health;
            else enemyHealth=health;
            damage=m[0x42f];
        }
        // 18:D262 tests the seven current rulers, including any successors.
        return new(step,index,friendlyHealth,enemyHealth,m[0x4aa]==1,damage,friendlyHit)
        {
            FriendlyRider=friendly,EnemyRider=enemyRider,Attack=attack,
            FriendlyBefore=friendlyBefore,EnemyBefore=enemyBefore,
            Notice=notice,Reply=step==DuelStep.Opening && m[0x4a9]==3,
            Provoked=(m[0x4b5]&127)!=0,
            RulerCannotSurrender=Enumerable.Range(0,7).Any(i=>ram[0xf07+8*i]==m[0x4ad])
        };
    }
}
