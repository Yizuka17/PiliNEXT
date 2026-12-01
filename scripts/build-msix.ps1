param([ValidateSet('x64','ARM64')][string]$Architecture='x64')
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskRid=if($Architecture -eq 'ARM64'){'win-arm64'}else{'win-x64'}
$taskBinding=Get-Content -LiteralPath (Join-Path $taskRoot 'packaging\signing.json') -Raw|ConvertFrom-Json
$taskPublish=Get-Content -LiteralPath (Join-Path $taskRoot "artifacts\publish-$taskRid.json") -Raw|ConvertFrom-Json
if($taskPublish.Configuration -ne 'Release'){throw 'MSIX requires a Release publish'}
$taskCertificate=Get-Item -LiteralPath "Cert:\CurrentUser\My\$($taskBinding.CertificateThumbprint)"
if(!$taskCertificate.HasPrivateKey -or $taskCertificate.NotBefore -gt (Get-Date) -or $taskCertificate.NotAfter -le (Get-Date)){throw 'The bound signing certificate is not usable'}
[xml]$taskManifest=Get-Content -LiteralPath (Join-Path $taskRoot 'packaging\AppxManifest.xml') -Raw
if($taskManifest.Package.Identity.Publisher -cne $taskCertificate.Subject -or $taskManifest.Package.Identity.Name -cne $taskBinding.Identity){throw 'MSIX identity does not match the signing binding'}
$taskManifest.Package.Identity.ProcessorArchitecture=$Architecture.ToLowerInvariant()
$taskSdk=Get-ChildItem -LiteralPath "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory|Where-Object{$_.Name -match '^10\.0\.\d+\.0$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'x64\makeappx.exe'))}|Sort-Object{[version]$_.Name} -Descending|Select-Object -First 1
if(!$taskSdk){throw 'Windows SDK packaging tools are missing'}
$taskTools=Join-Path $taskSdk.FullName 'x64'
$taskOutput=Join-Path $taskRoot 'artifacts\msix'
$taskStage=Join-Path $taskOutput ('staging\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $taskStage|Out-Null
& robocopy $taskPublish.Directory $taskStage /E /XF '*.pdb' '*.log' /NFL /NDL /NJH /NJS /NP|Out-Null
if($LASTEXITCODE -ge 8){throw 'Copying publish files failed'}
$global:LASTEXITCODE=0
$taskManifest.Save((Join-Path $taskStage 'AppxManifest.xml'))
& (Join-Path $PSScriptRoot 'create-package-assets.ps1') -Destination (Join-Path $taskStage 'PackageAssets')
$taskPriConfig=Join-Path $taskOutput 'priconfig.xml'
& (Join-Path $taskTools 'makepri.exe') createconfig /cf $taskPriConfig /dq zh-CN /o|Out-Null
if($LASTEXITCODE){throw 'PRI configuration failed'}
[xml]$taskPri=Get-Content -LiteralPath $taskPriConfig -Raw
[void]$taskPri.resources.RemoveChild($taskPri.resources.packaging)
$taskAssetIndex=$taskPri.resources.index
$taskAssetList=Join-Path $taskStage 'shell-assets.resfiles'
Get-ChildItem -LiteralPath (Join-Path $taskStage 'PackageAssets') -File|ForEach-Object{'PackageAssets\'+$_.Name}|Set-Content -LiteralPath $taskAssetList -Encoding utf8NoBOM
$taskAssetIndex.SetAttribute('startIndexAt','shell-assets.resfiles')
foreach($taskIndexer in @($taskAssetIndex.'indexer-config')){[void]$taskAssetIndex.RemoveChild($taskIndexer)}
$taskIndexer=$taskPri.CreateElement('indexer-config');$taskIndexer.SetAttribute('type','resfiles');$taskIndexer.SetAttribute('qualifierDelimiter','.')
[void]$taskAssetIndex.AppendChild($taskIndexer)
$taskAppIndex=$taskAssetIndex.CloneNode($true);$taskAppIndex.SetAttribute('startIndexAt','PiliPiliNEXT.pri')
foreach($taskIndexer in @($taskAppIndex.'indexer-config')){[void]$taskAppIndex.RemoveChild($taskIndexer)}
$taskIndexer=$taskPri.CreateElement('indexer-config');$taskIndexer.SetAttribute('type','PRI');[void]$taskAppIndex.AppendChild($taskIndexer);[void]$taskPri.resources.AppendChild($taskAppIndex)
$taskPri.Save($taskPriConfig)
& (Join-Path $taskTools 'makepri.exe') new /pr $taskStage /cf $taskPriConfig /of (Join-Path $taskStage 'resources.pri') /mn (Join-Path $taskStage 'AppxManifest.xml') /o|Out-Null
if($LASTEXITCODE){throw 'PRI generation failed'}
Remove-Item -LiteralPath $taskAssetList
& (Join-Path $PSScriptRoot 'test-package-icons.ps1') -PackageRoot $taskStage -SdkTools $taskTools -ReportPath (Join-Path $taskOutput 'icon-resource-check.json')
$taskPackage=Join-Path $taskOutput "PiliPiliNEXT-$($taskManifest.Package.Identity.Version)-$($Architecture.ToLowerInvariant()).msix"
& (Join-Path $taskTools 'makeappx.exe') pack /d $taskStage /p $taskPackage /o *> (Join-Path $taskOutput 'makeappx.log')
if($LASTEXITCODE){throw 'MSIX packaging failed'}
& (Join-Path $taskTools 'signtool.exe') sign /fd SHA256 /s My /sha1 $taskCertificate.Thumbprint $taskPackage
if($LASTEXITCODE){throw 'MSIX signing failed'}
. (Join-Path $PSScriptRoot 'msix-signature.ps1')
$taskSignature=Get-MsixSignature $taskPackage
if($taskSignature.SignerCertificate.Thumbprint -ne $taskCertificate.Thumbprint){throw 'MSIX signer mismatch'}
Export-Certificate -Cert $taskCertificate -FilePath (Join-Path $taskOutput 'PiliPiliNEXT.cer')|Out-Null
[ordered]@{Package=(Split-Path $taskPackage -Leaf);Identity=$taskBinding.Identity;Publisher=$taskCertificate.Subject;Thumbprint=$taskCertificate.Thumbprint;CertificateNotAfter=$taskCertificate.NotAfter.ToString('o');Sha256=(Get-FileHash -LiteralPath $taskPackage -Algorithm SHA256).Hash}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $taskOutput 'package-info.json') -Encoding utf8
Write-Host "MSIX: $taskPackage"
