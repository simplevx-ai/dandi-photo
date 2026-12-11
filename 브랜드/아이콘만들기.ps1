<#
  단디 아이콘·로고 만들기 (사진 정리)
  - 단디 SSD 진단과 같은 모양: 남색 둥근 네모 + 민트 테두리 + 흰 "단디"
  - 48px 이상에는 아래에 민트색 "사진 정리"을 넣어 SSD 진단과 구별
  - 만드는 것: app.ico(16~256), icon-256-미리보기.png, logo.png(249x239, 흰 바탕), logo_head.png(머리말용, 투명 바탕)
  실행: powershell -NoProfile -ExecutionPolicy Bypass -File 아이콘만들기.ps1
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$dir = $PSScriptRoot
$navy = [System.Drawing.Color]::FromArgb(0x16, 0x28, 0x48)
$mint = [System.Drawing.Color]::FromArgb(0x64, 0xE2, 0xC8)
$blue = [System.Drawing.Color]::FromArgb(0x26, 0x71, 0xD9)
$fontName = 'Malgun Gothic'

function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r * 2
  $p.AddArc($x, $y, $d, $d, 180, 90)
  $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure()
  return $p
}

function Draw-Center($g, [string]$text, [single]$px, $color, [single]$cx, [single]$cy, [switch]$Bold) {
  $style = if ($Bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
  $f = New-Object System.Drawing.Font($fontName, $px, $style, [System.Drawing.GraphicsUnit]::Pixel)
  $sf = New-Object System.Drawing.StringFormat
  $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
  $br = New-Object System.Drawing.SolidBrush($color)
  $g.DrawString($text, $f, $br, (New-Object System.Drawing.RectangleF(($cx - 400), ($cy - 200), 800, 400)), $sf)
  $br.Dispose(); $f.Dispose(); $sf.Dispose()
}

function New-IconBitmap([int]$s) {
  $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
  $g.Clear([System.Drawing.Color]::Transparent)
  # 바탕(남색 둥근 네모)
  $bg = New-RoundRect 0 0 ($s - 0.01) ($s - 0.01) ([single]($s * 0.18))
  $g.FillPath((New-Object System.Drawing.SolidBrush($navy)), $bg)
  # 민트 테두리
  $bw = [single][Math]::Max(1.2, $s * 0.055)
  $m = [single]($s * 0.14)
  $fr = New-RoundRect $m $m ($s - 2 * $m) ($s - 2 * $m) ([single]($s * 0.13))
  $pen = New-Object System.Drawing.Pen($mint, $bw)
  $g.DrawPath($pen, $fr)
  # 글자
  if ($s -ge 48) {
    Draw-Center $g '단디' ([single]($s * 0.255)) ([System.Drawing.Color]::White) ($s / 2) ([single]($s * 0.44)) -Bold
    Draw-Center $g '사진 정리' ([single]($s * 0.115)) $mint ($s / 2) ([single]($s * 0.665)) -Bold
  }
  else {
    Draw-Center $g '단디' ([single]($s * 0.30)) ([System.Drawing.Color]::White) ($s / 2) ([single]($s * 0.51)) -Bold
  }
  $pen.Dispose(); $g.Dispose()
  return $bmp
}

function Get-PngBytes($bmp) {
  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $b = $ms.ToArray(); $ms.Dispose(); return , $b
}

# 256 미만은 BMP(DIB) 방식 — 윈폼 창 아이콘(.NET Framework)이 PNG 방식 작은 아이콘을 못 읽음
function Get-DibBytes($bmp) {
  $s = $bmp.Width
  $rect = New-Object System.Drawing.Rectangle(0, 0, $s, $s)
  $bd = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $px = New-Object byte[] ($bd.Stride * $s)
  [System.Runtime.InteropServices.Marshal]::Copy($bd.Scan0, $px, 0, $px.Length)
  $bmp.UnlockBits($bd)
  $maskStride = [int]([Math]::Floor(($s + 31) / 32) * 4)
  $ms = New-Object System.IO.MemoryStream
  $w = New-Object System.IO.BinaryWriter($ms)
  $w.Write([uint32]40); $w.Write([int32]$s); $w.Write([int32]($s * 2)); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]0); $w.Write([uint32]($s * $s * 4 + $maskStride * $s)); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
  for ($y = $s - 1; $y -ge 0; $y--) { $w.Write($px, $y * $bd.Stride, $s * 4) }
  for ($y = $s - 1; $y -ge 0; $y--) {
    $row = New-Object byte[] $maskStride
    for ($x = 0; $x -lt $s; $x++) { if ($px[$y * $bd.Stride + $x * 4 + 3] -eq 0) { $row[[int][Math]::Floor($x / 8)] = $row[[int][Math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8)) } }
    $w.Write($row)
  }
  $w.Flush(); $b = $ms.ToArray(); $w.Dispose(); return , $b
}

# ---- app.ico (16~128은 BMP, 256은 PNG — 윈도우 표준 방식) ----
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = @()
foreach ($s in $sizes) {
  $bm = New-IconBitmap $s
  if ($s -ge 256) { $pngs += , (Get-PngBytes $bm) } else { $pngs += , (Get-DibBytes $bm) }
  if ($s -eq 256) { $bm.Save((Join-Path $dir 'icon-256-미리보기.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
  $bm.Dispose()
}
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]; $wb = if ($s -ge 256) { 0 } else { $s }
  $bw.Write([byte]$wb); $bw.Write([byte]$wb); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off)
  $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[IO.File]::WriteAllBytes((Join-Path $dir 'app.ico'), $ms.ToArray())
$bw.Dispose()

# ---- logo.png (249x239, 흰 바탕, 단디 SSD 진단 로고와 같은 모양) ----
$lg = New-Object System.Drawing.Bitmap(249, 239)
$g = [System.Drawing.Graphics]::FromImage($lg)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.Color]::White)
$g.DrawEllipse((New-Object System.Drawing.Pen($blue, 5)), 22, 24, 205, 148)
Draw-Center $g '단디' 60 $navy 124.5 98 -Bold
Draw-Center $g '사진 정리' 21 $blue 124.5 206 -Bold
$g.Dispose()
$lg.Save((Join-Path $dir 'logo.png'), [System.Drawing.Imaging.ImageFormat]::Png); $lg.Dispose()

# ---- logo_head.png (관리 화면 왼쪽 위, 실행 아이콘과 같은 네모 모양, 2배 크기 128x128) ----
$hd = New-IconBitmap 128
$hd.Save((Join-Path $dir 'logo_head.png'), [System.Drawing.Imaging.ImageFormat]::Png); $hd.Dispose()

Write-Output "만듦: app.ico($($sizes -join ',')px), icon-256-미리보기.png, logo.png, logo_head.png"
