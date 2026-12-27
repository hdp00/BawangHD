using Godot;

public partial class Main
{
    // Inset bands share the same spacing and contrast across map, battle and modal menus.
    void Band(int x,int y,int w,int h,string start,string end,bool vertical=false)
    {
        var texture=new GradientTexture2D {
            Width=vertical?1:256,Height=vertical?256:1,
            Gradient=new Gradient {Colors=[new Color(start),new Color(end)]},
            FillTo=vertical?Vector2.Down:Vector2.Right
        };
        // Set IgnoreSize first, otherwise Godot expands short bands to the texture's 256 px minimum.
        panel.AddChild(new TextureRect {ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Texture=texture,Position=new(x,y),Size=new(w,h),MouseFilter=MouseFilterEnum.Ignore});
    }

    void CommandSurface(int split)
    {
        Band(0,0,1920,1080,"142933","080f17",true);
        Band(split,0,1920-split,1080,"213844","101e29",true);
        Band(split,0,1920-split,200,"304e54","20333f00",true);
        Box(split,0,2,1080,"a48a58");
        Box(split+2,0,1920-split-2,6,"ceab68");
        Band(split+2,6,17,1074,"07111862","07111800");
    }

    Label CopyAt(string text,int x,int y,int width,int size,Color color)
    {
        var label=TextAt(text,x,y,size,color);
        label.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        label.Size=new(width,0);
        label.AddThemeConstantOverride("line_spacing",6);
        return label;
    }

    static void StyleAction(Button b,bool primary,bool destructive=false)
    {
        foreach(string key in new[]{"normal","hover","pressed","focus","hover_pressed","disabled"})
        {
            bool focus=key=="focus",off=key=="disabled",hover=key=="hover",down=key is "pressed" or "hover_pressed";
            string fill=off?"101c2585":destructive?(hover?"943f36":"562d2b"):
                primary?(hover?"286e72":down?"10383e":"195356"):
                hover?"364f60":down?"132733":"203543";
            string border=focus?"ffdf90":hover?"ffe2ac":off?"374956":destructive?"cc775d":primary?"76bdb6":"4a6371";
            var style=new StyleBoxFlat {BgColor=new(fill),DrawCenter=!focus,BorderColor=new(border)};
            style.SetCornerRadiusAll(8);
            style.SetBorderWidthAll(focus?3:primary?2:1);
            style.SetContentMarginAll(2);
            if(!focus && !off)
            {
                style.BorderWidthLeft=primary?6:1;
                style.ShadowSize=down?0:3;
                style.ShadowOffset=new(0,2);
                style.ShadowColor=new("010b1340");
            }
            b.AddThemeStyleboxOverride(key,style);
            b.AddThemeColorOverride("font_"+(key=="normal"?"":key+"_")+"color",
                off?new("879aa5"):destructive?new("ffdfc7"):primary||hover?Colors.White:new("e0edf1"));
        }
    }
}
