param(
    [ValidateSet('x64','ARM64')][string]$Architecture='x64',
    [switch]$Ui,
    [string]$AccountBackup,
    [switch]$Package,
    [ValidateRange(60,1800)][int]$TimeoutSeconds=600
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$rid=if($Architecture -eq 'ARM64'){'win-arm64'}else{'win-x64'}
$report=Join-Path $root ('verification\regression-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,6))
New-Item -ItemType Directory -Path $report -Force|Out-Null
$results=[ordered]@{}
$failed=$false
function Invoke-Stage([string]$Name,[scriptblock]$Body) {
    Write-Host "=== $Name ==="
    try { & $Body; $results[$Name]='PASS' }
    catch { $results[$Name]='FAIL'; $script:failed=$true; Write-Warning "$Name failed. See the local report and console." }
}
Push-Location $root
try {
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
    if($Ui -and $results['build'] -eq 'PASS') {
        if(Get-Process -Name PiliPiliNEXT -ErrorAction SilentlyContinue){throw 'Close all PiliPiliNEXT windows before UI regression.'}
        $publish=Get-Content -LiteralPath "artifacts/publish-$rid.json" -Raw|ConvertFrom-Json
        $exe=Join-Path $publish.Directory 'PiliPiliNEXT.exe'
        foreach($mode in @('ui','content-ui','detail-ui','idle-ui')) {
            Invoke-Stage $mode {
                $path=Join-Path $report "$mode.json"
                $process=Start-Process -FilePath $exe -ArgumentList @("--verify-$mode",('"'+$path+'"'),'--verify-exit') -PassThru
                try {
                    if(!$process.WaitForExit($TimeoutSeconds*1000)){throw 'UI timeout'}
                    if($process.ExitCode -ne 0){throw 'UI process failed'}
                    if(!(Test-Path -LiteralPath $path)){throw 'UI report missing'}
                    $json=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
                    if($json.PSObject.Properties.Name -contains 'errorType'){throw 'UI reported exception'}
                    $bad=@($json.PSObject.Properties|Where-Object{$_.Value -is [bool] -and !$_.Value})
                    if($bad.Count){Write-Warning ('Failed checks: '+($bad.Name -join ', '));throw 'UI checks failed'}
                }finally{if(!$process.HasExited){$process.Kill();$process.WaitForExit()};$process.Dispose()}
            }
        }
    }
    if($Package -and $results['build'] -eq 'PASS'){Invoke-Stage 'msix' { & "$PSScriptRoot/build-msix.ps1" -Architecture $Architecture }}
} finally {
    $results|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $report 'summary.json') -Encoding utf8
    Pop-Location
    Write-Host "Report: $report"
}
if($failed){throw 'One or more regression stages failed. See summary.json.'}
