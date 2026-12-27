namespace BawangHD;

/// <summary>Preview one collection with today's city values. Never changes the simulation.</summary>
public readonly record struct CollectionEstimate(int Stock,int Potential,int After)
{
    public int Added=>After-Stock;
    public int Excess=>Potential-Added;
}

public readonly record struct SeasonalIncome(CollectionEstimate Gold,CollectionEstimate Rice)
{
    const int Bank=16+0x19*8192;

    // 19:A429 / A5EE. The two divisions round separately. Only three bytes
    // survive EC22, and A4FD / A6C2 add the low two before A52A checks 9999.
    static CollectionEstimate Estimate(ReadOnlySpan<byte> rom,City city,int setting,bool rice)
    {
        int parameters=Bank+(rice?0x6e9:0x524);
        int production=(rice?city.Land:city.Industry)&1023;
        int population=city.Population/100&0x7fff;
        int baseAmount=rom[parameters+setting]+production/rom[parameters+3+setting];
        int divisor=rom[Bank+(rice?0x666:0x4a1)];
        int taxable=(baseAmount*population&0xffffff)/divisor;
        int bracket=Bank+(rice?0x678:0x4b3);
        for(int i=0;i<5 && (city.Control&127)>=rom[bracket+3];i++) bracket+=6;
        int potential=(taxable*rom[bracket+1]&0xffffff)/100;
        int stock=rice?city.Rice:city.Gold;
        return new(stock,potential,Math.Min(9999,(stock+potential)&0xffff));
    }

    public static SeasonalIncome Forecast(ReadOnlySpan<byte> rom,City city,int setting)
    {
        if((uint)setting>2) throw new ArgumentOutOfRangeException(nameof(setting));
        return new(Estimate(rom,city,setting,false),Estimate(rom,city,setting,true));
    }
}
