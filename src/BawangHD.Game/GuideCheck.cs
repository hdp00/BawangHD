using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BawangHD;
using Godot;

public partial class Main
{
    // Exercise scene input, including an IME-style committed string and the
    // default result action. No synthetic input is sent to the simulation.
    async void TestGuide()
    {
        try
        {
            async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            void Require(bool ok,string step)
            {
                if(!ok) throw new InvalidDataException("图鉴检查失败 · "+step);
            }
            void Pump(InputEvent input)=>GetViewport().PushInput(input,true);
            async Task Press(Key key)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventKey { Keycode=key,Pressed=down });
                await Frame();
            }
            async Task PadPress(JoyButton key)
            {
                foreach(bool down in new[]{true,false}) Pump(new InputEventJoypadButton {Device=0,ButtonIndex=key,Pressed=down});
                await Frame();
            }
            async Task Click(float x,float y)
            {
                var p=new Vector2(x,y);
                Pump(new InputEventMouseMotion {Position=p,GlobalPosition=p});
                foreach(bool down in new[]{true,false}) Pump(new InputEventMouseButton {
                    Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=down});
                await Frame();
            }
            bool Shows(string title)=>panel.GetChildren().OfType<Label>().Any(t=>t.Text==title);
            await Frame();
            OpenMenu();
            await Frame();
            await Click(775,690);
            Require(overlay==Overlay.Guide && guide.Player<0 && guide.Officers.Count==237,"标题开局资料");
            await PadPress(JoyButton.B);
            Require(archive!=null && overlay==Overlay.Menu,"手柄返回原菜单");
            CloseArchive();
            Start();
            Choose(0);
            Confirm();
            await Frame();
            var view=GetViewport();
            var start=view.GuiGetFocusOwner();
            var ram=session!.Memory(0);
            var work=session.Memory();
            long frame=session.Frame;
            Require(page==Page.Map && selectedCity==2 && start is Button {Text:"内政"},"年度提醒不抢焦点");
            await Press(Key.F1);
            Require(archive!=null && overlay==Overlay.Guide && guidePages==30,"F1 打开");
            await PadPress(JoyButton.RightShoulder);
            Require(guidePage==1,"手柄翻页");
            await Press(Key.Escape);
            Require(archive==null && view.GuiGetFocusOwner()==start,"保留原页焦点");
            await Click(1328,58);
            Require(overlay==Overlay.Guide && archive!=null && guideFilter==GuideFilter.Current &&
                guideTab==GuideTab.Search && Shows("共 23 条"),"年度提醒列出新增武将");
            await CaptureForCheck("guide-year");
            await Click(1080,220);
            Require(guideTab==GuideTab.Treasure && Shows("蛇矛") && Shows("关王刀") && Shows("圣者之衣"),"特殊货单");
            await CaptureForCheck("guide-treasure");
            await Click(434,305);
            Require(guideFilter==GuideFilter.Available && !Shows("蛇矛") && Shows("普通宝物"),"按本军筛选");
            await Click(618,305);
            Require(guideFilter==GuideFilter.Unclaimed && Shows("蛇矛"),"仅看未获得");
            await Click(1300,221);
            Require(guideTab==GuideTab.Duel && Shows("龙牙刀"),"单挑战利品");
            await Click(1560,220);
            Require(guideTab==GuideTab.Cities && Shows("共 30 条"),"全部城池与设施");
            await Click(837,131);
            guideEdit.InsertTextAtCaret("涪陵");
            await Press(Key.Enter);
            Require(guideTab==GuideTab.Cities && Shows("共 1 条"),"按城市筛选");
            await Click(1315,420);
            Require(guideTab==GuideTab.Stock && guideStockCity==27 && Shows("城内武器店"),"打开本城货单");
            await CaptureForCheck("guide-stock");
            await PadPress(JoyButton.RightShoulder);
            Require(Shows("蛇矛"),"城中限定商品");
            await PadPress(JoyButton.B);
            Require(guideTab==GuideTab.Cities && guideQuery=="涪陵","从货单返回城市");
            await Click(1412,130);
            await Click(831,223);
            Require(guideTab==GuideTab.Arrival && Shows("周瑜"),"势力到任");
            await Click(337,219);
            await Click(837,131);
            Require(guideEdit.HasFocus(),"文字框接收焦点");
            guideEdit.InsertTextAtCaret("诸葛亮");
            await Press(Key.Enter);
            Require(guideQuery=="诸葛亮" && Shows("194 年起") && Shows("尚未到年") &&
                view.GuiGetFocusOwner() is Button {Text:"荆州"},"按名查未出仕武将");
            await CaptureForCheck("guide-name");
            await Click(1412,130);
            await Click(873,129);
            guideEdit.InsertTextAtCaret("曹操");
            await Press(Key.Enter);
            Require(view.GuiGetFocusOwner() is Button {Text:"兖州"},"已出仕武将定位");
            await PadPress(JoyButton.A);
            Require(archive==null && page==Page.Map && selectedCity==11,"手柄确认定位");
            Require(frame==session.Frame && work.AsSpan().SequenceEqual(session.Memory()) &&
                ram.AsSpan().SequenceEqual(session.Memory(0)),"图鉴与定位不改变进度");
            GD.Print("BWH_GUIDE_INPUT_OK");
            Finish();
        }
        catch(Exception e) { GD.PrintErr(e.ToString()); Shutdown(1); }
    }
}
