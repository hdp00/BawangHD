using Godot;

public partial class Main
{
    sealed partial class InputRouter
    {
        // A press that just changed the decision must not also answer the new one.
        // Leave genuine repetitions on the same control (volume, amounts, etc.) alone.
        (Page Page,Overlay? Layer,int Generation,bool NumberPad)? previousPress;
        bool swallowLeftRelease;

        public bool SuppressSecondClick(InputEvent e,ScreenManager screens,bool numberPad)
        {
            if(e is not InputEventMouseButton {ButtonIndex:MouseButton.Left} left) return false;
            if(!left.Pressed)
            {
                bool blocked=swallowLeftRelease;
                swallowLeftRelease=false;
                return blocked;
            }
            var page=screens.Current;
            Overlay? layer=screens.Background==null?null:screens.Layer;
            var before=previousPress;
            previousPress=(page,layer,screens.Generation,numberPad);
            swallowLeftRelease=left.DoubleClick && before is {} old &&
                (old.Page!=page || old.Layer!=layer || old.NumberPad!=numberPad ||
                 old.Generation!=screens.Generation && page is Page.Battle or Page.Round or Page.Regroup or
                    Page.Succession or Page.MarchReview or Page.DispatchReview or Page.CityReport);
            return swallowLeftRelease;
        }
    }
}
