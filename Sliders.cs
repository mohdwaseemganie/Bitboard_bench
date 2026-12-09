using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;
using static BitboardBench.Tbl;

namespace BitboardBench;

public interface ISlider
{
    static abstract string Name { get; }
    static abstract bool NeedsRotated { get; }
    static abstract bool Supported { get; }
    static abstract void Init();
    // occ may differ from b.Occ (x-ray / hypothetical occupancies); only the rotated backend uses b.
    static abstract ulong Rook(int sq, ulong occ, in Board b);
    static abstract ulong Bishop(int sq, ulong occ, in Board b);
}

// 1. Naive ray stepping: the array-like baseline (one square at a time, edge checks).
public struct Naive : ISlider
{
    public static string Name => "naive-loop";
    public static bool NeedsRotated => false;
    public static bool Supported => true;
    public static void Init() { }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Rook(int sq, ulong occ, in Board b) => NaiveRook(sq, occ);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Bishop(int sq, ulong occ, in Board b) => NaiveBishop(sq, occ);
}

// 2. Classical approach: precomputed rays + bit scan to the first blocker.
public struct Classical : ISlider
{
    // dirs: 0 N,1 E,2 NE,3 NW (positive) ; 4 S,5 W,6 SW,7 SE (negative)
    static readonly ulong[] Rays = new ulong[8 * 64];
    public static string Name => "classical-ray";
    public static bool NeedsRotated => false;
    public static bool Supported => true;
    public static void Init()
    {
        int[] df = { 0, 1, 1, -1, 0, -1, -1, 1 }, dr = { 1, 0, 1, 1, -1, 0, -1, -1 };
        for (int d = 0; d < 8; d++) for (int s = 0; s < 64; s++) Rays[d * 64 + s] = NaiveRay(s, 0, df[d], dr[d]);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ulong Pos(int d, int sq, ulong occ)
    {
        ulong a = At(Rays, d * 64 + sq), bl = a & occ;
        if (bl != 0) a ^= At(Rays, d * 64 + BitOperations.TrailingZeroCount(bl));
        return a;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ulong Neg(int d, int sq, ulong occ)
    {
        ulong a = At(Rays, d * 64 + sq), bl = a & occ;
        if (bl != 0) a ^= At(Rays, d * 64 + (63 - BitOperations.LeadingZeroCount(bl)));
        return a;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Rook(int sq, ulong occ, in Board b) => Pos(0, sq, occ) | Pos(1, sq, occ) | Neg(4, sq, occ) | Neg(5, sq, occ);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Bishop(int sq, ulong occ, in Board b) => Pos(2, sq, occ) | Pos(3, sq, occ) | Neg(6, sq, occ) | Neg(7, sq, occ);
}

// 3. Rotated bitboards (Hyatt 1999): one 8-bit line state per direction, read from a rotated occupancy.
public struct Rotated : ISlider
{
    // per direction d (0 rank, 1 file, 2 a1-h8 diagonal, 3 a8-h1 anti-diagonal):
    public static readonly ulong[] RotBit = new ulong[4 * 64];   // bit of sq in the rotated board
    static readonly int[] Shift = new int[4 * 64];                // start bit of sq's line in the rotated board
    static readonly ulong[] LMask = new ulong[4 * 64];            // (1<<lineLength)-1
    static readonly ulong[] Att = new ulong[4 * 64 * 256];        // [d][sq][state]
    public static string Name => "rotated";
    public static bool NeedsRotated => true;
    public static bool Supported => true;

    public static void FullRotate(ref Board b)
    {
        b.R90 = b.R45 = b.R135 = 0;
        ulong o = b.Occ;
        while (o != 0) { int s = BitOperations.TrailingZeroCount(o); o &= o - 1; b.R90 |= RotBit[64 + s]; b.R45 |= RotBit[128 + s]; b.R135 |= RotBit[192 + s]; }
    }

    public static void Init()
    {
        // lines as ordered square lists
        var lines = new List<int>[4][];
        for (int d = 0; d < 4; d++) lines[d] = new List<int>[d < 2 ? 8 : 15];
        for (int d = 0; d < 4; d++) for (int i = 0; i < lines[d].Length; i++) lines[d][i] = new List<int>();
        for (int r = 0; r < 8; r++) for (int f = 0; f < 8; f++)
            {
                int s = r * 8 + f;
                lines[0][r].Add(s); lines[1][f].Add(s); lines[2][f - r + 7].Add(s); lines[3][f + r].Add(s);
            }
        for (int d = 0; d < 4; d++)
        {
            int start = 0;
            foreach (var line in lines[d])
            {
                for (int p = 0; p < line.Count; p++)
                {
                    int s = line[p];
                    RotBit[d * 64 + s] = 1UL << (start + p);
                    Shift[d * 64 + s] = start;
                    LMask[d * 64 + s] = (1UL << line.Count) - 1;
                    for (int st = 0; st < 256; st++)
                    {
                        ulong a = 0;
                        for (int q = p + 1; q < line.Count; q++) { a |= 1UL << line[q]; if (((st >> q) & 1) != 0) break; }
                        for (int q = p - 1; q >= 0; q--) { a |= 1UL << line[q]; if (((st >> q) & 1) != 0) break; }
                        Att[(d * 64 + s) * 256 + st] = a;
                    }
                }
                start += line.Count;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ulong Look(int d, int sq, ulong rot)
    {
        int i = d * 64 + sq;
        int st = (int)((rot >> At(Shift, i)) & At(LMask, i));
        return At(Att, i * 256 + st);
    }

    // A hypothetical occupancy is handled by toggling the differing squares into the rotated boards
    // (the same XOR used for incremental update), so cost grows with popcount(occ ^ b.Occ).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Rook(int sq, ulong occ, in Board b)
    {
        ulong r90 = b.R90, diff = occ ^ b.Occ;
        while (diff != 0) { int s = BitOperations.TrailingZeroCount(diff); diff &= diff - 1; r90 ^= At(RotBit, 64 + s); }
        return Look(0, sq, occ) | Look(1, sq, r90);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Bishop(int sq, ulong occ, in Board b)
    {
        ulong r45 = b.R45, r135 = b.R135, diff = occ ^ b.Occ;
        while (diff != 0) { int s = BitOperations.TrailingZeroCount(diff); diff &= diff - 1; r45 ^= At(RotBit, 128 + s); r135 ^= At(RotBit, 192 + s); }
        return Look(2, sq, r45) | Look(3, sq, r135);
    }
}

// 4. Kogge-Stone occluded fills (branchless, no tables).
public struct KoggeStone : ISlider
{
    const ulong NotA = 0xfefefefefefefefeUL, NotH = 0x7f7f7f7f7f7f7f7fUL;
    public static string Name => "kogge-stone";
    public static bool NeedsRotated => false;
    public static bool Supported => true;
    public static void Init() { }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong N(ulong g, ulong p) { g |= p & (g << 8); p &= p << 8; g |= p & (g << 16); p &= p << 16; g |= p & (g << 32); return g << 8; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong S(ulong g, ulong p) { g |= p & (g >> 8); p &= p >> 8; g |= p & (g >> 16); p &= p >> 16; g |= p & (g >> 32); return g >> 8; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong E(ulong g, ulong p) { p &= NotA; g |= p & (g << 1); p &= p << 1; g |= p & (g << 2); p &= p << 2; g |= p & (g << 4); return (g << 1) & NotA; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong W(ulong g, ulong p) { p &= NotH; g |= p & (g >> 1); p &= p >> 1; g |= p & (g >> 2); p &= p >> 2; g |= p & (g >> 4); return (g >> 1) & NotH; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong NE(ulong g, ulong p) { p &= NotA; g |= p & (g << 9); p &= p << 9; g |= p & (g << 18); p &= p << 18; g |= p & (g << 36); return (g << 9) & NotA; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong SE(ulong g, ulong p) { p &= NotA; g |= p & (g >> 7); p &= p >> 7; g |= p & (g >> 14); p &= p >> 14; g |= p & (g >> 28); return (g >> 7) & NotA; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong NW(ulong g, ulong p) { p &= NotH; g |= p & (g << 7); p &= p << 7; g |= p & (g << 14); p &= p << 14; g |= p & (g << 28); return (g << 7) & NotH; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static ulong SW(ulong g, ulong p) { p &= NotH; g |= p & (g >> 9); p &= p >> 9; g |= p & (g >> 18); p &= p >> 18; g |= p & (g >> 36); return (g >> 9) & NotH; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Rook(int sq, ulong occ, in Board b) { ulong g = 1UL << sq, e = ~occ; return N(g, e) | S(g, e) | E(g, e) | W(g, e); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Bishop(int sq, ulong occ, in Board b) { ulong g = 1UL << sq, e = ~occ; return NE(g, e) | SE(g, e) | NW(g, e) | SW(g, e); }
}

// 5. Hyperbola Quintessence: o^(o-2r) with byte swap for files/diagonals; a 512-byte table for ranks.
public struct Hyperbola : ISlider
{
    static readonly ulong[] Masks = new ulong[3 * 64]; // file, diag, antidiag (excluding sq)
    static readonly byte[] FirstRank = new byte[8 * 64];
    public static string Name => "hyperbola";
    public static bool NeedsRotated => false;
    public static bool Supported => true;
    public static void Init()
    {
        for (int s = 0; s < 64; s++)
        {
            Masks[s] = NaiveRay(s, 0, 0, 1) | NaiveRay(s, 0, 0, -1);
            Masks[64 + s] = NaiveRay(s, 0, 1, 1) | NaiveRay(s, 0, -1, -1);
            Masks[128 + s] = NaiveRay(s, 0, -1, 1) | NaiveRay(s, 0, 1, -1);
        }
        for (int f = 0; f < 8; f++) for (int o = 0; o < 64; o++)
                FirstRank[f * 64 + o] = (byte)(NaiveRay(f, (ulong)o << 1, 1, 0) | NaiveRay(f, (ulong)o << 1, -1, 0));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ulong LineAtt(ulong occ, ulong mask, ulong s)
    {
        ulong fw = occ & mask, rv = BinaryPrimitives.ReverseEndianness(fw);
        fw -= s; rv -= BinaryPrimitives.ReverseEndianness(s);
        fw ^= BinaryPrimitives.ReverseEndianness(rv);
        return fw & mask;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ulong RankAtt(int sq, ulong occ)
    {
        int sh = sq & 56;
        return (ulong)At(FirstRank, (sq & 7) * 64 + (int)((occ >> (sh + 1)) & 63)) << sh;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Rook(int sq, ulong occ, in Board b) => LineAtt(occ, At(Masks, sq), 1UL << sq) | RankAtt(sq, occ);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong Bishop(int sq, ulong occ, in Board b) => LineAtt(occ, At(Masks, 64 + sq), 1UL << sq) | LineAtt(occ, At(Masks, 128 + sq), 1UL << sq);
}

// Shared relevant-occupancy masks for magic and PEXT.
public static class SliderMasks
{
    public static readonly ulong[] RMask = new ulong[64], BMask = new ulong[64];
    public static readonly int[] ROff = new int[64], BOff = new int[64];
    public static int RSize, BSize;
    static bool inited;
    public static void Init()
    {
        if (inited) return; inited = true;
        for (int s = 0; s < 64; s++)
        {
            int f = s & 7, r = s >> 3;
            ulong rm = 0;
            for (int q = f + 1; q < 7; q++) rm |= 1UL << (r * 8 + q);
            for (int q = f - 1; q > 0; q--) rm |= 1UL << (r * 8 + q);
            for (int q = r + 1; q < 7; q++) rm |= 1UL << (q * 8 + f);
            for (int q = r - 1; q > 0; q--) rm |= 1UL << (q * 8 + f);
            RMask[s] = rm;
            BMask[s] = NaiveBishop(s, 0) & ~(FileA | FileH | Rank1 | Rank8);
            ROff[s] = RSize; RSize += 1 << BitOperations.PopCount(RMask[s]);
            BOff[s] = BSize; BSize += 1 << BitOperations.PopCount(BMask[s]);
        }
    }
    // i-th subset of mask (carry-rippler order is avoided; deposit bits of i)
    public static ulong Subset(int i, ulong mask)
    {
        ulong r = 0; int k = 0;
        while (mask != 0) { int s = BitOperations.TrailingZeroCount(mask); mask &= mask - 1; if (((i >> k) & 1) != 0) r |= 1UL << s; k++; }
        return r;
    }
}

// 6. Fancy magic bitboards (magics found at start-up with a fixed seed).
public struct Magic : ISlider
{
    static readonly ulong[] RMagic = new ulong[64], BMagic = new ulong[64];
    static readonly int[] RShift = new int[64], BShift = new int[64];
    // readonly with fixed sizes (102400 / 5248 entries) so the JIT can treat the array references as constants
    static readonly ulong[] RT = new ulong[102400], BT = new ulong[5248];
    public static string Name => "magic";
    public static bool NeedsRotated => false;
    public static bool Supported => true;
    static ulong seed = 0x9E3779B97F4A7C15UL;
    static ulong Rnd() { seed ^= seed >> 12; seed ^= seed << 25; seed ^= seed >> 27; return seed * 2685821657736338717UL; }
    static ulong Sparse() => Rnd() & Rnd() & Rnd();
    public static void Init()
    {
        SliderMasks.Init();
        if (SliderMasks.RSize != RT.Length || SliderMasks.BSize != BT.Length) throw new Exception("table size");
        for (int s = 0; s < 64; s++)
        {
            Find(s, SliderMasks.RMask[s], SliderMasks.ROff[s], RT, RMagic, RShift, true);
            Find(s, SliderMasks.BMask[s], SliderMasks.BOff[s], BT, BMagic, BShift, false);
        }
    }
    static void Find(int s, ulong mask, int off, ulong[] table, ulong[] magics, int[] shifts, bool rook)
    {
        int bits = BitOperations.PopCount(mask), n = 1 << bits;
        var occ = new ulong[n]; var att = new ulong[n];
        for (int i = 0; i < n; i++) { occ[i] = SliderMasks.Subset(i, mask); att[i] = rook ? NaiveRook(s, occ[i]) : NaiveBishop(s, occ[i]); }
        var used = new ulong[n]; var epoch = new int[n]; int ep = 0;
        while (true)
        {
            ulong m = Sparse();
            if (BitOperations.PopCount((mask * m) & 0xFF00000000000000UL) < 6) continue;
            ep++; bool ok = true;
            for (int i = 0; i < n && ok; i++)
            {
                int idx = (int)((occ[i] * m) >> (64 - bits));
                if (epoch[idx] != ep) { epoch[idx] = ep; used[idx] = att[i]; }
                else if (used[idx] != att[i]) ok = false;
            }
            if (!ok) continue;
            magics[s] = m; shifts[s] = 64 - bits;
            for (int i = 0; i < n; i++) table[off + (int)((occ[i] * m) >> (64 - bits))] = att[i];
            return;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Rook(int sq, ulong occ, in Board b) =>
        At(RT, At(SliderMasks.ROff, sq) + (int)(((occ & At(SliderMasks.RMask, sq)) * At(RMagic, sq)) >> At(RShift, sq)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Bishop(int sq, ulong occ, in Board b) =>
        At(BT, At(SliderMasks.BOff, sq) + (int)(((occ & At(SliderMasks.BMask, sq)) * At(BMagic, sq)) >> At(BShift, sq)));
}

// 7. PEXT bitboards (BMI2). Same table layout as magic, index = pext(occ, mask).
public struct Pext : ISlider
{
    static readonly ulong[] RT = new ulong[102400], BT = new ulong[5248];
    public static string Name => "pext";
    public static bool NeedsRotated => false;
    public static bool Supported => Bmi2.X64.IsSupported;
    public static void Init()
    {
        SliderMasks.Init();
        if (SliderMasks.RSize != RT.Length || SliderMasks.BSize != BT.Length) throw new Exception("table size");
        for (int s = 0; s < 64; s++)
        {
            ulong rm = SliderMasks.RMask[s], bm = SliderMasks.BMask[s];
            for (int i = 0; i < 1 << BitOperations.PopCount(rm); i++) RT[SliderMasks.ROff[s] + i] = NaiveRook(s, SliderMasks.Subset(i, rm));
            for (int i = 0; i < 1 << BitOperations.PopCount(bm); i++) BT[SliderMasks.BOff[s] + i] = NaiveBishop(s, SliderMasks.Subset(i, bm));
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Rook(int sq, ulong occ, in Board b) =>
        At(RT, At(SliderMasks.ROff, sq) + (int)Bmi2.X64.ParallelBitExtract(occ, At(SliderMasks.RMask, sq)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Bishop(int sq, ulong occ, in Board b) =>
        At(BT, At(SliderMasks.BOff, sq) + (int)Bmi2.X64.ParallelBitExtract(occ, At(SliderMasks.BMask, sq)));
}
