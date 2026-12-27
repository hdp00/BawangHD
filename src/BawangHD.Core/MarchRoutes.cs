namespace BawangHD;

public readonly record struct MarchStep(int X,int Y,Pad Direction,int Cost);

// The preview only selects directions. Every step still passes through 0C:A64A.
public sealed class MarchRoutes
{
    const int Width=BattleTerrain.Width,Count=Width*(BattleTerrain.Height+1);
    readonly int[] costs=new int[Count],parents=new int[Count];
    readonly Pad[] keys=new Pad[Count];
    readonly int origin;
    readonly bool[] contact=new bool[Count];
    static readonly (int dx,int dy,Pad key)[] directions=
        [(-1,0,Pad.Left),(1,0,Pad.Right),(0,-1,Pad.Up),(0,1,Pad.Down)];

    static int Index(int x,int y)=>x is >=0 and <Width ? BattleTerrain.Row(y)*Width+x :
        throw new ArgumentOutOfRangeException(nameof(x));

    internal static int StepCost(ReadOnlySpan<byte> rom,int mode,int troop,TerrainKind terrain)
    {
        // 0D:DB46 maps the three service tiles to plain terrain. 0C:A7E7
        // selects a column with the troop bits and a table using 063C,X.
        int kind=(int)terrain>=6?2:(int)terrain;
        return rom[16+12*8192+(mode>=6?0x823:0x83f)+kind*4+troop];
    }

    internal MarchRoutes(Battlefield field,BattleTerrain land,ReadOnlySpan<byte> rom,int mode,int troop)
    {
        if(field.Phase is not (BattlePhase.Movement or BattlePhase.Command) || (uint)troop>2)
            throw new InvalidOperationException("当前无法预览行军路线。");
        origin=Index(field.CursorX,field.CursorY);
        var blocked=new bool[Count];
        foreach(var unit in field.Attack.Units.Concat(field.Defense.Units))
            if(unit.Placed && unit.Slot!=field.ActiveSlot) blocked[Index(unit.X,unit.Y)]=true;
        Array.Fill(costs,int.MaxValue);
        costs[origin]=0;
        var queue=new PriorityQueue<int,(int cost,int order)>();
        int serial=0;
        queue.Enqueue(origin,(0,serial++));
        while(queue.TryDequeue(out int at,out var distance))
        {
            if(costs[at]!=distance.cost) continue;
            foreach(var (dx,dy,key) in directions)
            {
                int x=at%Width+dx,row=at/Width+dy;
                if((uint)x>=Width || (uint)row>=land.Rows || dy>0 && row>=BattleTerrain.Height) continue;
                int next=row*Width+x;
                if(blocked[next]) continue;
                int price=StepCost(rom,mode,troop,land[x,BattleTerrain.NativeY(row)]);
                if(price==0 || costs[at]+price>=costs[next]) continue;
                costs[next]=costs[at]+price;
                parents[next]=at;
                keys[next]=key;
                queue.Enqueue(next,(costs[next],serial++));
            }
        }
        // A174 checks the two-point cost. A368 considers only four neighbours.
        foreach(var unit in field.Enemy.Units.Where(u=>u.Placed))
        foreach(var (dx,dy,_) in directions)
        {
            int x=unit.X+dx,row=BattleTerrain.Row(unit.Y)+dy;
            if((uint)x>=Width || (uint)row>=land.Rows) continue;
            int at=row*Width+x;
            contact[at]=costs[at]<=field.Mobility-Battlefield.AttackCost;
        }
    }

    public bool CanApproach(int x,int y)=>contact[Index(x,y)];
    public int Cost(int x,int y)=>costs[Index(x,y)];
    public IEnumerable<MarchStep> Steps(int x,int y)
    {
        var steps=new Stack<MarchStep>();
        int at=Index(x,y);
        if(costs[at]==int.MaxValue) throw new InvalidOperationException("目标已被占据或无法到达。");
        for(;at!=origin;at=parents[at])
            steps.Push(new(at%Width,BattleTerrain.NativeY(at/Width),keys[at],costs[at]));
        return steps;
    }
}

public sealed partial class BattleController
{
    // 0C:A478 clears the path. A85B pushes three bytes per step and
    // A650 ignores undo when the path is empty.
    public bool CanUndoMarch=>Current.Phase==BattlePhase.Movement && session.Memory()[0x50a]!=0;

    // One pointer gesture may span several native menus. Roll all of it
    // back if the destination cannot be reached or a different prompt appears.
    public Battlefield CommandAt(int x,int y,bool endDay=false)
    {
        var f=Current;
        if(f.Phase is not (BattlePhase.SelectUnit or BattlePhase.Command) ||
           !f.Friendly.Units.Any(u=>u.Placed && u.X==x && u.Y==y))
            throw new InvalidOperationException("请点击本军部队。");
        var backup=SaveSlot.Pack(session);
        try
        {
            if(f.Phase==BattlePhase.Command) CancelCommand();
            PointAt(x,y);
            var next=Select();
            return endDay ? PrepareEndDay() : next;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public Battlefield FinishAndAim(int x,int y)
    {
        var f=Current;
        if(f.Phase!=BattlePhase.Movement || f.Mobility<Battlefield.AttackCost ||
           !f.Enemy.Units.Any(u=>u.X==x && u.Y==y && Battlefield.Adjacent(f.CursorX,f.CursorY,u)))
            throw new InvalidOperationException("需要相邻敌军和 2 点机动力。");
        var backup=SaveSlot.Pack(session);
        try
        {
            var next=FinishMove();
            // A fort, village, ambush or other interruption takes precedence.
            if(next.Phase!=BattlePhase.SelectUnit) return next;
            if(Select().ActiveSlot!=f.ActiveSlot) throw new InvalidOperationException("落点部队已变更。");
            return AimAt(x,y);
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }

    public MarchRoutes Routes()
    {
        var field=Current;
        if(field.Phase is not (BattlePhase.Movement or BattlePhase.Command)) throw new InvalidOperationException("请先选择部队。");
        int slot=field.ActiveSlot;
        var m=session.Memory();
        int troop=(session.Memory(0)[0x3cb+12*m[0x664+slot]]>>2)&3;
        return new(field,new BattleTerrain(session.Rom,field.Defense.City),session.Rom,m[0x63c+slot],troop);
    }

    public Battlefield MarchTo(int x,int y)
    {
        var field=Current;
        if(field.Phase is not (BattlePhase.Movement or BattlePhase.Command))
            throw new InvalidOperationException("请先选择部队。");
        var routes=Routes();
        int cost=routes.Cost(x,y);
        if(cost==int.MaxValue) throw new InvalidOperationException("目标已被占据或无法到达。");
        if(cost>field.Mobility) throw new InvalidOperationException($"到达该格需要 {cost} 点机动力。");
        var backup=SaveSlot.Pack(session);
        int mobility=field.Mobility;
        try
        {
            if(field.Phase==BattlePhase.Command) field=StartMove();
            foreach(var step in routes.Steps(x,y))
            {
                field=Nudge(step.Direction);
                if((field.CursorX,field.CursorY,field.Mobility)!=(step.X,step.Y,mobility-step.Cost))
                    throw new InvalidOperationException("实际行军与预览不符，已返回移动前的位置。");
            }
            return field;
        }
        catch { SaveSlot.Load(session,backup); throw; }
    }
}
