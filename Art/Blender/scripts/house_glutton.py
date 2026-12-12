"""Run in background Blender with --factory-startup -t 2 --python house_glutton.py."""
from pathlib import Path
from math import sin, cos, pi, sqrt, asin
from random import Random
import bpy
import bmesh
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
base = root / 'Assets/SneakHouse/Models/Actors/02_clawhauser_guard.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/glutton.fbx'
preview = root / 'Builds/Review/glutton-art.png'
out.parent.mkdir(parents=True, exist_ok=True)
preview.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(base), use_anim=False)
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
source = next(o for o in scene.objects if o.type == 'MESH')
rig.data.pose_position = 'REST'
rig.animation_data_clear()
mesh_world = source.matrix_world.copy()
bpy.data.objects.remove(source, do_unlink=True)


def bind(a):
    return {b.name: (b.parent.name if b.parent else None, a.matrix_world @ b.matrix_local)
            for b in a.data.bones}


original = bind(rig)
rng = Random(52)
V, F, M, W = [], [], [], []
hide, bone, blood, brass, cloth, eye, ember = range(7)
colors = {'Hide': (.028,.043,.059), 'Bone': (.60,.46,.30), 'Blood': (.22,.013,.019),
          'Brass': (.34,.18,.054), 'Cloth': (.35,.30,.234), 'Eye': (1,.033,.012), 'Ember': (1,.009,.002)}


def blend(z, chain):
    for (lo,a),(hi,b) in zip(chain, chain[1:]):
        if z <= lo or (a == b and z < hi):
            return {a:1}
        if z < hi:
            t = (z-lo)/(hi-lo)
            return {a:1-t,b:t}
    return {chain[-1][1]:1}


def trunk(z):
    return blend(z, [(0.57,'pelvis'),(.795,'spine'),(1.035,'chest')])


def loft(rows, mat, weight, caps=True):
    start = len(V)
    n = len(rows[0])
    for j,row in enumerate(rows):
        for i,p in enumerate(row):
            V.append(tuple(p))
            W.append({weight:1} if isinstance(weight,str) else weight(p[2]))
            if j:
                a = start+j*n+i
                b = start+j*n+(i+1)%n
                F.append((a-n,b-n,b,a))
                M.append(mat[i] if isinstance(mat,list) else mat)
    if caps:
        F.extend([tuple(range(start+n-1,start-1,-1)),tuple(range(len(V)-n,len(V)))])
        M.extend([mat[0] if isinstance(mat,list) else mat]*2)


def tube(points, mat, weight, n=9, depth=1):
    path = [Vector(p[:3]) for p in points]
    rows = []
    axis = Vector((0,1,0))
    for i,(p,point) in enumerate(zip(path,points)):
        direction = (path[min(i+1,len(path)-1)]-path[max(0,i-1)]).normalized()
        if abs(axis.dot(direction)) > .99:
            axis = Vector((1,0,0))
        side = direction.cross(axis).normalized()
        axis = side.cross(direction)
        rows.append([p+point[3]*(side*cos(2*pi*k/n)+axis*depth*sin(2*pi*k/n)) for k in range(n)])
    loft(rows,mat,weight)


def oval(x,y,z,w,d,h,mat,weight,n=12,rings=8):
    rows = []
    for j in range(rings+1):
        a = (j/rings-.5)*3.03
        rows.append([(x+w*cos(a)*cos(2*pi*i/n),y+d*cos(a)*sin(2*pi*i/n),z+h*sin(a)) for i in range(n)])
    loft(rows,mat,weight)


# Each cross section turns inward at the torn edges, down to a recessed hot gullet.
profile = [(.425,.135,.15,.02,0),(.47,.285,.286,.016,0),(.53,.37,.36,0,.042),
           (.62,.438,.42,-.018,.105),(.74,.47,.466,-.016,.156),(.84,.469,.47,-.009,.165),
           (.95,.455,.442,.008,.14),(1.045,.443,.406,.02,.103),(1.13,.445,.37,.038,.065),
           (1.21,.431,.346,.064,.015),(1.28,.398,.33,.083,0),(1.36,.351,.30,.103,0),
           (1.46,.285,.245,.116,0),(1.54,.201,.174,.12,0),(1.58,.095,.087,.12,0)]


