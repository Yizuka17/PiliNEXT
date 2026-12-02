param(
    [ValidateSet('x64','ARM64')][string]$Architecture='x64',
    [switch]$Ui,
    [switch]$UiOnly,
    [ValidateSet('ui','content-ui','detail-ui','idle-ui')][string[]]$UiMode=@('ui','content-ui','detail-ui','idle-ui'),
    [string]$AccountBackup,
    [switch]$Package,
    [switch]$RequireParity,
    [ValidateRange(60,1800)][int]$TimeoutSeconds=600
)
$ErrorActionPreference='Stop'
if($UiOnly -and ($Package -or $AccountBackup)){throw '-UiOnly reuses the existing published app; do not combine it with -Package or -AccountBackup.'}
if($RequireParity -and $UiOnly){throw '-RequireParity requires a fresh build and full regression.'}
if($RequireParity){$Ui=$true;$UiMode=@('ui','content-ui','detail-ui','idle-ui')}
if($UiOnly){$Ui=$true}
$root=Split-Path $PSScriptRoot -Parent
$rid=if($Architecture -eq 'ARM64'){'win-arm64'}else{'win-x64'}
$report=Join-Path $root ('verification\regression-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,6))
New-Item -ItemType Directory -Path $report -Force|Out-Null
$results=[ordered]@{}
$stageDetails=[ordered]@{}
$failed=$false
function Invoke-Stage([string]$Name,[scriptblock]$Body) {
    Write-Host "=== $Name ==="
    $detail=[ordered]@{status='RUNNING';errorType=$null;message=$null}
    $stageDetails[$Name]=$detail
    try { & $Body; $results[$Name]='PASS';$detail.status='PASS' }
    catch { $results[$Name]='FAIL';$detail.status='FAIL';$detail.errorType=$_.Exception.GetType().Name;$detail.message=$_.Exception.Message;$script:failed=$true;Write-Warning "${Name}: $($detail.message)" }
}
Push-Location $root
try {
    if(!$UiOnly){
    Invoke-Stage 'core' {
        & dotnet run --project tests/PiliPiliNEXT.Checks -c Release
        if($LASTEXITCODE -ne 0){throw 'Core checks failed'}
    }
    Invoke-Stage 'icons' { & "$PSScriptRoot/check-icons.ps1" }
    Invoke-Stage 'build' {
        if($Ui -or $Package){ & "$PSScriptRoot/build.ps1" -Architecture $Architecture -Publish }
        else{ & "$PSScriptRoot/build.ps1" -Architecture $Architecture }
    }
    if($AccountBackup) {
        Invoke-Stage 'account-readonly' {
            $account=(Resolve-Path -LiteralPath $AccountBackup).Path
            & dotnet run --project tests/PiliPiliNEXT.Checks -c Release -- --account $account
            if($LASTEXITCODE -ne 0){throw 'Read-only account checks failed'}
        }
    }
    }
    if($Ui -and ($UiOnly -or $results['build'] -eq 'PASS')) {
        if(Get-Process -Name PiliPiliNEXT -ErrorAction SilentlyContinue){throw 'Close all PiliPiliNEXT windows before UI regression.'}
        $publish=Get-Content -LiteralPath "artifacts/publish-$rid.json" -Raw|ConvertFrom-Json
        $exe=Join-Path $publish.Directory 'PiliPiliNEXT.exe'
        if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Published app missing. Run the full -Ui regression first.'}
        foreach($mode in $UiMode) {
            Invoke-Stage $mode {
                $path=Join-Path $report "$mode.json"
                $detail=$stageDetails[$mode]
                $detail['reportStatus']='MISSING';$detail['passedChecks']=0;$detail['failedChecks']=@();$detail['exitCode']=$null;$detail['timedOut']=$false
                $watch=[Diagnostics.Stopwatch]::StartNew()
                $process=Start-Process -FilePath $exe -ArgumentList @("--verify-$mode",('"'+$path+'"'),'--verify-exit') -PassThru
                try {
                    # Preserve the process verdict independently of the in-app checks.
                    # Hold the process handle before waiting so ExitCode remains accessible.
                    $null=$process.Handle
                    $exited=$process.WaitForExit($TimeoutSeconds*1000)
                    $detail['timedOut']=!$exited
                    if($exited){$detail['exitCode']=$process.ExitCode}
                    if(Test-Path -LiteralPath $path -PathType Leaf){
                        $detail['reportStatus']='INVALID'
                        $json=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json -ErrorAction Stop
                        $bad=@($json.PSObject.Properties|Where-Object{$_.Value -is [bool] -and !$_.Value})
                        $detail['passedChecks']=@($json.PSObject.Properties|Where-Object{$_.Value -is [bool] -and $_.Value}).Count
                        $detail['failedChecks']=@($bad|ForEach-Object{$_.Name})
                        if($json.PSObject.Properties.Name -contains 'errorType'){$detail['reportStatus']='FAIL';$detail['reportErrorType']=$json.errorType}
                        elseif($bad.Count){$detail['reportStatus']='FAIL'}
                        elseif($mode -eq 'ui' -and ($json.feedReturns -ne $true -or $json.'no-unhandled-xaml-errors' -ne $true -or $json.'idle-native-media-released' -ne $true)){$detail['reportStatus']='INCOMPLETE'}
                        elseif($mode -eq 'content-ui' -and ($json.'native-content-no-unhandled' -ne $true -or $json.'native-source-list-first-page' -ne $true -or $json.'native-source-list-load-more-click' -ne $true -or $json.'native-source-list-refresh-click' -ne $true -or $json.'native-live-chat-fixture' -ne $true -or $json.'native-live-auto-scroll-toggle' -ne $true -or $json.'native-live-close-clears-chat' -ne $true -or $json.'native-live-paid-dedup' -ne $true -or $json.'native-live-paid-list-navigation' -ne $true -or $json.'native-live-reply-compose' -ne $true -or $json.'native-live-reply-cancel' -ne $true)){$detail['reportStatus']='INCOMPLETE'}
                        elseif($mode -eq 'detail-ui' -and $json.'no-unhandled-xaml-errors' -ne $true){$detail['reportStatus']='INCOMPLETE'}
                        elseif($mode -eq 'idle-ui' -and @('visibleHome','hiddenHome','Mica','Acrylic','Solid'|Where-Object{$null -eq $json.$_}).Count){$detail['reportStatus']='INCOMPLETE'}
                        else{$detail['reportStatus']='PASS'}
                    }
                    $shutdownPath=$path+'.shutdown.json'
                    if(Test-Path -LiteralPath $shutdownPath -PathType Leaf){
                        $shutdown=Get-Content -LiteralPath $shutdownPath -Raw|ConvertFrom-Json -ErrorAction Stop
                        $detail['shutdown']=$shutdown
                    }
                    Write-Host "Report=$($detail.reportStatus); Checks=$($detail.passedChecks); ExitCode=$($detail.exitCode); Timeout=$($detail.timedOut)"
                    if($detail.failedChecks.Count){Write-Warning ('Failed checks: '+($detail.failedChecks -join ', '))}
                    if(!$exited){throw "UI process timed out after $TimeoutSeconds seconds (report: $($detail.reportStatus))."}
                    if($null -eq $detail.exitCode){throw "UI exit code unavailable (report: $($detail.reportStatus))."}
                    if($detail.exitCode -ne 0){throw "UI process exited with code $($detail.exitCode) (report: $($detail.reportStatus))."}
                    if($detail.reportStatus -ne 'PASS'){throw "UI report status: $($detail.reportStatus)."}
                    if($detail.Contains('shutdown') -and ($detail.shutdown.stage -ne 'closed' -or !$detail.shutdown.prepared -or @($detail.shutdown.errors).Count -gt 0)){throw 'Window shutdown did not complete cleanly. See shutdown trace.'}
                }finally{
                    $detail['elapsedSeconds']=[Math]::Round($watch.Elapsed.TotalSeconds,2)
                    if(!$process.HasExited){$process.Kill();$process.WaitForExit()}
                    $process.Dispose()
                }
            }
        }
    }
    if($RequireParity){
        Invoke-Stage 'source-parity' {
            $inventory=Get-Content -LiteralPath 'docs/migration-inventory.json' -Raw|ConvertFrom-Json
            $open=@($inventory.routes|Where-Object{$_.status -ne 'complete' -or $_.acceptance.functional -ne 'PASS' -or $_.acceptance.interaction -ne 'PASS' -or $_.acceptance.visual -ne 'PASS'})
            $stageDetails['source-parity']['unverifiedRoutes']=@($open|ForEach-Object{$_.route})
            $stageDetails['source-parity']['routeCount']=@($inventory.routes).Count
            if($open.Count){throw "Source parity incomplete: $($open.Count) routes lack complete implementation or acceptance evidence."}
        }
    }
    if($Package -and $results['build'] -eq 'PASS' -and (!$RequireParity -or !$failed)){Invoke-Stage 'msix' { & "$PSScriptRoot/build-msix.ps1" -Architecture $Architecture }}
} finally {
    $results|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $report 'summary.json') -Encoding utf8
    $stageDetails|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $report 'stage-details.json') -Encoding utf8
    Pop-Location
    Write-Host "Report: $report"
}
if($failed){throw 'One or more regression stages failed. See summary.json.'}
