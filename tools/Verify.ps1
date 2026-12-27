param(
    [switch]$Package,
    [switch]$RomOnly,
    [switch]$Rules,
    [switch]$Quick,
    [ValidatePattern('^[a-z][a-z_]*$')][string[]]$Branch,
    [switch]$Full,
    [ValidateSet('Search','Melee','Duel','Deployment','Recruitment','Dispatch','Display','Portraits','Backups','Suspend','Stability','Month','Handoff','Aftermath','Day','Round','Civic','Sortie','Alliance','Scheme','Ending','Finale','Mission','Arts','ClashArts','Challenge','Offer','Fire','Routes','Personnel','Spoils','Garrison','March','Village','Promotion','Loss','Guide','Roster','Mouse','Facility','Market','Reward','Armory')][string[]]$InputCheck,
    [switch]$CheckSaves,
    [switch]$Render,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]*Tests$')][string[]]$TestClass
)
. "$PSScriptRoot/Env.ps1"
function Get-VerificationDigest([string[]]$Paths,[string]$Version) {
    $manifest = foreach ($name in ($Paths | Sort-Object)) {
        $hash = [Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes((Join-Path $Root $name)))
        "$name $([Convert]::ToHexString($hash))"
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes((@($Version) + $manifest) -join [char]10)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}
function Get-GameBuildInputs {
    $inputs = @('tools/Verify.ps1','tools/Env.ps1','global.json','NuGet.Config')
    $inputs += Get-ChildItem -LiteralPath src/BawangHD.Core,src/BawangHD.Game -Recurse -File |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj|\.godot)[\\/]' -and
            ($_.Extension -in '.cs','.csproj','.props','.targets','.resx','.editorconfig' -or
             $_.Name -in 'OfficerNames.txt','project.godot') } |
        ForEach-Object { [IO.Path]::GetRelativePath($Root,$_.FullName) }
    $inputs += Get-ChildItem -Path 'Directory.*','src/Directory.*' -File |
        ForEach-Object { [IO.Path]::GetRelativePath($Root,$_.FullName) }
    $sdk = dotnet --version
    Confirm-ExitCode 'SDK version'
    $sources = Get-VerificationDigest $inputs $sdk
    $outputs = @('BawangHD.Core.dll','BawangHD.Game.dll','GodotSharp.dll','GodotSharpEditor.dll',
        'BawangHD.Game.deps.json','BawangHD.Game.runtimeconfig.json','BawangHD.Game.runtimeconfig.dev.json') |
        ForEach-Object { "src/BawangHD.Game/.godot/mono/temp/bin/Debug/$_" }
    $build = ''
    if (!($outputs | Where-Object { !(Test-Path -LiteralPath $_ -PathType Leaf) })) {
        $build = Get-VerificationDigest $outputs $sources
    }
    @{ Sources=$sources; Build=$build }
}
function Build-DevelopmentGame {
    $file = Join-Path $Root '.tools/game-build.sha256'
    $before = Get-GameBuildInputs
    if ($before.Build -and (Test-VerificationStamp $file $before.Build)) {
        Write-Output 'BWH_GAME_BUILD_REUSED'
        return
    }
    dotnet build src/BawangHD.Game/BawangHD.Game.csproj -m:1 -v:q
    Confirm-ExitCode 'Game build'
    $after = Get-GameBuildInputs
    if (!$after.Build -or $after.Sources -cne $before.Sources) { throw 'Game build inputs changed. Run again.' }
    [IO.File]::WriteAllText($file,$after.Build)
    Write-Output 'BWH_GAME_BUILD_OK'
}
function Get-RuleInputs {
    $common = @('local/game.nes','tools/Verify.ps1','tools/Env.ps1')
    $native = @('tools/rom_probes.py','tests/BawangHD.Tests/RomResults.json')
    if (Test-Path -LiteralPath '.tools/rom-check/py65/devices/mpu6502.py') {
        $native += Get-ChildItem -LiteralPath .tools/rom-check/py65 -Recurse -File -Filter '*.py' |
            ForEach-Object { [IO.Path]::GetRelativePath($Root,$_.FullName) }
    }
    $inputs = @('tools/Verify.ps1','tools/Env.ps1','global.json','NuGet.Config')
    $inputs += Get-ChildItem -LiteralPath src/BawangHD.Core,tests/BawangHD.Tests -File -Recurse |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj|TestResults)[\\/]' } |
        ForEach-Object { [IO.Path]::GetRelativePath($Root,$_.FullName) }
    $inputs += Get-ChildItem -Path 'Directory.*','src/Directory.*','tests/Directory.*' -File |
        ForEach-Object { [IO.Path]::GetRelativePath($Root,$_.FullName) }
    if (!$script:ruleSdk) {
        $script:ruleSdk = dotnet --version
        Confirm-ExitCode 'SDK version'
        $script:rulePython = python -B --version
        Confirm-ExitCode 'Python version'
    }
    # NativeBranchTests reads the numeric samples at runtime. They require fresh tests, not new assemblies.
    $sources = Get-VerificationDigest ($inputs | Where-Object { $_ -notmatch '[\\/]RomResults\.json$' }) $script:ruleSdk
    $outputs = @('BawangHD.Tests.dll','BawangHD.Core.dll','BawangHD.Tests.deps.json','BawangHD.Tests.runtimeconfig.json') |
        ForEach-Object { "tests/BawangHD.Tests/bin/Debug/net10.0/$_" }
    $build = ''
    if (!($outputs | Where-Object { !(Test-Path -LiteralPath $_ -PathType Leaf) })) {
        $build = Get-VerificationDigest $outputs $sources
    }
    @{
        Sources = $sources
        Build = $build
        Tests = Get-VerificationDigest @('local/game.nes','tests/BawangHD.Tests/RomResults.json') $sources
        Rom = Get-VerificationDigest ($common + 'tools/read_rules.py' + $native) $script:rulePython
    }
}
function Invoke-CartridgeAudit {
    python -B tools/read_rules.py --audit --turns --defense --roster --transfer --rewards --facilities --armory --campaign-code
    Confirm-ExitCode 'ROM audit'
    if (Test-Path -LiteralPath '.tools/rom-check/py65/devices/mpu6502.py') {
        python -B tools/rom_probes.py
        Confirm-ExitCode 'ROM subroutines'
    } else { Write-Output 'BWH_NATIVE_SKIPPED py65 absent. Using reviewed RomResults.json in unit tests.' }
}
function Test-VerificationStamp([string]$Path,[string]$Expected) {
    (Test-Path -LiteralPath $Path) -and [IO.File]::ReadAllText($Path) -ceq $Expected
}
if ($PSBoundParameters.Count -eq 0) {
    # Day-to-day checks never invoke Trace, the emulator, Godot or saved games.
    $dailyTimer = [System.Diagnostics.Stopwatch]::StartNew()
    & $PSCommandPath -Quick
    Build-DevelopmentGame
    Write-Output ('BWH_DAILY_OK {0:N2} s' -f $dailyTimer.Elapsed.TotalSeconds)
    return
}
# Explicit allowlist. These tests use tables or detached data, never a NES session.
$detached = @('CalendarTests','EndingTests','ForeignMissionTests','TacticRulesTests','DuelRulesTests','SiegeRulesTests',
        'DisasterRulesTests','PersonnelRulesTests','VillageRulesTests','NativeBranchTests','ArchiveFormatTests')
