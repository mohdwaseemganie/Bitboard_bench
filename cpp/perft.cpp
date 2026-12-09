// Native C++ baseline: a line-by-line port of the C# generator, all seven slider backends.
// Build: g++ -O3 -march=native -std=c++20 perft.cpp -o perft   (./perft validate | ./perft bench 3)
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>
#include <chrono>
#include <algorithm>
#include <bit>
#include <cstdlib>
#include <immintrin.h>
typedef uint64_t U64;
static inline int tz(U64 x){ return std::countr_zero(x); }
static inline int pc(U64 x){ return std::popcount(x); }

static U64 Knight[64], King[64], PawnAtt[128], Between[64*64], Line[64*64]; static int CastleMask[64];
static const U64 FileA=0x0101010101010101ULL, FileH=0x8080808080808080ULL, Rank1=0xFF, Rank3=0xFF0000, Rank6=0xFF0000000000ULL, Rank8=0xFF00000000000000ULL;
static bool ok(int f,int r){ return (unsigned)f<8 && (unsigned)r<8; }
static U64 ray(int sq,U64 occ,int df,int dr){ int f=sq&7,r=sq>>3; U64 a=0; for(;;){ f+=df; r+=dr; if(!ok(f,r))break; int s=r*8+f; a|=1ULL<<s; if(occ>>s&1)break;} return a; }
static U64 nrook(int s,U64 o){ return ray(s,o,1,0)|ray(s,o,-1,0)|ray(s,o,0,1)|ray(s,o,0,-1); }
static U64 nbish(int s,U64 o){ return ray(s,o,1,1)|ray(s,o,-1,1)|ray(s,o,1,-1)|ray(s,o,-1,-1); }

