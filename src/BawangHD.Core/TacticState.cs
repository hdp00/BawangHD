using System.Buffers.Binary;

namespace BawangHD;

// 09:CDEA-CF91. Only the high counter has a damage pass, gated by officer 6D.
public readonly record struct TacticStatus(int Remaining,bool Qimen)
{
    public static TacticStatus Read(byte effect)=>effect>=16 ? new(effect>>4,true) : new(effect,false);

    internal static bool ProcessesQimen(ReadOnlySpan<byte> ram,IEnumerable<BattleUnit> participants)
    {
        const int record=0x3c0+12*0x6d;
        return participants.Any(u=>u.Officer==0x6d) && (ram[record+11]&3)!=3 && ram[record+1]!=0;
    }

    public (int Remaining,int Minimum,int Maximum) NextDay(ReadOnlySpan<byte> rom,int troops,bool processesQimen)
    {
        if(Remaining==0 || Qimen && !processesQimen) return (Remaining,0,0);
        if(!Qimen) return (Remaining-1,0,0);
        const int bank=16+9*8192-0xc000;
        int low=rom[bank+0xce71],high=low+rom[bank+0xce6c]-1;
        return (Remaining-1,Math.Min(troops,low),Math.Min(troops,high));
    }
}

// Player forecasts only. Inputs already passed AD80. The cartridge owns every draw.
public readonly record struct TacticForecast(int Distance,int Threshold)
{
    public static TacticForecast Read(ReadOnlySpan<byte> rom,ReadOnlySpan<byte> ram,
        int id,BattleUnit caster,BattleUnit target)
    {
        if((uint)id>=16 || !caster.Placed || !target.Placed) throw new ArgumentOutOfRangeException();
        if(id==11 && caster==target) return new(0,100);
        int distance=Math.Max(Math.Abs(caster.X-target.X),Math.Abs(BattleTerrain.Row(caster.Y)-BattleTerrain.Row(target.Y)));
        if(id==11 || distance is <1 or >5) throw new ArgumentException("目标不在施计范围内。");
        int from=0x3c0+caster.Officer*12,to=0x3c0+target.Officer*12;
        int power=ram[from+2];
        int advantage=Math.Max(0,power-ram[to+2]);
        int levels=Math.Max(0,(ram[from+11]>>4)-(ram[to+11]>>4));
        const int page=16+0x0c*8192-0xa000;
        if(id==8)
        {
            // B72B: loyalty gates the roll outright, independent of distance within range.
            int loyalty=ram[to+3];
            if(loyalty>=rom[page+0xb759]) return new(distance,0);
            int tier=loyalty<rom[page+0xb74f]?0:loyalty<rom[page+0xb754]?1:2;
            return new(distance,rom[page+0xb7ba+tier]+(power+ram[from+4])/10+2*levels);
        }
        // B839 tests the sign of the eight-bit sum before clipping it to [5,95].
        int value=(rom[page+0xb85a+distance]+advantage+2*levels+rom[page+0xb815])&255;
        int threshold=Math.Clamp(value>=128 ? 0 : value,5,95);
        return new(distance,threshold);
    }
}

public readonly record struct FireArrowForecast(int Distance,int Threshold,int Minimum,int Maximum)
{
    public static FireArrowForecast Read(ReadOnlySpan<byte> rom,ReadOnlySpan<byte> ram,
        BattleUnit caster,BattleUnit target,int rice,IReadOnlyList<BattleUnit>? enemies=null)
    {
        if(!TacticState.FireArrowInRange(caster,target,enemies)) throw new ArgumentException("火箭目标不在射程内。");
        var (distance,threshold)=TacticForecast.Read(rom,ram,5,caster,target);
        int power=ram[0x3c2+caster.Officer*12];
        int Loss(int fraction)=>Math.Min(rice,rice*fraction/100+power/5);
        return new(distance,threshold,Loss(10),Loss(14));
    }
}

/// <summary>The notification still contains the previous tactic. Only read the outcome page.</summary>
public sealed record EnemyTacticResult(int Id,bool Failed,int Effect)
{
    internal static EnemyTacticResult Read(byte[] m,int target)
    {
        if (m[0x509]!=m[0x50a] && m[0x501]!=15 || m[0x543]>15 || m[0x544] is not (0 or 255) ||
            (target>=20 && m[0x543]!=11))
            throw new InvalidDataException("尚未核实敌军的施计结果。");
        bool failed=m[0x544]==255;
        return new(m[0x543],failed,failed ? 0 : TacticState.ReadEffect(m,m[0x543],target));
    }
}

