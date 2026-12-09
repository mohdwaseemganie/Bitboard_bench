import json, sys, matplotlib
matplotlib.use("Agg"); import matplotlib.pyplot as plt
order = ["naive-loop","classical-ray","rotated","kogge-stone","hyperbola","magic","pext"]
lab = ["Naive\nloop","Classical\nrays","Rotated","Kogge–\nStone","Hyperbola\nQ.","Magic","PEXT"]
fig, axes = plt.subplots(1, 2, figsize=(10, 3.6), sharey=False)
for ax, (path, title) in zip(axes, [(sys.argv[1], "(a) Intel Core i5-7300U (laptop)"), (sys.argv[2], "(b) Intel Xeon, Emerald Rapids (cloud)")]):
    s = json.load(open(path))
    safe = [s[f"safe/{b}/legal-bulk"] for b in order]; uns = [s[f"unsafe/{b}/legal-bulk"] for b in order]; cpp = [s[f"cpp/{b}/legal-bulk"] for b in order]
    x = range(len(order)); w = 0.27
    ax.bar([i - w for i in x], safe, w, label="C#, bounds-checked", color="#9db4d0")
    ax.bar(list(x), uns, w, label="C#, unchecked", color="#2f5d8a")
    ax.bar([i + w for i in x], cpp, w, label="C++", color="#b5562f")
    ax.set_xticks(list(x)); ax.set_xticklabels(lab, fontsize=7.5)
    ax.set_title(title, fontsize=9); ax.set_ylim(0, max(cpp) * 1.18)
    ax.spines[["top","right"]].set_visible(False)
axes[0].set_ylabel("Mnps (geometric mean)")
axes[0].legend(fontsize=7.5, frameon=False, ncol=3, loc="upper left")
fig.tight_layout(); fig.savefig(sys.argv[3]); fig.savefig(sys.argv[3].replace(".pdf", ".png"), dpi=150)
