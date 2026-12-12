"""Run Blender --background --factory-startup -t 2 --python house_sentry.py."""
from pathlib import Path
from math import sin, cos, pi
import bpy
import bmesh
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
source = root / 'Assets/SneakHouse/Models/Actors/sentry_bull.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/sentry.fbx'
preview = root / 'Builds/Review/sentry-art.png'
out.parent.mkdir(parents=True, exist_ok=True)
preview.parent.mkdir(parents=True, exist_ok=True)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    rig, mesh = sorted(bpy.context.scene.objects, key=lambda o: o.type)
    rig.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    return rig, mesh


def binds(rig, mesh):
    return {b.name: (b.parent.name if b.parent else None,
                     (rig.matrix_world @ b.matrix_local).inverted() @ mesh.matrix_world)
            for b in rig.data.bones}


rig, model = load(source)
original = binds(rig, model)
to_local = model.matrix_world.inverted()
H, B, R, G, C, E = range(6)
palette = {'Hide': (.042,.056,.078), 'Bone': (.52,.42,.29), 'Blood': (.21,.026,.021),
           'Brass': (.42,.215,.061), 'Cloth': (.39,.32,.24), 'Eye': (1,.006,.002)}
verts, faces, styles, groups = [], [], [], {}


def shell(bone, mat, rings, smooth=False):
    n = len(rings[0])
    start = len(verts)
    for row in rings:
        verts.extend(to_local @ Vector(p) for p in row)
    groups.setdefault(bone, []).extend(range(start, len(verts)))
    faces.append(tuple(range(start, start+n)))
    for j in range(start, len(verts)-n, n):
        for i in range(n):
            a, b = j+i, j+(i+1)%n
            faces.append((a,b,b+n,a+n))
    faces.append(tuple(range(len(verts)-n,len(verts))))
    styles.extend([(mat,smooth)] * (len(faces)-len(styles)))


def loft(bone, mat, x, rows, n=12, smooth=False):
    angles = [(i+.5)*2*pi/n for i in range(n)]
    shell(bone,mat,[[(x+w*cos(a),y+d*sin(a),z) for a in angles] for z,y,w,d in rows],smooth)


def orb(bone, mat, x,y,z,w,d,h,n=10):
    loft(bone,mat,x,[(z+h*sin(a),y,w*cos(a),d*cos(a)) for a in (-1.42,-.91,-.39,.23,.81,1.4)],n,True)


def tube(bone,mat,path,n=9):
    centers = [Vector(row[:3]) for row in path]
    rings = []
    u = Vector((0,1,0))
    for i,p in enumerate(centers):
        axis = (centers[min(i+1,len(path)-1)]-centers[max(i-1,0)]).normalized()
        v = axis.cross(u).normalized()
        u = v.cross(axis)
        rings.append([p+path[i][3]*(u*cos(j*2*pi/n)+v*sin(j*2*pi/n)) for j in range(n)])
    shell(bone,mat,rings,True)


def plate(bone,mat,points,depth=.025):
    shell(bone,mat,[points,[(x,y+depth,z) for x,y,z in points]])


# Barrel chest and high withers. Overlap the joint caps at the original pivots.
loft('pelvis',H,0,[(.87,0,.19,.14),(.99,0,.316,.22),(1.19,0,.28,.207)],16,True)
loft('spine',H,0,[(1.05,0,.248,.19),(1.28,0,.294,.24),(1.54,.008,.359,.302),
                  (1.78,.015,.441,.343),(1.91,.033,.397,.29),(2.057,.065,.205,.156)],18,True)
orb('neck',H,0,.006,2.023,.212,.218,.247)
loft('pelvis',R,0,[(1.043,0,.32,.239),(1.144,0,.305,.23)])
for z in (1.046,1.136):
    loft('pelvis',G,0,[(z,0,.323,.243),(z+.014,0,.323,.243)])
for i in range(-3,4):
    a = i*.42
    x,y = .305*sin(a),-.244*cos(a)
    h = .69+.053*((i*5)%4)
    plate('pelvis',C if i%3 else R,[(x-.063,y,1.06),(x+.064,y,1.06),(x+.071,y-.03,h+.055),
                                  (x+.018,y-.04,h+.1),(x-.005,y-.04,h),(x-.063,y-.028,h+.044)],.013)
    orb('pelvis',G,x,y-.014,1.093,.014,.014,.014,7)

# Recessed sockets, fluted visor, articulated jaw.
loft('head',H,0,[(2.035,-.173,.106,.143),(2.156,-.138,.206,.203),(2.316,-.106,.245,.235),
                 (2.45,-.079,.217,.198),(2.515,-.068,.123,.126)],14)
