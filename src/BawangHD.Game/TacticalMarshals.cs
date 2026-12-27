using Godot;
using System.Collections.Generic;

// The E design occupies the top 38 rows of the tile. Colour and facing
// follow the current army, while the costume travels with the officer.
internal sealed class TacticalMarshals
{
    const int Width=TacticalChart.Cell,Height=38;
    enum Crest { Streamer, Hook, Short, Fork, Fan, GreenScarf, Headband, Scholar, Twin, White }
    enum Beard { Bare, Bushy, Pointed, Trimmed, Long, Grey }
    enum Hem { Plain, Silver, Braid, Split }
    enum Mail { Steel, Ink, Pearl }
    readonly record struct Costume(Crest Crest,Beard Beard,Hem Hem=Hem.Plain,Mail Mail=Mail.Steel);

    static Costume ForOfficer(byte id)=>id switch
    {
        222=>new(Crest.Streamer,Beard.Bare),                // 刘备
        51=>new(Crest.Streamer,Beard.Bare,Hem.Silver),      // 颜良
        38=>new(Crest.GreenScarf,Beard.Long),              // 关羽
        153=>new(Crest.Fan,Beard.Bushy,Hem.Split,Mail.Ink), // 张飞
        191=>new(Crest.Short,Beard.Bushy,Hem.Braid),       // 文丑
        144=>new(Crest.White,Beard.Bare,Hem.Silver,Mail.Pearl), // 赵云
        180=>new(Crest.White,Beard.Trimmed,Hem.Braid,Mail.Pearl), // 马超
        218=>new(Crest.Twin,Beard.Bare,Hem.Braid,Mail.Ink), // 吕布
        75=>new(Crest.Hook,Beard.Grey,Hem.Braid),          // 黄忠
        67=>new(Crest.Short,Beard.Grey,Hem.Split,Mail.Ink), // 黄盖
        63=>new(Crest.Fan,Beard.Grey,Hem.Plain),           // 严颜
        109=>new(Crest.Scholar,Beard.Pointed,Hem.Silver,Mail.Pearl), // 诸葛亮
        86=>new(Crest.Scholar,Beard.Trimmed,Hem.Braid,Mail.Ink), // 司马懿
        24=>new(Crest.Scholar,Beard.Bare,Hem.Plain),       // 郭嘉
        99=>new(Crest.Scholar,Beard.Trimmed,Hem.Silver),   // 荀彧
        131=>new(Crest.Hook,Beard.Pointed,Hem.Braid,Mail.Ink), // 曹操
        8=>new(Crest.Fork,Beard.Trimmed,Hem.Braid,Mail.Pearl), // 袁绍
        138=>new(Crest.Fan,Beard.Bare,Hem.Silver),         // 孙策
        173=>new(Crest.Short,Beard.Bushy,Hem.Split,Mail.Ink), // 董卓
        0=>new(Crest.Headband,Beard.Bushy,Hem.Split),      // 阿会喃
        20=>new(Crest.Headband,Beard.Bare,Hem.Plain),      // 贾华
        47=>new(Crest.Headband,Beard.Trimmed,Hem.Braid),   // 甘宁
        147=>new(Crest.Headband,Beard.Pointed,Hem.Plain,Mail.Ink), // 张嶷
        149=>new(Crest.White,Beard.Pointed,Hem.Split),     // 张郃
        // Cycle through 5 plumes, 4 beards, 4 hems and 3 mail tones.
        _=>new((Crest)(id%5),(Beard)(id/5%4),(Hem)(id/20%4),(Mail)(id/80%3))
    };

    readonly Dictionary<(byte,bool,bool),ImageTexture> cache=new();

    public ImageTexture Get(byte officer,bool friendly,bool commander)
    {
        var key=(officer,friendly,commander);
        if(cache.TryGetValue(key,out var texture)) return texture;
        using var image=Paint(officer,friendly,commander);
        return cache[key]=ImageTexture.CreateFromImage(image);
    }

