import json, sys, matplotlib
matplotlib.use("Agg"); import matplotlib.pyplot as plt
s = json.load(open(sys.argv[1]))
order = ["naive-loop","classical-ray","rotated","kogge-stone","hyperbola","magic","pext"]
lab = ["Naive\nloop","Classical\nrays","Rotated","Kogge–\nStone","Hyperbola\nQ.","Magic","PEXT"]
safe = [s[f"safe/{b}/legal-bulk"] for b in order]; uns = [s[f"unsafe/{b}/legal-bulk"] for b in order]; cpp = [s[f"cpp/{b}/legal-bulk"] for b in order]
fig, ax = plt.subplots(figsize=(7.2, 3.4))
x = range(len(order)); w = 0.27
ax.bar([i - w for i in x], safe, w, label="C#, bounds-checked", color="#9db4d0")
ax.bar([i for i in x], uns, w, label="C#, unchecked", color="#2f5d8a")
ax.bar([i + w for i in x], cpp, w, label="C++", color="#b5562f")
ax.set_xticks(list(x)); ax.set_xticklabels(lab, fontsize=8)
ax.set_ylabel("Mnps (geometric mean)"); ax.set_ylim(0, max(cpp)*1.15)
ax.spines[["top","right"]].set_visible(False)
ax.legend(fontsize=7.5, frameon=False, ncol=3, loc="upper left")
fig.tight_layout(); fig.savefig(sys.argv[2]); fig.savefig(sys.argv[2].replace(".pdf", ".png"), dpi=150)