static U64 RMask[64],BMask[64],RMagic[64],BMagic[64]; static int ROff[64],BOff[64],RShift[64],BShift[64];
static std::vector<U64> RT,BT,PRT,PBT;
static U64 subset(int i,U64 m){ U64 r=0; int k=0; while(m){ int s=tz(m); m&=m-1; if(i>>k&1) r|=1ULL<<s; k++; } return r; }
static U64 seed=0x9E3779B97F4A7C15ULL;
static U64 rnd(){ seed^=seed>>12; seed^=seed<<25; seed^=seed>>27; return seed*2685821657736338717ULL; }
static void findMagic(int s,U64 mask,int off,std::vector<U64>&t,U64*mg,int*sh,bool rook){
  int bits=pc(mask), n=1<<bits; std::vector<U64> occ(n),att(n),used(n); std::vector<int> ep(n,0); int e=0;
  for(int i=0;i<n;i++){ occ[i]=subset(i,mask); att[i]=rook?nrook(s,occ[i]):nbish(s,occ[i]); }
  for(;;){ U64 m=rnd()&rnd()&rnd(); if(pc((mask*m)&0xFF00000000000000ULL)<6)continue; e++; bool good=true;
    for(int i=0;i<n&&good;i++){ int idx=(int)((occ[i]*m)>>(64-bits)); if(ep[idx]!=e){ep[idx]=e;used[idx]=att[i];} else if(used[idx]!=att[i]) good=false; }
    if(!good)continue; mg[s]=m; sh[s]=64-bits; for(int i=0;i<n;i++) t[off+(int)((occ[i]*m)>>(64-bits))]=att[i]; return; }
}
static void init(){
  int kn[]={1,2,2,1,-1,-2,-2,-1}, kr[]={2,1,-1,-2,-2,-1,1,2};
  for(int sq=0;sq<64;sq++){ int f=sq&7,r=sq>>3;
    for(int i=0;i<8;i++) if(ok(f+kn[i],r+kr[i])) Knight[sq]|=1ULL<<((r+kr[i])*8+f+kn[i]);
    for(int df=-1;df<=1;df++)for(int dr=-1;dr<=1;dr++) if((df|dr)&&ok(f+df,r+dr)) King[sq]|=1ULL<<((r+dr)*8+f+df);
    if(ok(f-1,r+1))PawnAtt[sq]|=1ULL<<(sq+7); if(ok(f+1,r+1))PawnAtt[sq]|=1ULL<<(sq+9);
    if(ok(f-1,r-1))PawnAtt[64+sq]|=1ULL<<(sq-9); if(ok(f+1,r-1))PawnAtt[64+sq]|=1ULL<<(sq-7); }
  for(int a=0;a<64;a++)for(int b=0;b<64;b++){ if(a==b)continue; U64 bb=1ULL<<b, ra=nrook(a,0), ba=nbish(a,0);
    if(ra&bb){ Between[a*64+b]=nrook(a,bb)&nrook(b,1ULL<<a); Line[a*64+b]=(ra&nrook(b,0))|(1ULL<<a)|bb; }
    else if(ba&bb){ Between[a*64+b]=nbish(a,bb)&nbish(b,1ULL<<a); Line[a*64+b]=(ba&nbish(b,0))|(1ULL<<a)|bb; } }
  for(int i=0;i<64;i++)CastleMask[i]=15; CastleMask[0]=15&~2; CastleMask[7]=15&~1; CastleMask[4]=15&~3; CastleMask[56]=15&~8; CastleMask[63]=15&~4; CastleMask[60]=15&~12;
  int rs=0,bs=0;
  for(int s=0;s<64;s++){ int f=s&7,r=s>>3; U64 rm=0;
    for(int q=f+1;q<7;q++)rm|=1ULL<<(r*8+q); for(int q=f-1;q>0;q--)rm|=1ULL<<(r*8+q);
    for(int q=r+1;q<7;q++)rm|=1ULL<<(q*8+f); for(int q=r-1;q>0;q--)rm|=1ULL<<(q*8+f);
    RMask[s]=rm; BMask[s]=nbish(s,0)&~(FileA|FileH|Rank1|Rank8); ROff[s]=rs; rs+=1<<pc(RMask[s]); BOff[s]=bs; bs+=1<<pc(BMask[s]); }
  RT.assign(rs,0); BT.assign(bs,0); PRT.assign(rs,0); PBT.assign(bs,0);
  for(int s=0;s<64;s++){ findMagic(s,RMask[s],ROff[s],RT,RMagic,RShift,true); findMagic(s,BMask[s],BOff[s],BT,BMagic,BShift,false);
    for(int i=0;i<(1<<pc(RMask[s]));i++) PRT[ROff[s]+i]=nrook(s,subset(i,RMask[s]));
    for(int i=0;i<(1<<pc(BMask[s]));i++) PBT[BOff[s]+i]=nbish(s,subset(i,BMask[s])); }
}
struct Board { U64 Pc[12]; U64 Side[2]; U64 Occ; U64 R90,R45,R135; uint8_t Mb[64]; int Stm,Castle,Ep; };
static Board fromFen(const std::string& fen){ Board b; memset(&b,0,sizeof b); b.Ep=-1; size_t i=0; int r=7,f=0;
  for(;fen[i]!=' ';i++){ char ch=fen[i]; if(ch=='/'){r--;f=0;} else if(ch>='1'&&ch<='8') f+=ch-'0'; else { int c=(ch>='A'&&ch<='Z')?0:1; int t=std::string("pnbrqk").find((char)tolower(ch)); int sq=r*8+f; b.Pc[c*6+t]|=1ULL<<sq; b.Mb[sq]=c*6+t+1; f++; } }
  i++; b.Stm=fen[i]=='w'?0:1; i+=2; for(;fen[i]!=' ';i++){ if(fen[i]=='K')b.Castle|=1; if(fen[i]=='Q')b.Castle|=2; if(fen[i]=='k')b.Castle|=4; if(fen[i]=='q')b.Castle|=8; }
  i++; if(fen[i]!='-') b.Ep=(fen[i+1]-'1')*8+(fen[i]-'a');
  for(int k=0;k<6;k++){ b.Side[0]|=b.Pc[k]; b.Side[1]|=b.Pc[6+k]; } b.Occ=b.Side[0]|b.Side[1]; return b; }

