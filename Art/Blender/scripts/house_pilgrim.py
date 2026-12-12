"""Run in background Blender with --factory-startup -t 2 --python house_pilgrim.py."""
from pathlib import Path
from math import cos, sin, tau
from uuid import uuid4
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[3]
src = root / 'Assets/SneakHouse/Models/Actors/08_stan_guard.fbx'
out = root / 'Assets/SneakHouse/Resources/Horror/pilgrim.fbx'
preview = root / 'Builds/Review/pilgrim-art.png'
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


# Hood, shadowed face and turned-back rim.
h='head'
loft(h,'Hide',[(0,0,1,.235,.19),(0,.018,1.17,.325,.273),(0,.025,1.38,.338,.295),(-.01,.045,1.52,.296,.25),(-.03,.064,1.61,.20,.181),(-.061,.085,1.659,.096,.098),(-.103,.127,1.673,.019,.024)],24)
oval(h,'Hide',0,-.162,1.301,.293,.155,.287,24)
sweep(h,'Hide',[(.293*cos(a),-.197-.048*sin(a),1.306+.278*sin(a),.041+.009*sin(a*3)) for a in [tau*i/36 for i in range(37)]],10)

# Two carved porcelain wings, recessed inner lip and chipped lower edges.
def surface(x,z):
    return -.349+1.26*x*x+1.13*(z-1.32)**2

for s,side in [(1,'.L'),(-1,'.R')]:
    outline=[(.266,1.309),(.259,1.361),(.237,1.407),(.193,1.444),(.13,1.475),(.071,1.487),(0,1.481),(0,1.409),(0,1.32),(0,1.218),(.027,1.196),(.069,1.245),(.112,1.211),(.14,1.175 if s>0 else 1.223),(.18,1.21),(.214,1.197 if s>0 else 1.247),(.244,1.263)]
    rings=[]
    for t,depth in [(0,.021),(0,.005),(.09,0),(.92,0),(1,.005),(1,.021)]:
        pts=[]
        for j,(x,z) in enumerate(outline):
            a=tau*j/len(outline)
            x=s*(t*x+(1-t)*(.131+.088*cos(a)))
            z=t*z+(1-t)*(1.299+.049*sin(a)+.016*cos(a))
            pts.append((x,surface(x,z)+depth,z))
        rings.append(section(pts,h))
    for prev,r in zip(rings,rings[1:]+rings[:1]):
        for j in range(len(r)):
            face([prev[j-1],r[j-1],r[j],prev[j]][::s],'Bone')
    oval(h,'Hide',s*.134,-.279,1.3,.105,.046,.068,16)
    oval(h,'Brass',s*.134,-.324,1.297,.024,.009,.026)
    oval(h,'Eye',s*.134,-.332,1.297,.011,.006,.015)
    oval(h,'Bone',s*.134-.005,-.338,1.304,.004,.003,.005,6)
    for z in (1.337,1.374):
        x=.235*s
        oval(h,'Brass',x,surface(x,z)-.003,z,.01,.009,.01,8)
for path in [[(-.155,1.465),(-.121,1.416),(-.14,1.402),(-.098,1.342)], [(-.121,1.416),(-.086,1.413),(-.071,1.393)],[(.077,1.334),(.055,1.373),(.061,1.385),(.029,1.424)],[(.16,1.266),(.169,1.238),(.15,1.232),(.14,1.183)], [(-.19,1.269),(-.196,1.238),(-.214,1.249)]]:
    sweep(h,'Hide',[(x,surface(x,z)-.004,z,.0035) for x,z in path],5)
# Folded kerchief obscures mouth.
for j in range(3):
    sweep(h,'Blood',[(.264*cos(a),-.12-.204*sin(a),1.114+.039*j+.043*cos(a)-.039*sin(a),.053) for a in [tau*i/28 for i in range(29)]],9)
loft('neck','Blood',[(0,0,.944,.219,.189),(0,0,1.03,.291,.23),(0,0,1.126,.257,.202)],20)
for i in range(2):
    sweep('chest','Blood',[(-.189,-.174,1.066,.049,.066),(-.241,-.179,.963,.029,.066),(-.229-i*.068,-.19,.87,.023,.054),(-.265-i*.047,-.192,.698+i*.09,.014,.01)])

# Flared coat, belt, crossed leather strap, broken-circle brooch.
c='chest'
loft(c,'Hide',[(0,0,.687,.219,.154),(0,0,.803,.263,.18),(0,0,.931,.324,.2),(0,0,.988,.304,.187),(0,0,1.039,.173,.138)],20)
loft('spine','Hide',[(0,0,.55,.245,.165),(0,0,.664,.224,.169),(0,0,.786,.252,.174)],18)
loft('pelvis','Hide',[(0,0,.392,.321,.212),(0,0,.417,.327,.21),(0,0,.546,.27,.18),(0,0,.64,.235,.167)],20)
loft('pelvis','Blood',[(0,0,.579,.269,.183),(0,0,.647,.246,.177)],20)
sweep(c,'Cloth',[(.241,.128,.941,.019,.041),(.228,0,1.012,.023,.043),(.206,-.143,.96,.023,.044),(.092,-.195,.898,.018,.04),(-.051,-.192,.81,.018,.04),(-.189,-.135,.708,.02,.04),(-.243,-.114,.648,.018,.037)])
hoop(c,'Brass',0,-.23,.934,.054,.01)
sweep(c,'Brass',[(-.037,-.247,.95,.007),(0,-.247,.909,.007),(.037,-.247,.95,.007)],6)
sweep(c,'Brass',[(0,-.247,.987,.008),(0,-.247,.864,.005)],7)
for z in (.766,.705,.616,.508,.45):
    oval('pelvis' if z<.65 else 'spine','Brass',.014,-.207 if z<.53 else -.181,z,.016,.009,.016)
