using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse.Pcg
{
    // Roof slabs and exterior grounds for the selected expedition house (EstatePlan.Envelope).
    // The roof closes the house top seen from the annex stair and balcony, and stops sight lines over the walls.
    // Cameras higher than RoofViewHeight (menu, results, mission-entry framing) still see the floor plan.
    [DisallowMultipleComponent]
    public sealed class EstateEnvelope : MonoBehaviour
    {
        internal const float RoofViewHeight = 6f;
        private readonly List<MeshRenderer> roofs = new List<MeshRenderer>();
        private bool roofHidden;

        internal int RoofCount => roofs.Count;

        internal static EstateEnvelope Install(ModularGridView view, Material roof, Material ground)
        {
            EstatePlan plan = view != null ? view.Plan : null;
            if (plan == null || view.GetComponentInChildren<EstateEnvelope>() != null) return null;
            var root = new GameObject("Estate envelope");
            root.transform.SetParent(view.transform, false);
            var envelope = root.AddComponent<EstateEnvelope>();
            int layer = LayerMask.NameToLayer("Architecture");
            foreach (PlanBox piece in plan.Envelope)
            {
                bool isRoof = piece.Kind == PlanPieceKind.Roof;
                var part = new GameObject(piece.Label);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = new Vector3(piece.X, piece.Y, piece.Z);
                part.transform.localScale = new Vector3(piece.SizeX, piece.SizeY, piece.SizeZ);
                part.AddComponent<MeshFilter>().sharedMesh = Cube;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = isRoof ? roof : ground;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (!isRoof) continue;
                // Built after the bake: the slab blocks guard and player sight lines but adds no NavMesh island.
                if (layer >= 0) part.layer = layer;
                part.AddComponent<BoxCollider>();
                envelope.roofs.Add(renderer);
            }
            Physics.SyncTransforms();
            return envelope;
        }

        private static Mesh cube;

        private static Mesh Cube
        {
            get
            {
                if (cube != null) return cube;
                GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
                primitive.SetActive(false);
                cube = primitive.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying) Destroy(primitive);
                else DestroyImmediate(primitive);
                return cube;
            }
        }

        private void OnEnable() => Camera.onPreCull += PreCull;

        private void OnDisable()
        {
            Camera.onPreCull -= PreCull;
            SetRoofHidden(false);
        }

        private void PreCull(Camera camera)
        {
            if (camera == null) return;
            float height = camera.transform.position.y - transform.position.y;
            SetRoofHidden(height > RoofViewHeight);
        }

        private void SetRoofHidden(bool hidden)
        {
            if (roofHidden == hidden) return;
            roofHidden = hidden;
            foreach (MeshRenderer roof in roofs)
                if (roof != null) roof.forceRenderingOff = hidden;
        }
    }
}
