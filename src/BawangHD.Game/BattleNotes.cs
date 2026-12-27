using BawangHD;
using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using File=System.IO.File;

public partial class Main
{
    // Keep the 1.5 snapshot compatible. Notes contain display history only and
    // are never replayed as orders. A missing note is equivalent to an old save.
    sealed record BattleNote(string Digest,CampaignBattle? Battle,DispatchLine[] Lines)
    {
        public bool Valid()=>Lines is {Length:<=20} &&
            Lines.All(l=>l is {Route.Length:<=12,Names.Length:<=120,Troops:>=0 and <=20000}) &&
            (Battle==null || Battle is {City:>=0 and <30,Origin:>=-1 and <30,Player:>=0 and <7,
                OurCommander:null or <237,TheirCommander:null or <237,
                Date.Length:<=32,Ours.Length:<=8,Theirs.Length:<=8,People.Count:<=20} &&
                Battle.People.All(p=>p.Value!=null && p.Key==p.Value.Id && p.Key<237 &&
                    p.Value.Destination is >=-1 and <30 && p.Value.Troops is >=-1 and <=1000 &&
                    p.Value.Event is "" or "战死" or "投降" or "转投" or "撤至"));
    }

    // GameSave has already verified the dated packet, including its trailing digest.
    static string BattleDigest(string path)
    {
        using var file=File.OpenRead(path);
        Span<byte> digest=stackalloc byte[32];
        file.Seek(-digest.Length,SeekOrigin.End);
        file.ReadExactly(digest);
        return Convert.ToHexString(digest);
    }

    static BattleNote? ReadBattleNote(string path,bool backup)
    {
        try
        {
            var file=new FileInfo(path+".battle.json");
            if(!file.Exists || file.Length>65536) return null;
            var digest=BattleDigest(backup?path+".bak":path);
            var notes=JsonSerializer.Deserialize<BattleNote?[]>(File.ReadAllBytes(file.FullName));
            return notes?.FirstOrDefault(n=>n!=null && n.Digest==digest && n.Valid());
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    void SaveBattleNote(string path)
    {
        if(battleRecord==null && dispatched.Length==0) return;
        try
        {
            var note=new BattleNote(BattleDigest(path),battleRecord,dispatched);
            var previous=ReadBattleNote(path,true);
            string file=path+".battle.json";
            File.WriteAllBytes(file+".tmp",JsonSerializer.SerializeToUtf8Bytes(new[]{note,previous}));
            File.Move(file+".tmp",file,true);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning("存档已保存，未能附加参战名单。"+e.Message);
        }
    }
}