// 0C:B635 removes a victim before the result screen. B336 changes allegiance
// in the original slot. DD72 checks both conditions after the result is closed.
public sealed record TacticCommanderLoss(byte Officer,int Slot,DuelExit Exit)
{
    internal static TacticCommanderLoss? Read(byte[] m,byte[] ram,byte? fallen,bool result)
    {
        if(m[0x544]!=0 || m[0x504] is not (0 or 128)) return null;
        int slot=m[0x504]==128 ? 0 : 10;
        byte id=m[0x664+slot];
        if(id==255 && m[0x543] is 1 or 9 && fallen is byte victim && victim<237 &&
            m[0x628+slot]==255 && Regroup.FallenRecord(ram,victim) && ram[0x3c0+12*victim]==0 &&
            !m.AsSpan(0x664,20).Contains(victim))
            return new(victim,slot,DuelExit.Fallen);
        if(id<237 && m[0x543]==8 && (!result || id==m[0x42c]) &&
            DuelResult.MatchesSlot(DuelExit.ChangeSides,slot,id,slot==10,m,ram))
            return new(id,slot,DuelExit.ChangeSides);
        return null;
    }

    internal static TacticCommanderLoss? Report(byte[] m,byte[] ram)
    {
        if((m[0x514],m[0x52b])!=(m[0x504]==128 ? 0 : 1,255)) return null;
        return Read(m,ram,m[0x432],false);
    }
}

/// <summary>The field menu can have a different number of entries for each officer.</summary>
public sealed record TacticState(IReadOnlyList<int> Ids,int Selected,bool Failed,int Effect)
{
    public int Id=>Ids[Selected];

    // 0C:AC91 points to the upper and lower tile runs on CHR pages 16 and 17.
    static readonly string[] names=["火计","陷阱","虚兵","要击","乱水","火箭","伪击转杀","共杀",
        "笼络","落石","连环","十面埋伏","水攻","连弩","劫火","奇门遁甲"];
    public static string Name(int id)=>names[id];

    // 0C:B5D8 and 09:D6CD remove a fallen officer before the result is drawn.
    internal static byte? FallenOfficer(byte[] m,byte[] ram)
    {
        byte victim=m[0x432];
        if(m[0x543] is not (1 or 9) || m[0x544]!=0 || victim>=237 || m[0x42c]!=victim ||
            ram[0x3c0+12*victim]!=0 || m.AsSpan(0x664,20).Contains(victim)) return null;
        return victim;
    }

    // 0C:ADAC. The highlights predict terrain eligibility only. The cartridge decides the result.
    public static bool Eligible(int id,BattleUnit caster,BattleUnit target,BattleTerrain land,
        IReadOnlyList<BattleUnit> enemies,bool ambushAvailable=true)
    {
        if(!caster.Placed || !target.Placed) return false;
        var from=land[caster.X,caster.Y];
        if(id==11) return caster==target && from==TerrainKind.Forest && caster.Troops>=100 && ambushAvailable;
        int dx=Math.Abs(caster.X-target.X),dy=Math.Abs(BattleTerrain.Row(caster.Y)-BattleTerrain.Row(target.Y));
        if(Math.Max(dx,dy)>=6 || !enemies.Contains(target)) return false;
        // AD8D calls DB46, which treats all three village services as plains.
        var to=land[target.X,target.Y];
        if(to>=TerrainKind.Village1) to=TerrainKind.Plain;
        bool adjacent=dx+dy==1;
        bool NextToEnemy(Func<TerrainKind,bool> match)
        {
            // AEAA and AF50 increment only row 15 after AE2D's hardware row adjustment.
            int row=BattleTerrain.Row(target.Y);
            foreach(var (x,y) in new[]{(target.X-1,row),(target.X+1,row),(target.X,row-1),(target.X,row+1)})
            {
                int native=y==15?16:y;
                if(x<0 || x>=32 || native<0 || native>=20) continue;
                if(enemies.Any(u=>u.X==x && u.Y==native) && match(land[x,native])) return true;
            }
            return false;
        }
        return id switch
        {
            0=>to is TerrainKind.Forest or TerrainKind.Plain,
            1 or 2 or 3=>to is TerrainKind.Forest or TerrainKind.Mountain,
            4=>to==TerrainKind.Water,
            5=>target.Slot is 0 or 10,
            6=>to==TerrainKind.Fort && adjacent,
            7=>to is TerrainKind.Forest or TerrainKind.Mountain && NextToEnemy(_=>true),
            8=>to!=TerrainKind.Fort,
            9=>from is TerrainKind.Mountain or TerrainKind.Fort && adjacent && to!=TerrainKind.Fort,
            10 or 12=>to==TerrainKind.Water && NextToEnemy(t=>t==TerrainKind.Water),
            13=>from==TerrainKind.Fort && adjacent,
            14=>to!=TerrainKind.Fort && NextToEnemy(t=>t!=TerrainKind.Fort),
            15=>to is not (TerrainKind.Water or TerrainKind.Fort),
            _=>false
        };
    }

