$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:NUGET_PACKAGES = Join-Path $root "src\nugetcache"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

Write-Host "构建 MemEdit / SaveCodec / FavEditor / CLI..." -ForegroundColor Cyan
foreach ($p in @("src\MemEdit\MemEdit.csproj","src\SaveCodec\SaveCodec.csproj","src\FavEditor\Resp2FavEditor.csproj","src\FavCli\FavCli.csproj","src\MemCli\MemCli.csproj")) {
  dotnet build (Join-Path $root $p) -c Release --nologo | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "构建失败: $p" }
}

$out = Join-Path $root "out\package"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out -Force | Out-Null

Copy-Item (Join-Path $root "src\FavEditor\bin\Release\net8.0-windows\*") $out -Recurse -Force
Remove-Item (Join-Path $out "*.pdb") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $out "logs") -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $out "*_report.txt") -Force -ErrorAction SilentlyContinue

New-Item -ItemType Directory -Path (Join-Path $out "data") -Force | Out-Null
foreach ($f in @("characters.json","properties.json")) {
  Copy-Item (Join-Path $root "data\$f") (Join-Path $out "data") -Force
}

Copy-Item (Join-Path $root "docs\使用说明.txt") $out -Force -ErrorAction SilentlyContinue

Write-Host "输出: $out" -ForegroundColor Green
Get-ChildItem $out -Filter *.exe | Select-Object Name, Length