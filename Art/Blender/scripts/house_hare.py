"""Run with Blender --background --factory-startup -t 2 --python Art/Blender/scripts/house_hare.py."""
from pathlib import Path
from math import sin, cos, tau, pi
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
source = root / 'Assets/SneakHouse/Models/PortraitCast/03_judy_guard.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/hare.fbx'
preview = root / 'Builds/Review/hare-art.png'
out.parent.mkdir(parents=True, exist_ok=True)
preview.parent.mkdir(parents=True, exist_ok=True)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    arm, = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
    mesh, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    arm.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    return arm, mesh


def binds(arm, obj):
    return {b.name: (b.parent.name if b.parent else None,
                     (arm.matrix_world @ b.matrix_local).inverted() @ obj.matrix_world)
            for b in arm.data.bones}


rig, hare = load(source)
rest = binds(rig, hare)
to_local = hare.matrix_world.inverted()
# Dimensions in mm in the imported rest frame; -Y faces the viewer.
verts, faces, slots, weights = [], [], [], {}
H, B, R, G, C, E = range(6)


def surface(rows, bone, mat, loop=False):
    start = len(verts)
    n = len(rows[0])
    for j, row in enumerate(rows):
        group = bone[j] if isinstance(bone, list) else bone
        for point in row:
            for name, weight in (group.items() if isinstance(group, dict) else [(group, 1)]):
                weights.setdefault((name, weight), []).append(len(verts))
            verts.append(to_local @ (Vector(point) * .001))
    for j in range(len(rows) if loop else len(rows)-1):
        a, b = start+j*n, start+((j+1) % len(rows))*n
        for i in range(n):
            k = (i+1) % n
            faces.append((a+i, a+k, b+k, b+i))
            slots.append(mat[i] if isinstance(mat, list) else mat)
    if not loop:
        faces.extend([tuple(reversed(range(start, start+n))), tuple(range(len(verts)-n, len(verts)))])
        slots.extend([mat[0] if isinstance(mat, list) else mat]*2)


def loft(bone, mat, rings, n=12):
    surface([[(x+w*cos(t*tau/n), y+d*sin(t*tau/n), z) for t in range(n)]
             for x,y,z,w,d in rings], bone, mat)


def oval(bone, mat, x,y,z,w,d,h, n=12, m=8):
    angles = [(j/m-.5)*pi*.96 for j in range(m+1)]
    loft(bone, mat, [(x,y,z+h*sin(a),w*cos(a),d*cos(a)) for a in angles], n)


def cord(bone, mat, path, n=7, loop=False):
    points = [Vector(p[:3]) for p in path]
    rows = []
    u = Vector((0,1,0))
    for j, p in enumerate(points):
        tangent = (points[(j+1)%len(points) if loop else min(j+1,len(points)-1)] -
                   points[j-1 if j or loop else 0]).normalized()
        v = tangent.cross(u).normalized()
        if not v.length:
            v = tangent.orthogonal().normalized()
        u = v.cross(tangent)
        rows.append([p + path[j][3]*(u*cos(i*tau/n)+v*sin(i*tau/n)) for i in range(n)])
    surface(rows, bone, mat, loop)


head = 'head'
loft(head,H,[(0,-85,951,58,68),(0,-68,995,126,130),(0,-38,1090,209,182),
             (0,-22,1175,234,204),(0,0,1280,220,190),(0,10,1360,166,135),
             (0,12,1390,89,86),(0,10,1398,23,22)],24)
# Exposed nasal bridge and deep split jaw.
loft(head,B,[(0,-265,1065,32,45),(0,-245,1120,68,73),(0,-193,1200,38,44),
             (0,-157,1305,55,41),(0,-100,1360,91,39),(0,-74,1382,22,20)],16)
oval(head,R,0,-217,1000,125,63,88,16)
oval(head,H,0,-254,1009,103,40,76,16)
loft(head,B,[(0,-209,913,39,26),(0,-216,929,87,57),(0,-220,955,115,57),(0,-198,975,105,43)])
loft(head,H,[(0,-321,1068,5,8),(0,-329,1097,47,29),(0,-324,1117,53,28),(0,-317,1124,29,16)])
loft(['pelvis','pelvis','pelvis','spine','spine','chest','chest','chest','neck','neck'],H,
     [(0,0,422,70,49),(0,0,475,143,93),(0,5,536,126,89),(0,8,609,79,66),
      (0,7,700,112,84),(0,0,779,158,111),(0,0,857,195,100),(0,0,896,163,78),
      (0,0,944,67,59),(0,0,1043,79,72)],18)
