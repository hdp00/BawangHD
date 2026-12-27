using System.Security.Cryptography;

namespace BawangHD.Tests;

[Collection("Emulator")]
public sealed class GameSaveTests
{
    sealed class TempSlot : IDisposable
    {
        readonly DirectoryInfo dir=Directory.CreateTempSubdirectory();
        public string FileName(string name)=>Path.Combine(dir.FullName,name);
        public void Dispose()=>dir.Delete(true);
    }

    static NesSession Map()
    {
        Cartridge.Prepare(Fixture.Original,Fixture.Rom);
        var s=new NesSession(Fixture.Dll,Fixture.Rom);
        var f=new Opening(s);
        f.NewGame();
        f.Select(1);
        f.Confirm();
        f.Browse(11);
        return s;
    }

    [Fact]
    public void DatedSlotKeepsRulerAndMonthWithTheRightGeneration()
    {
        using var file=new TempSlot();
        using var s=Map();
        var rom=File.ReadAllBytes(Fixture.Rom);
        string path=file.FileName("auto.bwh");
        var old=SaveSlot.Pack(s);
        File.WriteAllBytes(path,old);
        GameSave.WriteSlot(s,path,SaveKind.Month);
        var info=GameSave.Inspect(path);
        Assert.Equal(new SaveSummary(SaveKind.Month,189,1,Opening.RulerId(s.Memory(0),1)),info.Summary);
        Assert.Equal(old,File.ReadAllBytes(path+".bak"));
        Assert.Null(GameSave.InspectSlot(path,true).Info.Summary);
        var dated=File.ReadAllBytes(path);
        Assert.Equal(old,dated[8..^32]);
        using(var march=new ExpeditionOrder(s,rom,4,[1,2],1,10,100))
            march.Confirm(path,datedSave:true);
        Assert.Equal(SaveKind.March,GameSave.Inspect(path).Summary?.Kind);
        Assert.Equal(dated,File.ReadAllBytes(path+".bak"));
        Assert.False(GameSave.Read(s,rom,path).Backup);
        Assert.Equal(old,SaveSlot.Pack(s));
        var bad=File.ReadAllBytes(path);
        bad[6]=13;
        SHA256.HashData(bad.AsSpan(0,bad.Length-32),bad.AsSpan(bad.Length-32));
        File.WriteAllBytes(path,bad);
        Assert.Throws<InvalidDataException>(()=>GameSave.Inspect(path));
        Assert.True(GameSave.Read(s,rom,path).Backup);
        Assert.Equal(old,SaveSlot.Pack(s));
        GameSave.WriteSlot(s,path,SaveKind.Quick);
        Assert.Equal(dated,File.ReadAllBytes(path+".bak"));
    }

    [Fact]
    public void RejectedRosterNeverReplacesLastRestorableGeneration()
    {
        using var dir=new TempSlot();
        using var s=Map();
        var rom=File.ReadAllBytes(Fixture.Rom);
        string path=dir.FileName("roster.bwh");
        var good=GameSave.Pack(s,new(DraftPage.Military,Hundreds:2));
        File.WriteAllBytes(path+".bak",good);
        // Valid legacy packet and checksum, but this city has no fourth officer.
        var invalid=new CommandDraft(DraftPage.Roster,Focus:3,RosterRow:3);
        File.WriteAllBytes(path,GameSave.Pack(s,invalid));
        Assert.Equal(DraftPage.Roster,GameSave.Inspect(path).Draft);
        Assert.True(GameSave.Read(s,rom,path).Backup);
        GameSave.WriteSlot(s,path,SaveKind.Manual);
        Assert.Equal(good,File.ReadAllBytes(path+".bak"));
        Assert.Equal(DraftPage.Military,GameSave.ReadBackup(s,rom,path).Draft!.Page);
        var current=File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(()=>GameSave.WriteSlot(s,path,SaveKind.Manual,invalid));
        Assert.Equal(current,File.ReadAllBytes(path));
        GameSave.WriteSlot(s,path,SaveKind.Quick);
        Assert.Equal(current,File.ReadAllBytes(path+".bak"));
    }

    [Fact]
    public void EnemyShortcutRestoresItsUnpaidTargetAndChargesOnce()
    {
        using var s=Map();
        var rom=File.ReadAllBytes(Fixture.Rom);
        byte[] data;
        using(var quote=new ScoutOrder(s,rom,4))
            data=GameSave.Pack(s,new CommandDraft(DraftPage.ScoutReview,Hundreds:1,Destination:4),quote);
        using var restored=Assert.IsType<ScoutOrder>(GameSave.Load(s,rom,data).Order);
        Assert.Equal((4,false,3),(restored.Target,restored.Paid,(int)s.Memory(0)[0xf05]));
        restored.Begin();
        Assert.Equal((4,true,2),(restored.Target,restored.Paid,(int)s.Memory(0)[0xf05]));
    }

