namespace BawangHD;

// Only information already visible at the preceding decision is available
// during the handoff. City stocks can be temporarily zero while armies return.
public sealed record TurnRecap(int City,int From,int Attacker,int Defender,int Day,
    DefenseReport? Report,CityReport? Incident,Succession? Election,Regroup? Dispatch);

// Capture the last human decision. At the start of the continuation the cartridge
// has already applied that decision. The two snapshots have different purposes.
internal sealed class TurnOrigin
{
    public PlayContext Context { get; }
    public byte[] Rollback { get; }
    public byte[] Ram { get; }
    readonly byte[] work;
    readonly CityReport? incident;
    readonly DefenseReport? defense;
    readonly Succession? election;
    readonly Regroup? group;

    internal TurnOrigin(NesSession session,byte[]? rollback=null)
    {
        Context=session.Context;
        Rollback=rollback ?? SaveSlot.Pack(session);
        Ram=session.Memory(0);
        work=session.Memory();
        switch(Context.Scene)
        {
            case PlayScene.CityReport: incident=CityReport.Read(session); break;
            case PlayScene.DefenseReport: defense=DefenseReport.Read(session); break;
            case PlayScene.Succession:
                election=Succession.Read(session);
                break;
            case PlayScene.Regroup: group=Regroup.Read(session); break;
            case PlayScene.Battle: break;
            default: throw new InvalidDataException("交接起点无效。");
        }
    }

    public bool Offensive=>Context.Scene==PlayScene.Battle || group is {Attacking:true};

    public TurnRecap Recap()
    {
        if(incident!=null || election!=null)
            return new(incident?.CityId ?? election!.Seat,-1,-1,-1,0,null,incident,election,null);
        int city=work[0x50e],source=work[0x52a];
        int attacker=Opening.RulerIndex((byte)(work[0x507]>>4));
        int defender=Opening.RulerIndex((byte)(work[0x507]&15));
        if(city>=30 || attacker<0 || defender<0) throw new InvalidDataException("无法核对交接战场。");
        return new(city,source<30 && source!=city ? source : -1,attacker,defender,work[0x506],
            defense,null,null,group);
    }

    public void Continue(NesSession session)
    {
        session.Context=session.Context with {Scene=PlayScene.Map};
        int city=session.Context.City;
        if(session.OnHandoff is {} present)
        {
            var order=new RecordOrder(session,session.CartridgeData,Rollback,Ram,this);
            if(order.Advancing) present(order);
            return;
        }
        foreach(var key in Frames(session,city)) session.Step(key);
    }

    public IEnumerable<Pad> Frames(NesSession session,int city)
    {
        if(election is {Stage:not SuccessionStage.Elected}) throw new InvalidDataException("尚未确认继任人。");
        foreach(var key in CityOrder.TurnFrames(session,true,Offensive?0:3)) yield return key;
        if(Offensive) yield break; // ownership and supplies checked before the next turn
        var ram=session.Memory(0);
        var start=Calendar.Read(Ram);
        var now=Calendar.Read(ram);
        int elapsed=(now.Year-start.Year)*12+now.Month-start.Month;
        bool Own(int id)=>Opening.RulerIndex(ram[32*id])==Context.Ruler;
        void Check(bool valid,string label)
        {
            if(!valid) throw new InvalidOperationException($"无法核对{label}，已撤回操作。");
        }
        if(incident!=null)
        {
            var next=session.Context.Scene==PlayScene.CityReport ? CityReport.Read(session) : null;
            // A merged incident already validated its detail page before the anchor.
            Check(elapsed>=0 && elapsed<=(incident.Foreign?1:0) &&
                (session.Context.Scene!=PlayScene.Map || now.CanIssue(Context.Ruler)) &&
                next!=incident && !(incident.HasDetails && incident.AllowsNext(next)),"急报后的回合");
        }
        else if(election!=null)
        {
            // 1A:C101 moves the nominee to the front. A subsequent attack may
            // already have moved that governor from the city into slot zero.
            int faction=ram[32*city];
            bool attacked=session.Context.Scene==PlayScene.Defense && session.Context.City==city;
            Check(city==election.Seat && Own(city) && ram[0xf07+8*faction]==election.Candidate &&
                (attacked ? Battlefield.Read(session).Friendly.Units.Any(u=>u.Slot==0 && u.Officer==election.Candidate) :
                    ram[city*32+17]==election.Candidate),"继任后的回合交接");
        }
        else if(defense is {Held:true} || group is {Stationing:true})
        {
            Check(city==Context.City && Own(city) && elapsed is 0 or 1 &&
                (session.Context.Scene!=PlayScene.Map || now.CanIssue(Context.Ruler)),"守城后的回合交接");
        }
        else if(defense is {SurvivingCity:>=0})
        {
            int faction=Ram[32*Context.City];
            Check(city==defense.SurvivingCity && faction<7 && ram[0xf07+8*faction]==Ram[0xf07+8*faction],
                "孤城失守后君主");
        }
        else
        {
            Check(ram[32*Context.City]==work[0x507]>>4 && Own(city) && elapsed is 0 or 1,
                "失守后的回合交接");
        }
    }
}