oval('pelvis',C,0,112,490,72,81,69)
cord('chest',R,[(0,-83,715,6),(0,-108,792,14),(0,-94,860,9)])
for s, side in [(1,'.L'),(-1,'.R')]:
    ear, tip = 'ear'+side, 'ear_tip'+side
    # Cupped pinnae, notched outer edge and a broken, drooping right tip.
    profile = ([(131,1320,38),(154,1420,49),(178,1520,68),(196,1630,78),
                (200,1700,77),(201,1750,73),(182,1764,52),(204,1790,69),
                (213,1890,56),(222,1960,42),(238,2034,21),(249,2061,3)] if s>0 else
               [(109,1320,43),(133,1420,51),(163,1500,72),(198,1580,80),
                (203,1610,64),(223,1626,77),(243,1700,69),(260,1740,58),
                (276,1778,49),(308,1820,30),(340,1841,6)])
    section = [(1,0),(.82,.41),(.43,.61),(0,.66),(-.56,.54),(-.93,.25),(-1,0),
               (-.86,-.35),(-.66,-.42),(-.45,-.16),(0,-.06),(.45,-.16),(.66,-.42),(.86,-.35)]
    rows, groups = [], []
    for x,z,w in profile:
        y = -16 + (z-1500)*.075
        rows.append([(s*x+w*a,y+w*b,z) for a,b in section])
        groups.append(ear if z<1690 else tip if z>1710 else {ear:.5,tip:.5})
    surface(rows,groups,[H]*7+[C,R,R,R,R,C,H])
    if s<0:
        cord(tip,H,[(-305,8,1808,31),(-345,0,1817,27),(-372,-18,1772,22),(-385,-35,1706,3)])
        cord(tip,R,[(-308,-15,1808,10),(-344,-23,1811,11),(-370,-38,1767,7),(-383,-42,1719,1)])
    else:
        cord(tip,H,[(223,16,1923,22),(199,8,1998,15),(196,-6,2039,2)])
    # Ragged cheek tufts frame the orbital rims.
    for j in range(3):
        cord(head,H,[(s*171,-47,1200-43*j,54),(s*222,-63,1180-46*j,34),
                     (s*(285-9*j),-55,1168-65*j,1)],9)
    x = s*116
    oval(head,H,x,-190,1215,113,82,117,18,10)
    for radius, depth, width, mat in [(98,-224,14,B),(81,-245,10,R)]:
        cord(head,mat,[(x+radius*cos(t),depth+s*22*cos(t),1215+radius*sin(t),width*(1+.2*sin(t)))
                       for t in [i*tau/24 for i in range(24)]],8,True)
    oval('face_eye'+side,E,x,-246,1215,66,53,68,20,12)
    oval('face_pupil'+side,H,x+s*3,-296,1216,13,7,42,12)
    for j in range(2):
        cord(head,R,[(s*(145+22*j),-236+9*j,1136,8),(s*(156+21*j),-209+12*j,1092,5),
                     (s*(170+16*j),-174+12*j,1045+18*j,1)])
    oval(head,C,s*59,-254,1072,79,72,54,14)
    oval(head,R,s*26,-351,1104,11,6,6,8,5)
    loft(head,B,[(s*24,-303,963+9*s,18,10),(s*24,-310,976+9*s,21,13),
                 (s*25,-311,1022,23,17),(s*23,-297,1056,21,13)],8)
    for j in range(3):
        cord(head,B,[(s*(59+19*j),-278+10*j,950,10),(s*(58+18*j),-287+10*j,977+j*7,2)])
        cord(head,H,[(s*87,-310,1084-j*13,3),(s*190,-306,1095-j*29,2),(s*(299-10*j),-277,1123-j*53,.5)],5)
    for j in range(4):
        z=853-36*j
        cord('chest' if j<3 else 'spine',B,[(s*8,-102,z,5),(s*63,-101,z-17,9),
             (s*(127-9*j),-67,z-5,11),(s*(167-11*j),-5,z+24,7),(s*98,46,z+42,3)])
    upper, fore, hand = 'upper_arm'+side, 'forearm'+side, 'hand'+side
    cord(upper,H,[(s*154,0,886,39),(s*201,0,871,59),(s*244,0,823,46),
                  (s*304,-8,734,27),(s*347,-16,678,35)],12)
    cord(fore,H,[(s*332,-12,699,28),(s*350,-22,659,41),(s*374,-43,593,31),(s*397,-70,486,20)],12)
    cord(fore,R,[(s*335,-40,681,9),(s*352,-62,629,12),(s*388,-88,510,4)])
    cord(fore,C,[(s*386,-57,553,29),(s*390,-62,532,28),(s*394,-68,514,25)],12)
    oval(hand,H,s*398,-81,459,48,31,65)
    for j in range(4):
        dx=(j-1.5)*23
        z=273+abs(j-1)*22+7*s
        cord(hand,H,[(s*(397+dx*.6),-89,461,15),(s*(399+dx),-101,412,14),
                     (s*(403+dx*1.55),-125,355,11),(s*(396+dx*1.95),-165,z,7)])
        cord(hand,B,[(s*(396+dx*1.95),-165,z+6,8),(s*(387+dx*1.95),-174,z-19,5),
                     (s*(372+dx*1.95),-174,z-32,1)])
    cord(hand,H,[(s*373,-83,472,21),(s*338,-108,437,14),(s*323,-146,394,8),(s*330,-162,372,1)])
    thigh,shin,foot='thigh'+side,'shin'+side,'foot'+side
    cord(thigh,H,[(s*88,0,505,60),(s*109,3,446,76),(s*110,-6,383,59),(s*99,-14,293,35)],12)
    oval(shin,B,s*99,-35,295,34,24,38,10,6)
    cord(shin,H,[(s*99,-7,317,32),(s*99,11,259,43),(s*99,36,187,25),(s*99,38,98,31)],12)
    cord(shin,R,[(s*93,-21,294,10),(s*89,-11,209,6),(s*98,0,128,9)])
    oval(foot,H,s*100,-53,68,63,135,58)
    for j in range(3):
        x=s*(105+(j-1)*44)
        oval(foot,H,x,-162,39,29,76-10*abs(j-1),36,10,6)
        cord(foot,B,[(x,-209,39,16),(x,-239,29,11),(x,-254,8,1)])

