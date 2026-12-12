using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SneakHouse.EditorTools
{
    internal sealed class EstatePropImporter : AssetPostprocessor
    {
        private const string Models = "Assets/SneakHouse/Resources/Horror/EstateModels/";
        private const string Props = "Assets/SneakHouse/Art/Estate/Props/";
        private bool IsEstate => assetPath.StartsWith(Models, StringComparison.Ordinal) &&
            assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        public override uint GetVersion() => 3;

        private void OnPreprocessModel()
        {
            if (!IsEstate) return;
            var model = (ModelImporter)assetImporter;
            model.animationType = ModelImporterAnimationType.None;
            model.importAnimation = false;
            model.importCameras = false;
            model.importLights = false;
            model.importBlendShapes = false;
            model.addCollider = false;
            model.bakeAxisConversion = true;
            model.importTangents = ModelImporterTangents.CalculateMikk;
        }

        private Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            if (!IsEstate) return null;
            string id = Path.GetFileNameWithoutExtension(assetPath);
            string folder = Props + id + "/";
            string name = (material.name + " " + renderer.name).ToLowerInvariant();
            string part = "Body";
            if (id.StartsWith("fancy_picture_frame_", StringComparison.Ordinal) && name.Contains("canvas")) part = "Canvas";
            else if (id == "book_encyclopedia_set_01") part = name.Contains("paper") || name.Contains("page") ? "Paper" : "Cover";
            else if (id == "vintage_radio_transceiver" && name.Contains("accessor")) part = "Accessories";
            else if (id == "brass_candleholders")
            {
                if (name.Contains("flame")) part = "Flame";
                else if (name.Contains("candles") || name.Contains("wax")) part = "Wax";
                else if (name.Contains("_03")) part = "Brass03";
                else if (name.Contains("_02")) part = "Brass02";
            }
            string path = folder + part + ".mat";
            context.DependsOnSourceAsset(path);
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (!IsEstate) return;
            string id = Path.GetFileNameWithoutExtension(assetPath);
            if (id == "vintage_radio_transceiver")
            {
                // The radio cable has geometry but no assigned material slot.
                const string path = Props + "vintage_radio_transceiver/Cable.mat";
                context.DependsOnSourceAsset(path);
                Material rubber = AssetDatabase.LoadAssetAtPath<Material>(path);
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                    if (renderer.name == "vintage_radio_transceiver_cable_curve") renderer.sharedMaterial = rubber;
            }
            else if (id == "industrial_caged_sconce" || id == "mantel_clock_01" ||
                id == "brass_diya_lantern" || id == "potted_plant_04")
            {
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                {
                    string name = renderer.name;
                    bool remove = id switch
                    {
                        "industrial_caged_sconce" => name != "industrial_caged_sconce_c", // Keep one assembled variant, not the parts sheet.
                        "mantel_clock_01" => name == "mantel_clock_01_glass", // Expose the dial rather than importing opaque glass.
                        "brass_diya_lantern" => name == "brass_diya_lantern_chain" || name == "brass_diya_lantern_connection",
                        "potted_plant_04" => name == "potted_plant_04_ground",
                        _ => false
                    };
                    if (remove) UnityEngine.Object.DestroyImmediate(renderer.transform == model.transform ?
                        (UnityEngine.Object)renderer : renderer.gameObject);
                }
            }
        }
    }
}
