#nullable enable annotations
using BawangHD;

// One continuous acceptance route. Test choices live here, never in the game.
// A failed command can be resumed locally without replaying earlier years.
internal sealed class Conquest(NesSession session,byte[] rom)
{
    readonly Opening flow=new(session);
    readonly BattleController battle=new(session);
    Battlefield Field=>battle.Current;

    public void Run(string root,bool resume,int expand=0)
    {
        if(expand is <0 or >1000) throw new ArgumentOutOfRangeException(nameof(expand));
        string file=Path.Combine(root,"local","test","conquest.checkpoint");
        string plan=Path.Combine(root,"tools","Trace","Conquest.txt");
        var lines=File.ReadAllLines(plan).Select(l=>l.Split('#')[0].Trim()).Where(l=>l.Length!=0).ToList();
        var checkpoint=new ConquestCheckpoint(file,lines);
        void Checkpoint(int completed)=>checkpoint.Write(session,completed);
        int start=resume?checkpoint.Resume(session):0;
        for(int i=start;i<lines.Count || expand>0;i++)
        {
            if(i==lines.Count)
            {
                string? next;
                try { next=ExpansionOrder(lines); }
                catch { Checkpoint(i); throw; }
                if(next==null) break;
                expand--;
                string separator=File.ReadAllText(plan).EndsWith('\n')?"":"\n";
                File.AppendAllText(plan,separator+next+"\n");
                lines.Add(next);
            }
            string line=lines[i];
            Console.WriteLine($"[{i}] {session.Frame} {line}");
            var before=i>0?SaveSlot.Pack(session):null;
            try
            {
                var tokens=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(tokens[0]=="siege")
                {
                    int caster=int.Parse(tokens[1]), range=tokens.Length>2?int.Parse(tokens[2]):5;
                    int vanguard=tokens.Length>3?int.Parse(tokens[3]):-1;
                    Siege(caster,range,vanguard,()=>before=SaveSlot.Pack(session),tokens.Length>4 && tokens[4]=="hold");
                }
                else if(tokens[0]=="guard")
                {
                    if(session.Context.Scene!=PlayScene.Defense) throw new InvalidDataException("Missing defense");
                    for(int steps=0;session.Context.Scene==PlayScene.Defense;steps++)
                    {
                        if(steps>=750) throw new InvalidDataException("Defense exceeded action limit");
                        before=SaveSlot.Pack(session);
                        GuardStep();
                    }
                }
                else if(tokens[0] is "assault" or "advance")
                {
                    if(session.Context.Scene!=PlayScene.Battle) throw new InvalidDataException("Missing battle");
                    int idle=0;
                    (int day,int points,int men,int opponents,int health,int foe,int tactics)? previous=null;
                    // Retain accepted orders on failure. Only the current decision needs to be repeated.
                    for(int steps=0;session.Context.Scene==PlayScene.Battle;steps++)
                    {
                        if(steps>=600) throw new InvalidDataException("Assault exceeded action limit");
                        before=SaveSlot.Pack(session);
                        if(Field is {Phase:BattlePhase.Orders,Clash:{} clash} field)
                        {
                            var state=(field.Day,field.Mobility,
                                clash.Squads.Where(u=>u.Friendly).Sum(u=>u.Strength),
                                clash.Squads.Where(u=>!u.Friendly).Sum(u=>u.Strength),
                                clash.FriendlyHealth,clash.EnemyHealth,clash.Points);
                            idle=previous==state?idle+1:0;
                            previous=state;
                            if(idle>=5) throw new InvalidDataException("Repeated orders failed to advance the clash");
                        }
                        AssaultStep(tokens[0]=="advance",idle>0);
                    }
                }
                else Act(tokens[0],tokens.Skip(1).Select(int.Parse).ToArray());
                Console.WriteLine($"  {session.Frame} {session.Context.Scene} {Calendar.Read(session.Memory(0))}");
                if(session.Context.Scene!=PlayScene.Unified &&
                    (tokens[0] is "siege" or "guard" or "assault" or "advance" || (i+1)%20==0))
                    Checkpoint(i+1);
            }
            catch(Exception e)
            {
                Console.WriteLine(e);
                SaveSlot.Write(session,Path.Combine(root,"local","test","conquest-stop.bwh"));
                Describe();
                if(before!=null)
                {
                    SaveSlot.Load(session,before);
                    Checkpoint(i);
                }
                Environment.ExitCode=1;
                return;
            }
        }
        Describe();
        if(session.Context.Scene==PlayScene.Unified)
        {
            var end=Unification.Read(session);
            SaveSlot.Write(session,Path.Combine(root,"local","test","conquest-final.bwh"));
            Console.WriteLine($"BWH_CONQUEST_OK {end} frame={session.Frame}");
            return;
        }
        Checkpoint(lines.Count);
        Console.WriteLine("BWH_CONQUEST_PARTIAL");
        Environment.ExitCode=2;
    }

