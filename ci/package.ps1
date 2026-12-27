param([switch]$Signed)
$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$exe = "$root/portable/PanPocket.exe"
if ($Signed) {
  $replacement = "$root/signed/PanPocket.exe"
  python ci/check-payload.py $exe $replacement
  if ($LASTEXITCODE) { throw "Signed payload mismatch" }
  $sig = Get-AuthenticodeSignature -FilePath $replacement
  if ($sig.Status -ne 'Valid' -or $sig.SignatureType -ne 'Authenticode' -or !$sig.TimeStamperCertificate -or
      $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'SignPath Foundation') { throw 'Invalid publisher, signature or timestamp' }
  if ((Get-Item $replacement).VersionInfo.ProductName -ne 'PanPocket' -or
      (Get-Item $replacement).VersionInfo.ProductVersion -ne '1.6.0.2') { throw 'Wrong signed product' }
  Copy-Item $replacement $exe -Force
}
$name = if ($Signed) { 'PanPocket-1.6.0-RC2-signed' } else { 'PanPocket-1.6.0-RC2' }
[void](New-Item -ItemType Directory -Path out)
$path = "$root/out/$name.zip"
[IO.Compression.ZipFile]::CreateFromDirectory("$root/portable",$path,[IO.Compression.CompressionLevel]::Optimal,$false)
if ((Get-Item $path).Length -gt 6MB) { throw 'Portable ZIP exceeds 6 MiB' }
$test = Join-Path $env:RUNNER_TEMP '可攜 測試'
[IO.Compression.ZipFile]::ExtractToDirectory($path,$test)
if (Test-Path "$test/Data") { throw 'Unexpected profile' }
function CheckStart([int]$expected) {
  $p = Start-Process "$test/PanPocket.exe" -ArgumentList '--check-paths' -WorkingDirectory $test -PassThru
  if (!$p.WaitForExit(30000)) { $p.Kill(); throw 'Startup timeout' }
  if ($p.ExitCode -ne $expected) { throw "Expected $expected, got $($p.ExitCode)" }
}
CheckStart 0
# Exercise the unpacked WinForms executable with its isolated, fresh profile.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\Roslyn\csc.exe | Select-Object -First 1
& $csc /nologo /platform:x64 "/out:$test/window.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll ci/window.cs
if ($LASTEXITCODE) { throw 'Window test compilation failed' }
Push-Location $test
try {
  & .\window.exe
  if ($LASTEXITCODE) { throw 'Window startup test failed' }
} finally { Pop-Location }
[IO.File]::AppendAllText("$test/BaiduPCS-Go.exe",'tamper')
CheckStart 1
$hash = (Get-FileHash $path).Hash.ToLowerInvariant()
"$hash  $name.zip" | Set-Content "$path.sha256" -Encoding ascii
Write-Host "Extract, startup and corrupt engine rejection passed. SHA-256 $hash"
