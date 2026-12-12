"""Run in background Blender with --factory-startup -t 2 --python house_warden.py."""
from pathlib import Path
from math import cos, sin, tau
from uuid import uuid4
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
src = root / 'Assets/SneakHouse/Models/Actors/01_bogo_guard.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/warden.fbx'
preview = root / 'Builds/Review/warden-art.png'
out.parent.mkdir(parents=True, exist_ok=True)
preview.parent.mkdir(parents=True, exist_ok=True)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    arm.data.pose_position = 'REST'
    return arm, next(o for o in bpy.context.scene.objects if o.type == 'MESH')


arm, base = load(src)
binds = {b.name: (b.parent.name if b.parent else None, arm.matrix_world @ b.matrix_local)
         for b in arm.data.bones}
transform = base.matrix_world.copy()
bpy.data.objects.remove(base, do_unlink=True)
verts, faces, slots, groups = [], [], [], {}
palette = dict(Hide=(.024,.032,.046), Bone=(.55,.43,.285), Blood=(.20,.019,.013),
               Brass=(.34,.16,.039), Cloth=(.30,.26,.20), Eye=(1,.008,.002))


def section(points, bone):
    start = len(verts)
    verts.extend(points)
    ids = list(range(start, len(verts)))
    groups.setdefault(bone, []).extend(ids)
    return ids


def face(ids, mat):
    faces.append(ids)
    slots.append(list(palette).index(mat))


def sweep(bone, mat, rows, n=9, vertical=False):
    # Sections: center xyz, radius, optional depth radius. Transport cross axes along horns.
    path = [Vector(r[:3]) for r in rows]
    u = Vector((1,0,0)) if vertical else Vector((0,1,0))
    for j, row in enumerate(rows):
        t = Vector((0,0,1)) if vertical else (path[min(j+1,len(rows)-1)]-path[max(j-1,0)]).normalized()
        if abs(t.dot(u)) > .999:
            u = t.orthogonal()
        v = t.cross(u).normalized()
        u = v.cross(t)
        ring = section([path[j]+u*(row[3]*cos(tau*i/n))+v*(row[-1]*sin(tau*i/n)) for i in range(n)], bone)
        if j:
            for i in range(n):
                face([prev[i-1],prev[i],ring[i],ring[i-1]],mat)
        else:
            face(ring[::-1],mat)
        prev = ring
    face(prev,mat)


def loft(bone, mat, rows, n=12):
    sweep(bone,mat,rows,n,True)


def oval(bone, mat, x,y,z,w,d,h,n=10):
    loft(bone,mat,[(x,y,z+h*sin(a),w*cos(a),d*cos(a)) for a in (-1.42,-.84,0,.84,1.42)],n)


def hoop(bone,mat,x,y,z,r,wire):
    sweep(bone,mat,[(x+r*cos(tau*i/16),y,z+r*sin(tau*i/16),wire) for i in range(17)],6)


loft('pelvis','Hide',[(0,0,.55,.20,.13),(0,0,.69,.25,.16),(0,0,.84,.18,.12)])
loft('spine','Blood',[(0,0,.75,.145,.11),(0,0,.92,.122,.097),(0,0,1.13,.20,.14)])
loft('chest','Hide',[(0,0,.97,.16,.115),(0,.015,1.17,.284,.17),(0,.024,1.29,.33,.18),(0,.025,1.38,.19,.14)],16)
loft('neck','Blood',[(0,0,1.29,.124,.135),(0,-.05,1.45,.108,.11),(0,-.08,1.56,.10,.084)])
loft('pelvis','Hide',[(0,0,.744,.232,.16),(0,0,.759,.238,.163),(0,0,.821,.215,.15),(0,0,.83,.202,.143)],20)
hoop('pelvis','Brass',0,-.164,.783,.04,.009)
sweep('chest','Bone',[(0,-.166,1.29,.031),(0,-.183,1.19,.021),(0,-.158,1.07,.015),(0,-.145,1.015,.002)])
# Overlapping, torn greatcoat gores with individual folds and ragged pointed hems.
for k in range(16):
    a = .65+k*(tau-1.3)/16
    hem = .26+.12*sin(4.3*k)+.09*abs(cos(a/2))
    for j,(z,w,d,angle) in enumerate([(hem,.36,.242,a),(.59,.315,.196,a),(.82,.236,.166,a),
                                       (1.02,.256,.189,a+.105*sin(a)),(1.26,.368,.225,a),(1.365,.246,.181,a)]):
        points=[]
        for i in range(5):
            b = angle+.087*i
            f = 1+.055*sin(i*1.8+k)+(.12 if not j and i==2 else 0)
            points.append((w*sin(b)*f,-d*cos(b)*f,z+(.04*abs(i-2)+.034*sin(9*k+i*4) if not j else 0)))
        ring=section(points,['pelvis','pelvis','pelvis','spine','chest','chest'][j])
        if j:
            for i in range(4):
                face([prev[i],prev[i+1],ring[i+1],ring[i]],'Hide')
        prev=ring