    [Theory]
    [InlineData(DraftPage.Allocate,false)]
    [InlineData(DraftPage.Review,false)]
    [InlineData(DraftPage.DispatchReview,false)]
    [InlineData(DraftPage.DispatchReview,true)]
    [InlineData(DraftPage.MarchReview,false)]
    public void ResumeAndCancelAfterRestart(DraftPage page,bool moving)
    {
        using var first=Map();
        byte[] rom=File.ReadAllBytes(Fixture.Rom);
        var initial=first.Memory(0);
        var start=first.Memory();
        CommandDraft draft=page switch
        {
            DraftPage.Allocate=>new(page,Hundreds:2),
            DraftPage.Review=>new(page,Investment.Industry,Officer:1),
            DraftPage.DispatchReview=>new(page,Destination:14,Relocate:moving,Gold:10,Rice:1,Mask:2),
            _=>new(page,Officer:1,Destination:4,Gold:10,Rice:100,Mask:6)
        };
        using CityOrder pending=page switch
        {
            DraftPage.Allocate=>new RecruitOrder(first,rom,2),
            DraftPage.Review=>new DomesticOrder(first,rom,Investment.Industry,1),
            DraftPage.DispatchReview when moving=>new TransferOrder(first,rom,14,[1]),
            DraftPage.DispatchReview=>new TransferOrder(first,rom,14,10,1),
            _=>new ExpeditionOrder(first,rom,4,[1,2],1,10,100)
        };
        if (pending is RecruitOrder recruitment)
        {
            Assert.False(recruitment.Adjust(0,true));
            Assert.True(recruitment.Adjust(1,true));
        }
        byte[] data=GameSave.Pack(first,draft,pending);
        byte[] work=first.Memory(),ram=first.Memory(0);
        long frame=first.Frame;
        static void Confirm(CityOrder order)
        {
            switch(order)
            {
                case DomesticOrder d:d.Confirm();break;
                case TransferOrder t:t.Confirm();break;
                case ExpeditionOrder e:e.Confirm();break;
                case RecruitOrder r:Assert.True(r.Adjust(2,true));r.Confirm();break;
            }
        }
        Confirm(pending);
        byte[] result=first.Memory(),resultRam=first.Memory(0);
        var context=first.Context;
        first.Dispose();
        using var fresh=new NesSession(Fixture.Dll,Fixture.Rom);
        var loaded=GameSave.Load(fresh,rom,data);
        Assert.Equal(draft,loaded.Draft);
        Assert.Equal(frame,fresh.Frame);
        Assert.Equal(work,fresh.Memory());
        Assert.Equal(ram,fresh.Memory(0));
        loaded.Order!.Dispose();
        Assert.Equal(initial,fresh.Memory(0));
        Assert.Equal(start,fresh.Memory());
        var again=GameSave.Load(fresh,rom,data);
        Confirm(again.Order!);
        Assert.Equal(result,fresh.Memory());
        Assert.Equal(resultRam,fresh.Memory(0));
        Assert.Equal(context,fresh.Context);
    }

