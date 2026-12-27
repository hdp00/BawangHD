using BawangHD;
using Godot;
using System;
using System.Collections.Generic;

public partial class Main
{
    readonly InputRouter inputRouter=new();

    sealed partial class InputRouter
    {
        int lastController=-1;
        public bool HasStick(int device)=>sticks.ContainsKey(device);

        public bool ConnectionChanged(long device,bool connected)
        {
            sticks.Remove((int)device);
            if(connected || device!=lastController || lastController<0) return false;
            lastController=-1;
            return true;
        }

        public void Track(InputEvent e)
        {
            if(e is InputEventJoypadButton {Pressed:true}) lastController=e.Device;
            else if(e is InputEventKey {Pressed:true} or InputEventMouseButton {Pressed:true}) lastController=-1;
        }

        // One step per tilt, even if a device sends dozens of intermediate readings.
        readonly Dictionary<int,(Vector2 Direction,bool Held)> sticks=new();
        public void NavigateStick(Viewport viewport,InputEventJoypadMotion motion)
        {
            var (v,held)=sticks.GetValueOrDefault(motion.Device);
            if(motion.Axis==JoyAxis.LeftX) v.X=motion.AxisValue;
            else v.Y=motion.AxisValue;
            float magnitude=Math.Max(Math.Abs(v.X),Math.Abs(v.Y));
            sticks[motion.Device]=(v,held?magnitude>.34f:magnitude>=.65f);
            if(held || magnitude<.65f) return;
            var direction=Math.Abs(v.X)>Math.Abs(v.Y)
                ? v.X>0?JoyButton.DpadRight:JoyButton.DpadLeft
                : v.Y>0?JoyButton.DpadDown:JoyButton.DpadUp;
            foreach(bool down in new[]{true,false})
                viewport.PushInput(new InputEventJoypadButton { Device=motion.Device,ButtonIndex=direction,Pressed=down },true);
        }
    }

    void PauseWhenUnfocused()
    {
        if(!smoke && session!=null && archive==null &&
           (page is Page.MonthAdvance or Page.Round || page==Page.Battle && (enemyBriefingRunning || duelStage!=null)))
            OpenMenu();
    }

    void ControllerChanged(long device,bool connected)
    {
        bool disconnected=inputRouter.ConnectionChanged(device,connected);
        if(connected)
        {
            if(archive!=null && overlay==Overlay.Menu && IsInstanceValid(controllerNotice))
                controllerNotice!.Text="已连接手柄，请选择继续游戏。";
            return;
        }
        if(!disconnected || session==null || archive!=null || page==Page.Title) return;
        OpenMenu();
        controllerNotice=TextAt("手柄已断开，可改用鼠标或键盘。",640,248,25,ivory);
    }

