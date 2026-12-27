using System.Buffers.Binary;

namespace BawangHD;

public readonly record struct EffectRange(int Minimum,int Maximum)
{
    public EffectRange Cap(int limit)=>new(Math.Min(limit,Minimum),Math.Min(limit,Maximum));
    public static EffectRange operator +(EffectRange a,EffectRange b)=>new(a.Minimum+b.Minimum,a.Maximum+b.Maximum);
}

// Read-only bounds given a successful roll. No step, random cursor or result buffer.
public sealed record TacticPreview(TacticForecast Roll,EffectRange Soldiers,EffectRange Health,
    EffectRange Rice,EffectRange Status,EffectRange? NextDay,IReadOnlyList<(BattleUnit Unit,EffectRange Loss)> Hits)
{
    public static TacticPreview Read(ReadOnlySpan<byte> rom,ReadOnlySpan<byte> ram,Battlefield field,
        BattleTerrain land,BattleUnit caster,BattleUnit target,int id)
    {
        var roll=TacticForecast.Read(rom,ram,id,caster,target);
        var victims=TacticState.Affected(id,target,land,field.Enemy.Units);
        var hits=new List<(BattleUnit,EffectRange)>(victims.Count);
        int at=0x3c0+caster.Officer*12;
        int strength=ram[at+1],intellect=ram[at+2],grade=ram[at+11]>>4;
        int bonus=field.Defending?0:1;
        EffectRange total=default,health=default,rice=default,status=default;
        EffectRange? next=null;
        switch(id)
        {
            case 1 or 9: // B0EB, B3C4. A fatal hit removes the officer before the second effect.
                int hp=ram[0x3c0+target.Officer*12];
                int basis=((strength+intellect)&255)/10+grade;
                health=new EffectRange(basis*5/10,basis*7/10).Cap(hp);
                if(id==9)
                {
                    var loss=Damage(id,strength,intellect,grade).Cap(target.Troops&1023);
                    total=new(health.Maximum==hp?0:loss.Minimum,health.Minimum==hp?0:loss.Maximum);
                }
                break;
            case 2: status=new(2+bonus,2+bonus); break;
            case 5:
                var shot=FireArrowForecast.Read(rom,ram,caster,target,field.Enemy.Rice,field.Enemy.Units);
                rice=new(shot.Minimum,shot.Maximum);
                break;
            case 8: break; // Allegiance change, no casualties.
            case 10: status=new(3+bonus,4+bonus); break;
            case 11: // B42A sets the ambush. 08:B9E9 uses the entire flags byte, including the carry.
                int flags=ram[at+11],partial=((flags<<3)&255)+flags;
                int extra=(partial+flags+(partial>>8))&255;
                total=new(intellect*3+extra,intellect*4+extra);
                break;
            case 15:
                status=new(5+bonus,8+bonus);
                if(field.NextRations.Result==null && field.ProcessesQimen)
                {
                    var forecast=new TacticStatus(status.Minimum,true).NextDay(rom,target.Troops,true);
                    next=new(forecast.Minimum,forecast.Maximum);
                }
                break;
            default:
                // B6DE awards half the cumulative damage after each hit. D7FB
                // can advance a grade before the next fire or water attack.
                int xp=BinaryPrimitives.ReadUInt16LittleEndian(ram[(at+6)..]);
                int low=grade,high=grade,lowXp=xp,highXp=xp;
                foreach(var victim in victims)
                {
                    var bounds=new EffectRange(Damage(id,strength,intellect,low).Minimum,
                        Damage(id,strength,intellect,high).Maximum).Cap(victim.Troops&1023);
                    hits.Add((victim,bounds));
                    total+=bounds;
                    if(id is 7 or 12)
                    {
                        low=Advance(rom,low,ref lowXp,total.Minimum);
                        high=Advance(rom,high,ref highXp,total.Maximum);
                    }
                }
                break;
        }
        return new(roll,total,health,rice,status,next,hits);
    }

    static int Advance(ReadOnlySpan<byte> rom,int grade,ref int xp,int damage)
    {
        if(grade>=7) return grade;
        const int table=16+15*8192+0x185b;
        xp=Math.Min(49999,xp+damage/2);
        return xp>=BinaryPrimitives.ReadUInt16LittleEndian(rom[(table+2*grade)..])?grade+1:grade;
    }

    static EffectRange Damage(int id,int strength,int intellect,int grade)
    {
        switch(id)
        {
            case 0 or 6 or 7: // B070 drops the carry before adding 30.
                int min=int.MaxValue,max=0;
                for(int factor=9;factor<=13;factor++)
                {
                    int value=((grade*10+intellect*factor/10)&255)+30;
                    min=Math.Min(min,value);
                    max=Math.Max(max,value);
                }
                return new(min,max);
            case 3 or 9: return new(strength*14/10,strength*20/10); // B188
            case 4 or 12: return new(grade+7+intellect*2,grade+7+intellect*26/10); // B1E3
            case 13: // B4C6
                int half=((strength+intellect)&255)/2;
                return new(150+half,349+half);
            case 14: return new(intellect*3,intellect*35/10); // B55C
            default: throw new ArgumentOutOfRangeException(nameof(id));
        }
    }
}

// 0E:AF26, B48A and B4E3. Blast losses apply only to squads actually hit.
public readonly record struct ClashPreview(int Challenge,EffectRange Officer,EffectRange Cavalry,EffectRange Foot)
{
    public static ClashPreview Read(ReadOnlySpan<byte> ram,byte caster,byte target,bool responding,TerrainKind? ground)
    {
        int from=0x3c0+12*caster,to=0x3c0+12*target;
        int advantage=Math.Max(0,(ram[from+11]>>4)-(ram[to+11]>>4));
        int challenge=!responding && ground==TerrainKind.Fort?0:32+2*advantage-ram[to+2]/10;
        int min=Math.Max(1,ram[from+2]-10),max=Math.Max(1,ram[from+2]-1);
        return new(challenge,new(min/2,max/2),new(min/3*2,max/3*2),new(min,max));
    }
}
