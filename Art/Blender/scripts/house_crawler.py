"""Run with Blender --background --factory-startup -t 2 --python Art/Blender/scripts/house_crawler.py."""
from pathlib import Path
from math import sin, cos, tau, pi
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
source = root / 'Assets/SneakHouse/Models/Actors/04_spike_guard.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/crawler.fbx'
preview = root / 'Builds/Review/crawler-art.png'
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


rig, crawler = load(source)
rest = binds(rig, crawler)
to_local = crawler.matrix_world.inverted()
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
# Rounded thorax leans over the waist. A double comb of recurved vertebrae
# follows the thorax rather than the skull when the head turns.
loft(['pelvis','pelvis',{'pelvis':.5,'spine':.5},'spine',{'spine':.5,'chest':.5}]+['chest']*5,H,[
    (0,30,465,119,93),(0,47,561,242,147),(0,69,650,220,136),
    (0,77,748,181,136),(0,73,849,260,192),(0,65,963,389,238),
    (0,95,1090,381,261),(0,127,1195,311,215),(0,130,1277,195,129),
    (0,143,1306,66,60)],20)
for s in (-1,1):
    for i in range(6):
        x = s*(56+24*i)
        z = 1280-13*i-5*i*i
        y = 87+44*i
        h = 268-16*i+17*sin(i*4+s)
        cord('chest',R,[(x,y,z-81,58),(x*1.18,y,z-6,49),(x*1.34,y+14,z+46,31)],9)
        cord('chest',B,[(x*1.1,y,z-24,41),(x*1.35,y+15,z+51,36),
             (x*1.58,y+49,z+h*.61,25),(x*1.69,y+43,z+h*.88,15),
             (x*1.68,y+16,z+h,9),(x*1.62,y-38,z+h-23,1)],9)
    for i in range(4):
        z = 750+i*62
        cord('spine' if i<2 else 'chest',C,[(s*(150+i*47),40,z+29,27),
            (s*(172+i*40),-50,z,24),(s*(111+i*41),-99-i*17,z-52,17),
            (s*43,-79-i*28,z-77,5)])

# Drooping death mask. Exposed red gum inside a split mandible.
cord(['chest','neck',head,head],H,[(0,43,1090,216),(0,-100,1103,207),
    (0,-250,1071,188),(0,-311,1035,159)],16)
loft(head,B,[(0,-337,903,87,60),(0,-325,985,178,127),(0,-303,1080,243,160),
    (0,-264,1180,228,160),(0,-222,1258,158,112),(0,-188,1290,66,49)],20)
