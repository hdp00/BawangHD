param([switch]$Full,[switch]$Delivery,[switch]$Preview)
. "$PSScriptRoot/Env.ps1"
if($Full -and $Delivery) { throw 'Use either -Full or -Delivery' }
# Keep internal playtests separate from the release used by InstallLocal.ps1.
$out = if($Preview) { "$Root/build/panel-preview" } else { "$Root/build/windows-1.5" }
foreach ($asset in @('local/game.nes','.tools/fceumm/fceumm_libretro.dll')) {
    $file = Join-Path $Root $asset
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -eq 0) {
        throw "Required local runtime asset missing: $asset"
    }
}
New-Item -ItemType Directory -Force $out | Out-Null
$log = "$Root/.tools/export.txt"
& $Editor --headless --language en --path src/BawangHD.Game --import *> "$Root/.tools/asset-check.log"
Confirm-ExitCode 'Godot import'
if (Select-String -LiteralPath "$Root/.tools/asset-check.log" -Pattern 'ERROR:') { throw 'Godot import errors' }
& $Editor --headless --language en --path src/BawangHD.Game --export-release Windows "$out/BawangHD.exe" *> $log
Confirm-ExitCode 'Godot export'
if (Select-String -LiteralPath $log -Pattern 'ERROR:|completed with warnings') {
    Get-Content $log | Select-String 'ERROR:|completed with warnings'
    throw 'Export incomplete. Check .tools/export.txt'
}
if (Get-ChildItem -LiteralPath $out -Recurse -File | Where-Object { $_.Extension -in '.nes','.sav','.bwh' -or $_.Name -eq 'fceumm_libretro.dll' }) {
    throw 'Private data or emulator found in export directory'
}
Copy-Item -LiteralPath "$Root/docs/素材来源.md" -Destination "$out/素材来源.md" -Force
Copy-Item -LiteralPath "$Root/docs/游戏说明.txt" -Destination "$out/游戏说明.txt" -Force
# Reuse accepted campaign routes. Only exercise representative UI paths in the new binary.
$deliveryCases = @('startup-test','portraits-input-test','stability-input-test','display-input-test',
    'guide-input-test','backups-input-test','alliance-input-test','scheme-input-test','draft-save-test','draft-load-test',
    'search-input-test','month-input-test','defense-input-test','mouse-input-test',
    'smoke','input-test','tactic-input-test','challenge-input-test','spoils-input-test','fire-input-test','arts-input-test',
    'battle-input-test','battle-load-test','duel-input-test','incoming-input-test','roster-input-test','dispatch-input-test',
    'day-input-test','march-input-test','deployment-input-test','melee-input-test','siege-input-test','round-input-test','sortie-input-test','recruitment-input-test','civic-input-test','market-input-test','clasharts-input-test','finale-input-test','suspend-input-test')