// ---- rotated tables ----
static U64 RotBit[4*64], RLMask[4*64]; static int RShiftL[4*64]; static std::vector<U64> RotAtt(4*64*256);
static void initRotated(){
  std::vector<int> lines[4][15]; int cnt[4]={8,8,15,15};
  for(int r=0;r<8;r++)for(int f=0;f<8;f++){ int s=r*8+f; lines[0][r].push_back(s); lines[1][f].push_back(s); lines[2][f-r+7].push_back(s); lines[3][f+r].push_back(s); }
  for(int d=0;d<4;d++){ int start=0; for(int li=0;li<cnt[d];li++){ auto& L=lines[d][li]; int n=L.size();
    for(int p=0;p<n;p++){ int s=L[p]; RotBit[d*64+s]=1ULL<<(start+p); RShiftL[d*64+s]=start; RLMask[d*64+s]=(1ULL<<n)-1;
      for(int st=0;st<256;st++){ U64 a=0; for(int q=p+1;q<n;q++){ a|=1ULL<<L[q]; if(st>>q&1)break; } for(int q=p-1;q>=0;q--){ a|=1ULL<<L[q]; if(st>>q&1)break; } RotAtt[(d*64+s)*256+st]=a; } }
    start+=n; } }
}
static void fullRotate(Board& b){ b.R90=b.R45=b.R135=0; U64 o=b.Occ; while(o){ int s=tz(o); o&=o-1; b.R90|=RotBit[64+s]; b.R45|=RotBit[128+s]; b.R135|=RotBit[192+s]; } }
// ---- classical rays ----
static U64 Rays[8*64];
static void initClassical(){ int df[]={0,1,1,-1,0,-1,-1,1}, dr[]={1,0,1,1,-1,0,-1,-1}; for(int d=0;d<8;d++)for(int s=0;s<64;s++) Rays[d*64+s]=ray(s,0,df[d],dr[d]); }
// ---- hyperbola ----
static U64 HQMask[3*64]; static uint8_t FirstRank[8*64];
static void initHQ(){ for(int s=0;s<64;s++){ HQMask[s]=ray(s,0,0,1)|ray(s,0,0,-1); HQMask[64+s]=ray(s,0,1,1)|ray(s,0,-1,-1); HQMask[128+s]=ray(s,0,-1,1)|ray(s,0,1,-1); }
  for(int f=0;f<8;f++)for(int o=0;o<64;o++) FirstRank[f*64+o]=(uint8_t)(ray(f,(U64)o<<1,1,0)|ray(f,(U64)o<<1,-1,0)); }

struct NaiveS { static constexpr bool rot=false; static const char* name(){return "naive-loop";}
  static U64 rook(int s,U64 o,const Board&){ return nrook(s,o); } static U64 bishop(int s,U64 o,const Board&){ return nbish(s,o); } };
struct ClassicalS { static constexpr bool rot=false; static const char* name(){return "classical-ray";}
  static inline U64 pos(int d,int s,U64 o){ U64 a=Rays[d*64+s], b=a&o; if(b) a^=Rays[d*64+tz(b)]; return a; }
  static inline U64 neg(int d,int s,U64 o){ U64 a=Rays[d*64+s], b=a&o; if(b) a^=Rays[d*64+(63-std::countl_zero(b))]; return a; }
  static U64 rook(int s,U64 o,const Board&){ return pos(0,s,o)|pos(1,s,o)|neg(4,s,o)|neg(5,s,o); }
  static U64 bishop(int s,U64 o,const Board&){ return pos(2,s,o)|pos(3,s,o)|neg(6,s,o)|neg(7,s,o); } };
