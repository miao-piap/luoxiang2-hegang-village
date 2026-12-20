#!/usr/bin/env python3
"""Architecture audit for Luo2 - run every stage, numbers must
not get worse (Docs/ARCHITECTURE-AUDIT-AND-PLAN-20261220.md).
Usage: python3 Tools/architecture_audit.py [--strict]
--strict exits 1 when a hard rule is broken:
  * PlayerPrefs outside SaveService.cs
  * bare sortingOrder numbers (use SortingLayers)
  * runtime file > 400 lines / editor file > 600 lines
    (data tables exempt by name)
  * .cs file without .meta
  * missing layer asmdef (Core/Rig2D/Gameplay2D/HotUpdate/Feel)
  * silent-null / runtime-assembly counts above the 2026-12-20
    ratchet (?. 290, null-return 82, AddComponent 198):
    these may only go down, never up
"""
import glob
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(__file__), "..")
os.chdir(ROOT)
cs = sorted(glob.glob("Assets/**/*.cs", recursive=True))
texts = {f: open(f, errors="ignore").read() for f in cs}
lines = {f: t.count("\n") + 1 for f, t in texts.items()}

def count(pat):
    return sum(len(re.findall(pat, t)) for t in texts.values())

runtime = [f for f in cs if "/Editor/" not in f and "AutoTest" not in f]
big = sorted(((lines[f], f) for f in runtime if lines[f] > 400),
             reverse=True)
bare_sorting = [(f, len(re.findall(r"sortingOrder\s*=\s*-?\d+\s*;", t)))
                for f, t in texts.items()]
bare_sorting = [(f, n) for f, n in bare_sorting if n]
prefs_files = [f for f, t in texts.items() if "PlayerPrefs" in t]
missing_meta = [f for f in cs if not os.path.exists(f + ".meta")]
over600 = [(n, f) for n, f in big if n > 400
           and "Catalog" not in f and "Moves" not in f]
editor_big = [(lines[f], f) for f in cs if "/Editor/" in f
              and lines[f] > 600]

print(f"C# files {len(cs)}  lines {sum(lines.values())}")
print(f"runtime >400 lines: {len(big)}")
for n, f in big:
    print(f"  {n:5d} {f}")
print(f"?. {count(r'\?\.')}  null-return {count(r'== null\) return')}"
      f"  AddComponent {count('AddComponent')}"
      f"  new GameObject {count('new GameObject')}")
print(f"bare sortingOrder: {sum(n for _, n in bare_sorting)}"
      f" in {len(bare_sorting)} files")
for f, n in bare_sorting:
    print(f"  {n} {f}")
print(f"PlayerPrefs files: {prefs_files}")
print(f"missing .meta: {missing_meta}")
print(f"asmdef: {glob.glob('Assets/**/*.asmdef', recursive=True)}")
print(f"interfaces: {count(r'interface I')}")

if "--strict" in sys.argv:
    bad = []
    if [f for f in prefs_files if not f.endswith("SaveService.cs")]:
        bad.append("PlayerPrefs outside SaveService")
    if bare_sorting:
        bad.append("bare sortingOrder")
    if over600:
        bad.append(f"runtime files >400: {over600}")
    if editor_big:
        bad.append(f"editor files >600: {editor_big}")
    for need in ["Core/Luo2.Core.asmdef", "Rig2D/Luo2.Rig2D.asmdef",
                 "Gameplay2D/Luo2.Gameplay2D.asmdef",
                 "HotUpdate/Luo2.HotUpdate.asmdef",
                 "Combat/Feel/Luo2.Combat.Feel.asmdef"]:
        if not glob.glob("Assets/**/" + need, recursive=True):
            bad.append("missing asmdef " + need)
    for pat, cap, label in [(r"\?\.", 290, "?."),
                            (r"== null\) return", 82, "null-return"),
                            ("AddComponent", 198, "AddComponent")]:
        if count(pat) > cap:
            bad.append(f"{label} {count(pat)} > ratchet {cap}")
    if missing_meta:
        bad.append("missing .meta")
    if bad:
        print("STRICT FAIL:", "; ".join(bad))
        sys.exit(1)
    print("STRICT OK")