# Broad cranial vault, tapering broken nasal bridge and hinged lower mandible.
loft('head','Bone',[(0,-.195,1.394,.068,.062),(0,-.181,1.48,.13,.114),
                    (0,-.152,1.565,.16,.129),(0,-.126,1.64,.172,.121),
                    (0,-.123,1.701,.119,.089),(0,-.119,1.725,.048,.049)],16)
loft('head','Bone',[(0,-.344,1.349,.067,.044),(0,-.329,1.396,.088,.084),
                    (0,-.295,1.47,.071,.092),(0,-.258,1.562,.05,.062),(0,-.219,1.648,.069,.044)])
loft('face_mouth_open','Bone',[(0,-.323,1.259,.041,.032),(0,-.325,1.278,.078,.046),(0,-.315,1.302,.082,.052)])
sweep('head','Hide',[(0,-.215,1.412,.066),(0,-.284,1.329,.059),(0,-.329,1.31,.023)])
for s,side in [(1,'.L'),(-1,'.R')]:
    def tube(bone,mat,*rows,n=9):
        sweep(bone,mat,[(s*x,*rest) for x,*rest in rows],n)

    tube('head','Bone',(.135,-.113,1.627,.079),(.196,-.094,1.662,.074),(.277,-.062,1.675,.062),
         (.348,-.043,1.699,.053),(.418,-.028,1.748,.043),(.461,-.029,1.817,.034),
         (.476,-.046,1.898,.024),(.467,-.077,1.964,.013),(.439,-.118,2.023-.028*s,.001),n=14)
    for i in range(5):
        x=.183+.024*i
        z=1.656+.006*i
        r=.079-.004*i
        tube('head','Brass' if i==1 else 'Cloth',(x,-.095+i*.009,z,r),(x+.012,-.091+i*.009,z+.003,r-.001),n=12)
    oval('head','Hide',s*.099,-.257,1.548,.071,.052,.058,14)
    oval('face_pupil'+side,'Eye',s*.095,-.31,1.54,.013,.008,.018)
    tube('head','Bone',(.021,-.3,1.563,.018),(.083,-.291,1.598,.03),(.155,-.243,1.613,.028),(.178,-.188,1.585,.006))
    tube('head','Bone',(.157,-.214,1.565,.025),(.161,-.237,1.506,.021),(.115,-.279,1.473,.018),(.062,-.336,1.451,.012))
    tube('head','Hide',(.024,-.39,1.368,.01),(.032,-.407,1.401,.019),(.022,-.382,1.445,.003))
    tube('face_mouth_open','Bone',(.135,-.183,1.466,.026),(.127,-.206,1.383,.025),(.098,-.258,1.306,.021),(.064,-.34,1.279,.019))
    tube('head','Blood',(.117,-.234,1.448,.014),(.088,-.285,1.344,.009),(.076,-.322,1.293,.004))
    for i in range(4):
        x=.011+i*.019
        y=-.376+.004*i
        tube('head','Bone',(x,y,1.365,.012),(x,y-.007,1.34,.01),(x-.005,y,1.322-.012*(i%2),.002),n=6)
        tube('face_mouth_open','Bone',(x,y+.017,1.291,.01),(x,y+.009,1.312+.008*(i%3),.002),n=6)
    # Clavicles, exposed floating ribs and frayed lapels.
    for i in range(7):
        z=1.276-.053*i
        w=.267-.012*i
        d=.192-.008*i
        tube('chest' if i<4 else 'spine','Bone',(w,.015,z,.015),(w*.91,-.103,z+.005,.018),
             (w*.66,-d*.85,z-.007,.015),(w*.38,-d,z-.032,.013),(.014+i*.005,-d,z-.017,.004),n=7)
    tube('chest','Cloth',(.087,-.087,1.344,.035),(.266,-.123,1.401,.024),(.227,-.18,1.298,.03),(.176,-.176,1.193,.016),(.133,-.165,1.067,.003))
    tube('spine','Hide',(.15,-.132,1.116,.036),(.133,-.152,.97,.029),(.116,-.135,.794,.021),(.179,-.176,.58,.002))
    upper,fore,hand,thigh,shin,foot=[b+side for b in ('upper_arm','forearm','hand','thigh','shin','foot')]
    tube(upper,'Hide',(.209,.012,1.297,.104),(.319,.008,1.267,.151),(.394,0,1.189,.142),(.446,0,1.074,.101),(.548,-.021,.881,.079),(.568,-.028,.84,.068),n=14)
    tube(upper,'Cloth',(.452,-.008,1.072,.106),(.478,-.008,1.031,.099),(.488,-.009,1.021,.095))
    for i in range(5):
        y=-.113+i*.054
        tube(upper,'Hide',(.345,y,1.25,.05),(.456,y*.91,1.122,.035),(.514,y,.975+.045*sin(i*5),.002),n=6)
    tube(fore,'Blood',(.548,-.021,.907,.067),(.57,-.044,.828,.078),(.606,-.067,.687,.051),(.626,-.096,.508,.036))
    for i in [-1,1]:
        tube(fore,'Bone',(.55+i*.036,-.062,.88,.025),(.575+i*.038,-.095,.799,.021),(.624+i*.018,-.119,.532,.013))
    tube(fore,'Hide',(.61,-.079,.641,.062),(.626,-.096,.551,.053))
    for z in [.57,.625]:
        tube(fore,'Brass',(.62,-.09,z,.06),(.62,-.09,z+.011,.06))
    tube(hand,'Bone',(.626,-.096,.54,.035),(.635,-.115,.474,.044),(.64,-.127,.432,.034,.061))
    for i in range(5):
        dx=(i-2)*.031
        x=.637+dx
        z=.172+.019*(i-2)**2+.008*s
        tube(hand,'Bone',(x-dx*.55,-.122,.478,.016),(x,-.135,.432,.018),(x+dx*.4,-.162,.38,.014),(x+dx*.62,-.173,z+.072,.012),(x+dx*.62,-.188,z+.054,.01),n=7)
        tube(hand,'Hide',(x+dx*.62,-.182,z+.073,.014),(x+dx*.65,-.202,z+.024,.01),(x+dx*.42,-.248,z,.001),n=7)
    tube(thigh,'Hide',(.153,0,.711,.112),(.164,0,.61,.114),(.164,-.02,.404,.072),(.164,-.016,.361,.065))
    oval(shin,'Bone',s*.164,-.055,.376,.06,.049,.073)
    tube(shin,'Hide',(.164,0,.398,.063),(.164,.022,.301,.084),(.164,.028,.18,.05),(.164,0,.086,.06))
    tube(shin,'Bone',(.164,-.049,.365,.029),(.164,-.054,.257,.023),(.164,-.044,.117,.012))
    for i in [-1,1]:
        loft(foot,'Hide',[(s*.164+i*.047,-.074,.002,.046,.132),(s*.164+i*.046,-.085,.033,.051,.134),
                          (s*.164+i*.038,-.063,.092,.041,.109),(s*.164+i*.016,0,.145,.036,.052)])

