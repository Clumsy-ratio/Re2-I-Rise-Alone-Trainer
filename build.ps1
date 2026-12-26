$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:NUGET_PACKAGES = Join-Path $root "src\nugetcache"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

Write-Host "构建 FavEditor..." -ForegroundColor Cyan
dotnet build (Join-Path $root "src\FavEditor\Resp2FavEditor.csproj") -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

Write-Host "构建 FavCli..." -ForegroundColor Cyan
dotnet build (Join-Path $root "src\FavCli\FavCli.csproj") -c Release --nologo

$out = Join-Path $root "out\package"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out -Force | Out-Null

Copy-Item (Join-Path $root "src\FavEditor\bin\Release\net8.0-windows\*") $out -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $out "data") -Force | Out-Null
if (Test-Path (Join-Path $root "data\characters.json")) {
  Copy-Item (Join-Path $root "data\characters.json") (Join-Path $out "data") -Force
}

Write-Host "输出: $out" -ForegroundColor Green
Get-ChildItem $out -Filter *.exe | Select-Object Name, Length