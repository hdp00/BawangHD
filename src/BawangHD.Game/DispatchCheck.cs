using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckDispatch(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Func<Page,Task> roundTrip,Action<bool,string> require,Action fillJizhou)
    {
        bool Focus(string label)=>buttons.Any(b=>b.Text==label && b.HasFocus());
        bool Disabled(string label)=>buttons.Single(b=>b.Text==label).Disabled;
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--cargo-check"))
        {
            // A read-only map fixture from the 209 campaign. No commands in the route are replayed.
            LoadProgress(System.IO.Path.Combine(BaseDir,"local","test","conquest.bwh"));
            ShowMap(7);
            BeginDispatch();
            var cities=City.ReadOpening(Rom,session!.Memory(0));
            await frame();
            var list=panel.GetNode<ScrollContainer>("DispatchDestinations");
            var last=buttons.Last(b=>b.Name.ToString().StartsWith("DispatchCity"));
            int lastCity=int.Parse(last.Name.ToString()["DispatchCity".Length..]);
            require(list.GetVScrollBar().Visible,"large realm city list scrolls");
            last.GrabFocus();
            await frame();
            require(list.ScrollVertical>0 && list.GetGlobalRect().HasPoint(last.GetGlobalRect().GetCenter()),
                "last destination comes into view when focused");
            await key(Key.Enter);
            require(destination==lastCity,"choose offscreen city by keyboard");
            int alternate=cities.First(c=>DispatchTarget(cities[7],c,false) &&
                CargoLimit.Between(cities[7],c) is {Gold:>=933,Rice:>=1}).Id;
            destination=alternate;
            sendGold=933;
            sendRice=1;
            Dispatch();
            buttons.Single(b=>b.Text.StartsWith(City.NameOf(6))).EmitSignal(BaseButton.SignalName.Pressed);
            require(destination==6 && Disabled("核对指令") && sendGold==933 && sendRice==1 && status.Text.Contains("932"),
                "changing destination preserves excess cargo");
            await roundTrip(Page.Dispatch);
            await CaptureForCheck("dispatch-excess");
            int Warnings()=>panel.GetChildren().OfType<Label>().Count(l=>l.Visible && l.Text=="超额");
            require(Disabled("核对指令") && sendGold==933 && sendRice==1 && Warnings()==2,"restored excess remains editable");
            long at=session.Frame;
            var resources=session.Memory(0);
            foreach(var (gold,rice) in new[]{(933,0),(932,1)})
            {
                try { using var invalid=new TransferOrder(session,Rom,6,gold,rice); require(false,"over limit accepted"); }
                catch(InvalidOperationException e) { require(e.Message.Contains("最多可运"),"reject before input"); }
            }
            await click(360,421);
            require(sendGold==932 && Warnings()==1 && status.Text.Contains("米最多可运"),"reduce excess gold");
            await click(360,581);
            require(sendRice==0 && Warnings()==0 && !Disabled("核对指令") && at==session.Frame &&
                resources.SequenceEqual(session.Memory(0)),"empty space zero, orders intact");
            await click(260,875);
            require(page==Page.DispatchReview,"accept exact cargo limit");
            var receipt=transfer!.Confirm();
            require(receipt.Destination is {Gold:9999,Rice:9999},"exact fit");
            return;
        }
        Start(); Confirm();
        await frame();
        long start=session!.Frame;
        var ram=session.Memory(0);
        await click(1570,944);
        require(page==Page.Dispatch && relocate && destination==5 && Disabled("运输物资") &&
            Focus("调动武将") && Disabled("核对指令"),"Bingzhou has only a neutral destination");
        await click(693,457);
        require(relocate && movingRows.SetEquals([1]) && session.Frame==start &&
            !Disabled("派关羽到西安阳 · 1令") && status.Text.Contains("刘备"),"select Guan Yu and show costs");
        await CaptureForCheck("dispatch-neutral");
        await click(265,880);
        require(page==Page.Map && selectedCity==5 && session.Memory(0)[5*32+17]==38 &&
            session.Memory(0)[0xf05]==ram[0xf05]-1,"Guan Yu takes Xianyang in three clicks");
        await key(Key.F8);
        require(page==Page.Dispatch && movingRows.SetEquals([1]) && session.Frame==start &&
            session.Memory(0).AsSpan().SequenceEqual(ram),"undo direct transfer to editable party");
        await roundTrip(Page.Dispatch);
        await click(622,880);
        require(page==Page.DispatchReview && transfer is {Destination.Owner:-1,VacatesSource:false},
            "optional transfer details");
        await roundTrip(Page.DispatchReview);
        await joy(JoyButton.A);
        require(page==Page.Map && selectedCity==5 && session.Memory(0)[5*32+17]==38,"Guan Yu takes Xianyang");
        await key(Key.F8);
        await joy(JoyButton.B);
        require(page==Page.Dispatch && movingRows.SetEquals([1]) && session.Frame==start &&
            session.Memory(0).AsSpan().SequenceEqual(ram),"undo and cancel partial transfer");
        await key(Key.Escape);
        require(page==Page.Map && selectedCity==2 && Focus("调度"),"back to Bingzhou");

        Title(); Start(); Choose(1); Confirm();
        await frame();
        var before=session.Memory(0);
        await click(1570,944);
        await click(744,266);
        var enemy=Pin(City.ReadOpening(Rom,before)[4],1054,230,824);
        await click((int)enemy.X,(int)enemy.Y);
        require(page==Page.Dispatch && destination==14 && before.AsSpan().SequenceEqual(session.Memory(0)),"reject enemy transfer");
        await click(1736,426);
        require(page==Page.Dispatch && destination==10 && relocate && movingRows.Count==0,"route to vacant city");
        await key(Key.Escape);
        await click(1570,944);
        require(!relocate && destination==14,"supplies default to Yuzhou");
        long departure=session.Frame;
        foreach(string label in new[]{"金数量","米数量","宝物数量"})
        {
            var field=panel.GetChildren().OfType<Button>().Single(b=>b.AccessibilityName==label);
            var row=buttons.Where(b=>b.Position.Y==field.Position.Y).Append(field)
                .OrderBy(b=>b.Position.X).Select(b=>b.GetRect()).ToArray();
            require(row.Length==7 && row.Skip(1).Select((b,i)=>b.Position.X-row[i].End.X).All(gap=>gap==9),
                $"{label} field and adjustment buttons have equal gaps");
        }
        await click(632,420);
        require(sendGold==1 && session.Frame==departure,"add one gold without advancing");
        await click(370,420);
        require(sendGold==0 && session.Frame==departure,"subtract one gold without advancing");
        await click(500,420);
        await key(Key.Kp7);
        await key(Key.Key3);
        await key(Key.KpEnter);
        require(sendGold==73 && amountHandler==null && session.Frame==departure,"enter exact gold without advancing");
        await click(500,585);
        await key(Key.Key9);
        await click(245,880);
        require(page==Page.Dispatch && amountHandler==null && sendRice==0,"outside click dismisses without review");
        await click(501,474);
        await click(896,636);
        await click(501,798);
        require(sendGold==110 && sendRice==330 && sendTreasures==0 &&
            before.AsSpan().SequenceEqual(session.Memory(0)) && session.Frame==departure,"draft sliders respect stock");
        await CaptureForCheck("dispatch-sliders");
        await click(105,474);
        await click(105,636);
        require(sendGold==0 && sendRice==0,"clear dispatch sliders");
        await click(1736,426);
        require(destination==14,"cannot ship to neutral Xuzhou");
        await click(744,266);
        await joy(JoyButton.DpadRight);
        await joy(JoyButton.DpadRight);
        await joy(JoyButton.A);
        require(relocate && destination==10,"choose neutral Xuzhou by controller");
        await click(1607,496);
        require(destination==14,"select friendly castle");
        await click(1736,426);
        require(destination==10,"select neutral castle");
        await click(205,458);
        await click(716,458);
        await click(205,534);
        require(movingRows.SetEquals([0,1,2]),"three officers selected");
        await CaptureForCheck("dispatch-all");
        await click(242,880);
        require(CurrentDraft()?.Page==DraftPage.Abandon && Focus("返回选将"),"safer choice first");
        await CaptureForCheck("dispatch-abandon");
        await roundTrip(Page.DispatchReview);
        require(GameSave.Inspect(SlotPath).Draft==DraftPage.Abandon,"warning saved as warning");
        await key(Key.Enter);
        require(page==Page.Dispatch && movingRows.Count==3 && before.AsSpan().SequenceEqual(session.Memory(0)),
            "accepting default leaves city intact");
        await click(242,880);
        await joy(JoyButton.DpadRight);
        await joy(JoyButton.A);
        require(CurrentDraft()?.Page==DraftPage.DispatchReview && Focus("确认撤空兖州") &&
            before[0xf05]==session.Memory(0)[0xf05],"separate commitment before spending order");
        await CaptureForCheck("dispatch-confirm");
        await roundTrip(Page.DispatchReview);
        await click(225,809);
        var moved=session.Memory(0);
        require(page==Page.Map && selectedCity==10 && moved[11*32]==7 && moved[10*32]==2 &&
            moved[0xf18]==10 && moved[10*32+17]==131 && moved[0xf05]==2,"vacate and relocate capital");
        await CaptureForCheck("dispatch-result");
        await key(Key.F8);
        require(CurrentDraft()?.Page==DraftPage.DispatchReview,"undo to second decision");
        await joy(JoyButton.B);
        require(page==Page.Dispatch && destination==10 && before.AsSpan().SequenceEqual(session.Memory(0)),
            "restore old city and dispatch selection");
        await click(240,880);
        await click(623,803);
        await key(Key.Enter);
        require(page==Page.Map && session.Memory(0).AsSpan().SequenceEqual(moved),"replay both decisions");
        await roundTrip(Page.Map);
        await click(1580,758);
        require(page==Page.Order && selectedCity==10,"new capital accepts further orders");

        Title(); Start(); Choose(1); Confirm();
        for(int i=0;i<2;i++)
        {
            using var record=new RecordOrder(session,Rom);
            record.Confirm(false);
        }
        ShowMap(11);
        await frame();
        await click(1570,944);
        await click(744,266);
        await click(205,458);
        await click(716,458);
        await click(205,534);
        await click(242,880);
        await click(623,803);
        await key(Key.Enter);
        require(page==Page.CityReport && Focus("继续回合") && CityReport.Read(session).Intrigue is
            {Officer:126,Instigator:220,Loyalty:78},"Cao Hong loyalty after relocation");
        await CaptureForCheck("dispatch-discord");
        await roundTrip(Page.CityReport);
        await joy(JoyButton.A);
        require(page==Page.Map && selectedCity==14 && Calendar.Read(session.Memory(0))==new Calendar(189,2,1,3),
            "resume at new capital");
        await key(Key.F8);
        require(page==Page.CityReport,"rewind to discord");
        await click(229,794);
        require(page==Page.Map && selectedCity==14,"read discord by mouse");

        fillJizhou();
        ShowMap(3);
        await frame();
        await click(1570,944);
        await click(743,270);
        await click(1607,403);
        require(page==Page.Dispatch && destination==4 && Disabled("核对指令"),"full Jizhou unavailable");
        await click(205,458);
        require(movingRows.Count==0 && status.Text.Contains("余位不足"),"full city rejected");
        await CaptureForCheck("dispatch-full");
        await click(1813,287);
        await click(205,458);
        require(destination==0 && movingRows.SetEquals([0]),"single officer can relocate");
        await click(1607,403);
        require(Disabled("核对指令") && movingRows.Count==1,"changed destination over capacity");
        await click(244,881);
        require(page==Page.Dispatch,"disabled review cannot spend order");
        await click(205,458);
        require(movingRows.Count==0,"can unmark at capacity");
        await click(200,278);
        require(!relocate && !buttons.Any(b=>b.Text.Contains("空城")),"transport excludes empty cities");

        Title(); Start(); Choose(2); Confirm();
        var realm=session.Memory(0);
        var holdings=City.ReadOpening(Rom,realm).Where(c=>c.Owner==2).ToArray();
        var source=holdings.First(c=>c.Officers>1 && holdings.Any(t=>t.Id!=c.Id && !Adjacent(c.Id,t.Id)));
        var distant=holdings.First(c=>c.Id!=source.Id && !Adjacent(source.Id,c.Id));
        ShowMap(source.Id);
        await frame();
        await click(1570,944);
        require(page==Page.Dispatch && buttons.Count(b=>b.Name.ToString().StartsWith("DispatchCity"))==holdings.Length-1,
            "all other friendly cities offered for transport");
        var pin=Pin(distant,1054,230,824);
        await click((int)pin.X,(int)pin.Y);
        require(destination==distant.Id && !relocate && session.Memory(0).SequenceEqual(realm),"select distant city on map");
        await click(632,420);
        await click(253,880);
        require(page==Page.DispatchReview && transfer is {Gold:1} && transfer.Destination.Id==distant.Id,"review distant cargo");
        await roundTrip(Page.DispatchReview);
        await click(255,808);
        var arrived=City.ReadOpening(Rom,session.Memory(0));
        require(page==Page.Map && arrived[distant.Id].Gold==distant.Gold+1 && arrived[source.Id].Gold==source.Gold-1 &&
            session.Memory(0)[0xf05]==realm[0xf05]-1,"send cargo directly for one order");
        await key(Key.F8);
        await joy(JoyButton.B);
        require(page==Page.Dispatch && destination==distant.Id && session.Memory(0).SequenceEqual(realm),"undo distant cargo");
        await click(744,266);
        require(relocate && destination==distant.Id,"keep distant destination when switching to officers");
        var officer=DomesticOrder.Officers(realm,source.Id)[0];
        await click(205,458);
        await CaptureForCheck("dispatch-distant");
        await click(260,880);
        var settled=session.Memory(0);
        require(page==Page.Map && settled[0xf05]==realm[0xf05]-1 &&
            DomesticOrder.Officers(settled,distant.Id).Any(o=>o.Id==officer.Id) &&
            DomesticOrder.Officers(settled,source.Id).All(o=>o.Id!=officer.Id),"move an officer directly for one order");
    }
}