    // Test choices only. Never consult future draws or modify emulated memory.
    string? ExpansionOrder(List<string> issued)
    {
        if(session.Context.Scene==PlayScene.CityReport) return "reports";
        if(session.Context.Scene==PlayScene.Defense) return "guard";
        if(session.Context.Scene==PlayScene.DefenseReport) return "aftermath";
        if(session.Context.Scene==PlayScene.Battle && Field.Phase==BattlePhase.Arrival)
        {
            var field=Field;
            var chief=field.Attack.Units.Single(u=>u.Slot==10);
            if(field.Defense.DailyRice*27>=field.Defense.Rice) return $"siege {chief.Officer} 0 -1 hold";
            if(field.Defense.Rice>900 || session.Memory(0)[0x3c1+chief.Officer*12]>=80 ||
                session.Memory(0)[0x3c2+chief.Officer*12]<75) return "advance";
            return $"siege {chief.Officer} 3 -1 hold";
        }
        if(session.Context.Scene==PlayScene.Succession)
        {
            var succession=Succession.Read(session);
            int Score(Officer o)=>o.Intellect+o.Virtue+o.Health;
            return succession.Stage switch
            {
                SuccessionStage.City=>"successor "+succession.Cities.MaxBy(id=>
                    DomesticOrder.Officers(session.Memory(0),id).Max(Score)),
                SuccessionStage.Officer=>"successor "+succession.Officers.MaxBy(Score).Id,
                _=>"successor"
            };
        }
        if(session.Context.Scene==PlayScene.Regroup)
        {
            var group=Regroup.Read(session);
            if(!group.Choosing || group.Routes.Count==0) return null;
            var route=group.Routes.MinBy(r=>r.Officers);
            return $"regroup {route.City} "+string.Join(" ",group.Officers.Take(10-route.Officers).Select(o=>o.Id));
        }
        if(session.Context.Scene!=PlayScene.Map) return null;
        byte[] ram=session.Memory(0);
        int player=session.Context.Ruler;
        var cities=City.ReadOpening(rom,ram);
        var ours=cities.Where(c=>c.Owner==player).ToArray();
        var people=cities.Select(c=>DomesticOrder.Officers(ram,c.Id)).ToArray();
        bool RecentlyMoved(int source,int target)=>issued.TakeLast(15).Any(line=>
            line.StartsWith($"move {target} {source} ",StringComparison.Ordinal));
        var agents=(from c in ours
                    from o in people[c.Id]
                    orderby o.Intellect+o.Virtue descending,o.Intellect descending
                    select (c,o)).ToArray();
        if(agents.Length==0) return null;
        var (origin,agent)=agents[0];
        var ruler=Opening.RulerId(ram,player);
        // Multi-source breadth first search, leaving the best envoy and the ruler in place.
        var queue=new Queue<(int city,int from,int first,int id)>();
        var visited=new HashSet<int>();
        foreach(var c in ours.Where(c=>c.Officers>1))
        {
            var spare=people[c.Id].Where(o=>o.Id!=agent.Id && o.Id!=ruler)
                .OrderBy(o=>o.Troops).ThenBy(o=>o.Force).FirstOrDefault();
            if(spare==null) continue;
            queue.Enqueue((c.Id,c.Id,-1,spare.Id));
            visited.Add(c.Id);
        }
        while(queue.TryDequeue(out var step))
        {
            foreach(var c in cities.Where(c=>c.Officers<10 && (c.Owner==player || c.Owner<0) &&
                City.Adjacent(rom,step.city,c.Id) && visited.Add(c.Id)))
            {
                int first=step.first<0?c.Id:step.first;
                if(c.Owner<0) return $"move {step.from} {first} {step.id}";
                queue.Enqueue((c.Id,step.from,first,step.id));
            }
        }
        // Negotiate peace on other borders while concentrating on one rival.
        // Recorded commands carry the original faction number and envoy ID.
        var rivals=cities.Where(c=>c.Owner>=0 && c.Owner!=player).GroupBy(c=>c.Owner)
            .Where(g=>g.Any(c=>ours.Any(a=>City.Adjacent(rom,a.Id,c.Id))))
            .OrderBy(g=>g.Key switch {3=>0,4=>1,5=>2,1=>3,_=>4}).ToArray();
        if(rivals.Length==0) return null;
        int focus=rivals[0].Key;
        int nation=ram[32*ours[0].Id];
        // With just one officer per city we cannot spare a field army. 19:BA11
        // also considers unaffiliated officers at their current location.
        if(ours.Length==29 && agents.Length-ours.Length<4)
        {
            var search=(from id in Enumerable.Range(0,237)
                        let at=0x3c0+12*id
                        where (ram[at+11]&3)==0
                        from a in agents
                        where a.c.Id==ram[at+5] && a.c.Gold>=100 && a.c.Officers<10
                        where issued.TakeLast(40).Count(s=>s.StartsWith($"search {a.c.Id} ",StringComparison.Ordinal))<12
                        orderby ram[at+1] descending,a.o.Intellect+a.o.Virtue descending
                        select $"search {a.c.Id} {a.o.Id}").FirstOrDefault();
            if(search!=null) return search;
        }
        foreach(var rival in rivals.Skip(1).OrderByDescending(g=>g.Count()))
        {
            int faction=ram[32*rival.First().Id];
            if(!AllianceOrder.Eligible(ram,nation,faction) || AllianceOrder.Duration(ram,nation,faction)>0 ||
                issued.TakeLast(24).Count(s=>s.StartsWith($"ally {faction} ",StringComparison.Ordinal))>=5) continue;
            var offer=agents.Where(a=>a.c.Gold>=400 && a.c.Rice>=400)
                .OrderByDescending(a=>a.o.Intellect+a.o.Virtue).FirstOrDefault();
            if(offer.c!=null) return $"ally {faction} {offer.c.Id} {offer.o.Id}";
        }
        if(AllianceOrder.Duration(ram,nation,ram[32*rivals[0].First().Id])>0)
            return $"break {ram[32*rivals[0].First().Id]} {origin.Id}";
        // A well supplied garrison cannot be starved in thirty days. Route a
        // field commander across our own cities, leaving a governor at every hop.
        var fort=rivals[0].Where(c=>c.Rice>27*(c.Soldiers*4/1000) &&
            ours.Any(a=>City.Adjacent(rom,a.Id,c.Id))).OrderBy(c=>c.Officers).ThenBy(c=>c.Soldiers).FirstOrDefault();
        if(fort!=null)
        {
            var hops=new Dictionary<int,int>();
            var pending=new Queue<int>();
            foreach(var c in ours.Where(c=>City.Adjacent(rom,c.Id,fort.Id)).OrderByDescending(c=>c.Gold+c.Rice))
            {
                hops[c.Id]=c.Id;
                if(c.Officers<10) pending.Enqueue(c.Id);
            }
            while(pending.TryDequeue(out int id))
                foreach(var c in ours.Where(c=>City.Adjacent(rom,c.Id,id) && hops.TryAdd(c.Id,id)))
                    if(c.Officers<10) pending.Enqueue(c.Id);
            var champion=agents.Where(a=>a.o.Id!=ruler && a.c.Officers>1 && hops.ContainsKey(a.c.Id) &&
                a.o.Force>=72 && a.o.Health>0)
                .OrderByDescending(a=>3*a.o.Force+CityFacilities.MaxHealth(rom,a.o.Id)+a.o.Intellect/3+(hops[a.c.Id]==a.c.Id?9:0))
                .FirstOrDefault();
            if(champion.c!=null)
            {
                var (baseCity,hero)=champion;
                int hop=hops[baseCity.Id];
                if(hero.Health+3<CityFacilities.MaxHealth(rom,hero.Id) &&
                    CityFacilities.Has(rom,baseCity.Id,Facility.Clinic) && baseCity.Gold>=50)
                    return $"heal {baseCity.Id} {hero.Id}";
                if(RewardOrder.Loyalty(ram,hero.Id)<88 && baseCity.Gold>=100 &&
                    !issued.TakeLast(6).Any(x=>x.StartsWith($"reward {baseCity.Id} {hero.Id} ",StringComparison.Ordinal)))
                    return $"reward {baseCity.Id} {hero.Id} 100";
                if(CityFacilities.Has(rom,baseCity.Id,Facility.Armory))
                {
                    byte worn=Equipment.Worn(ram,hero);
                    var gear=(from category in Enumerable.Range(0,4)
                              from slot in Enumerable.Range(0,4)
                              let item=Equipment.Stock(rom,baseCity.Id,category,slot)
                              where item.Unavailable(baseCity,hero,ram[0xfe1])==null
                              let gain=item.CombatValue(rom)-item.Current(worn).CombatValue(rom)
                              where gain>0
                              orderby gain descending,item.Price
                              select $"equip {baseCity.Id} {hero.Id} {category} {slot}").FirstOrDefault();
                    if(gear!=null) return gear;
                }
                int refill=(1000-hero.Troops)/100;
                if(refill>0 && baseCity.Gold>=refill*20)
                    return $"recruit {baseCity.Id} {Math.Max(0,refill-baseCity.Reserve/100)} {hero.Id}";
                if(hop!=baseCity.Id)
                {
                    var guard=people[baseCity.Id].Where(o=>o.Id==hero.Id || o.Id!=ruler && o.Health>=60 && o.Troops>=700)
                        .OrderByDescending(o=>o.Id==hero.Id).ThenByDescending(o=>o.Force+o.Health)
                        .Take(Math.Min(Math.Min(baseCity.Officers-1,10-cities[hop].Officers),Math.Min(5,fort.Officers+1)));
                    return $"move {baseCity.Id} {hop} "+string.Join(' ',guard.Select(o=>o.Id));
                }
                // Reinforce isolated border cities from inland via the same
                // roads. Never empty the source or try to move through a full city.
                int needed=Math.Min(6,fort.Officers+3)-baseCity.Officers;
                if(needed>0)
                {
                    var road=new Dictionary<int,int>{{baseCity.Id,baseCity.Id}};
                    pending.Enqueue(baseCity.Id);
                    while(pending.TryDequeue(out int front))
                    {
                        foreach(var rear in ours.Where(c=>!road.ContainsKey(c.Id) &&
                            City.Adjacent(rom,front,c.Id)).OrderByDescending(c=>c.Officers))
                        {
                            road[rear.Id]=front;
                            if(rear.Officers<10) pending.Enqueue(rear.Id);
                            int count=Math.Min(10-cities[front].Officers,Math.Min(needed,rear.Officers-1));
                            if(count<1 || RecentlyMoved(rear.Id,front)) continue;
                            var group=people[rear.Id].Where(o=>o.Id!=ruler && o.Health>=40)
                                .OrderByDescending(o=>o.Troops+4*o.Force).Take(count).ToList();
                            if(group.Count>0) return $"move {rear.Id} {front} "+string.Join(' ',group.Select(o=>o.Id));
                        }
                    }
                }
            }
        }
        // Send reinforcements only to the current front.
        // troops only from neighbours that will still have their own governor.
        var weak=from c in cities where c.Owner==focus
                 let wait=c.Soldiers>0 && c.Rice<=27*(c.Soldiers*4/1000)
                 where wait || c.Officers<=2
                 from home in ours where City.Adjacent(rom,home.Id,c.Id)
                 where AllianceOrder.Duration(ram,ram[32*home.Id],ram[32*c.Id])==0
                 orderby wait descending,c.Officers,c.Rice,home.Officers descending,home.Gold descending
                 select (c,home,wait);
        foreach(var (c,home,wait) in weak)
        {
            int need=Math.Min(7,c.Officers+2)-home.Officers;
            if(need<=0) break;
            var support=(from source in ours where source.Officers>=3 && City.Adjacent(rom,source.Id,home.Id) &&
                             !RecentlyMoved(source.Id,home.Id)
                         let army=people[source.Id].Where(o=>o.Id!=agent.Id && o.Id!=ruler && o.Health>=45)
                             .OrderByDescending(o=>o.Troops+5*(wait?o.Force:o.Intellect))
                             .Take(Math.Min(need,source.Officers-1)).ToArray()
                         where army.Length>=need
                         orderby army.Sum(o=>o.Troops) descending
                         select $"move {source.Id} {home.Id} "+string.Join(' ',army.Select(o=>o.Id))).FirstOrDefault();
            if(support!=null) return support;
        }
        // Move reserves to the border instead of spending years recruiting from a full capital.
        int Threat(City home)=>cities.Where(c=>c.Owner==focus &&
            City.Adjacent(rom,home.Id,c.Id) && AllianceOrder.Duration(ram,ram[32*home.Id],ram[32*c.Id])==0)
            .Select(c=>c.Officers).DefaultIfEmpty(0).Min();
        var borders=ours.ToDictionary(c=>c.Id,Threat);
        foreach(var rear in ours.Where(c=>c.Officers>=7 || c.Officers>=4 && borders[c.Id]==0)
            .OrderByDescending(c=>c.Id==origin.Id).ThenByDescending(c=>c.Officers))
        {
            var front=ours.Where(c=>c.Id!=rear.Id && c.Officers<6 && City.Adjacent(rom,rear.Id,c.Id) &&
                !RecentlyMoved(rear.Id,c.Id) &&
                (borders[c.Id]>0 && c.Officers<=borders[c.Id]+1 || c.Officers<3 && rear.Officers>=9))
                .OrderByDescending(c=>borders[c.Id]>0).ThenBy(c=>borders[c.Id]).ThenByDescending(c=>c.Gold).FirstOrDefault();
            if(front==null) continue;
            int count=Math.Min(6-front.Officers,Math.Min(4,(rear.Officers-front.Officers)/2));
            if(count<=0) continue;
            var group=people[rear.Id].Where(o=>o.Id!=ruler && o.Id!=agent.Id)
                .OrderByDescending(o=>o.Troops+o.Intellect*5+o.Force*4).Take(count);
            return $"move {rear.Id} {front.Id} "+string.Join(' ',group.Select(o=>o.Id));
        }
        // Only the acceptance player plans a convoy. Recheck ownership and balances
        // after each actual city command, since a new month can interrupt any hop.
        string? SupplyFront(City home,int gold,int rice)
        {
            int needGold=Math.Max(0,gold-home.Gold),needRice=Math.Max(0,rice-home.Rice);
            if(needGold+needRice==0) return null;
            var reached=new HashSet<int>{home.Id};
            var pending=new Queue<(City city,int depth)>();
            pending.Enqueue((home,0));
            string? partial=null;
            while(pending.TryDequeue(out var step))
            {
                var (target,depth)=step;
                foreach(var rear in ours.Where(c=>City.Adjacent(rom,c.Id,target.Id) && reached.Add(c.Id))
                    .OrderByDescending(c=>Math.Min(c.Gold,needGold+150)+Math.Min(c.Rice,needRice+150)))
                {
                    pending.Enqueue((rear,depth+1));
                    int Cargo(int shortage,int stock,int balance)
                    {
                        if(shortage==0 || stock<=120 || balance>=9999) return 0;
                        return Math.Min(Math.Min(stock-120,9999-balance),shortage+180+depth*150);
                    }
                    int cash=Cargo(needGold,rear.Gold,target.Gold);
                    int food=Cargo(needRice,rear.Rice,target.Rice);
                    if(cash+food==0) continue;
                    string order=$"supply {rear.Id} {target.Id} {cash} {food}";
                    if(cash>=needGold+depth*120 && needGold>0 || food>=needRice+depth*120 && needRice>0)
                        return order;
                    if(depth==0 && cash+food>=100) partial??=order;
                }
            }
            return partial;
        }
        // Prefer isolated garrisons to low-probability schemes. Take enough rice for
        // thirty days, keep the ruler at home and use a commander with fire arrows.
        var fronts=from c in cities where c.Owner==focus
                   let grain=c.Soldiers*4/1000
                   let wait=grain>0 && grain*27>=c.Rice
                   where wait || c.Officers<=3 || c.Id==fort?.Id
                   from home in ours where home.Officers>1 && City.Adjacent(rom,home.Id,c.Id)
                   where AllianceOrder.Duration(ram,ram[32*home.Id],ram[32*c.Id])==0
                   from chief in people[home.Id] where chief.Id!=ruler && chief.Health>=45 &&
                       (wait || chief.Force>=68 && chief.Health>=60 || c.Rice<=900 && chief.Intellect>=75)
                   orderby wait descending, c.Id==fort?.Id descending, c.Officers, c.Rice/100,
                       (wait?chief.Force+chief.Health:c.Rice>900?2*chief.Force+chief.Health:chief.Intellect+chief.Health+chief.Force) descending
                   select (home,c,chief,wait,grain);
        foreach(var (home,destination,chief,wait,grain) in fronts)
        {
            var army=people[home.Id].Where(o=>o.Id!=ruler && o.Health>=40)
                .OrderByDescending(o=>o.Id==chief.Id).ThenByDescending(o=>o.Force+o.Health)
                .Take(Math.Min(destination.Officers+(wait?1:3),home.Officers-1)).ToArray();
            if(army.Length<Math.Min(destination.Officers,wait?10:3)) continue;
            int missing=army.Sum(o=>(1000-o.Troops)/100);
            int amount=Math.Min(RecruitOrder.Limit(home.Gold,home.Reserve),Math.Max(0,missing-home.Reserve/100));
            int days=wait?Math.Min(30,(destination.Rice+grain-1)/grain+5):30;
            int rice=army.Length*4*days+10;
            int funding=Math.Min(800,Math.Max(0,missing-home.Reserve/100)*20);
            if(SupplyFront(home,funding,rice) is {} convoy) return convoy;
            if(home.Rice<rice)
            {
                if(home.Gold>=80 && CityFacilities.Has(rom,home.Id,Facility.Merchant))
                    return $"provision {home.Id} {rice+180-home.Rice}";
                continue;
            }
            string ids=string.Join(' ',army.Select(o=>o.Id));
            if(missing>0 && (amount>0 || home.Reserve>=100)) return $"recruit {home.Id} {amount} {ids}";
            if(chief.Troops>=700 && (army.Length>=3 && !wait ||
                army.Sum(o=>o.Troops)>=destination.Soldiers*(wait?0.85:0.95)))
                return $"attack {home.Id} {destination.Id} {rice} {ids}";
        }
        if(origin.Officers==10)
        {
            var free=agents.FirstOrDefault(x=>x.c.Officers<10);
            if(free.c==null) return null;
            (origin,agent)=free;
        }
        var targets=from c in cities where c.Owner>=0 && c.Owner!=player
                    from i in Enumerable.Range(0,c.Officers)
                    where SchemeOrder.Eligible(ram,origin,c,i)
                    let o=people[c.Id][i]
                    let loyalty=RewardOrder.Loyalty(ram,o.Id)
                    let recruit=loyalty<=30
                    let prediction=SchemeForecast.Read(rom,ram,recruit,agent,loyalty)
                    where prediction.Threshold>0
                    let nearby=ours.Any(a=>City.Adjacent(rom,a.Id,c.Id))
                    orderby c.Owner==focus descending,loyalty-(nearby?12:0)-(c.Officers<=2?12:0)-
                        (o.Intellect>=90?5:0)-(o.Force>=85?18:0),
                        o.Intellect+o.Virtue descending
                    select $"{(recruit?"invite":"incite")} {origin.Id} {agent.Id} {c.Id} {o.Id}";
        return targets.FirstOrDefault();
    }