    // Team fabric 0–5, body armour mtoew, officer trim MTOEW.
    static readonly string[] Robe=[
        "......................mmeeemmt",
        ".....................vkkkkxxmtx",
        "....................xkkkkkxxxx",
        "....................xkkxssffpp",
        "....................xxrsrffxkk",
        "....................kkrpssffkf",
        "....................xkrrsfffsfp",
        "...................34xkkrssvvsx",
        ".................34GYYxkxrssr2kk",
        "................3GYIOOO0xkvvx42x",
        "...............3YOOOTTTTOBooeGttT",
        "..............34GOTMTMOOOBGGGBmmtTO",
        ".............34GOOTtYGTTOBotoommtOE",
        "............342BYYGGGGGGBmtmtmmxvTT",
        "...........3432102344321eteotoovxtM",
        "..........34322100123321tmmmtmmxYGB",
        "........3343221110BBGGYBGkGYIGkkttM",
        ".....2334432211222xooomxkkIGGGkkxom",
        "....344332211222333xmtommkBGGBkkksr",
        "...343322112223333xvxGYGpfsvoeokem",
        "..33221112223333321xtkBsssrxtmtktm",
        "..2111122333333221xoetoekGxoeoekoe1",
        "..0001111222211331xmtmtxkGxmtmtkmtx",
        "...0010000101234xxoetoevkGxoeoekoev0",
        "....0...000233320xmtmtmxkGxmtmtkmtm1",
        "...........3211xxGGGGGBxkBvYGGGxGGB2",
        "...........110.01BGYB01232122211BGYB",
        "...........0...0Botm.1BYGGBBGYGBtm.B",
        "................xmtm.0........01tt",
        "...............xotmk..........xvmtt",
        "...............xvmmtt.........xxmtooe",
        "..............xxxxxxmm........xxxxxxmm",
    ];

