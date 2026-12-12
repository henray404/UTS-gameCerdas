using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse
{
    // Small, shared render-only meshes. Vertex RGB gives each surface its patina; alpha is the metal amount.
    internal sealed class EstateMesh
    {
        private static readonly Vector2[] ClippedCorners =
        {
            new Vector2(1, -.79f), new Vector2(1, .79f), new Vector2(.79f, 1), new Vector2(-.79f, 1),
            new Vector2(-1, .79f), new Vector2(-1, -.79f), new Vector2(-.79f, -1), new Vector2(.79f, -1)
        };
        private static readonly Vector2[] Circle = Ring(24);
        private static readonly Vector2[] Diamond = Ring(4);
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color32> colours = new List<Color32>();
        private readonly List<int> indices = new List<int>();
        private readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

        internal void Box(Vector3 centre, Vector3 size, Color tone, float metal = 0f, float yaw = 0f)
        {
            Vector3 half = size * .5f;
            float bevel = Mathf.Min(.013f, Mathf.Min(half.y * .42f, Mathf.Min(half.x, half.z) * .25f));
            Loft(centre, half, bevel, ClippedCorners, tone, metal, yaw);
        }

        internal void Round(float y, float radius, float height, Color tone, float metal = 0f, float x = 0f, float z = 0f)
        {
            Vector3 half = new Vector3(radius, height * .5f, radius);
            Loft(new Vector3(x, y, z), half, Mathf.Min(half.y * .6f, radius * .13f), Circle, tone, metal, 0f);
        }

        internal static Mesh Marker(Color tone)
        {
            var mesh = new EstateMesh();
            mesh.Loft(Vector3.zero, new Vector3(.105f, .12f, .105f), .06f, Diamond, tone * .71f, 1f, 0f);
            mesh.Loft(Vector3.zero, new Vector3(.109f, .017f, .109f), .013f, Diamond, tone, 1f, 0f);
            return mesh.Bake("Estate objective seal");
        }

        internal Mesh Bake(string name)
        {
            var result = new Mesh { name = name };
            result.SetVertices(positions);
            result.SetNormals(normals);
            result.SetColors(colours);
            result.SetTriangles(indices, 0);
            result.UploadMeshData(true);
            return result;
        }

        internal static Transform Attach(Transform parent, Mesh mesh, Material material, Vector3 position)
        {
            GameObject part = new GameObject(mesh.name) { layer = parent.gameObject.layer };
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        private void Loft(Vector3 centre, Vector3 half, float bevel, Vector2[] ring, Color tone, float metal, float yaw)
        {
            Quaternion rotation = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 inset = new Vector3(half.x - bevel, half.y, half.z - bevel);
            Vector3 body = new Vector3(half.x, half.y - bevel, half.z);
            Cap(centre, inset, ring, tone, metal, rotation, false);
            Band(centre, inset, body, -inset.y, -body.y, ring, tone * .82f, metal, rotation);
            Band(centre, body, body, -body.y, body.y, ring, tone, metal, rotation);
            Band(centre, body, inset, body.y, inset.y, ring, tone * 1.15f, metal, rotation);
            Cap(centre, inset, ring, tone, metal, rotation, true);
        }

        private void Band(Vector3 centre, Vector3 from, Vector3 to, float bottom, float top,
            Vector2[] ring, Color tone, float metal, Quaternion rotation)
        {
            bool smooth = ring == Circle;
            Color32 light = Encode(tone, metal), shade = Encode(tone * .88f, metal);
            for (int i = 0; i < ring.Length; i++)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % ring.Length];
                Vector3 a = Point(p, from, bottom), b = Point(p, to, top);
                Vector3 c = Point(q, to, top), d = Point(q, from, bottom);
                Vector3 face = Vector3.Cross(b - a, d - a).normalized;
                Vector3 np = face, nq = face;
                if (smooth)
                {
                    float horizontal = Mathf.Sqrt(face.x * face.x + face.z * face.z);
                    np = new Vector3(p.x * horizontal, face.y, p.y * horizontal);
                    nq = new Vector3(q.x * horizontal, face.y, q.y * horizontal);
                }
                int start = positions.Count;
                Vertex(a, np, centre, rotation, shade);
                Vertex(b, np, centre, rotation, light);
                Vertex(c, nq, centre, rotation, light);
                Vertex(d, nq, centre, rotation, shade);
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
            }
        }

        private void Cap(Vector3 centre, Vector3 half, Vector2[] ring, Color tone, float metal, Quaternion rotation, bool top)
        {
            float y = top ? half.y : -half.y;
            Vector3 normal = top ? Vector3.up : Vector3.down;
            int hub = positions.Count;
            Color32 edge = Encode(tone, metal);
            Vertex(Vector3.up * y, normal, centre, rotation, Encode(tone * .95f, metal));
            foreach (Vector2 point in ring)
                Vertex(Point(point, half, y), normal, centre, rotation, edge);
            for (int i = 0; i < ring.Length; i++)
            {
                int p = hub + 1 + i, q = hub + 1 + (i + 1) % ring.Length;
                indices.Add(hub); indices.Add(top ? q : p); indices.Add(top ? p : q);
            }
        }

        private void Vertex(Vector3 point, Vector3 normal, Vector3 centre, Quaternion rotation, Color32 colour)
        {
            positions.Add(centre + rotation * point);
            normals.Add(rotation * normal);
            colours.Add(colour);
        }

        private Color32 Encode(Color tone, float metal)
        {
            Color colour = linear ? tone.linear : tone;
            colour.a = metal;
            return colour;
        }

        private static Vector3 Point(Vector2 point, Vector3 half, float y) => new Vector3(point.x * half.x, y, point.y * half.z);

        private static Vector2[] Ring(int sides)
        {
            var ring = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2f * Mathf.PI / sides);
                ring[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return ring;
        }
    }
}