    void Describe()
    {
        var ram=session.Memory(0);
        if(session.Context.Scene==PlayScene.Regroup)
        {
            var group=Regroup.Read(session);
            Console.WriteLine($"Regroup {group.City} from {group.Home} to {group.Target} officers {string.Join(',',group.Officers.Select(o=>o.Id))} routes {string.Join(',',group.Routes.Select(r=>r.City))}");
            return;
        }
        if(session.Context.Scene is PlayScene.Battle or PlayScene.Defense)
        {
            var f=Field;
            Console.WriteLine($"{f.Phase} day={f.Day} mp={f.Mobility} rice={f.Friendly.Rice}/{f.Enemy.Rice}");
            foreach(var u in f.Attack.Units.Concat(f.Defense.Units)) Console.WriteLine(u);
            return;
        }
        foreach(var c in City.ReadOpening(rom,ram).Where(c=>c.Owner>=0))
        {
            var names=DomesticOrder.Officers(ram,c.Id).Select(o=>$"{Officer.NameOf(o.Id)}({o.Id})");
            Console.WriteLine($"  {c.Id}{c.Name} [{c.Owner}] {c.Gold}/{c.Rice} {string.Join(' ',names)}");
        }
    }

    void Act(string command,int[] a)
    {
        if(command=="start")
        {
            flow.NewGame();
            flow.Select(a[0]);
            flow.Confirm();
            flow.Browse(a[1]);
            return;
        }
        if(command=="regroup")
        {
            var group=Regroup.Read(session);
            if(group.Choosing) battle.ChooseRegroup(group.Routes.ToList().FindIndex(r=>r.City==a[0]));
            group=Regroup.Read(session);
            if(group.Target!=a[0]) throw new InvalidDataException("Unexpected regroup destination");
            foreach(int id in a.Skip(1))
                battle.ToggleRegroup(group.Officers.ToList().FindIndex(o=>o.Id==id));
            battle.DispatchRegroup(rom);
            return;
        }
        if(command=="deploy")
        {
            if(a.Length!=Field.Friendly.Units.Count*2)
                throw new InvalidDataException("Specify one deployment point per unit");
            battle.StartDeployment();
            for(int i=0;i<a.Length;i+=2)
            {
                battle.PositionUnit(rom,a[i],a[i+1]);
                battle.Place();
            }
            return;
        }
        if(command=="retreat")
        {
            battle.StartDeployment();
            while(Field.Phase==BattlePhase.Deployment) battle.Place();
            var chief=Field.Attack.Units.Single(u=>u.Slot==10);
            battle.PointAt(chief.X,chief.Y);
            battle.Select();
            var route=battle.OpenRetreatRoutes(rom);
            int destination=route.RetreatChoices.ToList().FindIndex(r=>r.City==a[0]);
            if(destination<0) throw new InvalidOperationException("Requested retreat not available");
            if(route.Phase==BattlePhase.RetreatChoice) battle.ReviewRetreat(destination);
            battle.ConfirmRetreat(rom);
            return;
        }
        if(command=="successor")
        {
            var succession=Succession.Read(session);
            int index=succession.Stage switch
            {
                SuccessionStage.City=>a[0],
                SuccessionStage.Officer=>Array.FindIndex(succession.Officers,o=>o.Id==a[0]),
                _=>-1
            };
            battle.ContinueSuccession(index);
            return;
        }
        if(command=="aftermath")
        {
            var result=DefenseReport.Read(session);
            Console.WriteLine(result);
            if(result.Held) battle.ConfirmDefense();
            else if(result.NeedsRegroup) battle.BeginRegroup(rom);
            else if(result.SurvivingCity>=0) battle.ConfirmIsolatedLoss();
            else battle.ConfirmLastStand(rom);
            return;
        }
        if(command=="report") { CityReport.Continue(session); return; }
        if(command=="reports")
        {
            for(int count=0;session.Context.Scene==PlayScene.CityReport;count++)
            {
                if(count==90) throw new InvalidDataException("Too many consecutive reports");
                var report=CityReport.Read(session);
                Console.WriteLine($"Notice {report.CityId} {report.Kind} {report.EventId}");
                CityReport.Continue(session,report.Mission?.Offer==true ? false : null);
            }
            return;
        }
        if(session.Context.Scene!=PlayScene.Map) throw new InvalidOperationException("Not on campaign map");
        if(command is "ally" or "break")
        {
            flow.Browse(a[1]);
            int row=command=="break"?-1:Array.FindIndex(DomesticOrder.Officers(session.Memory(0),a[1]),o=>o.Id==a[2]);
            using var alliance=new AllianceOrder(session,rom,a[0],row);
            var response=alliance.Send();
            if(response==AllianceResult.Offered) response=alliance.Answer(alliance.Affordable);
            Console.WriteLine($"Alliance {response} {alliance.Tribute} {(alliance.Rice?"rice":"gold")}");
            return;
        }
        flow.Browse(a[0]);
        var officers=DomesticOrder.Officers(session.Memory(0),a[0]);
        int Row(int id)=>Array.FindIndex(officers,o=>o.Id==id);
        switch(command)
        {
            case "invite":
            case "incite":
                int target=Array.FindIndex(DomesticOrder.Officers(session.Memory(0),a[2]),o=>o.Id==a[3]);
                using(var scheme=new SchemeOrder(session,rom,command=="invite",a[2],target,Row(a[1])))
                    Console.WriteLine(scheme.Confirm());
                break;
            case "move":
                using(var move=new TransferOrder(session,rom,a[1],a.Skip(2).Select(Row).ToArray()))
                    move.Confirm();
                break;
            case "attack":
            case "sortie":
                using(var expedition=new ExpeditionOrder(session,rom,a[1],a.Skip(3).Select(Row).ToArray(),Row(a[3]),0,a[2]))
                    expedition.Confirm(vacateCity:command=="sortie");
                break;
            case "search":
                using(var search=new DomesticOrder(session,rom,Investment.Search,Row(a[1])))
                {
                    var result=search.Explore();
                    Console.WriteLine(result);
                    var receipt=search.FinishSearch(result.Candidate==null?null:result.Fee<=search.Source.Gold);
                    if(receipt.Refused) Console.WriteLine("Invitation refused");
                }
                break;
            case "month":
                using(var end=new RecordOrder(session,rom)) end.Confirm(true);
                break;
            case "heal":
                using(var clinic=new ServiceOrder(session,rom,Facility.Clinic,Row(a[1])))
                    Console.WriteLine(clinic.Confirm().Officer);
                break;
            case "reward":
                using(var award=RewardOrder.Award(session,rom,Row(a[1]),a[2])) award.Confirm();
                break;
            case "equip":
                using(var purchase=new PurchaseOrder(session,rom,Row(a[1]),a[2],a[3]))
                    Console.WriteLine(purchase.Confirm().Bought);
                break;
            case "supply":
                using(var stock=new TransferOrder(session,rom,a[1],a[2],a[3])) stock.Confirm();
                break;
            case "buy":
                using(var trade=new MarketOrder(session,rom,false,a[1])) trade.Confirm();
                break;
            case "provision":
                using(var trade=new MarketOrder(session,rom,false))
                {
                    trade.Quote(Math.Min(trade.Limit,a[1]));
                    trade.Confirm();
                }
                break;
            case "recruit":
                using(var draft=new RecruitOrder(session,rom,a[1]))
                {
                    foreach(int officer in a.Skip(2))
                    {
                        int row=Row(officer);
                        while(draft.Reserve>0 && draft.Troops(row)<1000 && draft.Adjust(row,true)) {}
                    }
                    draft.Confirm();
                }
                break;
            default: throw new ArgumentException("Unknown conquest action "+command);
        }
    }

