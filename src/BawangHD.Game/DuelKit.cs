using BawangHD;
using Godot;
using System;

public partial class Main
{
    DuelKit? duelKit;
    DuelArt NewDuelArt(Battlefield field)=>new() {Duel=field.Duel!,Kit=duelKit??=new()};
}

// Entire painted frames. Nothing in the arena is assembled from an officer portrait,
// horse, character equipment or a vector weapon. Left always represents the player.
public enum DuelFrame { Guard, Clash, EnemyRecoil, FriendlyRecoil, PursueRight, PursueLeft, BlueReady, RedReady, Charge }

public sealed class DuelKit
{
    readonly record struct Cel(Texture2D Texture,Rect2 Region);
    readonly Cel[] frames=new Cel[Enum.GetValues<DuelFrame>().Length];

    public DuelKit()
    {
        Sheet("encounter",DuelFrame.Guard,2,1118,462,2,469,937);
        Sheet("counter",DuelFrame.FriendlyRecoil,2,1118,462,2,469,937);
        Sheet("charge",DuelFrame.BlueReady,2,1118,462,2,469,937);
    }

    void Sheet(string name,DuelFrame first,int x,int width,int height,params int[] rows)
    {
        var texture=GD.Load<Texture2D>($"res://art/duel/{name}.png");
        var area=new Rect2(Vector2.Zero,texture.GetSize());
        for(int i=0;i<rows.Length;i++)
        {
            var region=new Rect2(x,rows[i],width,height);
            if(!area.Encloses(region) || i>0 && rows[i-1]+height>rows[i])
                throw new InvalidOperationException($"单挑画格越界 {name} {i}");
            frames[(int)first+i]=new(texture,region);
        }
    }

    public void Paint(CanvasItem canvas,DuelFrame pose,Rect2 target)
    {
        var cel=frames[(int)pose];
        canvas.DrawTextureRectRegion(cel.Texture,target,cel.Region);
    }
}