def section(z):
    for a,b in zip(profile,profile[1:]):
        if z <= b[0]:
            t = (z-a[0])/(b[0]-a[0])
            return [u+t*(v-u) for u,v in zip(a[1:],b[1:])]


def edge(z,s):
    w,d,y,g = section(z)
    return s*g,y-d*sqrt(1-(g/w)**2)


rows = []
for j in range(33):
    z = .425+1.155*j/32
    w,d,y,g = section(z)
    g = max(.002,g)
    angle = asin(g/w)
    row = []
    for i in range(33):
        a = angle+(2*pi-2*angle)*i/32
        bulge = 1+.012*sin(5*a+z*13)*sin(a)**2
        row.append((w*sin(a)*bulge,y-d*cos(a)*bulge,z))
    lip = row[0][1]
    deep = min(.11,g*.95)
    for k in (-.82,-.49,-.24,.24,.49,.82):
        row.append((g*k,lip+deep*(1-k*k),z))
    rows.append(row)
loft(rows,[hide]*32+[blood,hide,blood,ember,blood,hide,blood],trunk)
for j in range(32):
    if rows[j][0][2] >= 1.21 or rows[j+1][0][2] <= .47:
        M[j*39+32:(j+1)*39] = [hide]*7

for s,suffix in ((1,'.L'),(-1,'.R')):
    arm,fore,hand = [key+suffix for key in ('upper_arm','forearm','hand')]
    thigh,shin,foot = [key+suffix for key in ('thigh','shin','foot')]

    def sleeve(z):
        return blend(z,[(.56,hand),(.67,fore),(.775,fore),(.90,arm),(1.10,arm),(1.30,'chest')])

    def leg(z):
        return blend(z,[(.10,foot),(.20,shin),(.30,shin),(.42,thigh),(.55,thigh),(.68,'pelvis')])

    tube([(s*x,y,z,r) for x,y,z,r in [(.206,.01,.665,.12),(.202,.01,.54,.19),(.212,.01,.435,.169),(.218,-.015,.37,.134),(.218,-.024,.325,.128),(.216,.015,.266,.131),(.21,.018,.174,.102),(.207,.005,.095,.096)]],hide,leg,16,1.13)
    tube([(s*.21,y,z,r) for y,z,r in [(.012,.162,.086),(-.02,.116,.115),(-.063,.067,.138),(-.069,.018,.137),(-.068,.004,.122)]],hide,foot,16,1.36)
    for k in range(3):
        x = s*(.21+(k-1)*.074)
        tube([(x,-.17,.072,.042),(x,-.243,.054,.037),(x+s*.01,-.305+.012*k,.024,.009)],bone,foot,7)
    for j in range(3):
        z = .156+.035*j
        tube([(s*.21,.014,z,.113+.009*j),(s*.21,.014,z+.032,.122+.009*j)],cloth if j!=1 else brass,leg,14,1.17)

    tube([(s*x,y,z,r) for x,y,z,r in [(.262,.05,1.30,.102),(.355,.036,1.219,.171),(.425,.008,1.125,.188),(.50,-.005,1.036,.167),(.552,-.006,.929,.142),(.59,-.016,.853,.118),(.61,-.028,.786,.131),(.641,-.047,.713,.116),(.649,-.072,.625,.079),(.65,-.092,.567,.077)]],hide,sleeve,16,1.05)
    for j in range(4):
        z = .604+j*.036
        x = s*(.653-j*.006)
        r = [.091,.104,.12,.131][j]
        tube([(x,-.075+j*.009,z,r),(x-s*.004,-.066+j*.009,z+.033,r+.007)],brass if j in (0,3) else cloth,sleeve,14,1.09)
    oval(s*.651,-.106,.539,.092,.09,.117,hide,hand)
    for j in range(4):
        x = s*(.59+.041*j)
        z = .353+.019*abs(j-1)+rng.uniform(-.01,.01)
        tube([(x,-.128,.514,.03),(x+s*.012,-.156,.454,.026),(x+s*.012,-.172,z,.021),(x,-.196,z-.013,.016)],hide,hand,8)
        tube([(x+s*.011,-.17,z+.013,.022),(x,-.201,z-.014,.016),(x-s*.012,-.21,z-.061,.001)],bone,hand,7)
    tube([(s*.6,-.127,.56,.046),(s*.555,-.168,.516,.036),(s*.55,-.199,.461,.022)],hide,hand)
    tube([(s*.55,-.199,.469,.024),(s*.553,-.215,.435,.014),(s*.575,-.228,.411,.001)],bone,hand,7)

    # Pulled skin pleats radiate from the lip and wrap around the flanks.
    for k in range(6):
        points = []
        for j in range(8):
            t = j/7
            z = .585+.102*k+t*(.17-.019*k)+.025*sin(t*pi)
            w,d,y,g = section(z)
            a = asin(g/w)+.018+t*(1.17+.1*sin(k))
            points.append((s*w*sin(a),y-d*cos(a),z,.005+.022*sin(pi*t)**.7))
        tube(points,hide,trunk,7)
    lip = []
    for j in range(25):
        z = .49+j*.03
        x,y = edge(z,s)
        lip.append((x,y,z,.008+.024*sin(pi*j/24)**.6+rng.random()*.006))
    tube(lip,blood,trunk,10)
    for j in range(17):
        z = .551+j*.0365+.009*s+rng.uniform(-.005,.005)
        x,y = edge(z,s)
        size = min(.029,abs(x)*.33)*rng.uniform(.77,1.09)
        length = abs(x)*rng.uniform(.42,.90)
        bend = (.842-z)*.19+rng.uniform(-.021,.021)
        tube([(x+s*.013,y-.011,z,size*.74),(x,y-.034,z,size),(x-s*length*.47,y-.05,z+bend*.24,size*.62),(x-s*length,y-.043,z+bend,.001)],bone,trunk,8)
    for j in range(10):
        z = .635+j*.045+.012*s
        x,y = edge(z,s)
        tube([(x*.84,y+.021,z,.017),(x*.6,y-.005,z,.012),(x*.31,y+.014,z+.028*cos(j),.001)],bone,trunk,6)

