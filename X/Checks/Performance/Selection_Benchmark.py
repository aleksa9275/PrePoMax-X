#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Times part picks the way the mesh setup dialog takes them: Select item Part, limited to the first mesher type,
#one click per geometry part with Add (BENCHMARK_MODE "point"), or a box around BENCHMARK_BOX parts at a time ("area"),
#or BENCHMARK_COUNT parts selected at once in the model tree (FrmMain.ModelTree_SelectEvent: Highlight3DObjects, "tree").
#Prints "SELECTION_BENCHMARK {json}" with the time of every pick in ms and the
#number of selected parts at the end. Run as an exec of the automation server on an opened model.
import json
import time
from System import Array, Double, Object, String
from System.Windows.Forms import Application

form = [f for f in Application.OpenForms if f.GetType().Name == 'FrmMain'][0]
controller = form.Controller
assembly = controller.Selection.GetType().Assembly
vtkSelectBy = assembly.GetType('CaeGlobals.vtkSelectBy')
vtkSelectOperation = assembly.GetType('CaeGlobals.vtkSelectOperation')
from System import Enum

def benchmark(count, mode, box):
    geometry = controller.Model.Geometry
    controller.ClearSelectionHistory()
    controller.SetSelectItemToPart()
    controller.SelectBy = Enum.Parse(vtkSelectBy, 'Part')
    controller.Selection.LimitSelectionToFirstMesherType = True
    add = Enum.Parse(vtkSelectOperation, 'Add')
    names = list(geometry.Parts.Keys)[:count]
    if mode == 'tree':
        items = Array[Object]([geometry.Parts[name] for name in names])
        # On the user-interface thread, as a click in the tree (an exec runs on a thread of its own)
        from System import Action
        took = []
        def select():
            start = time.perf_counter()
            controller.Highlight3DObjects(items, False)
            took.append(round((time.perf_counter() - start) * 1000, 1))
        form.Invoke(Action(select))
        took = took[0]
        controller.ClearSelectionHistory()
        return {"mode": mode, "picks": 1, "parts": len(names), "selected": len(names), "times_ms": [took], "total_s": round(took / 1000, 2)}
    times = []
    planes = Array[Array[Double]]([Array[Double]([0.0, 0.0, 0.0, 0.0, 0.0, 1.0]) for i in range(6)])
    picks = [[name] for name in names] if mode == 'point' else \
        [names[i:i + box] for i in range(0, len(names), box)]
    for pick in picks:
        if mode == 'point':
            part = geometry.Parts[pick[0]]
            node = geometry.Nodes[part.NodeLabels[0]]
            point, direction, plane_parameters = Array[Double]([node.X, node.Y, node.Z]), \
                Array[Double]([0.0, 0.0, -1.0]), None
        else:
            point, direction, plane_parameters = None, None, planes
        start = time.perf_counter()
        controller.SelectPointOrArea(point, direction, plane_parameters, False, add, Array[String](pick))
        times.append(round((time.perf_counter() - start) * 1000, 1))
    selected = len(controller.GetSelectionIds())
    controller.ClearSelectionHistory()
    return {"mode": mode, "picks": len(picks), "parts": len(names), "selected": selected, "times_ms": times, "total_s": round(sum(times) / 1000, 2)}

print("SELECTION_BENCHMARK " + json.dumps(benchmark(int(globals().get('BENCHMARK_COUNT', 100000)), globals().get('BENCHMARK_MODE', 'point'),
                                                  int(globals().get('BENCHMARK_BOX', 20)))))
