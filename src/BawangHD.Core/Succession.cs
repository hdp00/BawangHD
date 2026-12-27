namespace BawangHD;

public enum SuccessionStage { Loss=1, City, Officer, Confirm, Elected, Eliminated }

public sealed record Succession(SuccessionStage Stage,byte Previous,int[] Cities,int Seat,
    Officer[] Officers,byte Candidate)
{
    public bool Trapped { get; init; }
    public bool NaturalDeath { get; init; }
    public bool OnExpedition { get; init; }

    public static Succession Read(NesSession session)=>Decode(session.Memory(),session.Memory(0),session.Context);

    internal static bool TryEnterExpedition(NesSession session,byte[] m)
    {
        if((m[0x400],m[0x401],m[0x402],m[0x300],m[0x304])!=(13,4,1,255,255) ||
            m[0x40a]!=m[0x507]>>4 || m[0x40a]>=7 || Opening.RulerIndex(m[0x40a])!=session.Context.Ruler) return false;
        var context=new PlayContext(PlayScene.Succession,session.Context.Ruler,m[0x52a]);
        if(!Decode(m,session.Memory(0),context).OnExpedition) return false;
        session.Context=context;
        return true;
    }

    internal static Succession Decode(byte[] m,byte[] ram,PlayContext context)
    {
        int faction=m[0x40a], attacker=m[0x507]>>4,defender=m[0x507]&15;
        var stage=(SuccessionStage)m[0x402];
        byte previous=m[0x40b];
        bool naturalEnd=(m[0x400],m[0x401],m[0x402],m[0x471])==(10,14,1,14);
        bool battleEnd=(m[0x400],m[0x401],m[0x402],m[0x471])==(13,6,1,6);
        bool eliminated=naturalEnd || battleEnd;
        bool natural=naturalEnd || (m[0x400],m[0x401],m[0x471])==(10,12,14);
        // 19:AE0D checks the attacking ruler after the defender. ADF1 shares the election.
        bool expedition=!natural && faction==attacker;
        bool trapped=!natural && previous<237 && m[0x52b]==previous && m[0x664]==previous &&
            m[0x514]==0 && (ram[0x3cb+12*previous]&3)==3;
        void Check(bool ok)
        {
            if(!ok) throw new InvalidDataException("无法核对继任城池和武将。");
        }
        Check(context is {Valid:true,Scene:PlayScene.Succession} && CityReport.ValidDate(ram) &&
            stage is >=SuccessionStage.Loss and <=SuccessionStage.Elected &&
            (m[0x300],m[0x304])==(255,255) && faction<7 && previous<237 &&
            Opening.RulerIndex((byte)faction)==context.Ruler &&
            ram[0xf07+8*faction]==(eliminated ? 255 : stage==SuccessionStage.Elected ? m[0x40d] : previous));
        if(natural)
            Check(ram[0xf03]==faction && ram[0xf0a+8*faction]==0 && (ram[0x3cb+12*previous]&3)==3 &&
                (stage!=SuccessionStage.Loss || m[0x42c]==previous));
        else if(expedition)
            Check((m[0x400],m[0x401],m[0x470],m[0x471],m[0x472],m[0x473])==(13,battleEnd?6:4,3,6,11,0) &&
                defender<7 && defender!=faction && ram[0xf03]==faction &&
                m[0x52a]==context.City && ExpeditionOrder.OriginMatches(ram,context.City,faction) &&
                (ram[0x3cb+12*previous]&3)==3 && (stage!=SuccessionStage.Loss || m[0x42c]==previous));
        else
            Check((m[0x400],m[0x401],m[0x471],m[0x500],m[0x501])==(13,battleEnd?6:4,6,15,3) &&
                attacker<7 && attacker!=faction && defender==faction &&
                m[0x50e]==context.City && ram[context.City*32]==attacker && ram[0xf03]==attacker &&
                (trapped || m[0x514]==0 && m[0x664]==255 && Regroup.FallenRecord(ram,previous)));
        int[] cities=Enumerable.Range(0,30).Where(i=>ram[i*32]==faction && ram[i*32+17]<237).ToArray();
        // 19:BE46 only offers an election with a nonempty garrison. 1A:C3A3
        // then retires the ruler explicitly before the defeat screen.
        if(eliminated)
        {
            // ADB7/AE12 record the opposing faction. A natural death has no opponent.
            Check(cities.Length==0 && m[0x40c]==(natural ? 255 : expedition ? defender : attacker));
            return new(SuccessionStage.Eliminated,previous,[],-1,[],255)
                {NaturalDeath=natural,Trapped=trapped,OnExpedition=expedition};
        }
        Check(cities.Length>0 || stage==SuccessionStage.Loss);
        if(stage<=SuccessionStage.City) return new(stage,previous,cities,-1,[],255)
            {Trapped=trapped,NaturalDeath=natural,OnExpedition=expedition};
        int city=m[0x40c];
        Check(cities.Contains(city));
        var officers=DomesticOrder.Officers(ram,city);
        if(stage==SuccessionStage.Officer)
        {
            Check((m[16],m[17])==(0x58,0xd7) && m[18]<officers.Length);
            return new(stage,previous,cities,city,officers,255){Trapped=trapped,NaturalDeath=natural,OnExpedition=expedition};
        }
        byte candidate=m[0x40d];
        Check(candidate==m[0x42c] && officers.Any(o=>o.Id==candidate) &&
            (stage!=SuccessionStage.Elected || officers[0].Id==candidate) &&
            (stage!=SuccessionStage.Confirm || (m[16],m[17],m[18])==(0xb0,0xbf,0)));
        return new(stage,previous,cities,city,officers,candidate){Trapped=trapped,NaturalDeath=natural,OnExpedition=expedition};
    }
}

