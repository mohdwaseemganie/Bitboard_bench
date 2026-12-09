# Running the benchmark on Windows 11

## One-time setup (about 10 minutes)
Open **Terminal** (or PowerShell) and run:

```
winget install Microsoft.DotNet.SDK.8
winget install BrechtSanders.WinLibs.POSIX.UCRT
```
The first installs .NET 8, the second the GCC C++ compiler. Close the Terminal afterwards so the new tools are found.

## Before each run
1. Plug in the charger.
2. Settings > System > Power > Power mode: **Best performance**.
3. Close all other programs (browser, chat, cloud sync). Pause Windows Update for a day if possible.
4. Put the laptop on a hard, flat surface.

## Run
Unzip the folder, then double-click **run_bench.cmd**. It checks correctness first, then times everything,
printing progress with timestamps. It takes about 2-3 hours on a laptop; do not use the computer meanwhile.

When it finishes it prints the path of a zip file (results\<COMPUTERNAME>.zip). Upload that zip to the project.

If Windows SmartScreen or the antivirus asks about BitboardBench.exe or perft.exe, allow them: they are built
on your machine from the source in this folder.
