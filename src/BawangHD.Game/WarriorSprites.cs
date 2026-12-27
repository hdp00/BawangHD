using BawangHD;
using Godot;
using System;

/// <summary>Shared by the order grid, the two armies and the duel stage.</summary>
public sealed class WarriorSprites
{
    public enum Pose { Ready, Moving, Attack }
    readonly ImageTexture[,,] frames=new ImageTexture[2,3,4];
    public ImageTexture this[bool friendly,Corps corps,Pose pose=Pose.Ready]=>
        frames[friendly?0:1,(int)pose,(int)corps];

    // Bounding boxes include a few transparent pixels. Isolate each pose before
    // generating mipmaps so nearby weapons cannot bleed across the edges.
    static readonly Rect2I[,] Cells={
        {new(10,1,356,366),new(402,2,323,365),new(799,30,221,337),new(1150,63,234,304)},
        {new(5,383,366,327),new(375,407,370,293),new(788,409,262,305),new(1128,440,267,270)},
        {new(2,724,402,341),new(349,754,434,306),new(765,725,310,338),new(1100,780,348,282)}
    };

    public WarriorSprites()
    {
        using var sheet=GD.Load<Texture2D>("res://art/warriors.png").GetImage();
        if(sheet.GetFormat()!=Image.Format.Rgba8) sheet.Convert(Image.Format.Rgba8);
        for(int row=0;row<3;row++)
        for(int col=0;col<4;col++)
        {
            Rect2I cell=Cells[row,col];
            using var region=sheet.GetRegion(cell);
            byte[] pixels=region.GetData();
            for(int i=0;i<pixels.Length;i+=4)
            {
                if(pixels[i+3]<16) pixels[i+3]=0;
                if(row!=2) continue;
                int x=cell.Position.X+i/4%cell.Size.X,y=cell.Position.Y+i/4/cell.Size.X;
                // The glaive crosses above the horse tail, and the spear
                // projects into the space above the archer's trailing foot.
                int first=y<818?413:y<905?378:349;
                int second=y<900?783:756;
                if((col==0 && x>=first) || (col==1 && (x<first || x>=second)) ||
                    (col==2 && x<second)) pixels[i+3]=0;
            }
            frames[0,row,col]=Upload(cell.Size,pixels);
            for(int i=0;i<pixels.Length;i+=4)
            {
                if(pixels[i+3]==0) continue;
                int r=pixels[i],g=pixels[i+1],b=pixels[i+2];
                int blue=b-Math.Max(r,g);
                if(blue<=8) continue;
                // Shift only cobalt fabric. Preserve skin, warm metal and horse coats.
                float mix=Math.Min(1,(blue-8)/32f);
                pixels[i]=(byte)Mathf.Lerp(r,Math.Min(255,b*1.16f),mix);
                pixels[i+1]=(byte)Mathf.Lerp(g,Math.Min(r,g)*.78f+g*.22f,mix);
                pixels[i+2]=(byte)Mathf.Lerp(b,r,mix);
            }
            frames[1,row,col]=Upload(cell.Size,pixels);
        }
    }

    static ImageTexture Upload(Vector2I size,byte[] pixels)
    {
        using var image=Image.CreateFromData(size.X,size.Y,false,Image.Format.Rgba8,pixels);
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
