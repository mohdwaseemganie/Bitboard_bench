# Windows benchmark runner. Usage: double-click run_bench.cmd, or
#   powershell -ExecutionPolicy Bypass -File run_bench.ps1
# Before running: plug in the charger, set Power mode to "Best performance",
# close other programs, and do not use the computer until it finishes (about 2-3 hours).
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
function Log($m) { Write-Host ("[{0}] {1}" -f (Get-Date -Format "HH:mm:ss"), $m) -ForegroundColor Cyan }

# Runs a benchmark at high priority and writes its standard output to a file.
function Run($exe, $argList, $outFile) {
    $p = Start-Process -FilePath $exe -ArgumentList $argList -NoNewWindow -PassThru `
         -RedirectStandardOutput $outFile -RedirectStandardError "$outFile.err"
    $null = $p.Handle   # caching the handle is required, otherwise ExitCode stays empty
    try { $p.PriorityClass = "High" } catch { }
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "$exe $argList failed (exit code $($p.ExitCode)); see $outFile.err" }
}

# 1. Tools
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "The .NET 8 SDK is missing. Install it with:  winget install Microsoft.DotNet.SDK.8" -ForegroundColor Red
    Write-Host "then close this window and run the script again." -ForegroundColor Red; exit 1
}
$gpp = (Get-Command g++ -ErrorAction SilentlyContinue).Source
if (-not $gpp) {
    $gpp = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" -Recurse -Filter g++.exe -ErrorAction SilentlyContinue |
           Select-Object -First 1 -ExpandProperty FullName
}
if (-not $gpp) { Write-Host "g++ not found: the C++ part will be skipped. Install it with:  winget install BrechtSanders.WinLibs.POSIX.UCRT" -ForegroundColor Yellow }

$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()
$env:BENCH_CPU_NAME = $cpu
$out = Join-Path "results" $env:COMPUTERNAME
New-Item -ItemType Directory -Force -Path $out | Out-Null
Log "CPU: $cpu   Results: $out"

# 2. System information (to document the run)
& {
    "CPU: $cpu"
    (Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version | Format-List | Out-String).Trim()
    "Power scheme: " + (powercfg /getactivescheme)
    "On AC power: " + ((Get-CimInstance -Namespace root/wmi -ClassName BatteryStatus -ErrorAction SilentlyContinue | Select-Object -First 1).PowerOnline)
    dotnet --info | Select-Object -First 25
    if ($gpp) { & $gpp --version | Select-Object -First 1 }
} | Out-File (Join-Path $out "system.txt") -Encoding utf8

# 3. Build
Log "Building C# (bounds-checked and unchecked)..."
dotnet build -c Release -o build\safe | Out-Null
dotnet build -c Release -p:DefineConstants=UNSAFE_TABLES -o build\unsafe | Out-Null
if ($gpp) {
    Log "Building C++..."
    & $gpp -O3 -march=native -std=c++20 cpp\perft.cpp -o build\perft.exe
    if ($LASTEXITCODE -ne 0) { throw "C++ build failed" }
}

# 4. Correctness
Log "Checking correctness (perft counts)..."
Run "build\safe\BitboardBench.exe" "validate" (Join-Path $out "validate.txt")
if ($gpp) { Run "build\perft.exe" "validate" (Join-Path $out "validate_cpp.txt") }
Log "All correctness checks passed."

# 5. Benchmarks
Log "Micro-benchmarks (about 5 minutes)..."
foreach ($t in "safe", "unsafe") { Run "build\$t\BitboardBench.exe" "micro 5 jit" (Join-Path $out "micro_$t.csv") }
if ($gpp) { Log "C++ perft, first pass (about 15-25 minutes)..."; Run "build\perft.exe" "bench 3" (Join-Path $out "perft_cpp7.csv") }
foreach ($t in "safe", "unsafe") {
    Log "C# perft, $t build (about 45-70 minutes)..."
    Run "build\$t\BitboardBench.exe" "bench 3 jit" (Join-Path $out "perft_$t.csv")
}
if ($gpp) { Log "C++ perft, second pass to check for slow-down (about 15-25 minutes)..."; Run "build\perft.exe" "bench 3" (Join-Path $out "perft_cpp7_after.csv") }

Compress-Archive -Path "$out\*" -DestinationPath "$out.zip" -Force
Log "Finished. Please send back this file: $((Resolve-Path "$out.zip").Path)"
