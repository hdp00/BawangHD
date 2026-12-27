using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckArmory(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Func<Page,Task> roundTrip,Action<bool,string> require)
    {
        Button Named(string name)=>buttons.Single(b=>b.Text==name);
        Start(); Choose(6); Confirm();
        using(var find=new DomesticOrder(session!,Rom,Investment.Search,0))
        {
            find.Explore();
            find.FinishSearch();
        }
        ShowMap(12);
        await frame();
        var ram=session!.Memory(0);
        long first=session.Frame;
        await key(Key.G);
        for(int i=0;i<4;i++) await joy(JoyButton.DpadRight);
        require(Named("武器店").HasFocus(),"controller enters armory");
        await joy(JoyButton.A);
        require(page==Page.Armory && buttons[0].HasFocus(),"armory selection");
        await click(178,411);
        require(page==Page.Wares && category==2 && shopper==2,"Lu Bu equipped");
        await joy(JoyButton.B);
        require(page==Page.Armory && buttons[2].HasFocus(),"keep officer");
        await CaptureForCheck("armory-roster");
        await roundTrip(Page.Armory);
        await key(Key.Enter);
        await key(Key.Right);
        await key(Key.Enter);
        require(category==3 && buttons[3].HasFocus(),"armor tab");
        await roundTrip(Page.Wares);
        await CaptureForCheck("armory-goods");
        await click(377,755);
        require(page==Page.Purchase && Named("返回货单").HasFocus() && purchase?.Item.Id==29,"repeat purchase warning");
        await CaptureForCheck("armory-replace");
        await key(Key.Enter);
        require(page==Page.Wares && buttons[7].HasFocus() && first==session.Frame,"return to old armor");
        await click(204,314);
        await joy(JoyButton.DpadDown);
        require(buttons[4].HasFocus(),"first item");
        await joy(JoyButton.A);
        require(page==Page.Purchase && purchase is {Item.Id:1,Item.Price:70},"sword price");
        await roundTrip(Page.Purchase);
        await key(Key.Escape);
        require(page==Page.Wares && first==session.Frame && ram.AsSpan().SequenceEqual(session.Memory(0)),"cancel purchase");
        await key(Key.Enter);
        await click(224,822);
        require(page==Page.Map && session.Memory(0)[960+218*12+10]==0xa1 && status.Text.Contains("飞剑"),"replace weapon");
        await key(Key.F8);
        require(page==Page.Purchase && purchase?.Item.Id==1,"rewind to purchase");
        await joy(JoyButton.B);
        await joy(JoyButton.B);
        await joy(JoyButton.B);
        require(page==Page.Map && ram.AsSpan().SequenceEqual(session.Memory(0)),"return without loss");
        Title(); Start(); Choose(1); Confirm(); ShowMap(14);
        await frame();
        await click(1758,774);
        require(page==Page.Market && Named("武器店").Disabled,"city without store");
    }
}
