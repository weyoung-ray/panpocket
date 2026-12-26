$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
function CheckDigest($path, $expected) {
  $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
  if ($actual -ne $expected) { throw "Digest mismatch for $path ($actual)" }
}
$root = (Get-Location).Path
$baseline = 'dist/PanPocket-1.6.0-RC1.zip'
CheckDigest $baseline 'f19d9223c2b9264a82d7da253d51b86759409c5407190772491f4e8ab59a0a50'
$deps = @{
  'Microsoft.Web.WebView2.Core.dll' = '88a3b62f45225a811cdb85df6dfd95c2bff9a0e43e3b04f813b125eaca56cc9f'
  'Microsoft.Web.WebView2.WinForms.dll' = '29fc954c3fde1749817d158f3dd5ebe9efd3b3ce9708d86092fb1e9f023a1cb0'
  'WebView2Loader.dll' = '462b36fd1be6ca9f7563466a89e57c41ef4a4def3e0a84fa885d203aea4a3aaf'
  'zxing.dll' = '7ff114b25d024fd63b74076ec2bed4d032ca62a3355250c96fcd7868beab131e'
  'dwebp.exe' = 'ee66951df0f868f0c41f49fcc2d0fc53072912b7357836317ca177cbae5eb343'
}
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $baseline).Path)
try {
  foreach ($name in $deps.Keys) {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($name), (Join-Path $root $name))
    CheckDigest $name $deps[$name]
  }
} finally { $zip.Dispose() }

$engine = Join-Path $env:RUNNER_TEMP 'engine'
$rev = '225bdd3b6cb298601c4d5ef7104c3e08cd1d692d'
git init -q $engine
git -C $engine config core.autocrlf false
git -C $engine fetch --quiet --depth=1 https://github.com/qjfoidnh/BaiduPCS-Go.git $rev
git -C $engine checkout -q --detach $rev
if ((git -C $engine rev-parse HEAD) -ne $rev) { throw 'Unexpected engine source' }
Copy-Item Source/Engine/* $engine -Recurse -Force
$env:CGO_ENABLED = '0'
$env:GOTOOLCHAIN = 'local'
Push-Location $engine
try {
  go version
  go test -mod=readonly -count=1 -v ./cmd/pocket
  go mod verify
  go build -mod=readonly -buildvcs=false -trimpath -ldflags="-s -w" -o "$root/BaiduPCS-Go.exe" ./cmd/pocket
} finally { Pop-Location }
$hash = (Get-FileHash BaiduPCS-Go.exe).Hash.ToLowerInvariant()
Write-Host "Rebuilt engine SHA-256 $hash"
$source = [IO.File]::ReadAllText("$root/Source/App.cs")
$old = '5896e5eec18bbdad0c0de56692ccfe80fe05e9106b370f2f98479bccd2daf6b5'
if ([regex]::Matches($source,$old).Count -ne 2) { throw 'Review engine pins before building' }
[IO.File]::WriteAllText("$root/Source/App.cs",$source.Replace($old,$hash),[Text.UTF8Encoding]::new($true))
cmd /d /c "call Source\build.cmd"
CheckDigest 'BaiduPCS-Go.exe' $hash
$info = (Get-Item PanPocket.exe).VersionInfo
Write-Host "Product $($info.ProductName) $($info.ProductVersion)"
if ($info.ProductName -ne 'PanPocket' -or $info.ProductVersion -ne '1.6.0.0') { throw 'Wrong version metadata' }
$stage = New-Item -ItemType Directory -Path portable
foreach ($name in (@($deps.Keys) + @('PanPocket.exe','BaiduPCS-Go.exe','README.txt','README.md','README.en.md','README.zh-CN.md','CHANGELOG.md','LICENSE','PRIVACY.md','SIGNING.md'))) {
  Copy-Item -LiteralPath $name -Destination $stage.FullName
}
foreach ($path in (git ls-files -- Source Licenses)) {
  if ($path -like 'Source/Release/*') { continue }
  if ($path -notmatch '^(Source/(App.cs|Core.cs|Pocket.ico|ui.html|build.cmd|Engine/(BUILD.txt|go.mod|go.sum|cmd/pocket/[a-z_]+\.go|requester/http_client.go))|Licenses/[a-zA-Z0-9._-]+\.(md|txt))$') { throw "Unexpected input $path" }
  $out = Join-Path $stage.FullName $path
  [void][IO.Directory]::CreateDirectory((Split-Path $out))
  Copy-Item -LiteralPath $path -Destination $out
}
