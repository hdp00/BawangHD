using Godot;
using BawangHD;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    void FinishDuelNoticeForCheck()
    {
        if(duelStage is not {NextNotice:not null,Hold:false} scene)
            throw new InvalidDataException("当前单挑提示应当自动播放。");
        for(int i=0;i<90 && duelStage==scene;i++) scene._Process(.05);
        if(duelStage==scene) throw new InvalidDataException("单挑提示未能结束。"+status.Text);
    }

    // Verify that the actual prompt resolves the correct painted pose without
    // an attached portrait. No material, weapon or face depends on the old rig.
    void CheckDuelArt(DuelArt scene)
    {
        var duel=scene.Duel;
        if(ShowsPortrait(OfficerName(duel.FriendlyRider.Officer)) ||
            ShowsPortrait(OfficerName(duel.EnemyRider.Officer)) ||
            scene.GetChildCount()!=0 || scene.GetRect().Position.Y!=117 ||
            scene.Size*scene.Scale!=new Vector2(1920,792))
            throw new InvalidDataException("单挑应使用全幅像素画格");
        if(duel.Step!=DuelStep.Impact) return;
        for(int i=0;i<=120;i++)
        {
            float time=i/120f;
            var pose=scene.FrameAt(time);
            if((time<scene.Contact || duel.Damage==0) &&
                pose is DuelFrame.Clash or DuelFrame.FriendlyRecoil or DuelFrame.EnemyRecoil)
                throw new InvalidDataException("未命中时不应显示受击画格");
        }
        var result=duel.Damage==0?DuelFrame.Guard:duel.FriendlyHit?DuelFrame.FriendlyRecoil:DuelFrame.EnemyRecoil;
        if(scene.FrameAt(1)!=result || duel.Damage>0 && scene.FrameAt(scene.Contact)!=DuelFrame.Clash)
            throw new InvalidDataException("单挑受击方向或接触点不符");
    }

    async Task DuelGalleryForCheck()
    {
        var kit=duelKit!;
        var poses=Enum.GetValues<DuelFrame>();
        if(DisplayServer.GetName()!="headless")
        {
            Reset(Page.Battle);
            Box(0,0,1920,1080,"111829");
            string[] titles=["对峙","交锋","敌军受击","我军受击","向右追击","向左追击","我军蓄力","敌军蓄力","冲锋"];
            for(int i=0;i<poses.Length;i++)
            {
                int x=i%3*640,y=i/3*360;
                var frame=poses[i];
                var stamp=new Control {Position=new(x,y+14),Size=new(640,264),TextureFilter=TextureFilterEnum.Nearest};
                stamp.Draw+=()=>kit.Paint(stamp,frame,new Rect2(Vector2.Zero,stamp.Size));
                panel.AddChild(stamp);
                TextAt(titles[i],x+24,y+293,28,gold);
            }
            await CaptureForCheck("duel-frames");
        }
        GD.Print("BWH_DUEL_GALLERY_OK "+poses.Length);
    }
}
