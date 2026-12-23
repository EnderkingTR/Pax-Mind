"""Runs the data pipelines that hang on the map, in the order they need each other (about two minutes).

Usage (from the project root):  tools/mapgen/.venv/Scripts/python.exe tools/build_data.py [--no-society]
"""
import subprocess
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
STEPS = ["society", "economy", "politics", "military", "diplomacy", "buildings"]

for step in STEPS:
    if step == "society" and "--no-society" in sys.argv:
        continue
    r = subprocess.run([sys.executable, "-X", "utf8", "build.py"], cwd=TOOLS / step, capture_output=True, text=True, encoding="utf-8")
    lines = [x for x in r.stdout.strip().splitlines() if x.strip()]
    print(f"{step}: {lines[-1] if lines else ''}", flush=True)
    if r.returncode:
        sys.exit(f"{step} failed\n{r.stderr or r.stdout[-2000:]}")
