#!/usr/bin/env python3
"""Assemble a local, runnable macOS (ARM64) folder of the original application (X/App) with its Avalonia front end
(M3-1a; the M2 Qt renderer was retired in M3-1b).

    python3 X/App/local_app.py --package <PrePoMax-X.app of P1> --solver <solver folder with build-registry.json> \
        --solver-id <build id> --output X/Build/artifacts/app-mac

The P1 package supplies CPython 3.12, Netgen, Mmg, Gmsh and lib3mf; this repository supplies X/App (built
here), GmshCaller (built from the current sources), QuadWild (X/Build/QuadWild), HiGHS (X/Build/Highs, 3.0.2),
optionally Netgen (X/Build/NativeCad, --netgen) and the vtkNative runtime (X/Build/Vtk). The output holds app/ (PrePoMax, PrePoMax.com, PrePoMaxX.runtime.json, settings.bin),
profiles/ (python.json, tools.json) and PrePoMax-X.command (PrePoMax-mac.command with --flavor parity), which starts
the application. Nothing is installed or
copied over an existing application; the output folder is replaced only below it. A local working folder, not a
release package (P1/M5).
"""
import argparse
import hashlib
import json
import os
import shutil
import stat
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ENV = {**os.environ, 'DOTNET_ROLL_FORWARD': os.environ.get('DOTNET_ROLL_FORWARD', 'Major'), 'AVALONIA_TELEMETRY_OPTOUT': '1'}


