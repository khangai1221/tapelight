# Walks the first-run tutorial like a new user, then checks the platform choice, calculated prices, upgrade from an older version and data deletion.
$ErrorActionPreference='Stop'; Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$A=[Windows.Automation.AutomationElement]; $T=[Windows.Automation.TreeScope]; $dir="$env:APPDATA\Tapelight.tour"; $exe="$PSScriptRoot\dist\Tapelight.exe"; $fail=0; $inv=[Windows.Automation.InvokePattern]::Pattern; $tog=[Windows.Automation.TogglePattern]::Pattern
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
function Ok($n,$c){ if($c){"PASS $n"}else{"FAIL $n"; $script:fail++} }
function El($re){ $w.FindAll($T::Descendants,[Windows.Automation.Condition]::TrueCondition) | ? { try { $_.Current.Name -match $re } catch { $false } } | select -First 1 }
function Wait($s,$b){ $e=(Get-Date).AddSeconds($s); while((Get-Date) -lt $e){ $r=& $b; if($r){return $r}; Start-Sleep -Milliseconds 150 }; $null }
function Cfg { try { [IO.File]::ReadAllText("$dir\settings.json") | ConvertFrom-Json } catch { $null } }
function Open { $script:p=Start-Process $exe -ArgumentList '--profile','tour' -PassThru; $script:w=Wait 10 { $x=$A::RootElement.FindFirst($T::Children,(New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty,$p.Id))); if($x -and $x.Current.ClassName -eq 'Window'){$x} } }
function Num($re){ $n=(El $re).Current.Name; [double](($n -split ', ',2)[1] -replace ',','' -replace ' .*','') }
$run='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; $mine=(Get-ItemProperty $run).Tapelight
try {
 Open; Ok 'tutorial opens' (Wait 10 { El '^Welcome to Tapelight$' })
 (El '^Yahoo Finance$').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Ok 'platform is saved' (Wait 2 { (Cfg).platform -eq 'Yahoo Finance' })
 (El '^Next\. ').GetCurrentPattern($inv).Invoke(); $null=Wait 3 { El '^Pick your markets$' }
 (El '^Follow Solana$').GetCurrentPattern($tog).Toggle(); (El '^Follow Nvidia$').GetCurrentPattern($tog).Toggle(); $m=(Cfg).markets.symbol
 Ok "picking markets adds and removes ($($m.Count) followed)" ($m -contains 'SOL/USD' -and $m -notcontains 'NVDAx/USD' -and $m -contains 'AUD/CAD' -and $m -contains 'PAXG/USD')
 $want='The light strip','Next big US news','Trading hours','A market','The chart','Alerts','Open, move or remove','Add market','Connection','Settings','Shrink','Minimise and close',"You're ready"; $got=0
 foreach($name in $want){ (El '^Next\. ').GetCurrentPattern($inv).Invoke(); if(Wait 3 { El "^(Next|Finish)\. $([regex]::Escape($name))\." }){$got++}else{"  missing: $name"} }
 Ok "all $($want.Count) other steps appear in order" ($got -eq $want.Count)
 (El '^Finish\. ').GetCurrentPattern($inv).Invoke(); Ok 'finishing is remembered' (Wait 3 { (Cfg).toured })
 $null=Wait 15 { El '^AUD/CAD, 0\.\d' }; $null=Wait 5 { El '^S&P 500 fund, \d' }
 $x=Num '^AUD/CAD, '; $u=Num '^AUD/USD, '; $c=Num '^USD/CAD, '; Ok "AUD/CAD $x matches AUD/USD $u / USD/CAD inverse" ([math]::Abs($x-$u*$c) -lt 0.0003)
 Ok 'gold, S&P 500 and Solana are live' ((El '^Gold, \d') -and (El '^S&P 500 fund, \d') -and (El '^Solana, \d'))
 (El '^AUD/CAD, ').GetCurrentPattern($tog).Toggle(); $go=Wait 3 { El '^Open in Yahoo Finance$' }
 $all=$w.FindAll($T::Descendants,(New-Object Windows.Automation.PropertyCondition($A::NameProperty,'Open in Yahoo Finance'))) | ? { -not $_.Current.IsOffscreen } | select -First 1; $all.GetCurrentPattern($inv).Invoke()
 Ok 'Open in goes to the right page' (Wait 3 { (Test-Path "$dir\opened.txt") -and (Get-Content "$dir\opened.txt" -Tail 1) -eq 'https://finance.yahoo.com/quote/AUDCAD%3DX' -or (Get-Content "$dir\opened.txt" -Tail 1 -ea 0) -eq 'https://finance.yahoo.com/quote/AUDCAD=X' })
 $p.Kill(); $p.WaitForExit()
 Open; Start-Sleep 2; Ok 'tutorial does not come back' (-not (El '^Skip tutorial$')); $p.Kill(); $p.WaitForExit()
 [IO.File]::WriteAllText("$dir\settings.json",'{"markets":[{"symbol":"PAXG/USD","rest":"PAXGUSD","decimals":2,"alerts":[1.5]}],"onTop":false,"sound":true,"newsAlerts":false,"compact":true,"left":null,"top":null,"height":640}')
 Open; $sk=Wait 10 { El '^Skip tutorial$' }; Ok 'an older desk gets the tutorial' $sk; $sk.GetCurrentPattern($inv).Invoke(); Start-Sleep -Milliseconds 400; $k=Cfg
 Ok 'an older desk keeps its order, alerts and choices, and gains markets' ($k.markets[0].symbol -eq 'PAXG/USD' -and $k.markets[0].alerts[0] -eq 1.5 -and $k.markets.Count -eq 10 -and -not $k.onTop -and -not $k.newsAlerts -and $k.compact)
 (El '^Settings$').GetCurrentPattern($inv).Invoke(); foreach($d in 'Terms','Privacy'){ (Wait 3 { El "^$d$" }).GetCurrentPattern($inv).Invoke(); Ok "$d opens" (Wait 3 { El '^Last updated' }); (El '^Done$').GetCurrentPattern($inv).Invoke(); Start-Sleep -Milliseconds 200 }
 (El '^Delete my data$').GetCurrentPattern($inv).Invoke(); (Wait 3 { El '^Keep my data$' }).GetCurrentPattern($inv).Invoke(); Ok 'Keep my data keeps it' (Test-Path "$dir\settings.json")
 (El '^Delete my data$').GetCurrentPattern($inv).Invoke(); (Wait 3 { El '^Delete and close$' }).GetCurrentPattern($inv).Invoke(); Ok 'deleting removes everything and closes' ($p.WaitForExit(5000) -and -not (Test-Path $dir))
 Ok 'your own startup setting is untouched' ((Get-ItemProperty $run).Tapelight -eq $mine)
} finally { if(!$p.HasExited){$p.Kill(); $p.WaitForExit()} }
"$fail failed"
