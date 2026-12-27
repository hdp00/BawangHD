using Godot;

public partial class Main
{
    // Half of a 23 × 17 watchtower including the centre column. Three logical
    // pixels per tile give whole pixels at both 1280 × 720 and 1920 × 1080.
    static readonly string[] GateRows=[
        ".......#....",
        "......#ggggg",
        "...#..#hhhhh",
        "...#g#hbbbbb",
        "....#ggggggg",
        ".....#######",
        ".....#rwwrww",
        ".#..#hhhhhhh",
        ".#g#hbbbbbbb",
        "..#ggggggggg",
        "##.#########",
        "#s##sb#sssss",
        "#lllsb#llg##",
        ".#llsb#lg##r",
        ".#dlllllg#rr",
        "#sssssllg#rr",
        "############"
    ];
    readonly ImageTexture?[] gates=new ImageTexture?[8];

    ImageTexture Gate(int owner)
    {
        int faction=owner<0?7:owner;
        if(gates[faction] is {} cached) return cached;
        var roof=new Color(owner<0?"495866":Banner[faction]);
        using var sprite=Image.CreateEmpty(23,GateRows.Length,false,Image.Format.Rgba8);
        // Vacant cities keep the stone gate but have no occupied lookout above it.
        for(int y=owner<0?7:0;y<GateRows.Length;y++)
        for(int x=0;x<=11;x++)
        {
            char code=GateRows[y][x];
            if(code=='.') continue;
            Color colour=code switch
            {
                'g'=>new(owner<0?"b9ad91":"ffd579"),
                'r'=>new(y<13?"c44a29":"522b1a"),
                'w'=>new(owner<0?"3c3933":"fff0aa"),
                'b'=>roof,
                'h'=>roof.Lightened(.36f),
                's'=>new("e6d7b4"),
                'l'=>new("bca888"),
                'd'=>new("80766b"),
                _=>new("181b24")
            };
            sprite.SetPixel(x,y,colour);
            if(x!=11) sprite.SetPixel(22-x,y,code=='#'?colour:colour.Darkened(.19f));
        }
        return gates[faction]=ImageTexture.CreateFromImage(sprite);
    }

    void Stronghold(Vector2 center,int owner,bool selected,bool home,float scale=1)
    {
        var texture=Gate(owner);
        var art=new Node2D {Position=center,Scale=new(scale,scale),
            TextureFilter=CanvasItem.TextureFilterEnum.Nearest};
        panel.AddChild(art);
        art.Draw+=()=>
        {
            var bounds=new Rect2(-34,-31,69,51);
            art.DrawRect(new(-32,16,68,6),new Color("18131aba"));
            if(selected || home)
            {
                var trim=new Color(selected?"ffeb74":"f5d896");
                for(int y=owner<0?7:0;y<GateRows.Length;y++)
                {
                    int inset=GateRows[y].IndexOf('#')*3;
                    var line=new Rect2(bounds.Position.X+inset,bounds.Position.Y+y*3,bounds.Size.X-2*inset,3);
                    art.DrawRect(line.Grow(selected?3:1.5f),trim);
                }
            }
            art.DrawTextureRect(texture,bounds,false);
            if(!selected) return;
            art.DrawColoredPolygon([new(-55,-20),new(-55,2),new(-38,-9)],new Color("382714"));
            art.DrawColoredPolygon([new(-52,-15),new(-52,-3),new(-42,-9)],new Color("ffea72"));
        };
    }

    // Pass clicks through the seal to the same button as the tower.
    void CitySeal(Vector2 center,int owner,string ruler,bool selected)
    {
        int x=(int)center.X+20,y=(int)center.Y-44;
        Box(x,y+2,28,30,"141512b0");
        Box(x,y,28,30,selected?"ffeba5":"c7aa72");
        Box(x+1,y+1,26,28,Banner[owner]);
        var seal=TextAt(ruler.StartsWith("武将")?"继":ruler[..1],x,y,20,ivory);
        seal.Size=new(28,30);
        seal.HorizontalAlignment=HorizontalAlignment.Center;
        seal.VerticalAlignment=VerticalAlignment.Center;
    }
}