def run(*command, **kw):
    print('+', ' '.join(map(str, command)), flush=True)
    subprocess.run(list(map(str, command)), check=True, cwd=ROOT, env=ENV, **kw)


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--package', type=Path, required=True, help='PrePoMax-X.app of P1 (X/Build/package_ui.py)')
    p.add_argument('--solver', type=Path, required=True, help='Solver folder with build-registry.json and bin/')
    p.add_argument('--solver-id', required=True)
    p.add_argument('--default-solver-type', default='Spooles')
    p.add_argument('--vtk-native', type=Path, default=ROOT / 'X/Build/artifacts/vtk-mac-arm64-302/vtkNative/runtime')
    p.add_argument('--highs', type=Path, default=ROOT / 'X/Build/artifacts/highs-mac-arm64/runtime/highs.dll.dylib')
    p.add_argument('--netgen', type=Path, help='a NetGenMesher runtime of X/Build/NativeCad (default: the package\'s)')
    p.add_argument('--gmsh', type=Path, help='a Gmsh runtime of X/Build/Gmsh with gmsh-build.json (default: the package\'s)')
    p.add_argument('--quadwild', type=Path, default=ROOT / 'X/Build/artifacts/quadwild-mac-arm64/runtime')
    p.add_argument('--work-directory', type=Path, help='The solver work directory (default: <output>/work)')
    p.add_argument('--flavor', choices=('x', 'parity'), default='x',
                   help='x: PrePoMax-X with its features (default); parity: the unchanged port (D071)')
    p.add_argument('--output', type=Path, required=True)
    a = p.parse_args()
    project = 'X/App/PrePoMaxX/PrePoMaxX.csproj' if a.flavor == 'x' else 'X/App/PrePoMax/PrePoMax.csproj'
    name = 'PrePoMax-X' if a.flavor == 'x' else 'PrePoMax-mac'
    resources = a.package.resolve() / 'Contents/Resources'
    package = json.loads((resources / 'package.json').read_text())
    out = a.output.resolve()
    app, profiles = out / 'app', out / 'profiles'
    if out.exists() and not (out / 'local-app.json').exists() and any(out.iterdir()):
        raise SystemExit(f'{out} exists and was not made by this script')

    # Builds: the whole original application, its Configure tool and GmshCaller from the current sources
    run('python3', 'X/UI/generate-original-forms.py', '--check')
    run('dotnet', 'build', project, '-c', 'Release', '-v:q', f'-p:VtkNativeRuntime={a.vtk_native.resolve()}')
    run('dotnet', 'build', 'X/App/Configure/Configure.csproj', '-c', 'Release', '-v:q')
    run('dotnet', 'build', 'X/Domain/GmshCaller', '-c', 'Release', '-v:q')

    # The application folder; the user's settings of an earlier build are kept (only the solver is configured again)
    kept_settings = None
    if (app / 'settings.bin').exists():
        kept_settings = (app / 'settings.bin').read_bytes()
    if app.exists():
        shutil.rmtree(app)
    # Without what runs of the build output leave there (settings, history, recovery files)
    shutil.copytree(ROOT / Path(project).parent / 'bin/Release/net11.0', app,
                    ignore=shutil.ignore_patterns('settings.bin', 'history.pmh', '*.pmx', '*.log', 'trace.info', 'Temp'))
    shutil.copy2(app / 'PrePoMax', app / 'PrePoMax.com')
    # The 3D view: libvtkNative and the VTK libraries beside vtkControl.dll (an incremental build may skip the copy)
    for item in a.vtk_native.resolve().iterdir():
        if item.is_file() and not item.name.startswith('vtkControl.'):
            if (app / item.name).is_symlink() or (app / item.name).exists():
                (app / item.name).unlink()
            shutil.copy2(item, app / item.name, follow_symlinks=False)
    if not (app / 'libvtkNative.dylib').exists():
        raise SystemExit('The vtkNative runtime has no libvtkNative.dylib')
    # HiGHS (3.0.2 replaced lp_solve): beside the assemblies and GmshCaller
    highs = a.highs.resolve()
    if json.loads((highs.parent / 'highs-build.json').read_text())['librarySha256'] != sha(highs):
        raise SystemExit('HiGHS does not match its build receipt')
    shutil.copy2(highs, app / highs.name)
    gmsh_caller = ROOT / 'X/Domain/GmshCaller/bin/Release/net11.0'
    shutil.copy2(highs, gmsh_caller / highs.name)

    if kept_settings is not None:
        (app / 'settings.bin').write_bytes(kept_settings)

    # Profiles: the package's Python and tools, GmshCaller and QuadWild from this repository
    if profiles.exists():
        shutil.rmtree(profiles)
    interpreter = resources / package['components']['python']['interpreter']
    run(interpreter, '-I', resources / 'launch.py', '--profiles', profiles)
    tools = json.loads((profiles / 'tools.json').read_text())
    def put(ident, path):
        tools['tools'][ident] = {'path': str(path), 'sha256': sha(path)}
    put('\\lib\\GmshCaller.exe', gmsh_caller / 'GmshCaller')
    put('\\Meshers\\QuadWild\\quadwild.exe', a.quadwild.resolve() / 'quadwild.exe')
    put('\\Meshers\\QuadWild\\quad_from_patches.exe', a.quadwild.resolve() / 'quad_from_patches.exe')
    if a.netgen:
        put('\\Meshers\\Netgen\\NetGenMesher.exe', a.netgen.resolve() / 'bin/NetGenMesher')
    (profiles / 'tools.json').write_text(json.dumps(tools, indent=2) + '\n')

    # The runtime profile and the original settings with the solver
    if a.gmsh:
        profile = json.loads((a.gmsh.resolve() / 'gmsh-build.json').read_text())
        gmsh = next(p for p in a.gmsh.resolve().iterdir() if p.name.startswith('libgmsh.') and not p.is_symlink())
        if sha(gmsh) != profile['librarySha256']:
            raise SystemExit('Gmsh does not match its gmsh-build.json')
    else:
        gmsh = resources / package['components']['gmsh']['file']
        if sha(gmsh) != package['components']['gmsh']['sha256']:
            raise SystemExit('Gmsh does not match the package manifest')
    solver = a.solver.resolve()
    run('dotnet', ROOT / 'X/App/Configure/bin/Release/net11.0/PrePoMaxX.Configure.dll', '--app', app,
        '--python', profiles / 'python.json', '--native-tools', profiles / 'tools.json',
        '--gmsh-library', gmsh, '--solver', solver / 'build-registry.json', a.solver_id, solver / 'bin',
        '--default-solver-type', a.default_solver_type,
        '--work-directory', (a.work_directory or out / 'work').resolve(),
        *(['--replace-settings'] if kept_settings is not None else []))

    # The launcher: the application with its own runtime profile; a leftover recovery file of a killed run is the
    # user's to keep, so it is not removed here
    launcher = out / f'{name}.command'
    launcher.write_text(f'#!/bin/bash\n# Starts the original PrePoMax (X/App) with the Avalonia front end; arguments as the original command line\n'
                        'export DOTNET_ROLL_FORWARD="${DOTNET_ROLL_FORWARD:-Major}"\n'
                        f'exec dotnet "{app}/PrePoMax.dll" "$@"\n')
    launcher.chmod(launcher.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
    (out / 'local-app.json').write_text(json.dumps({
        'schemaVersion': 1, 'package': str(a.package.resolve()), 'solver': str(solver), 'solverId': a.solver_id,
        'flavor': a.flavor, 'frontEnd': 'avalonia', 'vtkNative': str(a.vtk_native.resolve()), 'quadwild': str(a.quadwild.resolve()),
        'revision': subprocess.run(['git', 'rev-parse', 'HEAD'], cwd=ROOT, capture_output=True, text=True).stdout.strip(),
    }, indent=2) + '\n')
    print(f'Ready: {launcher}')


if __name__ == '__main__':
    main()
