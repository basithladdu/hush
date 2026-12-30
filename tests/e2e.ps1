# Drives the real hush.exe on a Windows desktop: types into it, clicks it, and checks what comes out.
param([string]$Part = 'all', [string]$Exe = "$PSScriptRoot\..\out\hush.exe", [string]$Shots = "$PSScriptRoot\..\shots")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public static class U{[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr w);[DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);[DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr w);[DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);[DllImport("user32.dll")]public static extern void mouse_event(uint f,int x,int y,int d,IntPtr e);[DllImport("user32.dll")]public static extern int GetSystemMetrics(int i);[DllImport("advapi32.dll",EntryPoint="CredDeleteW",CharSet=CharSet.Unicode)]public static extern bool CredDelete(string t,int k,int f);[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();[DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string c,string t);[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr w,uint m,IntPtr a,IntPtr b);[DllImport("user32.dll")]public static extern bool SystemParametersInfo(uint a,uint b,IntPtr c,uint d);}'
[void][U]::SetThreadDpiAwarenessContext([IntPtr]-4)
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force $Shots | Out-Null
$Shots = (Resolve-Path $Shots).Path
$work = Join-Path $env:TEMP ("hush test " + [guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory $work | Out-Null
$script:failed = 0

function Check($name, $ok, $detail) {
    if ($ok) { Write-Host "ok    $name" } else { $script:failed++; Write-Host "FAIL  $name   $detail" }
}
function Start-Hush($arguments, [switch]$Kept) {
    if (-not $Kept) { Forget }
    $info = New-Object Diagnostics.ProcessStartInfo $Exe, $arguments
    $info.UseShellExecute = $false; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.WorkingDirectory = $work
    $p = [Diagnostics.Process]::Start($info)
    $p | Add-Member Out $p.StandardOutput.ReadToEndAsync()
    $p | Add-Member Err $p.StandardError.ReadToEndAsync()
    $p
}
# Keys kept by an earlier check would come back filled in.
function Forget { foreach ($line in & $Exe list) { $project, $name = $line -split "`t"; [void][U]::CredDelete("hush:$project/$name", 1, 0) } }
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
    $b = New-Object Drawing.Rectangle 0, 0, ([U]::GetSystemMetrics(0)), ([U]::GetSystemMetrics(1))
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

if ($Part -in 'checks', 'all') {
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
Click $p 'Hand it over'; End $p
$pem = "-----BEGIN-----`nabc`n-----END-----"
Check 'a pasted key file keeps every line' (($p.Out.Result | ConvertFrom-Json).HUSH_PEM -eq $pem) $p.Out.Result
# keys are kept per project, come back filled in, and wait for Enter
Check 'printed values are never kept' (-not (& $Exe list)) (& $Exe list)
[IO.File]::WriteAllText("$work\len.ps1", '[Console]::Out.Write($env:HUSH_PEM.Replace("`n", "|") + " " + $env:HUSH_B)')
$run = 'run HUSH_PEM HUSH_B --project one --character dog -- powershell -NoProfile -File len.ps1'
$p = Start-Hush $run
Open $p 'HUSH_PEM'; Press '^v{ENTER}'; Press 'bee{ENTER}'; End $p
$list = (& $Exe list) -join ','
Check 'both keys are kept' ($list -eq "one`tHUSH_B,one`tHUSH_PEM") $list
$p = Start-Hush $run -Kept
Open $p 'HUSH_PEM'; Shot 'kept-dog'; Press '{ENTER}'; End $p
Check 'Enter alone hands over kept keys, every line of them' ($p.Out.Result -eq '-----BEGIN-----|abc|-----END----- bee') $p.Out.Result
$p = Start-Hush $run -Kept
Open $p 'HUSH_B'; Press 'new{ENTER}'; End $p
Check 'typing replaces a kept key' ($p.Out.Result -eq '-----BEGIN-----|abc|-----END----- new') $p.Out.Result
$p = Start-Hush $run.Replace('one', 'two') -Kept
Open $p 'HUSH_PEM'; Click $p 'Use the one from one'; Open $p 'HUSH_B'; Press 'x'; Shot 'other-project'
(Wait-Find $p 'Keep' 'CheckBox').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
Press '{ENTER}'; End $p
$list = (& $Exe list) -join ','
Check 'another project is offered the key, and keeps nothing when told not to' ($p.Out.Result -eq '-----BEGIN-----|abc|-----END----- x' -and $list -notmatch 'two') "$($p.Out.Result) $list"
$p = Start-Hush 'get HUSH_B --project one' -Kept
Open $p 'HUSH_B'; Press 'typed{ENTER}'; End $p
Check 'a kept key is never offered to be printed' ($p.Out.Result -eq "HUSH_B=`"typed`"`n") $p.Out.Result

# Cloudflare: the real wrangler, talking to a stand-in for Cloudflare
New-Item -ItemType Directory "$work\site\src" | Out-Null
[IO.File]::WriteAllText("$work\site\wrangler.toml", "name = `"my-worker`"`ncompatibility_date = `"2026-01-01`"`n")
[IO.File]::WriteAllText("$work\site\api.js", 'const fs=require("fs");require("http").createServer((q,r)=>{let b="";q.on("data",d=>b+=d);q.on("end",()=>{fs.appendFileSync("api.log",q.method+" "+q.url+" "+b+"\n");r.setHeader("content-type","application/json");r.end(JSON.stringify({success:true,errors:[],messages:[],result:q.method=="GET"?{bindings:[]}:{}}))})}).listen(8799)')
Push-Location "$work\site"; cmd /c "npm init -y >nul 2>&1 & npm install --ignore-scripts wrangler@4.177.0 >nul 2>&1"; Pop-Location
$api = Start-Process node 'api.js' -WorkingDirectory "$work\site" -PassThru -WindowStyle Hidden
$env:CLOUDFLARE_API_BASE_URL = 'http://127.0.0.1:8799'; $env:CLOUDFLARE_API_TOKEN = 'pretend'; $env:CLOUDFLARE_ACCOUNT_ID = 'pretend'; $env:WRANGLER_SEND_METRICS = 'false'
$root = $work; $work = "$root\site"
chcp 65001 | Out-Null
$p = Start-Hush 'cloudflare HUSH_A HUSH_B --reason "Let the site send email"'
Open $p 'HUSH_A'; Shot 'cloudflare'; Press 'sk-secret-123{ENTER}'; Press 'two{ENTER}'; End $p 90
$work = $root
$log = [IO.File]::ReadAllText("$work\site\api.log")
Check 'cloudflare gets both secrets for the right Worker' ($p.ExitCode -eq 0 -and $log -match 'my-worker' -and $log -match 'sk-secret-123' -and $log -match '"two"') "$($p.ExitCode) $($p.Out.Result) $($p.Err.Result) $log"
Check 'and nobody else sees them' (-not ($p.Out.Result + $p.Err.Result).Contains('sk-secret')) $p.Out.Result
Stop-Process -Id $api.Id -Force
Remove-Item Env:CLOUDFLARE_API_BASE_URL, Env:CLOUDFLARE_API_TOKEN, Env:CLOUDFLARE_ACCOUNT_ID, Env:WRANGLER_SEND_METRICS

# two agents ask at once: one note after the other
$p = Start-Hush 'get HUSH_A'; [void](Wait-Find $p 'HUSH_A' 'Edit')
$q = Start-Hush 'get HUSH_B'; Start-Sleep 3
Check 'the second note waits for the first' ($null -eq (Find $q 'HUSH_B' 'Edit') -and -not $q.HasExited)
Open $p 'HUSH_A'; Press '1{ENTER}'; End $p; Open $q 'HUSH_B'; Press '2{ENTER}'; End $q
Check 'and then gets its turn' ($p.Out.Result -match '1' -and $q.Out.Result -match '2') "$($p.Out.Result) $($q.Out.Result)"

# the window of kept keys
Forget
$p = Start-Process $Exe 'keys' -PassThru; $null = $p.Handle
[void](Wait-Find $p 'Project' 'Edit'); Start-Sleep 1; [void][U]::SetForegroundWindow($p.MainWindowHandle)
(Wait-Find $p 'Project' 'Edit').SetFocus(); Press 'shop'; Press '{TAB}HUSH_C'; Press '{TAB}see{ENTER}'
[Windows.Forms.Clipboard]::SetText("# mine`r`nHUSH_D=`"d d`" # note`r`nexport HUSH_E=e#e`r`nEMPTY=`r`n")
Click $p 'Add a copied .env'; Start-Sleep -Milliseconds 500; Shot 'keys'
$list = (& $Exe list) -join ','
Check 'the window keeps one key and a whole .env' ($list -eq "shop`tHUSH_C,shop`tHUSH_D,shop`tHUSH_E") $list
Click $p 'Delete HUSH_C of shop'; $still = (& $Exe list) -join ','; Click $p 'Delete HUSH_C of shop'
Check 'it deletes a key only when asked twice' ($still -match 'HUSH_C' -and ((& $Exe list) -join ',') -notmatch 'HUSH_C') $still
[void]$p.CloseMainWindow(); End $p
$p = Start-Hush 'run HUSH_D HUSH_E --project shop -- cmd /c "echo %HUSH_D%-%HUSH_E%"' -Kept
Open $p 'HUSH_D'; Press '{ENTER}'; End $p
Check 'and those keys work' ($p.Out.Result.Trim() -eq 'd d-e#e') $p.Out.Result
Forget

# the guard in Claude Code
function Hook($call) {
    $json = $call | ConvertTo-Json -Compress -Depth 9
    $out = $json | & $Exe hook
    if ($out) { $out | ConvertFrom-Json }
}
$r = Hook @{ hook_event_name = 'SessionStart'; source = 'startup' }
Check 'every session is told about hush' ($r.hookSpecificOutput.additionalContext -match 'hush.exe" run')
foreach ($bad in 'npx wrangler secret put API_KEY', 'cd x && wrangler secret put A --env b', 'gh secret set TOKEN', 'vercel env add KEY production', '$k = Read-Host "Paste the key" -AsSecureString', 'read -rsp "Key: " K') {
    Check "turned back: $bad" ((Hook @{ hook_event_name = 'PreToolUse'; tool_name = 'Bash'; tool_input = @{ command = $bad } }).hookSpecificOutput.permissionDecision -eq 'deny')
}
foreach ($good in 'npm test', 'wrangler deploy', 'echo x | npx wrangler secret put A', 'wrangler secret list', 'gh secret set A --body "$A"', 'read -r line', '"C:/x/hush.exe" run A -- bash -c "wrangler secret put A"') {
    Check "left alone: $good" ($null -eq (Hook @{ hook_event_name = 'PreToolUse'; tool_name = 'Bash'; tool_input = @{ command = $good } }))
}
Check 'a question for a key is turned back' ((Hook @{ hook_event_name = 'PreToolUse'; tool_name = 'AskUserQuestion'; tool_input = @{ questions = @(@{ question = 'Can you paste your Stripe API key?'; options = @() }) } }).hookSpecificOutput.permissionDecision -eq 'deny')
Check 'asking in the chat is turned back' ((Hook @{ hook_event_name = 'Stop'; stop_hook_active = $false; last_assistant_message = 'Please paste your Resend API key here.' }).decision -eq 'block')
Check 'but only once' ($null -eq (Hook @{ hook_event_name = 'Stop'; stop_hook_active = $true; last_assistant_message = 'Please paste your Resend API key here.' }))
Check 'other messages pass' ($null -eq (Hook @{ hook_event_name = 'Stop'; stop_hook_active = $false; last_assistant_message = 'Done. The tests pass and the API key is read from the environment.' }))
Check 'nonsense does no harm' ($null -eq (cmd /c "echo nonsense| `"$Exe`" hook 2>nul") -and $LASTEXITCODE -eq 0)
$settings = (& $Exe hooks) -join "`n" | ConvertFrom-Json
Check 'the settings point at this program' ($settings.hooks.PreToolUse[0].hooks[0].command -eq $Exe.Replace('\', '/') -and $settings.hooks.PreToolUse[0].hooks[0].args[0] -eq 'hook') $settings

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
Check 'the kept keys are in the Start menu' (Test-Path "$([Environment]::GetFolderPath('Programs'))\Hush keys.lnk")
$p = Start-Process "$env:CLAUDE_CONFIG_DIR\skills\hush\hush.exe" -PassThru; $null = $p.Handle
[void](Wait-Find $p 'Project' 'Edit'); [void]$p.CloseMainWindow(); End $p
Check 'the installed copy opens the kept keys' ($p.ExitCode -eq 0)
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
if ($Part -in 'pictures', 'all') {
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

# A low screen with large scaling, after tests/screen.ps1: everything stays on it and the mouse hits what it points at.
if ($Part -eq 'scaled') {
$wide = [U]::GetSystemMetrics(0); $tall = [U]::GetSystemMetrics(1)
function Inside($e) { $r = $e.Current.BoundingRectangle; $r.Left -ge 0 -and $r.Top -ge 0 -and $r.Right -le $wide -and $r.Bottom -le $tall }
function Point-Click($e) {
    $r = $e.Current.BoundingRectangle
    [void][U]::SetCursorPos([int]($r.Left + $r.Width / 2), [int]($r.Top + $r.Height / 2)); Start-Sleep -Milliseconds 100
    [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 300
}
(New-Object -ComObject Shell.Application).MinimizeAll()
[void][U]::PostMessage([U]::FindWindow([NullString]::Value, 'System Properties'), 0x10, [IntPtr]::Zero, [IntPtr]::Zero)
$reason = 'Run the billing tests against the sandbox, send one real email through the mail service, then put the new version of the site online and check that every page still loads for people who are signed in'
$p = Start-Hush 'get HUSH_A HUSH_B'; Open $p 'HUSH_A'; $p.Refresh()
$scale = [U]::GetDpiForWindow($p.MainWindowHandle) / 96
Write-Host "the note is drawn at $($scale * 100)%"
Check 'the note is drawn at the scale of the screen' ($scale -gt 1) $scale
$give = Wait-Find $p 'Hand it over' 'Button'; Shot 'scaled'
Check 'the whole note is on the screen' ((Inside $give) -and (Inside (Wait-Find $p 'Cancel' 'Button'))) $give.Current.BoundingRectangle
Press '1'; Point-Click (Wait-Find $p 'HUSH_B' 'Edit'); Press '2'; Point-Click $give; End $p
Check 'the mouse hits the fields and the button' ($p.ExitCode -eq 0 -and $p.Out.Result -eq "HUSH_A=`"1`"`nHUSH_B=`"2`"`n") $p.Out.Result
$p = Start-Hush "demo A B C D E F G H --reason `"$reason`""; Open $p 'A'; Shot 'scaled-full'
$give = Wait-Find $p 'Hand it over' 'Button'
Check 'eight keys and a long reason still leave the button on the screen' (Inside $give) $give.Current.BoundingRectangle
Press '{ESC}'; End $p
$p = Start-Hush 'demo ANTHROPIC_API_KEY'; Open $p 'ANTHROPIC_API_KEY'; Click $p 'Get a key for ANTHROPIC_API_KEY'; Start-Sleep 4; Shot 'scaled-fetching'
Check 'the note moves aside and stays on the screen' ((Inside (Wait-Find $p 'Hand it over' 'Button')) -and (Inside (Wait-Find $p 'Cancel' 'Button')) -and (Wait-Find $p 'ANTHROPIC_API_KEY' 'Edit').Current.BoundingRectangle.Left -gt $wide / 2)
Open $p 'ANTHROPIC_API_KEY'; Press '{ESC}'; End $p
Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Stop-Process -Force
$env:CLAUDE_CONFIG_DIR = "$work\config"
$p = Start-Process $Exe -PassThru; $null = $p.Handle; Open $p 'ANY_KEY'; Press 'pretend{ENTER}'
$ok = Wait-Find $p 'Got it' 'Button'; Start-Sleep 1; Shot 'scaled-installed'
Check 'the end of the setup is on the screen' (Inside $ok) $ok.Current.BoundingRectangle
Point-Click $ok; End $p
Remove-Item Env:CLAUDE_CONFIG_DIR
$p = Start-Process $Exe 'keys' -PassThru; $null = $p.Handle; [void](Wait-Find $p 'Project' 'Edit'); Start-Sleep 1; $p.Refresh(); Shot 'scaled-keys'
$window = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
Check 'the window of kept keys fits the screen' ((Inside $window) -and (Inside (Wait-Find $p 'Add a copied .env' 'Button')) -and (Inside (Wait-Find $p 'Value' 'Edit'))) $window.Current.BoundingRectangle
[void]$p.CloseMainWindow(); End $p
}

Remove-Item $work -Recurse -Force
Write-Host "$script:failed failed"
exit $script:failed
