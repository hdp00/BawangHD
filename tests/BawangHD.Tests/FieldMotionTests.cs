namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class FieldMotionTests
{
    [Fact]
    public void CommandPreviewAndObservedMarchMatchIndividualDirections()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var s=new NesSession(Fixture.Dll,Fixture.Rom,false);
        var opening=new Opening(s);
        opening.NewGame();
        opening.Select(1);
        opening.Confirm();
        opening.Browse(11);
        using var order=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
        order.Confirm();
        var b=new BattleController(s);
        b.StartDeployment();
        b.Place();
        b.Place();
        var command=b.Select();
        var before=SaveSlot.Pack(s);
        var frame=s.Frame;
        var route=b.Routes();
        Assert.Equal(9,route.Cost(12,17));
        Assert.Throws<InvalidOperationException>(()=>b.MarchTo(2,16));
        Assert.Equal(frame,s.Frame);
        b.StartMove();
        b.Nudge(Pad.Right);
        b.Nudge(Pad.Up);
        var expected=s.Memory();
        var ram=s.Memory(0);
        frame=s.Frame;
        SaveSlot.Load(s,before);
        using(var track=new FieldTrack(s,command))
        {
            var next=b.MarchTo(12,17);
            Assert.Equal(7,next.Mobility);
            Assert.Equal(BattlePhase.Movement,next.Phase);
            Assert.Equal(2,track.Moves.Count);
            Assert.All(track.Moves,m=>Assert.Equal(11,m.Slot));
            Assert.Equal((12,17),(track.Moves[^1].X,track.Moves[^1].Y));
        }
        Assert.Equal(frame,s.Frame);
        Assert.Equal(expected,s.Memory());
        Assert.Equal(ram,s.Memory(0));
        b.FinishMove();
        b.Select();
        var end=b.PrepareEndDay();
        var anchor=SaveSlot.Pack(s);
        var result=b.ConfirmEndDay();
        var work=s.Memory();
        var save=s.Memory(0);
        SaveSlot.Load(s,anchor);
        using var motion=new FieldTrack(s,end);
        var round=b.BeginEndDay();
        Battlefield? finish;
        do { finish=round.Step(1); } while(finish==null);
        Assert.Equal(result.Phase,finish.Phase);
        Assert.Equal(work,s.Memory());
        Assert.Equal(save,s.Memory(0));
        Assert.NotEmpty(motion.Moves);
        foreach(var move in motion.Moves)
            Assert.Contains(end.Enemy.Units,u=>move.Officer==u.Officer && move.Slot==u.Slot);
    }
}
