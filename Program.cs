using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using BitboardBench;

Tbl.Init();
var sw0 = Stopwatch.StartNew();
Naive.Init(); Classical.Init(); Rotated.Init(); KoggeStone.Init(); Hyperbola.Init(); Magic.Init(); if (Pext.Supported) Pext.Init();
Console.Error.WriteLine($"# init {sw0.ElapsedMilliseconds} ms");

// Standard perft positions (Chessprogramming wiki) with reference node counts.
var positions = new (string name, string fen, long[] counts)[]
{
    ("start",    "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", new long[]{20,400,8902,197281,4865609,119060324}),
    ("kiwipete", "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", new long[]{48,2039,97862,4085603,193690690}),
    ("pos3",     "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", new long[]{14,191,2812,43238,674624,11030083,178633661}),
    ("pos4",     "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", new long[]{6,264,9467,422333,15833292}),
    ("pos5",     "rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", new long[]{44,1486,62379,2103487,89941194}),
    ("pos6",     "r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10", new long[]{46,2079,89890,3894594,164075551}),
};

string mode = args.Length > 0 ? args[0] : "validate";
int reps = args.Length > 1 ? int.Parse(args[1]) : 5;
string tag = args.Length > 2 ? args[2] : "jit";
string only = args.Length > 3 ? args[3] : "";
string onlyStrat = args.Length > 4 ? args[4] : "";
#if UNSAFE_TABLES
const string tables = "unsafe";
#else
const string tables = "safe";
#endif

string cpu = "unknown";
try { cpu = File.ReadLines("/proc/cpuinfo").First(l => l.StartsWith("model name")).Split(':')[1].Trim(); } catch { }
try
{
    if (cpu == "unknown" && OperatingSystem.IsWindows())
        cpu = (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)?.Trim() ?? "unknown";
    if (cpu == "unknown" && OperatingSystem.IsMacOS()) cpu = RuntimeInformation.ProcessArchitecture.ToString();
} catch { }
cpu = cpu.Replace(",", " ");

bool allOk = true;
void Validate<TS>() where TS : struct, ISlider
{
    if (!TS.Supported) { Console.WriteLine($"{TS.Name}: not supported on this CPU"); return; }
    foreach (var (name, fen, counts) in positions)
    {
        var b = Board.FromFen(fen);
        int d = Math.Min(counts.Length, name == "start" ? 5 : 4);
        long a = Perft<TS>.Pseudo(in b, d), c = Perft<TS>.Legal(in b, d), e = Perft<TS>.LegalBulk(in b, d);
        bool ok = a == counts[d - 1] && c == counts[d - 1] && e == counts[d - 1];
        allOk &= ok;
        Console.WriteLine($"{TS.Name,-14} {name,-9} d{d} expected {counts[d - 1],12} pseudo {a,12} legal {c,12} bulk {e,12} {(ok ? "OK" : "FAIL")}");
    }
}

// Depths chosen so each run takes a few seconds with the fast backends.
var benchDepth = new Dictionary<string, int> { ["start"] = 6, ["kiwipete"] = 5, ["pos3"] = 6, ["pos4"] = 5, ["pos5"] = 5, ["pos6"] = 5 };

