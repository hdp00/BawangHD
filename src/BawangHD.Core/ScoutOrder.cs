namespace BawangHD;

/// <summary>Military intelligence costs one order up front. The same mission can inspect several cities.</summary>
public sealed class ScoutOrder : CityOrder
{
    public int Target { get; private set; }=-1;
    public bool Paid { get; private set; }

    // 19:B630/B64D index the upper and lower glyph pairs on CHR page 06.
    public static string TroopType(byte[] ram,Officer officer)=>
        ((ram[0x3cb+12*officer.Id]>>2)&3) switch {0=>"平",1=>"山",2=>"水",_=>"—"};

    // 19:B5A6, B5F6 and B6C5. The report shows the upper digits of twice the stored experience.
    public static (int Level,int Loyalty,int Experience) Attributes(byte[] ram,Officer officer)
    {
        int at=960+officer.Id*12;
        return ((ram[at+11]>>4)+1,ram[at+3],(ram[at+6]+256*ram[at+7])*2/100);
    }

    public ScoutOrder(NesSession s,byte[] rom,int firstTarget=-1):base(s,rom)
    {
        try
        {
            if(firstTarget!=-1)
            {
                Require((uint)firstTarget<30,"侦察目标");
                var city=City.ReadOpening(rom,s.Memory(0))[firstTarget];
                Require(city.Owner>=0 && city.Owner!=before.Owner,"他军城池");
                Target=firstTarget;
            }
            flow.Advance(30,Pad.Right);
            Enter(120,0xaf05,"军备");
            flow.Advance(30,Pad.Down);
            Require(s.Memory()[18]==2,"侦察");
            Enter(150,0xd641,"侦察费用");
            var m=s.Memory();
            Require((m[0x400],m[0x401],m[18])==(3,14,0) && s.Memory(0)[0xf05]==orders,"侦察确认");
        }
        catch { Dispose(); throw; }
    }

    static bool OnMap(byte[] m)=>(m[0x400],m[0x401])==(3,15);
    static bool Report(byte[] m,int city)=>(m[0x400],m[0x401],m[0x402])==(12,2,city) &&
        (m[0x470],m[0x471],m[0x472])==(3,16,0);

    public void Begin()
    {
        CheckPending();
        if(Paid) throw new InvalidOperationException("此次已经支付命令书。");
        try
        {
            flow.Advance(600,Pad.A);
            Require(OnMap(session.Memory()) && session.Memory(0)[0xf05]==orders-1,"侦察地图");
            Paid=true;
            if(Target>=0)
            {
                int first=Target;
                Target=-1;
                Inspect(first);
            }
        }
        catch { Dispose(); throw; }
    }

    internal void Resume(byte[] initial,int city)
    {
        initial[0xf05]=(byte)(orders-1);
        var m=session.Memory();
        Require(initial.AsSpan(0,0xf06).SequenceEqual(session.Memory(0).AsSpan(0,0xf06)) &&
            (city==-1?OnMap(m):Report(m,city)),"侦察记录");
        Paid=true;
        Target=city;
    }

    public void Inspect(int city)
    {
        CheckPending();
        if(!Paid || Target!=-1) throw new InvalidOperationException("请先进入侦察地图。");
        var cities=City.ReadOpening(rom,session.Memory(0));
        if((uint)city>=cities.Length || cities[city].Owner<0) throw new InvalidOperationException("空城没有驻军情报。");
        Navigate(cities[city],OnMap);
        flow.Advance(180,Pad.A);
        Require(Report(session.Memory(),city) && session.Memory(0)[0xf05]==orders-1,"侦察城市");
        Target=city;
    }

    public void ChooseAgain()
    {
        CheckPending();
        if(Target<0) throw new InvalidOperationException("请先选择城市。");
        flow.Advance(150,Pad.B);
        Require(session.Memory()[18]==0 && session.Memory()[0x401]==17,"继续侦察");
        flow.Advance(180,Pad.A);
        Require(OnMap(session.Memory()) && session.Memory(0)[0xf05]==orders-1,"继续选择城市");
        Target=-1;
    }

    public void End()
    {
        CheckPending();
        if(!Paid) throw new InvalidOperationException("尚未开始侦察。");
        flow.Advance(150,Pad.B);
        var m=session.Memory();
        Require((m[0x400],m[0x401],m[18])==(3,17,0),"结束侦察");
        flow.Advance(30,Pad.Right);
        Require(session.Memory()[18]==1,"离开侦察");
        flow.Advance(240,Pad.A);
        Finish();
    }
}
