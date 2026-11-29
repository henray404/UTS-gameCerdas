using System;
using System.IO;
using SneakHouse.Pcg;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SneakHouse.EditorTools
{
    public static class ModularHouseArtBuilder
    {
        private const string Root = "Assets/SneakHouse/";
        private const string AssetPath = Root + "Resources/" + ModularHouseArt.ResourcePath + ".asset";

        [MenuItem("Sneak House/Expedition/Build Modular House Art")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before building modular house art.");

            var references = new (string field, Object asset)[]
            {
                ("plaster", Require<Material>("Materials/Plaster.mat")),
                ("floor", Require<Material>("Materials/Floor.mat")),
                ("timber", Require<Material>("Materials/Timber.mat")),
                ("warmWood", Require<Material>("Materials/WarmWood.mat")),
                ("stone", Require<Material>("Materials/Exterior/Stone.mat")),
                ("teal", Require<Material>("Materials/Ring4CA67A.mat")),
                ("amber", Require<Material>("Materials/Marker.mat")),
                ("desk", RequireModel("Models/Props/desk.fbx")),
                ("sofa", RequireModel("Models/Props/loungeSofa.fbx")),
                ("cabinet", RequireModel("Models/Props/bookcaseClosedDoors.fbx")),
                ("clock", RequireModel("Models/Props/grandfather_clock.fbx")),
                ("rug", RequireModel("Models/Props/rugRectangle.fbx")),
                ("tableLamp", RequireModel("Models/Props/lampRoundTable.fbx")),
                ("lantern", RequireModel("Resources/Horror/Graveyard/lantern-candle.fbx")),
                ("cross", RequireModel("Resources/Horror/Graveyard/cross-wood.fbx")),
                ("coffin", RequireModel("Resources/Horror/Graveyard/coffin-old.fbx")),
                ("candleMultiple", RequireModel("Resources/Horror/Graveyard/candle-multiple.fbx")),
                ("bookcaseOpen", RequireModel("Models/Props/bookcaseOpen.fbx")),
                ("books", RequireModel("Models/Props/books.fbx")),
                ("chairDesk", RequireModel("Models/Props/chairDesk.fbx")),
                ("loungeChair", RequireModel("Models/Props/loungeChair.fbx")),
                ("coffeeTable", RequireModel("Models/Props/tableCoffee.fbx")),
                ("filingCabinet", RequireModel("Models/Props/filing_cabinet.fbx")),
                ("pottedPlant", RequireModel("Models/Props/pottedPlant.fbx")),
                ("gramophone", RequireModel("Models/Props/gramophone.fbx")),
                ("radio", RequireModel("Models/Props/radio.fbx")),
                ("displayPlinth", RequireModel("Models/Props/display_plinth.fbx")),
                ("vaultSafe", RequireModel("Models/Props/vault_safe.fbx")),
                ("drive", RequireModel("Models/Loot/confidential_drive.fbx")),
                ("watch", RequireModel("Models/Loot/premium_watch.fbx")),
                ("console", RequireModel("Models/Loot/nextgen_console.fbx")),
                ("mask", RequireModel("Models/Props/museum_mask.fbx")),
                ("vase", RequireModel("Models/Props/clay_vase.fbx")),
            };

            var art = AssetDatabase.LoadAssetAtPath<ModularHouseArt>(AssetPath);
            bool create = art == null;
            if (create)
            {
                if (AssetDatabase.LoadMainAssetAtPath(AssetPath) != null || File.Exists(AssetPath))
                    throw new InvalidOperationException($"Cannot replace non-ModularHouseArt asset at '{AssetPath}'.");
                art = ScriptableObject.CreateInstance<ModularHouseArt>();
            }

            try
            {
                using (var serialized = new SerializedObject(art))
                {
                    foreach (var reference in references)
                    {
                        SerializedProperty field = serialized.FindProperty(reference.field);
                        if (field == null)
                            throw new InvalidOperationException($"ModularHouseArt has no serialized field '{reference.field}'.");
                        field.objectReferenceValue = reference.asset;
                    }
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }

                if (create) AssetDatabase.CreateAsset(art, AssetPath);
                AssetDatabase.SaveAssetIfDirty(art);
                if (!AssetDatabase.Contains(art))
                    throw new InvalidOperationException($"Unity did not save ModularHouseArt to '{AssetPath}'.");
            }
            finally
            {
                if (create && !AssetDatabase.Contains(art)) Object.DestroyImmediate(art);
            }
        }

        private static T Require<T>(string relativePath) where T : Object
        {
            string path = Root + relativePath;
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException($"Missing {typeof(T).Name} art reference at '{path}'.");
            return asset;
        }

        private static GameObject RequireModel(string relativePath)
        {
            var model = Require<GameObject>(relativePath);
            if (model.GetComponentInChildren<Collider>(true) != null || model.GetComponentInChildren<Rigidbody>(true) != null)
                throw new InvalidOperationException($"Art model '{Root + relativePath}' must not contain colliders or rigidbodies.");
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.GetComponent<MeshRenderer>() != null) return model;
            throw new InvalidOperationException($"Art model '{Root + relativePath}' has no static mesh renderer.");
        }
    }
}
