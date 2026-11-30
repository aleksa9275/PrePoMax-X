#!/usr/bin/env python3
"""Smoothness benchmark: opens a CAD file (STEP or BREP) in a PrePoMax session with no window (--gui: with its main
window), times the opening, and times part picks as the mesh setup dialog takes them, or a selection of --count parts
in the model tree (--mode tree) (Selection_Benchmark.py).

    python3 X/Checks/Performance/run.py --app <app folder> --model file.stp --work DIR [--count N]
"""
import argparse
import json
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent.parent / 'Features' / 'ConnectedMeshing' / 'Checks'))
from run_history import Session  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--app', type=Path, required=True)
    p.add_argument('--model', type=Path, required=True)
    p.add_argument('--work', type=Path, required=True)
    p.add_argument('--count', type=int, default=100000)
    p.add_argument('--import', dest='imports', type=Path, nargs='*', default=[], help='more CAD files to import')
    p.add_argument('--mode', choices=['point', 'area', 'tree'], default='point')
    p.add_argument('--gui', action='store_true', help='with the main window (the view paints as in use)')
    p.add_argument('--repeat-imports', type=int, default=1, help='import the --import files this many times')
    p.add_argument('--box', type=int, default=20, help='parts in a box of the area mode')
    a = p.parse_args()
    work = a.work.resolve()
    work.mkdir(parents=True, exist_ok=True)
    start = time.time()
    session = Session(a.app.resolve(), work, a.model.resolve(), gui=a.gui)
    opened = time.time() - start
    try:
        imported = {}
        for model in a.imports * a.repeat_imports:
            start = time.time()
            session.exec('\n'.join([
                'from System.Windows.Forms import Application',
                "form = [f for f in Application.OpenForms if f.GetType().Name == 'FrmMain'][0]",
                'form.Controller.ImportFile(' + repr(str(model.resolve())) + ', False)']))
            imported.setdefault(model.name, []).append(round(time.time() - start, 2))
        output = session.exec('BENCHMARK_COUNT = %d\nBENCHMARK_MODE = %r\nBENCHMARK_BOX = %d\n' %
                              (a.count, a.mode, a.box) + (HERE / 'Selection_Benchmark.py').read_text())
        start = time.time()
        session.exec('pass')     # after the queued paints of the view
        flushed = round(time.time() - start, 2)
        line = [l for l in output.splitlines() if l.startswith('SELECTION_BENCHMARK ')]
        if not line:
            raise SystemExit('no benchmark in the output:\n' + output[-3000:])
        report = json.loads(line[-1][len('SELECTION_BENCHMARK '):])
        times = report['times_ms']
        report['open_s'] = round(opened, 2)
        report['import_s'] = imported
        report['after_s'] = flushed
        report['first_ms'] = times[:3]
        report['last_ms'] = times[-3:]
        del report['times_ms']
        print(json.dumps(report))
    finally:
        session.close()


if __name__ == '__main__':
    main()
