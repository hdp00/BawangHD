using BawangHD;
using System.Collections.Generic;

public partial class Main
{
    sealed record CheckpointEntry(byte[] Bytes,bool BeforeTacticLock,bool MarchStart,
        CampaignBattle? Record,DispatchLine[] Dispatches);

    sealed class HistoryManager
    {
        const int Capacity=24;
        readonly List<CheckpointEntry> entries=new(Capacity);
        public int Count=>entries.Count;
        public bool CanUnlockTactic=>Count>0 && entries[^1].BeforeTacticLock;
        public int MarchStart=>entries.FindLastIndex(h=>h.MarchStart);
        public byte[] Latest=>entries[^1].Bytes;
        public void Clear()=>entries.Clear();

        public void Add(CheckpointEntry entry)
        {
            if(Count==Capacity) entries.RemoveAt(0);
            entries.Add(entry);
        }

        public void DropLatest(byte[]? expected=null)
        {
            if(Count>0 && (expected==null || ReferenceEquals(Latest,expected))) entries.RemoveAt(Count-1);
        }

        public (ResumedGame,CampaignBattle?,DispatchLine[]) Restore(NesSession session,byte[] rom,int index)
        {
            var entry=entries[index];
            // Keep every entry available if replay or validation fails.
            var loaded=GameSave.Load(session,rom,entry.Bytes);
            entries.RemoveRange(index,Count-index);
            return (loaded,entry.Record,entry.Dispatches);
        }
    }
}