    void Siege(int caster,int range,int vanguard,Action checkpoint,bool hold)
    {
        bool screen=vanguard>=0;
        for(int count=0;count<240;count++)
        {
            // With a vanguard the identity of the next mover also depends on previous orders.
            if(vanguard<0) checkpoint();
            var f=Field;
            if(f.CommanderDefeated)
            {
                Console.WriteLine(battle.ClaimVictory(rom));
                return;
            }
            if(f.AttackingCommanderLost)
            {
                Console.WriteLine(battle.ResolveDefeat(rom));
                return;
            }
            if(screen && f.Friendly.Units.All(u=>u.Officer!=vanguard)) screen=false;
            var ally=f.Friendly.Units.Single(u=>u.Officer==(screen?vanguard:caster));
            var target=f.Enemy.Units.Single(u=>u.Slot==0);
            switch(f.Phase)
            {
                case BattlePhase.Arrival: battle.StartDeployment(); break;
                case BattlePhase.Deployment: battle.Place(); break;
                case BattlePhase.EnemyTactic:
                case BattlePhase.EnemyTacticResult: battle.ContinueEnemyTactic(); break;
                case BattlePhase.EnemyRetreat when f.EnemyCommanderRetreating: Console.WriteLine(battle.ResolveEnemyWithdrawal()); return;
                case BattlePhase.EnemyRetreat: battle.AcknowledgeEnemyRetreat(); break;
                case BattlePhase.Ambush: battle.AcknowledgeAmbush(); break;
                case BattlePhase.DayPromotion: battle.AcknowledgeDayPromotion(); break;
                case BattlePhase.Village: battle.LeaveVillage(); break;
                case BattlePhase.Incoming: battle.Respond(); break;
                case BattlePhase.Formation: battle.ConfirmFormation(); break;
                case BattlePhase.Orders:
                    if(!hold) battle.ChangeOrder(Pad.Left);
                    battle.FightRound();
                    break;
                case BattlePhase.ClashResult:
                case BattlePhase.ClashPause: battle.FightRound(); break;
                case BattlePhase.DuelOffer: AnswerOffer(); break;
                case BattlePhase.Duel: battle.ContinueDuel(); break;
                case BattlePhase.Withdrawal: battle.AcknowledgeWithdrawal(); break;
                case BattlePhase.Injury: battle.ReturnToField(); break;
                case BattlePhase.Fallen when !f.FriendlyCommanderLost: battle.ReturnToField(); break;
                case BattlePhase.SiegeResult:
                    var result=battle.ResolveAttackSiege(rom);
                    if(result.Outcome!=f.AttackResult) throw new InvalidDataException("Siege outcome changed");
                    Console.WriteLine(result);
                    return;
                case BattlePhase.SelectUnit:
                    Console.WriteLine($"  D{f.Day} ({ally.X},{ally.Y}) {f.Mobility} rice={f.Friendly.Rice}/{f.Enemy.Rice}");
                    battle.PointAt(ally.X,ally.Y);
                    battle.Select();
                    if(screen)
                    {
                        if(InRange(ally,target,range) || f.UnitEffects[ally.Slot]!=0)
                        {
                            screen=false;
                            battle.CancelCommand();
                        }
                        else Approach(ally,target,range);
                    }
                    else if(range==0) EndDay();
                    else if(InRange(ally,target,range))
                    {
                        if(f.Mobility<8 || f.Enemy.Rice==0) { EndDay(); break; }
                        battle.OpenTactics();
                        battle.PickTactic(5);
                        battle.AimTactic();
                        battle.PointAt(target.X,target.Y);
                        battle.TargetTactic();
                        Console.WriteLine($"  fire: {battle.ResolveTactic().Tactic}");
                        battle.DismissTactic();
                    }
                    else if(f.UnitEffects[ally.Slot]!=0) EndDay();
                    else Approach(ally,target,range);
                    break;
                default: throw new InvalidDataException($"Unexpected battle phase {f.Phase}");
            }
        }
        throw new InvalidDataException("Siege exceeded action limit");
    }

