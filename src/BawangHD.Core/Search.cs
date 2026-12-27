namespace BawangHD;

public sealed record SearchReport(int Gold,int Rice,int Treasures,Officer? Candidate,int Fee)
{
    public bool MayRefuse { get; init; }
    public int FullStockKind { get; init; }

    internal static bool ValidGains(int kind,City city,int gold,int rice,int treasures)
    {
        static bool Gain(int count,int current,int low,int high,int limit=9999)=>
            count>=Math.Min(low,limit-current) && count<=Math.Min(high,limit-current);
        return kind switch
        {
            1=>Gain(gold,city.Gold,30,70) && rice==0 && treasures==0,
            2=>gold==0 && Gain(rice,city.Rice,50,90) && treasures==0,
            3=>Gain(gold,city.Gold,80,120) && rice==0 && treasures==0,
            4=>gold==0 && rice==0 && Gain(treasures,city.Treasures,1,3,99),
            5 or 6 or 7 or 8=>gold==0 && rice==0 && treasures==0,
            _=>false
        };
    }
}

public sealed record SearchReceipt(City Before,City After,int Gold,int OrdersLeft,bool Refused);

public sealed partial class DomesticOrder
{
    public SearchReport? Report { get; private set; }

    // Keep the original confirmation transaction open until the player answers the offer.
    public SearchReport Explore()
    {
        CheckPending();
        if (action!=Investment.Search || Report!=null) throw new InvalidOperationException("当前无法开始搜索。");
        try
        {
            var prior=session.Memory(0);
            flow.Advance(590,Pad.A);
            var m=session.Memory();
            Require(m[16] is 0x7b or 0x7f && m[17]==0xb6 && session.Memory(0)[0xf05]==orders-1,"搜索结果页");
            flow.Advance(120,Pad.A);
            m=session.Memory();
            var ram=session.Memory(0);
            int offset=before.Id*32;
            var city=City.ReadOpening(rom,ram)[before.Id];
            int gold=city.Gold-before.Gold,rice=city.Rice-before.Rice,treasures=city.Treasures-before.Treasures;
            int kind=m[0x470];
            Require(m[1] is 0x9b or 0x9c or 0x9d or 0x9e && m[18] is 0x80 or 0x81 && ram[0xf05]==orders-1 &&
                city==before with { Gold=city.Gold,Rice=city.Rice,Treasures=city.Treasures } &&
                prior.AsSpan(offset+17,10).SequenceEqual(ram.AsSpan(offset+17,10)),"搜索回报");
            Require(SearchReport.ValidGains(kind,before,gold,rice,treasures),"搜索所得");

            Officer? candidate=null;
            int fee=0;
            if (kind is 5 or 6 or 7)
            {
                byte id=m[0x472];
                flow.Advance(150,Pad.A);
                if (kind==7) flow.Advance(180);
                m=session.Memory();
                Require(id<240 && m[0x470]==kind && m[0x472]==id && m[18]==0 &&
                    (m[16]|m[17]<<8)==(kind==5?0xaae3:0xabc5) &&
                    !ram.AsSpan(offset+17,10).Contains(id) && ram.AsSpan().SequenceEqual(session.Memory(0)),"登用提示");
                candidate=ReadOfficer(ram,id);
                if (kind==6)
                {
                    fee=m[0x42c];
                    Require(fee>0,"登用所需金");
                }
            }
            else if (kind==1 && m[18]==0x81)
            {
                flow.Advance(120,Pad.A);
                m=session.Memory();
                Require(m[16]==0xb8 && m[17] is 0 or 0x80 && m[18]==0x80 && m[0x470]==1 &&
                    ram.AsSpan().SequenceEqual(session.Memory(0)),"搜索所得金额");
            }
            return Report=new(gold,rice,treasures,candidate,fee)
            {
                MayRefuse=kind==7,
                FullStockKind=kind is >=1 and <=4 && gold+rice+treasures==0 ? kind : 0
            };
        }
        catch { Dispose(); throw; }
    }

    public SearchReceipt FinishSearch(bool? hire=null)
    {
        CheckPending();
        if (Report==null || hire.HasValue!=(Report.Candidate!=null))
            throw new InvalidOperationException("请核对搜索结果与登用选择。");
        try
        {
            var ram=session.Memory(0);
            int paid=0;
            bool refused=false;
            if (hire==true)
            {
                var candidate=Report.Candidate!;
                Require(Report.Fee<=before.Gold && before.Officers<10,"登用条件");
                var ids=Officers(ram,before.Id).Select(o=>o.Id).Append(candidate.Id).Order();
                // F26D posts the result before the renderer clears 0311. Keep the original three input frames.
                flow.Advance(3,Pad.A);
                var notice=session.Memory();
                refused=Report.MayRefuse && notice[0x311]==0x3a;
                flow.Advance(177);
                var m=session.Memory();
                var previous=ram;
                ram=session.Memory(0);
                var hired=City.ReadOpening(rom,ram)[before.Id];
                Require((m[16]|m[17]<<8)==(m[0x470]==5?0xaae3:0xabc5) && m[18]==0x80,"登用结果页");
                if(refused)
                    Require((notice[0x400],notice[0x401],notice[0x470])==(2,0x16,7) &&
                        notice[0x472]==candidate.Id && notice[0x481]==candidate.Id &&
                        previous.AsSpan().SequenceEqual(ram),"武将拒绝登用");
                else
                {
                    Require(hired.Gold==before.Gold-Report.Fee &&
                        ids.SequenceEqual(Officers(ram,before.Id).Select(o=>o.Id).Order()),"登用结果");
                    paid=Report.Fee;
                }
            }
            var after=City.ReadOpening(rom,ram)[before.Id];
            Require(after.Owner==before.Owner && ram[0xf05]==orders-1,"搜索结算");
            flow.Advance(hire.HasValue?150:120,hire==false?Pad.B:Pad.A);
            Finish();
            return new SearchReceipt(before,after,paid,orders-1,refused);
        }
        finally { Dispose(); }
    }
}
