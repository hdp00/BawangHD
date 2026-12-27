namespace BawangHD;

public sealed partial class BattleController
{
    // A gesture spans ordinary native prompts. Never send the final, paid input here.
    // Roll back the entire gesture if a prompt, side or target no longer matches.
    public Battlefield PreviewTactic(int id,BattleUnit? target=null)
    {
        var field=Current;
        if(field.Phase is not (BattlePhase.Tactics or BattlePhase.TacticTarget) ||
            !field.Tactic!.Ids.Contains(id) || field.Mobility<TacticState.MobilityCost(session.Rom,id))
            throw new InvalidOperationException("当前无法使用这项计策。");
        if(target!=null && !field.Enemy.Units.Contains(target))
            throw new InvalidOperationException("请重新选择敌军。");
        var backup=SaveSlot.Pack(session);
        try
        {
            if(field.Phase==BattlePhase.Tactics)
            {
                PickTactic(field.Tactic.Ids.ToList().IndexOf(id));
                field=AimTactic();
            }
            if(field.Tactic!.Id!=id) throw new InvalidOperationException("计策已变更。");
            if(target==null) return field;
            PointAt(target.X,target.Y);
            var next=TargetTactic();
            if(next.Phase!=BattlePhase.TacticReady || next.EnemySlot!=target.Slot)
                throw new InvalidOperationException("目标不符合施计条件，请重新选择。");
            return next;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    // 0C:AA98 charges only on confirmation. Reopen the real menu (0580)
    // after the result, rather than reusing prices, indices or a previous roll.
    public Battlefield ContinueTactics(BattleUnit? target=null)
    {
        var f=Current;
        if(f.Phase!=BattlePhase.TacticResult || f.TacticLoss!=null || f.Mobility==0)
            throw new InvalidOperationException("请先完成战场交接。");
        var caster=f.Friendly.Units.Single(u=>u.Slot==f.ActiveSlot);
        if(target!=null && (!f.Enemy.Units.Contains(target) ||
            !TacticState.Eligible(f.Tactic!.Id,caster,target,new BattleTerrain(session.Rom,f.Defense.City),f.Enemy.Units)))
            throw new InvalidOperationException("请重新选择目标。");
        var backup=SaveSlot.Pack(session);
        try
        {
            if(DismissTactic().Phase!=BattlePhase.SelectUnit ||
               CommandAt(caster.X,caster.Y).ActiveSlot!=caster.Slot)
                throw new InvalidOperationException("请先返回战场。");
            var menu=OpenTactics();
            if(!Unspent(f,menu) || menu.Day!=f.Day || menu.EnemyTurn)
                throw new InvalidOperationException("战况已变，请返回战场。");
            return target!=null ? PreviewTactic(f.Tactic!.Id,target) : menu;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }
}
