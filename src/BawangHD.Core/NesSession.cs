using System.Runtime.InteropServices;

namespace BawangHD;

// Values are the libretro joypad bit positions. Unused buttons are omitted.
[Flags]
public enum Pad : ushort
{
    None = 0, B = 1, Select = 4, Start = 8, Up = 16, Down = 32, Left = 64, Right = 128, A = 256
}

/// <summary>One libretro instance, used on its creating thread only. No emulated memory writes.</summary>
public sealed unsafe class NesSession : IDisposable
{
    public const string CoreHash = "EC3B74BD6842F2DDC186336A4954C9F4605983478A6E843CDA41AF7DD32306BF";
    static NesSession? active;
    readonly int owner = Environment.CurrentManagedThreadId;
    nint library, path;
    bool initialized, loaded;
    int format;
    Pad pad;
    readonly byte[] pixels = new byte[512 * 480 * 4];
    readonly bool captureMedia;
    bool captureVideo;
    readonly byte[] cartridge;
    internal ReadOnlySpan<byte> Rom=>cartridge;
    internal byte[] CartridgeData=>cartridge;
    internal bool AllowsDistantDispatch { get; }
    readonly short[] samples;
    int sampleCount;
    delegate* unmanaged<void> run;
    delegate* unmanaged<uint,nuint> memorySize;
    delegate* unmanaged<uint,void*> memoryData;
    delegate* unmanaged<nuint> stateSize;
    delegate* unmanaged<byte*,nuint,byte> serialize,unserialize;
    public long Frame { get; private set; }
    public PlayContext Context { get; internal set; } = PlayContext.Raw;
    // Interactive hosts can take over the last order's input stream. Tools drain it synchronously.
    public Action<RecordOrder>? OnHandoff { get; set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public double Fps { get; private set; }
    public double SampleRate { get; private set; }
    public int PixelFormat => format;
    public ReadOnlySpan<byte> Video => pixels.AsSpan(0, Width * Height * (format == 1 ? 4 : 2));
    public ReadOnlySpan<short> Audio => samples.AsSpan(0, sampleCount);

    [StructLayout(LayoutKind.Sequential)]
    struct GameInfo { public nint Path, Data; public nuint Size; public nint Meta; }
    [StructLayout(LayoutKind.Sequential)]
    struct AvInfo { public uint W, H, MaxW, MaxH; public float Aspect; public double Fps, Rate; }

    void* Symbol(string name) => (void*)NativeLibrary.GetExport(library, "retro_" + name);
    void Register(string name, void* callback) => ((delegate* unmanaged<void*, void>)Symbol("set_" + name))(callback);

    public NesSession(string dll, string rom):this(dll,rom,true) { }

    // HD presentation uses its own graphics and music. Only capture tools need
    // a second copy of the cartridge's pixels and sound. Keep retro_run unchanged.
    public NesSession(string dll, string rom,bool captureMedia,bool allowDistantDispatch=false)
    {
        this.captureMedia=captureMedia;
        AllowsDistantDispatch=allowDistantDispatch;
        samples=captureMedia?new short[8192]:[];
        cartridge=File.ReadAllBytes(rom);
        Cartridge.Verify(cartridge);
        if (Cartridge.Hash(File.ReadAllBytes(dll)) != CoreHash) throw new InvalidDataException("模拟核心版本不匹配。");
        if (Interlocked.CompareExchange(ref active, this, null) != null)
            throw new InvalidOperationException("模拟会话已打开。");
        try
        {
            library = NativeLibrary.Load(Path.GetFullPath(dll));
            memorySize=(delegate* unmanaged<uint,nuint>)Symbol("get_memory_size");
            memoryData=(delegate* unmanaged<uint,void*>)Symbol("get_memory_data");
            stateSize=(delegate* unmanaged<nuint>)Symbol("serialize_size");
            serialize=(delegate* unmanaged<byte*,nuint,byte>)Symbol("serialize");
            unserialize=(delegate* unmanaged<byte*,nuint,byte>)Symbol("unserialize");
            if (((delegate* unmanaged<uint>)Symbol("api_version"))() != 1) throw new NotSupportedException();
            Register("environment", (delegate* unmanaged<uint, void*, byte>)&OnEnvironment);
            Register("video_refresh", (delegate* unmanaged<void*, uint, uint, nuint, void>)&OnVideo);
            Register("input_poll", (delegate* unmanaged<void>)&OnPoll);
            Register("input_state", (delegate* unmanaged<uint,uint,uint,uint,short>)&OnInput);
            Register("audio_sample", (delegate* unmanaged<short, short, void>)&OnSample);
            Register("audio_sample_batch", (delegate* unmanaged<short*, nuint, nuint>)&OnBatch);
            run = (delegate* unmanaged<void>)Symbol("run");
            ((delegate* unmanaged<void>)Symbol("init"))();
            initialized = true;
            LoadCartridge(rom);
            AvInfo av;
            ((delegate* unmanaged<AvInfo*, void>)Symbol("get_system_av_info"))(&av);
            Fps = av.Fps;
            SampleRate = av.Rate;
        }
        catch { Dispose(); throw; }
    }

    void LoadCartridge(string rom)
    {
        DirectoryInfo? temporary=null;
        try
        {
            if(AllowsDistantDispatch)
            {
                // FCEUmm requires a full path and loads the image synchronously.
                temporary=Directory.CreateTempSubdirectory("BawangHD-");
                rom=Path.Combine(temporary.FullName,"game.nes");
                File.WriteAllBytes(rom,Cartridge.WithDistantDispatch(cartridge));
            }
            path=Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(rom));
            GameInfo info=new() { Path=path };
            loaded=((delegate* unmanaged<GameInfo*,byte>)Symbol("load_game"))(&info)!=0;
            if(!loaded) throw new InvalidDataException("FCEUmm 无法加载 ROM。");
        }
        finally
        {
            if(temporary!=null)
            {
                File.Delete(rom);
                temporary.Delete();
            }
        }
    }

