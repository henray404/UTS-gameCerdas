"""Run from project root with Blender --background --factory-startup -t 2 --python."""
from math import sin, cos, tau, pi
from pathlib import Path
import re
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
source = root / 'Assets/SneakHouse/Models/Actors/08_stan_guard.fbx'
target = root / 'Assets/SneakHouse/Resources/Horror/hollow.fbx'
preview = root / 'Builds/Review/hollow-art.png'
target.parent.mkdir(exist_ok=True, parents=True)
preview.parent.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(source), use_anim=False)
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
body = next(o for o in scene.objects if o.type == 'MESH')
rig.data.pose_position = 'REST'

def binds(arm):
    return {b.name: (b.parent.name if b.parent else None, arm.matrix_world @ b.matrix_local) for b in arm.data.bones}

original = binds(rig)
mesh_world = body.matrix_world.copy()
body.data = mesh = bpy.data.meshes.new('HollowMan')
body.vertex_groups.clear()
colors = dict(Hide=(.013,.019,.032), Bone=(.71,.57,.38), Blood=(.21,.013,.019),
              Brass=(.43,.23,.065), Cloth=(.43,.37,.29), Eye=(1,.08,.045))
for name, color in colors.items():
    mat = bpy.data.materials.new('HH_' + name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Roughness'].default_value = .36 if name == 'Brass' else .69
    if name == 'Eye':
        shader.inputs['Emission Color'].default_value = mat.diffuse_color
        shader.inputs['Emission Strength'].default_value = 3
    mesh.materials.append(mat)

verts, faces, materials, weights = [], [], [], {}

def ring(points, bone):
    ids = list(range(len(verts), len(verts) + len(points)))
    verts.extend(points)
    for name, w in ([(bone, 1)] if isinstance(bone, str) else bone):
        weights.setdefault((name, w), []).extend(ids)
    return ids

def face(ids, mat):
    faces.append(ids)
    materials.append(list(colors).index(mat))

def bridge(a, b, mat):
    for i in range(len(a)):
        face((a[i-1], a[i], b[i], b[i-1]), mat)

def loft(rows, mat, n=20, hem=False):
    # Horizontal cross sections, bottom to top. Pleats fade toward waist.
    prev = None
    for j, (x,y,z,w,d,bone) in enumerate(rows):
        points = []
        for i in range(n):
            t = tau*i/n
            f = max(0, 1-j/4) if hem else 0
            r = 1 + f*(.055*cos(12*t)+.03*sin(7*t))
            tear = (.048*sin(11*t)+.025*cos(17*t)) if hem and not j else 0
            points.append((x+w*r*cos(t), y+d*r*sin(t), z+tear+f*.088*max(0,-sin(t))**8))
        row = ring(points,bone)
        if prev is None:
            face(row[::-1],mat)
        else:
            bridge(prev,row,mat)
        prev = row
    face(prev,mat)

def oval(x,y,z,w,d,h,bone,mat,n=14):
    loft([(x,y,z+h*sin(t),w*cos(t),d*cos(t),bone) for t in [(i-4)*.38 for i in range(9)]],mat,n)

def cord(path,bone,mat,n=7):
    centers = [Vector(p[:3]) for p in path]
    axis = Vector((0,1,0))
    for i,c in enumerate(centers):
        tangent = (centers[min(i+1,len(path)-1)]-centers[max(i-1,0)]).normalized()
        side = tangent.cross(axis).normalized()
        axis = side.cross(tangent).normalized()
        row = ring([c+path[i][3]*(axis*cos(tau*j/n)+side*sin(tau*j/n)) for j in range(n)],bone)
        if i:
            bridge(prev,row,mat)
        else:
            face(row[::-1],mat)
        prev = row
    face(prev,mat)

def mix(a,b):
    return [(a,.5),(b,.5)]

P,S,C,H = 'pelvis','spine','chest','head'
loft([(0,.03,.195,.334,.193,P),(0,.027,.30,.315,.185,P),(0,.01,.44,.283,.17,P),
      (0,0,.54,.25,.165,P),(0,0,.61,.205,.143,mix(P,S)),(0,0,.68,.194,.139,S),
      (0,0,.76,.22,.15,mix(S,C)),(0,0,.87,.304,.178,C),(0,.01,.95,.354,.166,C),
      (0,.02,.993,.304,.139,C),(0,0,1.035,.119,.112,C)],'Hide',60,True)
loft([(0,0,.976,.118,.106,C),(0,0,1.043,.09,.087,'neck'),(0,0,1.24,.084,.085,H)],'Blood')
for s, suffix in [(-1,'.R'),(1,'.L')]:
    a,f,h,l,k,b = [name+suffix for name in ['upper_arm','forearm','hand','thigh','shin','foot']]
    x = s*.155
    loft([(x,0,.079,.045,.054,b),(x,0,.14,.038,.043,k),(x,0,.303,.048,.055,mix(l,k)),
          (x,0,.39,.064,.068,l),(x,0,.54,.083,.08,l)],'Hide')
    loft([(x,-.056,.002,.071,.146,b),(x,-.056,.024,.074,.15,b),(x,-.055,.06,.071,.144,b),
          (x,-.014,.088,.063,.096,b),(x,0,.14,.051,.068,b)],'Hide')
    loft([(s*.523,-.063,.543,.058,.064,f),(s*.518,-.058,.59,.054,.056,f),
          (s*.49,-.034,.68,.046,.05,f),(s*.47,-.016,.74,.067,.07,mix(a,f)),
          (s*.412,-.008,.827,.076,.088,a),(s*.343,0,.926,.105,.118,a),
          (s*.305,0,.982,.094,.097,mix(C,a)),(s*.291,0,1.007,.045,.054,C)],'Hide')
    loft([(s*.525,-.067,.514,.053,.054,f),(s*.523,-.066,.536,.059,.059,f),
          (s*.522,-.065,.552,.056,.057,f)],'Cloth')
    oval(s*.526,-.075,.478,.048,.031,.071,h,'Bone')
    for j in range(5):
        u = (j-2)*.019
        z = [.35,.29,.265,.286,.317][j]
        cord([(s*(.526+u),-.08,.48,.013),(s*(.526+u*1.35),-.092,.427,.012),
              (s*(.526+u*1.9),-.103,z+.049,.008),(s*(.51+u*1.93),-.085,z+.012,.005),
              (s*(.498+u*1.9),-.07,z,.001)],h,'Bone')
    # Upturned collar and folded lapels.
    loft([(s*.102,-.105,.838,.031,.034,C),(s*.154,-.085,.954,.099,.092,C),
          (s*.196,.008,1.036,.086,.121,C),(s*.233,.072,1.145,.042,.065,C),
          (s*.258,.12,1.21,.004,.007,C)],'Hide')
    cord([(s*.237,-.109,.974,.006),(s*.17,-.16,.911,.009),(s*.095,-.171,.837,.007),
          (s*.012,-.148,.713,.003)],C,'Blood')
    for j in range(3):
        oval(s*(.059+j*.018),-.158-j*.006,.758+.048*j,.013,.009,.013,C,'Brass',10)
    for i in range(4):
        x = s*(.055+.046*i)
        cord([(x,-.146+.012*i,.5,.012),(x*1.13,-.165+.014*i,.387,.017),
              (x*1.36,-.183+.018*i,.245,.012),(x*1.32,-.179+.018*i,.128+.027*sin(i*4+s),.001)],P,'Hide')

# Continuous shell from occiput around parchment brow, down into a deep asymmetric socket.
prev = None
for w,h,z,y,offset,mat in [(.035,.06,1.445,.153,0,'Hide'),(.146,.258,1.44,.118,0,'Hide'),
        (.196,.341,1.439,.015,0,'Hide'),(.195,.357,1.439,-.087,0,'Bone'),
        (.181,.351,1.439,-.152,0,'Bone'),(.151,.313,1.429,-.205,0,'Bone'),
        (.116,.26,1.41,-.24,.004,'Bone'),(.093,.237,1.406,-.252,.008,'Bone'),
        (.084,.229,1.405,-.244,.008,'Blood'),(.077,.216,1.404,-.229,.008,'Blood'),
        (.071,.201,1.405,-.198,.009,'Hide'),(.055,.162,1.413,-.162,.012,'Hide')]:
    points = []
    for i in range(48):
        t = tau*i/48
        ripple = .003*sin(9*t)+.002*cos(13*t)
        points.append((offset+w*cos(t)*(1+.27*sin(t))+ripple,y+.036*sin(t)**2+ripple,z+h*sin(t)))
    row = ring(points,H)
    if prev is None:
        face(row[::-1],mat)
    else:
        bridge(prev,row,mat)
    prev = row
face(prev,'Hide')
oval(.014,-.206,1.484,.049,.026,.044,H,'Hide')
oval(.014,-.231,1.484,.03,.015,.026,H,'Eye',20)
oval(.014,-.246,1.484,.006,.004,.021,H,'Hide',10)
for s in [-1,1]:
    for i in range(5):
        z = 1.276+.029*i+.007*s
        x = .008+s*(.063+.006*i)
        cord([(x,-.237,z,.003),(x+s*.014,-.253,z+.005,.004),
              (x+s*.033,-.246,z+.012,.003),(x+s*.039,-.228,z+.013,.002)],H,'Brass',6)

mesh.from_pydata(verts, [], faces)
for poly, idx in zip(mesh.polygons,materials):
    poly.material_index = idx
    poly.use_smooth = True
for (name,weight), ids in weights.items():
    group = body.vertex_groups.get(name) or body.vertex_groups.new(name=name)
    group.add(ids,weight,'REPLACE')
mesh.update()
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.export_scene.fbx(filepath=str(target),use_selection=True,object_types={'ARMATURE','MESH'},
                         bake_anim=False,add_leaf_bones=False,use_mesh_modifiers=False)
meta = Path(str(source)+'.meta').read_text()
meta = re.sub(r'^guid: .*$', 'guid: 98a9b22bd324453cbbb4eb676fac705a',meta,flags=re.M)
Path(str(target)+'.meta').write_text(meta.replace('importAnimation: 1','importAnimation: 0'))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(target))
scene = bpy.context.scene
rig, = [o for o in scene.objects if o.type=='ARMATURE']
body, = [o for o in scene.objects if o.type=='MESH']
rest = binds(rig)
assert original.keys()==rest.keys() and all(original[n][0]==rest[n][0] for n in rest)
error = max(abs(x-y) for a,b in [(mesh_world,body.matrix_world)]+[(original[n][1],rest[n][1]) for n in rest]
            for u,v in zip(a,b) for x,y in zip(u,v))