    // Only the acceptance script chooses orders. Every action still uses the player controller.
    void AnswerOffer()
    {
        var f=Field;
        battle.SelectDuelOffer(f.Clash.FriendlyHealth>=f.Clash.EnemyHealth);
        battle.AnswerDuelOffer();
    }

    void GuardStep()
    {
        var f=Field;
        if(f.AttackerDefeated) { Console.WriteLine(battle.RepelAttack()); return; }
        if(f.FriendlyCommanderLost) { Console.WriteLine(battle.ResolveLastStand(rom)); return; }
        switch(f.Phase)
        {
            case BattlePhase.Arrival: battle.StartDeployment(); break;
            case BattlePhase.Deployment: battle.Place(); break;
            case BattlePhase.SelectUnit:
                var chief=f.Friendly.Units.Single(u=>u.Slot==0);
                Console.WriteLine($"  D{f.Day} ({chief.X},{chief.Y}) {chief.Troops} rice={f.Friendly.Rice}/{f.Enemy.Rice}");
                battle.PointAt(chief.X,chief.Y);
                battle.Select();
                break;
            case BattlePhase.Command: EndDay(); break;
            case BattlePhase.Incoming: battle.Respond(); break;
            case BattlePhase.Formation: battle.ConfirmFormation(); break;
            case BattlePhase.Orders:
            case BattlePhase.ClashResult:
            case BattlePhase.ClashPause: battle.FightRound(); break;
            case BattlePhase.DuelOffer: AnswerOffer(); break;
            case BattlePhase.Duel: battle.ContinueDuel(); break;
            case BattlePhase.Withdrawal: battle.AcknowledgeWithdrawal(); break;
            case BattlePhase.Injury:
            case BattlePhase.Fallen: battle.ReturnToField(); break;
            case BattlePhase.Ambush: battle.AcknowledgeAmbush(); break;
            case BattlePhase.DayPromotion: battle.AcknowledgeDayPromotion(); break;
            case BattlePhase.EnemyTactic:
            case BattlePhase.EnemyTacticResult: battle.ContinueEnemyTactic(); break;
            case BattlePhase.EnemyRetreat when f.EnemyCommanderRetreating: Console.WriteLine(battle.ResolveEnemyWithdrawal()); break;
            case BattlePhase.EnemyRetreat: battle.AcknowledgeEnemyRetreat(); break;
            case BattlePhase.SiegeResult: Console.WriteLine(battle.ResolveSiege(rom)); break;
            default: throw new InvalidDataException($"Unexpected defense phase {f.Phase}");
        }
    }

