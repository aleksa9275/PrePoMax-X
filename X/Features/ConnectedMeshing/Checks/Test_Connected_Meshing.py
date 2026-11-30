#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#PrePoMax-X connected meshing (D071, F001). Three CAD shell parts written as separate faces (no compound):
#  - Plate_A and Plate_B, side by side in z = 0, sharing the edge x = 100;
#  - Web, standing on both plates along y = 25 (a T-junction: its edge lies inside the plate faces and crosses
#    their shared edge).
#Meshed with Netgen (CONNECTED_MESHER=netgen) or by PrePoMax's default Gmsh shell mesh (CONNECTED_MESHER=gmsh), PrePoMax-X gives each part its own mesh part, and the parts share their nodes along the
#shared edge and along the web's foot; the plates gain nodes along the foot line. With
#PREPOMAXX_CONNECTED_MESHING=0 (or in PrePoMax-mac/-linux) every part is meshed on its own and nothing is shared.
#
#  PrePoMax.com -f connected_shells.brep -u MM_TON_S_C --script Test_Connected_Meshing.py -g No -x Yes -w <dir>
#  (connected_shells.brep from Make_Connected_Shells.py)
#  CONNECTED_EXPECTED=0 for the run that expects no connection.
#
#Expected process exit code 0.
import os

EXPECT_CONNECTED = os.environ.get("CONNECTED_EXPECTED", "1") == "1"
# netgen: one Netgen mesh item for all parts; gmsh: no mesh item, so the parts take PrePoMax's default (Gmsh)
MESHER = os.environ.get("CONNECTED_MESHER", "netgen")
# A local mesh size of 12 elements on Plate_A's edge x = 100, which the web's foot cuts in two when imprinted: the
# edge keeps 12 elements meshed together (6 + 6) as meshed alone. CONNECTED_LOCAL_SIZE=count sets the number of
# elements, =size the element size 50 / 12
LOCAL_SIZE = os.environ.get("CONNECTED_LOCAL_SIZE", "")
EDGE_ELEMENTS = 12


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


parts = list(pmx.model.geometry.parts)
check(len(parts) == 3, "three shell parts expected: " + str([p.name for p in parts]))
check(all(p.part_type == "Shell" for p in parts), "shell parts expected: " + str([p.part_type for p in parts]))
names = [p.name for p in parts]

def plate_a():
    for p in parts:
        data = p.get_edge_data()
        centroids = [tuple(float(c) for c in xyz) for xyz in data.centroids]
        if all(c[2] < 1e-6 for c in centroids) and max(c[0] for c in centroids) < 100 + 1e-6:
            edge = [int(i) for i, c in zip(data.ids, centroids) if abs(c[0] - 100) < 1e-6]
            check(len(edge) == 1, "Plate_A must have one edge at x = 100: " + str(centroids))
            return p, edge[0]
    raise Exception("TEST FAILED: Plate_A not found")


if LOCAL_SIZE:
    plate, edge_id = plate_a()
    pmx.model.mesh.setup_items.add_local_mesh_size(
        "Connected_Edge", pmx.create.selection_by_ids('geometry', 'geometry', 'edges', {plate.id: [edge_id]}),
        **({"number_of_elements": EDGE_ELEMENTS} if LOCAL_SIZE == "count" else {"element_size": 50.0 / EDGE_ELEMENTS}))
if MESHER == "netgen":
    all_parts = pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [p.id for p in parts])
    pmx.model.mesh.setup_items.add_netgen_mesh("Connected_Netgen", all_parts)
report = pmx.model.mesh.generate(names)
check(all(report[name] == "" for name in names), "meshing reported: " + str(dict(report)))

data = pmx.model.nodes.get_data()
coordinates = dict(zip([int(i) for i in data.ids], [tuple(float(c) for c in xyz) for xyz in data.coordinates]))
mesh_parts = dict((p.name, p) for p in pmx.model.parts)
check(sorted(mesh_parts) == sorted(names), "one mesh part per geometry part expected: " + str(sorted(mesh_parts)))
nodes = {}
for name in names:
    nodes[name] = set(int(i) for i in mesh_parts[name].get_node_ids())


def where(name):
    zs = [coordinates[n][2] for n in nodes[name]]
    xs = [coordinates[n][0] for n in nodes[name]]
    if max(zs) > 1: return "Web"
    return "Plate_A" if max(xs) < 101 else "Plate_B"


role = dict((where(name), name) for name in names)
check(sorted(role) == ["Plate_A", "Plate_B", "Web"], "parts not recognized: " + str(role))
a, b, w = nodes[role["Plate_A"]], nodes[role["Plate_B"]], nodes[role["Web"]]
shared_ab = a & b
shared_aw = a & w
shared_bw = b & w
print("shared nodes: A-B", len(shared_ab), "A-Web", len(shared_aw), "B-Web", len(shared_bw))
if EXPECT_CONNECTED:
    check(len(shared_ab) >= 3, "the plates must share the nodes of their common edge")
    check(all(abs(coordinates[n][0] - 100) < 1e-6 for n in shared_ab), "plates share nodes off their common edge")
    check(len(shared_aw) >= 3 and len(shared_bw) >= 3, "the web must share its foot with both plates")
    foot = set(n for n in w if abs(coordinates[n][2]) < 1e-6)
    check(foot == (shared_aw | shared_bw), "every node of the web's foot must be a plate node")
    # No coincident duplicates left anywhere
    seen = {}
    for n, xyz in coordinates.items():
        key = tuple(round(c, 6) for c in xyz)
        check(key not in seen, "coincident nodes " + str(seen.get(key)) + " and " + str(n) + " at " + str(key))
        seen[key] = n
else:
    check(not shared_ab and not shared_aw and not shared_bw, "parts meshed one by one must not share nodes")
if LOCAL_SIZE:
    # The element sides of Plate_A on x = 100 (corner nodes only)
    elements = pmx.model.elements.get_data()
    offsets = [int(i) for i in elements.offsets]
    connectivity = [int(i) for i in elements.connectivity]
    node_counts = [int(n) for n in elements.node_counts]
    index = dict((int(e), i) for i, e in enumerate(elements.ids))
    sides = set()
    for element_id in mesh_parts[role["Plate_A"]].get_element_ids():
        i = index[int(element_id)]
        corners = {3: 3, 6: 3, 4: 4, 8: 4}[node_counts[i]]
        nodes_i = connectivity[offsets[i]:offsets[i] + corners]
        for k in range(corners):
            n1, n2 = nodes_i[k], nodes_i[(k + 1) % corners]
            if abs(coordinates[n1][0] - 100) < 1e-6 and abs(coordinates[n2][0] - 100) < 1e-6:
                sides.add(tuple(sorted((n1, n2))))
    print("elements on Plate_A's edge x = 100:", len(sides))
    # Netgen takes an element size as the size it aims at, not as a number of elements, also in PrePoMax
    allowed = 1 if MESHER == "netgen" and LOCAL_SIZE == "size" else 0
    check(abs(len(sides) - EDGE_ELEMENTS) <= allowed, "the local mesh size asks for " + str(EDGE_ELEMENTS) +
          " elements on the edge x = 100 of Plate_A, the mesh has " + str(len(sides)))
check(len(pmx.model.geometry.parts) == 3, "the meshing left geometry parts behind: " +
      str([p.name for p in pmx.model.geometry.parts]))
print("TEST PASSED", MESHER, ("local " + LOCAL_SIZE) if LOCAL_SIZE else "", "connected" if EXPECT_CONNECTED else "separate")
