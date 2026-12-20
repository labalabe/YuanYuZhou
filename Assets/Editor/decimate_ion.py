import pymeshlab
import sys

src = r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons\ion_cannon.obj"
dst = r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons\ion_cannon_decimated.obj"

ms = pymeshlab.MeshSet()
print("loading...", flush=True)
ms.load_new_mesh(src)
m = ms.current_mesh()
print("before: faces=%d verts=%d" % (m.face_number(), m.vertex_number()), flush=True)

target = 250000
ratio = target / max(1, m.face_number())
print("ratio=%.4f" % ratio, flush=True)
# Quadric edge collapse decimation, preserve UV/boundary/normal
ms.meshing_decimation_quadric_edge_collapse(
    targetfacenum=target,
    qualitythr=1.0,
    preserveboundary=True,
    preservenormal=True,
    preservetopology=True,
    optimalplacement=True,
    autoclean=True,
)
m = ms.current_mesh()
print("after: faces=%d verts=%d" % (m.face_number(), m.vertex_number()), flush=True)
print("saving...", flush=True)
ms.save_current_mesh(dst, save_vertex_normal=True)
print("done", flush=True)