struct RotatedS { static constexpr bool rot=true; static const char* name(){return "rotated";}
  static inline U64 look(int d,int s,U64 r){ int i=d*64+s; return RotAtt[i*256+(int)((r>>RShiftL[i])&RLMask[i])]; }
  static U64 rook(int s,U64 o,const Board& b){ U64 r90=b.R90, d=o^b.Occ; while(d){ int q=tz(d); d&=d-1; r90^=RotBit[64+q]; } return look(0,s,o)|look(1,s,r90); }
  static U64 bishop(int s,U64 o,const Board& b){ U64 r45=b.R45,r135=b.R135,d=o^b.Occ; while(d){ int q=tz(d); d&=d-1; r45^=RotBit[128+q]; r135^=RotBit[192+q]; } return look(2,s,r45)|look(3,s,r135); } };
struct KoggeS { static constexpr bool rot=false; static const char* name(){return "kogge-stone";}
  static constexpr U64 NA=0xfefefefefefefefeULL, NH=0x7f7f7f7f7f7f7f7fULL;
  static inline U64 N(U64 g,U64 p){ g|=p&(g<<8); p&=p<<8; g|=p&(g<<16); p&=p<<16; g|=p&(g<<32); return g<<8; }
  static inline U64 S(U64 g,U64 p){ g|=p&(g>>8); p&=p>>8; g|=p&(g>>16); p&=p>>16; g|=p&(g>>32); return g>>8; }
  static inline U64 E(U64 g,U64 p){ p&=NA; g|=p&(g<<1); p&=p<<1; g|=p&(g<<2); p&=p<<2; g|=p&(g<<4); return (g<<1)&NA; }
  static inline U64 W(U64 g,U64 p){ p&=NH; g|=p&(g>>1); p&=p>>1; g|=p&(g>>2); p&=p>>2; g|=p&(g>>4); return (g>>1)&NH; }
  static inline U64 NE(U64 g,U64 p){ p&=NA; g|=p&(g<<9); p&=p<<9; g|=p&(g<<18); p&=p<<18; g|=p&(g<<36); return (g<<9)&NA; }
  static inline U64 SE(U64 g,U64 p){ p&=NA; g|=p&(g>>7); p&=p>>7; g|=p&(g>>14); p&=p>>14; g|=p&(g>>28); return (g>>7)&NA; }
  static inline U64 NW(U64 g,U64 p){ p&=NH; g|=p&(g<<7); p&=p<<7; g|=p&(g<<14); p&=p<<14; g|=p&(g<<28); return (g<<7)&NH; }
  static inline U64 SW(U64 g,U64 p){ p&=NH; g|=p&(g>>9); p&=p>>9; g|=p&(g>>18); p&=p>>18; g|=p&(g>>36); return (g>>9)&NH; }
  static U64 rook(int s,U64 o,const Board&){ U64 g=1ULL<<s,e=~o; return N(g,e)|S(g,e)|E(g,e)|W(g,e); }
  static U64 bishop(int s,U64 o,const Board&){ U64 g=1ULL<<s,e=~o; return NE(g,e)|SE(g,e)|NW(g,e)|SW(g,e); } };
struct HyperbolaS { static constexpr bool rot=false; static const char* name(){return "hyperbola";}
  static inline U64 line(U64 o,U64 m,U64 s){ U64 f=o&m, r=__builtin_bswap64(f); f-=s; r-=__builtin_bswap64(s); f^=__builtin_bswap64(r); return f&m; }
  static inline U64 rank(int s,U64 o){ int sh=s&56; return (U64)FirstRank[(s&7)*64+(int)((o>>(sh+1))&63)]<<sh; }
  static U64 rook(int s,U64 o,const Board&){ return line(o,HQMask[s],1ULL<<s)|rank(s,o); }
  static U64 bishop(int s,U64 o,const Board&){ return line(o,HQMask[64+s],1ULL<<s)|line(o,HQMask[128+s],1ULL<<s); } };
struct MagicS { static constexpr bool rot=false; static const char* name(){return "magic";}
  static U64 rook(int s,U64 o,const Board&){ return RT[ROff[s]+(int)(((o&RMask[s])*RMagic[s])>>RShift[s])]; }
  static U64 bishop(int s,U64 o,const Board&){ return BT[BOff[s]+(int)(((o&BMask[s])*BMagic[s])>>BShift[s])]; } };
