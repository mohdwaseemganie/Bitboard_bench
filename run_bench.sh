#!/usr/bin/env bash
set -e
cd "$(dirname "$0")"
out="results/$(hostname)"; mkdir -p "$out"
dotnet build -c Release -o build/safe > /dev/null
dotnet build -c Release -p:DefineConstants=UNSAFE_TABLES -o build/unsafe > /dev/null
dotnet build/safe/BitboardBench.dll validate | tee "$out/validate.txt"
for t in safe unsafe; do dotnet build/$t/BitboardBench.dll micro 5 jit > "$out/micro_$t.csv"; done
for t in safe unsafe; do dotnet build/$t/BitboardBench.dll bench 3 jit > "$out/perft_$t.csv"; done
if command -v g++ >/dev/null && [ "$(uname -m)" = "x86_64" ]; then
  g++ -O3 -march=native -std=c++20 cpp/perft.cpp -o build/perft && build/perft validate > "$out/validate_cpp.txt" && build/perft bench 3 > "$out/perft_cpp.csv"
fi
( uname -a; dotnet --info | head -20 ) > "$out/system.txt" 2>&1
echo "Done. Results in $out"
