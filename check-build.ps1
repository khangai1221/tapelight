# Checks a fresh build without needing the internet or a keyboard: file details, version, calculated prices and links, and that the app starts.
param([string]$Tag = '')
$ErrorActionPreference = 'Stop'; $exe = Join-Path $PSScriptRoot 'dist\Tapelight.exe'; $v = (Get-Item $exe).VersionInfo
if ($v.ProductName -ne 'Tapelight' -or $v.ProductVersion -ne $v.FileVersion) { throw "File details are wrong: $($v.ProductName) $($v.ProductVersion) $($v.FileVersion)" }
if ($Tag -match '^refs/tags/v(.+)$' -and "$($matches[1]).0" -ne $v.FileVersion) { throw "Tag $Tag does not match version $($v.FileVersion) in src/Main.cs" }
"PASS version $($v.FileVersion)"
$t = Join-Path ([IO.Path]::GetTempPath()) 'TapelightPlatformTest.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:649 /out:$t "$PSScriptRoot\src\Core.cs" "$PSScriptRoot\src\News.cs" "$PSScriptRoot\src\Markets.cs" "$PSScriptRoot\PlatformTest.cs"
if ($LASTEXITCODE) { throw 'The tests did not compile' }
& $t; if ($LASTEXITCODE) { throw "$LASTEXITCODE checks failed" }; Remove-Item $t
$p = Start-Process $exe -ArgumentList '--profile', 'check' -PassThru; Start-Sleep 8; $p.Refresh()
if ($p.HasExited) { throw "The app closed by itself, exit code $($p.ExitCode)" }
$title = $p.MainWindowTitle; $p.Kill(); $p.WaitForExit()
$d = "$env:APPDATA\Tapelight.check"; if (Test-Path $d) { Remove-Item $d -Recurse -Force }
if ($title -ne 'Tapelight') { throw "The window did not open (title '$title')" }
'PASS the app starts and shows its window'
"SHA-256 $((Get-FileHash $exe).Hash.ToLower())"
