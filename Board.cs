using System.Numerics;
using System.Runtime.CompilerServices;

namespace BitboardBench;

[InlineArray(12)] public struct Bb12 { private ulong _e; }
[InlineArray(64)] public struct Sq64 { private byte _e; }

// Piece index = color*6 + type; type: P=0 N=1 B=2 R=3 Q=4 K=5. Mailbox stores index+1, 0 = empty.
// Move: from | to<<6 | flags<<12. Flags: 0 quiet, 1 double push, 2 O-O, 3 O-O-O, 4 capture, 5 ep,
// 8..11 promo N,B,R,Q, 12..15 promo-capture N,B,R,Q.
public struct Board
{
    public Bb12 Pc;
    public ulong White, Black, Occ;
    public ulong R90, R45, R135; // rotated occupancies, maintained only for the rotated backend
    public Sq64 Mb;
    public int Stm, Castle, Ep;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ulong Side(int c) => c == 0 ? White : Black;

    public static Board FromFen(string fen)
    {
        var b = new Board(); b.Ep = -1;
        var p = fen.Split(' ');
        int r = 7, f = 0;
        foreach (char ch in p[0])
        {
            if (ch == '/') { r--; f = 0; }
            else if (char.IsDigit(ch)) f += ch - '0';
            else
            {
                int c = char.IsUpper(ch) ? 0 : 1;
                int t = "pnbrqk".IndexOf(char.ToLower(ch));
                int sq = r * 8 + f; b.Pc[c * 6 + t] |= 1UL << sq; b.Mb[sq] = (byte)(c * 6 + t + 1); f++;
            }
        }
        b.Stm = p[1] == "w" ? 0 : 1;
        if (p[2].Contains('K')) b.Castle |= 1; if (p[2].Contains('Q')) b.Castle |= 2;
        if (p[2].Contains('k')) b.Castle |= 4; if (p[2].Contains('q')) b.Castle |= 8;
        if (p[3] != "-") b.Ep = (p[3][1] - '1') * 8 + (p[3][0] - 'a');
        for (int i = 0; i < 6; i++) { b.White |= b.Pc[i]; b.Black |= b.Pc[6 + i]; }
        b.Occ = b.White | b.Black;
        Rotated.FullRotate(ref b);
        return b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void Toggle<TS>(int sq) where TS : struct, ISlider
    {
        Occ ^= 1UL << sq;
        if (TS.NeedsRotated) { R90 ^= Tbl.At(Rotated.RotBit, 64 + sq); R45 ^= Tbl.At(Rotated.RotBit, 128 + sq); R135 ^= Tbl.At(Rotated.RotBit, 192 + sq); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Make<TS>(int m) where TS : struct, ISlider
    {
        int from = m & 63, to = (m >> 6) & 63, fl = m >> 12;
        int us = Stm, them = us ^ 1;
        int pc = Mb[from] - 1;
        ulong fb = 1UL << from, tb = 1UL << to;
        Ep = -1;
        if ((fl & 4) != 0)
        {
            if (fl == 5)
            {
                int cs = to ^ 8; ulong cb = 1UL << cs;
                Pc[them * 6] ^= cb; if (them == 0) White ^= cb; else Black ^= cb;
                Mb[cs] = 0; Toggle<TS>(cs); Toggle<TS>(to);
            }
            else
            {
                int cap = Mb[to] - 1;
                Pc[cap] ^= tb; if (them == 0) White ^= tb; else Black ^= tb;
            }
        }
        else Toggle<TS>(to);
        Toggle<TS>(from);
        Pc[pc] ^= fb | tb; if (us == 0) White ^= fb | tb; else Black ^= fb | tb;
        Mb[from] = 0; Mb[to] = (byte)(pc + 1);
        if ((fl & 8) != 0)
        {
            int np = us * 6 + (fl & 3) + 1;
            Pc[pc] ^= tb; Pc[np] ^= tb; Mb[to] = (byte)(np + 1);
        }
        else if (fl == 1) Ep = (from + to) >> 1;
        else if (fl == 2 || fl == 3)
        {
            int rf, rt;
            if (fl == 2) { rf = to + 1; rt = to - 1; } else { rf = to - 2; rt = to + 1; }
            ulong rb = (1UL << rf) | (1UL << rt);
            Pc[us * 6 + 3] ^= rb; if (us == 0) White ^= rb; else Black ^= rb;
            Mb[rt] = Mb[rf]; Mb[rf] = 0; Toggle<TS>(rf); Toggle<TS>(rt);
        }
        Castle &= Tbl.At(Tbl.CastleMask, from) & Tbl.At(Tbl.CastleMask, to);
        Stm = them;
    }
}
