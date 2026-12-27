using System.Buffers.Binary;

namespace BawangHD;

/// <summary>Prepare a sortie through the cartridge menus. The caller supplies city roster row indices.</summary>
public sealed class ExpeditionOrder : CityOrder
{
    public City Target { get; }
    public int Gold { get; }
    public int Rice { get; }
    public int Troops { get; }
    public byte Commander { get; }
    public bool AllMarch=>remaining.Length==0;
    public byte? Governor=>AllMarch?null:remaining[0];
    public int GarrisonTroops=>Source.Soldiers-Troops;
    public bool Unopposed=>Target.Owner<0;
    internal static int Stored(int stock,int supplies)=>Math.Min(stock+supplies,9999);
    public int StoredGold=>Stored(Target.Gold,Gold);
    public int StoredRice=>Stored(Target.Rice,Rice);
    readonly byte[] army;
    readonly byte[] defenders;
    readonly byte[] remaining;

    static byte[] Ids(byte[] ram,City city)=>DomesticOrder.Officers(ram,city.Id).Select(o=>o.Id).ToArray();
    static int Word(byte[] ram,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(ram.AsSpan(offset));

    // 19:B879 compacts the roster. B8AC writes neutral ownership when it is empty.
    internal static bool OriginMatches(byte[] ram,int city,int faction)=>
        (uint)city<30 && (uint)faction<7 && (ram[city*32]==faction ||
            ram[city*32]==7 && ram.AsSpan(city*32+17,10).IndexOfAnyExcept((byte)255)<0);

    internal static byte[] Garrison(byte[] roster,byte[] army)=>roster.Except(army).ToArray();

    // 1B:AF42-AF7C also checks the high nibble for vacant territory (owner 7).
    public static bool CanTarget(ReadOnlySpan<byte> rom,byte[] ram,City source,City target)
    {
        if(source.Owner<0 || source.Owner==target.Owner || !City.Adjacent(rom,source.Id,target.Id)) return false;
        int faction=ram[source.Id*32],other=ram[target.Id*32];
        return faction<7 && other<=7 && ((ram[0xf0b+8*faction+other/2]>>(4*(other&1)))&15)==0;
    }

    public ExpeditionOrder(NesSession session,byte[] rom,int target,int[] rows,int commanderRow,
                           int gold,int rice) : base(session,rom)
    {
        try
        {
            if (target is <0 or >=30) throw new ArgumentOutOfRangeException(nameof(target));
            var ram=session.Memory(0);
            Target=City.ReadOpening(rom,ram)[target];
            if(!CanTarget(rom,ram,before,Target))
                throw new InvalidOperationException("请选择相邻空城或未结盟的敌城。");
            var stationed=Ids(ram,before);
            if (!rows.Contains(commanderRow) || rows.Length>stationed.Length ||
                rows.Distinct().Count()!=rows.Length || rows.Any(i=>i<0 || i>=stationed.Length))
                throw new InvalidOperationException("请从出征武将中指定主将。");
            if (gold<0 || rice<0 || gold>before.Gold || rice>before.Rice)
                throw new InvalidOperationException("辎重超过城中库存。");
            Gold=gold;
            Rice=rice;
            army=rows.Order().Select(i=>stationed[i]).ToArray();
            defenders=Ids(ram,Target);
            Require((defenders.Length==0)==Unopposed,"目标城驻军");
            remaining=Garrison(stationed,army);
            Commander=stationed[commanderRow];
            Troops=army.Sum(id=>Word(ram,0x3c8+id*12));
            flow.Advance(30,Pad.Right);
            Enter(120,0xaf05,"军备");
            Require(session.Memory()[18]==0,"出征入口");
            flow.Advance(120,Pad.A);
            Navigate(Target,m=>(m[0],m[1],m[2],m[3],m[4])==(0,0xf7,0xad,0x12,0xaf));
            flow.Advance(120,Pad.A);
            var m=session.Memory();
            if (Word(m,16)!=0xd758 || m[0x470]!=before.Id || m[0x471]!=target)
                throw new InvalidOperationException("无法向此城出征，请改选相邻空城或敌城。");
            SelectOfficers(stationed,rows);
            flow.Advance(120,Pad.A);
            Require(session.Memory().AsSpan(0x481,army.Length).SequenceEqual(army),"出征队伍");
            if(AllMarch)
            {
                // 1B:B03A/B087. Preparing this quote is reversible. The HD
                // confirmation below must authorize vacating the city explicitly.
                var prompt=session.Memory();
                Require(Word(prompt,16)==0xb0c6 && prompt[18]==0 && prompt[0x401]==4,"全军出征提示");
                flow.Advance(120,Pad.A);
            }
            Amount(gold,0);
            Amount(rice,2);
            Require(Word(session.Memory(),16)==0xb212,"出征辎重");
            flow.Advance(120,Pad.A);
            flow.Advance(120,Pad.A);
            if (Word(session.Memory(),16)==0xd758)
            {
                int index=Array.IndexOf(army,Commander);
                for(int i=0;i<index;i++) flow.Advance(30,Pad.Down);
                Require(session.Memory()[18]==index,"主将位置");
                Enter(120,0xd641,"主将确认");
            }
            m=session.Memory();
            Require(Word(m,16)==0xd641 && m[18]==0,"出征确认");
            if (m[0x481]!=Commander) throw new InvalidOperationException("请按游戏指定的主将出征。");
            Require(Word(m,0x42c)==Troops && Word(m,0x528)==Gold && Word(m,0x524)==Rice,"出征兵力及辎重");
            var current=session.Memory(0);
            Require(current[0xf05]==orders && ram.AsSpan(0,0xf00).SequenceEqual(current.AsSpan(0,0xf00)),"出征前状态");
        }
        catch { Dispose(); throw; }
    }

    public TransferReceipt Occupy(bool vacateCity=false)
    {
        CheckPending();
        if(!Unopposed) throw new InvalidOperationException("目标城有守军，请按出征军令进入战场。");
        if(AllMarch && !vacateCity) throw new InvalidOperationException("全军出征会放弃本城，请先确认。");
        try
        {
            // 1B:B5BC/B670 bypass deployment and return directly to the map dispatcher.
            flow.Advance(3,Pad.A);
            var m=session.Memory();
            for(int i=0;i<1200 && m[0x400]==3;i++)
            {
                session.Step();
                m=session.Memory();
            }
            Require((m[0x400],m[0x401])==(0,0) && (m[0x507]&15)==7,"进驻空城");
            var ram=session.Memory(0);
            var cities=City.ReadOpening(rom,ram);
            var home=cities[before.Id];
            var occupied=cities[Target.Id];
            Require(ram[0xf05]==orders-1 && home.Owner==(AllMarch?-1:before.Owner) &&
                occupied.Owner==before.Owner && home.Gold==before.Gold-Gold && home.Rice==before.Rice-Rice &&
                occupied.Gold==StoredGold && occupied.Rice==StoredRice,"进驻归属和金米");
            Require(remaining.SequenceEqual(Ids(ram,home)) &&
                army.Where(id=>id!=Commander).Prepend(Commander).SequenceEqual(Ids(ram,occupied)) &&
                occupied.Soldiers==Troops && home.Soldiers==GarrisonTroops,"进驻武将与兵力");
            if(Commander==Opening.RulerId(ram,before.Owner))
                Require(ram[0xf08+8*ram[occupied.Id*32]]==occupied.Id,"进驻后君主驻地");
            session.Context=session.Context with {City=occupied.Id};
            if(orders==1) Finish();
            else
            {
                WaitForTurn(session,flow,true);
                pending=false;
            }
            return new(home,occupied,orders-1);
        }
        finally { Dispose(); }
    }

    public Battlefield Confirm(string? beforeBattlePath=null,bool vacateCity=false,bool datedSave=false)
    {
        CheckPending();
        if(Unopposed) throw new InvalidOperationException("空城无需交战，请确认进驻。");
        if(AllMarch && !vacateCity) throw new InvalidOperationException("全军出征会放弃本城，请先确认。");
        try
        {
            flow.Advance(960,Pad.A);
            var ram=session.Memory(0);
            var cities=City.ReadOpening(rom,ram);
            var home=cities[before.Id];
            var target=cities[Target.Id];
            Require(ram[0xf05]==orders-1 && home.Owner==(AllMarch?-1:before.Owner) && target.Owner==Target.Owner,"出征归属和命令书");
            Require(home.Gold==before.Gold-Gold && home.Rice==before.Rice-Rice &&
                home.TotalTroops==before.TotalTroops-Troops && remaining.SequenceEqual(Ids(ram,home)),"留守兵力和物资");
            Require(target.Officers==0 && target.Gold==0 && target.Rice==0,"守军出城");
            session.Context=new PlayContext(PlayScene.Battle,before.Owner,before.Id);
            var field=Battlefield.Read(session);
            Require(field.Phase==BattlePhase.Arrival && field.Defense.City==Target.Id &&
                    field.Attack.Units[0].Officer==Commander && field.Defense.Units[0].Officer==defenders[0],"战场及主将");
            Require(field.Attack.Gold==Gold && field.Attack.Rice==Rice && field.Attack.Troops==Troops &&
                    field.Defense.Gold==Target.Gold && field.Defense.Rice==Target.Rice &&
                    field.Defense.Troops==Target.Soldiers,"战场兵力和物资");
            Require(army.Order().SequenceEqual(field.Attack.Units.Select(u=>u.Officer).Order()) &&
                defenders.Order().SequenceEqual(field.Defense.Units.Select(u=>u.Officer).Order()),"双方出战武将");
            if (beforeBattlePath!=null)
            {
                if(datedSave) SaveSlot.WritePacked(GameSave.Dated(BeforeOrder(),SaveSummary.From(session,SaveKind.March)),beforeBattlePath);
                else PersistInitial(beforeBattlePath);
            }
            pending=false;
            return field;
        }
        finally { Dispose(); }
    }
}
