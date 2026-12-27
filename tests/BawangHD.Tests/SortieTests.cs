namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class SortieTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OccupationCombinesSuppliesAndRelocatesTheRulerOnlyWhenPresent(bool all)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        using var order=new ExpeditionOrder(s,rom,10,all?[0,1,2]:[1,2],all?0:2,10,100);
        Assert.True(order.Unopposed);
        long frame=s.Frame;
        Assert.Throws<InvalidOperationException>(()=>order.Confirm(vacateCity:true));
        if(all) Assert.Throws<InvalidOperationException>(()=>order.Occupy());
        Assert.Equal(frame,s.Frame);
        var result=order.Occupy(all);
        Assert.Equal(new PlayContext(PlayScene.Map,1,10),s.Context);
        Assert.Equal(order.Orders-1,result.OrdersLeft);
        Assert.Equal(order.Source.Gold-10,result.Source.Gold);
        Assert.Equal(order.Source.Rice-100,result.Source.Rice);
        Assert.Equal(all?-1:1,result.Source.Owner);
        Assert.Equal(order.Target with {Owner=1,Officers=all?3:2,Gold=order.Target.Gold+10,
            Rice=order.Target.Rice+100,Soldiers=order.Troops},result.Destination);
        Assert.Equal(order.Commander,s.Memory(0)[10*32+17]);
        Assert.Equal(all?10:11,s.Memory(0)[0xf18]);
    }

    [Theory]
    [InlineData(true,13)]
    [InlineData(false,11)]
    public void FullSortieNeedsConsentAndCanWithdrawToAVacantCity(bool single,int destination)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var flow=new Opening(s);
        flow.NewGame();
        flow.Select(1);
        flow.Confirm();
        flow.Browse(11);
        if(single)
        {
            using var move=new TransferOrder(s,rom,14,[1,2]);
            move.Confirm();
            flow.Browse(11);
        }
        int[] rows=single?[0]:[0,1,2];
        using var order=new ExpeditionOrder(s,rom,12,rows,0,10,100);
        Assert.True(order.AllMarch);
        long before=s.Frame;
        Assert.Throws<InvalidOperationException>(()=>order.Confirm());
        Assert.Equal(before,s.Frame);
        var field=order.Confirm(vacateCity:true);
        var vacant=City.ReadOpening(rom,s.Memory(0))[11];
        Assert.Equal(order.Source with {Owner=-1,Officers=0,Soldiers=0,Gold=order.Source.Gold-10,
            Rice=order.Source.Rice-100},vacant);
        Assert.Equal(rows.Length,field.Attack.Units.Count);
        var battle=new BattleController(s);
        battle.StartDeployment();
        foreach(int _ in rows) battle.Place();
        var leader=battle.Current.Attack.Units[0];
        battle.PointAt(leader.X,leader.Y);
        battle.Select();
        var routes=battle.OpenRetreatRoutes(rom).RetreatChoices.ToList();
        battle.ReviewRetreat(routes.FindIndex(r=>r.City==destination && r.Neutral));
        Assert.True(battle.ConfirmRetreat(rom).Ended);
        if(!single)
        {
            var group=Regroup.Read(s);
            battle.ChooseRegroup(group.Routes.ToList().FindIndex(r=>r.City==destination));
            for(int i=0;i<group.Officers.Count;i++) battle.ToggleRegroup(i);
            battle.DispatchRegroup(rom);
        }
        Assert.Equal(new PlayContext(PlayScene.Map,1,destination),s.Context);
        var cities=City.ReadOpening(rom,s.Memory(0));
        Assert.Equal(rows.Length,cities[destination].Officers);
        Assert.Equal(order.Source.Soldiers,cities[destination].Soldiers);
        Assert.Equal(order.Orders-1,s.Memory(0)[0xf05]);
        if(single) Assert.Equal(vacant,cities[11]);
        else Assert.Equal(order.Source,cities[11]);
    }
}
