using BawangHD;
using System.Buffers.Binary;

internal static class CheckpointCheck
{
    public static void Run(NesSession session)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var file=Path.Combine(dir.FullName,"test.checkpoint");
            string[] plan=["start 1 11","advance"];
            var checkpoint=new ConquestCheckpoint(file,plan);
            var opening=new Opening(session);
            opening.NewGame();
            opening.Select(1);
            opening.Confirm();
            opening.Browse(11);
            long first=session.Frame;
            checkpoint.Write(session,1);
            var old=File.ReadAllBytes(file);
            opening.Advance(30);
            long second=session.Frame;
            checkpoint.Write(session,2);
            var current=File.ReadAllBytes(file);
            if(!File.ReadAllBytes(file+".bak").SequenceEqual(old) ||
                checkpoint.Resume(session)!=2 || session.Frame!=second) throw new InvalidDataException("rotation");

            int state=12+BinaryPrimitives.ReadInt32LittleEndian(current.AsSpan(8));
            int prior=12+BinaryPrimitives.ReadInt32LittleEndian(old.AsSpan(8));
            byte[][] broken=[ [..old[..prior],..current[state..]], [..current[..state],..old[prior..]],
                current[..(state-1)], current[..^1] ];
            foreach(var data in broken)
            {
                File.WriteAllBytes(file,data);
                if(checkpoint.Resume(session)!=1 || session.Frame!=first)
                    throw new InvalidDataException("mixed generations");
            }
            checkpoint.Write(session,1);
            if(!File.ReadAllBytes(file+".bak").SequenceEqual(old)) throw new InvalidDataException("lost backup");
            plan[0]="start 2 11";
            try { checkpoint.Resume(session); }
            catch(InvalidDataException) { Console.WriteLine("BWH_CHECKPOINT_OK"); return; }
            throw new InvalidDataException("changed prefix accepted");
        }
        finally { dir.Delete(true); }
    }
}
