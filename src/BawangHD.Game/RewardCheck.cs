using BawangHD;
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    async Task CheckRewards(Func<Task> frame,Func<int,int,Task> click,Func<Key,Task> key,
        Func<JoyButton,Task> joy,Func<Page,Task> roundTrip,Action<bool,string> require)
    {
        Button Named(string text)=>buttons.Single(b=>b.Text==text);
        void CheckIcon(string name)=>require(Named(name).GetChildren().OfType<TextureRect>().Single()
            is {Texture:not null,MouseFilter:Control.MouseFilterEnum.Ignore},name+" icon");
        Start(); Choose(1); Confirm();
        await frame();
        var before=session!.Memory(0);
        long start=session.Frame;
        await click(1760,852);
        require(page==Page.Roster && Named("赏赐").Disabled,"loyal ruler cannot be awarded");
        CheckIcon("赏赐");
        await click(1312,979);
        require(page==Page.Roster && rosterRow==0,"disabled award");
        await joy(JoyButton.DpadDown);
        await joy(JoyButton.DpadRight);
        for(int i=0;i<3;i++) await joy(JoyButton.DpadDown);
        await CaptureForCheck("reward-roster");
        require(rosterRow==1 && Named("赏赐").HasFocus(),
            $"reward Yu Jin by controller row {rosterRow} focus {buttons.FindIndex(b=>b.HasFocus())}");
        await roundTrip(Page.Roster);
        await joy(JoyButton.A);
        require(page==Page.Reward && Named("10").HasFocus() && Named("宝物　0 件").Disabled,"select gold");
        await key(Key.Right); await key(Key.Enter);
        require(CurrentDraft() is {Page:DraftPage.Award,Gold:20,RosterRow:1},"choose 20");
        await roundTrip(Page.Reward);
        await click(209,682);
        require(CurrentDraft()?.Gold==10 && session.Frame==start,"no simulation while selecting gold");
        await CaptureForCheck("reward-award");
        await joy(JoyButton.DpadDown);
        require(Named("核对指令").HasFocus(),"controller from amount to review");
        await joy(JoyButton.A);
        require(page==Page.RewardReview && reward is {Recipient:5,Previous:86},"award review");
        await roundTrip(Page.RewardReview);
        await joy(JoyButton.B);
        require(Named("10").HasFocus() && session.Frame==start,"keep amount when cancelling");
        await key(Key.Escape);
        require(page==Page.Roster && Named("赏赐").HasFocus() && rosterRow==1 &&
            before.AsSpan().SequenceEqual(session.Memory(0)),"back to Yu Jin");
        await key(Key.Enter);
        await click(258,854);
        await joy(JoyButton.A);
        require(page==Page.Map && status.Text.Contains("86 → 95") && RewardOrder.Loyalty(session.Memory(0),5)==95,
            "award delivered");
        await key(Key.F8);
        require(page==Page.RewardReview && reward?.Recipient==5,"rewind to gold review");
        await key(Key.Enter);
        await click(1760,852);
        await click(163,305);
        require(rosterRow==1 && Named("赏赐").Disabled,"no second award");

        Title(); Start(); Choose(6); Confirm();
        using(var find=new DomesticOrder(session,Rom,Investment.Search,0))
        {
            require(find.Explore().Treasures==2,"find treasure");
            find.FinishSearch();
        }
        ShowMap(12);
        await frame();
        await click(1760,852);
        await click(163,305);
        await click(1312,979);
        await click(655,480);
        require(CurrentDraft() is {Page:DraftPage.Gift,RosterRow:1,Gold:0},"choose treasure");
        await roundTrip(Page.Reward);
        await click(238,854);
        require(CurrentDraft()?.Page==DraftPage.GiftReview,"gift review");
        await CaptureForCheck("reward-gift");
        await roundTrip(Page.RewardReview);
        await click(238,854);
        require(page==Page.Map && session.Memory(0)[400]==1 && RewardOrder.Loyalty(session.Memory(0),219)==94,
            "Li Ru receives one treasure");

        Title(); Start(); Choose(1); Confirm();
        await frame();
        await click(1575,762);
        CheckIcon("赈济百姓");
        await CaptureForCheck("reward-council");
        await click(1660,966);
        require(page==Page.Reward && CurrentDraft() is {Page:DraftPage.Relief,Gold:50,Rice:50},"relief menu");
        await click(135,517);
        await click(135,708);
        require(Named("核对指令").Disabled,"reject zero relief");
        await roundTrip(Page.Reward);
        await key(Key.Escape);
        require(page==Page.Order && Named("赈济百姓").HasFocus(),"return to council");
        await key(Key.Enter);
        await click(875,517);
        await click(875,708);
        require(CurrentDraft() is {Gold:100,Rice:100},"both amounts");
        await CaptureForCheck("reward-relief");
        await roundTrip(Page.Reward);
        await key(Key.Down);
        require(Named("核对指令").HasFocus(),"last quantity to review");
        await key(Key.Enter);
        await roundTrip(Page.RewardReview);
        await click(610,854);
        require(page==Page.Reward && reward==null && session.Frame==start,"full relief cancelled");
        await click(238,854);
        await key(Key.Enter);
        require(page==Page.Map && status.Text.Contains("50 → 61") && session.Memory(0)[363]==61,"relief delivered");
        await key(Key.F8);
        require(page==Page.RewardReview && reward?.Previous==50,"undo to relief review");
        await joy(JoyButton.B);
        await joy(JoyButton.B);
        require(page==Page.Order && before.AsSpan().SequenceEqual(session.Memory(0)),"no resources consumed");
        await joy(JoyButton.A);
        await joy(JoyButton.DpadDown);
        await joy(JoyButton.DpadDown);
        await joy(JoyButton.A);
        require(page==Page.RewardReview && reward is {Gold:50,Rice:50},"controller relief");
        await joy(JoyButton.A);
        require(page==Page.Map && session.Memory(0)[0xf05]==2,"controller relief complete");
    }
}
