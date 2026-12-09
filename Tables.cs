using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BitboardBench;

public static class Tbl
{
    // Table access. Built twice: with bounds checks (default) and without (-p:DefineConstants=UNSAFE_TABLES).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong At(ulong[] a, int i)
    {
#if UNSAFE_TABLES
        return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(a), (nint)i);
#else
        return a[i];
#endif
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int At(int[] a, int i)
    {
#if UNSAFE_TABLES
        return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(a), (nint)i);
#else
        return a[i];
#endif
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte At(byte[] a, int i)
    {
#if UNSAFE_TABLES
        return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(a), (nint)i);
#else
        return a[i];
#endif
    }

    public static readonly ulong[] Knight = new ulong[64];
    public static readonly ulong[] King = new ulong[64];
    public static readonly ulong[] PawnAtt = new ulong[128]; // [color*64+sq]: squares attacked by a pawn of that color on sq
    public static readonly ulong[] Between = new ulong[64 * 64]; // squares strictly between, if aligned
    public static readonly ulong[] Line = new ulong[64 * 64];    // full line through both, if aligned
    public static readonly int[] CastleMask = new int[64];

    public const ulong FileA = 0x0101010101010101UL, FileH = 0x8080808080808080UL;
    public const ulong Rank1 = 0xFFUL, Rank2 = 0xFF00UL, Rank3 = 0xFF0000UL, Rank6 = 0xFF0000000000UL, Rank7 = 0xFF000000000000UL, Rank8 = 0xFF00000000000000UL;

    static bool Ok(int f, int r) => (uint)f < 8 && (uint)r < 8;

    public static ulong NaiveRay(int sq, ulong occ, int df, int dr)
    {
        int f = sq & 7, r = sq >> 3; ulong a = 0;
        while (true)
        {
            f += df; r += dr;
            if (!Ok(f, r)) break;
            int s = r * 8 + f; a |= 1UL << s;
            if (((occ >> s) & 1) != 0) break;
        }
        return a;
    }
    public static ulong NaiveRook(int sq, ulong occ) => NaiveRay(sq, occ, 1, 0) | NaiveRay(sq, occ, -1, 0) | NaiveRay(sq, occ, 0, 1) | NaiveRay(sq, occ, 0, -1);
    public static ulong NaiveBishop(int sq, ulong occ) => NaiveRay(sq, occ, 1, 1) | NaiveRay(sq, occ, -1, 1) | NaiveRay(sq, occ, 1, -1) | NaiveRay(sq, occ, -1, -1);

    static bool inited;
    public static void Init()
    {
        if (inited) return; inited = true;
        int[] kn = { 1, 2, 2, 1, -1, -2, -2, -1 }, kr = { 2, 1, -1, -2, -2, -1, 1, 2 };
        for (int sq = 0; sq < 64; sq++)
        {
            int f = sq & 7, r = sq >> 3;
            for (int i = 0; i < 8; i++) if (Ok(f + kn[i], r + kr[i])) Knight[sq] |= 1UL << ((r + kr[i]) * 8 + f + kn[i]);
            for (int df = -1; df <= 1; df++) for (int dr = -1; dr <= 1; dr++)
                    if ((df | dr) != 0 && Ok(f + df, r + dr)) King[sq] |= 1UL << ((r + dr) * 8 + f + df);
            if (Ok(f - 1, r + 1)) PawnAtt[sq] |= 1UL << (sq + 7);
            if (Ok(f + 1, r + 1)) PawnAtt[sq] |= 1UL << (sq + 9);
            if (Ok(f - 1, r - 1)) PawnAtt[64 + sq] |= 1UL << (sq - 9);
            if (Ok(f + 1, r - 1)) PawnAtt[64 + sq] |= 1UL << (sq - 7);
        }
        for (int a = 0; a < 64; a++)
            for (int b = 0; b < 64; b++)
            {
                if (a == b) continue;
                ulob(a, b);
            }
        for (int i = 0; i < 64; i++) CastleMask[i] = 15;
        CastleMask[0] = 15 & ~2; CastleMask[7] = 15 & ~1; CastleMask[4] = 15 & ~3;
        CastleMask[56] = 15 & ~8; CastleMask[63] = 15 & ~4; CastleMask[60] = 15 & ~12;
    }
    static void ulob(int a, int b)
    {
        ulong bb = 1UL << b;
        ulong ra = NaiveRook(a, 0), ba = NaiveBishop(a, 0);
        if ((ra & bb) != 0)
        {
            Between[a * 64 + b] = NaiveRook(a, bb) & NaiveRook(b, 1UL << a);
            Line[a * 64 + b] = (ra & NaiveRook(b, 0)) | (1UL << a) | bb;
        }
        else if ((ba & bb) != 0)
        {
            Between[a * 64 + b] = NaiveBishop(a, bb) & NaiveBishop(b, 1UL << a);
            Line[a * 64 + b] = (ba & NaiveBishop(b, 0)) | (1UL << a) | bb;
        }
    }
}
