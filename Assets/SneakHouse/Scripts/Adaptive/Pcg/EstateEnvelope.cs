using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse.Pcg
{
    // Roof slabs and exterior grounds for the selected expedition house (EstatePlan.Envelope).
    // The roof closes the house top seen from the annex stair and balcony, and stops sight lines over the walls.
    // Cameras higher than RoofViewHeight (menu, results, mission-entry framing) still see the floor plan.
    //
    // Shadows: the roof casts the moon's shadow, so rooms are not lit as if roofless. A roof hidden from a camera
    // switches to ShadowsOnly instead of forceRenderingOff: forceRenderingOff also drops the renderer from that
    // camera's shadow pass (and would pop the moonlight on and off as the camera crosses the threshold), while
    // ShadowsOnly draws nothing but still darkens the rooms. The overhead views therefore show the interior in roof
    // shadow, lit by the room lamps, exactly as the player will see it. EstateVisibility uses the same per-camera
    // ShadowsOnly swap for occluded room art.
    //
    // The roof also stays hidden while the ChaseCamera flies between the overhead pose and the eye (Transition
    // strictly between 0 and 1): the mission-entry flight descends from ~22 m through the 6 m threshold and through
    // the 3.0-3.2 m slab, so without this the roof pops in and the camera passes through it.
    //
    // Grounds carry a collider on the Architecture layer: if the player ever left the porch (a lost rail), they land
    // 3 cm below the floor tops instead of falling forever. They are built after the NavMesh bake, so monsters get no
    // walkable surface outside the house; the top sits under every floor top, so no floor probe hits it first.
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
                // Grounds lie under everything and receive shadows only; roofs keep the moon out of the rooms.
                renderer.shadowCastingMode = isRoof ? ShadowCastingMode.On : ShadowCastingMode.Off;
                // Built after the bake: the slab blocks guard and player sight lines but adds no NavMesh island;
                // the grounds catch anyone who leaves the house.
                if (layer >= 0) part.layer = layer;
                part.AddComponent<BoxCollider>();
                if (isRoof) envelope.roofs.Add(renderer);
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
            SetRoofHidden(height > RoofViewHeight || InViewFlight(camera));
        }

        // Mid-flight between the overhead pose and the eye (mission entry, or the flight back out).
        private static bool InViewFlight(Camera camera) =>
            camera.TryGetComponent(out ChaseCamera chase) && chase.isActiveAndEnabled &&
            chase.Transition > 0f && chase.Transition < 1f;

        private void SetRoofHidden(bool hidden)
        {
            if (roofHidden == hidden) return;
            roofHidden = hidden;
            foreach (MeshRenderer roof in roofs)
                if (roof != null) roof.shadowCastingMode = hidden ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }
    }
}
