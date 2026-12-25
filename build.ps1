<#
Builds, tests and packages the app. CI runs this same script.
  ./build.ps1             everything
  ./build.ps1 -TestOnly   build and tests only
#>
param([string]$Version = '0.0.0-local', [switch]$TestOnly)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$out = Join-Path $PSScriptRoot 'artifacts'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force "$out/release" | Out-Null

function Invoke-Checked([string]$Name, [scriptblock]$Action) {
    Write-Host "`n== $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE) { throw "$Name failed (exit code $LASTEXITCODE)" }
}

function Start-App([string]$Mode, [string]$Path, [int]$Seconds = 300) {
    # Asks for administrator approval when run from a normal window.
    $p = Start-Process "$out/publish/PCHealthBooster.exe" "$Mode `"$Path`"" -PassThru
    $null = $p.Handle   # keeps the exit code readable after the process ends
    if (-not $p.WaitForExit($Seconds * 1000)) { $p.Kill(); Write-Host "$Mode timed out"; return 1 }
    return $p.ExitCode
}

Invoke-Checked 'Build' { dotnet build PCHealthBooster.sln -c Release -p:Platform=x64 "-p:Version=$Version" }
Invoke-Checked 'Test' { dotnet test PCHealthBooster.sln -c Release -p:Platform=x64 --no-build --logger 'console;verbosity=normal' --logger trx --results-directory "$out/test-results" }
if ($TestOnly) { return }

Invoke-Checked 'Publish' {
    dotnet publish src/PCHealthBooster/PCHealthBooster.csproj -c Release -r win-x64 --self-contained true `
        -p:Platform=x64 "-p:Version=$Version" -p:DebugType=none -o "$out/publish"
}

Write-Host "`n== Self-test" -ForegroundColor Cyan
$code = Start-App '--selftest' "$out/selftest.json"
Get-Content "$out/selftest.json"
if ($code) { throw 'Self-test failed' }

Write-Host "`n== UI test" -ForegroundColor Cyan
$code = Start-App '--uitest' "$out/ui"
Get-Content "$out/ui/errors.txt" -ErrorAction SilentlyContinue
if ($code -or (Get-ChildItem "$out/ui/*.png").Count -ne 16) { 
    Get-Content "$env:LOCALAPPDATA/PCHealthBooster/logs/app.log" -Tail 60
    throw 'UI test failed'
}

Write-Host "`n== Normal start" -ForegroundColor Cyan
$log = "$env:LOCALAPPDATA/PCHealthBooster/logs/app.log"
$before = if (Test-Path $log) { (Get-Content $log).Count } else { 0 }
$p = Start-Process "$out/publish/PCHealthBooster.exe" -PassThru
Start-Sleep 15
$p.Refresh()
$new = Get-Content $log | Select-Object -Skip $before
if ($p.HasExited -or $p.MainWindowHandle -eq 0 -or ($new -match ' ERROR ')) { $new; throw 'The app did not start normally' }
$p.Kill()
$p.WaitForExit()

Compress-Archive "$out/publish/*" "$out/release/PCHealthBooster-$Version-portable-x64.zip"
Write-Host "`nDone. Packages are in $out/release" -ForegroundColor Green
