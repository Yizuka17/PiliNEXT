param([ValidateSet('Debug','Release')][string]$Configuration='Release',[ValidateSet('x64','ARM64')][string]$Architecture='x64',[switch]$Publish)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskRid=if($Architecture -eq 'ARM64'){'win-arm64'}else{'win-x64'}
Push-Location $taskRoot
try {
  & dotnet build src\PiliPiliNEXT\PiliPiliNEXT.csproj -c $Configuration "-p:Platform=$Architecture"
  if($LASTEXITCODE){throw 'Build failed'}
  if($Publish){
    # Unique staging prevents stale files without deleting existing artifacts.
    $taskOutput=Join-Path $taskRoot ('artifacts\publish\'+$taskRid+'-'+[guid]::NewGuid().ToString('N'))
    & dotnet publish src\PiliPiliNEXT\PiliPiliNEXT.csproj -c $Configuration "-p:Platform=$Architecture" -r $taskRid -o $taskOutput --no-restore
    if($LASTEXITCODE){throw 'Publish failed'}
    Copy-Item -LiteralPath (Join-Path $taskRoot 'LICENSE') -Destination $taskOutput
    Copy-Item -LiteralPath (Join-Path $taskRoot 'third-party') -Destination $taskOutput -Recurse
    [ordered]@{Architecture=$Architecture;Configuration=$Configuration;Directory=$taskOutput}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $taskRoot "artifacts\publish-$taskRid.json") -Encoding utf8
  }
}finally{Pop-Location}