oval(head,R,0,-389,923,133,67,147,16)
oval(head,H,0,-419,926,107,49,130,16)
for s in (-1,1):
    cord(head,B,[(s*172,-355,1083,48),(s*150,-404,1006,41),
        (s*126,-425,895,27),(s*98,-445,829,17),(s*56,-456,791,3)],10)
    cord(head,R,[(s*186,-329,1023,36),(s*183,-367,925,20),
        (s*192,-397,837,11),(s*166,-422,738+22*s,2)])
    for i in range(5):
        z=820+40*i
        x=66+12*i
        cord(head,B,[(s*x,-431,z,15),(s*(x-21),-461,z+6,12),
            (s*(x-43-11*sin(i*5+s)),-478,z+27-14*i,1)],6)
    # Irregular clustered sockets, dark limbal ring and vertical slit.
    for i,(x,y,z,r) in enumerate([(61,-451,1100,46),(151,-418,1071,27),
            (114,-393,1176,28),(39,-396,1204,17),(198,-365,1127,15)]):
        z += s*(7+7*sin(i*4))
        r *= 1+.12*s*cos(i*2)
        oval(head,H,s*x,y,z,r*1.32,r*.87,r*1.38,12,6)
        oval(head,E,s*x,y-r*.51,z,r,r*.69,r*1.05,12,6)
        oval(head,H,s*x,y-r*1.16,z,r*.16,r*.09,r*.71,7,4)
    cord(head,H,[(s*12,-445,1157,6),(s*68,-438,1165,13),
        (s*146,-407,1135,11),(s*217,-342,1160,3)])

    side = '.L' if s>0 else '.R'
    arm,fore,hand,thigh,shin,foot = [name+side for name in ('upper_arm','forearm','hand','thigh','shin','foot')]
    # Arched humerus, shared elbow weights, long paired forearm bones.
    elbow = {arm:.5,fore:.5}
    cord([{'chest':.6,arm:.4},arm,arm,arm,elbow,fore,fore,fore,fore,hand],H,[
        (s*318,5,982,108),(s*413,-9,1020,129),(s*524,-33,1094,85),
        (s*634,-42,1149,57),(s*715,-69,1131,66),(s*741,-85,1010,68),
        (s*715,-114,886,56),(s*676,-128,698,35),(s*640,-140,544,36),
        (s*631,-166,450,44)],12)
    cord([arm,arm,elbow,fore,fore,fore],B,[(s*482,-111,1037,12),
        (s*618,-104,1150,22),(s*715,-128,1140,34),(s*765,-146,1031,27),
        (s*730,-170,879,20),(s*677,-165,677,4)],9)
    cord([elbow,elbow,elbow,elbow],B,[(s*709,-70,1095,51),(s*744,-44,1183,35),
        (s*805,-28,1272,15),(s*822,-72,1330,1)],9)
    cord(fore,R,[(s*701,-102,1010,24),(s*654,-139,888,22),
         (s*636,-153,763,13),(s*627,-158,572,6)])
    for z,r,mat in [(580,47,G),(548,49,C),(513,52,C),(484,53,G)]:
        x = s*(639+(z-540)*.11)
        loft(fore,mat,[(x,-150,z-12,r,r),(x,-150,z,r+3,r+3),(x,-150,z+13,r,r)])
    loft(hand,H,[(s*633,-237,316,65,31),(s*634,-214,355,89,52),
         (s*631,-171,431,64,49),(s*634,-145,495,35,36)])
    for i in range(5):
        k=i-2
        x=634+34*k
        end=640+67*k
        y=-346+16*k*k+12*s*k
        z=25+14*k*k+8*sin(i*3+s)
        cord(hand,H,[(s*x,-204,373,24),(s*(x+10*k),-264,313,23),
            (s*(end+8*k),y,193+10*k,15),(s*end,y-5,z+24,13),
            (s*(end-5*k),y-29,z,10)],8)
        cord(hand,B,[(s*end,y-5,z+36,14),(s*(end-5*k),y-27,z,12),
            (s*(end-9*k),y-66,13+5*k*k,8),(s*(end-12*k),y-96,8+4*k*k,1)])
    knee={thigh:.5,shin:.5}
    cord([thigh,thigh,thigh,knee,shin,shin,shin,foot],H,[(s*149,44,562,109),
        (s*239,4,530,117),(s*331,-74,442,85),(s*368,-93,360,63),
        (s*335,-26,295,54),(s*248,67,213,44),(s*202,54,127,40),(s*198,6,68,48)],11)
    cord([thigh,knee,shin],C,[(s*343,-134,459,24),(s*385,-142,367,46),(s*335,-74,274,8)],9)
    loft(foot,H,[(s*198,-63,4,78,115),(s*198,-65,39,98,133),
        (s*198,-27,78,79,103),(s*198,14,133,44,49)])
    for k in (-1,0,1):
        x=198+52*k
        cord(foot,B,[(s*x,-114,44,33),(s*x,-178,37,29),
             (s*(x+11*k),-221,25,17),(s*(x+17*k),-273+24*k*k,5,2)],8)

mesh = bpy.data.meshes.new('Crawler')
mesh.from_pydata(verts, [], faces)
old = crawler.data
crawler.data = mesh
crawler.name = 'Crawler'
bpy.data.meshes.remove(old)
crawler.vertex_groups.clear()
for (name,weight), indices in weights.items():
    assert name in rest
    group = crawler.vertex_groups.get(name) or crawler.vertex_groups.new(name=name)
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
for obj in (rig,crawler):
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,object_types={'ARMATURE','MESH'},
                         bake_anim=False,add_leaf_bones=False)
meta = source.with_suffix('.fbx.meta').read_text().replace('d5ec4b6049644af4a90cf916e0a66375','dd81381c604e4166ab37ff6c8ac62b14').replace('importAnimation: 1','importAnimation: 0')
out.with_suffix('.fbx.meta').write_text(meta)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 5
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 860, 800
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new('Studio')
scene.world.color = (.083,.091,.11)
for pos,power,color in [((-2,-3,4),320,(1,.83,.67)),((2,-2,2),170,(.62,.78,1)),((1,2,3),460,(.52,.74,1))]:
    bpy.ops.object.light_add(type='AREA', location=pos)
    light = bpy.context.object
    light.data.energy, light.data.size, light.data.color = power, 2, color
    light.rotation_euler = (Vector((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(2.3,-5,1.78))
scene.camera = cam = bpy.context.object
cam.rotation_euler = (Vector((0,-.04,.765))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type,cam.data.ortho_scale = 'ORTHO',2.05
scene.render.filepath = str(preview)
bpy.ops.render.render(write_still=True)
rig, crawler = load(out)
check = binds(rig,crawler)
assert check.keys() == rest.keys()
for name,(parent,bind) in rest.items():
    assert check[name][0] == parent
    assert max(abs(v) for row in check[name][1]-bind for v in row)<.0001, name
assert crawler.find_armature() == rig
assert all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in crawler.data.vertices)
assert len(crawler.data.materials)==6
tris = len(crawler.data.loop_triangles)
print('Crawler:',tris,'triangles;',len(check),'matching rest binds;',len(crawler.data.vertices),'weighted vertices;',crawler.dimensions[:])
assert tris < 18000
