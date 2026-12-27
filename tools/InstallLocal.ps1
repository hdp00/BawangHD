param([switch]$CheckOnly,[switch]$Refresh)
. "$PSScriptRoot/Env.ps1"
if ($CheckOnly -and $Refresh) { throw 'Choose -CheckOnly or -Refresh' }

# Private offline installation for the owner of this local cartridge.
# The normal export stays separate, without the cartridge or emulator.
$export = Join-Path $Root 'build/windows-1.5'
$target = Join-Path $Root 'build/本机游戏/霸王的大陆 HD'
$installed = $target
if ($Refresh) {
    if (!(Test-Path -LiteralPath (Join-Path $installed '本机资料/local/game.nes') -PathType Leaf)) {
        throw 'Missing private installation. Use InstallLocal.ps1 for the first installation.'
    }
    $id = [guid]::NewGuid().ToString('N')
    $target = Join-Path $Root "build/本机游戏/待验证-$id"
    $previous = Join-Path $Root "build/本机游戏/上版-$id"
}
$runtime = 'data_BawangHD.Game_windows_x86_64'
$files = @{}
foreach ($name in 'BawangHD.exe','BawangHD.pck','游戏说明.txt','素材来源.md') {
    $files[$name] = Join-Path $export $name
}
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $export $runtime) -File -Recurse)) {
    if ($file.Extension -notin '.dll','.exe','.json' -or $file.Name -eq 'fceumm_libretro.dll') {
        throw "Unrecognized runtime file: $($file.Name)"
    }
    $files[[IO.Path]::GetRelativePath($export,$file.FullName)] = $file.FullName
}
if (!$files.ContainsKey("$runtime\BawangHD.Game.dll")) { throw 'Exported game assembly missing' }
$private = @('local/game.nes','.tools/fceumm/fceumm_libretro.dll','.tools/fceumm/LICENSE')
foreach ($name in $private) {
    $files[("本机资料/$name").Replace('/','\')] = Join-Path $Root $name
}
foreach ($source in $files.Values) {
    if (!(Test-Path -LiteralPath $source -PathType Leaf) -or !(Get-Item -LiteralPath $source).Length) {
        throw "Missing or empty file: $source"
    }
}

if (!$CheckOnly) {
    if (Test-Path -LiteralPath $target) { throw 'Installation already exists. Use -CheckOnly to verify it.' }
    [IO.Directory]::CreateDirectory($target) | Out-Null
    foreach ($name in $files.Keys) {
        $destination = Join-Path $target $name
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
        [IO.File]::Copy($files[$name],$destination,$false)
    }
}
foreach ($file in (Get-ChildItem -LiteralPath $target -Recurse -Force -File)) {
    if (!$files.ContainsKey([IO.Path]::GetRelativePath($target,$file.FullName))) {
        throw "Unexpected installation file: $($file.Name)"
    }
}
foreach ($name in $files.Keys) {
    $path = Join-Path $target $name
    if ((Get-FileHash -LiteralPath $path).Hash -cne (Get-FileHash -LiteralPath $files[$name]).Hash) {
        throw "Installed file differs: $name"
    }
}
# The old ../../ lookup would land in build, which has no project data.
$log = Join-Path $Root ('.tools/local-startup-' + [guid]::NewGuid().ToString('N') + '.log')
$game = Start-Process -FilePath (Join-Path $target 'BawangHD.exe') -WorkingDirectory $target -WindowStyle Hidden -PassThru `
    -ArgumentList @('--headless','--log-file',('"' + $log + '"'),'--quit-after','180','--','--startup-test')
if (!$game.WaitForExit(90000) -or $game.ExitCode -ne 0 -or
    !(Select-String -LiteralPath $log -SimpleMatch 'BWH_STARTUP_OK') -or
    (Select-String -LiteralPath $log -SimpleMatch 'ERROR:')) { throw "Local startup failed: $log" }
Get-Content -LiteralPath $log -Tail 3
if ($Refresh) {
    # Keep every file from the previous installation. All targets are sibling
    # directories under build/本机游戏, and the new copy has passed startup.
    $parent = [IO.Path]::GetFullPath((Join-Path $Root 'build/本机游戏'))
    foreach ($folder in $installed,$previous,$target) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($folder)) -cne $parent) {
            throw 'Unexpected installation path'
        }
    }
    foreach ($folder in $parent,$installed,$target) {
        if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Cannot replace linked installation folders'
        }
    }
    [IO.Directory]::Move($installed,$previous)
    try { [IO.Directory]::Move($target,$installed) }
    catch {
        [IO.Directory]::Move($previous,$installed)
        throw
    }
    $target = $installed
    Write-Output "BWH_PREVIOUS_INSTALL $previous"
}
Write-Output "BWH_LOCAL_INSTALL_OK $($files.Count) files, $target"
