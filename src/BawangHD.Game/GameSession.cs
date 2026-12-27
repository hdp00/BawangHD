using System;
using System.IO;
using BawangHD;
using Godot;

sealed class GameSession : IDisposable
{
    public NesSession? Core { get; private set; }
    public Opening? Opening { get; private set; }
    string? dataRoot;
    public string BaseDir=>dataRoot??=ResolveDataRoot();

    static string ResolveDataRoot()
    {
        if(OS.HasFeature("editor")) return Path.GetFullPath("../..",ProjectSettings.GlobalizePath("res://"));
        var binary=Path.GetDirectoryName(OS.GetExecutablePath())!;
        // A private local installation is self-contained. Never mix its files
        // with another installation if one of its runtime assets is missing.
        var installed=Path.Combine(binary,"本机资料");
        return Directory.Exists(installed)?installed:Path.GetFullPath("../..",binary);
    }

    public void Open(Action<RecordOrder>? handoff)
    {
        Dispose();
        Core=new NesSession(Path.Combine(BaseDir,".tools/fceumm/fceumm_libretro.dll"),
            Path.Combine(BaseDir,"local/game.nes"),captureMedia:false,allowDistantDispatch:true) {OnHandoff=handoff};
        Opening=new Opening(Core);
    }

    public void Dispose()
    {
        Core?.Dispose();
        Core=null;
        Opening=null;
    }
}