struct PextS { static constexpr bool rot=false; static const char* name(){return "pext";}
  __attribute__((target("bmi2"))) static U64 rook(int s,U64 o,const Board&){ return PRT[ROff[s]+_pext_u64(o,RMask[s])]; }
  __attribute__((target("bmi2"))) static U64 bishop(int s,U64 o,const Board&){ return PBT[BOff[s]+_pext_u64(o,BMask[s])]; } };
template<class S> static inline void tg(Board& b,int q){ if constexpr(S::rot){ b.R90^=RotBit[64+q]; b.R45^=RotBit[128+q]; b.R135^=RotBit[192+q]; } }
template<class S> static inline void make(Board& b,int m){ int from=m&63,to=(m>>6)&63,fl=m>>12,us=b.Stm,them=us^1,p=b.Mb[from]-1; U64 fb=1ULL<<from,tb=1ULL<<to; b.Ep=-1;
  if(fl&4){ if(fl==5){ int cs=to^8; U64 cb=1ULL<<cs; b.Pc[them*6]^=cb; b.Side[them]^=cb; b.Mb[cs]=0; b.Occ^=cb^tb; tg<S>(b,cs); tg<S>(b,to); }
            else { int cap=b.Mb[to]-1; b.Pc[cap]^=tb; b.Side[them]^=tb; } } else { b.Occ^=tb; tg<S>(b,to); }
  b.Occ^=fb; tg<S>(b,from); b.Pc[p]^=fb|tb; b.Side[us]^=fb|tb; b.Mb[from]=0; b.Mb[to]=p+1;
  if(fl&8){ int np=us*6+(fl&3)+1; b.Pc[p]^=tb; b.Pc[np]^=tb; b.Mb[to]=np+1; }
  else if(fl==1) b.Ep=(from+to)>>1;
  else if(fl==2||fl==3){ int rf,rt; if(fl==2){rf=to+1;rt=to-1;}else{rf=to-2;rt=to+1;} U64 rb=(1ULL<<rf)|(1ULL<<rt); b.Pc[us*6+3]^=rb; b.Side[us]^=rb; b.Occ^=rb; tg<S>(b,rf); tg<S>(b,rt); b.Mb[rt]=b.Mb[rf]; b.Mb[rf]=0; }
  b.Castle&=CastleMask[from]&CastleMask[to]; b.Stm=them; }