$checked = 0
$battleRun = [guid]::NewGuid().ToString('N')
$draftRun = [guid]::NewGuid().ToString('N')
foreach ($case in @(@('startup-test','BWH_STARTUP_OK'),@('smoke','BWH_SMOKE_OK'),@('input-test','BWH_INPUT_OK'),
                    @('battle-input-test','BWH_BATTLE_INPUT_OK'),@('battle-load-test','BWH_BATTLE_LOAD_OK'),
                    @('duel-input-test','BWH_DUEL_INPUT_OK'),@('tactic-input-test','BWH_TACTIC_INPUT_OK'),
                    @('retreat-input-test','BWH_RETREAT_INPUT_OK'),@('incoming-input-test','BWH_INCOMING_INPUT_OK'),
                    @('siege-input-test','BWH_SIEGE_INPUT_OK'),@('market-input-test','BWH_MARKET_INPUT_OK'),
                    @('campaign-input-test','BWH_CAMPAIGN_INPUT_OK'),
                    @('roster-input-test','BWH_ROSTER_INPUT_OK'),
                    @('dispatch-input-test','BWH_DISPATCH_INPUT_OK'),
                    @('reward-input-test','BWH_REWARD_INPUT_OK'),
                    @('facility-input-test','BWH_FACILITY_INPUT_OK'),
                    @('armory-input-test','BWH_ARMORY_INPUT_OK'),
                    @('search-input-test','BWH_SEARCH_INPUT_OK'),
                    @('melee-input-test','BWH_MELEE_INPUT_OK'),@('march-input-test','BWH_MARCH_INPUT_OK'),
                    @('deployment-input-test','BWH_DEPLOYMENT_INPUT_OK'),
                    @('recruitment-input-test','BWH_RECRUITMENT_INPUT_OK'),
                    @('display-input-test','BWH_DISPLAY_INPUT_OK'),
                    @('portraits-input-test','BWH_PORTRAITS_INPUT_OK'),
                    @('stability-input-test','BWH_STABILITY_INPUT_OK'),
                    @('suspend-input-test','BWH_SUSPEND_INPUT_OK'),
                    @('backups-input-test','BWH_BACKUPS_INPUT_OK'),
                    @('guide-input-test','BWH_GUIDE_INPUT_OK'),
                    @('day-input-test','BWH_DAY_INPUT_OK'),
                    @('clasharts-input-test','BWH_CLASHARTS_INPUT_OK'),
                    @('finale-input-test','BWH_FINALE_INPUT_OK'),
                    @('month-input-test','BWH_MONTH_INPUT_OK'),
                    @('handoff-input-test','BWH_HANDOFF_INPUT_OK'),
                    @('aftermath-input-test','BWH_AFTERMATH_INPUT_OK'),
                    @('round-input-test','BWH_ROUND_INPUT_OK'),
                    @('fire-input-test','BWH_FIRE_INPUT_OK'),
                    @('offer-input-test','BWH_OFFER_INPUT_OK'),
                    @('civic-input-test','BWH_CIVIC_INPUT_OK'),
                    @('mouse-input-test','BWH_MOUSE_INPUT_OK'),
                    @('sortie-input-test','BWH_SORTIE_INPUT_OK'),
                    @('ending-input-test','BWH_ENDING_INPUT_OK'),
                    @('alliance-input-test','BWH_ALLIANCE_INPUT_OK'),
                    @('scheme-input-test','BWH_SCHEME_INPUT_OK'),
                    @('mission-input-test','BWH_MISSION_INPUT_OK'),
                    @('arts-input-test','BWH_ARTS_INPUT_OK'),
                    @('challenge-input-test','BWH_CHALLENGE_INPUT_OK'),
                    @('routes-input-test','BWH_ROUTES_INPUT_OK'),
                    @('personnel-input-test','BWH_PERSONNEL_INPUT_OK'),
                    @('spoils-input-test','BWH_SPOILS_INPUT_OK'),
                    @('garrison-input-test','BWH_GARRISON_INPUT_OK'),
                    @('village-input-test','BWH_VILLAGE_INPUT_OK'),
                    @('promotion-input-test','BWH_PROMOTION_INPUT_OK'),
                    @('defense-input-test','BWH_DEFENSE_INPUT_OK'),
                    @('draft-save-test','BWH_DRAFT_SAVE_OK'),@('draft-load-test','BWH_DRAFT_LOAD_OK'))) {
    if ($Delivery -and $case[0] -notin $deliveryCases) { continue }
    if (!$Delivery -and !$Full -and $case[0] -ne 'startup-test') { continue }
    if ($Full -and $case[0] -eq 'startup-test') { continue }
    $check = "$Root/.tools/windows-$($case[0]).log"
    $frames = if ($case[0] -eq 'defense-input-test') { '600' } elseif ($case[0] -eq 'round-input-test') { '630' } else { '240' }
    $arguments = @('--headless','--fixed-fps','60','--log-file',('"' + $check + '"'),'--quit-after',$frames,'--',('--' + $case[0]))
    if ($case[0] -in 'battle-input-test','battle-load-test') { $arguments += "--check-run=$battleRun" }
    if ($case[0] -in 'draft-save-test','draft-load-test') { $arguments += "--check-run=$draftRun" }
    $process = Start-Process -FilePath "$out/BawangHD.exe" -WorkingDirectory $out -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (!$process.WaitForExit(90000)) { throw 'Runtime check timed out' }
    if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $check -SimpleMatch $case[1]) -or
        (Select-String -LiteralPath $check -SimpleMatch 'ERROR:')) {
        Get-Content $check -Tail 16
        throw 'Runtime check failed'
    }
    $checked++
    Get-Content $check | Select-String -SimpleMatch $case[1] | ForEach-Object { $_.Line }
}
if ($Delivery -and $checked -ne $deliveryCases.Count) { throw 'Missing delivery check' }
Write-Output "BWH_WINDOWS_OK $checked"
