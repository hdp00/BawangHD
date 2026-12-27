using BawangHD;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

// One atomic unit: version, completed count, UTF-8 prefix and a framed BWH2 snapshot.
// The outer checksum binds the prefix to the exact snapshot, including its frame number.
internal sealed class ConquestCheckpoint(string file,IReadOnlyList<string> lines)
{
    const int Header=12, Digest=32;

    byte[] Prefix(int count)
    {
        if(count<0 || count>lines.Count) throw new InvalidDataException("Invalid conquest step count");
        return Encoding.UTF8.GetBytes(string.Join("\n",lines.Take(count)));
    }

    public void Write(NesSession session,int completed)
    {
        var route=Prefix(completed);
        var state=SaveSlot.Pack(session);
        var data=new byte[Header+route.Length+state.Length+Digest];
        "BWC1"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4),completed);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8),route.Length);
        route.CopyTo(data,Header);
        state.CopyTo(data,Header+route.Length);
        SHA256.HashData(data.AsSpan(0,data.Length-Digest),data.AsSpan(data.Length-Digest));

        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(true);
            }
            if(File.Exists(file))
                File.Replace(temp,file,Intact(File.ReadAllBytes(file))?file+".bak":null);
            else File.Move(temp,file);
        }
        finally { File.Delete(temp); }
    }

    static bool Intact(ReadOnlySpan<byte> data)=>data.Length>Header+Digest && data.StartsWith("BWC1"u8) &&
        data[^Digest..].SequenceEqual(SHA256.HashData(data[..^Digest]));

    public int Resume(NesSession session)
    {
        if(!File.Exists(file) && !File.Exists(file+".bak"))
            throw new InvalidDataException("No paired conquest checkpoint. Legacy .bwh/.route files cannot prove a match.");
        try { return Restore(session,File.ReadAllBytes(file)); }
        catch(Exception e) when ((e is InvalidDataException or FileNotFoundException) && File.Exists(file+".bak"))
        {
            int count=Restore(session,File.ReadAllBytes(file+".bak"));
            Console.WriteLine($"BWH_CONQUEST_BACKUP steps={count} frame={session.Frame}");
            return count;
        }
    }

    int Restore(NesSession session,ReadOnlySpan<byte> data)
    {
        if(!Intact(data)) throw new InvalidDataException("Incomplete or mismatched conquest checkpoint");
        int count=BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        int size=BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        if(size<0 || size>=data.Length-Header-Digest || !data.Slice(Header,size).SequenceEqual(Prefix(count)))
            throw new InvalidDataException("Conquest route prefix changed");
        SaveSlot.Load(session,data[(Header+size)..^Digest]);
        return count;
    }
}