# Frayed winding cloth and a tarnished bell at the throat.
for z,w in [(570,112),(591,100),(614,96)]:
    cord('spine',C,[(w*cos(t),78*sin(t),z+12*cos(t+z),15) for t in [i*tau/18 for i in range(18)]],8,True)
cord('chest',G,[(165*cos(t),108*sin(t),904+39*sin(t),6) for t in [i*tau/24 for i in range(24)]],6,True)
loft('chest',G,[(0,-127,795,40,40),(0,-127,807,40,40),(0,-127,821,30,30),(0,-127,852,23,23),(0,-127,866,5,5)])
oval('chest',H,0,-128,793,14,14,14,8,5)

mesh = bpy.data.meshes.new('Hare')
mesh.from_pydata(verts, [], faces)
old = hare.data
hare.data = mesh
hare.name = 'Hare'
bpy.data.meshes.remove(old)
hare.vertex_groups.clear()
for (name,weight), indices in weights.items():
    assert name in rest
    group = hare.vertex_groups.get(name) or hare.vertex_groups.new(name=name)
    group.add(indices,weight,'REPLACE')
for name, color in [('Hide',(.025,.039,.057)),('Bone',(.62,.48,.31)),('Blood',(.26,.014,.024)),
                    ('Brass',(.44,.22,.048)),('Cloth',(.35,.287,.21)),('Eye',(1,.009,.002))]:
    mat = bpy.data.materials.new('HH_'+name)
    mat.diffuse_color = (*color,1)
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Roughness'].default_value = .66
    if name == 'Eye':
        shader.inputs['Emission Color'].default_value = mat.diffuse_color
        shader.inputs['Emission Strength'].default_value = 3
    mesh.materials.append(mat)
for f,slot in zip(mesh.polygons,slots):
    f.material_index = slot
    f.use_smooth = True
mesh.update()
assert not mesh.validate()
bpy.ops.object.select_all(action='DESELECT')
for obj in (rig,hare):
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,object_types={'ARMATURE','MESH'},
                         bake_anim=False,add_leaf_bones=False)
meta = source.with_suffix('.fbx.meta').read_text().replace('c00ab98f85a5168488d5f8dc83b46d11','862c37101a00409c9e30a53c57c92e8d').replace('importAnimation: 1','importAnimation: 0')
out.with_suffix('.fbx.meta').write_text(meta)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 5
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 680, 980
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new('Studio')
scene.world.color = (.083,.091,.11)
for pos,power,color in [((-2,-3,4),320,(1,.83,.67)),((2,-2,2),170,(.62,.78,1)),((1,2,3),460,(.52,.74,1))]:
    bpy.ops.object.light_add(type='AREA', location=pos)
    light = bpy.context.object
    light.data.energy, light.data.size, light.data.color = power, 2, color
    light.rotation_euler = (Vector((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(1.9,-5,1.58))
scene.camera = cam = bpy.context.object
cam.rotation_euler = (Vector((0,0,1.03))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type,cam.data.ortho_scale = 'ORTHO',2.22
scene.render.filepath = str(preview)
bpy.ops.render.render(write_still=True)
rig, hare = load(out)
check = binds(rig,hare)
assert check.keys() == rest.keys()
for name,(parent,bind) in rest.items():
    assert check[name][0] == parent
    assert max(abs(v) for row in check[name][1]-bind for v in row)<.0001, name
assert hare.find_armature() == rig
assert all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in hare.data.vertices)
assert len(hare.data.materials)==6
tris = len(hare.data.loop_triangles)
print('Hare:',tris,'triangles;',len(check),'matching rest binds;',len(hare.data.vertices),'weighted vertices;',hare.dimensions[:])
assert tris < 18000
