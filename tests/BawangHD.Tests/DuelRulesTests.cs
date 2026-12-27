namespace BawangHD.Tests;

public class DuelRulesTests
{
    [Fact]
    public void FallenOfficerRequiresBothMessageQueues()
    {
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x540],m[0x541])=(3,3,4,1);
        (m[0x300],m[0x304])=(255,7);
        Assert.True(Skirmish.DrawingDefeat(m));
        (m[0x300],m[0x304])=(1,255);
        Assert.True(Skirmish.DrawingDefeat(m));
        m[0x300]=255;
        Assert.False(Skirmish.DrawingDefeat(m));
        (m[0x541],m[0x304])=(5,7);
        Assert.False(Skirmish.DrawingDefeat(m));
    }

    [Fact]
    public void LeavingDuelCanLeadToMoreMeleeBeforeTheNextDecision()
    {
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x4a8])=(3,3,15);
        bool Resuming(byte stage,byte step)
        {
            (m[0x540],m[0x541])=(stage,step);
            return Duel.ResumingMelee(m);
        }
        Assert.True(Resuming(5,2));
        Assert.True(Resuming(0,1));
        Assert.True(Resuming(2,7));
        Assert.True(Resuming(1,2));
        Assert.False(Resuming(3,2));
        Assert.False(Resuming(10,5));
        Assert.False(Resuming(5,1));
        m[0x4a8]=9;
        Assert.False(Resuming(5,2));
        m[0x500]=8;
        Assert.False(Resuming(2,7));
    }

    [Fact]
    public void SecondDuelDiscardsStaleRegistersOnlyAfterTheSceneChanges()
    {
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x540],m[0x541])=(3,3,5,1);
        (m[0x4a8],m[0x4a9])=(14,1);
        Assert.True(Duel.WaitingForDialogue(m));
        m[0x541]=2;
        Assert.False(Duel.WaitingForDialogue(m));
        m[0x4a8]=0;
        Assert.True(Duel.WaitingForDialogue(m));
        m[0x4a8]=9;
        Assert.True(Duel.WaitingForDialogue(m));
        m[0x4a8]=1;
        Assert.False(Duel.WaitingForDialogue(m));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void DialogueWaitsForBothQueuesAndStopsAtThePrompt(byte step)
    {
        var m=new byte[2048];
        (m[0x500],m[0x501],m[0x540],m[0x541])=(3,3,5,2);
        (m[0x4a8],m[0x4a9],m[0x4bd])=(9,step,0x2d);
        (m[0],m[1],m[0x300],m[0x304])=(0x38,0x9c,255,3);
        Assert.True(Duel.WaitingForDialogue(m));
        m[0x304]=255;
        Assert.True(Duel.WaitingForDialogue(m));
        (m[0],m[1])=(0x61,0xd1);
        Assert.False(Duel.WaitingForDialogue(m));
        m[0x300]=1;
        Assert.True(Duel.WaitingForDialogue(m));
        m[0x4a8]=1;
        Assert.False(Duel.WaitingForDialogue(m));
        m[0x4a8]=9;
        m[0x540]=4;
        Assert.False(Duel.WaitingForDialogue(m));
    }

    [Fact]
    public void GrowthWaitsForBothTextQueuesAndKeepsTheOfficer()
    {
        var m=new byte[2048];
        m[0x500]=11;
        m[0x501]=3;
        m[0x42c]=71;
        m[0x300]=255;
        m[0x304]=8;
        int steps=0;
        OfficerGrowth.WaitForPrompt(m,()=>{
            m[0x304]=255;
            m[0x300]=++steps==2 ? (byte)255 : (byte)0;
            return m;
        });
        Assert.Equal(2,steps);
        OfficerGrowth.WaitForPrompt(m,()=>throw new InvalidOperationException());
        m[0x300]=0;
        Assert.Throws<InvalidDataException>(()=>OfficerGrowth.WaitForPrompt(m,()=>m));
        Assert.Throws<InvalidDataException>(()=>OfficerGrowth.WaitForPrompt(m,()=>{
            m[0x42c]=129;
            m[0x300]=255;
            return m;
        }));
    }

    [Theory]
    [InlineData(2,161,false)]
    [InlineData(3,161,true)]
    [InlineData(4,161,false)]
    [InlineData(4,24,true)]
    [InlineData(5,197,true)]
    [InlineData(6,109,true)]
    [InlineData(7,109,false)]
    public void ExtraGrowthNoticeUsesCartridgeSuffix(int grade,byte id,bool extra)
    {
        var rom=File.ReadAllBytes(Fixture.Rom);
        Assert.Equal(extra,OfficerGrowth.ExtraNotice(rom,grade,id));
        var m=new byte[2048];
        var ram=new byte[8192];
        m[0x300]=m[0x304]=ram[0xfa1+10]=255;
        m[0x500]=11;
        m[0x501]=3;
        m[0x470]=2;
        m[0x561]=m[0x516]=m[0x42c]=m[0x66e]=id;
        m[0x52d]=(byte)((grade-1)<<4);
        m[0x52f]=80;
        m[0x42f]=2;
        ram[0x3cb+12*id]=(byte)(grade<<4);
        ram[0x3c1+12*id]=82;
        var expected=new OfficerGrowth(id,80,82);
        if(extra) Assert.Equal(expected,OfficerGrowth.ReadPrompt(m,ram,rom));
        else Assert.Throws<InvalidDataException>(()=>OfficerGrowth.ReadPrompt(m,ram,rom));
        m[0x42d]=255;
        Assert.Equal(expected,OfficerGrowth.ReadPrompt(m,ram,rom));
    }

    static (byte[] m,byte[] ram) Build(bool responding,int phase,int step)
    {
        var m=new byte[2048];
        var ram=new byte[8192];
        int player=responding?1:0;
        m[0]=0x61;
        m[1]=0xd1;
        m[0x4a8]=(byte)phase;
        m[0x4a9]=(byte)step;
        m[0x562+1-player]=3;
        m[0x4ac]=128;
        m[0x560+player]=m[0x4ad]=131;
        m[0x560+1-player]=m[0x4ae]=67;
        m[0x4b1]=68;
        m[0x4b2]=78;
        return (m,ram);
    }

    [Theory]
    [InlineData(false,0)]
    [InlineData(true,1)]
    public void DuelEquipmentAndSelfHitUseTheActualRider(bool responding,int actor)
    {
        var (m,ram)=Build(responding,3,1);
        m[0x4aa]=(byte)actor;
        m[0x4bf]=6;
        m[0x42c]=m[0x4ad+actor]; // B95C leaves the old ID on a lethal self-hit.
        ram[0x3ca+12*131]=0xaf;
        ram[0x3ca+12*67]=0xd7;
        ram[0x3c0+12*131]=m[0x4b1];
        ram[0x3c0+12*67]=m[0x4b2];
        ram[0x3c0+12*m[0x4ad+actor]]=12;
        m[0x4b1+actor]=0;
        var d=Duel.Read(m,ram,responding);
        Assert.Equal(new DuelRider(131,new(15),new(29)),d.FriendlyRider);
        Assert.Equal(new DuelRider(67,new(23),new(30)),d.EnemyRider);
        Assert.Equal(DuelAttack.Desperate,d.Attack);
        Assert.True(d.SelfHit);
        Assert.Equal(12,d.Damage);
        Assert.Equal(12,actor==0?d.FriendlyBefore:d.EnemyBefore);
        Assert.Equal(actor==0,d.FriendlyHit);
        Assert.Equal(actor==1,d.EnemyActing);
    }

    [Theory]
    [InlineData(false,0)]
    [InlineData(false,1)]
    [InlineData(true,0)]
    [InlineData(true,1)]
    public void PursuitReadsOfficerHealth(bool responding,int pursuer)
    {
        var (m,ram)=Build(responding,4,7);
        m[0x4aa]=(byte)pursuer;
        m[0x42f]=10;
        ram[0x3c0+12*131]=58;
        ram[0x3c0+12*67]=68;
        var d=Duel.Read(m,ram,responding);
        Assert.True(d.Leaving);
        Assert.Equal(DuelNotice.PursuitHit,d.Notice);
        Assert.Equal(DuelAttack.Pursuit,d.Attack);
        Assert.Equal((68,78),(d.FriendlyBefore,d.EnemyBefore));
        Assert.False(d.SelfHit);
        Assert.Equal(10,d.Damage);
        Assert.Equal(pursuer==1,d.FriendlyHit);
        Assert.Equal(pursuer==1?58:68,d.FriendlyHealth);
        Assert.Equal(pursuer==1?78:68,d.EnemyHealth);
    }

    [Theory]
    [InlineData(0,DuelNotice.Refused,false)]
    [InlineData(1,DuelNotice.Refused,false)]
    [InlineData(2,DuelNotice.Withdraw,true)]
    [InlineData(3,DuelNotice.Disengage,true)]
    [InlineData(4,DuelNotice.WonOver,false)]
    public void PersuasionKeepsReply(int result,DuelNotice notice,bool leaving)
    {
        var (m,ram)=Build(true,9,2);
        m[0x4bd]=(byte)(0x2f+result);
        m[0x4be]=(byte)(0x33+result);
        m[0x4bf]=(byte)result;
        var offer=Duel.Read(m,ram,true);
        Assert.Equal(DuelNotice.Persuade,offer.Notice);
        Assert.False(offer.Leaving);
        m[0x4a9]=3;
        m[0x4aa]=1;
        var reply=Duel.Read(m,ram,true);
        Assert.Equal(notice,reply.Notice);
        Assert.Equal(leaving,reply.Leaving);
        Assert.True(reply.EnemyActing);
        Assert.Null(reply.Result);
    }

    [Theory]
    [InlineData(131,6,0)]
    [InlineData(173,7,2)]
    [InlineData(182,5,0)]
    [InlineData(222,31,2)]
    [InlineData(8,14,2)]
    public void PrizeRequiresActualEquipmentAndMessage(byte loser,byte item,int offset)
    {
        var (m,ram)=Build(false,14,3);
        m[0x500]=m[0x501]=3;
        m[0x540]=5;
        m[0x541]=2;
        m[0x4bd]=(byte)offset;
        m[0x514+offset]=loser;
        m[0x515+offset]=2;
        m[0x514+(offset^2)]=m[0x42c]=30;
        m[0x4ad]=m[0x514];
        m[0x4ae]=m[0x516];
        var gear=new Equipment(item);
        const int at=0x3c0+12*30;
        ram[at+10]=gear.Replace(82);
        ram[at+11]=0x1f;
        ram[0xfe1]=1;
        ram[0xf07+8*6]=8;
        Assert.Equal(new DuelPrize(30,loser,gear),DuelPrize.Read(m,ram));
        if(item==14) ram[0xfe1]=0;
        else if(item==7) ram[at+11]=0x20;
        else ram[at+10]=82;
        Assert.Throws<InvalidDataException>(()=>DuelPrize.Read(m,ram));
        m[0x4a9]=1;
        Assert.Null(DuelPrize.Read(m,ram));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void SurrenderLeavesFieldButPersuasionKeepsSlot(bool defending,bool friendlyLost)
    {
        var (m,ram)=Build(false,6,5);
        m[0x4aa]=(byte)(friendlyLost?0:1);
        var surrender=Duel.Read(m,ram,false);
        Assert.Equal(new DuelResult(friendlyLost,DuelExit.Reserve),surrender.Result);
        var unit=new BattleUnit(2,153,300,6,4);
        var chief=new BattleUnit(0,222,400,1,1);
        var rival=new BattleUnit(10,8,500,2,2);
        var defense=new BattleArmy(1,1,0,0,700,[chief,unit]);
        var attack=new BattleArmy(2,2,0,0,500,[rival]);
        var before=new Battlefield(BattlePhase.Duel,attack,defense,1,4,6,4,defending?2:10)
            {Defending=defending,EnemySlot=defending?10:2,Duel=surrender};
        if(friendlyLost!=defending)
        {
            before=before with {ActiveSlot=defending?0:10,EnemySlot=defending?10:0};
            Assert.Equal(friendlyLost,before.AttackingCommanderLost);
            Assert.Equal(!friendlyLost,before.AttackerDefeated);
            m[0x66e]=255;
            ram[0xf47]=8;
            Assert.True(surrender.Result!.Confirm(before,m,ram));
            return;
        }
        var after=before with {Phase=BattlePhase.SelectUnit,Duel=null,Defense=defense with {Troops=400,Units=[chief]}};
        m[0x666]=255;
        Assert.False(surrender.Result!.Confirm(before,m,ram));
        ram[0xf5b]=153;
        Assert.True(surrender.Result.Confirm(before,m,ram));
        Assert.True(BattleController.ArmiesAfterClash(before,after));
        m[0x4a8]=7;
        m[0x4a9]=3;
        m[0x4aa]^=1;
        var persuasion=Duel.Read(m,ram,false);
        Assert.Equal(new DuelResult(friendlyLost,DuelExit.ChangeSides),persuasion.Result);
        before=before with {Duel=persuasion};
        Assert.False(BattleController.ArmiesAfterClash(before,after));
        after=after with {Attack=attack with {Troops=800,Units=[rival,unit]}};
        Assert.True(BattleController.ArmiesAfterClash(before,after));
        Assert.False(BattleController.ArmiesAfterClash(before,after with {Attack=after.Attack with {Troops=801}}));
        m[0x666]=153;
        Assert.False(persuasion.Result!.Confirm(before,m,ram));
        m[0x62a]=128;
        Assert.True(persuasion.Result.Confirm(before,m,ram));
    }

    [Theory]
    [InlineData(0x80,0x2f,DuelNotice.Unmoved,false)]
    [InlineData(3,0x2e,DuelNotice.Provoked,true)]
    [InlineData(0x85,0x2e,DuelNotice.Provoked,true)]
    public void ProvokeChecksCounter(int state,int reply,DuelNotice notice,bool locked)
    {
        var (m,ram)=Build(false,9,3);
        m[0x4b5]=(byte)state;
        m[0x4bd]=0x2d;
        m[0x4be]=(byte)reply;
        var d=Duel.Read(m,ram,false);
        Assert.Equal(notice,d.Notice);
        Assert.Equal(locked,d.Provoked);
        Assert.False(d.Leaving);
    }
}