# Bellows bag with curved flap, clasp and saddle stitching.
for z,w,d,y,mat in [(.509,.145,.079,-.15,'Blood'),(.556,.143,.036,-.207,'Cloth')]:
    height=.126 if mat=='Blood' else .073
    loft('pelvis',mat,[(-.241,y,z+height*t,w*k,d*k) for t,k in [(-1,.74),(-.84,.97),(-.62,1),(.76,1),(1,.87)]],12)
sweep('pelvis','Hide',[(-.241,-.245,.613,.012,.029),(-.241,-.248,.46,.012,.029)])
hoop('pelvis','Brass',-.241,-.263,.509,.028,.007)
for j in range(7):
    x=-.241+.033*(j-3)
    oval('pelvis','Brass',x,-.241+.86*(x+.241)**2,.583,.008,.005,.004,6)

for s,side in [(1,'.L'),(-1,'.R')]:
    def limb(part,mat,*rows,n=12):
        sweep(part+side,mat,[(x*s,*rest) for x,*rest in rows],n)
    limb('upper_arm','Hide',(.21,0,.937,.098),(.307,0,.936,.116),(.365,0,.895,.114),(.436,-.012,.79,.084),(.482,-.016,.726,.076))
    limb('forearm','Hide',(.457,-.016,.766,.072),(.493,-.027,.69,.088),(.521,-.063,.55,.056))
    limb('forearm','Blood',(.51,-.05,.623,.075),(.524,-.068,.555,.068))
    limb('forearm','Brass',(.51,-.05,.618,.078),(.512,-.053,.606,.078))
    oval('hand'+side,'Hide',s*.535,-.078,.505,.065,.068,.087)
    for i in range(4):
        y=-.132+.035*i
        limb('hand','Hide',(.55,y,.486,.022),(.54,y,.427+.006*i,.02),(.504,y,.411+.007*i,.014),n=7)
    limb('hand','Hide',(.507,-.119,.528,.03),(.479,-.143,.491,.026),(.472,-.14,.462,.019))
    limb('thigh','Hide',(.155,0,.561,.134),(.155,0,.426,.122),(.155,0,.291,.089))
    limb('shin','Hide',(.155,0,.355,.089),(.155,0,.274,.108),(.155,0,.113,.075))
    limb('shin','Blood',(.155,0,.276,.112),(.155,0,.245,.111))
    loft('foot'+side,'Hide',[(s*.155,y,z,w,d) for y,z,w,d in [(-.052,.002,.108,.166),(-.052,.038,.118,.171),(-.062,.089,.114,.162),(-.044,.123,.096,.126),(0,.168,.079,.081)]],16)
    for i in range(2):
        limb('shin','Brass',(.155,0,.143+i*.041,.088+i*.009),(.155,0,.154+i*.041,.09+i*.009))
    # Darned patches across one knee and opposite sleeve.
    part,x,y,z=('upper_arm',.366,-.107,.872) if s>0 else ('thigh',-.155,-.098,.348)
    oval(part+side,'Cloth',x,y,z,.062,.017,.063,9)
    for i in range(4):
        u=x-.038+.025*i
        sweep(part+side,'Hide',[(u,y-.013,z+.029,.004),(u+.009,y-.015,z+.051,.004)],5)

mesh=bpy.data.meshes.new('Pilgrim')
mesh.from_pydata(verts,[],faces)
mesh.transform(transform.inverted())
obj=bpy.data.objects.new('Pilgrim',mesh)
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
        node.inputs['Emission Strength'].default_value=1
    mesh.materials.append(mat)
for p,m in zip(mesh.polygons,slots):
    p.material_index=m
    p.use_smooth=len(p.vertices)==4
mesh.update()
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active=obj
bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,bake_anim=False,add_leaf_bones=False,use_mesh_modifiers=False)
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
print('Pilgrim round trip:',tris,'triangles',len(binds),'bones',len(obj.data.vertices),'weighted vertices')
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
        node.inputs['Emission Strength'].default_value=1
bpy.ops.object.camera_add(location=(1.65,-4.7,1.48))
scene.camera=cam=bpy.context.object
cam.rotation_euler=(Vector((0,-.05,.84))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO'
cam.data.ortho_scale=1.87
scene.render.filepath=str(preview)
bpy.ops.render.render(write_still=True)
