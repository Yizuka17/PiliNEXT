$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskLight=[Drawing.Bitmap]::FromFile((Join-Path $taskRoot 'src\PiliPiliNEXT\Assets\AppIcon.png'))
$taskDark=[Drawing.Bitmap]::FromFile((Join-Path $taskRoot 'src\PiliPiliNEXT\Assets\AppIconDark.png'))
try {
  $taskOpaque=0
  for($taskY=0;$taskY -lt $taskLight.Height;$taskY++){
    for($taskX=0;$taskX -lt $taskLight.Width;$taskX++){
      $taskL=$taskLight.GetPixel($taskX,$taskY);$taskD=$taskDark.GetPixel($taskX,$taskY)
      if($taskL.A -ne $taskD.A){throw 'Theme icons have different geometry'}
      if($taskL.A -gt 128){
        $taskOpaque++
        if($taskL.R -ne 0 -or $taskL.G -ne 0 -or $taskL.B -ne 0){throw 'Light-mode icon is not black'}
        if($taskD.R -lt 250 -or $taskD.R -ne $taskD.G -or $taskD.G -ne $taskD.B){throw 'Dark-mode icon is not white'}
      }
      if(($taskX -lt 200 -or $taskX -gt 824 -or $taskY -lt 200 -or $taskY -gt 824) -and $taskL.A -ne 0){throw 'Icon background is not transparent'}
    }
  }
  if($taskOpaque -lt 20000){throw 'Icon is empty'}
  Write-Host 'PASS transparent background, matching geometry, black light icon and white dark icon'
}finally{$taskLight.Dispose();$taskDark.Dispose()}
