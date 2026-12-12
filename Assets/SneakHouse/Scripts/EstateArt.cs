using System;
using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    internal enum EstatePickup { Drive, Watch, Console, Mask, Vase, Battery, Pills, Can }

    internal static class EstateArt
    {
        private const string Models = "Horror/EstateModels/";
        private const string Materials = "Horror/EstateMaterials/";
        private static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private static readonly Dictionary<GameObject, Bounds> envelopes = new Dictionary<GameObject, Bounds>();
        private static Material panel, serviceWall, runner, signalMaterial, paintedRelics;
        private static readonly Mesh[] pickups = new Mesh[8];
        private static Mesh objectiveMarker, bell;
        private static readonly Color Walnut = new Color(.38f, .25f, .17f);
        private static readonly Color Brass = new Color(.65f, .47f, .27f);
        private static readonly Color Parchment = new Color(.83f, .73f, .53f);
        private static readonly Color Petrol = new Color(.25f, .45f, .39f);
        private static readonly Color Ink = new Color(.20f, .21f, .18f);

        internal static Material Panel => panel != null ? panel : (panel = Require<Material>(Materials + "Wainscot"));
        internal static Material ServiceWall => serviceWall != null ? serviceWall : (serviceWall = Require<Material>(Materials + "ServiceWall"));
        internal static Material Runner => runner != null ? runner : (runner = Require<Material>(Materials + "Runner"));

        internal static Material SignalMaterial => signalMaterial != null ? signalMaterial :
            (signalMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Estate pickup signal" });

        internal static Color PickupSignal(EstatePickup kind) => kind switch
        {
            EstatePickup.Battery or EstatePickup.Can => new Color(.42f, .80f, .74f),
            EstatePickup.Pills => new Color(.96f, .84f, .63f),
            _ => new Color(.94f, .70f, .36f)
        };

        internal static Transform DressPickup(Transform parent, EstatePickup kind)
        {
            switch (kind)
            {
                case EstatePickup.Console:
                    return Fit(Model("vintage_radio_transceiver"), parent, Vector3.zero,
                        new Vector3(.61f, .37f, .46f), 22f);
                case EstatePickup.Mask:
                    return Fit(Model("marble_bust_01"), parent, Vector3.zero, new Vector3(.38f, .47f, .29f));
                case EstatePickup.Vase:
                    return Fit(Model("antique_ceramic_vase_01"), parent, Vector3.zero, new Vector3(.38f, .50f, .38f));
            }

            int index = (int)kind;
            if (pickups[index] == null) pickups[index] = BuildPickup(kind);
            return EstateMesh.Attach(parent, pickups[index], PaintedMaterial(), Vector3.zero);
        }

        private static Material PaintedMaterial()
        {
            if (paintedRelics != null) return paintedRelics;
            paintedRelics = new Material(Shader.Find("SneakHouse/EstateProp")) { name = "Painted estate relics" };
            paintedRelics.EnableKeyword("ESTATE_PAINTED");
            paintedRelics.SetFloat("_PaintedGlow", .16f);
            return paintedRelics;
        }

        internal static void AddMemorialBell(Transform parent, Vector3 position)
        {
            if (bell == null)
            {
                var shape = new EstateMesh();
                shape.Round(.018f, .135f, .036f, Walnut);
                shape.Round(.046f, .123f, .023f, Brass, .6f);
                shape.Round(.075f, .102f, .04f, Petrol, .5f);
                shape.Round(.106f, .088f, .054f, Brass, .45f);
                shape.Round(.139f, .064f, .032f, Brass, .55f);
                shape.Round(.17f, .022f, .049f, Ink);
                shape.Round(.197f, .052f, .026f, Brass, .65f);
                bell = shape.Bake("Memorial bell");
            }
            EstateMesh.Attach(parent, bell, PaintedMaterial(), position);
        }

        internal static Transform AddObjectiveSeal(Transform parent, Vector3 position)
        {
            if (objectiveMarker == null) objectiveMarker = EstateMesh.Marker(PickupSignal(EstatePickup.Drive));
            return EstateMesh.Attach(parent, objectiveMarker, SignalMaterial, position);
        }

        private static Mesh BuildPickup(EstatePickup kind)
        {
            var mesh = new EstateMesh();
            switch (kind)
            {
                case EstatePickup.Drive:
                    mesh.Box(new Vector3(0f, .065f, 0f), new Vector3(.37f, .13f, .25f), Walnut, yaw: 12f);
                    mesh.Box(new Vector3(0f, .027f, 0f), new Vector3(.385f, .027f, .266f), Brass, .55f, 12f);
                    mesh.Box(new Vector3(.012f, .129f, 0f), new Vector3(.34f, .025f, .214f), Petrol, yaw: 12f);
                    mesh.Box(new Vector3(.025f, .144f, 0f), new Vector3(.14f, .014f, .13f), Parchment, yaw: 12f);
                    for (int i = 0; i < 3; i++)
                    {
                        float z = (i - 1) * .028f;
                        mesh.Box(new Vector3(.025f + z * .2f, .152f, z), new Vector3(.085f, .004f, .008f), Ink, yaw: 12f);
                    }
                    for (int i = 0; i < 3; i++)
                        mesh.Round(.144f, .014f, .014f, Brass, .5f, -.092f, (i - 1) * .053f + .02f);
                    break;
                case EstatePickup.Watch:
                    mesh.Round(.027f, .145f, .054f, Walnut);
                    mesh.Round(.061f, .147f, .054f, Brass, .62f);
                    mesh.Round(.087f, .134f, .021f, Ink, .24f);
                    mesh.Round(.099f, .123f, .016f, Parchment);
                    for (int i = 0; i < 12; i++)
                    {
                        float angle = i * 30f, radians = angle * Mathf.Deg2Rad;
                        mesh.Box(new Vector3(.104f * Mathf.Sin(radians), .107f, .104f * Mathf.Cos(radians)),
                            new Vector3(i % 3 == 0 ? .014f : .008f, .005f, .019f), Ink, yaw: angle);
                    }
                    mesh.Box(new Vector3(.029f, .113f, .026f), new Vector3(.012f, .009f, .088f), Petrol, yaw: 48f);
                    mesh.Box(new Vector3(-.018f, .113f, .013f), new Vector3(.015f, .009f, .063f), Ink, yaw: -55f);
                    mesh.Round(.115f, .012f, .012f, Brass, .52f);
                    mesh.Box(new Vector3(0f, .052f, .155f), new Vector3(.058f, .036f, .049f), Brass, .5f);
                    break;
                case EstatePickup.Battery:
                    mesh.Round(.114f, .095f, .206f, Petrol);
                    mesh.Round(.026f, .102f, .041f, Brass, .52f);
                    mesh.Round(.221f, .099f, .037f, Brass, .52f);
                    mesh.Round(.252f, .045f, .028f, Brass, .65f);
                    mesh.Round(.121f, .096f, .068f, Parchment);
                    mesh.Box(new Vector3(0f, .127f, -.097f), new Vector3(.054f, .014f, .006f), Ink);
                    mesh.Box(new Vector3(0f, .127f, -.097f), new Vector3(.014f, .043f, .006f), Ink);
                    break;
                case EstatePickup.Pills:
                    Color amber = new Color(.51f, .29f, .15f);
                    mesh.Round(.026f, .093f, .052f, amber * .72f);
                    mesh.Round(.105f, .095f, .178f, amber);
                    mesh.Round(.19f, .081f, .047f, amber);
                    mesh.Round(.109f, .097f, .078f, Parchment);
                    mesh.Round(.225f, .075f, .04f, Ink);
                    mesh.Round(.248f, .076f, .017f, Brass, .38f);
                    mesh.Box(new Vector3(0f, .11f, -.098f), new Vector3(.072f, .011f, .005f), Petrol);
                    mesh.Box(new Vector3(0f, .09f, -.098f), new Vector3(.044f, .008f, .005f), Ink);
                    break;
                case EstatePickup.Can:
                    mesh.Round(.118f, .091f, .214f, Petrol, .15f);
                    mesh.Round(.021f, .094f, .031f, Brass, .54f);
                    mesh.Round(.221f, .093f, .03f, Brass, .54f);
                    mesh.Round(.237f, .077f, .013f, Ink, .45f);
                    mesh.Round(.123f, .093f, .072f, Parchment);
                    mesh.Box(new Vector3(0f, .245f, .014f), new Vector3(.038f, .011f, .061f), Brass, .56f);
                    break;
            }
            return mesh.Bake("Estate pickup / " + kind);
        }

        internal static GameObject Model(string id)
        {
            if (!models.TryGetValue(id, out GameObject model)) models.Add(id, model = Require<GameObject>(Models + id));
            return model;
        }

        // Mesh swap only: callers keep the old collider, loot sockets, and navigation envelope.
        internal static bool TryUpgrade(string originalName, out GameObject model)
        {
            string id;
            switch (originalName)
            {
                case "loungeSofa": id = "Sofa_01"; break;
                case "loungeChair": id = "ArmChair_01"; break;
                case "chairDesk": id = "WoodenChair_01"; break;
                case "bookcaseOpen": id = "wooden_bookshelf_worn"; break;
                case "bookcaseClosedDoors": id = "GothicCabinet_01"; break;
                case "desk": id = "WoodenTable_01"; break;
                case "tableCoffee": id = "gothic_coffee_table"; break;
                case "grandfather_clock": id = "vintage_grandfather_clock_01"; break;
                case "lampRoundTable":
                case "lantern-candle": id = "brass_diya_lantern"; break;
                case "clay_vase": id = "antique_ceramic_vase_01"; break;
                case "books": id = "book_encyclopedia_set_01"; break;
                case "filing_cabinet": id = "drawer_cabinet"; break;
                case "display_plinth": id = "GothicCabinet_01"; break;
                case "museum_mask": id = "marble_bust_01"; break;
                case "pottedPlant":
                case "plantSmall1": id = "potted_plant_04"; break;
                case "computerScreen":
                case "radio": id = "retro_multimeter"; break;
                case "gramophone": id = "vintage_binocular"; break;
                default: model = null; return false;
            }
            model = Model(id);
            return true;
        }

        internal static Transform Fit(GameObject model, Transform parent, Vector3 bottomCenter, Vector3 limit,
            float yaw = 0f, bool stretch = false)
        {
            if (!envelopes.TryGetValue(model, out Bounds envelope))
            {
                Matrix4x4 toRoot = model.transform.worldToLocalMatrix;
                bool initialized = false;
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    Bounds part = TransformBounds(renderer.localBounds, toRoot * renderer.localToWorldMatrix);
                    if (initialized) envelope.Encapsulate(part);
                    else { envelope = part; initialized = true; }
                }
                if (!initialized) throw new InvalidOperationException($"Estate model '{model.name}' has no renderer.");
                envelopes.Add(model, envelope);
            }

            // Poly Haven FBXs face -Z in Unity. Keep their imported up-axis correction before aiming into the room.
            Quaternion rotation = Quaternion.Euler(0f, yaw + 180f, 0f) * model.transform.localRotation;
            Vector3 scale = model.transform.localScale;
            Bounds rotated = TransformBounds(envelope, Matrix4x4.TRS(Vector3.zero, rotation, scale));
            Vector3 ratio = limit.Divide(rotated.size);
            if (stretch && Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Round(yaw / 90f) * 90f)) < .01f)
                scale = Vector3.Scale(scale, TransformBounds(new Bounds(Vector3.zero, ratio),
                    Matrix4x4.Rotate(Quaternion.Inverse(rotation))).size);
            else scale *= Mathf.Min(ratio.x, Mathf.Min(ratio.y, ratio.z));
            Bounds placed = TransformBounds(envelope, Matrix4x4.TRS(Vector3.zero, rotation, scale));
            Transform result = UnityEngine.Object.Instantiate(model, parent, false).transform;
            result.name = model.name;
            result.localRotation = rotation;
            result.localScale = scale;
            result.localPosition = bottomCenter - new Vector3(placed.center.x, placed.min.y, placed.center.z);
            return result;
        }

        // In room-local coordinates; fitting never moves or resizes a collision proxy.
        internal static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
        {
            Vector3 e = bounds.extents;
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), 2f * new Vector3(
                Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
                Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
                Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z));
        }

        private static Vector3 Divide(this Vector3 size, Vector3 bounds) => new Vector3(
            size.x / Mathf.Max(.001f, bounds.x), size.y / Mathf.Max(.001f, bounds.y), size.z / Mathf.Max(.001f, bounds.z));

        private static T Require<T>(string path) where T : UnityEngine.Object
        {
            T asset = Resources.Load<T>(path);
            if (asset == null) throw new InvalidOperationException($"Missing estate asset Resources/{path}.");
            return asset;
        }
    }
}
