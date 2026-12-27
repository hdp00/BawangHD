namespace BawangHD;

/// <summary>0A:B765 and BB3B signal the player's turn to respond via 6F8B.</summary>
public sealed record ForeignMission(byte Lord,byte Officer,bool Offer,bool Rice=false,int Gift=0)
{
    public static CityReport? Decode(byte[] m,byte[] ram,int player)
    {
        if(m.Length<0x430 || ram.Length!=8192 || !CityReport.ValidDate(ram) || (uint)player>=7 ||
            m[0x400]!=9 || m[0x402]!=0 || m[0x40c]!=0 || m[0x300]!=255 || m[0x304]!=255) return null;
        byte active=ram[0xf03],lord=m[0x40],recipient=m[0x41],signal=ram[0xf8b];
        bool offer=signal==0xf8;
        if(!offer && signal!=0xfa) return null;
        byte faction=offer?m[0x38]:m[0x42];
        byte officer=offer?m[0x42]:m[0x43];
        if(active>=7 || active==faction || Opening.RulerIndex(faction)!=player ||
            ram[0xf0a+active*8]!=3 || ram[0xf44]==3 || ram[0xf44]!=ram[0xf0a+8*faction] ||
            lord>=237 || recipient>=237 || officer>=237 || officer==lord || officer==recipient ||
            ram[0xf07+8*active]!=lord || Opening.RulerId(ram,player)!=recipient ||
            m[0x42c]!=recipient || m[0x42d]!=lord || m[0x401]!=(offer?16:14)) return null;

        bool Stationed(int city,byte owner,byte id)=>city<30 && ram[32*city]==owner &&
            ram.AsSpan(32*city+17,10).Contains(id);
        if(!offer)
        {
            // BA8D-BAE0 has already moved the officer. His old city may now be neutral.
            int old=m[0x3f];
            if(old>=30 || (ram[32*old]!=faction && ram[32*old]!=7) ||
                ram.AsSpan(32*old+17,10).Contains(officer) || !Stationed(m[0x38],active,officer)) return null;
            return new CityReport(old,0,null,signal) { Mission=new(lord,officer,false) };
        }
        int home=Enumerable.Range(0,30).FirstOrDefault(city=>Stationed(city,faction,recipient),-1);
        // B7CE uses 003A/003B for the actual transfer, not the text buffer at 042F.
        int amount=m[0x3a]+256*m[0x3b];
        if(home<0 || m[0x42e]!=officer || m[0x39]>1 ||
            !Enumerable.Range(0,30).Any(city=>Stationed(city,active,officer))) return null;
        return new CityReport(home,0,null,signal) { Mission=new(lord,officer,true,m[0x39]==1,amount) };
    }

    // 1A:CC95-CD6F. Never let a generic "continue" supply the default diplomatic reply.
    internal void Respond(NesSession s,Opening flow,bool? accept)
    {
        byte[] AwaitPage(int phase)
        {
            for(int i=0;i<12;i++)
            {
                var m=s.Memory();
                if(m[0x400]==9 && m[0x401]==(Offer?16:14) && m[0x402]==phase &&
                    m[0x300]==255 && m[0x304]==255 && s.Memory(0)[0xf8b]==(Offer?0xf8:0xfa)) return m;
                flow.Advance(30);
            }
            throw new InvalidOperationException("未能核对使者回复，已撤回操作。");
        }

        var page=AwaitPage(1);
        if(Offer)
        {
            int choice=accept==true?0:1;
            if(choice==1) flow.Advance(30,Pad.Right);
            page=AwaitPage(1);
            if(page[18]!=choice || page[0x424]!=choice || page[0x425]!=0)
                throw new InvalidOperationException("未能核对盟约选项。");
            flow.Advance(120,Pad.A);
            page=AwaitPage(2);
            if(page[0x40c]!=choice || page[0x42c]!=Lord)
                throw new InvalidOperationException("未能核对盟约答复。");
        }
        else if(page[0x42c]!=Officer || page[0x42d]!=Lord)
            throw new InvalidOperationException("未能核对离队武将。");
        flow.Advance(120,Pad.A);
    }
}
