namespace BawangHD;

public sealed record ServiceReceipt(City After,Officer Officer,int Increase,int OrdersLeft);

/// <summary>1C:C515 and C67F. Only offer the participants shown by the native facility.</summary>
public sealed class ServiceOrder : CityOrder
{
    public Facility Service { get; }
    public int Row { get; }
    public Officer Recipient { get; }
    public int Cost { get; }
    public static int Tuition(int intellect)=>intellect switch { >=80=>0, >=61=>10, >=31=>20, _=>30 };
    public static int Fee(ReadOnlySpan<byte> rom,Facility service,Officer o)=>service switch
    {
        Facility.Academy=>Tuition(o.Intellect),
        Facility.Clinic=>o.Health<CityFacilities.MaxHealth(rom,o.Id)?50:0,
        _=>throw new ArgumentOutOfRangeException(nameof(service))
    };

    public ServiceOrder(NesSession session,byte[] rom,Facility service,int row) : base(session,rom)
    {
        try
        {
            Service=service;
            Row=row;
            var ram=session.Memory(0);
            var roster=DomesticOrder.Officers(ram,before.Id);
            if((uint)row>=roster.Length) throw new InvalidOperationException("请选择本城驻将。");
            Recipient=roster[row];
            Cost=Fee(rom,service,Recipient);
            bool heal=Service==Facility.Clinic;
            if(Cost==0) throw new InvalidOperationException(heal?"该武将无需治疗。":"智力达到 80 后不能再进学。");
            if(Cost>before.Gold) throw new InvalidOperationException("本城金不足。");
            VisitFacility(service);
            Enter(150,0xd758,"设施选将");
            int index=row;
            var m=session.Memory();
            Require(m[0x401]==(heal?10:14),"设施选人阶段");
            if(heal)
            {
                var injured=roster.Where(o=>o.Health!=CityFacilities.MaxHealth(rom,o.Id)).Select(o=>o.Id).ToArray();
                index=Array.IndexOf(injured,Recipient.Id);
                Require(index>=0 && m.AsSpan(0x151,injured.Length).SequenceEqual(injured),"伤员顺序");
            }
            for(int i=0;i<index;i++) flow.Advance(30,Pad.Down);
            Require(session.Memory()[18]==index,"武将光标");
            flow.Advance(150,Pad.A);
            m=session.Memory();
            Require(m[0x401]==11 && m[0x481]==Recipient.Id && m[0x470]==(heal?0:1) &&
                m[0x42c]==Cost && m[0x42d]==0,"武将与费用");
            Enter(120,0xd641,"设施确认");
            m=session.Memory();
            Require((m[0x400],m[0x401],m[18])==(5,12,0) &&
                ram.AsSpan(0,0xf06).SequenceEqual(session.Memory(0).AsSpan(0,0xf06)),"付款前状态");
        }
        catch { Dispose(); throw; }
    }

    public ServiceReceipt Confirm()
    {
        CheckPending();
        try
        {
            // Payment and effect occur on separate input edges. Neither text page offers a choice.
            flow.Advance(600,Pad.A);
            var ram=session.Memory(0);
            var m=session.Memory();
            var city=City.ReadOpening(rom,ram)[before.Id];
            Require((m[0x400],m[0x401])==(5,13) && m[0x481]==Recipient.Id &&
                city==before with { Gold=before.Gold-Cost } && ram[0xf05]==orders-1 &&
                DomesticOrder.ReadOfficer(ram,Recipient.Id)==Recipient,"支付与效果时点");
            flow.Advance(600,Pad.A);
            m=session.Memory();
            ram=session.Memory(0);
            Require(m[0x401]==17 && m[16] is 0x7b or 0x7f && m[17]==0xb6 &&
                City.ReadOpening(rom,ram)[before.Id]==city && ram[0xf05]==orders-1,"进学与治疗结果");
            int gain=m[0x42c];
            var after=DomesticOrder.ReadOfficer(ram,Recipient.Id);
            Require(gain>0 && (Service==Facility.Clinic
                ? after==Recipient with {Health=Recipient.Health+gain} && after.Health<=CityFacilities.MaxHealth(rom,Recipient.Id)
                : after==Recipient with {Intellect=Recipient.Intellect+gain}),"实际增量");
            flow.Advance(120,Pad.A);
            Finish();
            return new(city,after,gain,orders-1);
        }
        finally { Dispose(); }
    }
}
