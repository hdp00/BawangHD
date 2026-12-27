using Godot;
using System.Collections.Generic;

public partial class Main
{
    // Rows match the painted sheets. Campaign state keeps using the original officer IDs.
    readonly record struct PortraitCell(int Sheet,int Columns,int X,int Y);
    static readonly Dictionary<string,PortraitCell> Portraits=IndexPortraits();

    static Dictionary<string,PortraitCell> IndexPortraits()
    {
        var cells=new Dictionary<string,PortraitCell>();
        void Add(int sheet,params string[] rows)
        {
            for(int y=0;y<rows.Length;y++)
            {
                var names=rows[y].Split(' ');
                if(names.Length!=rows.Length) throw new System.InvalidOperationException($"画像图集 {sheet} 第 {y+1} 行长度错误。");
                for(int x=0;x<names.Length;x++) cells.Add(names[x],new(sheet,rows.Length,x,y));
            }
        }
        Add(1,
            "刘备 曹操 孙策 袁绍",
            "马腾 刘璋 董卓 吕布",
            "关羽 张飞 赵云 诸葛亮",
            "夏侯惇 司马懿 周瑜 张辽");
        Add(2,
            "颜良 文丑 曹仁 曹洪 夏侯渊",
            "黄盖 甘宁 太史慈 法正 程普",
            "马超 黄忠 魏延 姜维 庞统",
            "于禁 郭嘉 荀彧 许褚 典韦",
            "孙权 陆逊 鲁肃 吕蒙 贾诩");
        Add(3,
            "徐晃 张郃 乐进 李典",
            "徐庶 关平 周仓 庞德",
            "张任 华雄 李儒 周泰",
            "孙乾 糜竺 田丰 孟获");
        Add(4,
            "阿会喃 韦康 伊籍 尹楷 尹赏 越吉",
            "袁熙 袁谭 阎圃 王建 王粲 王双",
            "王忠 王平 王甫 王累 蒯越 蒯良",
            "贾华 华歆 郭汜 郝昭 郭图 郭淮",
            "夏侯霸 夏侯楙 夏侯兰 雅丹 鄂焕 贾范",
            "韩瑛 韩琪 韩玄 关兴 关索 韩遂");
        Add(5,
            "韩当 韩德 韩猛 简雍 义渠 牛金",
            "许攸 妫览 纪灵 金环结 虞翻 刑道荣",
            "严颜 严畯 严纲 吴懿 高干 高翔",
            "黄权 侯成 侯选 公孙渊 公孙康 高定",
            "高览 兀突骨 顾雍 胡车儿 吴兰 崔琰",
            "蔡阳 崔谅 史涣 司马师 司马昭 周善");
        Add(6,
            "周鲂 朱桓 朱然 朱治 朱褒 朱灵",
            "淳于琼 荀谌 蒋干 钟会 蒋琬 尚宠",
            "徐荣 诸葛瑾 诸葛瞻 诸葛恪 徐盛 任峻",
            "任双 申耽 审配 辛毗 辛评 成宜",
            "薛综 全琮 曹睿 曹休 宋宪 曹彰",
            "曹植 曹真 曹丕 曹熊 沮授 苏飞");
        Add(7,
            "孙翊 孙礼 谭雄 张济 张卫 张横",
            "张嶷 赵月 张松 张南 张苞 张翼",
            "陈震 陈武 陈兰 陈琳 程昱 程银",
            "程秉 田畴 董允 邓艾 邓芝 董袭",
            "董茶奴 马延 马玩 马休 马谡 马遵",
            "马岱 马铁 马良 万彧 潘璋 樊稠");
        Add(8,
            "费祎 糜芳 傅婴 文聘 武安国 逢纪",
            "庞柔 步骘 孟达 孟优 雍闿 杨仪",
            "杨洪 杨修 杨阜 雷薄 雷同 李异",
            "李傕 陆绩 李严 李湛 李孚 刘度",
            "留平 刘封 刘晔 廖化 梁兴 凌统",
            "吕凯 吕旷 吕虔 吕翔 吕范 李珪");
        return cells;
    }

    ShaderMaterial? iconMaterial;
    static ShaderMaterial Tint(string code)=>new() { Shader=new Shader { Code="shader_type canvas_item; void fragment() { "+code+" }" } };

    static AtlasTexture? PortraitTexture(string name)
    {
        if(!Portraits.TryGetValue(name,out var p)) return null;
        string path=$"res://art/portraits/officers-{p.Sheet}.png";
        if(!ResourceLoader.Exists(path) || GD.Load<Texture2D>(path) is not {} sheet) return null;
        // Inset the crop to avoid sampling neighbours when rendering small roster icons.
        float pitch=sheet.GetWidth()/(float)p.Columns;
        var region=new Rect2(p.X*pitch,p.Y*pitch,pitch,pitch).Grow(-6);
        return new AtlasTexture {Atlas=sheet,Region=region,FilterClip=true};
    }

    TextureRect PortraitFrame(int x,int y,int side)
    {
        Box(x-2,y-2,side+4,side+4,"bb9255");
        var face=new TextureRect {ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Position=new(x,y),Size=new(side,side),
            TextureFilter=TextureFilterEnum.LinearWithMipmaps,MouseFilter=MouseFilterEnum.Ignore};
        panel.AddChild(face);
        return face;
    }

    bool Portrait(string name,int x,int y,int side)
    {
        if(PortraitTexture(name) is not { } crop) return false;
        PortraitFrame(x,y,side).Texture=crop;
        return true;
    }

    static void LeaveIconSpace(Button button,int pixels)
    {
        foreach(string state in new[]{"normal","hover","pressed","hover_pressed","disabled"})
        {
            if(!button.HasThemeStyleboxOverride(state))
                button.AddThemeStyleboxOverride(state,(StyleBox)button.GetThemeStylebox("normal").Duplicate());
            button.GetThemeStylebox(state).ContentMarginLeft=pixels;
        }
    }

    void CommandIcon(Button button,string file)
    {
        // Game-icons.net original monochrome SVGs. The white shape becomes a gold mask.
        iconMaterial??=Tint("COLOR=vec4(0.96,0.81,0.53,texture(TEXTURE,UV).r);");
        LeaveIconSpace(button,50);
        button.AddThemeFontSizeOverride("font_size",30);
        button.AddChild(new TextureRect { ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Texture=GD.Load<Texture2D>($"res://art/commands/{file}.svg"),
            Material=iconMaterial,Position=new(18,16),Size=new(41,41),TextureFilter=TextureFilterEnum.LinearWithMipmaps,
            MouseFilter=MouseFilterEnum.Ignore,Modulate=button.Disabled?new Color("ffffff66"):Colors.White });
    }
}