# Small blindfold-like skull, buried under the raised back.
oval(0,-.224,1.367,.17,.164,.211,hide,'head',20,14)
tube([(0,-.24,1.503,.115),(0,-.282,1.46,.146),(0,-.305,1.377,.133),(0,-.32,1.313,.098),(0,-.326,1.243,.066),(0,-.323,1.219,.036)],hide,'head',16,.87)
for s in (-1,1):
    oval(.063*s,-.408,1.371,.026,.017,.013,eye,'head')
    tube([(s*x,y,z,r) for x,y,z,r in [(.008,-.421,1.393,.015),(.054,-.413,1.407,.026),(.105,-.381,1.425,.031),(.156,-.306,1.424,.015)]],hide,'head',9)
    tube([(s*.127,-.346,1.364,.021),(s*.092,-.391,1.326,.021),(s*.056,-.393,1.272,.011),(s*.024,-.381,1.237,.004)],hide,'head',8)
    tube([(s*.018,-.419,1.332,.012),(s*.041,-.399,1.30,.008),(s*.029,-.387,1.253,.003)],blood,'head',6)
    for j in range(3):
        z = 1.271+.018*j
        tube([(s*.016,-.398-j*.009,z-.006,.004),(s*.052,-.385-j*.007,z+.006,.004)],brass,'head',5)
    # Tarnished staples closing old incisions high on the shoulders.
    for k in range(5):
        x = .175+.041*k
        z = 1.281-.027*k
        def surface(x,z):
            w,d,y,g = section(z)
            return y-d*sqrt(1-(x/w)**2)
        y = surface(x,z)
        tube([(s*(x-.016),surface(x-.016,z-.031),z-.031,.006),(s*x,y-.019,z,.008),(s*(x+.016),surface(x+.016,z+.031),z+.031,.006)],brass,trunk,6)

