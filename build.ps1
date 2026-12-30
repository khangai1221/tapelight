# Builds Tapelight.exe with the compiler that ships inside Windows.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'; $out = Join-Path $PSScriptRoot 'dist'; New-Item -ItemType Directory -Force $out | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf = "$fw\WPF"
if (-not (Test-Path "$src\app.ico")) { & "$PSScriptRoot\make-icon.ps1" }
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /out:"$out\Tapelight.exe" /win32icon:"$src\app.ico" /win32manifest:"$src\app.manifest" `
  /resource:"$src\app.ico,app.ico" /resource:"$src\Theme.xaml,Theme.xaml" /resource:"$src\Desk.xaml,Desk.xaml" `
  /resource:"$PSScriptRoot\legal\terms.md,terms.md" /resource:"$PSScriptRoot\legal\privacy.md,privacy.md" /resource:"$PSScriptRoot\legal\publisher.txt,publisher.txt" `
  /r:"$wpf\PresentationCore.dll" /r:"$wpf\PresentationFramework.dll" /r:"$wpf\WindowsBase.dll" /r:System.Xaml.dll /r:"$wpf\UIAutomationTypes.dll" /r:"$wpf\UIAutomationProvider.dll" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "$src\Core.cs" "$src\News.cs" "$src\Markets.cs" "$src\Tour.cs" "$src\Visuals.cs" "$src\Main.cs"
exit $LASTEXITCODE
