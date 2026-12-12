using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    // One mesh per finish per vignette. No colliders, gameplay layers or tick.
    public sealed class CampaignRoomDressing : MonoBehaviour
    {
        enum Finish { Walnut, Soot, Brass, Linen, Oxblood, Ember }
        readonly Material[] finishes = new Material[6];
        readonly List<Mesh> owned = new List<Mesh>();
        readonly Dictionary<Finish, List<CombineInstance>> groups = new Dictionary<Finish, List<CombineInstance>>();
        Mesh cube, globe;
        Transform mount;

        internal void Dress(RoomLayoutVariant[] rooms, HouseShell shell)
        {
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            globe = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            Color32[] colors = { new Color32(100,64,44,255), new Color32(46,44,50,255), new Color32(159,123,72,255), new Color32(198,178,143,255), new Color32(111,52,51,255), new Color32(255,191,118,255) };
            var shader = Shader.Find("Standard");
            for (int i = 0; i < finishes.Length; i++)
            {
                var m = finishes[i] = new Material(shader) { name = "Collector / " + (Finish)i, color = colors[i] };
                m.SetFloat("_Glossiness", i == (int)Finish.Brass ? .38f : .14f);
                if (i == (int)Finish.Brass) m.SetFloat("_Metallic", .48f);
                if (i == (int)Finish.Ember) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(.85f,.37f,.12f)); }
            }
            Begin(rooms[0], "Parlour / stopped mantel clock", -5.45f,-5.76f,180);
            Hearth(); End();
            var wing = shell != null ? shell.Current : null;
            float studyBack = wing != null && wing.officeWing ? (shell.VariantIndex == 1 ? 7.5f : 6.5f) : 6;
            Begin(rooms[1], "Study / correspondence rack", -4,studyBack-.24f,0);
            Archive(); End();
            float galleryBack = wing != null && wing.collectionWing ? 6.5f : 6;
            Begin(rooms[2], "Gallery / lunar survey triptych", 4.35f,galleryBack-.24f,0);
            Gallery(); End();
            Begin(rooms[0], "West entry / porter's lantern", -8.24f,-2.98f,90);
            Lantern(); End();
        }

        void Begin(RoomLayoutVariant room, string label, float x, float z, float yaw)
        {
            mount = new GameObject(label).transform;
            mount.SetParent(room.transform,false);
            mount.localPosition = new Vector3(x,0,z);
            mount.localRotation = Quaternion.Euler(0,yaw,0);
        }
        void Part(Finish finish, float x,float y,float z,float w,float h,float d,float tilt=0,bool round=false)
        {
            if (!groups.TryGetValue(finish,out var group)) groups.Add(finish,group = new List<CombineInstance>());
            group.Add(new CombineInstance { mesh = round ? globe : cube, transform = Matrix4x4.TRS(new Vector3(x,y,z),Quaternion.Euler(0,0,tilt),new Vector3(w,h,d)) });
        }
        void End()
        {
            foreach (var pair in groups)
            {
                var child = new GameObject(pair.Key.ToString(),typeof(MeshFilter),typeof(MeshRenderer));
                child.transform.SetParent(mount,false);
                var mesh = new Mesh { name = mount.name + " / " + pair.Key };
                owned.Add(mesh);
                mesh.CombineMeshes(pair.Value.ToArray());
                child.GetComponent<MeshFilter>().sharedMesh = mesh;
                child.GetComponent<MeshRenderer>().sharedMaterial = finishes[(int)pair.Key];
            }
            groups.Clear();
        }
        void Pool(float x,float y,float z,float range,float intensity)
        {
            var lamp = new GameObject("Amber practical",typeof(Light)).GetComponent<Light>();
            lamp.transform.SetParent(mount,false); lamp.transform.localPosition = new Vector3(x,y,z);
            lamp.type = LightType.Point; lamp.range = range; lamp.intensity = intensity;
            lamp.color = new Color(1,.71f,.44f); lamp.shadows = LightShadows.None;
        }
        void Hearth()
        {
            Part(Finish.Soot,0,.56f,0,2.04f,1.08f,.12f);
            foreach (float x in new[]{-.9f,.9f}) {
                Part(Finish.Walnut,x,.54f,-.07f,.25f,1.05f,.24f);
                Part(Finish.Brass,x,.56f,-.2f,.04f,.76f,.025f);
            }
            Part(Finish.Walnut,0,1.1f,-.08f,2.26f,.15f,.34f);
            Part(Finish.Brass,0,1.02f,-.22f,2.07f,.035f,.035f);
            for (int i=-3;i<=3;i++) Part(Finish.Walnut,i*.15f,.26f,-.12f,.035f,.39f,.04f,i*7);
            Part(Finish.Walnut,0,1.42f,-.06f,.8f,.5f,.2f);
            Part(Finish.Walnut,0,1.6f,-.06f,.66f,.58f,.115f,0,true);
            Part(Finish.Brass,0,1.58f,-.204f,.51f,.51f,.022f,0,true);
            Part(Finish.Linen,0,1.58f,-.229f,.44f,.44f,.014f,0,true);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * .5f;
                Part(Finish.Soot,Mathf.Sin(a)*.18f,1.58f+Mathf.Cos(a)*.18f,-.25f,.014f,.043f,.009f,i*90);
            }
            Part(Finish.Soot,.044f,1.63f,-.254f,.019f,.15f,.011f,-42);
            Part(Finish.Soot,-.073f,1.54f,-.254f,.018f,.17f,.011f,-61);
            foreach(float x in new[]{-.79f,.79f}) {
                Part(Finish.Brass,x,1.21f,-.08f,.15f,.07f,.14f);
                Part(Finish.Linen,x,1.33f,-.08f,.06f,.19f,.06f);
                Part(Finish.Ember,x,1.46f,-.08f,.035f,.08f,.035f,0,true);
            }
            Pool(0,1.58f,-.53f,3.5f,.9f);
        }
        void Archive()
        {
            Part(Finish.Walnut,0,1.47f,0,2.55f,1.29f,.11f);
            Part(Finish.Soot,0,1.48f,-.065f,2.42f,1.15f,.04f);
            foreach(float y in new[]{.92f,1.48f,2.06f}) Part(Finish.Walnut,0,y,-.1f,2.58f,.065f,.24f);
            for(int i=0;i<7;i++) {
                float h=.29f+(i*3%5)*.045f, x=-1.07f+i*.135f;
                Part(i%3==0?Finish.Oxblood:Finish.Walnut,x, .955f+h/2,-.12f,.12f,h,.14f);
                Part(Finish.Brass,x,1.06f,-.198f,.08f,.024f,.015f);
            }
            for(int i=0;i<3;i++) {
                float x=-.84f+i*.5f, y=1.76f+(i%2)*.05f;
                Part(Finish.Linen,x,y,-.104f,.29f,.36f,.018f,(i-1)*8);
                for(int j=0;j<3;j++) Part(Finish.Walnut,x,y+.05f-j*.043f,-.117f,.18f-j*.02f,.01f,.009f);
                Part(Finish.Brass,x,y+.14f,-.12f,.03f,.03f,.025f,0,true);
            }
            Part(Finish.Brass,.77f,1.62f,-.13f,.036f,.23f,.04f);
            Part(Finish.Oxblood,.77f,1.78f,-.16f,.52f,.23f,.3f,0,true);
            Part(Finish.Ember,.77f,1.71f,-.17f,.44f,.045f,.24f,0,true);
            Part(Finish.Brass,.75f,1.23f,-.105f,.71f,.16f,.025f);
            for(int i=0;i<4;i++) Part(Finish.Soot,.57f+i*.1f,1.23f,-.124f,.018f,.08f,.01f);
            Pool(.77f,1.65f,-.4f,3.4f,1.05f);
        }
        void Gallery()
        {
            for(int i=-1;i<=1;i++) {
                float x=i*.88f, y=i==0?1.84f:1.7f, h=i==0?1.04f:.76f;
                Part(Finish.Walnut,x,y,0,.75f,h,.12f);
                Part(Finish.Brass,x,y,-.065f,.69f,h-.065f,.035f);
                Part(Finish.Linen,x,y,-.09f,.61f,h-.15f,.025f);
                Part(Finish.Soot,x,y,-.111f,.52f,h-.24f,.023f);
                Part(Finish.Brass,x,y+.05f,-.13f,.32f,.32f,.025f,0,true);
                if(i!=0) Part(Finish.Soot,x+i*.082f,y+.07f,-.145f,.26f,.29f,.016f,0,true);
                Part(Finish.Brass,x,y-h/2-.085f,0,.27f,.069f,.04f);
            }
            Part(Finish.Brass,0,2.48f,-.09f,.05f,.23f,.19f);
            Part(Finish.Brass,0,2.48f,-.22f,.72f,.1f,.14f);
            Part(Finish.Ember,0,2.426f,-.22f,.62f,.02f,.09f);
            Pool(0,2.28f,-.53f,3.8f,1.15f);
        }
        void Lantern()
        {
            Part(Finish.Walnut,0,1.59f,0,.23f,1.1f,.13f);
            Part(Finish.Brass,0,2.05f,-.21f,.07f,.07f,.45f);
            Part(Finish.Brass,0,1.94f,-.4f,.035f,.18f,.035f);
            Part(Finish.Soot,0,1.83f,-.4f,.34f,.18f,.32f,0,true);
            Part(Finish.Ember,0,1.62f,-.4f,.19f,.29f,.18f);
            foreach(float x in new[]{-.11f,.11f}) foreach(float z in new[]{-.5f,-.3f}) Part(Finish.Soot,x,1.62f,z,.024f,.31f,.024f);
            Part(Finish.Brass,0,1.44f,-.4f,.27f,.055f,.25f);
            Pool(0,1.61f,-.61f,4,.95f);
        }
        void OnDestroy()
        {
            foreach (Mesh m in owned) Destroy(m);
            foreach (Material m in finishes) if (m != null) Destroy(m);
        }
    }
}