    public override void _Input(InputEvent e)
    {
        if(inputRouter.SuppressSecondClick(e,screens,amountHandler!=null)) { GetViewport().SetInputAsHandled(); return; }
        if(e is InputEventJoypadMotion {Axis:JoyAxis.LeftX or JoyAxis.LeftY} axis)
        {
            if(amountHandler==null) inputRouter.NavigateStick(GetViewport(),axis);
            GetViewport().SetInputAsHandled();
            return;
        }
        inputRouter.Track(e);
        if(archive==null && AmountInput(e)) return;
        if(archive==null && page is Page.Order or Page.Review && CouncilWheel(e)) { GetViewport().SetInputAsHandled(); return; }
        if(e is InputEventKey {Keycode:Key.F11,Pressed:true,Echo:false})
        {
            GetViewport().SetInputAsHandled();
            ToggleFullscreen();
            return;
        }
        if(e is InputEventKey {Keycode:Key.F1,Pressed:true,Echo:false})
        {
            GetViewport().SetInputAsHandled();
            if(archive==null || overlay==Overlay.Menu) OpenGuide();
            else if(overlay==Overlay.Guide) ExitGuide();
            return;
        }
        if(archive!=null && overlay==Overlay.Guide && GuideInput(e)) return;
        if (e is InputEventKey { Keycode:Key.M, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Back, Pressed:true })
        {
            soundMuted=!soundMuted;
            SetLevels(true);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (ProgressInput(e)) return;
        if(e is InputEventKey {Keycode:Key.V,Pressed:true} or
            InputEventJoypadButton {ButtonIndex:JoyButton.RightShoulder,Pressed:true} &&
            page is Page.Battle or Page.Round && panel.GetNodeOrNull<Button>("ContinuousOrders") is {} toggle)
        {
            GetViewport().SetInputAsHandled();
            if(!e.IsEcho()) toggle.EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (page==Page.Round && archive==null && activeRound is {EndingDay:false} &&
            e is InputEventKey {Keycode:Key.Space,Pressed:true} or InputEventJoypadButton {ButtonIndex:JoyButton.Y,Pressed:true})
        {
            GetViewport().SetInputAsHandled();
            if(!e.IsEcho()) RequestNewOrders();
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.Q or Key.R, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.LeftShoulder or JoyButton.RightShoulder, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            CycleCity(e is InputEventKey { Keycode:Key.Q } or InputEventJoypadButton {ButtonIndex:JoyButton.LeftShoulder} ? -1 : 1);
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.G, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.X, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            Safe(()=>OpenMarket(false));
            return;
        }
        if (page==Page.Map && e is InputEventKey { Keycode:Key.E, Pressed:true, Echo:false } or
            InputEventJoypadButton { ButtonIndex:JoyButton.Y, Pressed:true })
        {
            GetViewport().SetInputAsHandled();
            Safe(ReviewMonth);
            return;
        }
        if (page==Page.Battle && BattleInput(e)) return;
        if (page!=Page.Title && (e.IsActionPressed("ui_cancel") || e is InputEventMouseButton { ButtonIndex:MouseButton.Right, Pressed:true }))
        {
            GetViewport().SetInputAsHandled();
            PlayEffect(Effect.Back);
            if (page is Page.Review or Page.Search) ReturnFromOrder();
            else if (page==Page.Record) CancelMonth();
            else if (page is Page.MonthAdvance or Page.Round) OpenMenu();
            else if (page is Page.CityReport or Page.DefenseReport or Page.Unified or Page.AllianceTerms) OpenMenu();
            else if (page==Page.Diplomacy) CloseDiplomacy();
            else if (page is Page.SchemeMap or Page.SchemeTarget or Page.SchemeAgent or Page.SchemeReview) BackFromScheme();
            else if (page==Page.AllianceReview) Diplomacy(ally,alliance!.EnvoyRow);
            else if (page==Page.Regroup) BackRegroup();
            else if (page==Page.Succession) BackSuccession();
            else if (page is Page.Market or Page.Sale or Page.Service or Page.Armory) CloseMarket();
            else if (page==Page.Purchase) EditPurchase();
            else if (page==Page.Wares) OpenArmory(shopper);
            else if (page==Page.SaleReview) OpenSale(saleCount);
            else if (page==Page.ServiceReview) OpenService(service,serviceOrder!.Row);
            else if (page==Page.Reward) CloseReward();
            else if (page==Page.RewardReview) EditReward();
            else if (page==Page.MarketReview) OpenMarket(market!.Sell,tradeRice);
            else if (page==Page.Allocate) BackFromAllocation();
            else if (page==Page.DispatchReview) Dispatch();
            else if (page==Page.Roster) ShowMap(selectedCity,focusRoster:true);
            else if (page==Page.Appoint) ShowRoster(rosterRow,7);
            else if (page==Page.ScoutReport) ScoutAgain();
            else if (page==Page.CityIntel) CloseCityIntel();
            else if (page==Page.ScoutMap) EndScouting();
            else if (page==Page.Target) CancelTarget();
            else if (page==Page.MarchReview) BackFromMarchReview();
            else if (page==Page.March) RetargetMarch();
            else if (page==Page.Dispatch) CloseDispatch();
            else if (page is Page.Order or Page.Military or Page.Realm) ShowMap(selectedCity);
            else if (page==Page.Map) OpenMenu();
            else Title();
        }
    }
}