    [UnmanagedCallersOnly]
    static byte OnEnvironment(uint cmd, void* data)
    {
        if (data == null) return 0;
        if (cmd == 3) { *(byte*)data = 1; return 1; } // GET_CAN_DUPE
        if (cmd == 10 && *(uint*)data <= 2) { active!.format = *(int*)data; return 1; }
        return 0; // No system directories, VFS, dynamic options or frontend extensions.
    }

    [UnmanagedCallersOnly]
    static void OnPoll() { }

    [UnmanagedCallersOnly]
    static short OnInput(uint port, uint device, uint index, uint id) =>
        (short)(port == 0 && device == 1 && index == 0 && id < 16 ? ((int)active!.pad >> (int)id) & 1 : 0);

    [UnmanagedCallersOnly]
    static void OnVideo(void* data, uint width, uint height, nuint pitch)
    {
        if (data == null || width > 512 || height > 480) return;
        var s = active!;
        if(!s.captureVideo) return;
        s.Width = (int)width;
        s.Height = (int)height;
        int row = s.Width * (s.format == 1 ? 4 : 2);
        for (int y = 0; y < s.Height; y++)
            new ReadOnlySpan<byte>((byte*)data + (nuint)y * pitch, row).CopyTo(s.pixels.AsSpan(y * row));
    }

    [UnmanagedCallersOnly]
    static void OnSample(short l, short r)
    {
        var s = active!;
        if (s.sampleCount + 2 > s.samples.Length) return;
        s.samples[s.sampleCount++] = l;
        s.samples[s.sampleCount++] = r;
    }

    [UnmanagedCallersOnly]
    static nuint OnBatch(short* data, nuint frames)
    {
        var s = active!;
        if(s.samples.Length==0) return frames;
        int count = (int)Math.Min(frames, (nuint)((s.samples.Length - s.sampleCount) / 2)) * 2;
        new ReadOnlySpan<short>(data, count).CopyTo(s.samples.AsSpan(s.sampleCount));
        s.sampleCount += count;
        return (nuint)(count / 2);
    }

    void Check()
    {
        ObjectDisposedException.ThrowIf(!loaded, this);
        if (owner != Environment.CurrentManagedThreadId) throw new InvalidOperationException("必须在创建线程内调用。");
    }

    internal FieldTrack? Tracking { get; set; }

    public void Step(Pad input = Pad.None)=>Step(input,false);

    internal void Step(Pad input,bool fingerprint)
    {
        Check();
        pad = input;
        captureVideo=captureMedia || fingerprint;
        if(!captureVideo) Width=Height=0;
        sampleCount = 0;
        run();
        Frame++;
        Tracking?.Read(Region(2));
    }

    ReadOnlySpan<byte> Region(uint region)
    {
        var length = memorySize(region);
        var pointer = memoryData(region);
        return pointer == null ? [] : new ReadOnlySpan<byte>(pointer, checked((int)length));
    }

    public byte[] Memory(uint region = 2)
    {
        Check();
        return Region(region).ToArray();
    }

    // Brief notices can begin and end between two interactive prompts. Keep
    // these read-only spans inside the callback, before the next Step.
    internal delegate void Observer(ReadOnlySpan<byte> work,ReadOnlySpan<byte> ram);
    internal void Inspect(Observer observe)
    {
        Check();
        observe(Region(2),Region(0));
    }

    public byte[] Capture()
    {
        Check();
        var length = stateSize();
        if (length is 0 or > 4194304) throw new InvalidDataException("核心状态长度异常。");
        byte[] state = new byte[(int)length];
        fixed (byte* p = state)
            if (serialize(p, length) == 0)
                throw new InvalidDataException("模拟核心无法存档。");
        return state;
    }

    internal void Restore(ReadOnlySpan<byte> state, long frame)
    {
        Check();
        if (state.Length != (int)stateSize())
            throw new InvalidDataException("状态长度不匹配。");
        fixed (byte* p = state)
            if (unserialize(p, (nuint)state.Length) == 0)
                throw new InvalidDataException("模拟核心拒绝状态。");
        Frame = frame;
        Width = Height = sampleCount = 0;
        pad = Pad.None;
    }

    public void Dispose()
    {
        if (active != this) return;
        if (owner != Environment.CurrentManagedThreadId) throw new InvalidOperationException();
        if (loaded) ((delegate* unmanaged<void>)Symbol("unload_game"))();
        loaded = false;
        if (initialized) ((delegate* unmanaged<void>)Symbol("deinit"))();
        if (library != 0) NativeLibrary.Free(library);
        Marshal.FreeCoTaskMem(path);
        Interlocked.Exchange(ref active, null);
    }
}
