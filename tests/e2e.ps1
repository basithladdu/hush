# Drives the real hush.exe on a Windows desktop: types into it, clicks it, and checks what comes out.
param([string]$Part = 'all', [string]$Exe = "$PSScriptRoot\..\out\hush.exe", [string]$Shots = "$PSScriptRoot\..\shots")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public static class U{[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr w);[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();[DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string c,string t);[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr w,uint m,IntPtr a,IntPtr b);[DllImport("user32.dll")]public static extern bool SystemParametersInfo(uint a,uint b,IntPtr c,uint d);}'
[void][U]::SetProcessDPIAware()
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force $Shots | Out-Null
$Shots = (Resolve-Path $Shots).Path
$work = Join-Path $env:TEMP ("hush test " + [guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory $work | Out-Null
$script:failed = 0

function Check($name, $ok, $detail) {
    if ($ok) { Write-Host "ok    $name" } else { $script:failed++; Write-Host "FAIL  $name   $detail" }
}
function Start-Hush($arguments) {
    $info = New-Object Diagnostics.ProcessStartInfo $Exe, $arguments
    $info.UseShellExecute = $false; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.WorkingDirectory = $work
    $p = [Diagnostics.Process]::Start($info)
    $p | Add-Member Out $p.StandardOutput.ReadToEndAsync()
    $p | Add-Member Err $p.StandardError.ReadToEndAsync()
    $p
}
function Find($p, $name, $type) {
    $byId = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $p.Id
    $byName = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
    $byType = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::$type)
    $both = New-Object Windows.Automation.AndCondition $byName, $byType
    foreach ($w in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $byId)) {
        $e = $w.FindFirst('Descendants', $both)
        if ($e) { return $e }
    }
}
function Wait-Find($p, $name, $type) {
    for ($i = 0; $i -lt 100; $i++) {
        $e = Find $p $name $type
        if ($e) { return $e }
        if ($p.HasExited) { throw "hush ended early: $($p.Err.Result)" }
        Start-Sleep -Milliseconds 100
    }
    throw "no $name on screen"
}
function Open($p, $field) {
    $e = Wait-Find $p $field 'Edit'
    Start-Sleep -Milliseconds 1200
    [void][U]::SetForegroundWindow($p.MainWindowHandle)
    $e.SetFocus()
    Start-Sleep -Milliseconds 100
}
function Press($keys) { [Windows.Forms.SendKeys]::SendWait($keys); Start-Sleep -Milliseconds 80 }
function Click($p, $name) { (Wait-Find $p $name 'Button').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 150 }
function End($p, $seconds = 15) { if (-not $p.WaitForExit($seconds * 1000)) { $p.Kill(); throw 'hush did not end' }; $p.WaitForExit() }
function Shot($name) {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
    $g = [Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose()
    $bmp.Save("$Shots\$name.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $bmp.Dispose()
}
function Film($name, $seconds) {
    $clock = [Diagnostics.Stopwatch]::StartNew(); $i = 0
    while ($clock.Elapsed.TotalSeconds -lt $seconds) { Shot ("{0}-{1:d3}-{2:d5}" -f $name, $i++, [int]$clock.ElapsedMilliseconds) }
}
function Theme($light) {
    $k = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
    if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }
    Set-ItemProperty $k AppsUseLightTheme $light -Type DWord
}

if ($Part -ne 'pictures') {
Set-Content "$work\show.ps1" '[Console]::Out.Write("len=" + $env:HUSH_A.Length + " b=" + $env:HUSH_B); exit 7'
Set-Content "$work\echo.cmd" "@echo off`r`n:next`r`nif `"%~1`"==`"`" exit /b 3`r`necho [%1]`r`nshift`r`ngoto next"

# run: two keys, Enter moves on and then submits, the exit status is the command's own
$p = Start-Hush 'run HUSH_A "HUSH_B:test mode" --reason "Run the billing tests" -- powershell -NoProfile -File show.ps1'
Open $p 'HUSH_A'; Press 'sk-secret-123'; Shot 'typing'; Press '{ENTER}'; Press 'two'; Press '{ENTER}'; End $p
Check 'run gives the command the values' ($p.Out.Result -eq 'len=13 b=two') $p.Out.Result
Check 'run returns the exit status of the command' ($p.ExitCode -eq 7) $p.ExitCode
Check 'run never prints the value' (-not ($p.Out.Result + $p.Err.Result).Contains('sk-secret')) $p.Err.Result

# batch files, and arguments cmd.exe would otherwise expand or run
$p = Start-Hush 'run HUSH_A -- .\echo "a b" "%USERNAME%" "x&echo hacked" "c:\dir\\"'
Open $p 'HUSH_A'; Press 'x{ENTER}'; End $p
$want = '["a b"]', '["%USERNAME%"]', '["x&echo hacked"]', '["c:\dir\\"]' -join "`r`n"
Check 'a .cmd file starts and gets its arguments untouched' ($p.Out.Result.Trim() -eq $want -and $p.ExitCode -eq 3) "$($p.ExitCode) $($p.Out.Result)"

$p = Start-Hush 'run HUSH_A -- npm --version'
Open $p 'HUSH_A'; Press 'x{ENTER}'; End $p 60
Check 'npm runs' ($p.ExitCode -eq 0 -and $p.Out.Result -match '^\d+\.') "$($p.ExitCode) $($p.Out.Result) $($p.Err.Result)"

$p = Start-Hush 'run HUSH_A -- no-such-program'; End $p
Check 'a missing command ends with 127, before asking' ($p.ExitCode -eq 127) "$($p.ExitCode) $($p.Err.Result)"

# cancel, close, time out, bad usage
$p = Start-Hush 'run HUSH_A -- cmd /c echo ran'
Open $p 'HUSH_A'; Press 'x'; Press '{ESC}'; End $p
Check 'Esc cancels and the command never runs' ($p.ExitCode -eq 1 -and $p.Out.Result -eq '' -and $p.Err.Result -match 'canceled') "$($p.ExitCode) $($p.Out.Result)"
$p = Start-Hush 'get HUSH_A'
Open $p 'HUSH_A'; Click $p 'Cancel'; End $p
Check 'the X cancels' ($p.ExitCode -eq 1) $p.ExitCode
$p = Start-Hush 'get HUSH_A --timeout 2'; End $p
Check 'time out ends with 124' ($p.ExitCode -eq 124) "$($p.ExitCode) $($p.Err.Result)"
foreach ($bad in 'run HUSH_A', 'get', 'get 1BAD', 'get A a', 'get A --nope', 'zzz A', 'write no\such\folder\.env A', 'write . A') {
    $p = Start-Hush $bad; End $p
    Check "usage error: $bad" ($p.ExitCode -eq 2) $p.ExitCode
}

# write: keeps other lines, replaces the key, only this user can read it
[IO.File]::WriteAllText("$work\.env", "# mine`r`nHUSH_A=old`r`nKEEP=1", [Text.Encoding]::UTF8)
$p = Start-Hush 'write .env HUSH_A HUSH_B'
Open $p 'HUSH_A'; Press 'a"b$c{ENTER}'; Press 'new{ENTER}'; End $p
$got = [IO.File]::ReadAllText("$work\.env")
Check 'write merges into the .env file' ($got -eq "# mine`r`nHUSH_A=`"a\`"b\`$c`"`r`nKEEP=1`r`nHUSH_B=`"new`"`r`n") $got
Check 'write keeps the UTF-8 BOM' ([BitConverter]::ToString([IO.File]::ReadAllBytes("$work\.env"), 0, 3) -eq 'EF-BB-BF')
$rules = (Get-Acl "$work\.env").Access | ForEach-Object { $_.IdentityReference.Value }
Check 'only this user and SYSTEM can open it' (@($rules).Count -eq 2 -and $rules -contains 'NT AUTHORITY\SYSTEM') ($rules -join ', ')
Check 'no temporary file is left' (@(Get-ChildItem $work -Filter '*.hush-*' -Force).Count -eq 0)

[IO.File]::WriteAllText("$work\.env", "OTHER='one`nHUSH_A=inside`ntwo'`r`nexport`tHUSH_A = 'x#y'  # keep`nHUSH_A=last")
$p = Start-Hush 'write .env HUSH_A'
Open $p 'HUSH_A'; Press 'new{ENTER}'; End $p
$got = [IO.File]::ReadAllText("$work\.env")
Check 'write updates every assignment and keeps comments and line endings' ($got -ceq "OTHER='one`nHUSH_A=inside`ntwo'`r`nexport`tHUSH_A = `"new`"  # keep`nHUSH_A=`"new`"") $got

[IO.File]::WriteAllText("$work\.env", "# caf$([char]0xE9)`nHUSH_A=a#b c # keep`n", [Text.Encoding]::Default)
$p = Start-Hush 'write .env HUSH_A'
Open $p 'HUSH_A'; Press 'new{ENTER}'; End $p
$got = [IO.File]::ReadAllText("$work\.env", [Text.Encoding]::Default)
Check 'write leaves an old Windows encoding alone and no part of the old value' ($got -ceq "# caf$([char]0xE9)`nHUSH_A=`"new`" # keep`n") $got

# paste a key file with several lines, look at it, remember it, use it again
[Windows.Forms.Clipboard]::SetText("-----BEGIN-----`r`nabc`r`n-----END-----`r`n")
$p = Start-Hush 'get HUSH_PEM --format json'
Open $p 'HUSH_PEM'; Press '^v'; Click $p 'Show'; Start-Sleep -Milliseconds 600; Shot 'revealed'
(Wait-Find $p 'Remember on this PC' 'CheckBox').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
Click $p 'Hand it over'; End $p
$pem = "-----BEGIN-----`nabc`n-----END-----"
Check 'a pasted key file keeps every line' (($p.Out.Result | ConvertFrom-Json).HUSH_PEM -eq $pem) $p.Out.Result
$p = Start-Hush 'get HUSH_PEM --format json --character dog'
Open $p 'HUSH_PEM'; Click $p 'Use the remembered value'; Shot 'remembered-dog'; Press '{ENTER}'; End $p
Check 'a remembered value comes back' (($p.Out.Result | ConvertFrom-Json).HUSH_PEM -eq $pem) $p.Out.Result
cmdkey /delete:hush:HUSH_PEM | Out-Null

# stopping hush stops the command
$p = Start-Hush 'run HUSH_A -- ping -n 60 127.0.0.1'
Open $p 'HUSH_A'; Press 'x{ENTER}'; Start-Sleep 3
$before = @(Get-Process ping -ErrorAction SilentlyContinue).Count; $p.Kill(); Start-Sleep 1
Check 'stopping hush stops the command' ($before -eq 1 -and @(Get-Process ping -ErrorAction SilentlyContinue).Count -eq 0) $before

# the way a coding agent runs it: the skill folder, from Git Bash, by its full path
$skill = "$work\.claude\skills\hush"
New-Item -ItemType Directory $skill | Out-Null
Copy-Item $Exe $skill
function Start-Agent($line) {
    [IO.File]::WriteAllText("$work\agent.sh", "`"$skill/hush.exe`" $line`n")
    $info = New-Object Diagnostics.ProcessStartInfo 'C:\Program Files\Git\bin\bash.exe', 'agent.sh'
    $info.UseShellExecute = $false; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true; $info.WorkingDirectory = $work
    $p = [Diagnostics.Process]::Start($info)
    $p | Add-Member Out $p.StandardOutput.ReadToEndAsync()
    $p | Add-Member Err $p.StandardError.ReadToEndAsync()
    for ($i = 0; $i -lt 100 -and -not ($note = Get-Process hush -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    $p | Add-Member Note $note
    $p
}
$p = Start-Agent "run HUSH_A --timeout 60 -- node -e 'console.log(process.env.HUSH_A.length, process.argv[1])' 'two words'"
Open $p.Note 'HUSH_A'; Press 'sk-secret-123{ENTER}'; End $p
Check 'agent: the command gets the value' ($p.Out.Result.Trim() -eq '13 two words' -and $p.ExitCode -eq 0) "$($p.ExitCode) $($p.Out.Result) $($p.Err.Result)"
Check 'agent: the value is not in the output' (-not ($p.Out.Result + $p.Err.Result).Contains('sk-secret')) $p.Err.Result
$p = Start-Agent 'run HUSH_A -- npm --version'
Open $p.Note 'HUSH_A'; Press 'x{ENTER}'; End $p 60
Check 'agent: npm runs' ($p.ExitCode -eq 0 -and $p.Out.Result -match '^\d+\.') "$($p.ExitCode) $($p.Out.Result) $($p.Err.Result)"
$p = Start-Agent 'run HUSH_A -- npm --version'
Open $p.Note 'HUSH_A'; Press '{ESC}'; End $p
Check 'agent: cancel ends with 1' ($p.ExitCode -eq 1 -and $p.Out.Result -eq '') "$($p.ExitCode) $($p.Out.Result)"
$p = Start-Agent 'run HUSH_A --timeout 2 -- npm --version'; End $p
Check 'agent: time out ends with 124' ($p.ExitCode -eq 124) $p.ExitCode

# another window has the keyboard: the note takes it, and says so when it loses it again
Start-Process notepad; Start-Sleep 3
$other = Get-Process notepad | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
[void][U]::SetForegroundWindow($other.MainWindowHandle); Start-Sleep -Milliseconds 300
Check 'the other window is in front first' ([U]::GetForegroundWindow() -eq $other.MainWindowHandle)
$p = Start-Hush 'get HUSH_A'
[void](Wait-Find $p 'HUSH_A' 'Edit'); Start-Sleep -Milliseconds 1200; $p.Refresh()
Check 'the note takes the keyboard' ([U]::GetForegroundWindow() -eq $p.MainWindowHandle)
[void][U]::SetForegroundWindow($other.MainWindowHandle); Start-Sleep -Milliseconds 300; Shot 'not-listening'
Check 'the note says when typing goes elsewhere' ($null -ne (Find $p 'Click this note before you type' 'Text'))
Open $p 'HUSH_A'; Press 'abc{ENTER}'; End $p
Check 'and works again once clicked' ($p.ExitCode -eq 0 -and $p.Out.Result -match 'abc') $p.Out.Result
Stop-Process -Id $other.Id -Force

# whatever was being typed when the note came up is not part of the key
$p = Start-Hush 'get HUSH_A'
[void](Wait-Find $p 'HUSH_A' 'Edit'); [Windows.Forms.SendKeys]::SendWait('zz {ENTER}')
Open $p 'HUSH_A'; Press 'abc{ENTER}'; End $p
Check 'stray typing stays out of the key' ($p.ExitCode -eq 0 -and $p.Out.Result -eq "HUSH_A=`"abc`"`n") $p.Out.Result

# install, from the command line and from a double-click
$env:CLAUDE_CONFIG_DIR = "$work\config one"
$p = Start-Hush 'install'; End $p
$there = "$env:CLAUDE_CONFIG_DIR\skills\hush"
Check 'install puts the program and its skill in place' ($p.ExitCode -eq 0 -and (Get-FileHash "$there\hush.exe").Hash -eq (Get-FileHash $Exe).Hash -and @(Get-Content "$there\SKILL.md" -TotalCount 2)[1] -eq 'name: hush') $p.Err.Result
$p = Start-Hush 'install'; End $p
Check 'installing again is fine' ($p.ExitCode -eq 0) $p.Err.Result
$env:CLAUDE_CONFIG_DIR = "$work\config two"
$p = Start-Process $Exe -PassThru; $null = $p.Handle
Open $p 'ANY_KEY'; Shot 'welcome'; Click $p 'Send the dog'; Start-Sleep 1; Shot 'welcome-dog'; Open $p 'ANY_KEY'; Press 'pretend{ENTER}'
[void](Wait-Find $p 'Got it' 'Button'); Start-Sleep -Milliseconds 800; Shot 'installed'; Press '{ENTER}'; End $p
Check 'a double-click offers the same install' ($p.ExitCode -eq 0 -and (Test-Path "$env:CLAUDE_CONFIG_DIR\skills\hush\hush.exe"))
Check 'it keeps the chosen character' ((Get-Content "$env:CLAUDE_CONFIG_DIR\skills\hush\character.txt") -eq 'dog')
$p = Start-Hush 'demo'; Open $p 'OPENAI_API_KEY'; Shot 'chosen'; Press '{ESC}'; End $p
$p = Start-Process $Exe -PassThru; $null = $p.Handle
Open $p 'ANY_KEY'; Press '{ESC}'; End $p
Check 'a double-click can be canceled' ($p.ExitCode -eq 1) $p.ExitCode
Remove-Item Env:CLAUDE_CONFIG_DIR

# a wrong key gets a word of doubt, and still goes through; a link leads to the right page
$p = Start-Hush 'get ANTHROPIC_API_KEY'
Open $p 'ANTHROPIC_API_KEY'; Press 'sk-a'
Check 'a key that may still fit is left alone' ($null -eq (Find $p 'ANTHROPIC_API_KEY  usually starts with sk-ant-' 'Text'))
Press 'bc'; Shot 'wrong-key'
Check 'a wrong key gets a hint' ($null -ne (Find $p 'ANTHROPIC_API_KEY  usually starts with sk-ant-' 'Text'))
Click $p 'Get a key for ANTHROPIC_API_KEY'; Start-Sleep 6; Shot 'fetching'
Check 'a browser opens to get the key' (@(Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue).Count -gt 0)
Open $p 'ANTHROPIC_API_KEY'; Press '{ENTER}'; End $p
Check 'and it is handed over anyway' ($p.ExitCode -eq 0 -and $p.Out.Result -match 'sk-abc') $p.Out.Result
Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Stop-Process -Force

# waiting is quiet
$p = Start-Hush 'get HUSH_A'
Open $p 'HUSH_A'; Start-Sleep 2; $p.Refresh(); $cpu = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 10; $p.Refresh()
$used = ($p.TotalProcessorTime.TotalSeconds - $cpu) * 10
Write-Host ("waiting uses {0:n1}% of one core" -f $used)
Check 'waiting uses little processor time' ($used -lt 25) $used
Press '{ESC}'; End $p

}
if ($Part -ne 'checks') {
# The test machine has animations switched off, which hush respects: see that first, then switch them on.
$long = 'demo --reason "Run the billing tests against the sandbox" --character'
(New-Object -ComObject Shell.Application).MinimizeAll()
# GitHub's machines greet you with a paging file notice. Close it, so it isn't in the pictures.
[void][U]::PostMessage([U]::FindWindow([NullString]::Value, 'System Properties'), 0x10, [IntPtr]::Zero, [IntPtr]::Zero)
$p = Start-Hush "$long raccoon"; Open $p 'OPENAI_API_KEY'; Shot 'still'; Press '{ESC}'; End $p
[void][U]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3)
foreach ($who in 'raccoon', 'dog') {
    Theme 1
    $p = Start-Hush "$long $who"; Film "$who-1in" 2.6
    Open $p 'OPENAI_API_KEY'; Shot "$who-light"
    foreach ($c in 's', 'k', '-', 'a', 'b', 'c', '1', '2') { [Windows.Forms.SendKeys]::SendWait($c); Film "$who-2type$c" 0.1 }
    Shot "$who-covers"; Film "$who-3wait" 2.6
    Press '{ENTER}'; Press 'sk_test_9'; Film "$who-4second" 0.4; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Film "$who-5out" 2.2; End $p
    Theme 0
    $p = Start-Hush "$long $who"; Open $p 'OPENAI_API_KEY'; Start-Sleep 1; Shot "$who-dark"; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Film "$who-no" 1.8; End $p
    Theme 1
}
$p = Start-Hush "$long none"; Open $p 'OPENAI_API_KEY'; Shot 'none'; Press '{ESC}'; End $p
$p = Start-Hush 'demo A B C D E F G H I J --character dog'; Open $p 'A'; Start-Sleep 1; Shot 'ten-keys'; Press '{ESC}'; End $p
}

Remove-Item $work -Recurse -Force
Write-Host "$script:failed failed"
exit $script:failed
