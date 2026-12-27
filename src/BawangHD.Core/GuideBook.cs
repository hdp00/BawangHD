using System.Buffers.Binary;

namespace BawangHD;

public enum EntryRoute { Founding, Search, Arrival }
public enum OfficerState { Free, Waiting, Serving, Dead }
public sealed record OfficerEntry(byte Id,EntryRoute Route,int Year,int City,int Faction,int Preference=-1);
public sealed record GuideOfficer(OfficerEntry Entry,Officer Attributes,OfficerState State,int Location,
    int Owner,string Situation,bool Available,int SearchFrom=-1)
{
    public string Name=>Officer.NameOf(Entry.Id);
    public bool Unclaimed=>State is OfficerState.Waiting or OfficerState.Free;
}

public sealed record GuideOffer(int City,bool Field,Equipment Item,string Buyer,string Situation,bool Sold,bool Available);
public sealed record GuidePrize(Equipment Item,byte? Target,string Condition,string Situation,bool Available,bool Claimed);

/// <summary>A read-only view of the cartridge timetable and one frozen campaign snapshot.</summary>
public sealed class GuideBook
{
    public int Year { get; }
    public int Player { get; }
    public IReadOnlyList<GuideOfficer> Officers { get; }
    public IReadOnlyList<GuideOffer> Offers { get; }
    public IReadOnlyList<GuideOffer> Goods { get; }
    public IReadOnlyList<GuidePrize> Prizes { get; }
    public IReadOnlyList<City> Cities { get; }
    public IReadOnlyList<Ruler> Rulers { get; }

    const int World=16+16*8192, People=16+17*8192;

