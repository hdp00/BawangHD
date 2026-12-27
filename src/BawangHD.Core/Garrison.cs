namespace BawangHD;

public sealed partial class BattleController
{
    // 08:BB0F and BB65 put the winning side into 0E. 0D:D2EF asks the
    // player to redistribute only when at least eleven officers remain.
    bool TryGarrison(int city,bool attacking,byte[]? expected=null)
    {
        var m=session.Memory();
        if((m[0x500],m[0x501])!=(14,1)) return false;
        var ram=session.Memory(0);
        var ids=attacking ? Regroup.Attackers(m,ram) : Regroup.Remaining(m,ram);
        RequireRetreat(m[0x50e]==city && m[0x50b]==(attacking?17:2) &&
            m[0x514]==(attacking?0:1) && ids.Length is >10 and <=20 &&
            m[0x50a]==ids.Length && m.AsSpan(0x42c,ids.Length).SequenceEqual(ids) &&
            m[0x42c+ids.Length]==255 && (expected==null || expected.Order().SequenceEqual(ids.Order())),
            "胜方超额驻将");
        RetreatStep(14,2);
        session.Context=new(PlayScene.Regroup,session.Context.Ruler,city);
        var group=Regroup.Read(session);
        RequireRetreat(group.Stationing && group.Attacking==attacking && group.Choosing &&
            group.Officers.Select(o=>o.Id).SequenceEqual(ids),"驻将调派");
        return true;
    }

    byte[] NextGarrisonBatch(TurnOrigin origin,int city,byte[] remaining)
    {
        bool attacking=session.Memory()[0x50b]==17;
        int player=session.Context.Ruler;
        // D473 returns here for an empty selection too. D48D stations the
        // final batch immediately, before another attack can change the roster.
        flow.Advance(3,Pad.A);
        var dispatched=session.Memory(0);
        flow.Advance(237);
        if(remaining.Length>10)
        {
            RequireRetreat(TryGarrison(city,attacking,remaining),"继续调派驻将");
            return dispatched;
        }
        var stationed=dispatched.AsSpan(city*32+17,10).ToArray().Where(id=>id!=255);
        RequireRetreat(stationed.Order().SequenceEqual(remaining.Order()),"最终留守名单");
        if(attacking) FinishOffensiveBattle(origin,city,player,true);
        else
        {
            session.Context=new(PlayScene.Map,player,city);
            origin.Continue(session);
        }
        return dispatched;
    }
}
