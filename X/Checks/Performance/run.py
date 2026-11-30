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
    p.add_argument('--mode', choices=['point', 'area', 'tree', 'mesh'], default='point',
                   help='mesh: mesh every geometry part with the default mesh items and time it')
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
        if a.mode == 'mesh':
            start = time.time()
            # A meshing longer than the server's call limit goes on; the session is asked until it is idle
            answer = session.call('exec', {'source': 'pmx.model.mesh.generate([p.name for p in pmx.model.geometry.parts])',
                                           'timeout': 600})
            output = answer.get('output', '')
            while not session.call('status')['isIdle']:
                time.sleep(2)
            meshed = round(time.time() - start, 2)
            # The parts and the mesh; the batch's own timing is in the session log (Batch meshing performance)
            log = (work / 'session.log').read_text(errors='ignore')
            totals = [line.split(':')[1].strip() for line in log.splitlines() if line.strip().startswith('Total:')]
            models = [line for line in log.splitlines() if line.startswith('Model mesh:')]
            report = {'batch_total_s': float(totals[-1]) if totals else None, 'model_mesh': models[-1] if models else None}
            report.update({'mode': 'mesh', 'mesh_s': meshed, 'open_s': round(opened, 2), 'import_s': imported,
                           'connected': [l for l in output.splitlines() if l.startswith('Connected meshing')][:5]})
            print(json.dumps(report))
            return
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