    // 19:B964..B9EA stores the full search year. 19:AECE..AF42 compares a
    // separate year-minus-100 table and always uses the current ruler's city.
    static OfficerEntry[] Entries(byte[] rom)
    {
        var result=new OfficerEntry[237];
        void Add(OfficerEntry entry)
        {
            if(entry.Id>=result.Length || result[entry.Id]!=null)
                throw new InvalidDataException("武将登场表有重复或越界记录。");
            result[entry.Id]=entry;
        }
        const int preferences=16+25*8192+0x1a50;
        for(int city=0;city<30;city++)
        {
            // 1E:FDCD copies the starting city records from 10:8C00.
            int at=World+0xc00+32*city;
            foreach(byte id in rom.AsSpan(at+17,10))
                if(id!=255) Add(new(id,EntryRoute.Founding,189,city,Opening.RulerIndex(rom[at])));
            at=People+0xb1c+20*city;
            for(int i=at;i<at+20 && rom[i]!=255;i+=2)
            {
                int preferred=-1;
                for(int j=preferences;j<preferences+0x24;j+=2)
                    if(rom[j]==rom[i]) { preferred=Opening.RulerIndex(rom[j+1]); break; }
                Add(new(rom[i],EntryRoute.Search,rom[i+1],city,-1,preferred));
            }
        }
        byte[] factions=[2,3,4,6];
        for(int i=0;i<factions.Length;i++)
        {
            int ptr=BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(People+0xd74+2*i,2));
            for(int j=People+ptr-0x2000;rom[j]!=255;j+=2)
                Add(new(rom[j],EntryRoute.Arrival,100+rom[j+1],-1,Opening.RulerIndex(factions[i])));
        }
        if(result.Any(item=>item==null)) throw new InvalidDataException("武将登场表缺失。");
        return result;
    }

    // Only the first still-waiting candidate is tested in each city. An
    // ineligible year falls through to the local/adjacent unaffiliated scan.
    internal static int[] Candidates(byte[] rom,byte[] ram)
    {
        var result=new int[30];
        int year=Calendar.Read(ram).Year;
        for(int city=0;city<30;city++)
        {
            result[city]=-1;
            int at=People+0xb1c+20*city;
            for(int i=at;i<at+20 && rom[i]!=255;i+=2)
            {
                if((ram[0x3cb+12*rom[i]]&3)!=1) continue;
                if(rom[i+1]<=year) result[city]=rom[i];
                break;
            }
            if(result[city]>=0) continue;
            // 19:BA11..BA4D scans officer IDs first, not distance first.
            for(int id=0;id<237;id++)
            {
                if((ram[0x3cb+12*id]&3)!=0) continue;
                int location=ram[0x3c5+12*id];
                if(location>=30 || location!=city && !City.Adjacent(rom,city,location)) continue;
                result[city]=id;
                break;
            }
        }
        return result;
    }

    public static int AnnualSearches(byte[] rom,int year)
    {
        int count=0;
        for(int city=0;city<30;city++)
        {
            int at=People+0xb1c+20*city;
            for(int i=at;i<at+20 && rom[i]!=255;i+=2)
                if(rom[i+1]==year) count++;
        }
        return count;
    }

    public bool MaySearch(City city)=>Player>=0 && city.Owner==Player && city.Officers>0;

    public GuideBook(byte[] rom,byte[]? snapshot=null,int player=-1,Battlefield? battle=null)
    {
        Cartridge.Verify(rom);
        if(snapshot!=null && (snapshot.Length!=8192 || !Calendar.ValidHeader(snapshot) || (uint)player>=7))
            throw new InvalidDataException("无法读取本局图鉴。");
        Player=snapshot==null?-1:player;
        // The system menu can display the starting distribution without creating
        // an emulator or consulting any of the player's saved games.
        byte[] ram=snapshot??new byte[8192];
        if(snapshot==null)
        {
            rom.AsSpan(World+0xc00,960).CopyTo(ram);
            rom.AsSpan(People,237*12).CopyTo(ram.AsSpan(960));
            ram[0xf00]=89;
        }
        Year=Calendar.Read(ram).Year;
        Cities=City.ReadOpening(rom,ram);
        Rulers=Opening.Roster(ram);
        var locations=new (int City,int Owner,bool Field)[237];
        Array.Fill(locations,(-1,-1,false));
        foreach(var city in Cities)
            foreach(byte id in ram.AsSpan(32*city.Id+17,10))
                if(id<237) locations[id]=(city.Id,city.Owner,false);
        if(battle!=null)
            foreach(var army in new[]{battle.Attack,battle.Defense})
                foreach(var unit in army.Units)
                    if(unit.Officer<237) locations[unit.Officer]=(battle.Defense.City,army.Owner,true);
        int[] candidates=Candidates(rom,ram);
        GuideOfficer Describe(OfficerEntry entry)
        {
            int id=entry.Id;
            var (city,owner,field)=locations[id];
            var state=(OfficerState)(ram[0x3cb+12*id]&3);
            int from=-1;
            bool available=false;
            string reason;
            if(state==OfficerState.Dead)
            {
                city=owner=-1;
                reason="已故";
            }
            else if(state==OfficerState.Serving)
                reason=field?"出战中":city<0?"离城中":"已出仕";
            else if(state==OfficerState.Waiting && entry.Route==EntryRoute.Arrival)
            {
                owner=entry.Faction;
                int faction=owner switch {1=>2,2=>3,0=>4,4=>6,_=>-1};
                city=Player<0 ? -1 : ram[0xf08+8*faction];
                if(city>=30 || city>=0 && Cities[city].Owner!=owner) city=-1;
                reason=Player<0?"随君主到任":city<0?"无有效驻地":Year<entry.Year?"尚未到年":
                    Cities[city].Officers>=10?"驻将已满":"待到任";
                available=Player==owner && city>=0 && Year>=entry.Year && Cities[city].Officers<10;
            }
            else
            {
                city=state==OfficerState.Free?ram[0x3c5+12*id]:entry.City;
                if(city>=30) city=-1;
                int location=city;
                var choices=Cities.Where(c=>candidates[c.Id]==id).OrderByDescending(c=>MaySearch(c) && c.Officers<10)
                    .ThenByDescending(c=>c.Id==location).ToArray();
                if(choices.Length>0) from=choices[0].Id;
                available=from>=0 && MaySearch(Cities[from]) && Cities[from].Officers<10;
                reason=state==OfficerState.Waiting && Year<entry.Year?"尚未到年":
                    from<0?"前序人选优先":Player<0?"可寻访":Cities[from].Officers>=10?"驻将已满":
                    !available?"需先占城":from==city?"可寻访":$"从{City.NameOf(from)}寻访";
            }
            return new(entry,DomesticOrder.ReadOfficer(ram,entry.Id),state,city,owner,reason,available,from);
        }
        Officers=Entries(rom).Select(Describe).ToArray();
        Goods=Shops(rom,ram,battle).ToArray();
        Offers=Goods.Where(s=>s.Item.Flag!=0).ToArray();
        Prizes=Spoils(ram,battle).ToArray();
    }

    IEnumerable<GuideOffer> Shops(byte[] rom,byte[] ram,Battlefield? battle)
    {
        foreach(var city in Cities)
        {
            bool town=CityFacilities.Has(rom,city.Id,Facility.Armory);
            int at=People+0x1ba4+6*city.Id+2;
            bool field=VillageVisit.At(rom,city.Id,rom[at],rom[at+1])==VillageService.Armory;
            foreach(bool onField in new[]{false,true})
            {
                if(onField?!field:!town) continue;
                for(int i=0;i<16;i++)
                {
                    var item=onField ? VillageVisit.Item(rom,city.Id,i/4,i%4) : Equipment.Stock(rom,city.Id,i/4,i%4);
                    string buyer=item.Id switch {15=>"关羽",23=>"张飞",22=>"武力 ≥ 90",30=>"德行 ≥ 90",_=>"不限武将"};
                    bool sold=(ram[0xfe1]&item.Flag)!=0;
                    bool here=onField ? battle?.Defense.City==city.Id : city.Owner==Player;
                    bool enough=(onField ? battle?.Friendly.Gold??0 : city.Gold)>=item.Price;
                    bool eligible=here && (onField ? battle!.Friendly.Units.Any(u=>
                        new VillageVisit(VillageService.Armory,VillageStep.Goods,DomesticOrder.ReadOfficer(ram,u.Officer),
                            0,0,0).Unavailable(item,item.Price)==null) :
                        DomesticOrder.Officers(ram,city.Id).Any(o=>item.Unavailable(city with {Gold=item.Price},o,0)==null));
                    string status=Player<0?item.Flag==0?"常备":"限购一次":sold?"已售出":!here?onField?"须在此作战":"需先占城":
                        !eligible?"缺合适武将":!enough?"金不足":onField?"可前往村落":"可购买";
                    yield return new(city.Id,onField,item,buyer,status,sold,Player>=0 && !sold && eligible && enough);
                }
            }
        }
    }

    IEnumerable<GuidePrize> Spoils(byte[] ram,Battlefield? battle)
    {
        // 18:C35D checks four named losers before the current-ruler fallback.
        (byte Item,byte? Loser,string Rule)[] rules=[
            (6,131,"单挑击杀 · 30%"),(7,173,"由 1 或 2 级武将击杀"),(5,182,"单挑击杀"),
            (31,222,"单挑击杀"),(14,null,"单挑击杀 · 50% · 仅一次")];
        foreach(var (item,loser,rule) in rules)
        {
            var gear=new Equipment(item);
            bool assigned=Officers.Any(o=>o.State==OfficerState.Serving && o.Owner==Player &&
                gear.Current(Equipment.Worn(ram,o.Attributes)).Id==item);
            bool spent=item==14 && (ram[0xfe1]&1)!=0;
            bool dead=loser is byte id && Officers[id].State==OfficerState.Dead;
            bool available=false;
            if(battle?.Duel is {Result:null} duel && !spent)
            {
                byte foe=duel.EnemyRider.Officer;
                available=loser!=null ? foe==loser && (foe!=173 || ram[0x3cb+12*duel.FriendlyRider.Officer]<0x20) :
                    foe is not (131 or 173 or 182 or 222) && Enumerable.Range(0,7).Any(i=>Opening.RulerId(ram,i)==foe);
            }
            string status=Player<0?"胜者装备":assigned?"我军持有":spent?"已领取":dead?"对手已故":available?"本次有机会":"待单挑";
            yield return new(gear,loser,rule,status,available,assigned || spent);
        }
    }
}
