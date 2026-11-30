#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Reports the connection of the three parts of connected_shells.brep (Make_Connected_Shells.py) as one line
#"CONNECTION_PROBE {json}": the geometry and mesh part names, the parts by role (Plate_A, Plate_B, Web), the nodes
#each pair shares, the element sides of Plate_A on its edge x = 100, the elements of the model, and the coincident
#node pairs. Changes nothing, so it runs as --script, as an exec of the automation server or after a regeneration.
import json


def connection_probe():
    report = {"geometry": sorted(p.name for p in pmx.model.geometry.parts),
              "mesh": sorted(p.name for p in pmx.model.parts)}
    if not report["mesh"]:
        return report
    data = pmx.model.nodes.get_data()
    coordinates = dict(zip([int(i) for i in data.ids], [tuple(float(c) for c in xyz) for xyz in data.coordinates]))
    nodes = dict((p.name, set(int(i) for i in p.get_node_ids())) for p in pmx.model.parts)
    role = {}
    for name, ids in nodes.items():
        if max(coordinates[n][2] for n in ids) > 1: role["Web"] = name
        elif max(coordinates[n][0] for n in ids) < 101: role["Plate_A"] = name
        else: role["Plate_B"] = name
    report["role"] = role
    if sorted(role) == ["Plate_A", "Plate_B", "Web"]:
        a, b, w = nodes[role["Plate_A"]], nodes[role["Plate_B"]], nodes[role["Web"]]
        report["shared"] = {"A-B": len(a & b), "A-Web": len(a & w), "B-Web": len(b & w)}
        elements = pmx.model.elements.get_data()
        offsets = [int(i) for i in elements.offsets]
        connectivity = [int(i) for i in elements.connectivity]
        node_counts = [int(n) for n in elements.node_counts]
        index = dict((int(e), i) for i, e in enumerate(elements.ids))
        sides = set()
        for p in pmx.model.parts:
            if p.name != role["Plate_A"]: continue
            for element_id in p.get_element_ids():
                i = index[int(element_id)]
                corners = {3: 3, 6: 3, 4: 4, 8: 4}[node_counts[i]]
                corner_ids = connectivity[offsets[i]:offsets[i] + corners]
                for k in range(corners):
                    n1, n2 = corner_ids[k], corner_ids[(k + 1) % corners]
                    if abs(coordinates[n1][0] - 100) < 1e-6 and abs(coordinates[n2][0] - 100) < 1e-6:
                        sides.add(tuple(sorted((n1, n2))))
        report["edge_x100"] = len(sides)
        report["elements"] = len(index)
    seen = {}
    coincident = 0
    for n, xyz in coordinates.items():
        key = tuple(round(c, 6) for c in xyz)
        if key in seen: coincident += 1
        seen[key] = n
    report["coincident"] = coincident
    return report


print("CONNECTION_PROBE " + json.dumps(connection_probe(), sort_keys=True))
