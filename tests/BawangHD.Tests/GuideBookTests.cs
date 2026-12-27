namespace BawangHD.Tests;

public sealed class GuideBookTests
{
    static (byte[] Rom,byte[] Ram) OpeningData()
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        var ram=new byte[8192];
        rom.AsSpan(16+16*8192+0xc00,960).CopyTo(ram);
        rom.AsSpan(16+17*8192,237*12).CopyTo(ram.AsSpan(960));
        ram[0xf00]=89;
        byte[] capitals=[12,4,11,20,2,26,6];
        for(int i=0;i<capitals.Length;i++)
        {
            ram[0xf08+8*i]=capitals[i];
            ram[0xf07+8*i]=ram[32*capitals[i]+17];
        }
        return (rom,ram);
    }

    [Fact]
    public void TitleShowsAllThreeRoutesAndTwoYearFormats()
    {
        var (rom,_)=OpeningData();
        var book=new GuideBook(rom);
        Assert.Equal(237,book.Officers.Count);
        Assert.Equal(57,book.Officers.Count(o=>o.Entry.Route==EntryRoute.Founding));
        Assert.Equal(154,book.Officers.Count(o=>o.Entry.Route==EntryRoute.Search));
        Assert.Equal(26,book.Officers.Count(o=>o.Entry.Route==EntryRoute.Arrival));
        Assert.Equal(23,GuideBook.AnnualSearches(rom,189));
        Assert.Equal(0,GuideBook.AnnualSearches(rom,211));
        Assert.Equal(154,Enumerable.Range(189,22).Sum(year=>GuideBook.AnnualSearches(rom,year)));
        Assert.Equal("诸葛亮",book.Officers[109].Name);
        Assert.Equal(new OfficerEntry(109,EntryRoute.Search,194,21,-1,0),book.Officers[109].Entry);
        Assert.Equal("周瑜",book.Officers[93].Name);
        Assert.Equal(new OfficerEntry(93,EntryRoute.Arrival,192,-1,2),book.Officers[93].Entry);
        Assert.Equal(-1,book.Officers[93].Location);
        Assert.Equal(2,book.Officers[38].Location);
        Assert.Equal(11,book.Officers[131].Location);
        Assert.All(book.Officers,o=>Assert.False(o.Available));
    }

    [Fact]
    public void YearAndPredecessorBothMatterAndFreeOfficersUseTheCurrentLocation()
    {
        var (rom,ram)=OpeningData();
        var before=ram.ToArray();
        var book=new GuideBook(rom,ram,1);
        Assert.Equal(before,ram);
        Assert.True(book.Officers[99].Available);
        Assert.False(book.Officers[161].Available);
        ram[0xf00]=90;
        Assert.Equal(99,GuideBook.Candidates(rom,ram)[11]);
        ram[0x3cb+99*12]=2;
        ram[32*11+20]=99;
        Assert.Equal(161,GuideBook.Candidates(rom,ram)[11]);
        Assert.True(new GuideBook(rom,ram,1).Officers[161].Available);
        ram[0xf00]=89;
        ram[0x3cb+99*12]=0;
        ram[32*11+20]=255;
        ram[0x3c5+99*12]=1;
        var free=new GuideBook(rom,ram,0).Officers[99];
        Assert.Equal(OfficerState.Free,free.State);
        Assert.Equal(1,free.Location);
        Assert.True(free.Available);
        Assert.Equal(2,free.SearchFrom);
        Assert.Equal(157,GuideBook.Candidates(rom,ram)[1]);
        ram[0x3cb+99*12]=3;
        var dead=new GuideBook(rom,ram,0).Officers[99];
        Assert.Equal(OfficerState.Dead,dead.State);
        Assert.Equal(-1,dead.Location);
        Assert.False(dead.Available);
    }

    [Fact]
    public void ArrivalFollowsCurrentCapitalCapacityAndActualRoster()
    {
        var (rom,ram)=OpeningData();
        Assert.False(new GuideBook(rom,ram,2).Officers[93].Available);
        ram[0xf00]=92;
        ram[0xf08+3*8]=15;
        var next=new GuideBook(rom,ram,2).Officers[93];
        Assert.Equal(15,next.Location);
        Assert.True(next.Available);
        Assert.False(new GuideBook(rom,ram,0).Officers[93].Available);
        ram.AsSpan(15*32+17,10).Fill(96);
        Assert.False(new GuideBook(rom,ram,2).Officers[93].Available);
        ram[0x3cb+12*93]=2;
        ram[2*32+20]=93;
        var serving=new GuideBook(rom,ram,2).Officers[93];
        Assert.Equal(2,serving.Location);
        Assert.Equal(0,serving.Owner);
        Assert.False(serving.Unclaimed);
    }

    [Fact]
    public void OffersRequireRealStockBuyerFundsAndUnspentFlag()
    {
        var (rom,ram)=OpeningData();
        var book=new GuideBook(rom,ram,0);
        Assert.Equal(4,book.Offers.Count);
        Assert.Equal(22*16,book.Goods.Count(x=>!x.Field));
        Assert.Equal(21*16,book.Goods.Count(x=>x.Field));
        Assert.Equal(16,book.Goods.Count(x=>x.City==27 && !x.Field));
        Assert.Contains(book.Offers,x=>!x.Field && x.City==15 && x.Item==new Equipment(15,400) && x.Buyer=="关羽");
        Assert.Contains(book.Offers,x=>!x.Field && x.City==27 && x.Item==new Equipment(23,400) && x.Buyer=="张飞");
        Assert.Contains(book.Offers,x=>x.Field && x.City==6 && x.Item==new Equipment(22,350));
        Assert.Contains(book.Offers,x=>x.Field && x.City==29 && x.Item==new Equipment(30,350));
        int city=27*32;
        ram[city]=4;
        ram[city+2]=143;
        ram[city+3]=1;
        ram[2*32+19]=255;
        ram[city+19]=153;
        GuideOffer Spear()=>new GuideBook(rom,ram,0).Offers.Single(x=>x.Item.Id==23);
        Assert.False(Spear().Available);
        ram[city+2]=144;
        Assert.True(Spear().Available);
        ram[0xfe1]=4;
        Assert.True(Spear().Sold);
        Assert.False(Spear().Available);
    }

    [Fact]
    public void FieldQualificationsAndDuelConditionsUseTheActualParticipants()
    {
        var (rom,ram)=OpeningData();
        var warrior=new BattleUnit(0,38,550,4,5);
        var attacker=new BattleArmy(2,0,350,500,550,[warrior]);
        var defender=new BattleArmy(6,6,200,300,500,[new BattleUnit(10,182,500,5,5)]);
        var field=new Battlefield(BattlePhase.Command,attacker,defender,1,10,4,5,0);
        GuideBook View()=>new(rom,ram,0,field);
        ram[0x3c1+12*38]=89;
        Assert.False(View().Offers.Single(x=>x.Item.Id==22).Available);
        ram[0x3c1+12*38]=90;
        Assert.True(View().Offers.Single(x=>x.Item.Id==22).Available);
        Assert.Equal(6,View().Officers[38].Location);
        field=field with { Duel=new Duel(DuelStep.Choice,0,50,60,false,0,false) {
            EnemyRider=new(173,default,default),FriendlyRider=new(38,default,default)} };
        ram[0x3cb+12*38]=0x12;
        Assert.Equal(7,View().Prizes.Single(p=>p.Available).Item.Id);
        ram[0x3cb+12*38]=0x22;
        Assert.DoesNotContain(View().Prizes,p=>p.Available);
        field=field with { Duel=field.Duel! with {EnemyRider=new(8,default,default)} };
        Assert.Equal(14,View().Prizes.Single(p=>p.Available).Item.Id);
        ram[0xfe1]=1;
        Assert.DoesNotContain(View().Prizes,p=>p.Available);
    }
}
