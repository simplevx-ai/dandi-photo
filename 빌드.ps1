# 빌드.ps1 — 단디 사진정리 실행 파일 만들기
# 사용:  powershell -ExecutionPolicy Bypass -File .\빌드.ps1 -Version 1.0.0
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$out = Join-Path (Split-Path $root) '제작물\설치파일\단디사진정리'
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$utf8 = New-Object Text.UTF8Encoding($true)

$proj = Join-Path $src 'DandiPhoto.csproj'
$t = [IO.File]::ReadAllText($proj, [Text.Encoding]::UTF8)
$t = [regex]::Replace($t, '<Version>[^<]*</Version>', "<Version>$Version</Version>")
$t = [regex]::Replace($t, '<FileVersion>[^<]*</FileVersion>', "<FileVersion>$Version.0</FileVersion>")
[IO.File]::WriteAllText($proj, $t, $utf8)
$man = Join-Path $src 'app.manifest'
$t = [IO.File]::ReadAllText($man, [Text.Encoding]::UTF8)
$t = [regex]::Replace($t, '(<assemblyIdentity version=")[^"]*(")', "`${1}$Version.0`${2}")
[IO.File]::WriteAllText($man, $t, (New-Object Text.UTF8Encoding($false)))
$prog = Join-Path $src 'Program.cs'
$t = [IO.File]::ReadAllText($prog, [Text.Encoding]::UTF8)
$t = [regex]::Replace($t, 'public const string Version = "[^"]*";', "public const string Version = `"$Version`";")
[IO.File]::WriteAllText($prog, $t, $utf8)

Copy-Item (Join-Path $root '브랜드\app.ico') $src -Force
Copy-Item (Join-Path $root '브랜드\logo_head.png') $src -Force
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
& $dotnet build $proj -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw '컴파일 실패' }

New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $src 'bin\Release\net48\DandiPhoto.exe'
Copy-Item $exe (Join-Path $out "단디사진정리_v$Version.exe") -Force
Copy-Item $exe (Join-Path $out "DandiPhoto_v$Version.exe") -Force
Write-Output "만듦: $out\단디사진정리_v$Version.exe"