    void AssaultStep(bool vanguard,bool stalled)
    {
        var f=Field;
        if(f.CommanderDefeated) { Console.WriteLine(battle.ClaimVictory(rom)); return; }
        if(f.AttackingCommanderLost) { Console.WriteLine(battle.ResolveDefeat(rom)); return; }
        switch(f.Phase)
        {
            case BattlePhase.Arrival: battle.StartDeployment(); break;
            case BattlePhase.Deployment: battle.Place(); break;
            case BattlePhase.SelectUnit:
                var leader=f.Attack.Units.Single(u=>u.Slot==10);
                if(vanguard)
                {
                    // Keep the commander in reserve while a deputy can press the fort.
                    leader=f.Friendly.Units.Where(u=>f.UnitEffects[u.Slot]==0 && u.Troops>=150)
                        .OrderBy(u=>u.Slot==10)
                        .ThenBy(u=>u.Slot).FirstOrDefault() ?? leader;
                }
                Console.WriteLine($"  D{f.Day} ({leader.X},{leader.Y}) {leader.Troops} mp={f.Mobility}");
                battle.PointAt(leader.X,leader.Y);
                battle.Select();
                break;
            case BattlePhase.Command:
                var targets=f.Enemy.Units.OrderBy(u=>u.Slot).ToArray();
                var next=targets.FirstOrDefault(u=>f.CanEngage(u.X,u.Y));
                if(next!=null) { battle.AimAt(next.X,next.Y); break; }
                if(!f.CanAttack || f.UnitEffects[f.ActiveSlot]!=0) { EndDay(); break; }
                battle.StartMove();
                var routes=battle.Routes();
                var goal=(from target in targets
                          from dx in Enumerable.Range(-1,3)
                          from dy in Enumerable.Range(-1,3)
                          where Math.Abs(dx)+Math.Abs(dy)==1
                          let x=target.X+dx
                          let row=BattleTerrain.Row(target.Y)+dy
                          where x>=0 && x<BattleTerrain.Width && row>=0 && row<BattleTerrain.Height
                          let y=BattleTerrain.NativeY(row)
                          let cost=routes.Cost(x,y)
                          where cost>0 && cost<int.MaxValue
                          orderby target.Slot==0 descending,cost
                          select (x,y)).First();
                var step=routes.Steps(goal.x,goal.y).LastOrDefault(s=>s.Cost<=f.Mobility);
                if(step.Cost>0) battle.MarchTo(step.X,step.Y);
                var moved=battle.FinishMove();
                if(step.Cost==0 && moved.Phase==BattlePhase.SelectUnit)
                {
                    battle.PointAt(f.CursorX,f.CursorY);
                    battle.Select();
                    EndDay();
                }
                break;
            case BattlePhase.Target: battle.Engage(); break;
            case BattlePhase.Contact: battle.EnterFormation(); break;
            case BattlePhase.Incoming: battle.Respond(); break;
            case BattlePhase.Formation:
                if(f.Formation!=2) battle.ChangeFormation(Pad.Right);
                else battle.ConfirmFormation();
                break;
            case BattlePhase.Orders:
                if(vanguard && f.Clash.Squads.Count==0 && f.Friendly.Units.Single(u=>u.Slot==f.ActiveSlot).Troops>0)
                {
                    for(int i=0;i<4;i++)
                    {
                        while(Field.Clash.Row!=i) battle.ChangeOrder(Pad.Down);
                        var order=i==0?TroopOrder.Hold:TroopOrder.Surround;
                        while(Field.Clash.Orders[i]!=order) battle.ChangeOrder(Pad.Right);
                    }
                }
                else if(vanguard && stalled && f.Clash.Squads.Count(u=>!u.Friendly)==1)
                {
                    if(f.Clash is {MidFight:true,EffectActive:false,Points:>=5} && f.Clash.FriendlyHealth>f.Clash.EnemyHealth)
                    {
                        battle.OpenClashTactics();
                        battle.SelectClashArt(1);
                        battle.UseClashArt();
                        break;
                    }
                    // Make room for our officer when archers and cavalry block the last enemy.
                    for(int i=0;i<4;i++)
                    {
                        while(Field.Clash.Row!=i) battle.ChangeOrder(Pad.Down);
                        var order=i==0?TroopOrder.Advance:i==3?TroopOrder.Surround:TroopOrder.FallBack;
                        while(Field.Clash.Orders[i]!=order) battle.ChangeOrder(Pad.Right);
                    }
                }
                else if(vanguard && f.Clash.Orders[0]==TroopOrder.Hold &&
                    (stalled || f.Clash.Squads.Where(u=>u.Friendly && u.Corps!=Corps.Officer).Sum(u=>u.Strength)<120))
                {
                    while(Field.Clash.Row!=0) battle.ChangeOrder(Pad.Down);
                    var orders=f.ActiveSlot==10 || !f.Clash.OfficerAlone?TroopOrder.Advance:TroopOrder.FallBack;
                    while(Field.Clash.Orders[0]!=orders) battle.ChangeOrder(Pad.Right);
                }
                battle.FightRound();
                break;
            case BattlePhase.ClashResult:
            case BattlePhase.ClashPause: battle.FightRound(); break;
            case BattlePhase.DuelOffer: AnswerOffer(); break;
            case BattlePhase.Duel: battle.ContinueDuel(); break;
            case BattlePhase.Withdrawal: battle.AcknowledgeWithdrawal(); break;
            case BattlePhase.Injury:
            case BattlePhase.Fallen: battle.ReturnToField(); break;
            case BattlePhase.Ambush: battle.AcknowledgeAmbush(); break;
            case BattlePhase.DayPromotion: battle.AcknowledgeDayPromotion(); break;
            case BattlePhase.Village: battle.LeaveVillage(); break;
            case BattlePhase.EnemyTactic:
            case BattlePhase.EnemyTacticResult: battle.ContinueEnemyTactic(); break;
            case BattlePhase.EnemyRetreat when f.EnemyCommanderRetreating: Console.WriteLine(battle.ResolveEnemyWithdrawal()); break;
            case BattlePhase.EnemyRetreat: battle.AcknowledgeEnemyRetreat(); break;
            case BattlePhase.SiegeResult: Console.WriteLine(battle.ResolveAttackSiege(rom)); break;
            default: throw new InvalidDataException($"Unexpected assault phase {f.Phase}");
        }
    }