loft('jaw',R,0,[(1.994,-.31,.084,.071),(2.042,-.313,.144,.121),(2.112,-.314,.154,.117)])
loft('head',H,0,[(2.085,-.334,.152,.132),(2.174,-.328,.165,.135),(2.255,-.26,.103,.11)],10)
for s,side in ((1,'.L'),(-1,'.R')):
    def mask(mat,points,depth=.025):
        plate('head',mat,[(s*x,y,z) for x,y,z in points],depth)

    mask(E,[(.04,-.363,2.269),(.174,-.314,2.314),(.146,-.331,2.271),(.077,-.363,2.252)])
    mask(G,[(0,-.396,2.285),(.216,-.306,2.336),(.248,-.247,2.431),(.098,-.318,2.47),(0,-.363,2.513)],.069)
    mask(H,[(.025,-.399,2.316),(.195,-.324,2.359),(.211,-.282,2.419),(.06,-.36,2.45)],.036)
    mask(G,[(.079,-.367,2.239),(.2,-.304,2.288),(.23,-.259,2.213),(.151,-.345,2.07),(.125,-.379,2.169)],.066)
    mask(H,[(.138,-.359,2.22),(.209,-.307,2.26),(.167,-.35,2.132)],.034)
    mask(B,[(0,-.471,2.161),(.074,-.43,2.172),(.031,-.398,2.29),(0,-.405,2.382)],.059)
    orb('head',R,s*.098,-.445,2.137,.034,.017,.021,8)
    for x,y,z in ((.16,-.341,2.389),(.18,-.34,2.225),(.044,-.388,2.41)):
        orb('head',G,s*x,y,z,.012,.012,.012,7)
    for i in range(3):
        x = s*(.064+.029*i)
        tube('jaw',B,[(x,-.419+.009*i,2.048,.018),(x*1.04,-.435+.01*i,2.111+.012*i,.002)],7)
    # Sweep outward before hooking inwards. Unequal tips and worn ferrules.
    horn = [(s*x,y,z,r) for x,y,z,r in [(.158,-.088,2.364,.125),(.266,-.088,2.39,.126),
            (.373,-.08,2.409,.104),(.472,-.075,2.448,.09),(.555,-.083,2.524,.071),
            (.596,-.113,2.619,.049),(.591,-.167,2.712,.029),(.547,-.23,2.796+s*.019,.003)]]
    tube('head',B,horn,14)
    tube('head',G,horn[:1]+[(s*.282,-.088,2.393,.133)],14)
    for k in range(3):
        tube('head',H if k==0 else G,[(s*(.286+.033*k+t),-.085,2.395+.006*k,.128-.006*k) for t in (0,.012)],12)
    tube('head',H,[(s*.166,-.04,2.294,.061),(s*.328,-.049,2.265,.052),(s*.393,-.03,2.215,.004)])

    arm,fore,hand = [p+side for p in ('upperarm','elbow','hand')]
    x = s*.42
    orb(arm,H,x,.01,1.673,.147,.17,.316)
    loft(arm,H,x,[(1.713,0,.19,.224),(1.799,0,.218,.247),(1.932,0,.187,.217),(2.008,0,.107,.139)],12)
    for z,w in ((1.718,.2),(1.793,.225),(1.925,.198)):
        loft(arm,G,x,[(z,0,w,w+.031),(z+.019,0,w-.004,w+.027)])
    for i in (-1,0,1):
        orb(arm,G,x+i*.108,-.236+.038*abs(i),1.851,.019,.019,.019,7)
    loft(fore,H,x,[(.973,0,.085,.093),(1.14,0,.116,.134),(1.323,0,.143,.153),(1.457,0,.099,.11)],12,True)
    for z,w,m in ((1.014,.104,G),(1.07,.114,R),(1.129,.126,C),(1.346,.147,G),(1.402,.13,R)):
        loft(fore,m,x,[(z,0,w,w+.012),(z+.04,0,w,w+.012)])
    orb(hand,H,x,0,.929,.097,.112,.146)
    for i in range(4):
        y = -.075+.05*i
        tube(f'finger{i}'+side,H,[(x,y,.925,.038),(x+s*.013,y,.822,.032),(x,y,.777,.025)],7)
        tube(f'finger{i}_tip'+side,B,[(x,y,.79,.026),(x-.024*s,y,.736,.016),(x-.058*s,y,.716,.002)],7)
    tube(hand,H,[(x,-.059,.957,.051),(x-s*.064,-.115,.91,.036),(x-s*.076,-.1,.836,.017)])
    x = s*.175
    thigh,shin,foot = [p+side for p in ('thigh','shin','foot')]
    orb(thigh,H,x,0,.777,.149,.158,.302)
    loft(shin,H,x,[(.102,0,.093,.111),(.253,.025,.087,.095),(.424,.023,.124,.137),(.56,0,.114,.12)],12,True)
    orb(shin,H,x,-.102,.534,.102,.065,.108)
    for z,w in ((.149,.103),(.206,.1),(.411,.132)):
        loft(shin,G if z!=.206 else R,x,[(z,.019,w,w+.013),(z+.033,.019,w,w+.013)])
    for k in (-1,1):
        loft(foot,H,x+.066*k,[(.009,-.093,.068,.202),(.053,-.093,.071,.201),(.145,-.061,.059,.139),(.19,0,.044,.088)],9)
    # Harness curves around chest to a dorsal yoke.
    path = [(.066,-.318,1.538),(.181,-.303,1.712),(.298,-.228,1.873),(.309,-.126,1.963),
            (.299,.05,2.003),(.265,.23,1.923),(.164,.326,1.724),(.032,.337,1.56)]
    shell('spine',R,[[(s*(a+dx),y+dy,z) for dx,dy in ((-.048,-.021),(.048,-.021),(.048,.021),(-.048,.021))] for a,y,z in path])
    for a,y,z in path[:3]+path[-2:]:
        orb('spine',G,s*a,y-.029 if y<0 else y+.028,z,.017,.017,.017,7)


