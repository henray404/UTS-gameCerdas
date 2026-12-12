using System;
using SneakHouse.Pcg;
using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse.EditorTools
{
    internal static class AnnexCheck
    {
        // Called with the dressed expedition and its runtime NavMesh active.
        internal static void Run(ModularGridView view)
        {
            Transform annex = view.Annex;
            if (annex == null || (view.Cells[view.AnnexRoom].Openings & (1 << view.AnnexWall)) != 0)
                throw new InvalidOperationException("Annex must branch through a new wall opening.");

            int mask = LayerMask.GetMask("Architecture");
            Physics.SyncTransforms();
            Vector3 Stand(Vector3 local, string stage)
            {
                Vector3 expected = annex.TransformPoint(local);
                if (!NavMesh.SamplePosition(expected, out NavMeshHit nav, .38f, NavMesh.AllAreas) ||
                    !Physics.Raycast(expected + Vector3.up * .25f, Vector3.down, out RaycastHit floor, .46f,
                        mask, QueryTriggerInteraction.Ignore) || (nav.position - floor.point).sqrMagnitude > .09f)
                    throw new InvalidOperationException("Annex has no backed NavMesh at " + stage + ".");

                const float radius = .30f, height = 1.6f;
                Vector3 feet = floor.point + Vector3.up * .085f;
                if (Physics.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius),
                    radius, mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("Annex has no player clearance at " + stage + ".");
                return nav.position;
            }

            Vector3 inside = Stand(new Vector3(0f, 0f, -.66f), "inside the ground-floor doorway");
            Vector3 landing = Stand(new Vector3(0f, 0f, .68f), "lower landing");
            Vector3 stair = Stand(ModularAnnex.StairMid, "mid-flight");
            const float upper = ModularAnnex.UpperFloor;
            Vector3 balcony = Stand(new Vector3(0f, upper, (ModularAnnex.StairEnd + ModularAnnex.BalconyEnd) * .5f), "balcony");
            Vector3 hall = Stand(new Vector3(0f, upper, (ModularAnnex.BalconyEnd + ModularAnnex.CorridorEnd) * .5f), "upper corridor");
            Vector3 room = Stand(ModularAnnex.RoomCenter, "upper room");
            // A ray can graze a voxel at the slope break. Require a short walkable path at each transition.
            var ascent = new NavMeshPath();
            Vector3 previous = inside;
            foreach (Vector3 next in new[] { landing, stair, balcony, hall, room })
            {
                if (!NavMesh.CalculatePath(previous, next, NavMesh.AllAreas, ascent) ||
                    ascent.status != NavMeshPathStatus.PathComplete)
                    throw new InvalidOperationException($"Disconnected annex {previous} to {next}, seed {view.GeneratedSeed}.");
                float length = 0;
                Vector3 last = previous;
                foreach (Vector3 corner in ascent.corners)
                {
                    length += Vector3.Distance(last, corner);
                    last = corner;
                }
                if (length > Vector3.Distance(previous, next) + .65f)
                    throw new InvalidOperationException($"Annex detour {previous} to {next}: {length} m.");
                previous = next;
            }

            var descent = new NavMeshPath();
            if (!NavMesh.CalculatePath(room, inside, NavMesh.AllAreas, descent) ||
                descent.status != NavMeshPathStatus.PathComplete)
                throw new InvalidOperationException("Annex has no descent back into the ground floor.");

            Vector3 upperEye = annex.TransformPoint(ModularAnnex.RoomCenter + Vector3.up * 2.1f);
            bool HasWall(Vector3 origin, Vector3 direction, float reach) =>
                Physics.Raycast(origin, direction, reach, mask, QueryTriggerInteraction.Ignore);
            if (!HasWall(upperEye, annex.right, ModularAnnex.RoomWidth * .5f) ||
                !HasWall(upperEye, -annex.right, ModularAnnex.RoomWidth * .5f) ||
                !HasWall(upperEye, annex.forward, ModularAnnex.RoomEnd - ModularAnnex.RoomCenter.z) ||
                !HasWall(upperEye + annex.right * 1.55f, -annex.forward, ModularAnnex.RoomCenter.z - ModularAnnex.CorridorEnd) ||
                !HasWall(upperEye, Vector3.up, .7f) || !HasWall(hall + Vector3.up * 2.1f, Vector3.up, .75f) ||
                HasWall(balcony + Vector3.up * .5f, Vector3.up, 3f))
                throw new InvalidOperationException("Annex room and corridor must be enclosed while the balcony stays open.");

            Vector3 balconyRail = balcony + Vector3.up * .58f;
            if (!HasWall(balconyRail, annex.right, ModularAnnex.BalconyWidth * .5f) ||
                !HasWall(balconyRail, -annex.right, ModularAnnex.BalconyWidth * .5f))
                throw new InvalidOperationException("Annex balcony needs collision on both exposed sides.");
        }
    }
}
