using BawangHD;
using System.Security.Cryptography;

internal static class BattleReplay
{
    public static void Approach(BattleController battle,bool clash)
    {
        battle.StartDeployment();
        battle.Place();
        battle.Place();
        battle.Select();
        battle.StartMove();
        battle.Nudge(Pad.Right);
        if (clash) battle.Nudge(Pad.Right);
        battle.Nudge(Pad.Up);
        if (!clash) return;
        battle.FinishMove();
        battle.Select();
        battle.PrepareEndDay();
        battle.ConfirmEndDay();
        battle.PointAt(13,17);
        battle.Select();
        battle.StartMove();
        battle.Nudge(Pad.Up);
        battle.Nudge(Pad.Up);
        battle.FinishMove();
        battle.Select();
    }

    public static void Run(NesSession session,string rom,string slot,bool write,bool clash=false)
    {
        var battle=new BattleController(session);
        if (write)
        {
            var flow=new Opening(session);
            flow.NewGame();
            flow.Select(1);
            flow.Confirm();
            flow.Browse(11);
            using var march=new ExpeditionOrder(session,File.ReadAllBytes(rom),4,[1,2],1,10,100);
            march.Confirm();
            Approach(battle,clash);
            if (clash)
            {
                SaveSlot.Write(session,Path.Combine(Path.GetDirectoryName(slot)!,"approach-check.bwh"));
                battle.Aim();
                battle.PointAt(13,13);
                battle.Engage();
                battle.EnterFormation();
                battle.ConfirmFormation();
            }
            SaveSlot.Write(session,slot);
        }
        else if (SaveSlot.Read(session,slot))
            throw new InvalidDataException("Unexpected fallback to a backup checkpoint.");

        var check=battle.Current;
        if (session.Context!=new PlayContext(PlayScene.Battle,1,11))
            throw new InvalidDataException("Unknown battle checkpoint.");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Record()
        {
            hash.AppendData(session.Memory());
            hash.AppendData(session.Memory(0));
            hash.AppendData(session.Video);
        }
        if (clash)
        {
            if (session.Frame!=8195 || check is not { Phase:BattlePhase.Orders,ActiveSlot:11,EnemySlot:1,Formation:0 })
                throw new InvalidDataException("Unknown clash checkpoint.");
            var flow=new Opening(session);
            for(int i=0;i<9;i++)
            {
                flow.Advance(1200,Pad.A);
                Record();
            }
            var m=session.Memory();
            if ((m[0],m[1],m[0x540],m[0x541])!=(0x61,0xd1,5,2))
                throw new InvalidDataException("Unexpected outcome in duel replay.");
            Console.WriteLine("CLASH "+Convert.ToHexString(hash.GetHashAndReset()));
            return;
        }
        if ((check.Phase,check.CursorX,check.CursorY,check.Mobility,check.ActiveSlot)!=(BattlePhase.Movement,12,17,7,11))
            throw new InvalidDataException("Unexpected field position.");
        battle.UndoStep();
        Record();
        battle.Nudge(Pad.Up);
        Record();
        battle.Nudge(Pad.Up);
        Record();
        var end=battle.FinishMove();
        if ((end.Phase,end.CursorX,end.CursorY,end.Mobility)!=(BattlePhase.SelectUnit,12,16,1))
            throw new InvalidDataException("Battle position changed during replay.");
        Record();
        Console.WriteLine("BATTLE "+Convert.ToHexString(hash.GetHashAndReset()));
    }
}