// Optimization barrier: forces the made board to exist in memory, so the compiler cannot drop
// leaf moves whose result is unused (the C# JIT does not perform this elimination).
static inline void keep(Board& x){ asm volatile("" : : "r"(&x) : "memory"); }
template<class S> struct G {
  static inline int Mv(int f,int t,int fl){ return f|(t<<6)|(fl<<12); }
  static inline U64 attackers(const Board&b,int sq,int by,U64 occ){ int o=by*6; return (PawnAtt[(by^1)*64+sq]&b.Pc[o])|(Knight[sq]&b.Pc[o+1])|(King[sq]&b.Pc[o+5])|(S::bishop(sq,occ,b)&(b.Pc[o+2]|b.Pc[o+4]))|(S::rook(sq,occ,b)&(b.Pc[o+3]|b.Pc[o+4])); }
  static inline bool attacked(const Board&b,int sq,int by,U64 occ){ int o=by*6; if(PawnAtt[(by^1)*64+sq]&b.Pc[o])return true; if(Knight[sq]&b.Pc[o+1])return true; if(King[sq]&b.Pc[o+5])return true; U64 q=b.Pc[o+4]; if(S::bishop(sq,occ,b)&(b.Pc[o+2]|q))return true; return (S::rook(sq,occ,b)&(b.Pc[o+3]|q))!=0; }
  static inline int emit(int*l,int n,int from,U64 t,U64 th){ while(t){ int s=tz(t); t&=t-1; l[n++]=Mv(from,s,(th>>s&1)?4:0);} return n; }
  static inline int promo(int*l,int n,int f,int t,int cap){ int b=8|cap; l[n++]=Mv(f,t,b|3); l[n++]=Mv(f,t,b); l[n++]=Mv(f,t,b|1); l[n++]=Mv(f,t,b|2); return n; }
  static inline int pset(int*l,int n,U64 to,int d,int fl,U64 pin,int k){ while(to){ int t=tz(to); to&=to-1; int f=t-d; if((pin>>f&1)&&!(Line[k*64+f]>>t&1))continue; l[n++]=Mv(f,t,fl);} return n; }
  static inline int prset(int*l,int n,U64 to,int d,int cap,U64 pin,int k){ while(to){ int t=tz(to); to&=to-1; int f=t-d; if((pin>>f&1)&&!(Line[k*64+f]>>t&1))continue; n=promo(l,n,f,t,cap);} return n; }
  static bool epLegal(const Board&b,int f,int t,U64 cm){ int us=b.Stm,them=us^1,cs=t^8; if(!(cm&((1ULL<<t)|(1ULL<<cs))))return false; int k=tz(b.Pc[us*6+5]);
    U64 occ=b.Occ^(1ULL<<f)^(1ULL<<cs)^(1ULL<<t); int o=them*6; U64 q=b.Pc[o+4]; return !(S::rook(k,occ,b)&(b.Pc[o+3]|q)) && !(S::bishop(k,occ,b)&(b.Pc[o+2]|q)); }
  static int pawns(const Board&b,int*l,int n,U64 cm,U64 pin,int k,bool check){ int us=b.Stm; U64 p=b.Pc[us*6],e=~b.Occ,th=b.Side[us^1],pr=us==0?Rank8:Rank1; int up=us==0?8:-8; U64 p1,p2,cl,cr;
    if(us==0){ p1=(p<<8)&e; p2=((p1&Rank3)<<8)&e; cl=((p&~FileA)<<7)&th; cr=((p&~FileH)<<9)&th; } else { p1=(p>>8)&e; p2=((p1&Rank6)>>8)&e; cl=((p&~FileA)>>9)&th; cr=((p&~FileH)>>7)&th; }
    int dl=us==0?7:-9, dr=us==0?9:-7; p1&=cm; p2&=cm; cl&=cm; cr&=cm;
    n=pset(l,n,p1&~pr,up,0,pin,k); n=pset(l,n,p2,2*up,1,pin,k); n=pset(l,n,cl&~pr,dl,4,pin,k); n=pset(l,n,cr&~pr,dr,4,pin,k);
    n=prset(l,n,p1&pr,up,0,pin,k); n=prset(l,n,cl&pr,dl,4,pin,k); n=prset(l,n,cr&pr,dr,4,pin,k);
    if(b.Ep>=0){ U64 fr=PawnAtt[(us^1)*64+b.Ep]&p; while(fr){ int f=tz(fr); fr&=fr-1; if(!check||epLegal(b,f,b.Ep,cm)) l[n++]=Mv(f,b.Ep,5);} } return n; }
  static int castles(const Board&b,int*l,int n,int us){ int th=us^1; U64 o=b.Occ;
    if(us==0){ if((b.Castle&1)&&!(o&0x60ULL)&&!attacked(b,4,th,o)&&!attacked(b,5,th,o)&&!attacked(b,6,th,o)) l[n++]=Mv(4,6,2);
               if((b.Castle&2)&&!(o&0xEULL)&&!attacked(b,4,th,o)&&!attacked(b,3,th,o)&&!attacked(b,2,th,o)) l[n++]=Mv(4,2,3); }
    else { if((b.Castle&4)&&!(o&0x6000000000000000ULL)&&!attacked(b,60,th,o)&&!attacked(b,61,th,o)&&!attacked(b,62,th,o)) l[n++]=Mv(60,62,2);
           if((b.Castle&8)&&!(o&0x0E00000000000000ULL)&&!attacked(b,60,th,o)&&!attacked(b,59,th,o)&&!attacked(b,58,th,o)) l[n++]=Mv(60,58,3); } return n; }
  static int pseudo(const Board&b,int*l){ int us=b.Stm,o=us*6,n=0; U64 own=b.Side[us],th=b.Side[us^1],occ=b.Occ,no=~own;
    n=pawns(b,l,n,~0ULL,0,64,false); U64 x=b.Pc[o+1]; while(x){int s=tz(x);x&=x-1;n=emit(l,n,s,Knight[s]&no,th);}
    x=b.Pc[o+2]|b.Pc[o+4]; while(x){int s=tz(x);x&=x-1;n=emit(l,n,s,S::bishop(s,occ,b)&no,th);}
    x=b.Pc[o+3]|b.Pc[o+4]; while(x){int s=tz(x);x&=x-1;n=emit(l,n,s,S::rook(s,occ,b)&no,th);}
    int k=tz(b.Pc[o+5]); n=emit(l,n,k,King[k]&no,th); return castles(b,l,n,us); }
  static int legal(const Board&b,int*l){ int us=b.Stm,them=us^1,o=us*6,t6=them*6,n=0; U64 own=b.Side[us],th=b.Side[them],occ=b.Occ,no=~own; int k=tz(b.Pc[o+5]); U64 kb=1ULL<<k;
    U64 chk=attackers(b,k,them,occ); U64 kt=King[k]&no, onk=occ^kb; while(kt){int t=tz(kt);kt&=kt-1; if(!attacked(b,t,them,onk)) l[n++]=Mv(k,t,(th>>t&1)?4:0);}
    if(chk&(chk-1)) return n; U64 cm=~0ULL; if(chk) cm=chk|Between[k*64+tz(chk)];
    U64 pin=0,rq=b.Pc[t6+3]|b.Pc[t6+4],bq=b.Pc[t6+2]|b.Pc[t6+4];
    U64 ra=S::rook(k,occ,b),bl=ra&own,pn=(ra^S::rook(k,occ^bl,b))&rq; while(pn){int p=tz(pn);pn&=pn-1;pin|=Between[k*64+p]&own;}
    U64 ba=S::bishop(k,occ,b); bl=ba&own; pn=(ba^S::bishop(k,occ^bl,b))&bq; while(pn){int p=tz(pn);pn&=pn-1;pin|=Between[k*64+p]&own;}
    n=pawns(b,l,n,cm,pin,k,true); U64 tg=no&cm; U64 x=b.Pc[o+1]&~pin; while(x){int s=tz(x);x&=x-1;n=emit(l,n,s,Knight[s]&tg,th);}
    x=b.Pc[o+2]|b.Pc[o+4]; while(x){int s=tz(x);x&=x-1;U64 a=S::bishop(s,occ,b)&tg; if(pin>>s&1)a&=Line[k*64+s]; n=emit(l,n,s,a,th);}
    x=b.Pc[o+3]|b.Pc[o+4]; while(x){int s=tz(x);x&=x-1;U64 a=S::rook(s,occ,b)&tg; if(pin>>s&1)a&=Line[k*64+s]; n=emit(l,n,s,a,th);}
    if(!chk) n=castles(b,l,n,us); return n; }
  static int64_t perftPseudo(const Board&b,int d){ int l[256]; int n=pseudo(b,l); int64_t c=0; int us=b.Stm;
    for(int i=0;i<n;i++){ Board x=b; make<S>(x,l[i]); keep(x); if(attacked(x,tz(x.Pc[us*6+5]),us^1,x.Occ))continue; c+=d==1?1:perftPseudo(x,d-1);} return c; }
  static int64_t perftLegal(const Board&b,int d){ int l[256]; int n=legal(b,l); int64_t c=0; for(int i=0;i<n;i++){ Board x=b; make<S>(x,l[i]); keep(x); c+=d==1?1:perftLegal(x,d-1);} return c; }
  static int64_t perftBulk(const Board&b,int d){ int l[256]; int n=legal(b,l); if(d==1)return n; int64_t c=0; for(int i=0;i<n;i++){ Board x=b; make<S>(x,l[i]); keep(x); c+=perftBulk(x,d-1);} return c; }
};

