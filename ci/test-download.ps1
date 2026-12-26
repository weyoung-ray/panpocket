$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\Roslyn\csc.exe | Select-Object -First 1
& $csc /nologo /nowarn:0649 /out:selection.exe /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Security.dll /r:zxing.dll Source/Core.cs ci/selection.cs
& .\selection.exe
$chrome = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
$test = Join-Path $env:RUNNER_TEMP 'review.html'
$ui = Get-Content -Raw -Encoding utf8 Source/ui.html
$js = Get-Content -Raw -Encoding utf8 ci/test-review.js
$ui.Replace('</script>',"</script><script>$js</script>") | Set-Content -Encoding utf8 $test
$result = & $chrome --headless --disable-gpu --disable-background-networking --no-first-run "--user-data-dir=$env:RUNNER_TEMP/review-profile" --window-size=900,620 --dump-dom ([uri]$test).AbsoluteUri | Out-String
if ($result -notmatch '<body>PASS-review\s*</body>') { throw "Download review failed $($result.Substring([Math]::Max(0,$result.Length-400)))" }
Write-Host 'Download review browser tests passed'
