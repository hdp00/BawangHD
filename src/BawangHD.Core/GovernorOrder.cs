namespace BawangHD;

/// <summary>1B:AEC4 and B708. Choosing a name immediately swaps the governor, without a fee.</summary>
public sealed class GovernorOrder : CityOrder
{
    public int Row { get; }
    public Officer Previous { get; }
    public Officer Candidate { get; }

    public static bool Available(byte[] ram,City city)=>city.Owner>=0 && ram[0xf08+8*ram[city.Id*32]]!=city.Id;

    public GovernorOrder(NesSession s,byte[] rom,int row):base(s,rom)
    {
        try
        {
            Row=row;
            var ram=s.Memory(0);
            if(!Available(ram,before)) throw new InvalidOperationException("君主所在城由君主管理。");
            var people=DomesticOrder.Officers(ram,before.Id);
            if((uint)row>=people.Length) throw new InvalidOperationException("请选择本城武将。");
            Previous=people[0];
            Candidate=people[row];
            flow.Advance(30,Pad.Right);
            Enter(120,0xaf05,"军备");
            flow.Advance(30,Pad.Down);
            flow.Advance(30,Pad.Right);
            Require(s.Memory()[18]==3,"太守任命");
            Enter(150,0xd758,"选择太守");
            for(int i=0;i<row;i++) flow.Advance(30,Pad.Down);
            var m=s.Memory();
            Require((m[0x400],m[0x401],m[0x402],m[18])==(3,20,before.Id,row) &&
                ram.AsSpan(0,0xf06).SequenceEqual(s.Memory(0).AsSpan(0,0xf06)),"待任命武将");
        }
        catch { Dispose(); throw; }
    }

    public void Confirm()
    {
        CheckPending();
        try
        {
            var expected=session.Memory(0);
            int first=before.Id*32+17;
            expected[first]=Candidate.Id;
            expected[first+Row]=Previous.Id;
            flow.Advance(150,Pad.A);
            var m=session.Memory();
            Require((m[0x400],m[0x401],m[0x481],m[0x42c])==(3,22,Candidate.Id,Candidate.Id) &&
                expected.AsSpan(0,0xf06).SequenceEqual(session.Memory(0).AsSpan(0,0xf06)),"太守与驻将顺序");
            flow.Advance(120,Pad.A);
            Require(session.Memory(0)[0xf05]==orders,"任命后余令");
            Finish();
        }
        finally { Dispose(); }
    }
}
