using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckFacilities(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Func<Page,Task> roundTrip,Action<bool,string> require)
    {
        Button Named(string text)=>buttons.Single(b=>b.Text==text);
        Start(); Choose(1); Confirm(); ShowMap(14);
        await frame();
        await click(1750,763);
        require(page==Page.Market && Named("学堂").Disabled && Named("出售宝物").Disabled,"Yuzhou two services");
        await key(Key.Right);
        await key(Key.Right);
        require(Named("米市").HasFocus(),"keyboard facility panel");
        await joy(JoyButton.DpadDown);
        require(Named("医馆").HasFocus(),"diagonal clinic");
        await joy(JoyButton.A);
        require(page==Page.Service && Named("返回地图").HasFocus(),"no injury");
        await joy(JoyButton.B);
        require(page==Page.Map && selectedCity==14,"leave clinic");
        Title(); Start(); Choose(3); Confirm(); ShowMap(1);
        await frame();
        await click(1750,763);
        require(page==Page.Service && Named("米市").Disabled,"city without merchant");
        await key(Key.Escape);

        Title(); Start(); Choose(6); Confirm();
        using(var find=new DomesticOrder(session!,Rom,Investment.Search,0))
        {
            require(find.Explore().Treasures==2,"find treasure");
            find.FinishSearch();
        }
        ShowMap(12);
        await frame();
        long start=session!.Frame;
        var before=session.Memory(0);
        await click(1750,763);
        await CaptureForCheck("facility-market");
        await click(1480,834);
        require(page==Page.Sale && saleCount==1 && session.Frame==start,"open sale");
        await click(619,547);
        require(saleCount==2 && Named("+1").Disabled,"all treasure");
        await roundTrip(Page.Sale);
        await click(234,828);
        require(page==Page.SaleReview && sale?.Proceeds==200,"sale review");
        await roundTrip(Page.SaleReview);
        await joy(JoyButton.B);
        require(page==Page.Sale && saleCount==2 && session.Frame==start,"sale cancelled");
        await click(188,551);
        await click(234,828);
        await CaptureForCheck("facility-sale");
        await key(Key.Enter);
        require(page==Page.Map && session.Memory(0)[400]==1 && status.Text.Contains("+100"),"one treasure sold");
        await key(Key.F8);
        require(page==Page.SaleReview && sale?.Quantity==1,"rewind sale");
        await key(Key.Escape);
        await click(1220,925);
        require(page==Page.Service && service==Facility.Academy && buttons[1].Disabled,"academy eligibility");
        await roundTrip(Page.Service);
        await CaptureForCheck("facility-academy");
        await click(218,416);
        require(page==Page.ServiceReview && serviceOrder is { Row:2,Cost:30 },"Lu Bu tuition");
        await roundTrip(Page.ServiceReview);
        await joy(JoyButton.B);
        require(page==Page.Service && buttons[2].HasFocus() && session.Frame==start &&
            before.AsSpan().SequenceEqual(session.Memory(0)),"no payment on cancel");
        await joy(JoyButton.A);
        await joy(JoyButton.A);
        require(page==Page.Map && status.Text.Contains("智力 +9"),"training confirmed");

        LoadProgress(Path.Combine(BaseDir,"local","test","defense-wait240.bwh"));
        require(page==Page.DefenseReport,"load clinic fixture");
        new BattleController(session).ConfirmDefense();
        ShowMap(2);
        await frame();
        await click(1750,763);
        await click(1640,925);
        require(page==Page.Service && service==Facility.Clinic && buttons[0].HasFocus() && buttons[1].Disabled,"only injured");
        await CaptureForCheck("facility-clinic");
        await roundTrip(Page.Service);
        await key(Key.Enter);
        require(page==Page.ServiceReview && serviceOrder is { Row:0,Cost:50 },"Liu Bei cost");
        await roundTrip(Page.ServiceReview);
        await click(217,825);
        require(page==Page.Map && status.Text.Contains("体力 +41"),"first treatment");
        await key(Key.F8);
        require(page==Page.ServiceReview && serviceOrder?.Recipient.Health==21,"rewind clinic");
        await key(Key.Enter);
        await click(1750,763);
        await click(1640,925);
        await joy(JoyButton.A);
        await joy(JoyButton.A);
        require(page==Page.Map && session.Memory(0)[960+222*12]==78,"health capped");
    }
}