mesh = bpy.data.meshes.new('Glutton')
mesh.from_pydata(V,[],F)
obj = bpy.data.objects.new('Glutton',mesh)
scene.collection.objects.link(obj)
obj.parent = rig
obj.matrix_world = mesh_world
obj.modifiers.new('Skin','ARMATURE').object = rig
for key,rgb in colors.items():
    mat = bpy.data.materials.new('HH_'+key)
    mat.diffuse_color = (*rgb,1)
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = (*rgb,1)
    shader.inputs['Roughness'].default_value = .38 if key in ('Blood','Eye','Brass') else .66
    if key in ('Eye','Ember'):
        shader.inputs['Emission Color'].default_value = (*rgb,1)
        shader.inputs['Emission Strength'].default_value = 3 if key=='Eye' else 9
    mesh.materials.append(mat)
for poly,index in zip(mesh.polygons,M):
    poly.material_index = index
    poly.use_smooth = True
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
bm.to_mesh(mesh)
bm.free()
groups = {name:obj.vertex_groups.new(name=name) for name in original}
for i,weights in enumerate(W):
    for name,value in weights.items():
        groups[name].add([i],value,'REPLACE')
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
obj.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,object_types={'ARMATURE','MESH'},
                         bake_anim=False,add_leaf_bones=False,apply_scale_options='FBX_SCALE_UNITS')
meta = Path(str(base)+'.meta').read_text()
Path(str(out)+'.meta').write_text(meta.replace('99fb3d3af3fc09a44a9edbac79204e6d','fb2576f9db2a45dba491898a5073fbe6').replace('importAnimation: 1','importAnimation: 0'))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(out),use_anim=False)
scene = bpy.context.scene
rig, = [o for o in scene.objects if o.type=='ARMATURE']
obj, = [o for o in scene.objects if o.type=='MESH']
rig.data.pose_position = 'REST'
assert len(scene.objects)==2 and obj.find_armature()==rig
actual = bind(rig)
assert original.keys()==actual.keys()
for name,(parent,matrix) in original.items():
    assert actual[name][0]==parent and max(abs(v) for row in matrix-actual[name][1] for v in row)<1e-5,name
assert max(abs(v) for row in obj.matrix_world-mesh_world for v in row)<1e-5
assert all(abs(sum(g.weight for g in v.groups)-1)<1e-5 for v in obj.data.vertices)
assert [m.name for m in obj.data.materials]==['HH_'+k for k in colors]
tris = len(obj.data.loop_triangles)
assert 0<tris<18000,tris
print('Verified',len(actual),'bones;',tris,'triangles;',obj.dimensions)

scene.world = bpy.data.worlds.new('Studio')
scene.world.color = (.032,.04,.055)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 5
scene.render.resolution_x = scene.render.resolution_y = 720
scene.render.resolution_percentage = 100
scene.render.filepath = str(preview)
for pos,power,color in [((-2,-3,4),270,(1,.83,.68)),((2,-2,1.7),90,(.55,.74,1)),((1,1,2.4),175,(.49,.72,1))]:
    bpy.ops.object.light_add(type='AREA',location=pos)
    light = bpy.context.object
    light.rotation_euler = (Vector((0,0,.85))-light.location).to_track_quat('-Z','Y').to_euler()
    light.data.energy,light.data.color,light.data.size = power,color,1.65
bpy.ops.object.camera_add(location=(1.6,-4.6,1.67))
scene.camera = cam = bpy.context.object
cam.rotation_euler = (Vector((0,-.03,.80))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = 1.85
bpy.ops.render.render(write_still=True)