    public static Image Paint(byte officer,bool friendly,bool commander)
    {
        var look=ForOfficer(officer);
        var palette=new Color[128];
        void Ink(string codes,params string[] colors)
        {
            for(int i=0;i<codes.Length;i++) palette[codes[i]]=new Color(colors[i]);
        }
        Ink("kxvnrsfp","121321","252334","393446","54465a","a34934","eb8856","ffc181","ffe7a6");
        Ink("YGBI","ffe38d","e3a440","994e25","fff4bc");
        if(friendly) Ink("012345","152860","174394","156aca","289eea","73dafa","c4f8ff");
        else Ink("012345","57192e","912137","ca3034","ef5140","ff8652","ffcb86");
        if(look.Crest==Crest.GreenScarf) Ink("abcd","124039","187657","27a572","7ce3a4");
        else for(int i=0;i<4;i++) palette['a'+i]=palette['1'+i];
        if(look.Mail==Mail.Ink) Ink("mtoew","1b1e31","323752","535c77","8f9abc","d1e3ee");
        else if(look.Mail==Mail.Pearl) Ink("mtoew","374564","657e9e","a4c3d5","daf4fc","ffffff");
        else Ink("mtoew","2a384d","465675","7189a0","a5c3cb","e3f7ee");
        if(commander) Ink("MTOEW","713626","b3662c","eaaa3e","ffe685","fffbc4");
        else foreach(char c in "MTOEW") palette[c]=palette[char.ToLowerInvariant(c)];

        // A transparent margin lets the outline follow the final silhouette,
        // without seams between the tunic, the beard and the headdress.
        var pixels=new char[Height+2,Width+2];
        void Stamp(int x,int y,params string[] rows)
        {
            for(int j=0;j<rows.Length;j++)
            for(int i=0;i<rows[j].Length;i++)
                if(rows[j][i]!='.') pixels[y+j+1,x+i+1]=rows[j][i];
        }
        Stamp(0,5,Robe);
        switch(look.Hem)
        {
            case Hem.Silver: Stamp(3,23,".......ewe",".....eeo","...eeo",".oeo","oo"); break;
            case Hem.Braid: Stamp(3,23,".........YGG","......YYG","...YYGG",".YGG","GB"); break;
            case Hem.Split: Stamp(3,27,"....011110","..1233210","2332100","1100"); break;
        }
        switch(look.Crest)
        {
            case Crest.GreenScarf:
            case Crest.Headband:
                Stamp(16,1,".......abbbbb","......abcccbbb","......aaabbbba",".....abccccbbba",
                    "....abccdddddcba","...abcccbbbbbccba","..abbbccdcccbYGBY","...baaaabbbbaaa","....abaaa");
                Stamp(8,7,".....bcddccccb","..bbccccbbbbba","bcbbbaa...abaa","aa.......abbb",".......abcba",".....acbba","....baa");
                break;
            case Crest.Scholar:
                Stamp(18,1,"...xxmmmxx","...xmttttmx","..xmtotttmmx","..xmtotttmmx",
                    ".xxmtottttmmx",".xmmttttttmmmx","xooeeewwwweeeoG",".xxxxmxxxxxx","..xmxx");
                Stamp(10,7,".......oew","....ooeet","..oeeom","eootm","mt");
                break;
            default:
                switch(look.Crest)
                {
                    case Crest.Streamer:
                        Stamp(8,1,".....22344443","...234455444433","..34432222334433",".2321111...123432","2110..........122","0..............11");
                        break;
                    case Crest.Hook:
                        Stamp(8,1,".......3344433","....23443333223","...3433221110333","..32...001110.322","..0......011...11");
                        break;
                    case Crest.Short:
                        Stamp(16,1,"....34","..34543",".3421233","32..1122","0....111");
                        break;
                    case Crest.Fork:
                        Stamp(10,1,".......344443","....3443334322","..3321112344332",".2...3343111222","...2321.....011","..21");
                        break;
                    case Crest.Fan:
                        Stamp(13,1,"..3..44.4","..34354342","..234434332","...12323221",".....121010",".......000");
                        break;
                    case Crest.Twin:
                        Stamp(5,1,"..YYGGGG..........Y","....YB223342.....YG","2.....YB..233...YG",
                            ".33433..G...23.GG","...223433GG..2GG",".......1233YGGG","...........1121");
                        break;
                    case Crest.White:
                        Stamp(8,1,".....ooewwwwe","...oewwweeweeoo","..eweoottooeeweo",".ootmttm...mtoeeo","ttmm..........too","m..............tt");
                        break;
                }
                Stamp(17,2,"......YIG","......BGB","....TOEEWEO","...TOEMEYETO","..TOOTMYIGMTO",
                    "..MTTMOGYGOTT",".MTOOYYYYGYGGGB","...MOET","...TOEM","..MTTOB","..BYGB");
                break;
        }
        switch(look.Beard)
        {
            case Beard.Bushy: Stamp(23,11,"x...kxx","xxkkxxx","kxxsrxk","xxvvxxx","kxxxxk",".kkk"); break;
            case Beard.Trimmed: Stamp(24,11,"...xxk","x..ssx","kxvvx",".xxx"); break;
            case Beard.Pointed: Stamp(25,11,"...xxs","kkxkkx","xxrsxx","kxxxvx",".xvxkx",".xvvx",".kvx",".xx",".k"); break;
            case Beard.Grey: Stamp(24,11,"...ewwo","o.totoe","teoreoo","oewweeo","toeweo",".teweo",".toeo","..oe","..o"); break;
            case Beard.Long:
                Stamp(25,11,"k..xxs","xkkxkv","vxxrkx","kvxvxkk",".kvxxxkx",".kxnxxkk",".kxvvxkx",".kvvvxxk",
                    "kxvvxxkk","xvxvxxk","kxvxxk","xxxkk","kxk","k");
                break;
        }

        var image=Image.CreateEmpty(Width,Height,false,Image.Format.Rgba8);
        for(int y=1;y<=Height;y++)
        for(int x=1;x<=Width;x++)
        {
            char c=pixels[y,x];
            if(c==0)
            {
                if((pixels[y-1,x]|pixels[y+1,x]|pixels[y,x-1]|pixels[y,x+1])==0) continue;
                c='k';
            }
            image.SetPixel(friendly?x-1:Width-x,y-1,palette[c]);
        }
        return image;
    }
}
