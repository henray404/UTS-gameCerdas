using System;
using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    // MonsterKind lives in Adaptive/AI/MonsterRules.cs so the pure rules tests can use it.
    internal static class HouseCast
    {
        private static readonly Dictionary<(string Slot, Color32 Tint), Material> materials = new();
        private static readonly string[] models = { "warden", "hare", "glutton", "crawler", "sentry", "hollow" };
        internal static string Model(MonsterKind kind) => models[(int)kind];
        internal static MonsterKind Kind(string name) => name switch
        {
            "The Hare" => MonsterKind.Hare,
            "The Glutton" => MonsterKind.Glutton,
            "The Crawler" => MonsterKind.Crawler,
            "Sentry Bull" => MonsterKind.Sentry,
            "The Hollow Man" => MonsterKind.Hollow,
            _ => MonsterKind.Warden
        };

        // Keep the renderer instance: hiding, cutaways and first-person visibility cache it at Awake.
        // FBX import may reorder optimized bones, even for identical armatures. Bind by name, never index.
        internal static Dictionary<string, Transform> Dress(Animator actor, string model, bool hunter = false)
        {
            var rig = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform joint in actor.GetComponentsInChildren<Transform>(true)) rig[joint.name] = joint;
            var source = Resources.Load<GameObject>("Horror/" + model).GetComponentInChildren<SkinnedMeshRenderer>(true);
            var target = actor.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Transform[] bones = source.bones;
            for (int i = 0; i < bones.Length; i++) bones[i] = rig[bones[i].name];
            target.sharedMesh = source.sharedMesh;
            target.bones = bones;
            target.rootBone = rig[source.rootBone.name];
            Bounds bounds = source.localBounds;
            // Allow for the tilted masks and spread limbs without forcing offscreen skinning.
            if (model is "hollow" or "hare" or "warden" or "crawler")
                bounds.Expand(bounds.size.magnitude * .20f);
            target.localBounds = bounds;
            Material[] slots = source.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string slot = slots[i].name;
                if (slot == "HH_Eye" && hunter) slot = "Hunter";
                slots[i] = Finish(slot, model);
            }
            target.sharedMaterials = slots;
            // The old prefab was calibrated using just one eye, leaving a permanent sideways stare.
            actor.transform.localRotation = Quaternion.identity;
            return rig;
        }

        private static Material Finish(string slot, string model)
        {
            Color32 tint = (slot, model) switch
            {
                ("HH_Bone", "hollow") => new Color32(223, 208, 182, 255),
                ("HH_Bone", "hare") => new Color32(178, 164, 146, 255),
                ("HH_Bone", "warden") => new Color32(196, 174, 140, 255),
                ("HH_Bone", "crawler") => new Color32(186, 168, 142, 255),
                ("HH_Eye", "hollow") => new Color32(245, 104, 56, 255),
                ("HH_Eye", "hare") => new Color32(204, 46, 32, 255),
                ("HH_Eye", "crawler") => new Color32(187, 47, 29, 255),
                ("HH_Hide", "hollow") => new Color32(48, 47, 53, 255),
                ("HH_Bone", _) => new Color32(214, 197, 164, 255),
                ("HH_Blood", _) => new Color32(124, 34, 36, 255),
                ("HH_Brass", _) => new Color32(182, 131, 67, 255),
                ("HH_Cloth", _) => new Color32(136, 127, 111, 255),
                ("HH_Eye", _) => new Color32(255, 47, 25, 255),
                ("HH_Ember", _) => new Color32(211, 54, 18, 255),
                ("Hunter", _) => new Color32(198, 238, 255, 255),
                _ => new Color32(45, 49, 61, 255)
            };
            var key = (slot, tint);
            if (materials.TryGetValue(key, out Material material) && material != null) return material;
            bool lit = slot == "HH_Eye" || slot == "HH_Ember" || slot == "Hunter";
            material = new Material(Shader.Find(lit ? "Sprites/Default" : "Standard")) { color = tint, name = slot };
            if (!lit)
            {
                material.SetFloat("_Glossiness", slot == "HH_Blood" ? .58f : slot == "HH_Cloth" ? .1f : .32f);
                material.SetFloat("_Metallic", slot == "HH_Brass" ? .55f : 0);
            }
            materials[key] = material;
            return material;
        }
    }
}
