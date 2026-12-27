namespace BawangHD;

/// <summary>Step the original input loop between validated prompts, including undo on the current path.</summary>
public sealed partial class BattleController(NesSession session)
{
    readonly Opening flow=new(session);
    public Battlefield Current=>Battlefield.Read(session);

    public Battlefield StartDeployment()=>Transition(BattlePhase.Arrival,Pad.A,120,
        (_,next)=>next.Phase==BattlePhase.Deployment && next.ActiveSlot==next.Friendly.Units[0].Slot);

    public Battlefield Place()
    {
        return Transition(BattlePhase.Deployment,Pad.A,120,(old,next)=>
        {
            int i=old.ActiveSlot%10;
            if (old.Friendly.Units[i]!=next.Friendly.Units[i]) return false;
            return i+1==old.Friendly.Units.Count
                ? old.Defending ? DefenseAction(old,next) : next.Phase==BattlePhase.SelectUnit
                : next.Phase==BattlePhase.Deployment && next.ActiveSlot==old.ActiveSlot+1;
        });
    }

    public Battlefield Nudge(Pad direction)
    {
        if (direction is not (Pad.Left or Pad.Right or Pad.Up or Pad.Down))
            throw new ArgumentOutOfRangeException(nameof(direction));
        var phase=Current.Phase;
        if (phase is not (BattlePhase.SelectUnit or BattlePhase.Deployment or BattlePhase.Movement or BattlePhase.Target or BattlePhase.TacticTarget))
            throw new InvalidOperationException("当前阶段不能移动光标。");
        return Transition(phase,direction,30,(old,next)=>
        {
            if (next.Phase!=phase || next.ActiveSlot!=old.ActiveSlot) return false;
            if (phase==BattlePhase.Movement && next.Mobility>old.Mobility) return false;
            return (old.CursorX,old.CursorY)!=(next.CursorX,next.CursorY);
        });
    }

    public Battlefield InspectUnit()
    {
        var field=Current;
        if(field.Phase!=BattlePhase.SelectUnit || !field.Friendly.Units.Concat(field.Enemy.Units)
            .Any(u=>u.X==field.CursorX && u.Y==field.CursorY))
            throw new InvalidOperationException("请将光标移到要查看的武将。");
        return Transition(BattlePhase.SelectUnit,Pad.B,240,(old,next)=>
            next.Inspected is {} unit && (unit.X,unit.Y)==(old.CursorX,old.CursorY) && Unspent(old,next));
    }

    public Battlefield CloseInspection()=>Transition(BattlePhase.Inspection,Pad.A,180,(old,next)=>
        next.Phase==BattlePhase.SelectUnit && (next.CursorX,next.CursorY)==(old.CursorX,old.CursorY) && Unspent(old,next));

    public Battlefield Select()
    {
        var current=Current;
        if (current.Phase!=BattlePhase.SelectUnit ||
            !current.Friendly.Units.Any(u=>u.X==current.CursorX && u.Y==current.CursorY))
            throw new InvalidOperationException("请将光标移至本军武将。");
        return Transition(BattlePhase.SelectUnit,Pad.A,120,(old,next)=>
            next.Phase==BattlePhase.Command && next.Friendly.Units.Any(u=>
                u.Slot==next.ActiveSlot && u.X==old.CursorX && u.Y==old.CursorY));
    }

    // One map click translates to ordinary direction taps. Occupied cells are not traversable.
    public Battlefield PositionDefender(byte[] rom,int x,int y)
    {
        if(!Current.Defending) throw new InvalidOperationException("当前没有待部署的守军。");
        return PositionUnit(rom,x,y);
    }

    public Battlefield PositionUnit(byte[] rom,int x,int y)
    {
        var field=Current;
        var moves=new DeploymentRoutes(rom,field).Steps(x,y);
        if((field.CursorX,field.CursorY)==(x,y)) return field;
        var before=SaveSlot.Pack(session);
        try
        {
            foreach(var direction in moves) field=Nudge(direction);
            if((field.CursorX,field.CursorY)!=(x,y)) throw new InvalidOperationException("落点不符，已恢复布阵。");
            return field;
        }
        catch { SaveSlot.Load(session,before); throw; }
    }

