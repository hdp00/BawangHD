using BawangHD;

internal static class DefenseReplay
{
    static void Check(bool ok,string point)
    {
        if(!ok) throw new InvalidDataException("Defense replay: "+point);
    }

    static void VerifyCheckpoint(NesSession s,byte[] rom,string directory,string name,bool save)
    {
        string file=Path.Combine(directory,name+".bwh");
        if(save) { GameSave.Write(s,file); return; }
        var work=s.Memory();
        var ram=s.Memory(0);
        var context=s.Context;
        long frame=s.Frame;
        Check(!GameSave.Read(s,rom,file).Backup && s.Frame==frame && s.Context==context &&
            work.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),name+" across processes");
    }

    public static void Sortie(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-check.bwh")).Backup,"deployment before sortie");
        b.Place();
        b.PositionDefender(rom,25,13);
        b.Place();
        for(int i=0;i<4;i++) b.ContinueEnemyTactic();
        Check(s.Frame==352440 && b.Current is {Phase:BattlePhase.SelectUnit,Day:1,Mobility:16} &&
            b.Current.Friendly.Units[2] is {Officer:153,Troops:488,X:25,Y:13},"Zhang Fei holds the south");
        b.PointAt(25,13);
        b.Select();
        b.StartMove();
        b.Nudge(Pad.Down);
        for(int i=0;i<4;i++) b.Nudge(Pad.Right);
        Check(b.FinishMove() is {CursorX:29,CursorY:14,Mobility:6},"north of the attacker");
        b.PointAt(29,14);
        Check(b.Select().ActiveSlot==2,"select Zhang Fei");
        b.Aim();
        b.PointAt(29,16);
        b.Engage();
        Check(b.EnterFormation() is {Phase:BattlePhase.Formation,ActiveSlot:2,EnemySlot:10,Defending:true,
            EnemyTurn:false,Mobility:4} && s.Memory().AsSpan(0x560,4).SequenceEqual(new byte[]{153,51,0,3}),
            "defender initiates");
        VerifyCheckpoint(s,rom,directory,"defense-sortie",save);
        var formation=GameSave.Pack(s);
        b.ConfirmFormation();
        for(int i=0;i<3;i++) b.FightRound();
        Check(b.Current is {Phase:BattlePhase.Fallen,AttackerDefeated:false,Clash:{FriendlyHealth:0,EnemyHealth:91}},
            "deputy falls in formation one");
        Check(b.ReturnToField() is {Phase:BattlePhase.SelectUnit,Mobility:4,Friendly.Units.Count:2,Enemy.Troops:3924},
            "a deputy cannot end the siege");
        GameSave.Load(s,rom,formation);
        b.ChangeFormation(Pad.Right);
        b.ConfirmFormation();
        b.FightRound();
        Check(b.FightRound() is {Phase:BattlePhase.ClashPause,Clash:{FriendlyHealth:79,EnemyHealth:91}} &&
            s.Frame==358020,"formation two message");
        VerifyCheckpoint(s,rom,directory,"defense-clash-pause",save);
        Check(b.FightRound() is {Phase:BattlePhase.Orders,Clash.FriendlyHealth:47} &&
            s.Frame==360420,"resume the same clash");
        Check(b.FightRound().Phase==BattlePhase.Fallen && b.ReturnToField().Phase==BattlePhase.SelectUnit,
            "finish after message");
        GameSave.Load(s,rom,formation);
        b.ChangeFormation(Pad.Right);
        b.ChangeFormation(Pad.Right);
        b.ConfirmFormation();
        for(int i=0;i<4;i++) b.FightRound();
        Check(s.Frame==362850 && b.Current.Duel is {Step:DuelStep.Opening,FriendlyHealth:23,EnemyHealth:91},
            "duel after formation three");
        VerifyCheckpoint(s,rom,directory,"defense-challenge",save);
        var duel=GameSave.Pack(s);
        void Fight(bool strong)
        {
            for(int i=0;i<30 && b.Current.Duel?.Step!=DuelStep.Defeat;i++)
            {
                if(strong && b.Current.Duel is {Step:DuelStep.Choice,Choice:0}) b.DuelCursor(Pad.Down);
                b.ContinueDuel();
            }
        }
        Fight(false);
        Check(b.Current is {AttackerDefeated:false,Duel:{Step:DuelStep.Defeat,FriendlyHealth:0,EnemyHealth:60}} &&
            b.ContinueDuel() is {Phase:BattlePhase.SelectUnit,Mobility:4,Friendly.Units.Count:2},"duel loss");
        GameSave.Load(s,rom,duel);
        Fight(true);
        Check(s.Frame==370200 && b.Current is {AttackerDefeated:true,CommanderDefeated:false,
            Duel:{Step:DuelStep.Defeat,FriendlyHealth:1,EnemyHealth:0}},"Yan Liang falls");
        VerifyCheckpoint(s,rom,directory,"defense-repel",save);
        var report=b.RepelAttack();
        Check(report==new DefenseReport(2,1,3,630,1000,0,1,false,DefenseOutcome.AttackerCommanderLost){Commander=51}
            && report.Held && s.Frame==370680,"enemy commander report");
        VerifyCheckpoint(s,rom,directory,"defense-repelled",save);
        b.ConfirmDefense();
        var ram=s.Memory(0);
        var cities=City.ReadOpening(rom,ram);
        Check(s.Frame==371640 && s.Context==new PlayContext(PlayScene.Map,0,2) &&
            Calendar.Read(ram)==new Calendar(194,6,0,3) &&
            cities[2] is {Owner:0,Gold:1435,Rice:1689,Officers:3,Soldiers:1260,Reserve:100} &&
            cities[4] is {Owner:3,Gold:531,Rice:321,Officers:5,Soldiers:5000} &&
            DomesticOrder.Officers(ram,2).Select(o=>o.Id).SequenceEqual(new byte[]{222,38,153}) &&
            DomesticOrder.Officers(ram,4).All(o=>o.Id!=51),"June after sortie");
        using(var order=new DomesticOrder(s,rom,Investment.Land,0))
            Check(order.Confirm().OrdersLeft==2,"resume after sortie");
        Console.WriteLine($"SORTIE {Cartridge.Hash(s.Memory().Concat(s.Memory(0)).ToArray())}");
    }

    public static void Grain(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        var file=Path.Combine(directory,"defense-fire.bwh");
        if(save)
        {
            Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-check.bwh")).Backup,"first deployment");
            b.Place();
            b.Place();
            for(int i=0;i<4;i++) b.ContinueEnemyTactic();
            GameSave.Write(s,file);
        }
        else Check(!GameSave.Read(s,rom,file).Backup,"fire checkpoint");
        Check(s.Frame==352260 && b.Current is {Phase:BattlePhase.SelectUnit,Defending:true,
            Mobility:16,Enemy:{Rice:480,Troops:4000}},"Bingzhou first volley");
        int[] losses=[0,0,80,65,0,52,0,41,0,39,0,0,0,27,0,0,0,0,21,18];
        int shot=0;
        bool waited=false;
        for(int i=0;i<160 && b.Current.Phase!=BattlePhase.SiegeResult;i++)
        {
            var f=b.Current;
            switch(f.Phase)
            {
                case BattlePhase.EnemyTactic:
                    if(s.Frame==393060)
                    {
                        Check(s.Memory()[0x304]==6 && f.EnemySlot==13,"scroll after withdrawal");
                        VerifyCheckpoint(s,rom,directory,"defense-scroll",save);
                        Check(b.ContinueEnemyTactic().Phase==BattlePhase.EnemyTacticResult && s.Frame==393322,
                            "first input after scroll");
                        waited=true;
                    }
                    else b.ContinueEnemyTactic();
                    break;
                case BattlePhase.EnemyTacticResult: b.ContinueEnemyTactic(); break;
                case BattlePhase.Incoming:
                    b.Respond();
                    b.ConfirmFormation();
                    b.ChangeOrder(Pad.Left);
                    Check(b.FightRound().Phase==BattlePhase.Withdrawal,"repel attack");
                    b.AcknowledgeWithdrawal();
                    if(b.Current.Phase==BattlePhase.Injury) b.ReturnToField();
                    break;
                case BattlePhase.SelectUnit:
                    Check(shot<losses.Length && f.Day==1+shot/2 && f.Mobility==16-shot%2*8,"shot "+shot);
                    b.PointAt(25,10);
                    Check(b.Select().ActiveSlot==1 && b.OpenTactics().Tactic!.Ids.SequenceEqual(Enumerable.Range(0,8)),
                        "Guan Yu tactics");
                    b.PickTactic(5);
                    b.AimTactic();
                    b.PointAt(29,16);
                    Check(b.TargetTactic() is {Phase:BattlePhase.TacticReady,EnemySlot:10},"target Yan Liang");
                    var result=b.ResolveTactic();
                    Check(result.Tactic!.Effect==losses[shot] && result.Tactic.Failed==(losses[shot]==0) &&
                        result.Enemy.Rice==f.Enemy.Rice-losses[shot] && result.Mobility==f.Mobility-8,
                        "fire arrow losses "+shot);
                    if(++shot==losses.Length)
                    {
                        Check(s.Frame==422722 && result.Enemy.Rice==3 && result.Friendly.Rice==1160,"last shot");
                        VerifyCheckpoint(s,rom,directory,"defense-low-rice",save);
                    }
                    b.DismissTactic();
                    break;
                default: throw new InvalidDataException($"Unexpected phase {f.Phase} at {s.Frame}");
            }
        }
        Check(waited && shot==20 && b.Current is {Day:11,Phase:BattlePhase.SiegeResult,
            Friendly:{Troops:1470,Rice:1160},Enemy:{Troops:3548,Rice:0}},"attackers ran out first");
        var report=b.ResolveSiege(rom);
        Check(report is {Outcome:DefenseOutcome.AttackerOutOfRice,Held:true,Day:11,FriendlyLoss:420,
            EnemyLoss:452,FriendlyOfficersLost:0,EnemyOfficersLost:0},"rice report");
        VerifyCheckpoint(s,rom,directory,"defense-grain",save);
        b.ConfirmDefense();
        Check(b.Current is {Phase:BattlePhase.Arrival,Day:1,Friendly:{Troops:1470,Rice:1160},
            Enemy:{Troops:3000,Rice:360}},"second attack after grain depletion");
        var renewed=s.Memory().Concat(s.Memory(0)).ToArray();
        DefenderGrain(s,rom,directory,save);
        Console.WriteLine($"GRAIN {Cartridge.Hash(renewed.Concat(s.Memory()).Concat(s.Memory(0)).ToArray())}");
    }

    static void DefenderGrain(NesSession s,byte[] rom,string directory,bool save)
    {
        Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-month.bwh")).Backup,"Bingzhou grain market");
        using(var market=new MarketOrder(s,rom,true,1193))
            Check(market.Confirm() is {After.Rice:16,OrdersLeft:2},"sell grain");
        using(var record=new RecordOrder(s,rom)) record.Confirm(true);
        var b=new BattleController(s);
        Check(s.Frame==351330 && b.Current is {Phase:BattlePhase.Arrival,Friendly:{Troops:1890,Rice:16,DailyRice:7}},
            "underprovisioned defense");
        b.StartDeployment();
        for(int i=0;i<3;i++) b.Place();
        for(int day=1;day<=3;day++)
        {
            for(int input=0;input<16 && b.Current.Phase!=BattlePhase.SelectUnit;input++)
            {
                if(b.Current.Phase is BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult)
                {
                    b.ContinueEnemyTactic();
                    continue;
                }
                Check(b.Current.Phase==BattlePhase.Incoming,"incoming before defender shortage");
                b.Respond();
                b.ConfirmFormation();
                b.ChangeOrder(Pad.Left);
                b.FightRound();
                b.AcknowledgeWithdrawal();
                if(b.Current.Phase==BattlePhase.Injury) b.ReturnToField();
            }
            Check(b.Current.Day==day && b.Current.Friendly.Rice==16-7*(day-1),"defender grain day "+day);
            b.PointAt(21,9);
            b.Select();
            b.PrepareEndDay();
            if(day==3)
            {
                Check(s.Frame==364590 && b.Current.Friendly.Rice==2,"defender last day");
                VerifyCheckpoint(s,rom,directory,"defense-shortage",save);
            }
            b.ConfirmEndDay();
        }
        Check(b.Current is {Phase:BattlePhase.SiegeResult,Day:4,Friendly:{Rice:0,Troops:1890},
            Enemy:{Rice:432,Troops:4000}},"attackers ate before the defenders");
        var report=b.ResolveSiege(rom);
        Check(report is {Outcome:DefenseOutcome.DefenderOutOfRice,Held:false,Day:4,FriendlyLoss:0,EnemyLoss:0},
            "defenders out of rice");
        VerifyCheckpoint(s,rom,directory,"defense-hungry",save);
        Check(b.ConfirmLastStand(rom)==(report with {Eliminated=true}) &&
            City.ReadOpening(rom,s.Memory(0))[2] is {Owner:3,Gold:2329,Rice:432,Soldiers:4000},
            "capture after starvation");
        VerifyCheckpoint(s,rom,directory,"defense-hungry-end",save);
    }

    public static void Arrive(NesSession s,byte[] rom)
    {
        using var last=new RecordOrder(s,rom);
        last.Confirm(true);
        Check(s.Frame==350610 && s.Context==new PlayContext(PlayScene.Defense,0,2),"defender context");
        var field=Battlefield.Read(s);
        Check(field is {Defending:true, EnemyTurn:false, Phase:BattlePhase.Arrival, Day:1,
            Friendly:{City:2,Troops:1890,Gold:1038,Rice:1209},Enemy:{City:4,Troops:4000,Gold:397,Rice:480}},
            "armies");
    }

    public static void Xuzhou(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        var endings=new List<byte>();
        void Load(string name)=>Check(!GameSave.Read(s,rom,Path.Combine(directory,name+".bwh")).Backup,name);
        void AddEnd()
        {
            endings.AddRange(s.Memory());
            endings.AddRange(s.Memory(0));
        }
        Load("defense-cao-lost");
        b.BeginRegroup(rom);
        b.ChooseRegroup(1);
        b.ToggleRegroup(0);
        b.DispatchRegroup(rom);
        Check(Regroup.Read(s) is {NeedsSuccessor:true,Officers.Count:1} &&
            s.Memory(0)[10*32+17]==5,"Yu Jin goes to Xuzhou");
        VerifyCheckpoint(s,rom,directory,"defense-split-guards",save);
        b.ChooseRegroup(0);
        b.ToggleRegroup(0);
        b.DispatchRegroup(rom);
        b.ContinueSuccession();
        Check(Succession.Read(s).Cities is [10,14],"choose after split");
        var split=GameSave.Pack(s);
        foreach(int seat in new[]{10,14})
        {
            GameSave.Load(s,rom,split);
            b.ContinueSuccession(seat);
            b.ContinueSuccession(Succession.Read(s).Officers.Length-1);
            b.ContinueSuccession();
            b.ContinueSuccession();
            Check(seat==10 ? s.Context==new PlayContext(PlayScene.Defense,1,10) && b.Current.Friendly.Troops==700 :
                s.Context==new PlayContext(PlayScene.Map,1,14) && s.Memory(0)[14*32+17]==30,"split handoff");
            AddEnd();
        }
        foreach(int seat in new[]{10,14})
        {
            bool trapped=seat==10;
            Load("defense-heir-attack-"+seat);
            Check(Opening.Roster(s.Memory(0))[1].Name==(trapped?"夏侯惇":"乐进") &&
                b.Current is {Friendly:{Gold:739,Rice:1003,Troops:1500},Enemy:{Gold:224,Rice:240,Troops:2000}},
                "ruler and supplies during second attack");
            b.StartDeployment();
            b.Place();
            var last=GameSave.Pack(s);
            new Opening(s).Advance(240,Pad.A);
            var m=s.Memory();
            Check((m[0x500],m[0x501])==(8,trapped ? 1 : 2),"enemy still moving");
            new Opening(s).Advance(300);
            var work=s.Memory();
            var ram=s.Memory(0);
            GameSave.Load(s,rom,last);
            Check(b.Place() is {Phase:BattlePhase.SelectUnit,Mobility:16,Day:1} && s.Frame==235372 &&
                work.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),
                "only wait for Xuzhou AI");
            for(int day=1;day<=5;day++)
            {
                Check(b.Select().ActiveSlot==0,"command Xuzhou");
                if(day==5)
                {
                    b.StartMove();
                    b.Nudge(Pad.Right);
                    b.FinishMove();
                    b.Select();
                }
                b.PrepareEndDay();
                b.ConfirmEndDay();
                for(int i=0;i<8 && b.Current.Phase is BattlePhase.EnemyTactic or BattlePhase.EnemyTacticResult;i++)
                    b.ContinueEnemyTactic();
            }
            Check(s.Frame==243712 && b.Current is {Phase:BattlePhase.SiegeResult,Day:6,Friendly.Troops:1362} &&
                b.Current.Enemy.Units[1] is {Officer:89,X:16,Y:10},"Zhou Shan occupies fort");
            var report=b.ResolveSiege(rom);
            Check(report is {Outcome:DefenseOutcome.FortTaken,SurvivingCity:14,FriendlyLoss:138,NeedsRegroup:false}
                && report.RulerTrapped==trapped && report.Commander==(trapped ? 30 : 5),"isolated garrison");
            VerifyCheckpoint(s,rom,directory,"defense-isolated-"+seat,save);
            b.ConfirmIsolatedLoss();
            if(trapped)
            {
                Check(Succession.Read(s) is {Trapped:true,Previous:30,Cities:[14]} &&
                    s.Memory(0)[0x3c0+30*12]==94,"surrendered city, living former ruler");
                VerifyCheckpoint(s,rom,directory,"defense-trapped",save);
                b.ContinueSuccession();
                b.ContinueSuccession(14);
                b.ContinueSuccession(0);
                b.ContinueSuccession();
                b.ContinueSuccession();
            }
            ram=s.Memory(0);
            Check(s.Context==new PlayContext(PlayScene.Map,1,14) && ram[10*32]==3 &&
                ram[0xf17]==(trapped ? 130 : 26) && ram[14*32+17]==ram[0xf17] &&
                (ram[0x3cb+5*12]&3)==0 && ram[0x3c5+5*12]==10,"resume in Yuzhou");
            using(var order=new DomesticOrder(s,rom,Investment.Land,0))
                Check(order.Confirm().OrdersLeft==2,"order after isolation");
            AddEnd();
        }
        Console.WriteLine($"XUZHOU {Cartridge.Hash(endings.ToArray())}");
    }

    public static void SuccessionReplay(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-huang-duel.bwh")).Backup,"duel before succession");
        int turn=0;
        for(int i=0;i<40 && b.Current.Duel?.Step!=DuelStep.Defeat;i++)
        {
            if(b.Current.Duel?.Step==DuelStep.Choice && ++turn is 6 or 8) b.DuelCursor(Pad.Down);
            b.ContinueDuel();
        }
        Check(s.Frame==230212 && b.Current is {DefenderDuelLost:true,Duel.EnemyHealth:1},"Cao Cao falls");
        VerifyCheckpoint(s,rom,directory,"defense-cao-fallen",save);
        Check(b.ResolveLastStand(rom)==new DefenseReport(11,7,2,1000,1912,1,0,false,DefenseOutcome.CommanderLost)
            {Commander=131,RemainingOfficers=2},"surviving guards");
        VerifyCheckpoint(s,rom,directory,"defense-cao-lost",save);
        var loss=GameSave.Pack(s);
        foreach(int seat in new[]{10,14})
        {
            b.BeginRegroup(rom);
            b.ChooseRegroup(1);
            b.ToggleRegroup(0);
            b.ToggleRegroup(1);
            b.DispatchRegroup(rom);
            b.ContinueSuccession();
            Check(Succession.Read(s).Cities is [10,14],"two available cities");
            b.ContinueSuccession(seat);
            b.ContinueSuccession(Succession.Read(s).Officers.Length-1);
            b.ContinueSuccession();
            Check(Succession.Read(s).Candidate==(seat==10 ? 30 : 26),"seat determines the roster");
            b.ContinueSuccession();
            Check(s.Context==new PlayContext(PlayScene.Defense,1,10) && b.Current is
                {Phase:BattlePhase.Arrival,Friendly.Troops:1500} &&
                b.Current.Friendly.Units[0].Officer==(seat==10 ? 30 : 5),"immediate attack on Xuzhou");
            VerifyCheckpoint(s,rom,directory,"defense-heir-attack-"+seat,save);
            GameSave.Load(s,rom,loss);
        }
        b.BeginRegroup(rom);
        Check(Regroup.Read(s) is {NeedsSuccessor:true,CommanderPending:false,Officers.Count:2},"no commander to move");
        b.ChooseRegroup(0);
        b.ToggleRegroup(0);
        b.ToggleRegroup(1);
        b.DispatchRegroup(rom);
        Check(s.Frame==232672 && Succession.Read(s) is {Stage:SuccessionStage.Loss,Previous:131,Cities:[14]},
            "succession after evacuation");
        VerifyCheckpoint(s,rom,directory,"defense-heir",save);
        // Changing the ruler moves officer references. Equipment stays on each record.
        static byte[] Gear(byte[] ram)=>Enumerable.Range(0,237).Select(id=>ram[0x3ca+id*12]).ToArray();
        var beforeElection=Gear(s.Memory(0));
        b.ContinueSuccession();
        b.ContinueSuccession(14);
        Check(Succession.Read(s) is {Stage:SuccessionStage.Officer,Seat:14,Officers.Length:6},"Yuzhou roster");
        Check(Succession.Read(s).Officers.Select(o=>Officer.NameOf(o.Id)).SequenceEqual(
            new[]{"曹仁","夏侯渊","曹洪","乐进","于禁","夏侯惇"}),"candidate names");
        VerifyCheckpoint(s,rom,directory,"defense-candidates",save);
        var roster=GameSave.Pack(s);
        b.ContinueSuccession(0);
        Check(Succession.Read(s).Candidate==130,"first candidate");
        b.ContinueSuccession(back:true);
        b.ContinueSuccession(back:true);
        Check(Succession.Read(s).Stage==SuccessionStage.City,"back to city");
        GameSave.Load(s,rom,roster);
        b.ContinueSuccession(4);
        Check(Succession.Read(s) is {Stage:SuccessionStage.Confirm,Candidate:5},"nominate Yu Jin");
        VerifyCheckpoint(s,rom,directory,"defense-nominee",save);
        b.ContinueSuccession();
        Check(Succession.Read(s) is {Stage:SuccessionStage.Elected,Candidate:5},"elect Yu Jin");
        VerifyCheckpoint(s,rom,directory,"defense-elected",save);
        Check(beforeElection.AsSpan().SequenceEqual(Gear(s.Memory(0))),"equipment through succession");
        b.ContinueSuccession();
        var ram=s.Memory(0);
        Check(s.Context==new PlayContext(PlayScene.Map,1,14) && ram[0xf17]==5 && ram[0xf18]==14 &&
            ram[14*32+17]==5 && ram[11*32]==3,"resume with Yu Jin");
        using(var order=new DomesticOrder(s,rom,Investment.Land,0))
            Check(order.Confirm().OrdersLeft==2,"first order under Yu Jin");
        Console.WriteLine($"SUCCESSION {Cartridge.Hash(s.Memory().Concat(s.Memory(0)).ToArray())}");
    }

    public static void Counterattack(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-disengage.bwh")).Backup,"before counterattack");
        b.AcknowledgeWithdrawal();
        b.AcknowledgeEnemyRetreat();
        b.PointAt(12,10);
        b.Select();
        b.StartMove();
        for(int i=0;i<3;i++) b.Nudge(Pad.Right);
        Check(b.FinishMove() is {CursorX:15,CursorY:10,Mobility:17},"approach Huang Gai");
        b.PointAt(15,10);
        b.Select();
        b.Aim();
        b.PointAt(16,10);
        b.Engage();
        Check(b.EnterFormation() is {ActiveSlot:0,EnemySlot:10,Mobility:15} && s.Frame==201742,
            "Cao Cao counterattacks");
        var formation=GameSave.Pack(s);
        var endings=new List<byte>();
        void Victory(int losses,long frame)
        {
            var report=b.RepelAttack();
            Check(report==new DefenseReport(11,7,2,losses,2000,0,1,false,DefenseOutcome.AttackerCommanderLost)
                {Commander=67,Growth=new(131,84,86)} && report.Held,"commander loss and growth");
            if(losses==631)
            {
                Check(s.Frame==213802,"post-clash report");
                VerifyCheckpoint(s,rom,directory,"defense-growth",save);
            }
            b.ConfirmDefense();
            var ram=s.Memory(0);
            var city=City.ReadOpening(rom,ram)[11];
            Check(s.Frame==frame && s.Context==new PlayContext(PlayScene.Map,1,11) &&
                Calendar.Read(ram)==new Calendar(191,11,1,3) && ram[0x3c1+12*131]==86 &&
                city is {Owner:1,Gold:897,Rice:756,Reserve:100,Officers:3} && city.Soldiers==2500-losses,
                "return to Yanzhou with growth");
            using(var order=new DomesticOrder(s,rom,Investment.Land,0))
                Check(order.Confirm().OrdersLeft==2,"resume after counterattack");
            endings.AddRange(s.Memory());
            endings.AddRange(s.Memory(0));
        }
        b.ConfirmFormation();
        for(int i=0;i<5;i++) b.FightRound();
        Check(s.Frame==213082 && b.Current is {Phase:BattlePhase.Fallen,AttackerDefeated:true,
            Clash:{FriendlyHealth:82,EnemyHealth:0}},"Huang Gai falls without a duel");
        VerifyCheckpoint(s,rom,directory,"defense-huang-fallen",save);
        Victory(631,214283);
        GameSave.Load(s,rom,formation);
        b.ChangeFormation(Pad.Right);
        b.ConfirmFormation();
        for(int i=0;i<7;i++) b.FightRound();
        Check(s.Frame==217912 && b.Current.Duel is {Step:DuelStep.Opening,FriendlyHealth:70,EnemyHealth:62},
            "Huang Gai opens the duel");
        VerifyCheckpoint(s,rom,directory,"defense-huang-duel",save);
        b.ContinueDuel();
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Impact,Damage:2,FriendlyHit:true,FriendlyHealth:68}
            && s.Frame==218392,"wait for the enemy to finish");
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Choice,Choice:0} && s.Frame==218872,"first player choice");
        var choice=GameSave.Pack(s);
        foreach(bool strong in new[]{false,true})
        {
            if(strong) GameSave.Load(s,rom,choice);
            for(int i=0;i<30 && b.Current.Duel?.Step!=DuelStep.Defeat;i++)
            {
                if(strong && b.Current.Duel is {Step:DuelStep.Choice,Choice:0}) b.DuelCursor(Pad.Down);
                b.ContinueDuel();
            }
            Check(s.Frame==(strong ? 224032 : 228472) && b.Current is {AttackerDefeated:true,
                Duel:{Step:DuelStep.Defeat,EnemyHealth:0}} && b.Current.Duel.FriendlyHealth==(strong ? 38 : 7),
                "Huang Gai loses the duel");
            Victory(990,strong ? 225232 : 229672);
        }
        Console.WriteLine($"COUNTER {Cartridge.Hash(endings.ToArray())}");
    }

    public static void Evacuate(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        void Deploy(bool guard)
        {
            Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-yanzhou.bwh")).Backup,"Yanzhou arrival");
            b.StartDeployment();
            if(!guard) b.PositionDefender(rom,8,6);
            b.Place();
            b.PositionDefender(rom,8,10);
            b.Place();
            b.PositionDefender(rom,8,13);
            Check(b.Place() is {Phase:BattlePhase.SelectUnit,Day:1,Friendly:{Gold:637,Rice:624,Troops:2500}}
                && s.Frame==(guard?186082:186112),"settle after deployment");
            for(int day=1;day<=6;day++)
            {
                Check(b.Select() is {ActiveSlot:0,Phase:BattlePhase.Command},"commander day "+day);
                b.PrepareEndDay();
                if(!guard && day==6) VerifyCheckpoint(s,rom,directory,"defense-exposed",save);
                Check(b.ConfirmEndDay().Day==day+1,"next day "+day);
            }
        }
        Deploy(true);
        Check(s.Frame==191122 && b.Current is {Phase:BattlePhase.Incoming,EnemySlot:11,IncomingTarget.Officer:131},
            "Cao Cao defends the fort");
        b.Respond();
        b.ConfirmFormation();
        for(int i=0;i<4;i++) b.FightRound();
        Check(s.Frame==200182 && b.Current is {Phase:BattlePhase.Withdrawal,EnemyWithdrawing:true,
            Clash:{FriendlyHealth:82,EnemyHealth:80}},"enemy disengages");
        VerifyCheckpoint(s,rom,directory,"defense-disengage",save);
        Check(b.AcknowledgeWithdrawal() is {Phase:BattlePhase.EnemyRetreat,EnemyRetreatCity:16,EnemySlot:11} &&
            b.Current.Enemy.Units[1] is {Officer:163,Troops:0},"enemy leaves the siege");
        Check(b.AcknowledgeEnemyRetreat() is {Phase:BattlePhase.SelectUnit,Day:7,Mobility:32,Friendly.Troops:2484,
            Enemy.Troops:1000} && s.Frame==200632,"retain the fort");
        var held=s.Memory().Concat(s.Memory(0)).ToArray();

        Deploy(false);
        Check(s.Frame==191152 && b.Current is {Phase:BattlePhase.SiegeResult,Friendly.Rice:564,Enemy.Rice:192} &&
            b.Current.Enemy.Units[1] is {Officer:163,X:12,Y:10},"unguarded fort");
        Check(b.ResolveSiege(rom)==new DefenseReport(11,7,2,0,0,0,0,false,DefenseOutcome.FortTaken)
            {Commander=131,RemainingOfficers=3},"evacuation report");
        VerifyCheckpoint(s,rom,directory,"defense-evacuate",save);
        bool refused=false;
        try { b.ConfirmLastStand(rom); }
        catch(InvalidOperationException) { refused=true; }
        Check(refused && s.Frame==191392,"cannot skip evacuation");
        b.BeginRegroup(rom);
        var group=Regroup.Read(s);
        Check(s.Frame==191872 && group is {CommanderPending:true,Choosing:true,Capacity:0} &&
            group.Officers.Select(o=>o.Id).SequenceEqual(new byte[]{131,5,30}) &&
            group.Routes.SequenceEqual(new RetreatDestination[]{new(14,4,false),new(10,0,true)}),"all defenders");
        VerifyCheckpoint(s,rom,directory,"defense-all-guards",save);
        var menu=GameSave.Pack(s);
        b.ChooseRegroup(2);
        Check(!Regroup.Read(s).CanToggle(0) && Regroup.Read(s).CanToggle(1),"ruler cannot disperse");
        b.ToggleRegroup(1);
        b.ChangeRegroup(rom);
        Check(Regroup.Read(s) is {Choosing:true,CommanderPending:true,Officers.Count:3},"cancel dispersal");

        void Send(int route,params int[] indices)
        {
            b.ChooseRegroup(route);
            foreach(int index in indices) b.ToggleRegroup(index);
            b.DispatchRegroup(rom);
        }
        GameSave.Load(s,rom,menu);
        Send(0,0);
        Check(Regroup.Read(s) is {Home:14,CommanderPending:false,Officers.Count:2} &&
            City.ReadOpening(rom,s.Memory(0))[14] is {Officers:5,Gold:634,Rice:522},"ruler before guards");
        VerifyCheckpoint(s,rom,directory,"defense-chief-first",save);
        Send(0,0,1);
        Check(City.ReadOpening(rom,s.Memory(0))[14] is {Officers:7,Gold:1271,Rice:1086,Soldiers:5800},
            "transfer supplies at the end");
        GameSave.Load(s,rom,menu);
        Send(1,1);
        Check(Regroup.Read(s) is {CommanderPending:true,Officers.Count:2} &&
            DomesticOrder.Officers(s.Memory(0),10).Single() is {Id:5,Troops:700},"guard before ruler");
        VerifyCheckpoint(s,rom,directory,"defense-chief-last",save);
        Send(0,0,1);
        var cities=City.ReadOpening(rom,s.Memory(0));
        Check(s.Frame==195172 && s.Context==new PlayContext(PlayScene.Map,1,14) &&
            cities[10] is {Owner:1,Gold:739,Rice:1003,Soldiers:700} &&
            cities[14] is {Owner:1,Gold:1271,Rice:1086,Soldiers:5100},"supplies follow the ruler");
        var split=s.Memory().Concat(s.Memory(0)).ToArray();
        GameSave.Load(s,rom,menu);
        Send(1,0,1,2);
        Check(s.Context==new PlayContext(PlayScene.Map,1,10) &&
            City.ReadOpening(rom,s.Memory(0))[10] is {Owner:1,Gold:1376,Rice:1567,Soldiers:2500},"move to Xuzhou");
        GameSave.Load(s,rom,menu);
        Send(0,0,1,2);
        cities=City.ReadOpening(rom,s.Memory(0));
        Check(s.Frame==193942 && s.Context==new PlayContext(PlayScene.Map,1,14) &&
            Calendar.Read(s.Memory(0))==new Calendar(191,11,1,3) &&
            cities[11] is {Owner:2,Gold:260,Rice:192,Soldiers:2000} &&
            cities[14] is {Owner:1,Gold:1271,Rice:1086,Soldiers:5800,Officers:7},"move to Yuzhou");
        using(var order=new DomesticOrder(s,rom,Investment.Land,0))
            Check(order.Confirm().OrdersLeft==2,"resume after evacuation");
        Console.WriteLine($"EVACUATE {Cartridge.Hash(held.Concat(split).Concat(s.Memory()).Concat(s.Memory(0)).ToArray())}");
    }

    public static void Routes(NesSession s,byte[] rom,string directory,bool save)
    {
        var invasion=Path.Combine(directory,"defense-yanzhou.bwh");
        if(save)
        {
            var flow=new Opening(s);
            flow.NewGame();
            flow.Select(1);
            flow.Confirm();
            flow.Browse(11);
            for(int i=0;i<39;i++)
            {
                if(s.Context.Scene==PlayScene.CityReport) { CityReport.Continue(s); continue; }
                using var order=new RecordOrder(s,rom);
                order.Confirm(true);
            }
            GameSave.Write(s,invasion);
        }
        else Check(!GameSave.Read(s,rom,invasion).Backup,"Yanzhou invasion");
        var b=new BattleController(s);
        Check(s.Frame==184672 && s.Context==new PlayContext(PlayScene.Defense,1,11) &&
            Calendar.Read(s.Memory(0))==new Calendar(191,11,2,7) &&
            b.Current is {Phase:BattlePhase.Arrival,Enemy:{City:16,Troops:2000},Friendly.Troops:2500},"Yanzhou");
        b.StartDeployment();
        b.Place();
        b.Place();
        Check(b.Place().Phase==BattlePhase.SelectUnit && s.Frame==185452,"Yanzhou control");
        var defense=GameSave.Pack(s);
        Check(b.Select().ActiveSlot==0,"commander first input");
        var commander=Commander(s,rom,directory,save,b);
        GameSave.Load(s,rom,defense);
        b.PointAt(16,9);
        Check(b.Select().ActiveSlot==1,"select Yu Jin");
        var choice=b.OpenRetreatRoutes(rom);
        Check(choice.RetreatIndex==0 && choice.RetreatChoices.SequenceEqual(
            new RetreatDestination[]{new(14,4,false),new(10,0,true)}),"Yuzhou or Xuzhou");
        VerifyCheckpoint(s,rom,directory,"defense-routes",save);
        var menu=GameSave.Pack(s);
        Check(b.CancelRetreat().Phase==BattlePhase.SelectUnit,"cancel destination");
        GameSave.Load(s,rom,menu);
        b.PointRetreat(1);
        Check(b.PointRetreat(0).RetreatIndex==0,"change destination");
        b.ReviewRetreat();
        Check(b.CancelRetreat().Friendly.Troops==2500,"cancel withdrawal");
        foreach(int index in new[]{0,1})
        {
            GameSave.Load(s,rom,menu);
            b.PointRetreat(index);
            Check(b.ReviewRetreat().RetreatIndex==index,"verify destination");
            var confirm=GameSave.Pack(s);
            var result=b.WithdrawDefender(rom);
            Check(result.Id==(index==0?14:10) && result.Owner==1 && result.Officers==(index==0?5:1) &&
                DomesticOrder.Officers(s.Memory(0),result.Id).Last() is {Id:5,Troops:700} &&
                b.Current is {Day:1,Phase:BattlePhase.SelectUnit,Friendly.Troops:1800,Mobility:20} &&
                b.Current.Friendly.Units[1] is {Slot:2,Officer:30,Troops:800},"withdraw to "+result.Name);
            var work=s.Memory();
            var data=s.Memory(0);
            GameSave.Load(s,rom,confirm);
            b.WithdrawDefender(rom);
            Check(data.AsSpan().SequenceEqual(s.Memory(0)) && work.AsSpan().SequenceEqual(s.Memory()),"replay withdrawal");
            b.PointAt(16,12);
            Check(b.Select().ActiveSlot==2,"select remaining unit");
        }
        var deputy=s.Memory().Concat(s.Memory(0)).ToArray();
        GameSave.Load(s,rom,defense);
        foreach(int y in new[]{9,12})
        {
            b.PointAt(16,y);
            b.Select();
            b.OpenRetreatRoutes(rom);
            b.ReviewRetreat(0);
            b.WithdrawDefender(rom);
        }
        b.PointAt(12,10);
        Check(b.Select() is {ActiveSlot:0,Friendly.Units.Count:1},"only the commander remains");
        b.OpenRetreatRoutes(rom);
        b.ReviewRetreat(0);
        Check(b.WithdrawCommander(rom).RemainingOfficers==0,"no additional orders for the last officer");
        b.BeginRegroup(rom);
        Check(s.Context==new PlayContext(PlayScene.Map,1,14) &&
            City.ReadOpening(rom,s.Memory(0))[14] is {Officers:7,Soldiers:5800},"commander leaves last");
        Console.WriteLine($"ROUTES {Cartridge.Hash(commander.Concat(deputy).Concat(s.Memory()).Concat(s.Memory(0)).ToArray())}");
    }

    static byte[] Commander(NesSession s,byte[] rom,string directory,bool save,BattleController b)
    {
        b.OpenRetreatRoutes(rom);
        var routes=GameSave.Pack(s);
        b.ReviewRetreat(1);
        Check(b.WithdrawCommander(rom) is {Commander:131,Destination:10},"commander to neutral city");
        b.BeginRegroup(rom);
        Check(Regroup.Read(s).Routes[1]==new RetreatDestination(10,1,false),"Xuzhou belongs to Cao Cao");
        GameSave.Load(s,rom,routes);
        b.ReviewRetreat(0);
        Check(b.WithdrawCommander(rom) is {Commander:131,Destination:14,RemainingOfficers:2,FriendlyLoss:0,EnemyLoss:0,
            Outcome:DefenseOutcome.Withdrawal},"commander to Yuzhou");
        VerifyCheckpoint(s,rom,directory,"defense-withdrawal",save);
        b.BeginRegroup(rom);
        VerifyCheckpoint(s,rom,directory,"defense-regroup",save);
        var menu=GameSave.Pack(s);
        var group=Regroup.Read(s);
        Check(group.Choosing && group.Routes.SequenceEqual(new RetreatDestination[]{new(14,5,false),new(10,0,true)}) &&
            group.Officers.Select(o=>(int)o.Id).SequenceEqual([5,30]),"unassigned guards");
        b.ChooseRegroup(1);
        b.ToggleRegroup(1);
        Check(Regroup.Read(s).Marked.SequenceEqual([1]),"select Xiahou Dun alone");
        b.ToggleRegroup(1);
        Check(Regroup.Read(s).Marked.Count==0,"unmark");
        b.ToggleRegroup(0);
        b.ChangeRegroup(rom);
        Check(Regroup.Read(s).Choosing && s.Memory(0)[320]==7,"change destination without occupying");
        foreach(var (delay,location) in new[]{(0,14),(1,11),(60,16)})
        {
            GameSave.Load(s,rom,menu);
            b.ChooseRegroup(2);
            b.ToggleRegroup(0);
            new Opening(s).Advance(delay);
            b.DispatchRegroup(rom);
            Check(s.Memory(0)[0x401]==location && s.Memory(0)[0x407]==0x18 &&
                Regroup.Read(s).Officers.Single().Id==30,"dispersal with delay "+delay);
        }
        GameSave.Load(s,rom,menu);
        b.ChooseRegroup(0);
        b.ToggleRegroup(0);
        VerifyCheckpoint(s,rom,directory,"defense-marked",save);
        var marked=GameSave.Pack(s);
        b.DispatchRegroup(rom);
        Check(Regroup.Read(s) is {Choosing:true,Officers.Count:1} &&
            DomesticOrder.Officers(s.Memory(0),14).Last() is {Id:5,Troops:700},"first batch");
        b.ChooseRegroup(1);
        b.ToggleRegroup(0);
        b.DispatchRegroup(rom);
        Check(s.Context==new PlayContext(PlayScene.Defense,1,10) &&
            b.Current is {Phase:BattlePhase.Arrival,Friendly.Troops:800} &&
            b.Current.Friendly.Units.Single().Officer==30,"second batch and Xuzhou invasion");
        var second=s.Memory().Concat(s.Memory(0)).ToArray();
        GameSave.Load(s,rom,marked);
        b.ToggleRegroup(1);
        b.DispatchRegroup(rom);
        var ram=s.Memory(0);
        Check(s.Context==new PlayContext(PlayScene.Map,1,14) && ram[352]==3 && ram[448]==2 &&
            City.ReadOpening(rom,ram)[14] is {Gold:1271,Rice:1146,Soldiers:5800,Reserve:100} &&
            Calendar.Read(ram)==new Calendar(191,11,1,3) && DomesticOrder.Officers(ram,14).Length==7,
            "return to Yuzhou");
        using var order=new DomesticOrder(s,rom,Investment.Land,0);
        Check(order.Confirm().OrdersLeft==2,"rule after losing a city");
        return second.Concat(s.Memory()).Concat(s.Memory(0)).ToArray();
    }

    public static void Run(NesSession s,byte[] rom,string directory,bool save)
    {
        var file=Path.Combine(directory,"defense-check.bwh");
        var b=new BattleController(s);
        if(save)
        {
            Check(!GameSave.Read(s,rom,Path.Combine(directory,"defense-month.bwh")).Backup,"month checkpoint");
            Arrive(s,rom);
            Check(b.StartDeployment() is {ActiveSlot:0,CursorX:21,CursorY:9},"first");
            var before=GameSave.Pack(s);
            foreach(var (key,x,y) in new[]{(Pad.Left,17,9),(Pad.Right,25,9),(Pad.Up,21,5),(Pad.Down,21,13)})
            {
                GameSave.Load(s,rom,before);
                for(int step=0;step<4;step++) b.Nudge(key);
                var frame=s.Frame;
                try { b.Nudge(key); throw new InvalidDataException("Crossed a deployment boundary"); }
                catch(InvalidOperationException) {}
                Check(s.Frame==frame && b.Current.CursorX==x && b.Current.CursorY==y,"blocked move");
            }
            GameSave.Load(s,rom,before);
            for(int step=0;step<4;step++) b.Nudge(Pad.Right);
            b.Nudge(Pad.Down);
            Check(b.Place() is {ActiveSlot:1,CursorX:21,CursorY:9},"reuse vacated point");
            GameSave.Load(s,rom,before);
            Check(b.Place() is {ActiveSlot:1,CursorX:25,CursorY:10},"second");
            GameSave.Write(s,file);
        }
        else Check(!GameSave.Read(s,rom,file).Backup,"deployment checkpoint");
        Check(b.Current is {ActiveSlot:1,Defending:true,Phase:BattlePhase.Deployment},"restore");
        Check(b.Place() is {ActiveSlot:2,CursorX:24,CursorY:8},"third");
        Check(b.Place() is {Phase:BattlePhase.EnemyTactic,EnemySlot:13,EnemyTurn:true},"first attack");
        for(int i=0;i<2;i++)
        {
            var result=b.ContinueEnemyTactic();
            Check(result.EnemyEffect==new EnemyTacticResult(0,i==1,i==0?123:0) &&
                result.EnemyTacticTarget is {Officer:38,Troops:507} &&
                result.EnemyTacticTarget==result.Friendly.Units[1],"fire result");
            b.ContinueEnemyTactic();
        }
        Check(b.Current is {Day:1,EnemyTurn:false,Phase:BattlePhase.SelectUnit,Mobility:16},"defender control");
        var firstTurn=GameSave.Pack(s);
        b.Select();
        b.StartMove();
        Check(b.Nudge(Pad.Right) is {CursorX:22,CursorY:9,Mobility:14},"defender movement");
        Check(b.UndoStep() is {CursorX:21,CursorY:9,Mobility:16},"undo defender movement");
        b.Nudge(Pad.Right);
        Check(b.FinishMove().Friendly.Units[0] is {X:22,Y:9},"confirm defender movement");
        GameSave.Load(s,rom,firstTurn);
        Check(b.Select().ActiveSlot==0,"select defender");
        b.PrepareEndDay();
        Check(b.ConfirmEndDay() is {Day:2,EnemyTurn:true,Phase:BattlePhase.EnemyTactic,
            Friendly:{Troops:1767,Rice:1202},Enemy:{Troops:4000,Rice:464}},"first daily rice deduction");
        foreach(int damage in new[]{80,0,0})
        {
            Check(b.ContinueEnemyTactic().EnemyEffect==new EnemyTacticResult(0,damage==0,damage),"day two fire");
            b.ContinueEnemyTactic();
        }
        Check(b.Current is {Day:2,EnemyTurn:false,Phase:BattlePhase.SelectUnit,Mobility:26} &&
            b.Current.Friendly.Units[1].Troops==427,"day two defender control");
        for(int day=3;day<=4;day++)
        {
            b.Select();
            b.PrepareEndDay();
            var next=b.ConfirmEndDay();
            Check(next.Day==day && next.Friendly.Troops==1687 && next.Friendly.Rice==(day==3?1196:1190) &&
                next.Enemy.Rice==(day==3?448:432),"daily rice after fire");
            for(int i=0;i<(day==3?3:1);i++)
            {
                Check(b.ContinueEnemyTactic().EnemyEffect is {Failed:true},"failed fire");
                b.ContinueEnemyTactic();
            }
        }
        Check(b.Current is {Phase:BattlePhase.Incoming,EnemySlot:12,Mobility:17,IncomingTarget:{Slot:1,Officer:38}},"incoming attack");
        Check(b.Respond() is {Phase:BattlePhase.Formation,ActiveSlot:1,EnemySlot:12},"Guan Yu defends");
        b.ConfirmFormation();
        var orders=GameSave.Pack(s);
        b.ChangeOrder(Pad.Left);
        Check(b.FightRound().Phase==BattlePhase.Withdrawal,"withdraw");
        Check(b.AcknowledgeWithdrawal().Phase==BattlePhase.Injury,"injury");
        Check(b.ReturnToField() is {Day:4,Phase:BattlePhase.EnemyTactic,EnemySlot:13,Mobility:11},"after clash");
        var after=s.Memory();
        var ram=s.Memory(0);
        GameSave.Load(s,rom,orders);
        b.ChangeOrder(Pad.Left);
        b.FightRound();
        b.AcknowledgeWithdrawal();
        b.ReturnToField();
        Check(after.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"replay defense orders");
        GameSave.Load(s,rom,orders);
        for(int i=0;i<3;i++) Check(b.FightRound().Phase==BattlePhase.Orders,"responding orders");
        Check(b.FightRound() is {EnemyTurn:true,ActiveSlot:1,EnemySlot:12,
            Duel:{Step:DuelStep.Opening,FriendlyHealth:49,EnemyHealth:80}},"responding duel");
        b.ContinueDuel();
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Choice,Choice:0},"Guan Yu command");
        var choice=GameSave.Pack(s);
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Impact,FriendlyHit:false,Damage:12,EnemyHealth:68},"Guan Yu attacks");
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Impact,FriendlyHit:true,Damage:21,FriendlyHealth:28},"counter");
        for(int i=0;i<8;i++) b.ContinueDuel();
        Check(b.Current.Duel is {Step:DuelStep.Defeat,FriendlyHealth:0,EnemyHealth:45},"duel loss");
        Check(b.ContinueDuel() is {Phase:BattlePhase.Incoming,Day:4,EnemySlot:11,Mobility:10,Friendly.Troops:1260} &&
            b.Current.Friendly.Units.Select(u=>u.Slot).SequenceEqual([0,2]),"another attack after loss");
        after=s.Memory();
        ram=s.Memory(0);
        GameSave.Load(s,rom,choice);
        for(int i=0;i<11;i++) b.ContinueDuel();
        Check(after.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"duel replay");
        Check(b.Respond() is {Phase:BattlePhase.Formation,ActiveSlot:0,EnemySlot:11},"commander responds");
        b.ConfirmFormation();
        for(int i=0;i<4;i++) b.FightRound();
        Check(b.Current.Duel is {Step:DuelStep.Opening,EnemyActing:true,FriendlyHealth:51,EnemyHealth:51},"enemy opens");
        b.ContinueDuel();
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Impact,Damage:10,FriendlyHit:true,FriendlyHealth:41} &&
            s.Frame==382440,"enemy first strike");
        Check(b.ContinueDuel().Duel is {Step:DuelStep.Choice,RulerCannotSurrender:true},"current ruler");
        var rulerChoice=GameSave.Pack(s);
        b.DuelCursor(Pad.Down);
        b.DuelCursor(Pad.Right);
        var denied=s.Frame;
        try { b.ContinueDuel(); throw new InvalidDataException("Ruler surrendered"); }
        catch(InvalidOperationException) {}
        Check(s.Frame==denied && b.Current.Duel is {Step:DuelStep.Choice,Choice:3},"ruler cannot surrender");
        Check(b.DuelCursor(Pad.Left).Duel?.Choice==2,"choose another order");
        GameSave.Load(s,rom,rulerChoice);
        for(int i=0;i<23;i++) b.ContinueDuel();
        Check(b.Current.Duel is {Step:DuelStep.Defeat,FriendlyHealth:21,EnemyHealth:0},"Shen Pei defeated");
        Check(b.ContinueDuel() is {Phase:BattlePhase.EnemyRetreat,EnemySlot:12,EnemyRetreatCity:4,Enemy.Troops:2153},
            "Ma Yan retreat");
        var retreat=GameSave.Pack(s);
        Check(b.AcknowledgeEnemyRetreat() is {Phase:BattlePhase.SelectUnit,Day:4,Enemy.Troops:2000,Friendly.Troops:1055}
            && b.Current.Enemy.Units.Select(u=>u.Slot).SequenceEqual([10,13]) &&
            DomesticOrder.Officers(s.Memory(0),4).Any(o=>o.Id==174 && o.Troops==153),"retreat and sparse slots");
        after=s.Memory();
        ram=s.Memory(0);
        GameSave.Load(s,rom,retreat);
        b.AcknowledgeEnemyRetreat();
        Check(after.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"replay enemy retreat");
        b.Select();
        b.PrepareEndDay();
        Check(b.ConfirmEndDay() is {Day:5,Phase:BattlePhase.SelectUnit,
            Enemy:{Troops:2000,Rice:424},Friendly:{Troops:1055,Rice:1186}},"fifth day rice after retreat");
        for(int day=6;day<=24;day++)
        {
            if(day==24)
            {
                var branch=GameSave.Pack(s);
                CheckSiege(s,rom,directory,save);
                GameSave.Load(s,rom,branch);
            }
            b.Select();
            b.PrepareEndDay();
            Check(b.ConfirmEndDay().Day==day,"holding Bingzhou day "+day);
            for(int attack=0;attack<6 && b.Current.Phase==BattlePhase.EnemyTactic;attack++)
            {
                var hit=b.ContinueEnemyTactic();
                if(day==9 && attack==1)
                    Check(hit.EnemyEffect==new EnemyTacticResult(5,true,0),"failed arrow");
                if(day==10 && attack==1)
                    Check(hit.EnemyEffect==new EnemyTacticResult(5,false,169) &&
                        hit.Friendly.Rice==1000 && hit.Friendly.Troops==764,"arrow burns rice");
                b.ContinueEnemyTactic();
            }
            if(day<24) Check(b.Current.Phase==BattlePhase.SelectUnit,"control on day "+day);
        }
        Check(b.Current is {Phase:BattlePhase.Incoming,EnemySlot:10,IncomingTarget.Officer:222,Friendly.Troops:425}
            && b.Current.Friendly.Units[1] is {Officer:153,Troops:0},"commanders meet");
        b.Respond();
        b.ConfirmFormation();
        b.FightRound();
        Check(b.FightRound() is {Phase:BattlePhase.Fallen,ActiveSlot:0,Clash.FriendlyHealth:0},"commander falls");
        VerifyCheckpoint(s,rom,directory,"defense-fallen",save);
        var report=b.ResolveLastStand(rom);
        Check(report==new DefenseReport(2,24,3,1890,2111,2,1,false,DefenseOutcome.CommanderLost),"Bingzhou report");
        var reportSave=GameSave.Pack(s);
        Check(b.ConfirmLastStand(rom)==(report with {Eliminated=true}),"last stronghold lost");
        Check(City.ReadOpening(rom,s.Memory(0))[2] is {Owner:3,Gold:1435,Rice:1248,Soldiers:1736,Population:16000} &&
            s.Memory(0)[0xf27]==255 && s.Frame==439110,"captured city");
        after=s.Memory();
        ram=s.Memory(0);
        var end=GameSave.Pack(s);
        GameSave.Load(s,rom,reportSave);
        b.ConfirmLastStand(rom);
        Check(after.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"replay last stand");
        GameSave.Load(s,rom,end);
        Check(DefenseReport.Read(s).Eliminated,"load end");
        Console.WriteLine($"DEFENSE {Cartridge.Hash(s.Memory().Concat(s.Memory(0)).ToArray())}");
    }

    static void CheckSiege(NesSession s,byte[] rom,string directory,bool save)
    {
        var b=new BattleController(s);
        Check(s.Frame==432810 && b.Select().ActiveSlot==0,"day 23 commander");
        b.StartMove();
        for(int i=0;i<6;i++) b.Nudge(Pad.Left);
        Check(b.FinishMove() is {CursorX:15,CursorY:9,Mobility:14},"move west");
        for(int day=24;day<=30;day++)
        {
            b.Select();
            b.PrepareEndDay();
            b.ConfirmEndDay();
            for(int i=0;i<6 && b.Current.Phase==BattlePhase.EnemyTactic;i++)
            {
                b.ContinueEnemyTactic();
                b.ContinueEnemyTactic();
            }
            Check(b.Current.Phase==BattlePhase.SelectUnit && b.Current.Day==day,"defend until day "+day);
        }
        b.Select();
        b.PrepareEndDay();
        VerifyCheckpoint(s,rom,directory,"defense-final-day",save);
        Check(b.ConfirmEndDay() is {Phase:BattlePhase.SiegeResult,Day:31,Friendly.Troops:176,Enemy.Rice:224},
            "attacker runs out of time");
        var report=b.ResolveSiege(rom);
        Check(report==new DefenseReport(2,31,3,1714,1847,1,1,false,DefenseOutcome.TimeLimit),"successful defense report");
        VerifyCheckpoint(s,rom,directory,"defense-held",save);
        var held=GameSave.Pack(s);
        // Timing controls for the native simulation only. The HD report itself is paused.
        foreach(int delay in new[]{60,240})
        {
            new Opening(s).Advance(delay);
            Check(DefenseReport.Read(s)==report,"report remains pending");
            VerifyCheckpoint(s,rom,directory,"defense-wait"+delay,save);
            b.ConfirmDefense();
            if(delay==60)
            {
                Check(CityReport.Read(s)==new CityReport(2,1,null),"unrest after defense");
                CityReport.Continue(s);
                Check(CityReport.Read(s)==new CityReport(2,1,222),"governor after defense");
                CityReport.Continue(s);
            }
            var data=s.Memory(0);
            var city=City.ReadOpening(rom,data)[2];
            Check(s.Context==new PlayContext(PlayScene.Map,0,2) && Calendar.Read(data)==new Calendar(194,6,0,3) &&
                city is {Owner:0,Gold:1038,Rice:829,Soldiers:176,Reserve:100,Officers:2} &&
                city.Population==(delay==60?16700:17800) &&
                DomesticOrder.Officers(data,2).Select(o=>o.Id).SequenceEqual(new byte[]{222,153}),"Bingzhou in June");
            using(var order=new DomesticOrder(s,rom,Investment.Land,0))
            {
                var receipt=order.Confirm();
                Check(receipt is {OrdersLeft:2,After.Land:42,After.Control:46} &&
                    receipt.Gold==(delay==60?20:16),"resume city orders");
            }
            GameSave.Load(s,rom,held);
        }
        b.ConfirmDefense();
        Check(b.Current is {Phase:BattlePhase.Arrival,Defending:true,Day:1,
            Friendly:{City:2,Troops:176,Gold:1038,Rice:829},Enemy:{City:4,Troops:2000,Gold:184,Rice:240}} &&
            s.Frame==450780 && Calendar.Read(s.Memory(0))==new Calendar(194,5,3,4),"renewed siege");
        var work=s.Memory();
        var ram=s.Memory(0);
        GameSave.Load(s,rom,held);
        Check(DefenseReport.Read(s)==report,"load held report");
        b.ConfirmDefense();
        Check(work.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"replay renewed siege");
        Check(b.StartDeployment() is {ActiveSlot:0,CursorX:21,CursorY:9} &&
            b.Place().ActiveSlot==1 && b.Place() is {Phase:BattlePhase.SelectUnit,Day:1},"second deployment");
        var fort=GameSave.Pack(s);
        void EndDay() { b.Select(); b.PrepareEndDay(); b.ConfirmEndDay(); }
        EndDay();
        EndDay();
        Check(b.Current is {Phase:BattlePhase.Incoming,Day:3,EnemySlot:11,IncomingTarget.Officer:222},
            "defend the fort");
        GameSave.Load(s,rom,fort);
        b.Select();
        b.StartMove();
        for(int i=0;i<6;i++) b.Nudge(Pad.Left);
        b.FinishMove();
        EndDay();
        EndDay();
        Check(b.Current is {Phase:BattlePhase.SiegeResult,Day:3,Enemy:{Troops:2000,Rice:224},
            Friendly:{Troops:176,Rice:829}} &&
            b.Current.Enemy.Units[1] is {Officer:167,X:21,Y:9},"Tian Feng took the fort");
        report=b.ResolveSiege(rom);
        Check(report==new DefenseReport(2,3,3,0,0,0,0,false,DefenseOutcome.FortTaken),"lost without casualties");
        VerifyCheckpoint(s,rom,directory,"defense-fort",save);
        var captured=GameSave.Pack(s);
        Check(b.ConfirmLastStand(rom)==report with {Eliminated=true} &&
            City.ReadOpening(rom,s.Memory(0))[2] is {Owner:3,Gold:1222,Rice:1053,Soldiers:2000,Population:14200},
            "fort lost");
        work=s.Memory();
        ram=s.Memory(0);
        GameSave.Load(s,rom,captured);
        b.ConfirmLastStand(rom);
        Check(work.AsSpan().SequenceEqual(s.Memory()) && ram.AsSpan().SequenceEqual(s.Memory(0)),"replay fort loss");
    }
}
