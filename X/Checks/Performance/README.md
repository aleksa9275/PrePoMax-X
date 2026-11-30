# Smoothness benchmark

`run.py` opens a CAD file (STEP or BREP) in a PrePoMax session with no window, imports more files if given, and times
part picks as the mesh setup dialog takes them (`Selection_Benchmark.py`: select item Part, limited to the first
mesher type, Add): one click per part (`--mode point`) or boxes of `--box` parts (`--mode area`).

```bash
python3 X/Checks/Performance/run.py --app X/Build/artifacts/app-mac/app --model a.stp --import b.stp c.stp --work /tmp/perf --mode area --box 10 --count 1200
```

It prints one JSON line: the opening and import times, the number of picks and selected parts, the total and the first
and last pick times. Results of B025 are in `.project/bugs/B025-selection-of-many-parts.md`.