tris = sum(len(p.vertices)-2 for p in body.data.polygons)
print('Hollow:',len(rest),'bones; max matrix delta',error,'triangles',tris,'size',body.dimensions[:])
assert error < .0001 and tris < 18000 and body.find_armature()==rig and not bpy.data.actions
assert all(abs(sum(g.weight for g in v.groups)-1)<.0001 for v in body.data.vertices)
assert {m.name for m in body.data.materials} == {'HH_'+n for n in colors}
scene.world = bpy.data.worlds.new('Slate')
scene.world.color = (.115,.135,.16)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 6
scene.render.resolution_x,scene.render.resolution_y = 540,700
scene.render.resolution_percentage = 100
for pos,energy,tint in [((-2,-3,3),230,(1,.83,.65)),((1,1,2),180,(.53,.72,1)),((2,-2,1),70,(.55,.69,1))]:
    bpy.ops.object.light_add(type='AREA',location=pos)
    light = bpy.context.object
    light.rotation_euler = (Vector((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
    light.data.energy,light.data.color,light.data.size = energy,tint,2
bpy.ops.object.camera_add(location=(1.45,-4.5,1.27))
scene.camera = cam = bpy.context.object
cam.rotation_euler = (Vector((0,0,.901))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = 1.995
scene.render.filepath = str(preview)
bpy.ops.render.render(write_still=True)
