using System.Buffers.Binary;

namespace BawangHD;

/// <summary>Bounds for directional input, not for the ROM's automatic initial placement.</summary>
public readonly record struct DeploymentZone(int Left,int Top,int Right,int Bottom)
{
    public bool Contains(int x,int y)=>x>=Left && x<Right && y>=Top && y<Bottom && y!=15;

    public static DeploymentZone Read(byte[] rom,int attackingCity,int defendedCity,bool defending=true)
    {
        Cartridge.Verify(rom);
        if(attackingCity is <0 or >=30 || defendedCity is <0 or >=30)
            throw new ArgumentOutOfRangeException(nameof(defendedCity));
        static int Offset(int bank,int pc)=>16+bank*8192+(pc&8191);
        var row=rom.AsSpan(Offset(0x10,0x9d72)+8*defendedCity,8);
        int index=row.IndexOf((byte)attackingCity);
        if(index<0) throw new InvalidOperationException("来袭城市与守城不相邻。");
        int choices=defending ? Offset(0x11,0x9ab4) : Offset(0x10,0x9e62);
        int variant=rom[choices+8*defendedCity+index];
        int table=BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(Offset(6,defending?0x94d6:0x932e)+2*defendedCity));
        var limits=rom.AsSpan(Offset(6,table)+4*variant,4);
        return new(limits[1],limits[0],limits[3],limits[2]);
    }
}

// C3F5 checks occupancy only. The bounds and directional limits apply after auto-placement.
public sealed class DeploymentRoutes
{
    static readonly (int dx,int dy,Pad key)[] Directions=
        [(-1,0,Pad.Left),(1,0,Pad.Right),(0,-1,Pad.Up),(0,1,Pad.Down)];
    readonly Dictionary<(int X,int Y),((int,int) Previous,Pad Key)> paths=new();
    readonly HashSet<(int,int)> occupied;
    readonly (int X,int Y) origin;
    public IEnumerable<(int X,int Y)> Cells=>paths.Keys;

    public DeploymentRoutes(byte[] rom,Battlefield field)
    {
        if(field.Phase is not (BattlePhase.Arrival or BattlePhase.Deployment))
            throw new InvalidOperationException("当前不能布阵。");
        var zone=DeploymentZone.Read(rom,field.Attack.City,field.Defense.City,field.Defending);
        occupied=field.Friendly.Units.Concat(field.Enemy.Units).Where(u=>u.Placed && u.Slot!=field.ActiveSlot)
            .Select(u=>(u.X,u.Y)).ToHashSet();
        origin=(field.CursorX,field.CursorY);
        if(field.Phase==BattlePhase.Arrival)
        {
            for(int y=zone.Top;y<Math.Min(20,zone.Bottom);y++)
            for(int x=zone.Left;x<Math.Min(31,zone.Right);x++)
                if(zone.Contains(x,y) && !occupied.Contains((x,y))) paths.Add((x,y),default);
            return;
        }
        var queue=new Queue<(int X,int Y)>();
        paths.Add(origin,default);
        queue.Enqueue(origin);
        while(queue.TryDequeue(out var at))
        {
            foreach(var (dx,dy,key) in Directions)
            {
                int x=at.X+dx,y=at.Y+dy;
                if(y==15) y+=dy;
                // C4F6 and C570. An automatic placement at Y=20 can move sideways.
                if((dx>0 && x>=31) || (dy>0 && y>=20) || !zone.Contains(x,y)
                    || occupied.Contains((x,y)) || !paths.TryAdd((x,y),(at,key))) continue;
                queue.Enqueue((x,y));
            }
        }
    }

    public IEnumerable<Pad> Steps(int x,int y)
    {
        if(origin.X<0) throw new InvalidOperationException("请先开始布阵。");
        if(occupied.Contains((x,y))) throw new InvalidOperationException("该位置已有部队。");
        if(!paths.ContainsKey((x,y))) throw new InvalidOperationException("请在金色区域内选择空格。");
        var moves=new Stack<Pad>();
        for(var point=(x,y);point!=origin;point=paths[point].Previous) moves.Push(paths[point].Key);
        return moves;
    }
}
