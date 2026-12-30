# Drives the real app like a user: waits for live prices, sets an alert, checks it fires, adds and removes a market, shrinks and restores.
param($Id='test')
$ErrorActionPreference='Stop'; Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$A=[Windows.Automation.AutomationElement]; $T=[Windows.Automation.TreeScope]; $cfg="$env:APPDATA\Tapelight.$Id\settings.json"
$bak = if (Test-Path $cfg) { [IO.File]::ReadAllText($cfg) }
$t0=Get-Date; $p=Start-Process "$PSScriptRoot\dist\Tapelight.exe" -ArgumentList "--profile",$Id -PassThru; $fail=0
function Ok($n,$c){ if($c){"PASS $n"}else{"FAIL $n"; $script:fail++} }
function All { $w.FindAll($T::Descendants,[Windows.Automation.Condition]::TrueCondition) | % { $_ } }
function El($re){ All | ? { try { $_.Current.Name -match $re } catch { $false } } | select -First 1 }
function Wait($s,$b){ $e=(Get-Date).AddSeconds($s); while((Get-Date) -lt $e){ $r=& $b; if($r){return $r}; Start-Sleep -Milliseconds 200 }; $null }
function Cfg { try { [IO.File]::ReadAllText($cfg) | ConvertFrom-Json } catch { $null } }
try {
 $w=Wait 10 { $x=$A::RootElement.FindFirst($T::Children,(New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty,$p.Id))); if($x -and $x.Current.ClassName -eq 'Window'){$x} }   # wait until WPF itself answers
 Ok 'window opens' $w
 $sk=Wait 10 { El '^Skip tutorial$' }; Ok 'tutorial opens on a first run' $sk; $sk.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Ok 'skipping is remembered' (Wait 3 { (Cfg).toured })
 $b=Wait 15 { El '^Bitcoin, [\d,]+\.\d' }; Ok "live Bitcoin price after $([int]((Get-Date)-$t0).TotalSeconds)s: $($b.Current.Name)" $b
 Ok 'feed reports live' (Wait 5 { El '^Live from Kraken' })
 Ok 'news loaded' (Wait 10 { El '^(High|Medium) impact, ' })
 $b.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
 $f=Wait 3 { El '^Alert price for Bitcoin' }; Ok 'row opens' $f
 $set=El '^Set alert$'; $f.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('abc'); $set.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 Ok 'bad price is explained' (Wait 2 { El '^Type a price such as' })
 $px=[double](($b.Current.Name -replace '^Bitcoin, ([\d,]+\.\d).*','$1') -replace ',',''); $n=@()
 foreach($d in -3,3,-900){ $v=[string]($px+$d); $n+=$px+$d; $f.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v); $set.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 150 }
 Ok "alerts saved around $px" ((Cfg).markets[0].alerts.Count -ge 1)
 $hit=Wait 45 { $a=@((Cfg).markets[0].alerts); if($a.Count -gt 0 -and $a.Count -lt 3){$a} }
 Ok "near alert fired and cleared, far alert kept ($($hit -join ', '))" ($hit -and ($hit -contains ($px-900)))
 (Wait 4 { El '^Add market$' }).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 $q=Wait 3 { El '^Search markets$' }; $r=Wait 15 { El '^USD/CHF' }; Start-Sleep -Milliseconds 1500; $q.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('usdjpy')
 Ok 'search finds USD/JPY' (Wait 4 { El '^USD/JPY' })
 Add-Type -AssemblyName System.Windows.Forms,Microsoft.VisualBasic; [Microsoft.VisualBasic.Interaction]::AppActivate($p.Id); $q.SetFocus(); Start-Sleep -Milliseconds 400
 if ($A::FocusedElement.Current.ProcessId -eq $p.Id) { [Windows.Forms.SendKeys]::SendWait('{ENTER}') } else { 'NOTE the window could not take keyboard focus' }
 Ok 'thin market is flagged' (Wait 10 { El '^USD/JPY, .*thinly traded' })
 # keyboard only: Tab must reach every kind of control, and Space must open a market
 [Microsoft.VisualBasic.Interaction]::AppActivate($p.Id); (El '^Settings$').SetFocus(); $seen=@(); 1..18 | % { [Windows.Forms.SendKeys]::SendWait('{TAB}'); Start-Sleep -Milliseconds 60; $c=$A::FocusedElement.Current; if($c.ProcessId -eq $p.Id){$seen+=$c.Name} }
 $seen=$seen -join '|'; Ok "Tab reaches the buttons, the news, markets and Add market" ($seen -match 'Shrink' -and $seen -match 'Close' -and $seen -match 'Next US release' -and $seen -match 'Ethereum, ' -and $seen -match 'Add market')
 $e=El '^Ethereum, '; $e.SetFocus(); [Windows.Forms.SendKeys]::SendWait(' '); Ok 'Space opens a market' (Wait 2 { El '^Alert price for Ethereum' })
 (El '^Shrink to the light strip').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 400; Ok 'shrinks' ($w.Current.BoundingRectangle.Height -lt 220)
 (El '^Show the full desk').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 400; Ok 'restores' ($w.Current.BoundingRectangle.Height -gt 370)
 $p2=Start-Process "$PSScriptRoot\dist\Tapelight.exe" -ArgumentList "--profile",$Id -PassThru; Ok 'second launch reuses the first' ($p2.WaitForExit(5000))
 Start-Sleep 4; $p.Refresh(); $c=$p.TotalProcessorTime.TotalSeconds; Start-Sleep 12; $p.Refresh(); $cpu=($p.TotalProcessorTime.TotalSeconds-$c)/12/[Environment]::ProcessorCount*100
 "Memory: private {0:n0} MB, working set {1:n0} MB. CPU {2:n2}%" -f ($p.PrivateMemorySize64/1MB),($p.WorkingSet64/1MB),$cpu
} catch {
 $script:fail++; "FAIL stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)"
 "running: $(-not $p.HasExited)"; if(!$p.HasExited){ "on screen: "+((All | % { try{$_.Current.Name}catch{} } | ? {$_}) -join '|') }
} finally { if(!$p.HasExited){$p.Kill(); $p.WaitForExit()}; if($bak){[IO.File]::WriteAllText($cfg,$bak)}elseif(Test-Path $cfg){Remove-Item $cfg} }
"tabbed through: $seen"; "$fail failed"; Get-Content "$env:APPDATA\Tapelight.$Id\log.txt" -ErrorAction SilentlyContinue | select -Last 5