void Bench<TS>() where TS : struct, ISlider
{
    if (!TS.Supported || (only != "" && !only.Split('+').Contains(TS.Name))) return;
    foreach (var strat in (onlyStrat == "" ? new[] { "pseudo", "legal", "legal-bulk" } : onlyStrat.Split('+')))
        foreach (var (name, fen, counts) in positions)
        {
            var b = Board.FromFen(fen);
            int d = benchDepth[name];
            Func<long> run = strat switch
            {
                "pseudo" => () => Perft<TS>.Pseudo(in b, d),
                "legal" => () => Perft<TS>.Legal(in b, d),
                _ => () => Perft<TS>.LegalBulk(in b, d),
            };
            run(); // warm-up (lets tiered JIT reach optimized code)
            var times = new List<double>(); long nodes = 0;
            for (int r = 0; r < reps; r++) { var sw = Stopwatch.StartNew(); nodes = run(); times.Add(sw.Elapsed.TotalSeconds); }
            if (nodes != counts[d - 1]) throw new Exception($"perft mismatch {TS.Name} {strat} {name}");
            times.Sort(); double med = times[times.Count / 2];
            Console.WriteLine($"{cpu},{RuntimeInformation.FrameworkDescription},{tag},{tables},{TS.Name},{strat},{name},{d},{nodes},{med:F4},{nodes / med / 1e6:F2},{times[0]:F4},{times[^1]:F4}");
        }
}

// Micro-benchmark: queen attacks on random (square, occupancy) pairs, as in the TalkChess comparisons.
void Micro<TS>() where TS : struct, ISlider
{
    if (!TS.Supported) return;
    const int N = 1 << 10; // 1024 boards (~240 KB) stay in L2, so the test measures lookup cost, not memory traffic
    var rng = new Random(12345);
    var sq = new int[N]; var bs = new Board[N];
    for (int i = 0; i < N; i++)
    {
        sq[i] = rng.Next(64);
        ulong occ = (ulong)rng.NextInt64() & (ulong)rng.NextInt64(); // ~25% density
        bs[i] = new Board { Occ = occ }; Rotated.FullRotate(ref bs[i]);
    }
    long iters = typeof(TS) == typeof(Naive) ? 16000 : 64000;
    ulong acc = 0;
    for (int w = 0; w < 2000; w++) acc ^= MicroPass<TS>(sq, bs); // warm-up: lets tiered JIT promote MicroPass to optimized code
    var times = new List<double>();
    for (int r = 0; r < reps; r++)
    {
        var sw = Stopwatch.StartNew();
        for (long it = 0; it < iters; it++) acc ^= MicroPass<TS>(sq, bs);
        times.Add(sw.Elapsed.TotalSeconds);
    }
    times.Sort(); double med = times[times.Count / 2];
    Console.WriteLine($"{cpu},{RuntimeInformation.FrameworkDescription},{tag},{tables},{TS.Name},micro-queen,random,0,{iters * N},{med:F4},{iters * N / med / 1e6:F2},{times[0]:F4},{times[^1]:F4},{acc & 1}");
}

static ulong MicroPass<TS>(int[] sq, Board[] bs) where TS : struct, ISlider
{
    ulong acc = 0;
    for (int i = 0; i < sq.Length; i++) acc ^= TS.Rook(sq[i], bs[i].Occ, in bs[i]) | TS.Bishop(sq[i], bs[i].Occ, in bs[i]);
    return acc;
}

switch (mode)
{
    case "validate":
        Validate<Naive>(); Validate<Classical>(); Validate<Rotated>(); Validate<KoggeStone>(); Validate<Hyperbola>(); Validate<Magic>(); Validate<Pext>();
        Console.WriteLine(allOk ? "ALL OK" : "FAILURES");
        Environment.Exit(allOk ? 0 : 1);
        break;
    case "bench":
        Console.WriteLine("cpu,runtime,build,tables,backend,strategy,position,depth,nodes,median_s,mnps,min_s,max_s");
        Bench<Classical>(); Bench<Rotated>(); Bench<KoggeStone>(); Bench<Hyperbola>(); Bench<Magic>(); Bench<Pext>(); Bench<Naive>();
        break;
    case "micro":
        Console.WriteLine("cpu,runtime,build,tables,backend,strategy,position,depth,calls,median_s,mcalls_per_s,min_s,max_s,chk");
        Micro<Naive>(); Micro<Classical>(); Micro<Rotated>(); Micro<KoggeStone>(); Micro<Hyperbola>(); Micro<Magic>(); Micro<Pext>();
        break;
}
