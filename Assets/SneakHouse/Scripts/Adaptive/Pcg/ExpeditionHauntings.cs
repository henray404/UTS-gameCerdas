using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse.Pcg
{
    // Selected-layout art only. These leaves and shelf props never change collision or navigation.
    [DisallowMultipleComponent]
    internal sealed class ExpeditionHauntings : MonoBehaviour
    {
        internal const float DoorSeconds = 2.35f;
        private const float RestAngle = 77f;
        private const float ScareAngle = 15f;
        private static Mesh leafMesh;
        private static Material leafMaterial;

        private struct Shiftable
        {
            internal Transform Prop;
            internal Vector3 Offset;
            internal Bounds BothPoses;
            internal bool Shifted;
        }

        private readonly List<Transform> doors = new List<Transform>();
        private readonly List<Shiftable> props = new List<Shiftable>();
        private readonly Plane[] frustum = new Plane[6];
        private ModularGridView grid;
        private Vector3? shortcut;
        private Transform movingDoor;
        private Quaternion doorRest;
        private float swingAt;
        private int architecture;

        internal static void Dress(ModularGridView view)
        {
            var house = view.gameObject.AddComponent<ExpeditionHauntings>();
            house.grid = view;
            house.architecture = LayerMask.GetMask("Architecture");
            RelicPassage seal = view.GetComponentInChildren<RelicPassage>();
            if (seal != null) house.shortcut = view.transform.InverseTransformPoint(seal.transform.position);

            Transform group = new GameObject("Haunted gallery doors").transform;
            group.SetParent(view.transform, false);
            for (int room = 0; room < view.Cells.Count; room++)
            for (int direction = 0; direction < 2; direction++)
            {
                var door = view.Door(room, direction);
                if (door.Width <= 0f || door.Continuous || house.IsShortcut(door.Center)) continue;
                house.doors.Add(BuildDoor(group, door, direction));
            }

            foreach (Transform nook in view.transform.Find("Estate collections"))
            {
                Transform shelf = nook.Find("Estate wall collection");
                if (shelf == null) continue;
                Transform bust = shelf.Find("Ancestor bust");
                if (bust != null) house.AddProp(bust, .55f);
                Transform shrine = shelf.Find("Mourning shrine");
                if (shrine != null) house.AddProp(shrine, .27f);
            }
        }

        private bool IsShortcut(Vector3 center) => shortcut.HasValue && (center - shortcut.Value).sqrMagnitude < .0001f;

        private static Transform BuildDoor(Transform group, ModularGridView.Passage doorway, int direction)
        {
            if (leafMesh == null)
            {
                Color walnut = new Color(.29f, .183f, .116f);
                Color petrol = new Color(.16f, .29f, .27f);
                Color brass = new Color(.67f, .48f, .25f);
                var mesh = new EstateMesh();
                // The single narrow leaf leaves over a metre clear even at the peak of the swing.
                mesh.Box(new Vector3(.34f, 1.13f, 0f), new Vector3(.68f, 2.16f, .09f), walnut);
                foreach (int face in new[] { -1, 1 })
                {
                    mesh.Box(new Vector3(.34f, .61f, face * .047f), new Vector3(.47f, .72f, .024f), petrol);
                    mesh.Box(new Vector3(.34f, 1.63f, face * .047f), new Vector3(.47f, .91f, .024f), petrol);
                    mesh.Box(new Vector3(.61f, 1.06f, face * .061f), new Vector3(.08f, .13f, .03f), brass, .68f);
                    mesh.Round(1.06f, .034f, .06f, brass, .75f, .61f, face * .098f);
                }
                leafMesh = mesh.Bake("Walnut gallery door");
            }
            if (leafMaterial == null)
            {
                leafMaterial = new Material(Shader.Find("SneakHouse/EstateProp")) { name = "Painted gallery doors" };
                leafMaterial.EnableKeyword("ESTATE_PAINTED");
                leafMaterial.SetFloat("_PaintedGlow", .08f);
            }

            Quaternion jamb = Quaternion.Euler(0f, direction * 90f, 0f);
            Transform hinge = new GameObject("Haunted door hinge").transform;
            hinge.SetParent(group, false);
            hinge.localPosition = doorway.Center + jamb * new Vector3(.12f - doorway.Width * .5f, 0f, .025f);
            hinge.localRotation = jamb * Quaternion.Euler(0f, RestAngle, 0f);
            EstateMesh.Attach(hinge, leafMesh, leafMaterial, Vector3.zero);
            return hinge;
        }

        private ParticleSystem haze;
        private ParticleSystem.Particle[] wisps;
        private Material mist;
        private Texture2D falloff;

        internal void GalleryFog(Camera camera, float strength)
        {
            if (strength <= 0 || camera == null || doors.Count == 0)
            {
                if (haze != null) haze.Clear();
                return;
            }
            if (haze == null)
            {
                haze = new GameObject("Gallery mist").AddComponent<ParticleSystem>();
                haze.transform.SetParent(transform, false);
                haze.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = haze.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = haze.emission;
                emission.enabled = false;
                falloff = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float a = Mathf.Clamp01(1 - new Vector2(x - 15.5f, y - 15.5f).sqrMagnitude / 225f);
                    falloff.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
                falloff.Apply(false, true);
                mist = new Material(Shader.Find("Sprites/Default")) { mainTexture = falloff };
                haze.GetComponent<ParticleSystemRenderer>().sharedMaterial = mist;
                wisps = new ParticleSystem.Particle[8];
                haze.Play();
            }
            int count = 0;
            foreach (Transform door in doors)
            {
                Vector3 offset = door.position - camera.transform.position;
                float distance = offset.magnitude;
                float alpha = strength * Mathf.InverseLerp(4, 7, distance) * Mathf.InverseLerp(15, 10, distance);
                if (alpha <= 0 || Vector3.Dot(offset, camera.transform.forward) <= 0) continue;
                for (int i = 0; i < 4; i++)
                {
                    float phase = i * 1.7f + Time.time * .24f;
                    wisps[count++] = new ParticleSystem.Particle
                    {
                        position = door.position + new Vector3(.52f * Mathf.Sin(phase), .5f + .36f * i, .55f * Mathf.Cos(phase)),
                        startSize = 2.1f, startColor = new Color(.25f, .31f, .4f, .046f * alpha),
                        startLifetime = 1, remainingLifetime = 1
                    };
                }
                if (count == wisps.Length) break;
            }
            haze.SetParticles(wisps, count);
        }

        private void OnDestroy()
        {
            if (mist != null) Destroy(mist);
            if (falloff != null) Destroy(falloff);
        }

        private void AddProp(Transform prop, float travel)
        {
            Vector3 offset = Vector3.forward * travel;
            Vector3 worldOffset = prop.parent.TransformVector(offset);
            Renderer[] renderers = prop.GetComponentsInChildren<Renderer>();
            Bounds envelope = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) envelope.Encapsulate(renderers[i].bounds);
            envelope.Encapsulate(new Bounds(envelope.center + worldOffset, envelope.size));
            envelope.Expand(.12f);
            props.Add(new Shiftable { Prop = prop, Offset = offset, BothPoses = envelope });
        }

        internal bool TrySwingDoor(Camera camera, int seed, float now, out Vector3 soundPosition)
        {
            soundPosition = default;
            if (doors.Count == 0) return false;
            ResetDoor();
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            Vector3 eye = camera.transform.position;
            int start = (int)((uint)seed % (uint)doors.Count);
            for (int i = 0; i < doors.Count; i++)
            {
                Transform hinge = doors[(start + i) % doors.Count];
                Vector3 point = hinge.TransformPoint(new Vector3(.40f, 1.12f, 0f));
                float distance = (point - eye).sqrMagnitude;
                if (distance < 1.5f * 1.5f || distance > 9f * 9f ||
                    !GeometryUtility.TestPlanesAABB(frustum, new Bounds(point, new Vector3(.72f, 2.2f, .72f))) ||
                    Physics.Linecast(eye, point, architecture, QueryTriggerInteraction.Ignore)) continue;
                movingDoor = hinge;
                doorRest = hinge.localRotation;
                swingAt = now;
                soundPosition = point;
                return true;
            }
            return false;
        }

        internal void AdvanceDoor(float now)
        {
            if (movingDoor == null) return;
            float elapsed = now - swingAt;
            if (elapsed >= DoorSeconds) { ResetDoor(); return; }
            float swing = Mathf.SmoothStep(0f, 1f, elapsed / .58f) *
                          Mathf.SmoothStep(1f, 0f, (elapsed - 1.16f) / (DoorSeconds - 1.16f));
            movingDoor.localRotation = doorRest * Quaternion.Euler(0f, (ScareAngle - RestAngle) * swing, 0f);
        }

        internal void ResetDoor()
        {
            if (movingDoor != null) movingDoor.localRotation = doorRest;
            movingDoor = null;
        }

        internal Vector3 ShiftPosition { get; private set; }

        internal bool TryShiftProp(Camera camera, int seed)
        {
            if (props.Count == 0) return false;
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            Vector3 eye = camera.transform.position;
            int start = (int)((uint)seed % (uint)props.Count);
            for (int i = 0; i < props.Count; i++)
            {
                int index = (start + i) % props.Count;
                Shiftable prop = props[index];
                float distance = (prop.BothPoses.center - eye).sqrMagnitude;
                if (distance < 1.3f * 1.3f || distance > 12f * 12f ||
                    GeometryUtility.TestPlanesAABB(frustum, prop.BothPoses)) continue;
                prop.Prop.localPosition += prop.Shifted ? -prop.Offset : prop.Offset;
                prop.Shifted = !prop.Shifted;
                props[index] = prop;
                ShiftPosition = prop.Prop.position;
                return true;
            }
            return false;
        }

        internal bool TryFootstepPath(Vector3 player, int seed, out Vector3 start, out Vector3 stride)
        {
            start = stride = default;
            Vector3 localPlayer = grid.transform.InverseTransformPoint(player);
            if (Mathf.Abs(localPlayer.y) > 1.2f) return false;
            Vector2 planPlayer = new Vector2(localPlayer.x, localPlayer.z);
            int firstDirection = seed & 3;
            for (int room = 0; room < grid.Cells.Count; room++)
            {
                if (!grid.RoomRect(room).Contains(planPlayer)) continue;
                for (int i = 0; i < 4; i++)
                {
                    int direction = (firstDirection + i) & 3;
                    var passage = grid.Door(room, direction);
                    if (passage.Width <= 0f || IsShortcut(passage.Center) ||
                        (grid.Cells[room].Openings & (1 << direction)) == 0) continue;
                    Vector3 outward = Quaternion.Euler(0f, direction * 90f, 0f) * Vector3.forward;
                    Vector3 nearest = passage.Center + outward * 1.15f;
                    Vector3 farthest = passage.Center + outward * 2.75f;
                    if ((nearest - localPlayer).sqrMagnitude < 2.3f * 2.3f ||
                        (farthest - localPlayer).sqrMagnitude > 11f * 11f) continue;
                    start = grid.transform.TransformPoint(farthest);
                    stride = grid.transform.TransformVector(-outward * .8f);
                    return true;
                }
                break;
            }
            return false;
        }
    }
}
