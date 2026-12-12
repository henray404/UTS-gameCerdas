using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    // Dress the authored garden in place, then scatter a few cosmetic graveyard props (Kenney, CC0).
    // Keep the collision proxies and wind pivots untouched in every Campaign house variant.
    public static class HorrorDecor
    {
        private static readonly Dictionary<Material, Material> Weathered = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> GardenMaterials = new Dictionary<Material, Material>();
        private struct Prop { public string model; public float height; public int count; }
        private static readonly Prop[] Props =
        {
            new Prop { model = "gravestone-round", height = .95f, count = 2 },
            new Prop { model = "gravestone-cross", height = 1.1f, count = 1 },
            new Prop { model = "gravestone-broken", height = .7f, count = 1 },
            new Prop { model = "gravestone-bevel", height = .9f, count = 2 },
            new Prop { model = "gravestone-decorative", height = 1f, count = 1 },
            new Prop { model = "grave", height = .35f, count = 1 },
            new Prop { model = "cross-wood", height = 1.2f, count = 1 },
            new Prop { model = "coffin-old", height = .45f, count = 1 },
            new Prop { model = "debris", height = .3f, count = 1 },
            new Prop { model = "brass_candleholders", height = .32f, count = 2 },
        };

        public static void Place(GameSession game)
        {
            Transform geometry = game.GetComponent<RuntimeNavigation>()?.geometry;
            if (geometry == null || !geometry.gameObject.activeInHierarchy) return;

            Transform border = geometry.Find("West border");
            Texture wood = border != null && border.TryGetComponent(out Renderer timber)
                ? timber.sharedMaterial.GetTexture("_MainTex") : null;
            Texture stone = EstateArt.ServiceWall.GetTexture("_MainTex");
            List<Bounds> lawns = new List<Bounds>();
            var materials = new List<Material>();
            foreach (Renderer renderer in geometry.GetComponentsInChildren<Renderer>())
            {
                if (renderer.name.StartsWith("Lawn", System.StringComparison.Ordinal)) lawns.Add(renderer.bounds);
                if (renderer is MeshRenderer) DressSurface(renderer, materials, wood, stone);
            }
            foreach (Transform group in geometry)
            {
                if (group.name != "EXTERIOR / Living garden") continue;
                Transform lantern = group.Find("porch_lantern");
                if (lantern != null) DressPorchLantern(lantern);
                break;
            }
            if (lawns.Count == 0) return;
            HouseShell shell = game.GetComponent<HouseShell>();
            Rect[] house = shell != null ? shell.Footprint : new Rect[0];
            ExtractionZone[] exits = Object.FindObjectsByType<ExtractionZone>(FindObjectsSortMode.None);
            HidingSpot[] spots = Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None);
            System.Random random = new System.Random(7919 * game.Level.Number);
            Transform root = new GameObject("Horror graveyard decor").transform;
            root.SetParent(geometry, false);
            List<Vector3> placed = new List<Vector3>();
            foreach (Prop prop in Props)
            {
                bool candle = prop.model == "brass_candleholders";
                GameObject model = candle ? EstateArt.Model(prop.model) :
                    Resources.Load<GameObject>("Horror/Graveyard/" + prop.model);
                if (model == null) continue;
                for (int i = 0; i < prop.count; i++)
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        Bounds lawn = lawns[random.Next(lawns.Count)];
                        Vector3 point = new Vector3(Mathf.Lerp(lawn.min.x, lawn.max.x, (float)random.NextDouble()), lawn.max.y,
                            Mathf.Lerp(lawn.min.z, lawn.max.z, (float)random.NextDouble()));
                        if (!Free(point, house, exits, spots, placed)) continue;
                        float yaw = (float)random.NextDouble() * 360f;
                        if (candle)
                            EstateArt.Fit(model, root, root.InverseTransformPoint(point), new Vector3(.48f, prop.height, .36f), yaw);
                        else Spawn(model, prop, point, yaw, root);
                        placed.Add(point); break;
                    }
            }
        }

        private static void DressPorchLantern(Transform source)
        {
            Renderer[] renderers = source.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Transform parent = source.parent;
            Matrix4x4 toPorch = parent.worldToLocalMatrix;
            Bounds envelope = EstateArt.TransformBounds(renderers[0].localBounds, toPorch * renderers[0].localToWorldMatrix);
            for (int i = 1; i < renderers.Length; i++)
                envelope.Encapsulate(EstateArt.TransformBounds(renderers[i].localBounds, toPorch * renderers[i].localToWorldMatrix));
            Vector3 bottom = new Vector3(envelope.center.x, envelope.min.y, envelope.center.z);
            EstateArt.Fit(EstateArt.Model("industrial_caged_sconce"), parent, bottom, envelope.size, -90f)
                .name = "Porch / caged brass lantern";
            foreach (Renderer renderer in renderers) renderer.forceRenderingOff = true;
        }

        private static void DressSurface(Renderer renderer, List<Material> materials, Texture wood, Texture stone)
        {
            renderer.GetSharedMaterials(materials);
            bool changed = false;
            for (int i = 0; i < materials.Count; i++)
            {
                Material source = materials[i];
                if (source == null) continue;
                if (!GardenMaterials.TryGetValue(source, out Material finish))
                {
                    finish = GardenFinish(source.name, wood, stone);
                    GardenMaterials.Add(source, finish);
                }
                if (finish == null) continue;
                materials[i] = finish;
                changed = true;
            }
            if (changed) renderer.SetSharedMaterials(materials);
        }

        private static Material GardenFinish(string name, Texture wood, Texture stone)
        {
            int suffix = name.IndexOf('.');
            if (suffix >= 0) name = name.Substring(0, suffix);
            switch (name)
            {
                case "Exterior_wooddark":
                case "Hide_Wood":
                    return Projected("Wet walnut", new Color(.33f, .23f, .18f), wood, .85f, .52f);
                case "Exterior_wood":
                    return Projected("Weathered walnut", new Color(.45f, .33f, .25f), wood, .85f, .59f);
                case "Exterior_woodlight":
                    return Projected("Worn walnut edges", new Color(.52f, .39f, .27f), wood, .85f, .54f);
                case "Exterior_brass":
                case "Exterior_metal":
                case "Hide_Trim":
                    return Projected("Tarnished brass", new Color(.56f, .46f, .29f), stone, 1.8f, .47f, .34f);
                case "Exterior_leafdark":
                case "Hide_LeafA":
                    return Projected("Petrol foliage shade", new Color(.23f, .34f, .29f), stone, 1.6f, .45f);
                case "Exterior_leaf":
                case "Exterior_stem":
                case "Hide_LeafB":
                    return Projected("Petrol foliage", new Color(.30f, .43f, .34f), stone, 1.6f, .46f);
                case "Exterior_leaflight":
                case "Hide_LeafC":
                    return Projected("Petrol foliage tips", new Color(.39f, .50f, .38f), stone, 1.6f, .48f);
                case "Exterior_grass":
                case "GrassDark":
                case "GrassLight":
                case "Lawn":
                    return Projected("Estate grounds", new Color(.34f, .40f, .27f), stone, .55f, .54f);
                case "Exterior_stone":
                case "Exterior_stonelight":
                    return Projected("Weathered limestone", new Color(.55f, .53f, .44f), stone, 1.2f, .63f);
                case "Exterior_cloth":
                case "Exterior_cream":
                case "Hide_Canvas":
                    return Projected("Weathered parchment canvas", new Color(.63f, .57f, .44f), stone, 2f, .30f);
                case "Exterior_flower":
                case "Exterior_pink":
                case "Exterior_yellow":
                    return Projected("Dried garden bloom", new Color(.58f, .47f, .32f), stone, 2.5f, .24f);
                default:
                    return null;
            }
        }

        private static Material Projected(string name, Color tint, Texture texture, float scale, float weather, float metal = 0f)
        {
            var material = new Material(Shader.Find("SneakHouse/EstateProp")) { name = name, color = tint };
            material.EnableKeyword("ESTATE_PROJECTED");
            if (texture != null) material.mainTexture = texture;
            material.SetFloat("_WeatherScale", scale);
            material.SetFloat("_WeatherStrength", weather);
            material.SetFloat("_Smoothness", .22f);
            material.SetFloat("_FaceMetal", metal);
            return material;
        }

        private static bool Free(Vector3 point, Rect[] house, ExtractionZone[] exits, HidingSpot[] spots, List<Vector3> placed)
        {
            Vector2 flat = new Vector2(point.x, point.z);
            foreach (Rect rect in house)
                if (new Rect(rect.x - 1.6f, rect.y - 1.6f, rect.width + 3.2f, rect.height + 3.2f).Contains(flat)) return false;
            foreach (ExtractionZone exit in exits) if (Vector3.Distance(exit.transform.position, point) < 3.2f) return false;
            foreach (HidingSpot spot in spots) if (Vector3.Distance(spot.Approach, point) < 1.8f) return false;
            foreach (Vector3 other in placed) if (Vector3.Distance(other, point) < 1.3f) return false;
            // Keep clear of fences, props and anything else solid already in the yard.
            return !Physics.CheckSphere(point + Vector3.up * .6f, .5f, ~0, QueryTriggerInteraction.Ignore);
        }

        // The kit palette is cheerful; dim and cool it so props sit in the night instead of glowing.
        private static Material Weather(Material source)
        {
            if (source == null) return null;
            if (!Weathered.TryGetValue(source, out Material dim))
            {
                dim = new Material(source) { name = source.name + " (weathered)" };
                dim.color = source.color * new Color(.52f, .53f, .49f);
                if (dim.HasProperty("_Glossiness")) dim.SetFloat("_Glossiness", .05f);
                Weathered[source] = dim;
            }
            return dim;
        }

        private static Bounds RenderedBounds(GameObject instance)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(instance.transform.position, Vector3.zero);
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static void Spawn(GameObject model, Prop prop, Vector3 point, float yaw, Transform root)
        {
            GameObject instance = Object.Instantiate(model, point, Quaternion.Euler(0, yaw, 0), root);
            instance.name = "Decor / " + prop.model;
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Object.Destroy(collider);
            }
            foreach (Transform part in instance.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = 2;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = Weather(materials[i]);
                renderer.sharedMaterials = materials;
            }
            // Kit units vary by exporter, so size every prop from its rendered height, then stand it on the lawn.
            Bounds bounds = RenderedBounds(instance);
            float scale = prop.height / Mathf.Max(.01f, bounds.size.y);
            instance.transform.localScale *= scale;
            instance.transform.position += Vector3.up * ((point.y - bounds.min.y) * scale);
        }
    }
}