    // A map click can traverse several cursor cells, but must never partly move a unit.
    public Battlefield PointAt(int x,int y)
    {
        var current=Current;
        if (current.Phase is not (BattlePhase.SelectUnit or BattlePhase.Target or BattlePhase.TacticTarget) || x is <0 or >=BattleTerrain.Width)
            throw new InvalidOperationException("当前不能定位武将。");
        int row=BattleTerrain.Row(y);
        var backup=SaveSlot.Pack(session);
        try
        {
            for(int step=0;step<BattleTerrain.Width+BattleTerrain.Height;step++)
            {
                int dx=x-current.CursorX,dy=row-BattleTerrain.Row(current.CursorY);
                if (dx==0 && dy==0) return current;
                current=Nudge(dx!=0 ? dx>0 ? Pad.Right : Pad.Left : dy>0 ? Pad.Down : Pad.Up);
            }
            throw new InvalidOperationException("未能定位武将。");
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield CancelCommand()=>Transition(BattlePhase.Command,Pad.B,240,
        (_,next)=>next.Phase==BattlePhase.SelectUnit);

    public Battlefield StartMove()
    {
        var field=Current;
        if(field.Phase==BattlePhase.Command && field.UnitEffects[field.ActiveSlot]!=0)
            throw new InvalidOperationException("该部队受困，暂时不能移动。");
        return Transition(BattlePhase.Command,Pad.A,120,
            (old,next)=>next.Phase==BattlePhase.Movement && next.ActiveSlot==old.ActiveSlot);
    }

    public Battlefield UndoStep()=>Transition(BattlePhase.Movement,Pad.B,30,
        (old,next)=>next.Phase==BattlePhase.Movement && next.ActiveSlot==old.ActiveSlot &&
                    (old.CursorX,old.CursorY)!=(next.CursorX,next.CursorY) && next.Mobility>=old.Mobility);

    public Battlefield FinishMove()=>Transition(BattlePhase.Movement,Pad.A,120,
        (old,next)=>
        {
            if(next.Ambush is {} report && !next.EnemyTurn)
                return report.MatchesMove(old,next);
            if(next.Visit is {Step:VillageStep.Arrival}) return old.ActiveSlot==next.ActiveSlot && Unspent(old,next);
            if(old.Mobility==0) return DefenseAction(old,next);
            return (next.Phase==BattlePhase.SelectUnit || next.AttackResult==DefenseOutcome.FortTaken) && Unspent(old,next);
        });

    public Battlefield AcknowledgeAmbush()=>Transition(BattlePhase.Ambush,Pad.A,240,(old,next)=>
        old.EnemyTurn || old.Mobility==0 ? DefenseAction(old,next) :
            next.Phase==BattlePhase.SelectUnit && Unspent(old,next));

    static bool Unspent(Battlefield old,Battlefield next)=>
        old.Mobility==next.Mobility &&
        old.Friendly.Gold==next.Friendly.Gold && old.Friendly.Rice==next.Friendly.Rice &&
        old.Enemy.Gold==next.Enemy.Gold && old.Enemy.Rice==next.Enemy.Rice &&
        old.Friendly.Units.SequenceEqual(next.Friendly.Units) && old.Enemy.Units.SequenceEqual(next.Enemy.Units);

    public Battlefield OpenTactics()=>Transition(BattlePhase.Command,Pad.A,120,
        (old,next)=>next.Phase==BattlePhase.Tactics && old.ActiveSlot==next.ActiveSlot && Unspent(old,next),()=>
        {
            flow.Advance(30,Pad.Down);
            var m=session.Memory();
            if ((m[16],m[17],m[18])!=(0x9b,0xa1,2))
                throw new InvalidOperationException("无法核对计策入口。");
        });

    public Battlefield TacticCursor(Pad direction)
    {
        if (direction is not (Pad.Left or Pad.Right or Pad.Up or Pad.Down))
            throw new ArgumentOutOfRangeException(nameof(direction));
        return Transition(BattlePhase.Tactics,direction,30,(old,next)=>
            next.Phase==BattlePhase.Tactics && next.ActiveSlot==old.ActiveSlot && Unspent(old,next) &&
            old.Tactic!.Ids.SequenceEqual(next.Tactic!.Ids) && old.Tactic.Selected!=next.Tactic.Selected);
    }

    public Battlefield PickTactic(int index)
    {
        var field=Current;
        if (field.Phase!=BattlePhase.Tactics || index<0 || index>=field.Tactic!.Ids.Count)
            throw new InvalidOperationException("请选择列表中的计策。");
        var backup=SaveSlot.Pack(session);
        try
        {
            for(int i=0;i<10;i++)
            {
                int cursor=field.Tactic!.Selected;
                if (cursor==index) return field;
                field=TacticCursor((cursor&1)==1 && (index&1)==0 ? Pad.Left :
                    cursor/2!=index/2 ? Pad.Down : Pad.Right);
            }
            throw new InvalidOperationException("无法定位所选计策。");
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield AimTactic()
    {
        return Transition(BattlePhase.Tactics,Pad.A,120,(old,next)=>
        {
            if (next.Phase==BattlePhase.Tactics) throw new InvalidOperationException("机动力不足或计策不可用。");
            bool entered=old.Tactic!.Id==11 ? next.Phase is BattlePhase.TacticReady or BattlePhase.TacticRejected :
                next.Phase==BattlePhase.TacticTarget;
            return entered && old.ActiveSlot==next.ActiveSlot &&
                old.Tactic!.Id==next.Tactic!.Id && Unspent(old,next);
        });
    }

    public Battlefield CancelTactic()
    {
        var phase=Current.Phase;
        if (phase is not (BattlePhase.Tactics or BattlePhase.TacticTarget))
            throw new InvalidOperationException("当前阶段无法取消计策。");
        return Transition(phase,Pad.B,240,(old,next)=>Unspent(old,next) &&
            (phase==BattlePhase.Tactics ? next.Phase==BattlePhase.SelectUnit :
                next.Phase==BattlePhase.Tactics && old.ActiveSlot==next.ActiveSlot));
    }

    public Battlefield TargetTactic()
    {
        var field=Current;
        var target=field.Enemy.Units.FirstOrDefault(u=>u.X==field.CursorX && u.Y==field.CursorY);
        if (target==null) throw new InvalidOperationException("请先选中敌方部队。");
        return Transition(BattlePhase.TacticTarget,Pad.A,120,(old,next)=>
        {
            if (next.Phase==BattlePhase.TacticTarget)
                throw new InvalidOperationException("超出施计范围或目标不可用，请重新选择。");
            return next.Phase is BattlePhase.TacticReady or BattlePhase.TacticRejected &&
                   next.EnemySlot==target.Slot && old.ActiveSlot==next.ActiveSlot &&
                   old.Tactic!.Id==next.Tactic!.Id && Unspent(old,next);
        });
    }

    // The same native routines serve both sides. Use the changes to check the result, never to roll it.
    internal static bool TacticChanges(int id,bool failed,int effect,BattleArmy caster,BattleArmy afterCaster,
        BattleArmy target,BattleArmy afterTarget,int casterSlot,int targetSlot,byte? fallen=null)
    {
        if(caster.Gold!=afterCaster.Gold || caster.Rice!=afterCaster.Rice ||
           target.Gold!=afterTarget.Gold || target.Rice-afterTarget.Rice!=(id==5?effect:0)) return false;
        bool unchanged=caster.Units.SequenceEqual(afterCaster.Units);
        bool sameTarget=target.Units.SequenceEqual(afterTarget.Units);
        if(failed) return unchanged && sameTarget;
        if(fallen.HasValue)
        {
            var lost=target.Units.SingleOrDefault(u=>u.Slot==targetSlot);
            return id is 1 or 9 && unchanged && lost?.Officer==fallen &&
                target.Units.Where(u=>u!=lost).SequenceEqual(afterTarget.Units);
        }
        if(id==8)
        {
            var joined=target.Units.SingleOrDefault(u=>u.Slot==targetSlot);
            return joined?.Officer==effect && afterCaster.Units.Contains(joined) &&
                afterCaster.Units.Where(u=>u!=joined).SequenceEqual(caster.Units) &&
                target.Units.Where(u=>u!=joined).SequenceEqual(afterTarget.Units);
        }
        if(id==11)
            return sameTarget && caster.Troops-afterCaster.Troops==100 &&
                caster.Units.Select(u=>u.Slot==casterSlot ? u with {Troops=u.Troops-100} : u)
                    .SequenceEqual(afterCaster.Units);
        if(!unchanged) return false;
        if(id is 1 or 2 or 5 or 10 or 15) return sameTarget;
        return target.Troops-afterTarget.Troops==effect && target.Units.Count==afterTarget.Units.Count &&
            target.Units.Zip(afterTarget.Units).All(p=>p.First with {Troops=p.Second.Troops}==p.Second &&
                (p.First.Troops==p.Second.Troops || p.First.Troops>p.Second.Troops &&
                    (id is 7 or 12 or 14 || p.First.Slot==targetSlot)));
    }

    public Battlefield ResolveTactic()=>Transition(BattlePhase.TacticReady,Pad.A,480,(old,next)=>
    {
        if(next.Phase!=BattlePhase.TacticResult || old.ActiveSlot!=next.ActiveSlot ||
            !next.FallenByTactic.HasValue && old.EnemySlot!=next.EnemySlot || old.Tactic!.Id!=next.Tactic!.Id ||
            next.Mobility>=old.Mobility) return false;
        return TacticChanges(old.Tactic.Id,next.Tactic.Failed,next.Tactic.Effect,old.Friendly,next.Friendly,
            old.Enemy,next.Enemy,old.ActiveSlot,old.EnemySlot,next.FallenByTactic);
    });

    public Battlefield DismissTactic()
    {
        var phase=Current.Phase;
        if (phase is not (BattlePhase.TacticRejected or BattlePhase.TacticResult))
            throw new InvalidOperationException("还没有施计结果。");
        return Transition(phase,Pad.A,240,(old,next)=>
        {
            if (phase==BattlePhase.TacticResult && old.Mobility==0)
                return DefenseAction(old,next) && old.Friendly.Units.SequenceEqual(next.Friendly.Units);
            return Unspent(old,next) && (phase==BattlePhase.TacticRejected ?
                next.Phase==BattlePhase.Tactics && next.ActiveSlot==old.ActiveSlot : next.Phase==BattlePhase.SelectUnit);
        });
    }

    public Battlefield Aim()
    {
        if(Current is {Phase:BattlePhase.Command,CanAttack:false})
            throw new InvalidOperationException("攻击需要 2 点机动力。");
        return Transition(BattlePhase.Command,Pad.A,120,
        (old,next)=>next.Phase==BattlePhase.Target && next.ActiveSlot==old.ActiveSlot,()=>
        {
            flow.Advance(30,Pad.Right);
            var m=session.Memory();
            if ((m[16],m[17],m[18])!=(0x9b,0xa1,1))
                throw new InvalidOperationException("无法核对攻击指令。");
        });
    }

    public Battlefield CancelAim()=>Transition(BattlePhase.Target,Pad.B,240,
        (old,next)=>next.Phase==BattlePhase.SelectUnit && old.Mobility==next.Mobility);

    public Battlefield AimAt(int x,int y)
    {
        var field=Current;
        if(!field.CanEngage(x,y))
            throw new InvalidOperationException("只能攻击上下左右相邻的敌军，需要 2 点机动力。");
        if(field.Phase==BattlePhase.Target) return PointAt(x,y);
        var backup=SaveSlot.Pack(session);
        try
        {
            Aim();
            return PointAt(x,y);
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield Engage()
    {
        var field=Current;
        if(!field.CanEngage(field.CursorX,field.CursorY))
            throw new InvalidOperationException("请先选中上下左右相邻的敌军。");
        var target=field.Enemy.Units.FirstOrDefault(u=>u.X==field.CursorX && u.Y==field.CursorY);
        if (target==null) throw new InvalidOperationException("请将光标移至敌军。");
        return Transition(BattlePhase.Target,Pad.A,120,(old,next)=>
            next.Phase==BattlePhase.Contact && next.ActiveSlot==old.ActiveSlot && next.EnemySlot==target.Slot);
    }

    static bool SamePair(Battlefield a,Battlefield b)=>a.ActiveSlot==b.ActiveSlot &&
        a.EnemySlot==b.EnemySlot && a.EnemyTurn==b.EnemyTurn;

    public Battlefield Respond()=>Transition(BattlePhase.Incoming,Pad.A,120,(old,next)=>
        next.Phase==BattlePhase.Formation && next.EnemyTurn && next.EnemySlot==old.EnemySlot &&
        old.IncomingTarget?.Slot==next.ActiveSlot && Unspent(old,next));

    public Battlefield EnterFormation()=>Transition(BattlePhase.Contact,Pad.A,120,(old,next)=>
        next.Phase==BattlePhase.Formation && SamePair(old,next) && next.Mobility==old.Mobility-Battlefield.AttackCost);

    public Battlefield ChangeFormation(Pad direction)
    {
        if (direction is not (Pad.Left or Pad.Right)) throw new ArgumentOutOfRangeException(nameof(direction));
        return Transition(BattlePhase.Formation,direction,30,(old,next)=>
            next.Phase==BattlePhase.Formation && SamePair(old,next) &&
            next.Formation==(old.Formation+(direction==Pad.Right ? 1 : 3))%4);
    }

    public Battlefield ConfirmFormation()=>Transition(BattlePhase.Formation,Pad.A,120,(old,next)=>
        next.Phase==BattlePhase.Orders && SamePair(old,next) && next.Formation==old.Formation,()=>
        {
            var field=Current;
            int index=field.Formation;
            flow.Advance(420,Pad.A);
            var m=session.Memory();
            if ((m[0x540],m[0x541])!=(field.EnemyTurn ? (7,3) : (6,2)) ||
                (m[16],m[17],m[18])!=(0x5a,0xcf,0x80) || m[field.EnemyTurn ? 0x56d : 0x56c]!=index)
                throw new InvalidOperationException("原版未确认所选阵形。");
        });

    public Battlefield ChangeOrder(Pad direction)
    {
        if (direction is not (Pad.Left or Pad.Right or Pad.Up or Pad.Down))
            throw new ArgumentOutOfRangeException(nameof(direction));
        return Transition(BattlePhase.Orders,direction,30,(old,next)=>
        {
            if (next.Phase!=BattlePhase.Orders || !SamePair(old,next)) return false;
            int row=old.Clash!.Row;
            var expected=old.Clash.Orders.ToArray();
            if (direction is Pad.Up or Pad.Down)
                row=(row+(direction==Pad.Down ? 1 : 3))%4;
            else
            {
                int count=old.Clash.OrderCount(row);
                expected[row]=(TroopOrder)(((int)expected[row]+(direction==Pad.Left?1:count-1))%count);
            }
            return row==next.Clash!.Row && expected.SequenceEqual(next.Clash.Orders);
        });
    }

    public Battlefield FightRound()
    {
        var phase=Current.Phase;
        if(phase==BattlePhase.Orders && Current.Clash!.Orders[0]==TroopOrder.Tactics) return OpenClashTactics();
        if (phase is not (BattlePhase.Orders or BattlePhase.ClashPause or BattlePhase.ClashResult))
            throw new InvalidOperationException("当前无法执行交战军令。");
        return BeginRound().Step(BattleRound.Limit)!;
    }

    public Battlefield SelectDuelOffer(bool accept)
    {
        var f=Current;
        if(f.Phase!=BattlePhase.DuelOffer) throw new InvalidOperationException("当前没有单挑邀战。");
        int row=accept?0:1;
        if(f.Clash!.Row==row) return f;
        return Transition(BattlePhase.DuelOffer,accept?Pad.Left:Pad.Right,30,(old,next)=>
            next.Phase==BattlePhase.DuelOffer && SamePair(old,next) && next.Clash!.Row==row);
    }

    public Battlefield AnswerDuelOffer()
    {
        // D7DB routes row zero to 05 00. The other choice resumes the current skirmish at D6FC.
        if(Current.Phase!=BattlePhase.DuelOffer) throw new InvalidOperationException("当前没有单挑邀战。");
        return BeginRound().Step(BattleRound.Limit)!;
    }

    public Battlefield OpenClashTactics()
    {
        var current=Current;
        if(current.Phase!=BattlePhase.Orders || current.Clash is not {MidFight:true} clash)
            throw new InvalidOperationException("交锋开始后才能选择战术。");
        if(clash.EffectActive) throw new InvalidOperationException("本方战术仍在生效，请选择其他军令。");
        return Transition(BattlePhase.Orders,Pad.A,300,
            (old,next)=>next.Phase==BattlePhase.ClashTactics && SamePair(old,next) &&
                next.Clash!.Points==old.Clash!.Points && next.Clash.Orders[0]==TroopOrder.Hold,()=>
            {
                if(clash.Orders[0]==TroopOrder.Tactics) return;
                for(int i=0;i<clash.Row;i++) ChangeOrder(Pad.Up);
                for(int i=0;i<=(int)clash.Orders[0];i++) ChangeOrder(Pad.Right);
            });
    }

    public Battlefield MoveClashArt(Pad key)
    {
        if(key is not (Pad.Left or Pad.Right or Pad.Up or Pad.Down)) throw new ArgumentOutOfRangeException(nameof(key));
        return Transition(BattlePhase.ClashTactics,key,30,(old,next)=>
            next.Phase==BattlePhase.ClashTactics && SamePair(old,next) && old.Clash!.Points==next.Clash!.Points);
    }

    public Battlefield SelectClashArt(int id)
    {
        var field=Current;
        if(field.Phase!=BattlePhase.ClashTactics || (uint)id>Skirmish.LastArt(field.Clash!.Points))
            throw new InvalidOperationException("战术点不足。");
        int from=field.Clash.Art;
        if(from==id) return field;
        // AD77 selects a two-column menu. Traverse the complete left column first.
        return Transition(BattlePhase.ClashTactics,Pad.None,1,(old,next)=>
            next.Phase==BattlePhase.ClashTactics && SamePair(old,next) && next.Clash!.Art==id,()=>
        {
            if((from&1)!=0) flow.Advance(30,Pad.Left);
            for(int i=0;i<Math.Abs(id/2-from/2);i++) flow.Advance(30,id/2>from/2?Pad.Down:Pad.Up);
            if((id&1)!=0) flow.Advance(30,Pad.Right);
        });
    }

    public Battlefield UseClashArt()
    {
        var field=Current;
        if(field.Phase!=BattlePhase.ClashTactics) throw new InvalidOperationException("请先选择战术。");
        var clash=field.Clash!;
        int cost=Skirmish.Cost(clash.Art);
        if(clash.Points<cost) throw new InvalidOperationException("战术点不足，可返回继续交战。");
        return Transition(BattlePhase.ClashTactics,Pad.A,300,(old,next)=>
            next.Phase==BattlePhase.ClashResult && SamePair(old,next) && next.Clash!.Art==clash.Art &&
            !next.Clash.OpposingArt && next.Clash.Points==clash.Points-cost);
    }

    public BattleRound BeginRound()=>new(session,Current);

    internal Battlefield FinishRound(Battlefield start)=>Transition(start.Phase,Pad.A,0,
        (old,next)=>SamePair(old,next) &&
            (old.Phase==BattlePhase.DuelOffer && old.Clash!.Row==0 ? next.Phase==BattlePhase.Duel :
                next.Phase is BattlePhase.Orders or BattlePhase.Withdrawal or BattlePhase.Fallen or
                    BattlePhase.ClashPause or BattlePhase.DuelOffer or BattlePhase.Duel or BattlePhase.ClashResult),roundStart:start);

    public Battlefield AcknowledgeWithdrawal()=>Transition(BattlePhase.Withdrawal,Pad.A,120,(old,next)=>
        next.Phase==BattlePhase.Injury && SamePair(old,next) && old.EnemyWithdrawing==next.EnemyWithdrawing &&
            (old.EnemyWithdrawing ? next.Clash!.EnemyHealth<=old.Clash!.EnemyHealth :
                next.Clash!.FriendlyHealth<=old.Clash!.FriendlyHealth) ||
        FieldAfterClash(old,next));

    public Battlefield ReturnToField()
    {
        var phase=Current.Phase;
        if (phase is not (BattlePhase.Injury or BattlePhase.Fallen))
            throw new InvalidOperationException("尚未结束本次交战。");
        return Transition(phase,Pad.A,240,(old,next)=>
            phase==BattlePhase.Injury && next.Phase==BattlePhase.Fallen && SamePair(old,next) &&
                (old.EnemyWithdrawing ? next.Clash!.EnemyHealth==0 : next.Clash!.FriendlyHealth==0) &&
                (next.Clash.FriendlyHealth,next.Clash.EnemyHealth)==(old.Clash!.FriendlyHealth,old.Clash.EnemyHealth) &&
                Unspent(old,next) || FieldAfterClash(old,next) &&
                (!old.EnemySurrendered || old.CombatResult!.Confirm(old,session.Memory(),session.Memory(0))));
    }

    internal static bool FieldAfterClash(Battlefield old,Battlefield next)
    {
        if(!ArmiesAfterClash(old,next)) return false;
        if(!old.EnemyTurn) return old.Mobility==0 ? DefenseAction(old,next) :
            next.Phase==BattlePhase.SelectUnit && next.Mobility==old.Mobility;
        return next.Phase switch
        {
            // BF98 spends the two points before contact. C149 posts withdrawal without another charge.
            BattlePhase.EnemyRetreat=>next.EnemyTurn && next.Mobility<=old.Mobility,
            BattlePhase.Incoming or BattlePhase.EnemyTactic or BattlePhase.Ambush=>next.Mobility<old.Mobility,
            BattlePhase.SiegeResult or BattlePhase.DayPromotion=>true,
            BattlePhase.SelectUnit=>next.Day==old.Day+(old.Defending?0:1),
            _=>false
        };
    }

    internal static bool ArmiesAfterClash(Battlefield old,Battlefield next)
    {
        var result=old.CombatResult;
        var lost=result?.Loser(old);
        bool CheckArmy(BattleArmy before,BattleArmy after,bool friendly)
        {
            bool leaving=result?.FriendlyLost==friendly;
            bool joining=result?.Exit==DuelExit.ChangeSides && !leaving;
            bool Matches(BattleUnit unit)=>unit.Slot==lost?.Slot && unit.Officer==lost.Officer;
            if(lost!=null && after.Units.Any(Matches)!=joining) return false;
            int allowance=joining ? lost!.Troops : 0;
            return after.Troops<=before.Troops+allowance && after.Units.All(u=>
                joining && Matches(u) && u.Troops<=allowance ||
                before.Units.Any(p=>p.Slot==u.Slot && p.Officer==u.Officer));
        }
        return next.Friendly.Troops+next.Enemy.Troops<=old.Friendly.Troops+old.Enemy.Troops &&
            CheckArmy(old.Friendly,next.Friendly,true) && CheckArmy(old.Enemy,next.Enemy,false);
    }

    public Battlefield DuelCursor(Pad direction)
    {
        if (direction is not (Pad.Left or Pad.Right or Pad.Up or Pad.Down))
            throw new ArgumentOutOfRangeException(nameof(direction));
        var duel=Current.Duel;
        bool vertical=direction is Pad.Up or Pad.Down;
        if (duel==null || duel.Step!=DuelStep.Choice &&
            !(duel.Step==DuelStep.Inspect && vertical || duel.Step==DuelStep.Submenu && !vertical))
            throw new InvalidOperationException("当前没有可切换的单挑选项。");
        int index=duel.Choice;
        if (!vertical && index==6) throw new InvalidOperationException("末行只有一个选项。");
        int count=(index&1)==0 ? 8 : 6;
        int expected=duel.Step!=DuelStep.Choice || !vertical ? index^1 :
            (index+count+(direction==Pad.Down ? 2 : -2))%count;
        return Transition(BattlePhase.Duel,direction,duel.Step==DuelStep.Inspect ? 120 : 30,(old,next)=>
            SamePair(old,next) && next.Duel?.Step==duel.Step && next.Duel.Choice==expected);
    }

    public Battlefield CloseDuelPanel()
    {
        if (Current.Duel?.Step is not (DuelStep.Inspect or DuelStep.Submenu))
            throw new InvalidOperationException("当前单挑阶段不能返回。");
        return Transition(BattlePhase.Duel,Pad.B,120,(old,next)=>
            SamePair(old,next) && next.Duel?.Step==DuelStep.Choice);
    }

    public Battlefield ContinueDuel()
    {
        var duel=Current.Duel ?? throw new InvalidOperationException("当前没有单挑。");
        if (duel is {Step:DuelStep.Choice,Choice:3,RulerCannotSurrender:true})
            throw new InvalidOperationException("君主不能投降，请选择其他军令。");
        if (duel is {Step:DuelStep.Choice,Choice:4,Provoked:true})
            throw new InvalidOperationException("受到激将，暂时不能使用计谋。");
        if (duel.Step==DuelStep.Inspect) return CloseDuelPanel();
        return Transition(BattlePhase.Duel,Pad.A,duel.Step==DuelStep.Opening ? 120 : 480,(old,next)=>
        {
            if (duel.Result is {} result && next.Phase!=BattlePhase.Duel)
                return FieldAfterClash(old,next) && result.Confirm(old,session.Memory(),session.Memory(0));
            if (duel.Leaving && next.Phase!=BattlePhase.Duel)
                return FieldAfterClash(old,next) || SamePair(old,next) &&
                    next.Phase is BattlePhase.Withdrawal or BattlePhase.Fallen or BattlePhase.Orders or BattlePhase.ClashPause or BattlePhase.DuelOffer;
            if (!SamePair(old,next) || next.Duel is not { } after) return false;
            if (duel.Step==DuelStep.Choice && duel.Choice==5) return after.Step==DuelStep.Inspect;
            if (duel.Step==DuelStep.Choice && duel.Choice==4) return after.Step==DuelStep.Submenu;
            return after.Step is not (DuelStep.Inspect or DuelStep.Submenu);
        });
    }

    public Battlefield PrepareEndDay()=>Transition(BattlePhase.Command,Pad.A,120,
        (old,next)=>next.Phase==BattlePhase.EndDay && old.ActiveSlot==next.ActiveSlot,()=>
        {
            flow.Advance(30,Pad.Down);
            flow.Advance(30,Pad.Right);
            var m=session.Memory();
            if ((m[16],m[17],m[18])!=(0x9b,0xa1,3))
                throw new InvalidOperationException("无法核对结束本日的选项。");
        });

    public Battlefield CancelEndDay()=>Transition(BattlePhase.EndDay,Pad.B,240,
        (_,next)=>next.Phase==BattlePhase.SelectUnit);

    static bool DefenseAction(Battlefield old,Battlefield next)=>
        (next.Phase is BattlePhase.SelectUnit or BattlePhase.Incoming or BattlePhase.EnemyTactic or BattlePhase.EnemyRetreat ||
         next.Phase is BattlePhase.SiegeResult or BattlePhase.DayPromotion || next is {EnemyTurn:true,Phase:BattlePhase.Ambush}) &&
        old.Friendly.Owner==next.Friendly.Owner && old.Enemy.Owner==next.Enemy.Owner;

    public Battlefield ConfirmEndDay()=>Transition(BattlePhase.EndDay,Pad.A,540,DefenseAction);

    public BattleRound BeginEndDay()=>new(session,Current,true);

    internal Battlefield FinishDay(Battlefield old)
    {
        var next=Current;
        if(next.Day!=ExpectedDay(old,next,true) || old.Friendly.City!=next.Friendly.City ||
            old.Enemy.City!=next.Enemy.City || !DefenseAction(old,next))
            throw new InvalidOperationException("敌军行动未能核对，已恢复结束本日前的进度。");
        return next;
    }

    // 0C:BEBA waits on the AI, BF19 moves a unit, BD2C checks remaining slots.
    // Read the cartridge again only after consuming the requested idle frames.
    internal IEnumerable<int> HandoffBlocks(Battlefield old)
    {
        var m=session.Memory();
        for(int block=0;block<6 && WaitingForHandoff(old.Defending,m);block++)
        {
            yield return 120;
            m=session.Memory();
        }
        // 0C:A08D can still be centering the map on a distant commander.
        if((m[0x500],m[0x501])!=(0,2) || PromptReady(m) &&
            old.Phase is not (BattlePhase.EnemyTacticResult or BattlePhase.EnemyRetreat)) yield break;
        for(int block=0;block<4;block++)
        {
            yield return 90;
            m=session.Memory();
            if((m[0x500],m[0x501])!=(0,2) || PromptReady(m)) break;
        }
        if((m[0x500],m[0x501])!=(0,2) || !PromptReady(m))
            throw new InvalidOperationException("尚未获得我军指挥权。");
    }

    public Battlefield AcknowledgeEnemyRetreat()
    {
        var field=Current;
        if(field.Phase!=BattlePhase.EnemyRetreat || field.EnemyCommanderRetreating)
            throw new InvalidOperationException("当前没有敌方副将撤退。");
        var officer=field.Enemy.Units.Single(u=>u.Slot==field.EnemySlot);
        int city=field.EnemyRetreatCity;
        var before=session.Memory(0);
        var roster=before.AsSpan(city*32+17,10).ToArray();
        roster[Array.IndexOf(roster,(byte)255)]=officer.Officer;
        return Transition(BattlePhase.EnemyRetreat,Pad.A,240,(old,next)=>
        {
            var ram=session.Memory(0);
            return DefenseAction(old,next) && Opening.RulerIndex(ram[city*32])==old.Enemy.Owner &&
                roster.AsSpan().SequenceEqual(ram.AsSpan(city*32+17,10)) &&
                before.AsSpan(0x3c8+12*officer.Officer,2).SequenceEqual(ram.AsSpan(0x3c8+12*officer.Officer,2)) &&
                old.Friendly.Units.SequenceEqual(next.Friendly.Units) &&
                next.Enemy.Troops==old.Enemy.Troops-officer.Troops &&
                next.Enemy.Units.Select(u=>(u.Slot,u.Officer,u.Troops)).SequenceEqual(
                    old.Enemy.Units.Where(u=>u!=officer).Select(u=>(u.Slot,u.Officer,u.Troops)));
        });
    }

    public Battlefield ContinueEnemyTactic()
    {
        if (Current.Phase==BattlePhase.EnemyTacticResult)
            return Transition(BattlePhase.EnemyTacticResult,Pad.A,240,DefenseAction);
        return Transition(BattlePhase.EnemyTactic,Pad.A,240,(old,next)=>
        {
            return next.EnemyEffect is { } result && SamePair(old,next) && next.Mobility==old.Mobility &&
                TacticChanges(result.Id,result.Failed,result.Effect,old.Enemy,next.Enemy,old.Friendly,next.Friendly,
                    old.EnemySlot,session.Memory(0)[0xf8e],next.FallenByTactic);
        });
    }

    internal static bool PromptReady(ReadOnlySpan<byte> m)=>m[0x300]==255 && m[0x304]==255;

    // 0D:C38C-C3BB waits for scrolling and the portrait before accepting input.
    internal static bool DeploymentReady(ReadOnlySpan<byte> m,bool confirm)=>
        m[0x508]==0 && m[0x7e]==0 && m[0x40d]==255 && (!confirm || PromptReady(m));

    // BDDB selects the side. BE3F and BDF5 load its controller independently.
    // Advance only through states that the cartridge leaves without a button.
    internal static bool WaitingForHandoff(bool defending,ReadOnlySpan<byte> m)
    {
        bool cpu=m[0x504]==(defending?128:0);
        if(m[0x504] is not (0 or 128) || m[0x50f]!=(cpu?3:0)) return false;
        return (m[0x500],m[0x501]) switch
        {
            (0,0) or (7,2 or 4 or 5 or 7)=>true,
            // 09:CF24 may publish the result before 0D:DF27 allows the next input.
            (7,3)=>!PromptReady(m),
            // C186 waits on DF27 before presenting the enemy's withdrawal.
            (8,14)=>cpu && !PromptReady(m),
            (0,1)=>!cpu,
            (4,2 or 3 or 4) or (8,<=5 or 8 or 12 or 13)=>cpu,
            _=>false
        };
    }

    // 0D:C6B9 returns to 00/00 after a clash. At zero mobility A082 jumps to
    // BDC0 immediately. A duel or an injury notification can still precede it.
    static bool SettlingClash(Battlefield field)=>field.Mobility==0 &&
        field.Phase is BattlePhase.Withdrawal or BattlePhase.Injury or BattlePhase.Fallen or BattlePhase.Duel;

    internal static int ExpectedDay(Battlefield old,Battlefield next,bool endConfirmed)
    {
        // BDDB switches sides. BE01 has already incremented the day at 07/06.
        if(old.Phase==BattlePhase.DayPromotion) return old.Day;
        bool handover=old.Phase==BattlePhase.EndDay && endConfirmed || old.EnemyTurn ||
            SettlingClash(old) && DefenseAction(old,next) ||
            old.Phase==BattlePhase.TacticResult && old.Mobility==0 ||
            old.Phase is BattlePhase.Village or BattlePhase.Movement or BattlePhase.Ambush && old.Mobility==0 &&
                next.Phase is not (BattlePhase.Village or BattlePhase.Movement) && (next.Ambush==null || next.EnemyTurn) &&
                next.AttackResult!=DefenseOutcome.FortTaken;
        bool newDay=old.Defending ? handover && !old.EnemyTurn :
            handover && (next.Phase is BattlePhase.SelectUnit or BattlePhase.DayPromotion ||
                next.AttackResult is DefenseOutcome.AttackerOutOfRice or DefenseOutcome.DefenderOutOfRice or DefenseOutcome.TimeLimit);
        return old.Day+(newDay ? 1 : 0);
    }

    // 0E:A3D7 waits for B870 for commanders and ordinary officers alike.
    void WaitForDefeat(Battlefield old)
    {
        if(old.Phase!=BattlePhase.Fallen) return;
        for(int n=0;n<360 && Skirmish.DrawingDefeat(session.Memory());n++) session.Step();
        if(Skirmish.DrawingDefeat(session.Memory()) || Current is not {Phase:BattlePhase.Fallen} ready ||
            !SamePair(old,ready) || ready.Day!=old.Day)
            throw new InvalidOperationException("交战结果尚未就绪，已撤回操作。");
    }

    Battlefield Transition(BattlePhase expected,Pad key,int frames,Func<Battlefield,Battlefield,bool> accept,
                           Action? prepare=null,Battlefield? roundStart=null)
    {
        var old=roundStart??Current;
        if (old.Phase!=expected) throw new InvalidOperationException("当前战场阶段不能执行此操作。");
        var backup=roundStart==null ? SaveSlot.Pack(session) : null;
        try
        {
            prepare?.Invoke();
            WaitForDefeat(old);
            // 0C:A0C1 checks DF27 even when a withdrawal has already restored
            // 00/02. Directions, inspect and select must all wait for that check.
            if(expected==BattlePhase.SelectUnit)
            {
                var m=session.Memory();
                for(int i=0;i<360 && !PromptReady(m);i++)
                {
                    session.Step();
                    m=session.Memory();
                    if((m[0x500],m[0x501])!=(0,2))
                        throw new InvalidOperationException("选将阶段已改变，已撤回操作。");
                }
                if(!PromptReady(m))
                    throw new InvalidOperationException("选将提示尚未就绪，已撤回操作。");
            }
            if(expected==BattlePhase.Deployment)
            {
                var m=session.Memory();
                for(int i=0;i<360 && !DeploymentReady(m,key==Pad.A);i++)
                {
                    session.Step();
                    m=session.Memory();
                    if((m[0x500],m[0x501])!=(10,6) || m[0x509]!=old.ActiveSlot)
                        throw new InvalidOperationException("待部署部队已改变，已撤回操作。");
                }
                if(!DeploymentReady(m,key==Pad.A))
                    throw new InvalidOperationException("布阵尚未就绪，已撤回操作。");
            }
            // BFC7 and C06B ignore input until DF27 reports both queues idle.
            // 08 06 and 08 09 may appear during scrolling after a previous melee.
            if(expected is BattlePhase.EnemyTactic or BattlePhase.Incoming)
            {
                int step=expected==BattlePhase.Incoming?6:9;
                var m=session.Memory();
                for(int i=0;i<360 && !PromptReady(m);i++)
                {
                    session.Step();
                    m=session.Memory();
                    if((m[0x500],m[0x501])!=(8,step) || m[0x509]!=old.EnemySlot)
                        throw new InvalidOperationException("敌军行动已改变，已撤回操作。");
                }
                if(!PromptReady(m))
                    throw new InvalidOperationException("敌军行动尚未就绪，已撤回操作。");
            }
            flow.Advance(frames,key);
            var prize=AcknowledgePrize(old);
            var growth=expected is BattlePhase.Duel or BattlePhase.Fallen or BattlePhase.Withdrawal or BattlePhase.Injury or BattlePhase.TacticResult or BattlePhase.Ambush ?
                AcknowledgeGrowth(old) : null;
            if(old.Duel is {Leaving:true})
            {
                // C46E returns to the skirmish. Let it settle without pressing A on the next order.
                for(int n=0;n<40 && Duel.ResumingMelee(session.Memory());n++)
                    flow.Advance(60);
                if(Duel.ResumingMelee(session.Memory()))
                    throw new InvalidOperationException("单挑后的交战尚未结束，已撤回操作。");
            }
            if (old.Duel?.Step==DuelStep.Opening)
            {
                // 18:C5D2, C773 and CC0A advance the CPU's opening strike without input.
                // Stop as soon as the animation yields to a different state.
                for(int i=0;i<2;i++)
                {
                    var m=session.Memory();
                    if ((m[0x540],m[0x541],m[0x4aa])!=(5,2,1) ||
                        (m[0x4a8],m[0x4a9]) is not ((0x10,5) or (0x11,4) or (0x13,1))) break;
                    flow.Advance(120);
                }
            }
            if(expected is BattlePhase.Duel or BattlePhase.Orders or BattlePhase.ClashPause or BattlePhase.DuelOffer
                or BattlePhase.ClashTactics or BattlePhase.ClashResult)
            {
                // B440 returns from the area attack to the result prompt, without another decision.
                for(int i=0;i<900;i++)
                {
                    var stage=session.Memory();
                    if(stage[0x540]!=9 && !(stage[0x540]==8 && stage[0x541]>=3 &&
                        (stage[0x300]!=255 || stage[0x304]!=255))) break;
                    session.Step();
                }
                for(int i=0;i<360;i++)
                {
                    var m=session.Memory();
                    if((m[0x540],m[0x541]) is not ((10,4) or (10,5)) || Skirmish.IsDuelOffer(m)) break;
                    session.Step();
                }
                // Never send a second confirmation while the CPU is drawing a new challenge.
                for(int i=0;i<360 && Duel.WaitingForDialogue(session.Memory());i++) session.Step();
                if(Duel.WaitingForDialogue(session.Memory()))
                    throw new InvalidOperationException("单挑对白尚未就绪，已撤回操作。");
            }
            // The last placement and the end of movement scroll the tactical map.
            if (key==Pad.A && (expected==BattlePhase.Movement ||
                (expected==BattlePhase.Deployment && old.ActiveSlot%10+1==old.Friendly.Units.Count)))
                flow.Advance(120);
            // A0C1 checks DF27 before processing any input. A second deployment
            // can already read 00 02 while the map is still scrolling.
            if(old.Defending || old.EnemyTurn || SettlingClash(old) || expected is BattlePhase.EndDay or BattlePhase.DayPromotion ||
                old.Mobility==0 && expected is BattlePhase.Movement or BattlePhase.Village or BattlePhase.Ambush or BattlePhase.TacticResult)
            {
                foreach(int count in HandoffBlocks(old)) flow.Advance(count);
            }
            if(roundStart!=null || expected is BattlePhase.Duel or BattlePhase.Withdrawal or BattlePhase.Injury)
            {
                // No extra confirmation pulse: the withdrawal roll follows the player's reply.
                for(int i=0;i<360 && Skirmish.DrawingWithdrawal(session.Memory());i++) session.Step();
                if(Skirmish.DrawingWithdrawal(session.Memory()))
                    throw new InvalidOperationException("撤离消息尚未就绪，已撤回操作。");
            }
            var next=Current;
            int expectedDay=ExpectedDay(old,next,key==Pad.A);
            if (expectedDay!=next.Day || old.Friendly.City!=next.Friendly.City || old.Enemy.City!=next.Enemy.City ||
                !accept(old,next))
                throw new InvalidOperationException("当前操作不可用，战场已恢复。");
            return prize==null && growth==null ? next : next with {Prize=prize,Growth=growth};
        }
        catch
        {
            if(backup!=null) SaveSlot.Load(session,backup);
            throw;
        }
    }
}
