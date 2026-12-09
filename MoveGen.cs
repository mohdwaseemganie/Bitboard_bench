using System.Numerics;
using System.Runtime.CompilerServices;
using static BitboardBench.Tbl;

namespace BitboardBench;

public static class Gen<TS> where TS : struct, ISlider
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Tz(ulong x) => BitOperations.TrailingZeroCount(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong AttackersOf(in Board b, int sq, int by, ulong occ)
    {
        int o = by * 6;
        return (At(PawnAtt, (by ^ 1) * 64 + sq) & b.Pc[o]) | (At(Knight, sq) & b.Pc[o + 1]) | (At(King, sq) & b.Pc[o + 5])
             | (TS.Bishop(sq, occ, in b) & (b.Pc[o + 2] | b.Pc[o + 4]))
             | (TS.Rook(sq, occ, in b) & (b.Pc[o + 3] | b.Pc[o + 4]));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Attacked(in Board b, int sq, int by, ulong occ)
    {
        int o = by * 6;
        if ((At(PawnAtt, (by ^ 1) * 64 + sq) & b.Pc[o]) != 0) return true;
        if ((At(Knight, sq) & b.Pc[o + 1]) != 0) return true;
        if ((At(King, sq) & b.Pc[o + 5]) != 0) return true;
        ulong q = b.Pc[o + 4];
        if ((TS.Bishop(sq, occ, in b) & (b.Pc[o + 2] | q)) != 0) return true;
        return (TS.Rook(sq, occ, in b) & (b.Pc[o + 3] | q)) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Mv(int f, int t, int fl) => f | (t << 6) | (fl << 12);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Emit(Span<int> l, int n, int from, ulong targets, ulong theirs)
    {
        while (targets != 0) { int t = Tz(targets); targets &= targets - 1; l[n++] = Mv(from, t, ((theirs >> t) & 1) != 0 ? 4 : 0); }
        return n;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Promo(Span<int> l, int n, int f, int t, int cap)
    {
        int b = 8 | cap; l[n++] = Mv(f, t, b | 3); l[n++] = Mv(f, t, b); l[n++] = Mv(f, t, b | 1); l[n++] = Mv(f, t, b | 2);
        return n;
    }

    // ---------------- Strategy L1: pseudo-legal generation (legality tested after make) ----------------
    public static int Pseudo(in Board b, Span<int> l)
    {
        int us = b.Stm, them = us ^ 1, o = us * 6, n = 0;
        ulong own = b.Side(us), theirs = b.Side(them), occ = b.Occ, empty = ~occ, notOwn = ~own;
        n = Pawns(in b, l, n, ulong.MaxValue, 0, 64, ulong.MaxValue);
        ulong x = b.Pc[o + 1];
        while (x != 0) { int s = Tz(x); x &= x - 1; n = Emit(l, n, s, At(Knight, s) & notOwn, theirs); }
        x = b.Pc[o + 2] | b.Pc[o + 4];
        while (x != 0) { int s = Tz(x); x &= x - 1; n = Emit(l, n, s, TS.Bishop(s, occ, in b) & notOwn, theirs); }
        x = b.Pc[o + 3] | b.Pc[o + 4];
        while (x != 0) { int s = Tz(x); x &= x - 1; n = Emit(l, n, s, TS.Rook(s, occ, in b) & notOwn, theirs); }
        int k = Tz(b.Pc[o + 5]);
        n = Emit(l, n, k, At(King, k) & notOwn, theirs);
        n = Castles(in b, l, n, us, k);
        return n;
    }

    static int Castles(in Board b, Span<int> l, int n, int us, int k)
    {
        int them = us ^ 1; ulong occ = b.Occ;
        if (us == 0)
        {
            if ((b.Castle & 1) != 0 && (occ & 0x60UL) == 0 && !Attacked(in b, 4, them, occ) && !Attacked(in b, 5, them, occ) && !Attacked(in b, 6, them, occ)) l[n++] = Mv(4, 6, 2);
            if ((b.Castle & 2) != 0 && (occ & 0xEUL) == 0 && !Attacked(in b, 4, them, occ) && !Attacked(in b, 3, them, occ) && !Attacked(in b, 2, them, occ)) l[n++] = Mv(4, 2, 3);
        }
        else
        {
            if ((b.Castle & 4) != 0 && (occ & 0x6000000000000000UL) == 0 && !Attacked(in b, 60, them, occ) && !Attacked(in b, 61, them, occ) && !Attacked(in b, 62, them, occ)) l[n++] = Mv(60, 62, 2);
            if ((b.Castle & 8) != 0 && (occ & 0x0E00000000000000UL) == 0 && !Attacked(in b, 60, them, occ) && !Attacked(in b, 59, them, occ) && !Attacked(in b, 58, them, occ)) l[n++] = Mv(60, 58, 3);
        }
        return n;
    }

    // Pawn moves by whole-set shifts. checkMask restricts destinations; pinned pawns (pinned != 0) are
    // checked against the king line; ksq is only used for pins; epOk = whether ep may be considered.
    static int Pawns(in Board b, Span<int> l, int n, ulong checkMask, ulong pinned, int ksq, ulong epMask)
    {
        int us = b.Stm;
        ulong pawns = b.Pc[us * 6], empty = ~b.Occ, theirs = b.Side(us ^ 1);
        ulong promoRank = us == 0 ? Rank8 : Rank1;
        int up = us == 0 ? 8 : -8;
        ulong p1, p2, cl, cr; // destinations
        if (us == 0)
        {
            p1 = (pawns << 8) & empty; p2 = ((p1 & Rank3) << 8) & empty;
            cl = ((pawns & ~FileA) << 7) & theirs; cr = ((pawns & ~FileH) << 9) & theirs;
        }
        else
        {
            p1 = (pawns >> 8) & empty; p2 = ((p1 & Rank6) >> 8) & empty;
            cl = ((pawns & ~FileA) >> 9) & theirs; cr = ((pawns & ~FileH) >> 7) & theirs;
        }
        int dl = us == 0 ? 7 : -9, dr = us == 0 ? 9 : -7;
        p1 &= checkMask; p2 &= checkMask; cl &= checkMask; cr &= checkMask;
        n = PawnSet(l, n, p1 & ~promoRank, up, 0, pinned, ksq);
        n = PawnSet(l, n, p2, 2 * up, 1, pinned, ksq);
        n = PawnSet(l, n, cl & ~promoRank, dl, 4, pinned, ksq);
        n = PawnSet(l, n, cr & ~promoRank, dr, 4, pinned, ksq);
        n = PromoSet(l, n, p1 & promoRank, up, 0, pinned, ksq);
        n = PromoSet(l, n, cl & promoRank, dl, 4, pinned, ksq);
        n = PromoSet(l, n, cr & promoRank, dr, 4, pinned, ksq);
        if (b.Ep >= 0)
        {
            ulong from = At(PawnAtt, (us ^ 1) * 64 + b.Ep) & pawns;
            while (from != 0) { int f = Tz(from); from &= from - 1; if (epMask == ulong.MaxValue || EpLegal(in b, f, b.Ep, checkMask)) l[n++] = Mv(f, b.Ep, 5); }
        }
        return n;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int PawnSet(Span<int> l, int n, ulong to, int d, int fl, ulong pinned, int ksq)
    {
        while (to != 0)
        {
            int t = Tz(to); to &= to - 1; int f = t - d;
            if (((pinned >> f) & 1) != 0 && ((At(Line, ksq * 64 + f) >> t) & 1) == 0) continue;
            l[n++] = Mv(f, t, fl);
        }
        return n;
    }
    static int PromoSet(Span<int> l, int n, ulong to, int d, int cap, ulong pinned, int ksq)
    {
        while (to != 0)
        {
            int t = Tz(to); to &= to - 1; int f = t - d;
            if (((pinned >> f) & 1) != 0 && ((At(Line, ksq * 64 + f) >> t) & 1) == 0) continue;
            n = Promo(l, n, f, t, cap);
        }
        return n;
    }
    static bool EpLegal(in Board b, int f, int t, ulong checkMask)
    {
        int us = b.Stm, them = us ^ 1, cs = t ^ 8;
        if ((checkMask & ((1UL << t) | (1UL << cs))) == 0) return false;
        int k = Tz(b.Pc[us * 6 + 5]);
        ulong occ = b.Occ ^ (1UL << f) ^ (1UL << cs) ^ (1UL << t);
        int o = them * 6; ulong q = b.Pc[o + 4];
        return (TS.Rook(k, occ, in b) & (b.Pc[o + 3] | q)) == 0 && (TS.Bishop(k, occ, in b) & (b.Pc[o + 2] | q)) == 0;
    }

    // ---------------- Strategy L2: fully legal generation (check and pin masks) ----------------
    public static int Legal(in Board b, Span<int> l)
    {
        int us = b.Stm, them = us ^ 1, o = us * 6, t6 = them * 6, n = 0;
        ulong own = b.Side(us), theirs = b.Side(them), occ = b.Occ, notOwn = ~own;
        int k = Tz(b.Pc[o + 5]);
        ulong kb = 1UL << k;
        ulong checkers = AttackersOf(in b, k, them, occ);

        // king moves: test each destination with the king lifted off the board
        ulong kt = At(King, k) & notOwn, occNoK = occ ^ kb;
        while (kt != 0) { int t = Tz(kt); kt &= kt - 1; if (!Attacked(in b, t, them, occNoK)) l[n++] = Mv(k, t, ((theirs >> t) & 1) != 0 ? 4 : 0); }
        if ((checkers & (checkers - 1)) != 0) return n; // double check

        ulong checkMask = ulong.MaxValue;
        if (checkers != 0) checkMask = checkers | At(Between, k * 64 + Tz(checkers));

        // pins: x-ray through our pieces seen by the king
        ulong pinned = 0, rq = b.Pc[t6 + 3] | b.Pc[t6 + 4], bq = b.Pc[t6 + 2] | b.Pc[t6 + 4];
        ulong rAtt = TS.Rook(k, occ, in b), bl = rAtt & own;
        ulong pinners = (rAtt ^ TS.Rook(k, occ ^ bl, in b)) & rq;
        while (pinners != 0) { int p = Tz(pinners); pinners &= pinners - 1; pinned |= At(Between, k * 64 + p) & own; }
        ulong bAtt = TS.Bishop(k, occ, in b); bl = bAtt & own;
        pinners = (bAtt ^ TS.Bishop(k, occ ^ bl, in b)) & bq;
        while (pinners != 0) { int p = Tz(pinners); pinners &= pinners - 1; pinned |= At(Between, k * 64 + p) & own; }

        n = Pawns(in b, l, n, checkMask, pinned, k, 0);
        ulong tgt = notOwn & checkMask;
        ulong x = b.Pc[o + 1] & ~pinned;
        while (x != 0) { int s = Tz(x); x &= x - 1; n = Emit(l, n, s, At(Knight, s) & tgt, theirs); }
        x = b.Pc[o + 2] | b.Pc[o + 4];
        while (x != 0)
        {
            int s = Tz(x); x &= x - 1; ulong a = TS.Bishop(s, occ, in b) & tgt;
            if (((pinned >> s) & 1) != 0) a &= At(Line, k * 64 + s);
            n = Emit(l, n, s, a, theirs);
        }
        x = b.Pc[o + 3] | b.Pc[o + 4];
        while (x != 0)
        {
            int s = Tz(x); x &= x - 1; ulong a = TS.Rook(s, occ, in b) & tgt;
            if (((pinned >> s) & 1) != 0) a &= At(Line, k * 64 + s);
            n = Emit(l, n, s, a, theirs);
        }
        if (checkers == 0) n = Castles(in b, l, n, us, k);
        return n;
    }
}