struct Pos { const char* name; const char* fen; int depth; int64_t nodes; int vdepth; int64_t vnodes; };
static Pos P[]={ {"start","rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",6,119060324,5,4865609},
 {"kiwipete","r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1",5,193690690,4,4085603},
 {"pos3","8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1",6,11030083,4,43238},
 {"pos4","r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1",5,15833292,4,422333},
 {"pos5","rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8",5,89941194,4,2103487},
 {"pos6","r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10",5,164075551,4,3894594} };

static std::string cpuName(){ FILE* f=fopen("/proc/cpuinfo","r"); char line[512]; std::string r="unknown"; if(!f){ const char* e=getenv("BENCH_CPU_NAME"); if(e) r=e; for(auto& ch:r) if(ch==',') ch=' '; return r; } while(fgets(line,512,f)){ if(!strncmp(line,"model name",10)){ r=strchr(line,':')+2; r.erase(r.find_last_not_of("\n")+1); break; } } fclose(f); return r; }
static Board load(const char* fen){ Board b=fromFen(fen); fullRotate(b); return b; }
static bool allOk=true;
template<class S> void validate(){
  for(auto& p:P){ Board b=load(p.fen); int64_t a=G<S>::perftPseudo(b,p.vdepth), c=G<S>::perftLegal(b,p.vdepth), e=G<S>::perftBulk(b,p.vdepth);
    bool ok=a==p.vnodes&&c==p.vnodes&&e==p.vnodes; allOk&=ok;
    printf("%-14s %-9s d%d expected %12lld pseudo %12lld legal %12lld bulk %12lld %s\n",S::name(),p.name,p.vdepth,(long long)p.vnodes,(long long)a,(long long)c,(long long)e,ok?"OK":"FAIL"); }
}
template<class S> void bench(int reps,const std::string& cpu){
  const char* strats[]={"pseudo","legal","legal-bulk"};
  for(int si=0;si<3;si++) for(auto& p:P){ Board b=load(p.fen); auto run=[&]()->int64_t{ return si==0?G<S>::perftPseudo(b,p.depth):si==1?G<S>::perftLegal(b,p.depth):G<S>::perftBulk(b,p.depth); };
    int64_t nodes=run(); if(nodes!=p.nodes){ fprintf(stderr,"MISMATCH %s %s %s %lld\n",S::name(),strats[si],p.name,(long long)nodes); exit(1);} std::vector<double> t;
    for(int r=0;r<reps;r++){ auto a=std::chrono::steady_clock::now(); nodes=run(); t.push_back(std::chrono::duration<double>(std::chrono::steady_clock::now()-a).count()); }
    std::sort(t.begin(),t.end()); double med=t[t.size()/2];
    printf("%s,C++ g++ -O3 -march=native,native,unsafe,%s,%s,%s,%d,%lld,%.4f,%.2f,%.4f,%.4f\n",cpu.c_str(),S::name(),strats[si],p.name,p.depth,(long long)nodes,med,nodes/med/1e6,t.front(),t.back()); fflush(stdout); }
}
int main(int argc,char**argv){
  std::string mode=argc>1?argv[1]:"validate"; int reps=argc>2?atoi(argv[2]):3;
  init(); initRotated(); initClassical(); initHQ(); std::string cpu=cpuName(); bool bmi2=__builtin_cpu_supports("bmi2");
  if(mode=="validate"){ validate<NaiveS>(); validate<ClassicalS>(); validate<RotatedS>(); validate<KoggeS>(); validate<HyperbolaS>(); validate<MagicS>(); if(bmi2) validate<PextS>();
    printf(allOk?"ALL OK\n":"FAILURES\n"); return allOk?0:1; }
  printf("cpu,runtime,build,tables,backend,strategy,position,depth,nodes,median_s,mnps,min_s,max_s\n");
  bench<ClassicalS>(reps,cpu); bench<RotatedS>(reps,cpu); bench<KoggeS>(reps,cpu); bench<HyperbolaS>(reps,cpu); bench<MagicS>(reps,cpu); if(bmi2) bench<PextS>(reps,cpu); bench<NaiveS>(reps,cpu);
}
