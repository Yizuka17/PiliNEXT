$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$taskAssets = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\PiliPiliNEXT\Assets'
New-Item -ItemType Directory -Force -Path $taskAssets | Out-Null
# Vector reconstruction of the original PiliPili letter. No circle, plate, or background.
$taskShape = [Drawing.Drawing2D.GraphicsPath]::new()
$taskShape.StartFigure()
$taskShape.AddLine(202,128,270,128)
$taskShape.AddBezier(270,128,319.7,128,360,168.3,360,218)
$taskShape.AddBezier(360,218,360,267.7,319.7,308,270,308)
$taskShape.AddLine(270,308,219,308)
$taskShape.AddLine(219,308,203,384)
$taskShape.AddLine(203,384,152,384)
$taskShape.AddLine(152,384,177,256)
$taskShape.AddLine(177,256,270,256)
$taskShape.AddBezier(270,256,291,256,308,239,308,218)
$taskShape.AddBezier(308,218,308,197,291,180,270,180)
$taskShape.AddLine(270,180,191,180)
$taskShape.AddLine(191,180,202,128)
$taskShape.CloseFigure()
# The original mark has a narrow detached stroke above its diagonal seam.
$taskShape.StartFigure()
$taskShape.AddLine(171,180,191,180)
$taskShape.AddLine(191,180,176,256)
$taskShape.AddLine(176,256,156,256)
$taskShape.CloseFigure()
$taskRegion = [Drawing.Region]::new($taskShape)
try {
  foreach($taskName in @('AppIcon','AppIconDark')) {
    $taskColor = if($taskName -eq 'AppIconDark') { [Drawing.Color]::White } else { [Drawing.Color]::Black }
    $taskImages = [Collections.Generic.List[byte[]]]::new()
    $taskSizes = @(256,64,48,32,24,16)
    foreach($taskSize in $taskSizes) {
      $taskLarge=[Drawing.Bitmap]::new(1024,1024,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
      $taskG=[Drawing.Graphics]::FromImage($taskLarge)
      $taskBrush=[Drawing.SolidBrush]::new($taskColor)
      try {
        $taskG.Clear([Drawing.Color]::Transparent)
        $taskG.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $taskG.ScaleTransform(2,2)
        $taskG.FillPath($taskBrush,$taskShape)
        if($taskSize -eq 256) { $taskLarge.Save((Join-Path $taskAssets "$taskName.png"),[Drawing.Imaging.ImageFormat]::Png) }
        $taskBitmap=[Drawing.Bitmap]::new($taskSize,$taskSize,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $taskScale=[Drawing.Graphics]::FromImage($taskBitmap)
        $taskMemory=[IO.MemoryStream]::new()
        try {
          $taskScale.Clear([Drawing.Color]::Transparent)
          $taskScale.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
          $taskScale.DrawImage($taskLarge,[Drawing.Rectangle]::new(0,0,$taskSize,$taskSize))
          $taskBitmap.Save($taskMemory,[Drawing.Imaging.ImageFormat]::Png)
          $taskImages.Add($taskMemory.ToArray())
        } finally { $taskScale.Dispose();$taskBitmap.Dispose();$taskMemory.Dispose() }
      } finally { $taskG.Dispose();$taskLarge.Dispose();$taskBrush.Dispose() }
    }
    $taskWriter=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $taskAssets "$taskName.ico")))
    try {
      $taskWriter.Write([uint16]0);$taskWriter.Write([uint16]1);$taskWriter.Write([uint16]$taskSizes.Count)
      $taskOffset=6+16*$taskSizes.Count
      for($taskIndex=0;$taskIndex -lt $taskSizes.Count;$taskIndex++) {
        $taskDimension=if($taskSizes[$taskIndex] -eq 256){0}else{$taskSizes[$taskIndex]}
        $taskWriter.Write([byte]$taskDimension);$taskWriter.Write([byte]$taskDimension)
        $taskWriter.Write([uint16]0);$taskWriter.Write([uint16]1);$taskWriter.Write([uint16]32)
        $taskWriter.Write([uint32]$taskImages[$taskIndex].Length);$taskWriter.Write([uint32]$taskOffset)
        $taskOffset += $taskImages[$taskIndex].Length
      }
      foreach($taskImage in $taskImages){$taskWriter.Write($taskImage)}
    } finally { $taskWriter.Dispose() }
  }
} finally { $taskRegion.Dispose();$taskShape.Dispose() }
