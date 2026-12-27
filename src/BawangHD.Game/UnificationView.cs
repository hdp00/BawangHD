using BawangHD;
using Godot;

public partial class Main
{
    void ShowUnification()
    {
        var report=Unification.Read(session!);
        selectedCity=session!.Context.City;
        var cities=City.ReadOpening(Rom,session.Memory(0));
        DrawUnification(report,cities,selectedCity);
    }

    void DrawUnification(Unification report,City[] cities,int last)
    {
        Reset(Page.Unified);
        SignalEvent(Phrase.United);
        Box(0,0,1920,1080,"0b1926");
        Box(0,0,632,1080,"101f2d");
        Box(630,0,2,1080,"97794c");
        TextAt($"{report.Year} 年　{report.Month} 月　 /　 {DifficultyNames[report.Setting-1]}",74,99,26,gold);
        TextAt("天下统一",66,170,92,ivory,true);
        Box(76,318,464,2,"b89152");
        void Person(byte id,string title,int y)
        {
            string name=OfficerName(id);
            if(!Portrait(name,77,y,130))
            {
                Box(77,y,130,130,"d7aa6a");
                Box(80,y+3,124,124,"7b2a22");
                Box(88,y+11,108,108,"d7aa6a");
                Box(90,y+13,104,104,"7b2a22");
                var seal=TextAt(name[..1],77,y,72,ivory,true);
                seal.Size=new(130,130);
                seal.HorizontalAlignment=HorizontalAlignment.Center;
                seal.VerticalAlignment=VerticalAlignment.Center;
            }
            TextAt(title,240,y+5,25,gold);
            TextAt(name,240,y+47,44,ivory,true);
        }
        Person(report.Ruler,"一统天下",378);
        Person(report.Adviser,"智冠群雄",553);
        string grade=report.Ending switch {1=>"上",2=>"中",_=>"下"};
        TextAt($"综合评定　{grade}　　 {report.Score} 分",77,754,35,gold,true);
        ActionAt("返回标题",77,851,452,ConfirmTitle,true,80).GrabFocus();
        MenuButton(1694,52,150);
        TextAt("九 州 归 一",707,67,42,gold,true);
        TextAt("三十城尽归麾下",710,148,26,muted);
        const int x=704,y=229,width=1140;
        Landscape(x,y,width);
        foreach(var city in cities)
            Stronghold(Pin(city,x,y,width),city.Owner,city.Id==last,false,city.Id==last?1f:.65f);
        TextAt("最后一城　 "+cities[last].Name,714,910,31,ivory,true);
        TextAt($"自 189 年起兵，历时 {report.Years} 年 {report.Month-1} 个月",1188,916,26,muted);
        status.MoveToFront();
    }
}
