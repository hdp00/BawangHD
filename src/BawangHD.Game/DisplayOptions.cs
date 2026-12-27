using System;
using Godot;

public partial class Main
{
    static readonly int[] widths=[1280,1600,1920,2560];
    int windowPreset;
    bool fullscreen;
    Button? modeButton,sizeButton;

    static Vector2I FitWindow(int preset,Vector2I available)
    {
        // Leave room for window borders. Retain the same 16:9 layout on small screens.
        int units=Math.Max(1,Math.Min(widths[preset]/16,Math.Min((available.X-24)/16,(available.Y-56)/9)));
        return new(16*units,9*units);
    }

    void DisplayButtons()
    {
        modeButton=ActionAt("",640,599,304,ToggleFullscreen,false,76);
        sizeButton=ActionAt("",976,599,304,()=>{
            windowPreset=(windowPreset+1)%widths.Length;
            ApplyDisplay();
        },false,76);
        foreach(var b in new[]{modeButton,sizeButton}) b.AddThemeFontSizeOverride("font_size",25);
        modeButton.TooltipText="F11　切换全屏与窗口";
        sizeButton.TooltipText="选择首选窗口大小，超过屏幕时自动缩小。";
        RefreshDisplayButtons();
    }

    void RefreshDisplayButtons()
    {
        if(archive==null || overlay!=Overlay.Sound || !IsInstanceValid(modeButton) || !IsInstanceValid(sizeButton)) return;
        modeButton!.Text=fullscreen?"全屏　·　F11":"窗口　·　F11";
        sizeButton!.Text=fullscreen?"适应屏幕":$"{widths[windowPreset]} × {widths[windowPreset]*9/16}";
        if(fullscreen && sizeButton.HasFocus()) modeButton.GrabFocus();
        sizeButton.Disabled=fullscreen;
    }

    void ToggleFullscreen()
    {
        fullscreen=!fullscreen;
        ApplyDisplay();
    }

    void ApplyDisplay(bool save=true)
    {
        RefreshDisplayButtons();
        if(!smoke)
        {
            var window=GetWindow();
            if(fullscreen) window.Mode=Window.ModeEnum.Fullscreen;
            else
            {
                var screen=DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
                window.Mode=Window.ModeEnum.Windowed;
                if(screen.Size.X>0 && screen.Size.Y>0)
                {
                    window.Size=FitWindow(windowPreset,screen.Size);
                    window.Position=screen.Position+(screen.Size-window.Size)/2;
                }
            }
        }
        if(save) SetLevels(true);
    }
}
