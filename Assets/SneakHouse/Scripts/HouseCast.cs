using System;
using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    // MonsterKind lives in Adaptive/AI/MonsterRules.cs so the pure rules tests can use it.
    internal static class HouseCast
    {
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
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
            target.localBounds = source.localBounds;
            Material[] slots = source.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string slot = slots[i].name;
                if (slot == "HH_Eye" && hunter) slot = "Hunter";
                slots[i] = Finish(slot);
            }
            target.sharedMaterials = slots;
            // The old prefab was calibrated using just one eye, leaving a permanent sideways stare.
            actor.transform.localRotation = Quaternion.identity;
            return rig;
        }

        private static Material Finish(string slot)
        {
            if (materials.TryGetValue(slot, out Material material) && material != null) return material;
            Color32 tint = slot switch
            {
                "HH_Bone" => new Color32(214, 197, 164, 255),
                "HH_Blood" => new Color32(124, 34, 36, 255),
                "HH_Brass" => new Color32(182, 131, 67, 255),
                "HH_Cloth" => new Color32(136, 127, 111, 255),
                "HH_Eye" => new Color32(255, 47, 25, 255),
                "HH_Ember" => new Color32(211, 54, 18, 255),
                "Hunter" => new Color32(198, 238, 255, 255),
                _ => new Color32(45, 49, 61, 255)
            };
            bool lit = slot == "HH_Eye" || slot == "HH_Ember" || slot == "Hunter";
            material = new Material(Shader.Find(lit ? "Sprites/Default" : "Standard")) { color = tint, name = slot };
            if (!lit)
            {
                material.SetFloat("_Glossiness", slot == "HH_Blood" ? .58f : slot == "HH_Cloth" ? .1f : .32f);
                material.SetFloat("_Metallic", slot == "HH_Brass" ? .55f : 0);
            }
            materials[slot] = material;
            return material;
        }
    }
}
