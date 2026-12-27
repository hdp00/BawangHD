using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    bool ShowsPortrait(string name)
    {
        var face=PortraitTexture(name);
        return face!=null && panel.GetChildren().OfType<TextureRect>().Any(t=>
            t.Visible && t.Texture is AtlasTexture actual && actual.Atlas==face.Atlas && actual.Region==face.Region);
    }

    async void CheckPortraits()
    {
        try
        {
            const int count=237;
            if(Portraits.Count!=count || PortraitTexture("武将 255")!=null)
                throw new InvalidDataException("画像与武将编号数量不符。");
            var regions=new System.Collections.Generic.HashSet<(string,Rect2)>();
            Box(0,0,1920,1080,"091826");
            for(byte id=0;id<count;id++)
            {
                string name=OfficerName(id);
                var face=PortraitTexture(name);
                if(face?.Atlas==null || face.Atlas.GetWidth()!=face.Atlas.GetHeight() ||
                    face.Region.Size.X<156 || face.Region.Size.X!=face.Region.Size.Y ||
                    !new Rect2(Vector2.Zero,face.Atlas.GetSize()).Encloses(face.Region) ||
                    !regions.Add((face.Atlas.ResourcePath,face.Region)))
                    throw new InvalidDataException(name+"的画像缺失、重复或取景错误。");
                int x=14+id%20*95,y=10+id/20*88;
                var icon=PortraitFrame(x+13,y,62);
                icon.Texture=face;
                if(icon.MouseFilter!=MouseFilterEnum.Ignore)
                    throw new InvalidDataException(name+"的画像遮挡点击。");
                TextAt(name,x+44-name.Length*9,y+63,18,ivory);
            }
            await CaptureForCheck("officer-portraits");
            await CheckMarshalArt(count);
            GD.Print($"BWH_PORTRAITS_INPUT_OK {count}");
            Finish();
        }
        catch(Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }

    async Task CheckMarshalArt(int count)
    {
        var uniforms=new System.Collections.Generic.List<byte[]>();
        for(byte id=0;id<count;id++)
        {
            using var blue=TacticalMarshals.Paint(id,true,false);
            using var red=TacticalMarshals.Paint(id,false,false);
            red.FlipX();
            var pixels=blue.GetData();
            var opposite=red.GetData();
            if(blue.GetSize()!=new Vector2I(44,38) || blue.GetUsedRect().Size.X<34 ||
                pixels.AsSpan().SequenceEqual(opposite) || uniforms.Any(other=>other.AsSpan().SequenceEqual(pixels)))
                throw new InvalidDataException(OfficerName(id)+"的战术造型缺失或重复。");
            for(int i=3;i<pixels.Length;i+=4)
                if(pixels[i]!=opposite[i]) throw new InvalidDataException(OfficerName(id)+"换边后轮廓改变。");
            uniforms.Add(pixels);
        }
        if(DisplayServer.GetName()=="headless") return;
        Box(0,0,1920,1080,"102230");
        byte[] sample=[222,38,218,51,153,144,109,75];
        for(int i=0;i<sample.Length;i++)
        {
            int x=i%4*480,y=i/4*540;
            var texture=marshals.Get(sample[i],i%4<2,i==0 || i==3);
            panel.AddChild(new TextureRect {Texture=texture,TextureFilter=TextureFilterEnum.Nearest,
                Position=new(x+42,y+54),Size=texture.GetSize()*9,MouseFilter=MouseFilterEnum.Ignore});
            var label=TextAt(OfficerName(sample[i]),x,y+420,54,gold,true);
            label.Size=new(480,80);
            label.HorizontalAlignment=HorizontalAlignment.Center;
        }
        await CaptureForCheck("tactical-marshals");
    }

    async Task CaptureForCheck(string name)
    {
        if(DisplayServer.GetName()=="headless") return;
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using var image=GetViewport().GetTexture().GetImage();
        if(image.SavePng(Path.Combine(BaseDir,"local",name+".png"))!=Error.Ok)
            throw new IOException("截图失败。");
    }

    bool observeMonth,observeRound;

    bool TryRunScenario(string[] args)
    {
        foreach(string arg in args)
        {
            Func<Task>? run=arg switch
            {
                "--aftermath-input-test"=>RunAftermathScenario,
                "--alliance-input-test"=>RunAlliancesScenario,
                "--armory-input-test"=>RunArmoryScenario,
                "--arts-input-test"=>RunArtsScenario,
                "--backups-input-test"=>RunBackupScenario,
                "--campaign-input-test"=>RunCampaignScenario,
                "--challenge-input-test"=>RunChallengeScenario,
                "--civic-input-test"=>RunCivicScenario,
                "--clasharts-input-test"=>RunClashArtsScenario,
                "--day-input-test"=>RunDayScenario,
                "--defense-input-test"=>RunDefenseScenario,
                "--dispatch-input-test"=>RunDispatchScenario,
                "--display-input-test"=>RunDisplayScenario,
                "--draft-load-test"=>RunLoadScenario,
                "--draft-save-test"=>RunSaveScenario,
                "--ending-input-test"=>RunEndingScenario,
                "--facility-input-test"=>RunFacilitiesScenario,
                "--finale-input-test"=>RunFinaleScenario,
                "--fire-input-test"=>RunFireScenario,
                "--garrison-input-test"=>RunGarrisonScenario,
                "--handoff-input-test"=>RunHandoffScenario,
                "--loss-input-test"=>RunLossScenario,
                "--march-input-test"=>()=>RunVillageScenario(true),
                "--market-input-test"=>RunCommerceScenario,
                "--mission-input-test"=>RunMissionsScenario,
                "--month-input-test"=>RunMonthScenario,
                "--mouse-input-test"=>RunMouseScenario,
                "--offer-input-test"=>RunOfferScenario,
                "--personnel-input-test"=>RunPersonnelScenario,
                "--promotion-input-test"=>RunPromotionScenario,
                "--recruitment-input-test"=>RunRecruitScenario,
                "--reward-input-test"=>RunRewardsScenario,
                "--roster-input-test"=>RunRosterScenario,
                "--round-input-test"=>RunRoundScenario,
                "--scheme-input-test"=>RunSchemesScenario,
                "--search-input-test"=>RunSearchScenario,
                "--sortie-input-test"=>RunSortieScenario,
                "--spoils-input-test"=>RunSpoilsScenario,
                "--stability-input-test"=>RunStabilityScenario,
                "--suspend-input-test"=>RunSuspendScenario,
                "--village-input-test"=>()=>RunVillageScenario(false),
                "--deployment-input-test"=>RunDeploymentScenario,
                "--routes-input-test"=>RunRoutesScenario,
                "--melee-input-test"=>RunMeleeScenario,
                "--siege-input-test"=>RunSiegeScenario,
                "--incoming-input-test"=>RunIncomingScenario,
                "--retreat-input-test"=>RunRetreatScenario,
                "--tactic-input-test"=>RunTacticScenario,
                "--duel-input-test"=>RunDuelScenario,
                "--battle-load-test"=>RunBattleLoadScenario,
                "--battle-input-test"=>RunBattleScenario,
                _=>null
            };
            if(run==null) continue;
            observeMonth=arg is "--month-input-test" or "--handoff-input-test" or "--aftermath-input-test";
            observeRound=arg is "--round-input-test" or "--day-input-test";
            RunScenario(run);
            return true;
        }
        return false;
    }

    async void RunScenario(Func<Task> run)
    {
        try
        {
            await Frame();
            await run();
        }
        catch(Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }

    async Task Frame()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(!observeMonth && page==Page.MonthAdvance && !monthPaused && archive==null) FinishMonthForCheck();
        if(!observeRound && page==Page.Round) FinishRoundForCheck();
    }
    void Require(bool ok,string name)
    {
        if (!ok) throw new InvalidDataException($"Progress test failed: {name} ({page}, {status.Text})");
    }
    void Pump(InputEvent e)=>GetViewport().PushInput(e,true);
    async Task Click(int x,int y)
    {
        var p=new Vector2(x,y);
        Pump(new InputEventMouseMotion { Position=p,GlobalPosition=p });
        foreach(bool down in new[]{true,false})
            Pump(new InputEventMouseButton { Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=down });
        await Frame();
    }
    async Task Press(Key key)
    {
        foreach(bool down in new[]{true,false}) Pump(new InputEventKey { Keycode=key,Pressed=down });
        await Frame();
    }
    async Task Joy(JoyButton button)
    {
        foreach(bool down in new[]{true,false}) Pump(new InputEventJoypadButton { Device=0,ButtonIndex=button,Pressed=down });
        await Frame();
    }
    Task ClickControl(Button button)
    {
        var p=button.GetGlobalRect().GetCenter();
        return Click((int)p.X,(int)p.Y);
    }
    async Task RoundTrip(Page expected)
    {
        await Frame();
        var draft=CurrentDraft();
        long frame=session!.Frame;
        var ram=session.Memory(0);
        var work=session.Memory();
        await Press(Key.F5);
        Require(page==expected && status.Text.StartsWith("已保存"),"save "+expected);
        await Press(Key.F9);
        Require(page==expected && status.Text.StartsWith("已读取") && CurrentDraft()==draft &&
            session.Frame==frame && work.AsSpan().SequenceEqual(session.Memory()) &&
            ram.AsSpan().SequenceEqual(session.Memory(0)),"restore "+expected);
    }

    void FillJizhou()
    {
        // Generate the full city only through native search and transfer orders.
        Title(); Start(); Choose(3); Confirm();
        Require(selectedCity==4,"Yuan Shao capital");
        RecruitGaoGan();
        ReinforceJizhou();
    }
    void RecruitGaoGan()
    {
        using(var find=new DomesticOrder(session!,Rom,Investment.Search,0))
        {
            Require(find.Explore() is {Candidate.Id:68,Fee:55},"hire Gao Gan");
            find.FinishSearch(true);
        }
    }
    void ReinforceJizhou()
    {
        foreach(int source in new[]{1,3})
        {
            ShowMap(source);
            using var move=new TransferOrder(session!,Rom,4,source==1?[1,2]:[1,2,3]);
            move.Confirm();
        }
        ShowMap(4);
    }

    async Task RunMouseScenario()
    {
        await CheckMapMouse(Frame,Click,Require);
        GD.Print("BWH_MOUSE_INPUT_OK");
        Finish();
    }

    async Task RunCivicScenario()
    {
        await CheckCivic(Frame,Click,Press,Joy,RoundTrip,Require);
        GD.Print("BWH_CIVIC_INPUT_OK");
        Finish();
    }

    async Task RunArmoryScenario()
    {
        await CheckArmory(Frame,Click,Press,Joy,RoundTrip,Require);
        GD.Print("BWH_ARMORY_INPUT_OK");
        Finish();
    }

    async Task RunFacilitiesScenario()
    {
        await CheckFacilities(Frame,Click,Press,Joy,RoundTrip,Require);
        GD.Print("BWH_FACILITY_INPUT_OK");
        Finish();
    }

    async Task RunRewardsScenario()
    {
        await CheckRewards(Frame,Click,Press,Joy,RoundTrip,Require);
        GD.Print("BWH_REWARD_INPUT_OK");
        Finish();
    }

    async Task RunDispatchScenario()
    {
        await CheckDispatch(Frame,Click,Press,Joy,RoundTrip,Require,FillJizhou);
        GD.Print("BWH_DISPATCH_INPUT_OK");
        Finish();
    }

    async Task RunLoadScenario()
    {
        await Click(300,625);
        await Click(930,477);
        Require(archive!=null && session==null,"archive from title");
        await Click(1536,254);
        Require(page==Page.Allocate && requested==2 && recruitment?.Troops(1)==800,"restore troop allocation");
        var work=session!.Memory();
        var ram=session.Memory(0);
        await Click(1640,888);
        Require(page==Page.Map && history.Count==1,"commit after restart");
        var committed=session.Memory(0);
        await Joy(JoyButton.Start);
        Require(archive!=null,"controller archive");
        await Click(930,477);
        await Click(406,830);
        Require(page==Page.Allocate && history.Count==0 && work.AsSpan().SequenceEqual(session.Memory()) &&
            ram.AsSpan().SequenceEqual(session.Memory(0)),"rewind recruitment");
        await Click(1640,888);
        Require(page==Page.Map && committed.AsSpan().SequenceEqual(session.Memory(0)),"replayed confirmation");
        await Press(Key.F8);
        await Joy(JoyButton.B);
        Require(page==Page.Military && session.Memory(0)[0xf05]==3,"cancel after rewind");
        GD.Print("BWH_DRAFT_LOAD_OK");
        Finish();
    }

    async Task RunSaveScenario()
    {
        Start(); Choose(2); Confirm(); ShowMap(20);
        var initial=session!.Memory(0);
        await Frame();
        await Click(1580,768);
        await Click(1770,172);
        Require(page==Page.Order && investment==Investment.Search,"search by mouse");
        await Click(1070,419);
        await RoundTrip(Page.Review);
        await Joy(JoyButton.A);
        Require(page==Page.Search && pending?.Report?.Candidate?.Id==233 && pending.Report.Fee==57 &&
            panel.GetChildren().OfType<Label>().Any(l=>l.Text=="吕范"),"candidate");
        await RoundTrip(Page.Search);
        await Press(Key.Enter);
        Require(page==Page.Order && session.Memory(0)[0x294]==233 &&
            City.ReadOpening(Rom,session.Memory(0))[20].Gold==233,"hire");
        await Press(Key.F8);
        Require(page==Page.Search && pending?.Report?.Candidate?.Id==233,"rewind offer");
        await Joy(JoyButton.DpadRight);
        await Joy(JoyButton.A);
        Require(page==Page.Order && session.Memory(0)[0x294]==255 &&
            City.ReadOpening(Rom,session.Memory(0))[20].Gold==290,"decline");
        await Press(Key.F8);
        await Click(1110,849);
        Require(page==Page.Order && initial.AsSpan().SequenceEqual(session.Memory(0)),"cancel search");
        await Frame();
        Title(); Start(); Choose(1); Confirm(); ShowMap(11);
        var original=session!.Memory(0);
        await Frame();
        await Click(1590,768);
        await Click(1590,173);
        Require(page==Page.Order && investment==Investment.DisasterDefense,"disaster prevention");
        await Click(1070,419);
        await RoundTrip(Page.Review);
        await Click(1690,960);
        Require(page==Page.Order && session.Memory(0)[11*32+10]>original[11*32+10],"prevent disaster");
        await Press(Key.F8);
        await Press(Key.Escape);
        await Joy(JoyButton.DpadRight);
        await Joy(JoyButton.A);
        Require(page==Page.Order && investment==Investment.Search,"controller search");
        await Click(1070,419);
        await Press(Key.Enter);
        Require(page==Page.Search && pending?.Report?.Gold==91,"gold discovery");
        await RoundTrip(Page.Search);
        await Click(1660,849);
        Require(page==Page.Order && City.ReadOpening(Rom,session.Memory(0))[11].Gold==311,"gold gain");
        await Press(Key.F8);
        await Joy(JoyButton.B);
        await Press(Key.Escape);
        Require(page==Page.Map && original.AsSpan().SequenceEqual(session.Memory(0)),"rewind discovery");
        await Click(1760,1030);
        Require(page==Page.Record && recordOrder?.Orders==3,"month by mouse");
        await Joy(JoyButton.B);
        Require(page==Page.Map && original.AsSpan().SequenceEqual(session.Memory(0)),"cancel month");
        await Press(Key.E);
        await RoundTrip(Page.Record);
        await Click(1300,897);
        Require(page==Page.Map && history.Count==1 &&
            Calendar.Read(session.Memory(0))==new Calendar(189,1,1,2),"one record");
        await Joy(JoyButton.Y);
        Require(page==Page.Record && recordOrder?.Orders==2,"month by controller");
        await Joy(JoyButton.A);
        Require(page==Page.Map && history.Count==2 && status.Text.StartsWith("月报") &&
            Calendar.Read(session.Memory(0))==new Calendar(189,2,1,3),"finish month");
        var february=session.Memory(0);
        await Press(Key.F8);
        Require(page==Page.Record && recordOrder?.Orders==2 && history.Count==1,"rewind month");
        await Press(Key.Enter);
        Require(page==Page.Map && february.AsSpan().SequenceEqual(session.Memory(0)),"replay month");
        await Press(Key.F9);
        await Press(Key.Escape);
        Require(page==Page.Map && history.Count==0 && original.AsSpan().SequenceEqual(session.Memory(0)),
            "native records leave manual slot unchanged");
        Orders(Investment.Industry);
        await RoundTrip(Page.Order);
        Quote(1);
        await RoundTrip(Page.Review);
        await Click(1690,960);
        Require(page==Page.Order && history.Count==1,"execute investment");
        await Press(Key.F8);
        Require(page==Page.Review && pending!=null,"undo investment");
        await Press(Key.Escape);
        Require(page==Page.Order && original.AsSpan().SequenceEqual(session.Memory(0)),"cancel investment");
        ShowMap(11);
        BeginDispatch();
        sendGold=10; sendRice=1;
        movingRows.Add(1); relocate=true;
        Dispatch(1);
        await RoundTrip(Page.Dispatch);
        ReviewDispatch();
        await RoundTrip(Page.DispatchReview);
        await Joy(JoyButton.B);
        Require(relocate && movingRows.SetEquals([1]) && sendGold==10,"move roster and supply draft");
        relocate=false; Dispatch(); ReviewDispatch();
        await RoundTrip(Page.DispatchReview);
        await Press(Key.Escape);
        ShowMap(11,true);
        await RoundTrip(Page.Target);
        BeginMarch(4);
        await RoundTrip(Page.March);
        marchRows.UnionWith([1,2]); commander=1;
        marchGold=10; marchRice=100;
        MarchRoster(2*commander);
        await RoundTrip(Page.March);
        ReviewMarch();
        await RoundTrip(Page.MarchReview);
        ExecuteMarch();
        Require(page==Page.Battle && Battle.Current.Phase==BattlePhase.Arrival,"march from draft");
        await Joy(JoyButton.A);
        Require(Battle.Current.Phase==BattlePhase.Deployment,"deploy");
        await Press(Key.F8);
        Require(Battle.Current.Phase==BattlePhase.Arrival,"rewind battle");
        await Joy(JoyButton.Start);
        await Click(930,477);
        Require(archive!=null,"battle archive");
        await Click(402,830);
        Require(page==Page.MarchReview && expedition?.Troops==1500,"rewind battle to draft");
        await Press(Key.Escape);
        Require(page==Page.March && session.Memory(0).AsSpan().SequenceEqual(original),"rollback restored march");
        ShowMap(11); Military(2);
        await RoundTrip(Page.Military);
        PrepareRecruitment();
        AdjustTroops(1,true,3);
        Require(page==Page.Allocate && recruitment?.Troops(1)==800,"allocate 100");
        await Press(Key.Tab);
        Require(archive!=null,"keyboard archive");
        await Joy(JoyButton.B);
        Require(archive==null && page==Page.Allocate,"cancel archive");
        await Click(1740,70);
        await Click(930,477);
        await Click(1305,254);
        Require(archive==null && GameSave.Inspect(FileFor(0)).Draft==DraftPage.Allocate,"mouse save to slot 1");
        GD.Print("BWH_DRAFT_SAVE_OK");
        Finish();
    }
}
