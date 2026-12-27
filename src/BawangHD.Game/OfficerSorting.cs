using BawangHD;
using Godot;
using System;
using System.Linq;

public partial class Main
{
    // Keep selections, saved focus and commands in the original city slot order.
    // Only the visual order and directional neighbours change.
    sealed class OfficerSort
    {
        public string Column { get; private set; }="原序";
        public bool Ascending { get; private set; }

        public void Select(string column)
        {
            Ascending=column!="原序" && Column==column && !Ascending;
            Column=column;
        }

        public int[] Rows(Officer[] officers,byte[] ram)
        {
            int Value(int row)
            {
                var officer=officers[row];
                return Column switch
                {
                    "武力"=>officer.Force,
                    "智力"=>officer.Intellect,
                    "忠诚"=>RewardOrder.Loyalty(ram,officer.Id),
                    "带兵"=>officer.Troops,
                    _=>0
                };
            }
            // LINQ's stable sort preserves the original slot for equal values.
            var rows=Enumerable.Range(0,officers.Length);
            return (Ascending?rows.OrderBy(Value):rows.OrderByDescending(Value)).ToArray();
        }

        public int[] Positions(Officer[] officers,byte[] ram)
        {
            var rows=Rows(officers,ram);
            int[] positions=new int[rows.Length];
            for(int i=0;i<rows.Length;i++) positions[rows[i]]=i;
            return positions;
        }
    }

    Button SortHead(OfficerSort sort,string column,int x,int y,int width,Action redraw,int size=22,int height=46)
    {
        bool active=sort.Column==column;
        string suffix=active && column!="原序"?(sort.Ascending?"↑":"↓"):"";
        string name="Sort"+column;
        var button=ActionAt(column+suffix,x,y,width,()=>
        {
            sort.Select(column);
            redraw();
            panel.GetNodeOrNull<Button>(name)?.GrabFocus();
        },active,height);
        // A sort heading is a temporary view control, never a saved command index.
        buttons.Remove(button);
        button.Name=name;
        button.AddThemeFontSizeOverride("font_size",size);
        button.TooltipText=column=="原序"?"恢复城内原有顺序":
            $"按{column}从{(active && !sort.Ascending?"低到高":"高到低")}排列";
        button.AccessibilityName=button.TooltipText;
        return button;
    }

    Button[] SortBar(OfficerSort sort,int x,int y,int width,Action redraw)
    {
        string[] columns=["原序","武力","智力","忠诚","带兵"];
        int step=(width+8)/columns.Length;
        return columns.Select((column,i)=>SortHead(sort,column,x+step*i,y,step-8,redraw)).ToArray();
    }
}
