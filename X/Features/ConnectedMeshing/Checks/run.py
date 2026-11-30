#!/usr/bin/env python3
"""Runs the connected meshing checks (D071, F001) on a PrePoMax-X application folder:

    python3 X/Features/ConnectedMeshing/Checks/run.py --app X/Build/artifacts/app-mac/app --work DIR

1. Make_Connected_Shells.py writes connected_shells.brep;
2. Test_Connected_Meshing.py meshes it and expects shared nodes;
3. the same with PREPOMAXX_CONNECTED_MESHING=0 expects none (the behaviour of PrePoMax).
"""
import argparse
import os
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent


def run(app, work, script, model=None, **env):
    command = [str(app / 'PrePoMax.com')] + (['-f', str(model)] if model else []) + [
        '-u', 'MM_TON_S_C', '--script', str(HERE / script), '-g', 'No', '-x', 'Yes', '-w', str(work)]
    environment = {**os.environ, 'DOTNET_ROLL_FORWARD': 'Major', 'PMX_MODEL_DIR': str(work), **env}
    result = subprocess.run(command, cwd=work, env=environment, capture_output=True, text=True, timeout=900)
    output = result.stdout + result.stderr
    (work / (script + ''.join('.' + k + v for k, v in env.items()) + '.log')).write_text(output)
    lines = [line for line in output.splitlines() if 'TEST' in line or 'shared nodes' in line or 'Connected meshing' in line]
    print(f'{script} {env or ""}: exit {result.returncode}')
    for line in lines:
        print('   ', line)
    return result.returncode == 0


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--app', type=Path, required=True)
    p.add_argument('--work', type=Path, required=True)
    a = p.parse_args()
    app, work = a.app.resolve(), a.work.resolve()
    work.mkdir(parents=True, exist_ok=True)
    ok = run(app, work, 'Make_Connected_Shells.py')
    model = work / 'connected_shells.brep'
    ok = ok and run(app, work, 'Test_Connected_Meshing.py', model)
    ok = run(app, work, 'Test_Connected_Meshing.py', model, PREPOMAXX_CONNECTED_MESHING='0',
             CONNECTED_EXPECTED='0') and ok
    print('PASSED' if ok else 'FAILED')
    return 0 if ok else 1


if __name__ == '__main__':
    sys.exit(main())
