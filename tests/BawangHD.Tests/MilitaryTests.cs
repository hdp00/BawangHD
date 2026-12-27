using System.Buffers.Binary;

namespace BawangHD.Tests;

[Collection("Emulator")]
public class MilitaryTests
{
    [Fact]
    public void BingzhouRecruitAndAssign()
    {
        Cartridge.Prepare(Fixture.Original, Fixture.Rom);
        using var session = new NesSession(Fixture.Dll, Fixture.Rom);
        var flow = new Opening(session);
        flow.NewGame();
        flow.Confirm();
        void Accept(int frames) => flow.Advance(frames, Pad.A);
        int Screen() => BinaryPrimitives.ReadUInt16LittleEndian(session.Memory().AsSpan(16));
        int Word(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(session.Memory(0).AsSpan(offset));
        const int city = 2 * 32, troops = 0x3c8 + 222 * 12;
        int before = Word(city+12) + Word(troops);
        Accept(120);
        Accept(120);
        Accept(180);
        Accept(180);
        Assert.Equal(0xa24c, Screen());
        flow.Advance(30,Pad.Right);
        Accept(120);
        Assert.Equal(0xaf05, Screen());
        flow.Advance(30,Pad.Right);
        Accept(120);
        Accept(90);
        flow.Advance(30,Pad.Up);
        Accept(90);
        Assert.Equal(0xd641, Screen());
        Assert.Equal(190,Word(city+2));
        Accept(90);
        flow.Advance(540);
        Assert.Equal(170,Word(city+2));
        Assert.Equal(200,Word(city+12));
        Assert.Equal(2,session.Memory(0)[0xf05]);
        Accept(120);
        Assert.Equal(0xd758,Screen());
        flow.Advance(30,Pad.Right);
        Assert.Equal(800,Word(troops));
        flow.Advance(30,Pad.Up);
        Accept(120);
        Assert.Equal(3440,session.Frame);
        Assert.Equal(100,Word(city+12));
        Assert.Equal(before+100,Word(city+12)+Word(troops));
        Assert.StartsWith("553B932B003EBBBA",Cartridge.Hash(session.Video));
    }

    [Fact]
    public void MilitaryRollbackLimitsAndSave()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Confirm();
        flow.Browse(2);
        var start=SaveSlot.Pack(s);
        var initial=s.Memory(0);
        using (var quote=new RecruitOrder(s,rom,10))
        {
            Assert.Equal(900,quote.Recruits);
            Assert.Equal(180,quote.Cost);
            // 1B:B294..B32E takes the lesser of affordable troops and reserve capacity.
            Assert.Equal(Math.Min(quote.Source.Gold/20,(10000-quote.Source.Reserve)/100)*100,quote.Recruits);
            Assert.Equal(quote.Recruits/100*20,quote.Cost);
            Assert.True(quote.Adjust(0,true));
            Assert.True(quote.Adjust(1,false));
        }
        Assert.Equal(initial,s.Memory(0));
        Assert.Equal(1400,s.Frame);
        using var recruit=new RecruitOrder(s,rom,1);
        Assert.Equal(200,recruit.Reserve);
        Assert.True(recruit.Adjust(0,true));
        Assert.Equal(800,recruit.Troops(0));
        var result=recruit.Confirm();
        Assert.Equal(100,result.After.Reserve);
        Assert.Throws<InvalidOperationException>(()=>recruit.Confirm());
        var expected=s.Memory(0);
        var checkpoint=SaveSlot.Pack(s);
        SaveSlot.Load(s,start);
        foreach(int n in new[]{120,120,180}) flow.Advance(n,Pad.A);
        flow.Advance(60);
        flow.Advance(180,Pad.A);
        flow.Advance(30,Pad.Right);
        flow.Advance(120,Pad.A);
        flow.Advance(30,Pad.Right);
        flow.Advance(120,Pad.A);
        flow.Advance(90,Pad.A);
        flow.Advance(30,Pad.Up);
        flow.Advance(90,Pad.A);
        flow.Advance(630,Pad.A);
        flow.Advance(120,Pad.A);
        flow.Advance(30,Pad.Right);
        flow.Advance(30,Pad.Up);
        flow.Advance(120,Pad.A);
        Assert.Equal(expected,s.Memory(0));
        SaveSlot.Load(s,checkpoint);
        using var second=new RecruitOrder(s,rom,1);
        Assert.True(second.Adjust(0,true));
        Assert.True(second.Adjust(0,true));
        Assert.False(second.Adjust(0,true));
        second.Confirm();
        using var third=new RecruitOrder(s,rom,1);
        third.Confirm();
        Assert.Equal(new Calendar(189,2,0,3),Calendar.Read(s.Memory(0)));
    }

    [Fact]
    public void AllStartingCities()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        var start=SaveSlot.Pack(s);
        var errors=new List<string>();
        int count=0;
        for(int player=0;player<7;player++)
        {
            SaveSlot.Load(s,start);
            flow.Select(player);
            flow.Confirm();
            var state=SaveSlot.Pack(s);
            foreach(var city in City.ReadOpening(rom,s.Memory(0)).Where(c=>c.Owner==player))
            {
                SaveSlot.Load(s,state);
                flow.Browse(city.Id);
                try
                {
                    using var order=new RecruitOrder(s,rom,1);
                    Assert.Equal(100,order.Recruits);
                    var receipt=order.Confirm();
                    Assert.Equal(city.TotalTroops+100,receipt.After.TotalTroops);
                    count++;
                }
                catch(Exception e){errors.Add($"{player}/{city.Id}: {e.Message}");}
            }
        }
        Assert.True(count==19,string.Join("\n",errors));
    }
}