$selected = $TestClass -and $PSBoundParameters.Count -eq 1 -and
    !($TestClass | Where-Object { $detached -cnotcontains $_ })
if ($Rules -or $Quick -or $Branch -or $selected) {
    if ($PSBoundParameters.Count -ne 1) { throw 'Use -Rules, -Quick or -Branch alone' }
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    $stamp = Join-Path $Root '.tools/rules-passed.sha256'
    $buildStamp = Join-Path $Root '.tools/rules-build.sha256'
    $romStamp = Join-Path $Root '.tools/rom-passed.sha256'
    $fingerprint = Get-RuleInputs
    $reuseBuild = ($Quick -or $Branch -or $selected) -and $fingerprint.Build -and (Test-VerificationStamp $buildStamp $fingerprint.Build)
    if ($selected -and $reuseBuild) {
        $pending = @()
        foreach ($name in ($TestClass | Sort-Object -Unique)) {
            $file = Join-Path $Root ".tools/class-$name.sha256"
            if (Test-VerificationStamp $file "$($fingerprint.Tests) $($fingerprint.Build)") {
                Write-Output "BWH_CLASS_REUSED $name"
            } else { $pending += $name }
        }
        if (!$pending) {
            Write-Output ('BWH_CLASSES_OK no build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
            return
        }
        $TestClass = $pending
    }
    if ($Branch) {
        # Execute only the requested original routines, then compare the HD code with
        # the numeric fixtures. A partial run must never certify a full audit.
        if (!(Test-Path -LiteralPath '.tools/rom-check/py65/devices/mpu6502.py')) {
            throw 'Selected ROM checks require the local py65 installation.'
        }
        $known = (Get-Content -Raw -LiteralPath tests/BawangHD.Tests/RomResults.json | ConvertFrom-Json).PSObject.Properties.Name
        $allNative = Test-VerificationStamp $romStamp $fingerprint.Rom
        $nativePending = @()
        $pending = @()
        foreach ($name in ($Branch | Sort-Object -Unique)) {
            if ($known -cnotcontains $name) { throw "Unknown ROM branch: $name" }
            $file = Join-Path $Root ".tools/branch-$name.sha256"
            $nativeFile = Join-Path $Root ".tools/native-$name.sha256"
            if (!$allNative -and !(Test-VerificationStamp $nativeFile $fingerprint.Rom)) {
                $nativePending += $name
            } else { Write-Output "BWH_NATIVE_REUSED $name" }
            if ($reuseBuild -and (Test-VerificationStamp $file "$($fingerprint.Tests) $($fingerprint.Build)")) {
                Write-Output "BWH_HD_REUSED $name"
            } else { $pending += $name }
        }
        if ($nativePending) {
            python -B tools/rom_probes.py --only @nativePending
            Confirm-ExitCode 'Selected ROM branches'
            $checked = Get-RuleInputs
            if ($checked.Rom -cne $fingerprint.Rom -or $checked.Tests -cne $fingerprint.Tests -or
                $checked.Build -cne $fingerprint.Build) { throw 'Inputs changed during branch audit. Run again.' }
            foreach ($name in $nativePending) {
                [IO.File]::WriteAllText((Join-Path $Root ".tools/native-$name.sha256"),$checked.Rom)
            }
        }
        if (!$pending) {
            Write-Output ('BWH_BRANCH_OK no build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
            return
        }
        $Branch = @($pending)
        $TestClass = @('NativeBranchTests')
    }
}
if ($Rules -or $Quick) {
    $reuseTests = $Quick -and (Test-VerificationStamp $stamp $fingerprint.Tests)
    $reuseRom = $Quick -and (Test-VerificationStamp $romStamp $fingerprint.Rom)
    if ($reuseTests -and $reuseRom) {
        Write-Output ('BWH_RULES_REUSED unchanged core, tests and ROM: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
        return
    }
    $Rules = $true
    [IO.Directory]::CreateDirectory((Split-Path -Parent $stamp)) | Out-Null
    if (!$reuseRom) {
        [IO.File]::WriteAllText($romStamp,'')
        Invoke-CartridgeAudit
        $checked = Get-RuleInputs
        if ($checked.Rom -cne $fingerprint.Rom -or $checked.Tests -cne $fingerprint.Tests) {
            throw 'Inputs changed during ROM audit. Run again.'
        }
        [IO.File]::WriteAllText($romStamp,$fingerprint.Rom)
    } else { Write-Output 'BWH_ROM_REUSED' }
    if ($reuseTests) {
        Write-Output ('BWH_RULES_OK ROM audited, tests reused without build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
        return
    }
    [IO.File]::WriteAllText($stamp,'')
    $TestClass = $detached
}
if ($Render -and !$InputCheck) { throw '-Render requires -InputCheck' }
if ($InputCheck -and ($Package -or $RomOnly -or $Full -or $TestClass)) {
    throw 'Use -InputCheck alone or with -Render or -CheckSaves'
}
if ($CheckSaves -and (!$InputCheck -or ($InputCheck | Where-Object { $_ -notin @('Civic','Sortie','Alliance','Scheme','Month','Handoff','Aftermath','Day','Round') }))) {
    throw '-CheckSaves requires -InputCheck Civic, Sortie, Alliance, Scheme, Month, Handoff, Aftermath, Day or Round'
}
if ($InputCheck) {
    # Keep UI-only iterations independent of Trace, xUnit, packaging and long campaign saves.
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    Build-DevelopmentGame
    foreach ($scene in ($InputCheck | Select-Object -Unique)) {
        $name = $scene.ToLowerInvariant() + '-input-test'
        $marker = 'BWH_' + $scene.ToUpperInvariant() + '_INPUT_OK'
        $log = "$Root/.tools/$name.log"
        $options = @("--$name")
        if ($CheckSaves) { $options += '--check-saves' }
        if ($Render) {
            # Use the debug assembly directly. No package, no shipping templates, no campaign replay.
            $renderLog = Join-Path $Root ".tools/$name-render.log"
            $arguments = @('--language','en','--path','src/BawangHD.Game','--resolution','1280x720',
                '--log-file',('"' + $renderLog + '"'),'--quit-after','650','--') + $options
            $process = Start-Process -FilePath $Editor.Replace('_console.exe','.exe') -WorkingDirectory $Root `
                -WindowStyle Hidden -PassThru -ArgumentList $arguments
            if (!$process.WaitForExit(90000)) { throw "$name timed out. See $renderLog" }
            $log = $renderLog
            Get-Content -LiteralPath $log -Tail 6
            if ($process.ExitCode -ne 0) { throw "$name failed. See $log" }
        } else {
            # Godot emits exit leak diagnostics after the log file has closed.
            & $Editor --headless --language en --path src/BawangHD.Game --log-file $log --fixed-fps 60 --quit-after 650 -- @options 2>&1 |
                Tee-Object -Variable consoleOutput
            Confirm-ExitCode $name
            if ($consoleOutput -match 'ObjectDB instances were leaked at exit') { throw "$name leaked Godot objects" }
        }
        if (!(Select-String -LiteralPath $log -SimpleMatch $marker) -or
            (Select-String -LiteralPath $log -Pattern 'ERROR:')) { throw "$name failed. See $log" }
    }
    Write-Output ('{0} including build: {1:N2} s' -f ($InputCheck -join ', '),$timer.Elapsed.TotalSeconds)
    return
}
if ($Full -and $TestClass) { throw 'Choose either -Full or -TestClass' }
if ($RomOnly -and ($Full -or $Package -or $TestClass)) { throw 'Use -RomOnly alone' }
$tracked = $Rules -or $Branch -or $selected
if ($tracked -and $reuseBuild) {
    Write-Output 'BWH_BUILD_REUSED'
} elseif (!$RomOnly) {
    $project = if ($TestClass -and !$Package) { 'tests/BawangHD.Tests/BawangHD.Tests.csproj' } else { 'BawangHD.sln' }
    dotnet build $project -m:1 -v:minimal
    Confirm-ExitCode 'Compile'
    if ($tracked) {
        $built = Get-RuleInputs
        if (!$built.Build -or $built.Sources -cne $fingerprint.Sources) { throw 'Rule build inputs changed. Run again.' }
        $fingerprint.Build = $built.Build
    }
}
$trace = 'tools/Trace/bin/Debug/net10.0/Trace.dll'
if (!$Full) {
    # Inspect ROM tables directly. A local change should not replay years of an unrelated campaign.
    if (!$Rules -and !$TestClass) {
        if ((Test-Path -LiteralPath "$Root/local/game.nes") -and (Get-Command python -ErrorAction SilentlyContinue)) {
            Invoke-CartridgeAudit
        } elseif ($RomOnly) { throw 'ROM audit requires Python and local/game.nes.' }
        else { Write-Warning 'ROM audit skipped. Python or local/game.nes is missing.' }
    }
    if ($TestClass) {
        $filters = @(foreach ($name in $TestClass) { '-class'; "BawangHD.Tests.$name" })
        $report = Join-Path $Root ('.tools/branches-' + [guid]::NewGuid().ToString('N') + '.xml')
        if ($Branch) {
            foreach ($name in $Branch) { $filters += @('-trait',"Rom=$name") }
        }
        $filters += @('-result-xml',$report)
        try {
            dotnet tests/BawangHD.Tests/bin/Debug/net10.0/BawangHD.Tests.dll @filters
            Confirm-ExitCode 'Selected tests'
            # Empty or incomplete xUnit selections must never count as a passing branch.
            [xml]$results = [IO.File]::ReadAllText($report)
            foreach ($name in $TestClass) {
                $nodes = $results.SelectNodes("//test[@type='BawangHD.Tests.$name']")
                if (!$nodes.Count -or $nodes.Where({$_.result -ne 'Pass'}).Count) {
                    throw "Incomplete results for $name"
                }
            }
            if ($Rules -or $Branch) {
                $passed = $results.SelectNodes('//test[@result="Pass"]/traits/trait[@name="Rom"]') |
                    ForEach-Object { $_.GetAttribute('value') } | Sort-Object -Unique
                $expected = if ($Branch) { $Branch } else {
                    (Get-Content -Raw -LiteralPath tests/BawangHD.Tests/RomResults.json | ConvertFrom-Json).PSObject.Properties.Name
                }
                if (!$passed -or (Compare-Object ($expected | Sort-Object -Unique) $passed)) {
                    throw "Expected ROM checks $expected, got $passed"
                }
            }
        } finally {
            if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report }
        }
        if ($tracked) {
            $checked = Get-RuleInputs
            if ($checked.Tests -cne $fingerprint.Tests -or $checked.Rom -cne $fingerprint.Rom -or
                $checked.Build -cne $fingerprint.Build) {
                throw 'Rule inputs changed during verification. Run again.'
            }
            [IO.File]::WriteAllText($buildStamp,$checked.Build)
            if (!$Branch) {
                foreach ($name in $TestClass) {
                    [IO.File]::WriteAllText((Join-Path $Root ".tools/class-$name.sha256"),"$($checked.Tests) $($checked.Build)")
                }
                if ($selected) {
                    Write-Output ('BWH_CLASSES_OK including build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
                    return
                }
            }
            foreach ($name in $passed) {
                [IO.File]::WriteAllText((Join-Path $Root ".tools/branch-$name.sha256"),"$($checked.Tests) $($checked.Build)")
            }
            if ($Branch) {
                Write-Output ('BWH_BRANCH_OK including build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
                return
            }
            [IO.File]::WriteAllText($stamp,$fingerprint.Tests)
            Write-Output ('BWH_RULES_OK including build: {0:N2} s' -f $timer.Elapsed.TotalSeconds)
        }
    }
    if ($Package) {
        & "$PSScriptRoot/Package.ps1"
    }
    return
}
dotnet tests/BawangHD.Tests/bin/Debug/net10.0/BawangHD.Tests.dll
Confirm-ExitCode 'xUnit'
$before = dotnet $trace --battle-save
Confirm-ExitCode 'Battle checkpoint'
$after = dotnet $trace --battle-load
Confirm-ExitCode 'Battle replay'
if ($before -notmatch '^BATTLE [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Battle replay mismatch across processes'
}
Write-Output 'BWH_BATTLE_REPLAY_OK'
$before = dotnet $trace --clash-save
Confirm-ExitCode 'Clash checkpoint'
$after = dotnet $trace --clash-load
Confirm-ExitCode 'Clash replay'
if ($before -notmatch '^CLASH [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Clash replay mismatch across processes'
}
Write-Output 'BWH_CLASH_REPLAY_OK'
$before = dotnet $trace --campaign-save
Confirm-ExitCode 'Campaign checkpoint'
$after = dotnet $trace --campaign-load
Confirm-ExitCode 'Campaign replay'
if ($before -notmatch '^CAMPAIGN [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Campaign replay mismatch across processes'
}
Write-Output 'BWH_CAMPAIGN_REPLAY_OK'
$before = dotnet $trace --defense-save
Confirm-ExitCode 'Defense checkpoint'
$after = dotnet $trace --defense-load
Confirm-ExitCode 'Defense replay'
if ($before -notmatch '^DEFENSE [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Defense replay mismatch across processes'
}
Write-Output 'BWH_DEFENSE_REPLAY_OK'
$before = dotnet $trace --sortie-save
Confirm-ExitCode 'Sortie checkpoint'
$after = dotnet $trace --sortie-load
Confirm-ExitCode 'Sortie replay'
if ($before -notmatch '^SORTIE [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Sortie replay mismatch across processes'
}
Write-Output 'BWH_SORTIE_REPLAY_OK'
$before = dotnet $trace --grain-save
Confirm-ExitCode 'Fire arrow checkpoint'
$after = dotnet $trace --grain-load
Confirm-ExitCode 'Fire arrow replay'
if ($before -notmatch '^GRAIN [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Fire arrow replay mismatch across processes'
}
Write-Output 'BWH_GRAIN_REPLAY_OK'
$before = dotnet $trace --routes-save
Confirm-ExitCode 'Defender route checkpoint'
$after = dotnet $trace --routes-load
Confirm-ExitCode 'Defender route replay'
if ($before -notmatch '^ROUTES [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Defender route replay mismatch across processes'
}
Write-Output 'BWH_ROUTES_REPLAY_OK'
$before = dotnet $trace --evacuate-save
Confirm-ExitCode 'Yanzhou evacuation checkpoint'
$after = dotnet $trace --evacuate-load
Confirm-ExitCode 'Yanzhou evacuation replay'
if ($before -notmatch '^EVACUATE [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Evacuation replay mismatch across processes'
}
Write-Output 'BWH_EVACUATE_REPLAY_OK'
$before = dotnet $trace --counter-save
Confirm-ExitCode 'Yanzhou counterattack checkpoint'
$after = dotnet $trace --counter-load
Confirm-ExitCode 'Yanzhou counterattack replay'
if ($before -notmatch '^COUNTER [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Counterattack replay mismatch across processes'
}
Write-Output 'BWH_COUNTER_REPLAY_OK'
$before = dotnet $trace --succession-save
Confirm-ExitCode 'Succession checkpoint'
$after = dotnet $trace --succession-load
Confirm-ExitCode 'Succession replay'
if ($before -notmatch '^SUCCESSION [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Succession replay mismatch across processes'
}
Write-Output 'BWH_SUCCESSION_REPLAY_OK'
$before = dotnet $trace --xuzhou-save
Confirm-ExitCode 'Xuzhou checkpoints'
$after = dotnet $trace --xuzhou-load
Confirm-ExitCode 'Xuzhou replay'
if ($before -notmatch '^XUZHOU [0-9A-F]{64}$' -or $before -cne $after) {
    throw 'Xuzhou replay mismatch across processes'
}
Write-Output 'BWH_XUZHOU_REPLAY_OK'
if (!$Package) { return }
& "$PSScriptRoot/Package.ps1" -Full