    [Fact]
    public void RosterSelectionAndCommandOriginSurviveWithoutChangingTheMap()
    {
        using var s=Map();
        byte[] rom=File.ReadAllBytes(Fixture.Rom);
        var initial=s.Memory(0);
        var work=s.Memory();
        long frame=s.Frame;
        var officers=DomesticOrder.Officers(initial,11);
        Assert.Equal(new Officer(5,77,79,56,700,59),officers[1]);
        Assert.Equal(officers[0].Id,Opening.RulerId(initial,1));
        Assert.NotEqual(DomesticOrder.Officers(initial,14)[0].Id,Opening.RulerId(initial,1));
        var selection=new CommandDraft(DraftPage.Roster,Focus:1,RosterRow:1);
        foreach(var draft in new[]{selection, new(DraftPage.Target,RosterRow:1),
            new(DraftPage.March,Officer:0,Destination:4,Mask:1,RosterRow:1)})
        {
            byte[] bytes=GameSave.Pack(s,draft);
            Assert.True(bytes.AsSpan().StartsWith("BWH5"u8));
            var restored=GameSave.Load(s,rom,bytes);
            Assert.Equal(draft,restored.Draft);
            Assert.Null(restored.Order);
        }
        var bad=GameSave.Pack(s,selection with { RosterRow=3 });
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,bad));
        Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,selection with { RosterRow=-1 }));
        Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,selection with { Page=DraftPage.Military }));
        var command=new CommandDraft(DraftPage.Review,Investment.Industry,Officer:1,RosterRow:1);
        using (var order=new DomesticOrder(s,rom,Investment.Industry,1))
        {
            Assert.Throws<InvalidDataException>(()=>GameSave.Pack(s,command with { RosterRow=2 },order));
            var saved=GameSave.Pack(s,command,order);
            order.Dispose();
            var restored=GameSave.Load(s,rom,saved);
            Assert.Equal(command,restored.Draft);
            restored.Order!.Dispose();
        }
        Assert.Equal(frame,s.Frame);
        Assert.Equal(work,s.Memory());
        Assert.Equal(initial,s.Memory(0));
    }

    [Fact]
    public void ExpeditionPreservesGoodBackupAndRotatesOnlyIntactMaps()
    {
        using var s=Map();
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var dir=new TempSlot();
        var path=dir.FileName("latest-march.bwh");
        var previous=GameSave.Pack(s,new(DraftPage.Military,Hundreds:2));
        var initial=SaveSlot.Pack(s);
        File.WriteAllBytes(path+".bak",previous);
        Assert.True(GameSave.InspectSlot(path).Backup);
        Assert.True(GameSave.Read(s,rom,path).Backup);
        SaveSlot.Load(s,initial);
        SaveSlot.Write(s,path);
        Assert.Equal(initial,File.ReadAllBytes(path));
        Assert.Equal(previous,File.ReadAllBytes(path+".bak"));
        File.WriteAllBytes(path,initial[..100]);
        void March()
        {
            using var order=new ExpeditionOrder(s,rom,4,[1,2],1,10,100);
            order.Confirm(path);
            Assert.Equal(PlayScene.Battle,s.Context.Scene);
        }
        March();
        Assert.Equal(initial,File.ReadAllBytes(path));
        Assert.Equal(previous,File.ReadAllBytes(path+".bak"));
        Assert.False(GameSave.Read(s,rom,path).Backup);
        Assert.Equal(PlayScene.Map,s.Context.Scene);
        using(var locked=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            var frame=s.Frame;
            Assert.Throws<IOException>(()=>GameSave.InspectSlot(path));
            Assert.True(GameSave.InspectSlot(path,true).Backup);
            Assert.Throws<IOException>(()=>GameSave.Read(s,rom,path));
            Assert.Throws<IOException>(March);
            Assert.Equal(frame,s.Frame);
            Assert.Equal(PlayScene.Map,s.Context.Scene);
            Assert.Equal(DraftPage.Military,GameSave.ReadBackup(s,rom,path).Draft!.Page);
        }
        Assert.Equal(initial,File.ReadAllBytes(path));
        Assert.Equal(previous,File.ReadAllBytes(path+".bak"));
        SaveSlot.Load(s,initial);
        March();
        Assert.Equal(initial,File.ReadAllBytes(path+".bak"));
    }

    [Fact]
    public void WrongDomesticDraftNeverReplacesEitherGeneration()
    {
        using var s=Map();
        var rom=File.ReadAllBytes(Fixture.Rom);
        using var dir=new TempSlot();
        var path=dir.FileName("slot.bwh");
        GameSave.Write(s,path);
        GameSave.Write(s,path,new(DraftPage.Military,Hundreds:2));
        var current=File.ReadAllBytes(path);
        var backup=File.ReadAllBytes(path+".bak");
        using var quote=new DomesticOrder(s,rom,Investment.Industry,1);
        var draft=new CommandDraft(DraftPage.Review,Investment.Industry,Officer:1);
        foreach(var wrong in new[]{draft with {Officer=0},draft with {Investment=Investment.Land}})
        {
            Assert.Throws<InvalidDataException>(()=>GameSave.Write(s,path,wrong,quote));
            Assert.Equal(current,File.ReadAllBytes(path));
            Assert.Equal(backup,File.ReadAllBytes(path+".bak"));
        }
        GameSave.Write(s,path,draft,quote);
        quote.Dispose();
        var restored=GameSave.Read(s,rom,path);
        Assert.Equal(draft,restored.Draft);
        using var order=Assert.IsType<DomesticOrder>(restored.Order);
        order.Confirm();
    }

    [Fact]
    public void DraftValidationAndFallbackLeaveUnrelatedCommandIntact()
    {
        using var s=Map();
        byte[] rom=File.ReadAllBytes(Fixture.Rom);
        string path=Path.Combine(Fixture.Root,"local","test","draft.bwh");
        var valid=new CommandDraft(DraftPage.Supplies,Officer:1,Destination:4,Gold:10,Rice:100,Mask:6);
        GameSave.Write(s,path,valid);
        Assert.Equal(valid.Page,GameSave.Inspect(path).Draft);
        Assert.Equal(new PlayContext(PlayScene.Map,1,11),GameSave.Inspect(path).Context);
        GameSave.Write(s,path,new(DraftPage.Military,Hundreds:3));
        var damaged=File.ReadAllBytes(path);
        damaged[^1]^=1;
        File.WriteAllBytes(path,damaged);
        var recovery=GameSave.Read(s,rom,path);
        Assert.True(recovery.Backup);
        Assert.Equal(valid,recovery.Draft);
        GameSave.Write(s,path,new(DraftPage.Military,Hundreds:4));
        Assert.Equal(valid.Page,GameSave.Inspect(path+".bak").Draft);
        var bad=GameSave.Pack(s,valid);
        bad[9]=11;
        SHA256.HashData(bad.AsSpan(0,bad.Length-32)).CopyTo(bad,bad.Length-32);
        using var quote=new DomesticOrder(s,rom,Investment.Land,0);
        var current=s.Memory();
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,bad));
        Assert.Throws<InvalidDataException>(()=>GameSave.Load(s,rom,bad[..^1]));
        Assert.Equal(current,s.Memory());
        quote.Confirm();
    }
}