hoop('pelvis','Brass',.168,-.173,.723,.064,.011)
for i in range(3):
    x=.123+.044*i
    z=.664+.015*(i-1)**2
    end=z-.147+.029*sin(i*4)
    hoop('pelvis','Brass',x,-.191,z,.025,.006)
    sweep('pelvis','Hide',[(x,-.191,z-.019,.011),(x,-.206,end,.01)])
    for offset in (.008,.029):
        sweep('pelvis','Brass',[(x,-.206,end+offset,.008),(x+.027,-.206,end+offset,.008)],6)

mesh=bpy.data.meshes.new('Warden')
mesh.from_pydata(verts,[],faces)
mesh.transform(transform.inverted())
obj=bpy.data.objects.new('Warden',mesh)
bpy.context.collection.objects.link(obj)
obj.parent=arm
obj.matrix_world=transform
obj.modifiers.new('Skin','ARMATURE').object=arm
for name,ids in groups.items():
    obj.vertex_groups.new(name=name).add(ids,1,'REPLACE')
for name,color in palette.items():
    mat=bpy.data.materials.new('HH_'+name)
    mat.diffuse_color=(*color,1)
    mat.use_nodes=True
    node=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    node.inputs['Base Color'].default_value=(*color,1)
    if name=='Eye':
        node.inputs['Emission Color'].default_value=(*color,1)
        node.inputs['Emission Strength'].default_value=6
    mesh.materials.append(mat)
