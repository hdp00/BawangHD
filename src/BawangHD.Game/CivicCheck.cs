using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    void CheckMapSymbols(City[] cities,Action<bool,string> require)
    {
        var area=new Rect2(0,122,1440,810);
        var markers=buttons.Take(cities.Length).ToArray();
        var seals=panel.GetChildren().OfType<Label>().Where(l=>area.HasPoint(l.Position)).ToArray();
        var rulers=Opening.Roster(session!.Memory(0));
        require(seals.Length==cities.Count(c=>c.Owner>=0) && seals.All(l=>l.Text.Length==1 &&
            l.MouseFilter==MouseFilterEnum.Ignore),"only one-letter faction seals on the map");
        foreach(var c in cities)
        {
            var button=markers[c.Id];
            var rect=button.GetRect();
            var pin=Pin(c,0,122,1440);
            require(area.Encloses(rect) && rect.Encloses(new Rect2(pin-new Vector2(34,31),new Vector2(69,51))) &&
                rect.Size.X>=78 && rect.Size.Y>=78 && button.Text.Length==0 && button.TooltipText.Length==0 &&
                button.AccessibilityName.StartsWith(c.Name),"unnamed clickable tower "+c.Name);
            require(markers.All(other=>other==button || !rect.Intersects(other.GetRect())),
                "tower controls do not overlap "+c.Name);
            if(c.Owner<0) continue;
            string name=rulers[c.Owner].Name;
            require(seals.Any(l=>rect.Encloses(l.GetRect()) && l.Text==(name.StartsWith("武将")?"继":name[..1])),
                "seal within the same hit area "+c.Name);
        }
    }

    void CheckCityRoutes(Action<bool,string> require)
    {
        var layer=panel.GetChildren().OfType<CityRoads>().Single();
        var buttonsOnMap=panel.GetChildren().OfType<Button>().ToArray();
        var cities=City.ReadOpening(Rom,session!.Memory(0));
        CheckMapSymbols(cities,require);
        require(layer.Selected==11 && layer.Links.Count==64 && layer.Links.Distinct().Count()==64,
            "all strategic roads drawn once, with Yanzhou selected");
        var ordinary=layer.Stroke(false);
        var selected=layer.Stroke(true);
        require(layer.Strategic && ordinary.Width==selected.Width && ordinary.EdgeWidth==selected.EdgeWidth &&
            selected.Edge==ordinary.Edge && selected.Edge.A<.5f && ordinary.Width<=2.5f && ordinary.EdgeWidth<=4f,
            "selection leaves both strategic road widths and the subtle edge unchanged");
        require(ordinary.Ink.A<.6f && selected.Ink.A<.8f && selected.Ink.A>ordinary.Ink.A &&
            selected.Ink.B<ordinary.Ink.B && selected.Ink.R>ordinary.Ink.R,
            "translucent neutral and warm road inks distinguish direct neighbours");
        foreach(var c in cities)
        {
            require(layer.Pins[c.Id]==Pin(c,0,122,1440) && !buttons[c.Id].Disabled,
                "all towers selectable while browsing "+c.Name);
            foreach(var d in cities)
                require(layer.Links.Contains((Math.Min(c.Id,d.Id),Math.Max(c.Id,d.Id)))==Adjacent(c.Id,d.Id),
                    "road matches native adjacency "+c.Name+" "+d.Name);
        }
        require(buttonsOnMap.All(b=>!b.AccessibilityName.StartsWith("定位")) &&
            !panel.GetChildren().OfType<Label>().Any(l=>l.Text=="直达"),"no duplicate neighbour controls");
        require(cities.Where(c=>Adjacent(11,c.Id)).Select(c=>c.Name)
            .SequenceEqual(new[]{"冀州","徐州","洛阳","豫州","扬州"}),"roads include vacant, friendly and enemy cities");
    }

    async Task CheckCivic(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Func<Page,Task> roundTrip,Action<bool,string> require)
    {
        Button Named(string text)=>buttons.Single(b=>b.Text==text);
        Button Header(string column)=>panel.GetNode<Button>("Sort"+column);
        async Task Tap(Button button)
        {
            var center=button.GetGlobalRect().GetCenter();
            await click((int)center.X,(int)center.Y);
        }
        bool LabelAt(string text,int y)=>panel.GetChildren().OfType<Label>().Any(l=>l.Text==text && l.Position.Y==y);
        bool saves=Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--check-saves");
        Start(); Choose(1);
        await frame();
        var preview=new Rect2(700,190,1180,663);
        var previewCities=City.ReadOpening(Rom,session!.Memory(0));
        require(!panel.GetChildren().OfType<Label>().Any(l=>preview.HasPoint(l.Position) &&
            previewCities.Any(c=>c.Name==l.Text)),"no city labels on territory preview");
        string Income()=>panel.GetChildren().OfType<Label>().Single(l=>l.Text.StartsWith("四月收金")).Text;
        var easyIncome=Income();
        await click(333,728);
        require(page==Page.Pick && opening!.Setting==1 && opening.Cursor==1 && Named("标准").HasFocus() &&
            Income()!=easyIncome,"second setting and capital projection");
        await CaptureForCheck("difficulty");
        long frameBefore=session!.Frame;
        await key(Key.Enter);
        require(session.Frame==frameBefore && opening!.Setting==1,"current difficulty keeps the session");
        await joy(JoyButton.DpadRight);
        await joy(JoyButton.A);
        require(opening!.Setting==2 && opening.Cursor==1,"third setting");
        if(saves)
        {
            await roundTrip(Page.Pick);
            require(opening.Setting==2 && opening.Cursor==1,"saved setting");
        }
        await click(167,730);
        require(opening.Setting==0 && opening.Cursor==1 && Income()==easyIncome,"default setting");
        await ClickCampaignButton(click);
        require(page==Page.Map && selectedCity==11 && session.Frame==1430,"open directly in Yanzhou");
        await CaptureForCheck("city-towers");
        CheckCityRoutes(require);
        var links=panel.GetChildren().OfType<CityRoads>().Single().Links;
        var prior=session.Memory(0);
        long beforeMonth=session.Frame;
        await click(1580,770);
        require(page==Page.Order && panel.GetChildren().OfType<Label>().Any(l=>l.Text=="18–26"),"project fee range");
        var icons=panel.GetChildren().OfType<TextureRect>().Where(i=>i.Material==iconMaterial).ToArray();
        require(icons.Length==3 && icons.All(i=>i.Size.X is 37 or 42 && i.Size.X==i.Size.Y &&
            i.MouseFilter==MouseFilterEnum.Ignore),"small command and stock icons do not overlap or intercept rows");
        await CaptureForCheck("project-prices");
        await click(1550,497);
        require(page==Page.Review && chosenOfficer==1,"open quote from intellect cell");
        var firstQuote=pending;
        var quotedAt=session.Frame;
        var quoteRam=session.Memory();
        var quoteSave=session.Memory(0);
        await click(1550,497);
        require(pending==firstQuote && session.Frame==quotedAt,"selecting the same row reuses its quote");
        await click(1550,421);
        require(page==Page.Review && pending!=firstQuote && chosenOfficer==0 && session.Memory()[0x481]==prior[11*32+17],
            "a single click changes the native quote to another officer");
        await click(1550,497);
        require(chosenOfficer==1 && session.Frame==quotedAt && quoteRam.AsSpan().SequenceEqual(session.Memory()) &&
            quoteSave.AsSpan().SequenceEqual(session.Memory(0)),"switching back quotes from the original snapshot");
        await CaptureForCheck("commission-balance");
        await joy(JoyButton.B);
        require(page==Page.Order && session.Frame==beforeMonth && prior.AsSpan().SequenceEqual(session.Memory(0)),
            "return to council without spending");
        await click(1590,173);
        require(investment==Investment.DisasterDefense &&
            panel.GetChildren().OfType<Label>().Any(l=>l.Text=="16–19"),"prevention fee range");
        await joy(JoyButton.B);
        require(page==Page.Map && session.Frame==beforeMonth && prior.AsSpan().SequenceEqual(session.Memory(0)),
            "checking project charges should not advance time");
        await Tap(Named("内政"));
        await Tap(Named("发展产业"));
        await click(1550,497);
        await click(1690,965);
        require(page==Page.Order && pending==null && investment==Investment.Industry && buttons[6].HasFocus() &&
            history.Count==1 && session.Memory(0)[0xf05]==2,"four clicks leave the project and last officer ready");
        await CaptureForCheck("commission-repeat");
        await click(1550,421);
        await click(1690,965);
        require(page==Page.Order && pending==null && history.Count==2 && session.Memory(0)[0xf05]==1,
            "six clicks commission two officers and spend exactly two orders");
        await click(1550,497);
        require(page==Page.Review && pending?.Orders==1 && panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("末令")),
            "last order handoff warning");
        await joy(JoyButton.B);
        await key(Key.F8);
        await key(Key.F8);
        await joy(JoyButton.B);
        await joy(JoyButton.B);
        require(page==Page.Map && session.Frame==beforeMonth && prior.AsSpan().SequenceEqual(session.Memory(0)) &&
            history.Count==0,"rewind both commissions to the original map");
        await Tap(Named("结束本月"));
        require(page==Page.Record && Named("结束本月").HasFocus() &&
            panel.GetChildren().OfType<Label>().Count(l=>l.Text.StartsWith("预计入库"))==2,"income at month review");
        require(Named("结束本月").GetRect().GetCenter().DistanceTo(new Vector2(1672,1034))<180 &&
            !Named("结束本月").GetRect().HasPoint(new Vector2(1672,1034)),"nearby but distinct month confirmation");
        await CaptureForCheck("income");
        await joy(JoyButton.B);
        require(page==Page.Map && session.Frame==beforeMonth && prior.AsSpan().SequenceEqual(session.Memory(0)),
            "viewing forecast spends no orders");
        await click(1760,852);
        require(Named("任命太守").Disabled,"governor cannot replace ruler");
        require(panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("兵种 ") && !l.Text.EndsWith("—")),
            "selected officer troop type");
        var homeRoster=DomesticOrder.Officers(prior,11);
        int strongest=Enumerable.Range(0,homeRoster.Length).OrderByDescending(i=>homeRoster[i].Force).First();
        await joy(JoyButton.DpadUp);
        require(Header("武力").HasFocus(),"roster keyboard sorting entry");
        await joy(JoyButton.A);
        require(Header("武力").HasFocus() && rosterRow==0 && buttons[strongest].Position.Y==198,
            "sorting preserves the original selected officer");
        await joy(JoyButton.DpadDown);
        require(rosterRow==strongest && buttons[strongest].HasFocus(),"first displayed officer uses original slot");
        if(saves) await roundTrip(Page.Roster);
        await Tap(Header("智力"));
        require(rosterRow==strongest && buttons[strongest].Position.Y==198+74*rosterSort.Positions(homeRoster,prior)[strongest],
            "changing order keeps the same officer");
        await Tap(Header("原序"));
        require(buttons[0].Position.Y==198 && session.Frame==beforeMonth && prior.AsSpan().SequenceEqual(session.Memory(0)),
            "reset original officer order without a game action");
        await joy(JoyButton.B);
        ShowMap(14);
        await frame();
        var roads=panel.GetChildren().OfType<CityRoads>().Single();
        require(ReferenceEquals(roads.Links,links) && roads.Selected==14,
            "reuse the cartridge roads while updating the selected city");
        var initial=session!.Memory(0);
        await click(1760,852);
        await click(163,305);
        await click(1640,981);
        require(page==Page.Appoint && governor?.Candidate.Id==29,"candidate governor");
        await CaptureForCheck("appoint");
        if(saves) await roundTrip(Page.Appoint);
        await joy(JoyButton.B);
        require(Named("任命太守").HasFocus() && initial.AsSpan().SequenceEqual(session.Memory(0)),"cancel governor");
        await key(Key.Enter);
        await key(Key.Enter);
        require(page==Page.Roster && session.Memory(0)[465]==29 && session.Memory(0)[0xf05]==3,"new governor free");
        if(saves)
        {
            await key(Key.F8);
            require(page==Page.Appoint && governor?.Previous.Id==130,"restore previous governor");
            await key(Key.Escape);
        }
        await key(Key.Escape);
        ShowMap(11);
        await frame();
        await click(1560,854);
        await click(239,901);
        require(page==Page.Military && !buttons.Any(b=>b.Text.Contains("侦察")) && scout==null,
            "old scouting position no longer issues an order");
        await CaptureForCheck("city-military");
        if(saves)
        {
            Named("− 1,000").GrabFocus();
            await roundTrip(Page.Military);
            require(Named("− 1,000").HasFocus(),"military focus after the retired button");
        }
        await joy(JoyButton.B);
        require(page==Page.Map && selectedCity==11 && session.Memory(0)[0xf05]==3,"return to origin");
        var beforeBrowse=session.Memory(0);
        var workBeforeBrowse=session.Memory();
        long browseFrame=session.Frame;
        int remembered=history.Count;
        var guard=DomesticOrder.Officers(beforeBrowse,4);
        var cities=City.ReadOpening(Rom,beforeBrowse);
        bool At(string text,int x,int y)=>panel.GetChildren().OfType<Label>().Any(l=>l.Text==text && l.Position==new Vector2(x,y));
        void CheckSummary(City city)
        {
            require(page==Page.Map && selectedCity==city.Id && !buttons.Any(b=>b.Text.Contains("侦察")) &&
                At(city.Gold.ToString("N0"),1542,312) && At(city.Rice.ToString("N0"),1751,312) &&
                At(city.Population.ToString("N0"),1542,393) && At(city.Treasures.ToString("N0"),1751,393) &&
                At(city.Land.ToString("N0"),1542,474) && At(city.Industry.ToString("N0"),1751,474) &&
                At($"统治度　{city.Control}",1498,552) && At($"防灾　{city.DisasterDefense}",1688,552) &&
                At(city.Reserve.ToString("N0"),1760,668),"direct city summary "+city.Name);
        }
        CheckSummary(cities[11]);
        var vacantPin=Pin(cities[10],0,122,1440);
        await click((int)vacantPin.X,(int)vacantPin.Y);
        CheckSummary(cities[10]);
        require(Named("城池详情").HasFocus(),"vacant city opens free details");
        await CaptureForCheck("city-empty");
        await joy(JoyButton.A);
        require(page==Page.CityIntel && intelCity==10 && ActiveOrder==null &&
            buttons.Count(b=>b.AccessibilityName.StartsWith("查看"))==cities.Count(c=>Adjacent(10,c.Id)),
            "vacant city presents actual neighbours");
        await CaptureForCheck("city-neighbors");
        await Tap(buttons.Single(b=>b.AccessibilityName=="查看兖州"));
        require(intelCity==11 && selectedCity==10 && session.Context.City==10,"browse adjacent city without moving origin");
        await Tap(Named("定位此城"));
        require(page==Page.Map && selectedCity==11 && Named("内政").HasFocus(),"locate adjacent home city");
        var jizhou=Pin(cities[4],0,122,1440);
        await click((int)jizhou.X,(int)jizhou.Y);
        CheckSummary(cities[4]);
        require(page==Page.Map && selectedCity==4 && Named("查看驻将").HasFocus() &&
            panel.GetChildren().OfType<Label>().Any(l=>l.Text.Contains("带兵")),"enemy garrison on the map");
        await CaptureForCheck("city-enemy");
        await key(Key.Enter);
        var labels=panel.GetChildren().OfType<Label>().Select(l=>l.Text).ToArray();
        require(page==Page.CityIntel && ActiveOrder==null && CurrentDraft()==null &&
            LabelAt(OfficerName(guard[0]),207) && At(cities[4].Gold.ToString("N0"),142,612) &&
            At(cities[4].Rice.ToString("N0"),442,612) && At(cities[4].Population.ToString("N0"),142,660),
            "free roster includes treasury, rice and population");
        require(labels.Contains("兵种") && labels.Count(t=>t is "平" or "山" or "水")==4,"officer troop types");
        await Tap(Header("带兵"));
        require(guard.OrderByDescending(o=>o.Troops).Select((o,i)=>LabelAt(OfficerName(o),207+71*i)).All(v=>v),
            "compare enemy officers by troops");
        await key(Key.Enter);
        require(guard.OrderBy(o=>o.Troops).Select((o,i)=>LabelAt(OfficerName(o),207+71*i)).All(v=>v),
            "ascending troop count");
        await CaptureForCheck("city-intel");
        await Tap(Named("下一城"));
        require(page==Page.CityIntel && Named("下一城").HasFocus() && selectedCity==4 && session.Context.City==4,
            "viewing another garrison preserves map origin");
        await key(Key.F1);
        require(archive!=null && overlay==Overlay.Guide && GuideCity==5 &&
            buttons.Any(b=>b.Text==City.NameOf(5)),"guide follows the displayed city, not the map origin");
        await key(Key.Escape);
        require(archive==null && page==Page.CityIntel && Named("下一城").HasFocus(),"back to the current garrison");
        await joy(JoyButton.B);
        require(page==Page.Map && selectedCity==4 && Named("查看驻将").HasFocus() && history.Count==remembered &&
            session.Frame==browseFrame && beforeBrowse.AsSpan().SequenceEqual(session.Memory(0)) &&
            workBeforeBrowse.AsSpan().SequenceEqual(session.Memory()),"free browse preserves game state and undo");
        if(!saves)
        {
            long marchFrame=session.Frame;
            var beforeMarch=session.Memory(0);
            await Tap(buttons[11]);
            await Tap(Named("出征"));
            await click((int)jizhou.X,(int)jizhou.Y);
            require(page==Page.March && selectedCity==11 && marchTarget==4 && marchRows.Count==0 &&
                session.Context.City==11 && session.Frame==marchFrame,"march from the selected friendly city");
            require(LabelAt(OfficerName(guard[0]),266) && LabelAt(guard.Sum(o=>o.Troops).ToString("N0"),266),
                "defender is the original governor and their led soldiers");
            await Tap(Header("武力"));
            await Tap(buttons[2*strongest]);
            require(marchRows.SetEquals([strongest]) && commander==strongest &&
                LabelAt(OfficerName(homeRoster[strongest]),210) && LabelAt(homeRoster[strongest].Force.ToString(),210),
                "attack comparison follows the sorted officer's original slot");
            await Tap(Header("忠诚"));
            require(marchRows.SetEquals([strongest]) && commander==strongest &&
                LabelAt(homeRoster[strongest].Troops.ToString("N0"),210),"sorting retains selected army");
            await CaptureForCheck("march-comparison");
            await Tap(Header("原序"));
            await joy(JoyButton.B);
            require(page==Page.Target && selectedCity==11,"back to choose attack target");
            await CaptureForCheck("city-targets");
            CheckMapSymbols(cities,require);
            require(buttons[4].HasFocus() && panel.GetChildren().OfType<Label>().Any(l=>l.Position.X>=1440 &&
                l.Text.StartsWith(cities[4].Name+" · ")),"focused target name remains in the sidebar");
            var friendly=Pin(cities[14],0,122,1440);
            await click((int)friendly.X,(int)friendly.Y);
            require(page==Page.Target && selectedCity==11 && session.Frame==marchFrame,
                "a road to a friendly city never enables it as an attack target");
            await joy(JoyButton.B);
            require(page==Page.Map && selectedCity==11 && session.Frame==marchFrame &&
                session.Memory(0).AsSpan().SequenceEqual(beforeMarch),"cancel march without spending");
            return;
        }
        // Old drafts may still ask to return directly to the map after allocating troops.
        byte[] LegacyAllocation()
        {
            using var order=new RecruitOrder(session,Rom,0);
            return GameSave.Pack(session,new(DraftPage.Allocate,First:1,Hundreds:0),order);
        }
        ShowMap(11);
        Resume(GameSave.Load(session,Rom,LegacyAllocation()));
        require(page==Page.Allocate && allocationFromMap && recruitment?.Recruits==0,"restore legacy allocation");
        await joy(JoyButton.B);
        require(page==Page.Map && selectedCity==11 && session.Frame==browseFrame &&
            beforeBrowse.AsSpan().SequenceEqual(session.Memory(0)),"cancel legacy allocation without spending");
        // Exercise old saves without exposing paid scouting in the live command panel.
        byte[] LegacyScout(int target,bool paid)
        {
            using var order=new ScoutOrder(session,Rom,target);
            if(paid) order.Begin();
            return GameSave.Pack(session,new(paid?DraftPage.ScoutMap:DraftPage.ScoutReview,
                Hundreds:2,Destination:target),order);
        }
        Resume(GameSave.Load(session,Rom,LegacyScout(-1,false)));
        require(page==Page.Military && requested==2 && ActiveOrder==null && session.Frame==browseFrame,
            "unpaid military draft returns to the original recruitment plan");
        await joy(JoyButton.B);
        Resume(GameSave.Load(session,Rom,LegacyScout(4,false)));
        require(page==Page.Map && selectedCity==4 && Named("查看驻将").HasFocus() && ActiveOrder==null &&
            session.Frame==browseFrame && beforeBrowse.AsSpan().SequenceEqual(session.Memory(0)) &&
            workBeforeBrowse.AsSpan().SequenceEqual(session.Memory()),"unpaid map draft returns to free intelligence");
        await Tap(Named("返回本军主城"));
        Resume(GameSave.Load(session,Rom,LegacyScout(-1,true)));
        require(page==Page.ScoutMap && session.Memory(0)[0xf05]==2,"resume previously paid mission");
        await roundTrip(Page.ScoutMap);
        CheckMapSymbols(cities,require);
        await click(967,425);
        require(page==Page.ScoutReport && scout?.Target==4,"legacy Jizhou intelligence");
        await roundTrip(Page.ScoutReport);
        await joy(JoyButton.A);
        require(page==Page.ScoutMap && session.Memory(0)[0xf05]==2,"no extra charge");
        await click(833,505);
        require(page==Page.ScoutReport && scout?.Target==12,"legacy Luoyang intelligence");
        await Tap(Named("结束侦察"));
        require(page==Page.Map && selectedCity==11 && session.Memory(0)[0xf05]==2,"return to origin");
        await key(Key.F8);
        require(page==Page.ScoutReport && scout?.Target==12,"rewind report");
        await key(Key.Escape);
        await key(Key.Escape);
        require(page==Page.Map && session.Memory(0)[0xf05]==2,"exit map");
    }
}