    void EndDay()
    {
        battle.PrepareEndDay();
        battle.ConfirmEndDay();
    }

    static bool InRange(BattleUnit ally,BattleUnit target,int range)=>TacticState.FireArrowInRange(ally,target) &&
        Math.Max(Math.Abs(ally.X-target.X),Math.Abs(BattleTerrain.Row(ally.Y)-BattleTerrain.Row(target.Y)))<=range;

    void Approach(BattleUnit ally,BattleUnit target,int range)
    {
        var field=battle.StartMove();
        var routes=battle.Routes();
        var goal=(from x in Enumerable.Range(0,BattleTerrain.Width)
                  from y in Enumerable.Range(0,BattleTerrain.Height).Select(BattleTerrain.NativeY)
                  where InRange(ally with {X=x,Y=y},target,range) && routes.Cost(x,y)<int.MaxValue
                  orderby routes.Cost(x,y),Math.Abs(x-target.X)+Math.Abs(y-target.Y) descending
                  select (x,y)).First();
        var step=routes.Steps(goal.x,goal.y).LastOrDefault(s=>s.Cost<=field.Mobility);
        if(step.Cost!=0) battle.MarchTo(step.X,step.Y);
        var after=battle.FinishMove();
        if(step.Cost==0 && after.Phase==BattlePhase.SelectUnit)
        {
            battle.PointAt(ally.X,ally.Y);
            battle.Select();
            EndDay();
        }
    }
}
