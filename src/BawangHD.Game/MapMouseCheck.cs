using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckMapMouse(Func<Task> frame,Func<int,int,Task> click,Action<bool,string> require)
    {
        Start();Choose(1);Confirm();
        await frame();
        var game=session!;
        var ram=game.Memory(0);
        var work=game.Memory();
        var cities=City.ReadOpening(Rom,ram);
        long start=game.Frame;
        int steps=history.Count;
        void Unchanged(string label)=>require(game.Frame==start && history.Count==steps && ActiveOrder==null &&
            ram.AsSpan().SequenceEqual(game.Memory(0)) && work.AsSpan().SequenceEqual(game.Memory()),label);
        Vector2 Tower(int city)=>Pin(cities[city],0,122,1440);
        Vector2 Seal(int city)=>panel.GetChildren().OfType<Label>()
            .Single(l=>buttons[city].GetRect().Encloses(l.GetRect()) && l.Text.Length==1).GetRect().GetCenter();
        void Move(Vector2 point,bool held=false)=>GetViewport().PushInput(new InputEventMouseMotion {
            Position=point,GlobalPosition=point,ButtonMask=held?MouseButtonMask.Left:0 },true);
        void Press(Vector2 point,bool down,MouseButton button=MouseButton.Left,bool twice=false)
            =>GetViewport().PushInput(new InputEventMouseButton {Position=point,GlobalPosition=point,
                ButtonIndex=button,Pressed=down,DoubleClick=twice},true);
        async Task Back()
        {
            Press(Vector2.Zero,true,MouseButton.Right);
            Press(Vector2.Zero,false,MouseButton.Right);
            await frame();
        }
        Task Tap(Vector2 pt)=>click((int)pt.X,(int)pt.Y);
        Button Find(string caption)=>buttons.Single(b=>b.Text==caption);
        Task ChooseAction(string caption)=>Tap(Find(caption).GetGlobalRect().GetCenter());

        CheckCityRoutes(require);
        foreach(var city in cities)
        {
            foreach(var point in city.Owner<0?new[]{Tower(city.Id)}:new[]{Seal(city.Id),Tower(city.Id)})
            {
                Move(point);
                require(buttons[city.Id].TooltipText.Length==0 && selectedCity==11,
                    "no hover popup or selection change "+city.Name);
            }
        }
        Move(Seal(4));
        await CaptureForCheck("mouse-map-clear");
        Move(Seal(11));Press(Seal(11),true);
        Move(Tower(4),true);Press(Tower(4),false);
        await frame();
        require(page==Page.Map && selectedCity==11,"drag never starts a command");
        Unchanged("hover and drag");

        void ReadOnlySummary(int id)
        {
            require(page==Page.Map && selectedCity==id &&
                panel.GetChildren().OfType<Button>().All(b=>!b.GetRect().Intersects(new Rect2(1480,298,403,415))),
                "no hidden controls over city data "+cities[id].Name);
            require(panel.GetChildren().OfType<Label>().Any(l=>l.Position.X>=1440 && l.Text==cities[id].Name),
                "selected city name in the sidebar "+cities[id].Name);
            if(id==11) return;
            string details=cities[id].Owner<0?"城池详情":"查看驻将";
            require(buttons.Skip(cities.Length).Select(b=>b.Text).SequenceEqual(new[]{"势力概览",details,"返回本军主城"}),
                "no reverse commands from "+cities[id].Name);
        }
        await Tap(Seal(4));
        ReadOnlySummary(4);
        await Tap(Tower(10));
        ReadOnlySummary(10);
        await CaptureForCheck("mouse-vacant");
        await Tap(Seal(11));
        ReadOnlySummary(11);
        foreach(int y in new[]{334,415,497,577})
            foreach(int x in new[]{1570,1770}) await click(x,y);
        foreach(int x in new[]{1535,1650,1810}) await click(x,682);
        require(page==Page.Map && selectedCity==11,"city figures are read-only");
        Unchanged("browse city information");

        await ChooseAction("出征");
        await Tap(Tower(10));
        require(page==Page.March && marchTarget==10 && selectedCity==11 && marchRows.Count==0,
            "march into a vacant city from the chosen origin");
        await Back();await Back();
        await ChooseAction("出征");
        await Tap(Tower(4));
        require(page==Page.March && selectedCity==11 && marchTarget==4 && marchRows.Count==0,"march against enemy");
        await Back();
        require(page==Page.Target && buttons.Take(cities.Length).All(b=>b.TooltipText.Length==0),
            "target cities have no hover popups");
        await Back();
        Unchanged("cancel march routes");

        foreach(int from in new[]{11,14})
        {
            await Tap(Seal(from));
            await ChooseAction("外交");
            await ChooseAction(from==11?"离间":"招揽");
            CheckMapSymbols(cities,require);
            await Tap(Seal(4));
            require(page==Page.SchemeTarget && schemeCity==4 && selectedCity==from && schemeRecruit==(from==14),
                "envoy leaves selected city "+cities[from].Name);
            await Back();
            require(page==Page.SchemeMap && selectedCity==from,"back to the target map");
            await Back();await Back();
        }
        await Tap(Seal(11));
        await ChooseAction("内政");
        await ChooseAction("防灾");
        require(page==Page.Order && investment==Investment.DisasterDefense,"prevention from council");
        await ChooseAction("赈济百姓");
        require(page==Page.Reward && rewardPlan.Page==DraftPage.Relief,"relief from council");
        await Back();
        require(page==Page.Order && investment==Investment.DisasterDefense,"return to council");
        await Back();
        await ChooseAction("军备");
        await ChooseAction("只分兵");
        require(page==Page.Allocate && recruitment?.Recruits==0,"military allocation");
        await Back();
        require(page==Page.Military,"cancel allocation");
        await Back();
        Unchanged("visible command buttons keep orders and random state until confirmed");
        await ChooseAction("结束本月");
        require(page==Page.Record,"open end-of-month check");
        var confirm=Find("结束本月").GetGlobalRect().GetCenter();
        Move(confirm);
        Press(confirm,true,twice:true);Press(confirm,false);
        await frame();
        require(page==Page.Record && recordOrder!=null,"second press cannot confirm a new decision");
        await Back();
        Unchanged("cancel month after double-click");
    }
}
