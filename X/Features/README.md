# PrePoMax-X features (D071)

Code that only the PrePoMax-X build (`X/App/PrePoMaxX`) compiles. The parity build (`X/App/PrePoMax`, packaged as
PrePoMax-mac and PrePoMax-linux) never contains it, so parity checks against upstream keep running on that build.

- The PrePoMax-X application project compiles these files into the `PrePoMax` assembly with the original sources,
  so a feature can be a `partial class Controller` file. It reaches the original code only through hook points in
  original files: `partial void` methods (C# 7.3, still compilable by the original net48 projects). The parity
  build has no implementation, and the compiler removes the calls there.
- A feature setting is PrePoMax-X's own (like the appearance, D069); PMX files keep the original types, so the
  original application opens a file PrePoMax-X saved and keeps the mesh that is in it.
- Each feature has a record in `.project/features/`.

| Feature | Files | Hook points |
|---|---|---|
| F001 connected meshing | `ConnectedMeshing/` (checks: `ConnectedMeshing/Checks/run.py`) | `Controller.MeshPartsTogether` |
| F003 mesh guidance | `MeshGuidance/` | `Controller.SummarizeMeshing`, `FrmMain.AddFeatureCommands`, `FrmMain.ShowMeshingSummary`, `FrmMeshSetupItem.ConfirmMeshSetupItem` |