def ring(bone,y,z,r,w):
    tube(bone,G,[(r*cos(i*pi/12),y,z+r*sin(i*pi/12),w) for i in range(25)],8)


ring('head',-.479,2.077,.063,.012)
ring('spine',-.354,1.537,.086,.019)
# Open bell with a missing wedge and jagged fracture beside the clapper.
orb('spine',H,0,-.364,1.336,.038,.038,.126)
orb('spine',G,0,-.364,1.218,.046,.046,.048)
profile = [(.032,1.492),(.094,1.45),(.107,1.408),(.117,1.312),(.157,1.256),(.161,1.23),
           (.142,1.23),(.097,1.31),(.082,1.405),(.024,1.467)]
rings = []
for i in range(23):
    a = -1.26+i*.267
    rings.append([(r*cos(a),-.364+r*sin(a),z+(.073 if i in (0,21) and z<1.26 else 0)) for r,z in profile])
shell('spine',G,rings)

mesh = bpy.data.meshes.new('Reliquary')
mesh.from_pydata(verts,[],faces)
model.data = mesh
model.vertex_groups.clear()
for name,indices in groups.items():
    assert name in original
    model.vertex_groups.new(name=name).add(indices,1,'REPLACE')
for name,color in palette.items():
    mat = bpy.data.materials.new('HH_'+name)
    mat.diffuse_color = (*color,1)
    mat.use_nodes = True
    inputs = next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED').inputs
    inputs['Base Color'].default_value = (*color,1)
    if name=='Brass':
        inputs['Metallic'].default_value = .65
    if name=='Eye':
        inputs['Emission Color'].default_value = (*color,1)
        inputs['Emission Strength'].default_value = 5
    mesh.materials.append(mat)
for poly,(index,smooth) in zip(mesh.polygons,styles):
    poly.material_index,poly.use_smooth = index,smooth
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
bm.to_mesh(mesh)
bm.free()
rig.select_set(True)
model.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,bake_anim=False,add_leaf_bones=False,
                         apply_scale_options='FBX_SCALE_UNITS',use_mesh_modifiers=False)
meta = Path(str(source)+'.meta').read_text().replace('4c927c7b683a47938d29be13ca29c9a7','b7a0af18cb9144a4a5cda36de9fc8760').replace('importAnimation: 1','importAnimation: 0')
Path(str(out)+'.meta').write_text(meta)
rig,model = load(out)
actual = binds(rig,model)
assert actual.keys()==original.keys() and model.find_armature()==rig
for name,(parent,matrix) in original.items():
    assert parent==actual[name][0] and max(abs(v) for row in matrix-actual[name][1] for v in row)<.0001,name
assert all(abs(sum(g.weight for g in p.groups)-1)<.001 for p in model.data.vertices)
assert {m.name for m in model.data.materials}=={'HH_'+k for k in palette}
assert len(model.data.loop_triangles)<18000
print('Validated:',len(actual),'bones,',len(model.data.loop_triangles),'triangles')
scene = bpy.context.scene
scene.world = bpy.data.worlds.new('Backdrop')
scene.world.color = (.033,.042,.062)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 5
scene.render.resolution_x,scene.render.resolution_y = 660,940
scene.render.resolution_percentage = 100
scene.render.filepath = str(preview)
for pos,power,color in [((-3,-4,5),510,(1,.8,.64)),((3,-2,3),240,(.62,.75,1)),((1,2,4),600,(.73,.84,1))]:
    bpy.ops.object.light_add(type='AREA',location=pos)
    light = bpy.context.object
    light.rotation_euler = (Vector((0,0,1.5))-light.location).to_track_quat('-Z','Y').to_euler()
    light.data.energy,light.data.color,light.data.size = power,color,2.5
bpy.ops.object.camera_add(location=(2.55,-7,2.83))
cam = scene.camera = bpy.context.object
cam.rotation_euler = (Vector((0,0,1.405))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type,cam.data.ortho_scale = 'ORTHO',3.12
bpy.ops.render.render(write_still=True)
