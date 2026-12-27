namespace BawangHD;

public readonly record struct FieldMove(int Slot, byte Officer, int FromX, int FromY, int X, int Y);

// Short-lived read-only observer. The computer can complete multiple moves in
// one controller transition. A render frame or a final snapshot misses those.
public sealed class FieldTrack : IDisposable
{
    readonly NesSession session;
    readonly int rows;
    readonly BattleUnit[] units;
    readonly List<FieldMove> moves=[];
    public IReadOnlyList<FieldMove> Moves=>moves;

    public FieldTrack(NesSession session, Battlefield start)
    {
        if(session.Tracking!=null) throw new InvalidOperationException("战场动作采样已启动。");
        this.session=session;
        units=start.Defense.Units.Concat(start.Attack.Units).Where(u=>u.Placed).ToArray();
        rows=BattleTerrain.Height+(start.Defense.City==0?1:0);
        session.Tracking=this;
    }

    public void ReadCurrent()=>Read(session.Memory());

    internal void Read(ReadOnlySpan<byte> m)
    {
        for(int i=0;i<units.Length;i++)
        {
            var u=units[i];
            int x=m[0x600+u.Slot],y=m[0x614+u.Slot];
            if((u.X,u.Y)==(x,y) || m[0x664+u.Slot]!=u.Officer || x>=BattleTerrain.Width ||
               y==15 || y>20 || BattleTerrain.Row(y)>=rows) continue;
            moves.Add(new(u.Slot,u.Officer,u.X,u.Y,x,y));
            units[i]=u with {X=x,Y=y};
        }
    }

    public void Dispose()
    {
        if(session.Tracking==this) session.Tracking=null;
    }
}
