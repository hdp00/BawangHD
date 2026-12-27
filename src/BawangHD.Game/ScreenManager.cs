using Godot;
using System.Collections.Generic;

public partial class Main
{
    readonly ScreenManager screens=new();
    Page page=>screens.Current;
    Control panel=>screens.Panel;
    Label status {get=>screens.Status; set=>screens.Status=value;}
    List<Button> buttons=>screens.Buttons;
    BehindArchive? archive=>screens.Background;
    Overlay overlay=>screens.Layer;

    sealed class ScreenManager
    {
        public Page Current { get; private set; }
        public int Generation { get; private set; }
        public Control Panel { get; private set; }=new() {Size=new(1920,1080)};
        public Label Status { get; set; }=null!;
        public List<Button> Buttons { get; }=new();
        public BehindArchive? Background { get; private set; }
        public Overlay Layer { get; private set; }

        public void Begin(Page next)
        {
            Generation++;
            Current=next;
        }

        public void ClearContent()
        {
            foreach(Node child in Panel.GetChildren()) { Panel.RemoveChild(child); child.QueueFree(); }
            Buttons.Clear();
        }

        // Replacing a menu must keep the original page and its exact focus owner.
        public void Open(Control owner,Overlay next)
        {
            if(Background==null)
            {
                Background=new(Panel,Status,Buttons.ToArray(),owner.GetViewport().GuiGetFocusOwner());
                Panel.FocusBehaviorRecursive=FocusBehaviorRecursiveEnum.Disabled;
                Panel.MouseBehaviorRecursive=MouseBehaviorRecursiveEnum.Disabled;
            }
            else { owner.RemoveChild(Panel); Panel.QueueFree(); }
            Layer=next;
            Panel=new Control { Size=new(1920,1080), ZIndex=10, MouseFilter=MouseFilterEnum.Stop };
            owner.AddChild(Panel);
            Buttons.Clear();
        }

        public Control? Close(Control owner)
        {
            var prior=Background!;
            owner.RemoveChild(Panel);
            Panel.QueueFree();
            Panel=prior.Panel;
            Status=prior.Status;
            Buttons.Clear();
            Buttons.AddRange(prior.Buttons);
            Background=null;
            Panel.FocusBehaviorRecursive=FocusBehaviorRecursiveEnum.Inherited;
            Panel.MouseBehaviorRecursive=MouseBehaviorRecursiveEnum.Inherited;
            return prior.Focus;
        }
    }
}
