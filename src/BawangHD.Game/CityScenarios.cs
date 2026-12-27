using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task RunSearchScenario()
    {
        Start(); Choose(1); Confirm(); ShowMap(11);
        var flow=opening!;
        flow.Advance(120,Pad.A);
        flow.Advance(120,Pad.A);
        flow.Advance(68);
        investment=Investment.Search;
        chosenOfficer=0;
        var searchStart=session!.Memory(0);
        commands.Current=new DomesticOrder(session,Rom,Investment.Search,0);
        BeginSearch();
        Require(page==Page.Search && pending?.Report is {Candidate.Id:99,MayRefuse:true,Fee:0},"special invitation");
        await Frame();
        await CaptureForCheck("search-invitation");
        // Sample the refusal branch with two idle frames at the invitation, never write RAM.
        flow.Advance(2);
        await Click(1390,849);
        var after=session.Memory(0);
        Require(page==Page.Order && status.Text.Contains("谢绝了邀请") &&
            after[0xf05]==searchStart[0xf05]-1 && searchStart.AsSpan(11*32,32).SequenceEqual(after.AsSpan(11*32,32)),
            "refusal preserves stock and roster and spends an order");
        await CaptureForCheck("search-refused");
        FillJizhou();
        Orders(Investment.Search);
        var ten=DomesticOrder.Officers(session!.Memory(0),selectedCity);
        long beforeSort=session.Frame;
        await Click(1510,298);
        var sorted=councilSort.Rows(ten,session.Memory(0));
        Require(councilSort.Column=="智力" && ten[sorted[0]].Intellect==ten.Max(o=>o.Intellect) &&
            session.Frame==beforeSort,"sort ten people across pages");
        async Task ScrollList(MouseButton direction,int x=1320)
        {
            var point=new Vector2(x,500);
            foreach(bool down in new[]{true,false})
                Pump(new InputEventMouseButton {Position=point,GlobalPosition=point,ButtonIndex=direction,Pressed=down});
            await Frame();
        }
        await ScrollList(MouseButton.WheelDown,320);
        Require(firstOfficer==0,"wheel outside list leaves page unchanged");
        await ScrollList(MouseButton.WheelDown);
        await ScrollList(MouseButton.WheelDown);
        Require(firstOfficer==5 && session.Frame==beforeSort && pending==null,"wheel clamps at page two without a quote");
        await ScrollList(MouseButton.WheelUp);
        Require(firstOfficer==0 && session.Frame==beforeSort,"wheel restores first page");
        int pos=Array.FindIndex(sorted,i=>i>=5);
        if(pos>=5) await Click(1340,961);
        await CaptureForCheck("sorted-council");
        buttons[5+pos%5].GrabFocus();
        await RoundTrip(Page.Order);
        await Press(Key.Enter);
        Require(page==Page.Review && chosenOfficer==sorted[pos],"sorted officer sent by original slot");
        await RoundTrip(Page.Review);
        var quoteAt=session.Frame;
        var quote=pending;
        int start=firstOfficer;
        await ScrollList(start==0?MouseButton.WheelDown:MouseButton.WheelUp);
        Require(firstOfficer!=start && chosenOfficer==sorted[pos] && pending==quote && session.Frame==quoteAt,
            "scrolling review preserves the one pending quote");
        await RoundTrip(Page.Review);
        Require(firstOfficer!=start && chosenOfficer==sorted[pos] && session.Frame==quoteAt,
            "restore another page without changing the reviewing officer");
        buttons[7].GrabFocus();
        await RoundTrip(Page.Review);
        Require(firstOfficer!=start && buttons[7].HasFocus() && pending!=null && session.Frame==quoteAt,
            "restore review row focus by original slot");
        await Press(Key.Escape);
        Require(page==Page.Order && firstOfficer==pos/5*5 && session.Frame==beforeSort,"restore sorted page");
        GD.Print("BWH_SEARCH_INPUT_OK");
        Finish();
    }

    async Task RunRecruitScenario()
    {
        Start(); Choose(1); Confirm(); await Frame();
        await Click(1560,854);
        Require(page==Page.Military && requested==1,"military");
        long before=session!.Frame;
        var stock=session.Memory(0);
        var origin=new Vector2(1036,420);
        var end=new Vector2(1799,420);
        Pump(new InputEventMouseMotion {Position=origin,GlobalPosition=origin});
        Pump(new InputEventMouseButton {Position=origin,GlobalPosition=origin,ButtonIndex=MouseButton.Left,Pressed=true});
        Pump(new InputEventMouseMotion {Position=end,GlobalPosition=end,Relative=end-origin,ButtonMask=MouseButtonMask.Left});
        Pump(new InputEventMouseButton {Position=end,GlobalPosition=end,ButtonIndex=MouseButton.Left});
        await Frame();
        Require(requested==11,"drag to recruitment limit");
        await Click(1005,420);
        Require(requested==0,"click to allocate only");
        var wheel=new Vector2(1020,420);
        foreach(bool down in new[]{true,false})
            Pump(new InputEventMouseButton {Position=wheel,GlobalPosition=wheel,ButtonIndex=MouseButton.WheelUp,Pressed=down});
        await Frame();
        Require(requested==1 && session.Frame==before && stock.AsSpan().SequenceEqual(session.Memory(0)),
            "wheel adjusts draft only");
        await Click(1288,596);
        Require(requested==11,"increase by a thousand");
        await Click(1690,596);
        await CaptureForCheck("recruitment");
        await Click(1640,978);
        Require(page==Page.Allocate && recruitment is {Recruits:1100,Cost:220},"recruit at cap");
        await Click(1770,356);
        Require(recruitment!.Troops(1)==1000 && recruitment.Reserve==900,"fill second officer");
        await Click(1402,356);
        Require(recruitment.Troops(1)==0 && recruitment.Reserve==1900,"return troops");
        await CaptureForCheck("allocation");
        await Joy(JoyButton.B);
        Require(page==Page.Military && requested==11 && session!.Memory(0)[0xf05]==3,"cancel quote");
        await Click(1498,596);
        Require(page==Page.Allocate && recruitment is {Recruits:0,Cost:0},"allocate only");
        int troopsBefore=recruitment!.Troops(0);
        await Click(1507,300);
        Require(recruitment.Troops(0)==troopsBefore-100,"transfer to reserve");
        await Click(1640,890);
        Require(page==Page.Map && session!.Memory(0)[0xf05]==2,"confirm allocation");
        var reserveCity=City.ReadOpening(Rom,session.Memory(0))[selectedCity];
        Require(reserveCity.Reserve>=100,"reserve for allocation");
        await Click(1580,850);
        await Click(1498,596);
        Require(page==Page.Allocate && !allocationFromMap && recruitment is {Recruits:0,Cost:0},
            "allocation from military command");
        await Click(1770,300);
        Require(recruitment!.Troops(0)==troopsBefore && recruitment.Reserve==reserveCity.Reserve-100,
            "one-click refill from reserve");
        await Click(1640,890);
        var refilled=City.ReadOpening(Rom,session.Memory(0))[selectedCity];
        Require(page==Page.Map && session.Memory(0)[0xf05]==1 && refilled.Reserve==reserveCity.Reserve-100 &&
            refilled.Soldiers==reserveCity.Soldiers+100 && refilled.Gold==reserveCity.Gold,
            "four clicks refill one officer and spend one order without new recruitment");
        await Press(Key.F8);
        Require(page==Page.Allocate && !allocationFromMap,"restore military allocation entry");
        await Joy(JoyButton.B);
        Require(page==Page.Military && requested==0,"back to the allocation option");
        await Joy(JoyButton.B);
        Require(page==Page.Map && session.Memory(0)[0xf05]==2 &&
            City.ReadOpening(Rom,session.Memory(0))[selectedCity]==reserveCity,"undo allocation");
        GD.Print("BWH_RECRUITMENT_INPUT_OK");
        Finish();
    }

    async Task RunRosterScenario()
    {
        Start(); Choose(1); Confirm();
        await Frame();
        long startFrame=session!.Frame;
        var startRam=session.Memory(0);
        var startWork=session.Memory();
        void Unchanged()=>Require(session.Frame==startFrame && startRam.AsSpan().SequenceEqual(session.Memory(0))
            && startWork.AsSpan().SequenceEqual(session.Memory()),"roster changed original state");
        bool Focused(string name)=>buttons.Any(b=>b.Text==name && b.HasFocus());
        bool Labelled(string name)=>panel.GetChildren().OfType<Label>().Any(l=>l.Text==name);
        bool RoleDetail(string prefix)=>panel.GetChildren().OfType<Label>().Any(l=>
            l.Text.StartsWith(prefix+"　 等级 ") && l.Text.Contains("兵种 "));
        await Click(1760,852);
        Require(page==Page.Roster && rosterRow==0 && buttons[0].HasFocus() && RoleDetail("兖州　·　君主"),"ruler");
        await CaptureForCheck("roster-ruler");
        await Click(1757,65);
        Require(overlay==Overlay.Menu && archive!=null,"roster menu by mouse");
        await Joy(JoyButton.B);
        await Click(164,216);
        await Joy(JoyButton.DpadLeft);
        Require(buttons[0].HasFocus(),"return from officer commands to first row");
        Pump(new InputEventMouseMotion {Position=new(205,374),GlobalPosition=new(205,374)});
        await Frame();
        Require(rosterRow==0,"pointer motion changed officer");
        await Joy(JoyButton.DpadDown);
        Require(rosterRow==1 && Labelled($"带兵　700 人　　 忠诚 {RewardOrder.Loyalty(startRam,5)}"),"Yu Jin");
        await Joy(JoyButton.A);
        Require(Focused("开垦土地"),"focus first project");
        await Joy(JoyButton.DpadLeft);
        Require(buttons[1].HasFocus(),"focus back to Yu Jin");
        await Press(Key.Down);
        Require(rosterRow==2 && Labelled("夏侯惇"),"Xiahou Dun");
        await Press(Key.Right);
        Require(Focused("开垦土地"),"keyboard project");
        await Joy(JoyButton.Start);
        await Joy(JoyButton.B);
        Require(Focused("开垦土地") && rosterRow==2,"close menu with officer");
        await RoundTrip(Page.Roster);
        Require(Focused("开垦土地") && rosterRow==2,"restore selected command");
        Unchanged();
        await CaptureForCheck("roster-seal");
        await Click(1670,697);
        Require(page==Page.Review && chosenOfficer==2 && investment==Investment.Industry &&
            session.Memory()[0x481]==30,"commission selected officer");
        await RoundTrip(Page.Review);
        await Press(Key.Escape);
        Require(page==Page.Roster && rosterRow==2 && Focused("发展产业"),"cancel direct commission");
        Unchanged();
        await Click(163,305);
        Require(rosterRow==1 && Focused("开垦土地"),"mouse select Yu Jin");
        await Click(1700,888);
        Require(page==Page.Target && rosterRow==1,"roster to march");
        await RoundTrip(Page.Target);
        await Click(967,426);
        Require(page==Page.March && marchRows.SetEquals([1]) && commander==1,"initial march selection");
        await ClickControl(buttons[0]);
        Require(commander==0 && marchRows.SetEquals([0,1]),"selected ruler takes command");
        await ClickControl(buttons[2]);
        Require(marchRows.SetEquals([0]),"can deselect original officer");
        await RoundTrip(Page.March);
        await Click(1573,620);
        await Click(1667,775);
        await Click(1733,995);
        await RoundTrip(Page.MarchReview);
        await Joy(JoyButton.B);
        await Joy(JoyButton.B);
        await Click(1670,945);
        Require(page==Page.Roster && rosterRow==1 && Focused("出征"),"cancel target to officer");
        Unchanged();
        await Click(192,987);
        Require(page==Page.Map && selectedCity==11 && Focused("驻将"),"back to map command");
        await Press(Key.R);
        await Click(1760,850);
        Require(RoleDetail("豫州　·　太守") && Labelled("曹仁"),"governor");
        await Click(185,303);
        Require(rosterRow==1 && Labelled("夏侯渊") && RoleDetail("豫州　·　驻将"),"governor subordinate");
        await CaptureForCheck("roster-yuzhou");
        await Press(Key.Escape);
        Require(page==Page.Map && selectedCity==14 && Focused("驻将"),"keyboard close roster");
        Title(); Start(); Choose(2); Confirm(); ShowMap(20);
        await Frame();
        var beforeSearch=session.Memory(0);
        await Click(1760,850);
        await Click(1270,883);
        Require(page==Page.Review && chosenOfficer==0 && investment==Investment.Search,"direct search");
        await Press(Key.Enter);
        Require(page==Page.Search && Labelled("吕范") && pending?.Report?.Fee==57,"same native search");
        await RoundTrip(Page.Search);
        await Press(Key.Enter);
        Require(page==Page.Roster && rosterRow==0 && session.Memory(0)[0x294]==233,"hire via roster");
        await Press(Key.F8);
        await Click(1110,849);
        Require(page==Page.Roster && Focused("搜索") && beforeSearch.AsSpan().SequenceEqual(session.Memory(0)),
            "rewind hire and cancel search");
        await Joy(JoyButton.B);
        ShowMap(17);
        await Frame();
        await Click(1760,850);
        Require(page==Page.Roster && !buttons.Single(b=>b.Text=="出征").Disabled,"vacant neighbor in Jianan");
        await Click(1700,888);
        Require(page==Page.Target && rosterRow==0,"vacant neighbor march");
        await Joy(JoyButton.B);

        FillJizhou();
        await Frame();
        var packedCity=session.Memory(0);
        Require(DomesticOrder.Officers(packedCity,4).Select(o=>(int)o.Id)
            .SequenceEqual(new[]{8,51,191,167,68,7,27,117,9,194}),"full city after transfers");
        await Click(1760,850);
        await Click(150,893);
        Require(page==Page.Roster && rosterRow==9 && Labelled("逢纪"),"last officer");
        await CaptureForCheck("roster-full");
        await RoundTrip(Page.Roster);
        await Press(Key.Enter);
        Require(page==Page.Review && firstOfficer==5 && chosenOfficer==9 && session.Memory()[0x481]==194 &&
            pending?.Cost==18,"last officer original quote");
        await RoundTrip(Page.Review);
        await Click(1060,966);
        Require(page==Page.Roster && rosterRow==9 && Focused("开垦土地") &&
            packedCity.AsSpan().SequenceEqual(session.Memory(0)),"last officer rollback");
        await Joy(JoyButton.DpadLeft);
        await Joy(JoyButton.DpadDown);
        Require(Focused("返回地图"),"last row to back");
        await Joy(JoyButton.DpadUp);
        Require(buttons[9].HasFocus(),"back to last row");
        GD.Print("BWH_ROSTER_INPUT_OK");
        Finish();
    }

    async Task RunCommerceScenario()
    {
        Start(); Confirm(); ShowMap(2);
        var start=session!.Memory(0);
        await Frame();
        await Click(1782,771);
        Require(page==Page.Market && market?.Rate==86 && market.Limit==164,"open market");
        await Click(501,658);
        Require(tradeRice==82,"market half limit");
        await Click(105,658);
        Require(tradeRice==0,"market clear");
        await Click(849,618);
        Require(tradeRice==100,"choose 100 rice");
        await RoundTrip(Page.Market);
        await Click(211,825);
        Require(page==Page.MarketReview && market?.Price==116,"buy quote");
        await RoundTrip(Page.MarketReview);
        await Press(Key.Enter);
        Require(page==Page.Map && City.ReadOpening(Rom,session.Memory(0))[2].Gold==74,"purchase");
        await Press(Key.F8);
        Require(page==Page.MarketReview && market?.Quantity==100,"undo purchase");
        await Joy(JoyButton.B);
        Require(page==Page.Market && tradeRice==100,"edit trade");
        await Press(Key.Escape);
        Require(page==Page.Map && start.AsSpan().SequenceEqual(session.Memory(0)),"cancel trade");
        await Press(Key.G);
        await Joy(JoyButton.DpadRight);
        await Joy(JoyButton.A);
        Require(page==Page.Market && market?.Sell==true,"switch to sell");
        await Click(628,618);
        await Click(208,828);
        Require(page==Page.MarketReview && market?.Price==0,"zero sale warning");
        await Joy(JoyButton.A);
        Require(page==Page.Market && tradeRice==1,"safer default focus");
        await Joy(JoyButton.B);
        await Joy(JoyButton.X);
        Require(page==Page.Market && market?.Sell==false,"controller shortcut");
        await Press(Key.Escape);
        Title(); Start(); Choose(6); Confirm(); ShowMap(12);
        Orders(Investment.Search); Quote(0); ExecuteOrder();
        await Frame();
        await Click(1660,849);
        Require(page==Page.Order && session.Memory(0)[0x190]==2,"search treasure");
        await Press(Key.Escape);
        await Click(1570,954);
        Require(page==Page.Dispatch && destination==8,"route to Changan");
        await Click(624,760);
        Require(sendTreasures==1,"set treasure");
        await RoundTrip(Page.Dispatch);
        await Click(250,872);
        Require(page==Page.DispatchReview && transfer?.Treasures==1,"review cargo");
        await RoundTrip(Page.DispatchReview);
        await Joy(JoyButton.A);
        Require(page==Page.Map && session.Memory(0)[0x190]==1 && session.Memory(0)[0x110]==1,"treasure sent");
        await Press(Key.F8);
        await Joy(JoyButton.B);
        Require(page==Page.Dispatch && sendTreasures==1 && session.Memory(0)[0x190]==2,"undo cargo");
        GD.Print("BWH_MARKET_INPUT_OK");
        Finish();
    }
}
