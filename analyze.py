# Summarise benchmark CSVs into LaTeX tables. Usage: python3 analyze.py <results_dir> <out_dir>
import csv, sys, os, math, statistics as st
rd, od = sys.argv[1], sys.argv[2]; os.makedirs(od, exist_ok=True)
suffix = sys.argv[3] if len(sys.argv) > 3 else ""
def load(name):
    p = os.path.join(rd, name)
    if not os.path.exists(p): return []
    with open(p) as f: return list(csv.DictReader(f))
order = ["naive-loop","classical-ray","rotated","kogge-stone","hyperbola","magic","pext"]
label = {"naive-loop":"Naive loop","classical-ray":"Classical rays","rotated":"Rotated","kogge-stone":"Kogge--Stone","hyperbola":"Hyperbola Q.","magic":"Magic","pext":"PEXT"}
def gmean(xs): return math.exp(sum(math.log(x) for x in xs)/len(xs))
# micro
micro = {}
for t in ["safe","unsafe"]:
    for r in load(f"micro_{t}.csv"): micro[(t, r["backend"])] = float(r["mcalls_per_s"])
# perft
perft = {}
for t,fn in [("safe","perft_safe.csv"),("unsafe","perft_unsafe.csv"),("cpp","perft_cpp7.csv" if os.path.exists(os.path.join(rd,"perft_cpp7.csv")) else "perft_cpp.csv")]:
    for r in load(fn):
        perft.setdefault((t, r["backend"], r["strategy"]), {})[r["position"]] = float(r["mnps"])
positions = ["start","kiwipete","pos3","pos4","pos5","pos6"]
def g(t,b,s):
    d = perft.get((t,b,s));
    if not d or len(d) < 6: return None
    return gmean([d[p] for p in positions])
out = []
out.append("% micro: queen attacks, million per second\n\\begin{tabular}{lrrr}\n\\toprule\nMethod & Bounds-checked & Unchecked & Ratio \\\\\n\\midrule")
for b in order:
    s, u = micro.get(("safe",b)), micro.get(("unsafe",b))
    if s and u: out.append(f"{label[b]} & {s:.0f} & {u:.0f} & {u/s:.2f} \\\\")
out.append("\\bottomrule\n\\end{tabular}")
open(os.path.join(od,f"tab_micro{suffix}.tex"),"w").write("\n".join(out)+"\n")
out = ["\\begin{tabular}{l rrr rrr rrr}\n\\toprule\n & \\multicolumn{3}{c}{C\\#, bounds-checked} & \\multicolumn{3}{c}{C\\#, unchecked} & \\multicolumn{3}{c}{C++} \\\\\n\\cmidrule(lr){2-4}\\cmidrule(lr){5-7}\\cmidrule(lr){8-10}\nMethod & \\textsf{pseudo} & \\textsf{legal} & \\textsf{bulk} & \\textsf{pseudo} & \\textsf{legal} & \\textsf{bulk} & \\textsf{pseudo} & \\textsf{legal} & \\textsf{bulk} \\\\\n\\midrule"]
for b in order:
    cells = []
    for t in ["safe","unsafe","cpp"]:
        for st in ["pseudo","legal","legal-bulk"]:
            v = g(t,b,st); cells.append(f"{v:.1f}" if v else "--")
    out.append(f"{label[b]} & " + " & ".join(cells) + " \\\\")
out.append("\\bottomrule\n\\end{tabular}")
open(os.path.join(od,f"tab_perft{suffix}.tex"),"w").write("\n".join(out)+"\n")
# per-position table, unchecked, legal-bulk and pseudo for magic/pext/rotated
summary = {}
for t in ["safe","unsafe","cpp"]:
    for b in order:
        for s in ["pseudo","legal","legal-bulk"]:
            v = g(t,b,s)
            if v: summary[f"{t}/{b}/{s}"] = round(v,2)
for k,v in micro.items(): summary[f"micro/{k[0]}/{k[1]}"] = v
for k,d in perft.items():
    for p,v in d.items(): summary[f"pos/{k[0]}/{k[1]}/{k[2]}/{p}"] = v
import json; json.dump(summary, open(os.path.join(od,"summary.json"),"w"), indent=1)
print(open(os.path.join(od,f"tab_micro{suffix}.tex")).read()); print(open(os.path.join(od,f"tab_perft{suffix}.tex")).read())
