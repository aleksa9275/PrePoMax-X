#PrePoMax Python Script
# Writes connected_shells.brep for Test_Connected_Meshing.py through GmshCommon (OCC kernel): three rectangles, one
# part each and nothing shared - Plate_A and Plate_B side by side in z = 0 with the common edge x = 100, and Web
# standing on both along y = 25.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Connected_Shells.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the working directory.
import os
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32

WORK = os.environ.get("PMX_MODEL_DIR") or os.getcwd()


def rectangle(corners):
    OCC = Gmsh.Model.OCC
    points = [OCC.AddPoint(x, y, z) for x, y, z in corners]
    lines = [OCC.AddLine(points[i], points[(i + 1) % 4]) for i in range(4)]
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))


def write_model(path):
    Gmsh.Initialize()
    Gmsh.Option.SetNumber("General.Terminal", 0)
    Gmsh.Model.Add("connected")
    rectangle([(0, 0, 0), (100, 0, 0), (100, 50, 0), (0, 50, 0)])
    rectangle([(100, 0, 0), (200, 0, 0), (200, 50, 0), (100, 50, 0)])
    rectangle([(20, 25, 0), (180, 25, 0), (180, 25, 30), (20, 25, 30)])
    Gmsh.Model.OCC.Synchronize()
    Gmsh.Write(path)
    Gmsh.FinalizeAll()


write_model(os.path.join(WORK, "connected_shells.brep"))
print("written connected_shells.brep")
