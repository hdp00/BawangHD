using Godot;

public partial class Main
{
    // A press that just changed the decision must not also answer the new one.
    // Leave genuine repetitions on the same control (volume, amounts, etc.) alone.
    int viewGeneration;
    (Page Page,Overlay? Layer,int Generation,bool NumberPad)? previousPress;
    bool swallowLeftRelease;

    bool SuppressSecondClick(InputEvent e)
    {
        if(e is not InputEventMouseButton {ButtonIndex:MouseButton.Left} left) return false;
        if(!left.Pressed)
        {
            bool blocked=swallowLeftRelease;
            swallowLeftRelease=false;
            return blocked;
        }
        Overlay? layer=archive==null?null:overlay;
        var before=previousPress;
        previousPress=(page,layer,viewGeneration,amountHandler!=null);
        swallowLeftRelease=left.DoubleClick && before is {} old &&
            (old.Page!=page || old.Layer!=layer || old.NumberPad!=(amountHandler!=null) ||
             old.Generation!=viewGeneration && page is Page.Battle or Page.Round or Page.Regroup or
                Page.Succession or Page.MarchReview or Page.DispatchReview or Page.CityReport);
        return swallowLeftRelease;
    }
}
