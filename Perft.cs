using System.Numerics;
namespace BitboardBench;

public static class Perft<TS> where TS : struct, ISlider
{
    // L1: pseudo-legal moves, each made on a copy and kept if the mover's king is not attacked.
    public static long Pseudo(in Board b, int depth)
    {
        Span<int> l = stackalloc int[256];
        int n = Gen<TS>.Pseudo(in b, l);
        long c = 0; int us = b.Stm;
        for (int i = 0; i < n; i++)
        {
            Board x = b; x.Make<TS>(l[i]);
            int k = BitOperations.TrailingZeroCount(x.Pc[us * 6 + 5]);
            if (Gen<TS>.Attacked(in x, k, us ^ 1, x.Occ)) continue;
            c += depth == 1 ? 1 : Pseudo(in x, depth - 1);
        }
        return c;
    }
    // L2: fully legal moves; every leaf move is still made (no bulk counting) for a like-for-like comparison.
    public static long Legal(in Board b, int depth)
    {
        Span<int> l = stackalloc int[256];
        int n = Gen<TS>.Legal(in b, l);
        long c = 0;
        for (int i = 0; i < n; i++)
        {
            Board x = b; x.Make<TS>(l[i]);
            c += depth == 1 ? 1 : Legal(in x, depth - 1);
        }
        return c;
    }
    // L2 with bulk counting at the last ply (what fully legal generation makes possible).
    public static long LegalBulk(in Board b, int depth)
    {
        Span<int> l = stackalloc int[256];
        int n = Gen<TS>.Legal(in b, l);
        if (depth == 1) return n;
        long c = 0;
        for (int i = 0; i < n; i++) { Board x = b; x.Make<TS>(l[i]); c += LegalBulk(in x, depth - 1); }
        return c;
    }
}
