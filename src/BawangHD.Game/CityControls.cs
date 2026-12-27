using Godot;
using System;

public partial class Main
{
    // Mouse-only projection of a draft value. Keep the existing adjustment
    // buttons as the focus targets and preserve their saved ordinal numbers.
    HSlider AmountSlider(string label,int x,int y,int width,int maximum,int current,Action<int> edit)
    {
        var slider=new HSlider
        {
            // A zero-width range puts Godot's thumb at 100% for empty stock.
            Position=new(x,y),Size=new(width,40),MinValue=0,MaxValue=Math.Max(1,maximum),Step=1,Value=current,
            Editable=maximum>0,FocusMode=FocusModeEnum.None,AccessibilityName=label,
            MouseDefaultCursorShape=maximum>0?CursorShape.PointingHand:CursorShape.Arrow,
            TooltipText=maximum>0?"拖动调整数量，滚轮微调":"无可用数量"
        };
        foreach(string key in new[]{"slider","grabber_area","grabber_area_highlight"})
        {
            var track=new StyleBoxFlat
            {
                BgColor=new Color(key=="slider"?"384e5d":key=="grabber_area"?"d8aa66":"ffda92")
            };
            track.SetCornerRadiusAll(6);
            track.ContentMarginTop=track.ContentMarginBottom=6;
            slider.AddThemeStyleboxOverride(key,track);
        }
        slider.ValueChanged+=value=>edit((int)value);
        panel.AddChild(slider);
        return slider;
    }

    // The editable field is an alternate mouse route. Keep the original +/- keys
    // in keyboard and controller navigation, and their indices in saved drafts.
    Button AmountField(string label,int x,int y,int width,int height,int limit,Func<int> get,Action<int> edit)
    {
        var field=ActionAt(get().ToString("N0"),x,y,width,
            ()=>EditAmount(label,x+width/2,limit,get(),edit),false,height);
        buttons.Remove(field);
        field.AccessibilityName=label+"数量";
        field.TooltipText="点数字精确输入";
        field.FocusMode=FocusModeEnum.None;
        field.Disabled=limit==0 && get()==0;
        field.AddThemeFontSizeOverride("font_size",28);
        field.AddThemeColorOverride("font_color",gold);
        return field;
    }

    Func<InputEvent,bool>? amountHandler;
    bool AmountInput(InputEvent e)=>amountHandler?.Invoke(e)??false;

