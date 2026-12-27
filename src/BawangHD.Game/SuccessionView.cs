using BawangHD;
using Godot;
using System.Linq;

public partial class Main
{
    void BackSuccession()
    {
        if(Succession.Read(session!).Stage is SuccessionStage.Officer or SuccessionStage.Confirm)
            RegroupAction(b=>b.ContinueSuccession(back:true));
        else OpenMenu();
    }

    void ShowSuccession()
    {
        var state=Succession.Read(session!);
        selectedCity=state.Cities.Length==0 ? session!.Context.City : state.Seat<0 ? state.Cities[0] : state.Seat;
        Reset(Page.Succession);
        TextAt($"{DateLabel()}　 /　 "+(state.Cities.Length==0?"战役终局":"君主继任"),100,94,26,gold);
        void Pick(int i)=>RegroupAction(b=>b.ContinueSuccession(i));
        void Proceed()=>Pick(-1);
        var previous=OfficerName(state.Previous);
        switch(state.Stage)
        {
            case SuccessionStage.Eliminated:
                TextAt(previous+"军覆灭",96,156,64,ivory,true);
                Portrait(previous,106,316,228);
                TextAt("无人继位，本次战役结束。",369,338,36,gold,true);
                ActionAt("返回标题",100,828,332,ConfirmTitle,true,80).GrabFocus();
                status.Text="可通过系统菜单读取较早的进度。";
                return;
            case SuccessionStage.Loss:
                TextAt(previous+(state.NaturalDeath?"去世":state.OnExpedition?"出征失利":state.Trapped?"被困":"战死"),96,156,64,ivory,true);
                Portrait(previous,106,316,228);
                if(state.Cities.Length==0)
                {
                    TextAt("我军已无可以继位的驻将。",369,338,36,gold,true);
                    ActionAt("查看结局",100,828,332,Proceed,true,80).GrabFocus();
                    status.Text="确认后查看战役结果。";
                    return;
                }
                TextAt(state.NaturalDeath?"君主去世，须选立继任者。":state.OnExpedition?"君主未能归来，须选立继任者。":
                    $"{City.NameOf(session!.Context.City)}已失守。",369,338,36,gold,true);
                TextAt($"我军尚有 {state.Cities.Length} 座城池可推举新君。",369,418,29,ivory);
                ActionAt("推举新君",100,828,332,Proceed,true,80).GrabFocus();
                status.Text="选择城池，再从驻将中推举一人继任。";
                return;
            case SuccessionStage.City:
                TextAt("选择城池",96,156,60,ivory,true);
                for(int i=0;i<state.Cities.Length;i++)
                {
                    int id=state.Cities[i];
                    var button=ActionAt(City.NameOf(id),100+i%4*211,281+i/4*82,194,()=>Pick(id),false,70);
                    if(i==0) button.GrabFocus();
                }
                status.Text="选择城池查看驻将。";
                return;
            case SuccessionStage.Officer:
                TextAt($"{City.NameOf(state.Seat)}驻将",96,156,60,ivory,true);
                for(int i=0;i<state.Officers.Length;i++)
                {
                    int index=i;
                    var o=state.Officers[i];
                    int x=100+i%2*421,y=279+i/2*98;
                    var button=ActionAt($"{OfficerName(o)}　武 {o.Force}　智 {o.Intellect}",x,y,401,()=>Pick(index),false,83);
                    button.AddThemeFontSizeOverride("font_size",24);
                    if(Portrait(OfficerName(o),x+9,y+11,60)) LeaveIconSpace(button,65);
                    if(i==0) button.GrabFocus();
                }
                ActionAt("重选城池",100,828,300,BackSuccession);
                status.Text="选择一位驻将查看继任信息。";
                return;
        }
        bool elected=state.Stage==SuccessionStage.Elected;
        var selected=state.Officers.Single(o=>o.Id==state.Candidate);
        string name=OfficerName(selected);
        TextAt(elected ? $"{name}继任" : $"推举{name}为君主？",96,156,55,ivory,true);
        int left=Portrait(name,100,320,204) ? 343 : 103;
        TextAt($"{City.NameOf(state.Seat)}　　领兵 {selected.Troops:N0}",left,331,36,gold,true);
        TextAt($"体力 {selected.Health}　 武力 {selected.Force}　 智力 {selected.Intellect}",left,423,29,ivory);
        ActionAt(elected?"继续回合":"确认继任",100,828,332,Proceed,true,80).GrabFocus();
        if(!elected) ActionAt("另选他人",460,828,300,BackSuccession,false,80);
        status.Text=elected ? $"新君已立，治所在{City.NameOf(state.Seat)}。" : "确认后，新君将接掌本军。";
    }
}
