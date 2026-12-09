# Bitboard move-generation benchmark (C#/.NET 8 + C++ baseline)

Companion code for the revised paper. One legal move generator, seven interchangeable
sliding-piece attack backends, three legality strategies, all validated by perft.

Backends (`Sliders.cs`): `naive-loop`, `classical-ray`, `rotated` (Hyatt), `kogge-stone`,
`hyperbola` (Hyperbola Quintessence), `magic` (fancy magic), `pext` (BMI2).

Strategies (`Perft.cs`):
- `pseudo`: pseudo-legal generation, each move made and kept if the king is not attacked (the original paper's method).
- `legal`: fully legal generation with check and pin masks; every leaf move is still made.
- `legal-bulk`: the same, but the last ply is counted without making moves.

## Run

Requires the .NET 8 SDK (https://dotnet.microsoft.com/download).

```
./run_bench.sh            # validate, then micro + perft benchmarks, safe and unsafe tables
```
Results go to `results/<hostname>/*.csv`. Send that folder back.

Single commands:
```
dotnet run -c Release -- validate          # perft check of all backends x strategies on 6 positions
dotnet run -c Release -- bench 3 jit       # perft speed, 3 timed runs each (median reported)
dotnet run -c Release -- micro 5 jit       # queen-attack throughput on random occupancies
dotnet run -c Release -p:DefineConstants=UNSAFE_TABLES -- bench 3 jit   # without bounds checks
```
C++ baseline, all seven backends (x86-64 only): `g++ -O3 -march=native -std=c++20 cpp/perft.cpp -o perft && ./perft validate && ./perft bench 3`
