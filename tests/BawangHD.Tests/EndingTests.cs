namespace BawangHD.Tests;

public class EndingTests
{
    static (byte[] Work,byte[] Data) Report()
    {
        var work=new byte[2048];
        var data=new byte[8192];
        work[0x400]=15;
        work[0x401]=2;
        work[0x300]=work[0x304]=255;
        data[0xf03]=2;
        work[0x42c]=data[0xf17]=131;
        work[0x42d]=7;
        work[0x42f]=201;
        work[0x432]=6;
        work[0x44c]=12;
        work[0x44f]=3;
        data[0xf00]=101;
        data[0xf01]=5;
        data[0xf02]=2;
        for(int c=0;c<30;c++)
        {
            data[c*32]=2;
            data.AsSpan(c*32+17,10).Fill(255);
            data[c*32+17]=(byte)(c+20);
        }
        data[17]=131;
        data[29*32+18]=7;
        data[0x3c2+25*12]=data[0x3c2+7*12]=95;
        return (work,data);
    }

    [Theory]
    [InlineData(39,3)]
    [InlineData(40,2)]
    [InlineData(69,2)]
    [InlineData(70,1)]
    public void UsesNativeEndingScoreAndTieBreak(int score,int ending)
    {
        var (m,r)=Report();
        m[0x435]=(byte)score;
        var result=Unification.Decode(m,r,1);
        Assert.Equal(new Unification(201,6,12,3,131,7,score),result);
        Assert.Equal(ending,result.Ending);
    }

    [Fact]
    public void RejectsPrematureOrInconsistentReports()
    {
        var (m,r)=Report();
        Assert.Throws<InvalidDataException>(()=>Unification.Decode(m,r,2));
        foreach(int i in new[]{0x400,0x401,0x42c,0x42d,0x432,0x44c,0x44f,0x304})
        {
            m[i]^=1;
            Assert.Throws<InvalidDataException>(()=>Unification.Decode(m,r,1));
            m[i]^=1;
        }
        r[29*32]=7;
        Assert.Throws<InvalidDataException>(()=>Unification.Decode(m,r,1));
    }
}

[Collection("Emulator")]
public class AssaultTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneRiceLeavesTwoOfficersForThePlayerToAssign(bool split)
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var session=new NesSession(Fixture.Dll,Fixture.Rom);
        var opening=new Opening(session);
        opening.NewGame();
        opening.Select(1);
        opening.Confirm();
        opening.Browse(11);
        using var expedition=new ExpeditionOrder(session,rom,4,[1,2],1,10,1);
        expedition.Confirm();
        var battle=new BattleController(session);
        battle.StartDeployment(); battle.Place(); battle.Place();
        battle.Select(); battle.PrepareEndDay();
        Assert.Equal(DefenseOutcome.AttackerOutOfRice,battle.ConfirmEndDay().AttackResult);
        var result=battle.ResolveAttackSiege(rom);
        Assert.Equal(DefenseOutcome.AttackerOutOfRice,result.Outcome);
        var group=Regroup.Read(session);
        Assert.True(group.Attacking);
        Assert.Equal(11,Assert.Single(group.Routes).City);
        Assert.Equal(2,group.Officers.Count);
        battle.ChooseRegroup(0);
        battle.ToggleRegroup(0);
        if(split)
        {
            battle.DispatchRegroup(rom);
            var remaining=Regroup.Read(session);
            Assert.Equal(30,Assert.Single(remaining.Officers).Id);
            Assert.Equal(2,Assert.Single(remaining.Routes).Officers);
            battle.ChooseRegroup(0);
            battle.ToggleRegroup(0);
        }
        else battle.ToggleRegroup(1);
        battle.DispatchRegroup(rom);
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),session.Context);
        var cities=City.ReadOpening(rom,session.Memory(0));
        Assert.Equal((1,3,2500),(cities[11].Owner,cities[11].Officers,cities[11].Soldiers));
        Assert.Equal((3,4),(cities[4].Owner,cities[4].Officers));
        Assert.Equal(2,Calendar.Read(session.Memory(0)).Orders);
    }
}