    void EditAmount(string label,int center,int limit,int current,Action<int> edit)
    {
        if(amountHandler!=null) return;
        int x=Math.Clamp(center-249,30,1920-528);
        var shade=Box(0,0,1920,1080,"030d16aa");
        shade.Name="AmountPad";
        shade.MouseFilter=MouseFilterEnum.Stop;
        shade.TreeExiting+=()=>amountHandler=null;
        void Close()
        {
            panel.RemoveChild(shade);
            shade.QueueFree();
        }
        Box(x,220,498,640,"ad945e").Reparent(shade,false);
        Box(x+2,222,494,636,"102431").Reparent(shade,false);
        TextAt(label,x+28,243,31,ivory,true).Reparent(shade,false);
        TextAt($"上限 {limit:N0}",x+302,247,25,muted).Reparent(shade,false);
        Box(x+28,302,442,78,"091825").Reparent(shade,false);
        var display=TextAt("",x+42,312,37,gold);
        display.Reparent(shade,false);
        var warning=TextAt("超过上限",x+305,324,25,new Color("ff9b81"));
        warning.Reparent(shade,false);

        int value=current;
        bool replace=true;
        Button KeyButton(string text,int left,int top,int width,Action action,bool main=false)
        {
            var b=ActionAt(text,x+left,top,width,action,main,70);
            b.FocusMode=FocusModeEnum.None;
            buttons.Remove(b);
            b.Reparent(shade,false);
            return b;
        }
        void Accept()
        {
            if(value>limit) return;
            Close();
            edit(value);
        }
        var apply=KeyButton("填入数量",256,760,214,Accept,true);
        KeyButton("取消",28,760,212,Close);
        void Show(int amount,bool overwrite=false)
        {
            replace=overwrite;
            value=amount;
            display.Text=amount.ToString("N0");
            warning.Visible=apply.Disabled=amount>limit;
        }
        void Digit(int n)
        {
            if(replace || value<10000) Show((replace?0:value)*10+n);
        }
        Show(value,true);
        for(int i=0;i<9;i++)
        {
            int n=i+1;
            KeyButton(n.ToString(),28+i%3*112,402+i/3*84,104,()=>Digit(n));
        }
        KeyButton("清空",28,654,104,()=>Show(0));
        KeyButton("0",140,654,104,()=>Digit(0));
        KeyButton("退格",252,654,104,()=>Show(value/10));
        KeyButton("10",364,402,106,()=>Show(10,true)).Disabled=limit<10;
        KeyButton("100",364,486,106,()=>Show(100,true)).Disabled=limit<100;
        KeyButton("半数",364,570,106,()=>Show(limit/2,true));
        KeyButton("最大",364,654,106,()=>Show(limit,true));
        amountHandler=e=>
        {
            if(e is InputEventMouseButton {Pressed:true} mouse &&
               (mouse.ButtonIndex==MouseButton.Right || mouse.ButtonIndex==MouseButton.Left &&
               !new Rect2(x,220,498,640).HasPoint(mouse.Position)))
                Close();
            else if(e is InputEventKey {Pressed:true,Echo:false} key)
            {
                switch(key.Keycode)
                {
                    case >=Key.Key0 and <=Key.Key9: Digit((int)key.Keycode-(int)Key.Key0); break;
                    case >=Key.Kp0 and <=Key.Kp9: Digit((int)key.Keycode-(int)Key.Kp0); break;
                    case Key.Backspace: Show(value/10); break;
                    case Key.Delete: Show(0); break;
                    case Key.Enter or Key.KpEnter: Accept(); break;
                    case Key.Escape: Close(); break;
                }
            }
            else if(e is InputEventJoypadButton {Pressed:true} joy)
            {
                if(joy.ButtonIndex==JoyButton.B) Close();
                if(joy.ButtonIndex==JoyButton.A) Accept();
            }
            else if(e is not (InputEventKey or InputEventJoypadButton)) return false;
            GetViewport().SetInputAsHandled();
            return true;
        };
    }

    void CityIcon(string file,int x,int y,int size)
    {
        iconMaterial??=Tint("COLOR=vec4(0.96,0.81,0.53,texture(TEXTURE,UV).r);");
        panel.AddChild(new TextureRect
        {
            // Ignore the SVG's native minimum before assigning its texture.
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Texture=GD.Load<Texture2D>($"res://art/commands/{file}.svg"),
            Material=iconMaterial,Position=new(x,y),Size=new(size,size),
            TextureFilter=TextureFilterEnum.LinearWithMipmaps,
            MouseFilter=MouseFilterEnum.Ignore
        });
    }

    void StatCell(int x,int y,int width,int value,int max,string tint)
    {
        TextAt(value.ToString("N0"),x,y,24,ivory);
        Meter(x,y+37,width,value,max,tint);
    }

    // Aligned balances are based on the existing quote, including caps and
    // rounding already applied by the native transaction.
    void Balance(int y,string label,string icon,int from,int to,int offset=0)
    {
        Box(104+offset,y,800,72,"172d3e");
        CityIcon(icon,122+offset,y+15,42);
        TextAt(label,185+offset,y+15,27,muted);
        TextAt(from.ToString("N0"),326+offset,y+13,29,ivory);
        TextAt("→",463+offset,y+11,30,muted);
        TextAt(to.ToString("N0"),533+offset,y+13,29,ivory);
        int delta=to-from;
        TextAt(delta.ToString("+#,0;-#,0;—"),716+offset,y+14,27,
            delta<0?new Color("ffac8e"):delta>0?new Color("7fd4ae"):muted);
    }
}
