namespace BawangHD;

public enum TroopOrder { Advance, FallBack, Hold, Surround, Tactics }
public enum Corps { Officer, Cavalry, Archers, Infantry }

// Slot IDs remain in native order. Squad coordinates already reflect the player's side.
public readonly record struct Strike(int Attacker,int Target,bool Arrow)
{
    internal static Strike? Read(ReadOnlySpan<byte> m)
    {
        // A61D/A654 use 054A, but A702 immediately reuses that byte for the
        // arrow's X position. C440 keeps the actual ranged target in 054D.
        if(m[0x540]!=2 || m[0x541] is not (3 or 4 or 6 or 7 or 8 or 9)) return null;
        bool arrow=m[0x541]>=6;
        int actor=m[0x545],target=m[arrow?0x54d:0x54a];
        if(actor>=22 || target>=22 || actor/11==target/11 || m[0x5c2+target]==255 ||
            m[0x5c2+actor]==255 || arrow && (m[0x5c2+actor]&15)!=2) return null;
        if(!arrow && actor%11==0 && target%11==0) return null; // duel handoff
        return new(actor,target,arrow);
    }
}

public sealed record Squad(bool Friendly,Corps Corps,int X,int Y,int Strength)
{
    public int Slot { get; init; }
}

/// <summary>Orders, positions and surviving strength at a stable close combat prompt.</summary>
public sealed record Skirmish(int Row,IReadOnlyList<TroopOrder> Orders,IReadOnlyList<Squad> Squads,
    int FriendlyHealth,int EnemyHealth)
{
    public bool MidFight { get; private init; }
    public Strike? Attack { get; private init; }
    public bool EffectActive { get; private init; }
    public int Points { get; private init; }
    public int Art { get; private init; }=-1;
    public bool DuelAccepted { get; private init; }
    public bool Bound { get; private init; }
    public bool OpposingArt { get; private init; }
    public int OrderCount(int row)=>row==0 && MidFight?5:4;
    public static int Cost(int id)=>id switch {0=>3,1=>5,2=>7,3=>8,4=>10,5=>12,_=>throw new ArgumentOutOfRangeException(nameof(id))};
    public static int LastArt(int points)=>points switch {<5=>0,<7=>1,<8=>2,<10=>3,<12=>4,_=>5};

    // B25B reuses 0548 for projectile travel. A miss at the edge goes straight
    // to B440 without scanning all eleven target slots. The menu coordinates remain.
    internal static int ResultArt(ReadOnlySpan<byte> m,bool responding)
    {
        if(m[0x549]>=2 || m[0x540]!=8 || m[0x300]!=255 || m[0x304]!=255) return -1;
        int slot=m[0x548];
        if(m[0x541]==4 && slot==1) return 1;
        if(m[0x541]!=3) return -1;
        if(slot==11 || m[0x549]==(responding?1:0) && (m[0x54a],m[0x424],m[0x425])==(5,1,2)) return 5;
        return slot<=5?slot:-1;
    }

    // 0E:AB1F checks the acting side's four effect nibbles before entering 08.
    internal static bool Effect(ReadOnlySpan<byte> m,int side)=>
        ((m[0x574]|m[0x575]|m[0x576]|m[0x577]) & (side==0?15:240))!=0;

    internal static bool Menu(ReadOnlySpan<byte> m,bool responding)=>
        (m[0x540],m[0x541],m[16],m[17])==(8,2,0,0xaf) && m[0x549]==(responding?1:0) &&
        m[0x54a]==LastArt(m[0x572+m[0x549]]) && m[18]<=m[0x54a] &&
        m[0x424]==m[18]%2 && m[0x425]==m[18]/2;

    public bool OfficerAlone=>Squads.Any(u=>u.Friendly && u.Corps==Corps.Officer && u.Strength>0) &&
        !Squads.Any(u=>u.Friendly && u.Corps!=Corps.Officer && u.Strength>0);

    // D067 only checks CPU-controlled officers. D2AB deliberately repeats
    // the responder's ID in 0514 and 0516. Both branches put 03 in 0515.
    internal static bool Surrender(ReadOnlySpan<byte> m,bool responding)
    {
        int side=responding?0:1;
        int officer=m[0x560+side];
        return (m[0x540],m[0x541],m[0x515],m[0x517])==(4,1,3,0) &&
            m[0x562+side]==3 && officer<237 && m[0x42c]==officer &&
            m[0x514]==officer && m[0x516]==m[0x561] &&
            m[0x5ac+11*side] is >0 and <=100;
    }

    // 0E:A3D7 calls B870 before testing either confirmation button.
    internal static bool DrawingDefeat(ReadOnlySpan<byte> m)=>
        (m[0x500],m[0x501],m[0x540],m[0x541])==(3,3,4,1) &&
        (m[0x304]!=255 || m[0x300]!=255);

    // A40A, A48B and A4B8 call B870 before the withdrawal/injury prompts.
    internal static bool DrawingWithdrawal(ReadOnlySpan<byte> m)=>
        (m[0x500],m[0x501],m[0x540])==(3,3,4) && m[0x541] is 3 or 4 or 5 &&
        (!BattleController.PromptReady(m) || m[0]!=0 || m[1]!=0);

    // 0E:A49C selects the withdrawing officer by 0545. The death code 02
    // is only written after the player closes the 04/05 notice.
    internal static bool FatalWithdrawal(ReadOnlySpan<byte> m)
    {
        int side=m[0x545];
        return side<2 && (m[0x540],m[0x541])==(4,5) &&
            m[0x580+11*side]==254 && m[0x5ac+11*side]==0 &&
            m[0x515+2*side]==1 && m[0x514+2*side]==m[0x560+side] && m[0x42c]==m[0x560+side];
    }

    // 0F:D743 names the challenger. D77F waits for both text queues and reads the two-choice menu.
    internal static bool IsDuelOffer(ReadOnlySpan<byte> m)=>
        (m[0x540],m[0x541],m[0x300],m[0x304])==(10,5,255,255) &&
        (m[16],m[17])==(0xf2,0xd7) && m[18]<2 && m[0x57c]<2 &&
        m[0x42c]<237 && m[0x42c]==m[0x560+m[0x57c]] && m[0x5ac]<=100 && m[0x5b7]<=100;

    internal static Skirmish Read(ReadOnlySpan<byte> m,BattlePhase phase,bool responding)
    {
        int row=phase switch { BattlePhase.Orders=>m[0x548],BattlePhase.DuelOffer=>m[18],_=>-1 };
        int offset=responding ? 0x554 : 0x550;
        var orders=new TroopOrder[4];
        bool mid=m[0x54b]==1;
        if(row>3 || m[responding ? 0x56d : 0x56c]>3)
            throw new InvalidDataException("无法核对阵形或军令。");
        for(int i=0;i<orders.Length;i++)
        {
            var order=(TroopOrder)m[offset+i];
            if(!Enum.IsDefined(order) || order==TroopOrder.Tactics && (i!=0 || !mid))
                throw new InvalidDataException("无法核对阵形或军令。");
            orders[i]=order;
        }
        var squads=new List<Squad>(22);
        // CEE7 / D041 record the return phase before B548 clears the squads.
        // Counts at 0566/7 and positions can still belong to a previous fight.
        if (phase==BattlePhase.Orders && (m[0x54b],m[0x54c])==(responding ? (7,4) : (6,3)))
            return new(row,Array.AsReadOnly(orders),squads.AsReadOnly(),-1,-1);
        for(int i=0;i<22;i++)
        {
            int x=m[0x580+i],y=m[0x596+i],hp=m[0x5ac+i],kind=m[0x5c2+i];
            if (x>=254 && y==x && kind==255) continue;
            if (x>=16 || y>=10 || hp>100 || kind==255)
                throw new InvalidDataException("无法核对交战队列。");
            var corps=(kind&15) switch
            {
                // A1E9 indexes the four orders directly. Only kind 2 performs
                // the ranged scan at A532. Infantry is kind 3.
                0=>Corps.Officer, 1=>Corps.Cavalry, 2=>Corps.Archers, 3=>Corps.Infantry,
                _=>throw new InvalidDataException("尚未识别此兵种。")
            };
            squads.Add(new((i<11)!=responding,corps,responding ? 15-x : x,y,hp){Slot=i});
        }
        static int Health(byte value)=>value==255 ? 0 : value;
        int side=responding?1:0;
        return new(row,Array.AsReadOnly(orders),squads.AsReadOnly(),
            Health(m[responding ? 0x5b7 : 0x5ac]),Health(m[responding ? 0x5ac : 0x5b7]))
        {
            Attack=Strike.Read(m),MidFight=mid,EffectActive=Effect(m,side),Points=m[0x572+side],
            Art=phase==BattlePhase.ClashTactics?m[18]:phase==BattlePhase.ClashResult?ResultArt(m,responding):-1,
            DuelAccepted=phase==BattlePhase.ClashResult && m[0x541]==4,
            Bound=phase==BattlePhase.ClashResult && (m[0x574] & (m[0x549]==0?15:240))!=0,
            OpposingArt=phase==BattlePhase.ClashResult && m[0x549]!=side
        };
    }
}