for p,m in zip(mesh.polygons,slots):
    p.material_index=m
    p.use_smooth=len(p.vertices)==4
mesh.update()
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active=obj
# Match the original rig's metre FBX units. Unity reuses its bone transforms, not this file's armature.
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,bake_anim=False,add_leaf_bones=False,
                         use_mesh_modifiers=False,apply_scale_options='FBX_SCALE_UNITS')
meta=out.with_suffix('.fbx.meta')
if not meta.exists():
    text=src.with_suffix('.fbx.meta').read_text().replace('importAnimation: 1','importAnimation: 0')
    meta.write_text(text.replace(text.splitlines()[1],'guid: '+uuid4().hex))

arm,obj=load(out)
assert len(arm.data.bones)==len(binds)
for b in arm.data.bones:
    parent,matrix=binds[b.name]
    assert parent==(b.parent.name if b.parent else None)
    assert max(abs(v) for row in (arm.matrix_world @ b.matrix_local - matrix) for v in row)<.0001,b.name
assert max(abs(v) for row in (obj.matrix_world-transform) for v in row)<.0001
assert obj.find_armature()==arm and all(v.groups for v in obj.data.vertices)
assert {m.name for m in obj.data.materials}=={'HH_'+name for name in palette}
tris=len(obj.data.loop_triangles)
print('Warden round trip:',tris,'triangles',len(binds),'bones',len(obj.data.vertices),'weighted vertices')
assert 0<tris<18000
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.cycles.samples=4
scene.cycles.use_denoising=True
scene.render.resolution_x=640
scene.render.resolution_y=880
scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new('Studio')
scene.world.color=(.075,.093,.122)
for loc,power,size,color in [((-2,-3,4),270,2,(1,.81,.65)),((2,1,3),390,1.5,(.47,.7,1)),((2,-3,1),90,2,(.77,.86,1))]:
    bpy.ops.object.light_add(type='AREA',location=loc)
    light=bpy.context.object
    light.rotation_euler=(Vector((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
    light.data.energy=power
    light.data.size=size
    light.data.color=color
for m in obj.data.materials:
    if m.name=='HH_Eye':
        node=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
        node.inputs['Emission Color'].default_value=(1,.008,.002,1)
        node.inputs['Emission Strength'].default_value=6
bpy.ops.object.camera_add(location=(1.65,-4.7,1.48))
scene.camera=cam=bpy.context.object
cam.rotation_euler=(Vector((0,-.05,1))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO'
cam.data.ortho_scale=2.24
scene.render.filepath=str(preview)
bpy.ops.render.render(write_still=True)