    // For a legal target only. B304 checks one ring. B8A1 traverses the entire
    // connected enemy formation, then B40A/B4A0 filter the victims by terrain.
    public static IReadOnlyList<BattleUnit> Affected(int id,BattleUnit target,BattleTerrain land,
        IReadOnlyList<BattleUnit> enemies)
    {
        if(id is not (7 or 10 or 12 or 14)) return [target];
        // B2DB visits left, right, up, down. B8CE enqueues in the reverse
        // order. A level gain between two hits can affect the next victim.
        ReadOnlySpan<(int X,int Y)> steps=id==7
            ? [(-1,0),(1,0),(0,-1),(0,1)] : [(1,0),(-1,0),(0,1),(0,-1)];
        var linked=new List<BattleUnit> {target};
        for(int i=0;i<linked.Count;i++)
        {
            var center=linked[i];
            foreach(var (dx,dy) in steps)
            {
                var unit=enemies.FirstOrDefault(u=>u.Placed && u.X==center.X+dx &&
                    BattleTerrain.Row(u.Y)==BattleTerrain.Row(center.Y)+dy);
                if(unit==null || linked.Contains(unit)) continue;
                if(id==7 ? unit.Y<20 : land[unit.X,unit.Y]!=TerrainKind.Fort) linked.Add(unit);
            }
            if(id==7) break; // B662 also bounds the unadjusted hardware Y to 0..19.
        }
        if(id is 10 or 12) linked.RemoveAll(u=>land[u.X,u.Y]!=TerrainKind.Water);
        return linked;
    }

    // 0C:B02B clears the result buffer. B68B accumulates actual losses across all hits.
    internal static int ReadEffect(byte[] m,int id,int target)=>id switch
    {
        1=>m[0x42f],
        2 or 10=>m[0x650+target]&15,
        8=>m[0x42c],
        11=>100,
        15=>m[0x650+target]>>4,
        _=>BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(0x42c))
    };

    // 0C:B860 compares the greater coordinate difference after skipping hardware row 15.
    // AA09 rejects distances >= 6. ADEE only accepts a commander for fire arrows.
    public static bool FireArrowInRange(BattleUnit caster,BattleUnit target,IReadOnlyList<BattleUnit>? enemies=null)=>
        caster.Placed && target.Placed && target.Slot is 0 or 10 && caster.Slot!=target.Slot &&
        (enemies?.Contains(target) ?? caster.Slot/10!=target.Slot/10) &&
        Math.Max(Math.Abs(caster.X-target.X),Math.Abs(BattleTerrain.Row(caster.Y)-BattleTerrain.Row(target.Y)))<6;

    public static int MobilityCost(ReadOnlySpan<byte> rom,int id)
    {
        if (id is <0 or >15) throw new ArgumentOutOfRangeException(nameof(id));
        return rom[0x18bd9+id];
    }

    internal static TacticState Read(byte[] m,BattlePhase phase,int enemy,bool fallen=false)
    {
        int count=m[0x542]+1;
        if (count is <1 or >16) throw new InvalidDataException("无法核对计策列表。");
        int[] ids=m.AsSpan(0x580,count).ToArray().Select(b=>(int)b).ToArray();
        int selected=phase==BattlePhase.Tactics ? m[18] : Array.IndexOf(ids,(int)m[0x543]);
        if (selected<0 || selected>=count || ids.Any(i=>i>15) || ids.Distinct().Count()!=count)
            throw new InvalidDataException("尚未识别此计策。");
        bool result=phase==BattlePhase.TacticResult;
        if (result && (m[0x544] is not (0 or 255) ||
            !fallen && (enemy<0 && ids[selected]!=11 || m[0x509]!=m[0x50a])))
            throw new InvalidDataException("无法核对此次施计结果。");
        bool failed=result && m[0x544]==255;
        int effect=!result || failed || fallen ? 0 : ReadEffect(m,ids[selected],enemy);
        return new(Array.AsReadOnly(ids),selected,failed,effect);
    }
}