public sealed partial class BattleController
{
    public void ContinueSuccession(int index=-1,bool back=false)
    {
        var state=Succession.Read(session);
        RegroupAction(origin=>
        {
            var next=state.Stage+1;
            switch(state.Stage)
            {
                case SuccessionStage.Eliminated:
                    throw new InvalidOperationException("本次战役已经结束。");
                case SuccessionStage.Loss when state.Cities.Length==0:
                    next=SuccessionStage.Eliminated;
                    break;
                case SuccessionStage.City:
                    if(!state.Cities.Contains(index)) throw new InvalidOperationException("请选择己方城池。");
                    // 1A:C708 tests a 16 by 16 rectangle. The cursor moves eight pixels per tap.
                    void Move(int offset,int target,Pad less,Pad more)
                    {
                        for(int i=0;i<32;i++)
                        {
                            int delta=session.Memory(0)[offset]-target;
                            if(delta is >=0 and <16) return;
                            flow.Advance(30,delta<0 ? more : less);
                        }
                        throw new InvalidOperationException("未能定位继任城池。");
                    }
                    Move(0xf3f,session.Rom[0x34747+index],Pad.Left,Pad.Right);
                    Move(0xf41,session.Rom[0x34765+index],Pad.Up,Pad.Down);
                    break;
                case SuccessionStage.Officer:
                    if(back) next=SuccessionStage.City;
                    else
                    {
                        if((uint)index>=state.Officers.Length) throw new InvalidOperationException("请选择继任武将。");
                        int distance=index-session.Memory()[18];
                        for(int i=0;i<Math.Abs(distance);i++) flow.Advance(30,distance<0 ? Pad.Up : Pad.Down);
                        RequireRetreat(session.Memory()[18]==index,"继任候选");
                    }
                    break;
                case SuccessionStage.Confirm:
                    if(back) next=SuccessionStage.Officer;
                    break;
                case SuccessionStage.Elected:
                    flow.Advance(240,Pad.A);
                    session.Context=session.Context with {City=state.Seat};
                    origin.Continue(session);
                    return;
            }
            flow.Advance(240,back ? Pad.B : Pad.A);
            var result=Succession.Read(session);
            RequireRetreat(result.Stage==next && result.Previous==state.Previous &&
                (state.Stage!=SuccessionStage.City || result.Seat==index) &&
                (next!=SuccessionStage.Confirm || result.Candidate==state.Officers[index].Id) &&
                (next!=SuccessionStage.Elected || result.Candidate==state.Candidate),"继任选择");
        });
    }
}
