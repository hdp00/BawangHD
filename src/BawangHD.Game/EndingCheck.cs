using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckEndings(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Action<bool,string> require)
    {
        Start(); Choose(1); Confirm();
        using(var command=new ExpeditionOrder(session!,Rom,4,[1,2],1,10,1)) command.Confirm();
        Battle.StartDeployment(); Battle.Place(); Battle.Place();
        Battle.Select(); Battle.PrepareEndDay();
        ShowBattle();
        await frame();
        require(status.Text.Contains("次日军粮不足"),"rice warning");
        await click(1640,753);
        require(page==Page.Regroup && Regroup.Read(session!).Attacking,"attack withdrawal");
        require(lastPhrase?.Id==Phrase.Defeat,"withdrawal phrase");
        require(ReportShows("出征战败","我军粮尽","还有 2 将待撤"),"withdrawal report before choosing a city");
        await CaptureForCheck("attack-withdrawal");
        await joy(JoyButton.A);
        require(archive==null && Regroup.Read(session!).Choosing,"closing the report does not choose a route");
        await joy(JoyButton.A);
        require(!Regroup.Read(session!).Choosing,"choose city");
        await key(Key.Escape);
        require(Regroup.Read(session!).Choosing,"reselect route");
        await click(1584,326);
        await click(240,309);
        await click(643,309);
        require(Regroup.Read(session!).Marked.Count==2,"select both");
        await click(1670,750);
        require(page==Page.Map && selectedCity==11 && ReportShows("撤离完成","撤至兖州"),"back to Yanzhou");
        await key(Key.Enter);
        require(archive==null && page==Page.Map,"dismiss the final withdrawal report");

        // Presentation fixture only. No memory or gameplay state is modified.
        var cities=City.ReadOpening(Rom,session!.Memory(0)).Select(c=>c with {Owner=1}).ToArray();
        DrawUnification(new Unification(201,6,12,1,131,5,78),cities,4);
        await CheckReturnToTitle(frame,click,key,joy,require,"unified-layout");
    }

    async Task CheckReturnToTitle(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Action<bool,string> require,string capture)
    {
        require(lastPhrase?.Id==Phrase.United && accent.Playing,"unification phrase");
        await frame();
        require(GetViewport().GuiGetFocusOwner() is Button {Text:"返回标题"},"ending focus");
        await CaptureForCheck(capture);
        await key(Key.Enter);
        require(archive!=null && overlay==Overlay.ReportQuit,"confirm exit");
        await joy(JoyButton.B);
        require(archive==null && page==Page.Unified,"return to ending");
        await click(246,892);
        await click(899,801);
        require(page==Page.Title && session==null,"exit to title");
        require(!accent.Playing && lastPhrase==null,"ending music stopped");
    }
}
