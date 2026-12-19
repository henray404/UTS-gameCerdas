using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SneakHouse.Pcg
{
    // Pure geometry audit of an EstatePlan: every room edge is either a legal, matched opening or covered by
    // a collider-bearing wall; floors and roof cover every room exactly (roof seated on the wall tops), grounds,
    // porch rails and the annex enclosure are complete; and a raster walk
    // with the player and guard radii reaches every room, door, annex landing and study approach.
    // No Unity types, so the Mono rules runner checks hundreds of seeds per change.
    public sealed class CoverageReport
    {
        public readonly int Seed;
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<string> Issues = new List<string>();

        public CoverageReport(int seed) { Seed = seed; }

        public int Count(string category) => Counts.TryGetValue(category, out int n) ? n : 0;

        public int Total
        {
            get
            {
                int total = 0;
                foreach (var entry in Counts) total += entry.Value;
                return total;
            }
        }

        internal void Add(string category, string detail)
        {
            Counts[category] = Count(category) + 1;
            if (Issues.Count < 64) Issues.Add(category + ": " + detail);
        }
    }

    public static class EstateCoverage
    {
        // Defects that leave a see-through or walk-through hole, or break traversal.
        public const string EdgeHole = "edge-hole";
        public const string LintelGap = "lintel-gap";
        public const string VoidOpening = "void-opening";
        public const string OpeningMismatch = "opening-mismatch";
        public const string BlockedOpening = "blocked-opening";
        public const string NarrowDoor = "narrow-door";
        public const string FloorGap = "floor-gap";
        public const string RoofGap = "roof-gap";
        public const string RoofOverlap = "roof-overlap";
        public const string PorchOpenSide = "porch-open-side";
        public const string ExteriorNotch = "exterior-notch";
        public const string GroundMissing = "ground-missing";
        public const string AnnexOverlap = "annex-overlap";
        public const string AnnexOpenSide = "annex-open-side";
        public const string AnnexDeckGap = "annex-deck-gap";
        public const string AnnexSlope = "annex-slope";
        public const string RoomUnreachable = "room-unreachable";
        public const string DoorUnreachable = "door-unreachable";
        public const string AnnexUnreachable = "annex-unreachable";
        public const string ApproachBlocked = "study-approach-blocked";
        public const string StoryOverlap = "story-overlap";
        public const string FurnitureClipThrough = "furniture-without-collision";

        public const float PlayerRadius = .30f;
        public const float AgentRadius = .42f;
        private const float Tolerance = .002f;
        private const float RasterCell = .1f;

        private static readonly int[] Dx = { 0, 1, 0, -1 };
        private static readonly int[] Dz = { 1, 0, -1, 0 };

        // storyCollision: the story tableaux carry collision proxies (after the fix); before it they did not,
        // so each overlapping-the-walk tableau is reported as furniture without collision.
        public static CoverageReport Check(EstatePlan plan, bool[] lootRooms, bool storyCollision) =>
            Check(plan, lootRooms, storyCollision, null);

        // extraBlockers lets tests drop furniture into doorways to prove the traversal check bites.
        public static CoverageReport Check(EstatePlan plan, bool[] lootRooms, bool storyCollision, IList<PlanRect> extraBlockers)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var report = new CoverageReport(plan.Seed);
            var solids = new List<PlanBox>();
            var lintels = new List<PlanBox>();
            foreach (PlanBox piece in plan.Shell)
            {
                if (piece.Kind == PlanPieceKind.Wall || piece.Kind == PlanPieceKind.DoorSide ||
                    piece.Kind == PlanPieceKind.CornerPost) solids.Add(piece);
                else if (piece.Kind == PlanPieceKind.DoorLintel) lintels.Add(piece);
            }
            CheckEdges(plan, solids, lintels, report);
            CheckFloors(plan, report);
            CheckRoof(plan, report);
            CheckNotches(plan, solids, report);
            CheckGround(plan, report);
            CheckPorchRails(plan, report);
            CheckAnnex(plan, report);
            var furniture = new List<WallFootprint>();
            var approaches = new List<(int Room, float X, float Z)>();
            plan.Furniture(lootRooms, furniture, approaches);
            List<StoryPlacement> stories = plan.Stories();
            var storySolids = new List<WallFootprint>();
            foreach (StoryPlacement story in stories)
                for (int part = 0; part < EstatePlan.StorySolidCount(story.Story); part++)
                    storySolids.Add(EstatePlan.StorySolid(story, part));
            CheckFootprints(plan, furniture, storySolids, approaches, storyCollision, report);
            var blockers = new List<PlanRect>();
            foreach (WallFootprint f in furniture) blockers.Add(plan.FootprintRect(f));
            if (storyCollision)
                foreach (PlanBox b in plan.StoryBoxes()) blockers.Add(PlanRect.MinMax(b.MinX, b.MinZ, b.MaxX, b.MaxZ));
            if (extraBlockers != null) blockers.AddRange(extraBlockers);
            CheckTraversal(plan, solids, blockers, approaches, report);
            return report;
        }

        // ----- Edges: walls, doors, galleries, porch and annex openings -----

        private static void CheckEdges(EstatePlan plan, List<PlanBox> solids, List<PlanBox> lintels, CoverageReport report)
        {
            var low = new List<(float A, float B)>();
            var high = new List<(float A, float B)>();
            for (int i = 0; i < plan.Cells.Length; i++)
            {
                GridCell cell = plan.Cells[i];
                PlanRect r = plan.Rooms[i];
                for (int dir = 0; dir < 4; dir++)
                {
                    bool horizontal = (dir & 1) == 0;
                    float line = dir == 0 ? r.ZMax : dir == 1 ? r.XMax : dir == 2 ? r.Z : r.X;
                    float from = horizontal ? r.X : r.Z, to = horizontal ? r.XMax : r.ZMax;
                    low.Clear();
                    high.Clear();
                    foreach (PlanBox box in solids) Collect(box, horizontal, line, 0f, EstatePlan.WallHeight, low, high);
                    foreach (PlanBox box in lintels) Collect(box, horizontal, line, EstatePlan.DoorHeight, EstatePlan.WallHeight, null, high);
                    List<(float A, float B)> openLow = Uncovered(low, from, to);
                    int neighbor = plan.RoomAt(cell.X + Dx[dir], cell.Z + Dz[dir]);
                    bool graphOpen = (cell.Openings & (1 << dir)) != 0;
                    bool porch = i == 0 && dir == 2;
                    bool annex = plan.IsAnnexEntrance(i, dir);
                    string where = string.Format(CultureInfo.InvariantCulture, "seed {0} room {1} dir {2}", plan.Seed, i, dir);
                    if (graphOpen)
                    {
                        if (neighbor < 0) { report.Add(VoidOpening, where + ": graph opening leads nowhere"); continue; }
                        if ((plan.Cells[neighbor].Openings & (1 << (dir ^ 2))) == 0)
                            report.Add(OpeningMismatch, where + ": neighbour " + neighbor + " has no matching opening");
                        bool continuousHere = (plan.Galleries[i] & (1 << dir)) != 0;
                        bool continuousThere = (plan.Galleries[neighbor] & (1 << (dir ^ 2))) != 0;
                        if (continuousHere != continuousThere)
                            report.Add(OpeningMismatch, where + ": gallery marked on one side only");
                        PlanDoor a = plan.Door(i, dir), b = plan.Door(neighbor, dir ^ 2);
                        if (!a.Exists || !Same(a, b))
                            report.Add(OpeningMismatch, where + ": passage differs across the edge");
                    }
                    else if ((porch || annex) && neighbor >= 0)
                        report.Add(VoidOpening, where + ": porch/annex door opens into a room");
                    bool legal = graphOpen || porch || annex;
                    PlanDoor door = plan.Door(i, dir);
                    if (!legal)
                    {
                        foreach (var gap in openLow)
                            report.Add(EdgeHole, where + string.Format(CultureInfo.InvariantCulture,
                                ": closed edge open over {0:F2}..{1:F2}", gap.A, gap.B));
                        continue;
                    }
                    if (!door.Exists) { report.Add(BlockedOpening, where + ": opening without a passage"); continue; }
                    float center = horizontal ? door.X : door.Z;
                    float doorA = door.Continuous ? from : center - door.Width * .5f;
                    float doorB = door.Continuous ? to : center + door.Width * .5f;
                    if (openLow.Count == 0) { report.Add(BlockedOpening, where + ": wall covers the doorway"); continue; }
                    foreach (var gap in openLow)
                        if (gap.A < doorA - Tolerance || gap.B > doorB + Tolerance)
                            report.Add(EdgeHole, where + string.Format(CultureInfo.InvariantCulture,
                                ": gap {0:F2}..{1:F2} outside doorway {2:F2}..{3:F2}", gap.A, gap.B, doorA, doorB));
                    // A gallery spans the whole edge; the crossing walls at its two ends keep their half thickness.
                    float endWall = door.Continuous ? EstatePlan.WallThickness * .5f : 0f;
                    if (openLow.Count != 1 || openLow[0].A > doorA + endWall + Tolerance || openLow[0].B < doorB - endWall - Tolerance)
                        report.Add(BlockedOpening, where + string.Format(CultureInfo.InvariantCulture,
                            ": doorway {0:F2}..{1:F2} partly walled, open {2}", doorA, doorB, Gaps(openLow)));
                    if (door.Width < 2f * AgentRadius + .3f) report.Add(NarrowDoor, where);
                    if (!door.Continuous)
                        foreach (var gap in Uncovered(high, doorA, doorB))
                            report.Add(LintelGap, where + string.Format(CultureInfo.InvariantCulture,
                                ": no lintel over {0:F2}..{1:F2}", gap.A, gap.B));
                }
            }
        }

        private static string Gaps(List<(float A, float B)> gaps)
        {
            var text = new StringBuilder();
            foreach (var g in gaps) text.Append(g.A.ToString("F2", CultureInfo.InvariantCulture)).Append("..")
                .Append(g.B.ToString("F2", CultureInfo.InvariantCulture)).Append(' ');
            return text.ToString().TrimEnd();
        }

        private static bool Same(PlanDoor a, PlanDoor b) =>
            Math.Abs(a.X - b.X) < Tolerance && Math.Abs(a.Z - b.Z) < Tolerance && Math.Abs(a.Width - b.Width) < Tolerance &&
            a.Continuous == b.Continuous;

        // A box covers the edge where it straddles the edge line with at least most of a wall's thickness.
        private static void Collect(PlanBox box, bool horizontal, float line, float bottom, float top,
            List<(float A, float B)> low, List<(float A, float B)> high)
        {
            float nMin = horizontal ? box.MinZ : box.MinX, nMax = horizontal ? box.MaxZ : box.MaxX;
            if (line < nMin - Tolerance || line > nMax + Tolerance) return;
            if (box.MinY > bottom + Tolerance || box.MaxY < top - Tolerance) return;
            float a = horizontal ? box.MinX : box.MinZ, b = horizontal ? box.MaxX : box.MaxZ;
            low?.Add((a, b));
            high?.Add((a, b));
        }

        private static List<(float A, float B)> Uncovered(List<(float A, float B)> covered, float from, float to)
        {
            covered.Sort((x, y) => x.A.CompareTo(y.A));
            var gaps = new List<(float A, float B)>();
            float cursor = from;
            foreach (var c in covered)
            {
                if (c.B <= cursor) continue;
                if (c.A > cursor + Tolerance) gaps.Add((cursor, Math.Min(c.A, to)));
                cursor = Math.Max(cursor, c.B);
                if (cursor >= to) break;
            }
            if (cursor < to - Tolerance) gaps.Add((cursor, to));
            gaps.RemoveAll(g => g.B - g.A <= Tolerance);
            return gaps;
        }

        // ----- Floors, roof, grounds -----

        private static void CheckFloors(EstatePlan plan, CoverageReport report)
        {
            var floors = new List<PlanBox>();
            foreach (PlanBox piece in plan.Shell)
                if (piece.Kind == PlanPieceKind.Floor || piece.Kind == PlanPieceKind.Porch) floors.Add(piece);
            floors.RemoveAll(b => Math.Abs(b.MaxY) >= Tolerance);
            for (int i = 0; i < plan.Rooms.Length; i++)
            {
                string gap = Uncovered(plan.Rooms[i], floors);
                if (gap != null) report.Add(FloorGap, "seed " + plan.Seed + " room " + i + " floor open at " + gap);
            }
            string porchGap = Uncovered(plan.PorchRect, floors);
            if (porchGap != null) report.Add(FloorGap, "seed " + plan.Seed + " porch floor open at " + porchGap);
        }

        // Exact cover test: is the rect inside the union of the boxes' x/z footprints? Returns the first uncovered
        // patch, or null. The rect is cut into x slabs at every box edge; inside one slab each box either spans it
        // completely or not at all, so the slab is covered exactly when the z intervals of its spanning boxes are.
        // A slit wider than Tolerance (2 mm) anywhere is found; there is no sampling lattice to slip between.
        internal static string Uncovered(PlanRect rect, List<PlanBox> boxes)
        {
            var cuts = new List<float> { rect.X, rect.XMax };
            foreach (PlanBox b in boxes)
            {
                if (b.MaxX <= rect.X || b.MinX >= rect.XMax || b.MaxZ <= rect.Z || b.MinZ >= rect.ZMax) continue;
                if (b.MinX > rect.X) cuts.Add(b.MinX);
                if (b.MaxX < rect.XMax) cuts.Add(b.MaxX);
            }
            cuts.Sort();
            var spans = new List<(float A, float B)>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float x0 = cuts[i], x1 = cuts[i + 1];
                if (x1 - x0 <= 0f) continue;
                spans.Clear();
                foreach (PlanBox b in boxes)
                    if (b.MinX <= x0 + Tolerance && b.MaxX >= x1 - Tolerance) spans.Add((b.MinZ, b.MaxZ));
                List<(float A, float B)> gaps = Uncovered(spans, rect.Z, rect.ZMax);
                // A slab no wider than the tolerance is a seam between two boxes, not a hole.
                if (gaps.Count == 0 || x1 - x0 <= Tolerance) continue;
                return string.Format(CultureInfo.InvariantCulture, "x {0:F3}..{1:F3} z {2:F3}..{3:F3}",
                    x0, x1, gaps[0].A, gaps[0].B);
            }
            return null;
        }

        private static void CheckRoof(EstatePlan plan, CoverageReport report)
        {
            var roofs = new List<PlanBox>();
            var seated = new List<PlanBox>();
            foreach (PlanBox piece in plan.Envelope)
            {
                if (piece.Kind != PlanPieceKind.Roof) continue;
                roofs.Add(piece);
                // A slab only closes the house where it rests on the wall tops: any lift is an open band under it.
                if (Math.Abs(piece.MinY - EstatePlan.WallHeight) < Tolerance && piece.SizeY >= EstatePlan.RoofThickness - Tolerance)
                    seated.Add(piece);
                else
                    report.Add(RoofGap, string.Format(CultureInfo.InvariantCulture,
                        "seed {0} roof slab of room {1} spans y {2:F3}..{3:F3}, not seated on the {4:F2} m wall tops",
                        plan.Seed, piece.Room, piece.MinY, piece.MaxY, EstatePlan.WallHeight));
            }
            for (int i = 0; i < plan.Rooms.Length; i++)
            {
                string gap = Uncovered(plan.Rooms[i], seated);
                if (gap != null) report.Add(RoofGap, "seed " + plan.Seed + " room " + i + " is open to the sky at " + gap);
            }
            string porchGap = Uncovered(plan.PorchRect, seated);
            if (porchGap != null) report.Add(RoofGap, "seed " + plan.Seed + " porch is open to the sky at " + porchGap);
            for (int a = 0; a < roofs.Count; a++)
            for (int b = a + 1; b < roofs.Count; b++)
            {
                float ox = Math.Min(roofs[a].MaxX, roofs[b].MaxX) - Math.Max(roofs[a].MinX, roofs[b].MinX);
                float oz = Math.Min(roofs[a].MaxZ, roofs[b].MaxZ) - Math.Max(roofs[a].MinZ, roofs[b].MinZ);
                if (ox > Tolerance && oz > Tolerance && Math.Abs(roofs[a].MaxY - roofs[b].MaxY) < Tolerance)
                    report.Add(RoofOverlap, "seed " + plan.Seed + " roof slabs " + roofs[a].Room + "/" + roofs[b].Room + " are coplanar and overlap");
            }
        }

        private static void CheckNotches(EstatePlan plan, List<PlanBox> solids, CoverageReport report)
        {
            const float probe = EstatePlan.WallThickness * .25f;
            for (int xi = 0; xi < plan.Xs.Length; xi++)
            for (int zi = 0; zi < plan.Zs.Length; zi++)
            {
                float px = plan.Xs[xi], pz = plan.Zs[zi];
                for (int q = 0; q < 4; q++)
                {
                    float sx = (q & 1) == 0 ? -1f : 1f, sz = (q & 2) == 0 ? -1f : 1f;
                    float qx = px + sx * probe, qz = pz + sz * probe;
                    if (plan.Interior(qx, qz) || EstatePlan.Covered(solids, qx, qz)) continue;
                    if (!EstatePlan.Covered(solids, px + sx * probe, pz - sz * probe) ||
                        !EstatePlan.Covered(solids, px - sx * probe, pz + sz * probe)) continue;
                    report.Add(ExteriorNotch, string.Format(CultureInfo.InvariantCulture,
                        "seed {0} corner ({1:F2}, {2:F2})", plan.Seed, px, pz));
                }
            }
        }

        private static void CheckGround(EstatePlan plan, CoverageReport report)
        {
            PlanBox? ground = null;
            foreach (PlanBox piece in plan.Envelope)
                if (piece.Kind == PlanPieceKind.Ground) ground = piece;
            if (ground == null) { report.Add(GroundMissing, "seed " + plan.Seed + ": the house floats in the fog"); return; }
            PlanBox g = ground.Value;
            PlanRect annex = plan.AnnexFootprint();
            float margin = 20f;
            bool covers = g.MinX <= Math.Min(plan.Footprint.X, annex.X) - margin && g.MaxX >= Math.Max(plan.Footprint.XMax, annex.XMax) + margin &&
                g.MinZ <= Math.Min(plan.Footprint.Z, annex.Z) - margin && g.MaxZ >= Math.Max(plan.Footprint.ZMax, annex.ZMax) + margin;
            if (!covers) report.Add(GroundMissing, "seed " + plan.Seed + ": grounds do not reach 20 m past the house");
            if (g.MaxY >= -Tolerance || g.MaxY < -.1f)
                report.Add(GroundMissing, "seed " + plan.Seed + ": grounds top must sit just under the floor tops");
        }

        // The porch's three outer edges (west, south, east) must each be closed by rails at least 0.95 m high
        // standing on the porch within 0.25 m of the edge. A gap of 0.5 m lets the 0.58 m player capsule through.
        private static void CheckPorchRails(EstatePlan plan, CoverageReport report)
        {
            PlanRect porch = plan.PorchRect;
            const float band = .25f, minTop = .95f, passable = .5f;
            var covered = new List<(float A, float B)>();
            for (int edge = 0; edge < 3; edge++)
            {
                bool alongX = edge == 1;
                float line = edge == 0 ? porch.X : edge == 1 ? porch.Z : porch.XMax;
                float inward = edge == 2 ? -1f : 1f;
                covered.Clear();
                foreach (PlanBox rail in plan.PorchRails)
                {
                    float nMin = alongX ? rail.MinZ : rail.MinX, nMax = alongX ? rail.MaxZ : rail.MaxX;
                    float bandMin = inward > 0f ? line - Tolerance : line - band, bandMax = inward > 0f ? line + band : line + Tolerance;
                    if (nMax < bandMin || nMin > bandMax || rail.MinY > .1f || rail.MaxY < minTop) continue;
                    covered.Add(alongX ? (rail.MinX, rail.MaxX) : (rail.MinZ, rail.MaxZ));
                }
                foreach (var gap in Uncovered(covered, alongX ? porch.X : porch.Z, alongX ? porch.XMax : porch.ZMax))
                    if (gap.B - gap.A >= passable)
                        report.Add(PorchOpenSide, string.Format(CultureInfo.InvariantCulture,
                            "seed {0} porch {1} edge open over {2:F2}..{3:F2}", plan.Seed, edge == 0 ? "west" : edge == 1 ? "south" : "east",
                            gap.A, gap.B));
            }
        }

        // ----- Annex: placement, deck continuity, enclosure, slope -----

        private static void CheckAnnex(EstatePlan plan, CoverageReport report)
        {
            if (plan.AnnexRoom < 0) return;
            PlanRect annex = plan.AnnexFootprint();
            float half = EstatePlan.WallThickness * .5f;
            for (int i = 0; i < plan.Rooms.Length; i++)
                if (Overlap(annex, plan.Rooms[i], half))
                    report.Add(AnnexOverlap, "seed " + plan.Seed + " annex crosses room " + i);
            if (Overlap(annex, plan.PorchRect, half)) report.Add(AnnexOverlap, "seed " + plan.Seed + " annex crosses the porch");
            if (AnnexPlan.StairAngle > 35f) report.Add(AnnexSlope, "stair is steeper than 35 degrees");
            if (AnnexFindings == null) AnnexFindings = InspectAnnex(AnnexPlan.Parts());
            foreach (var finding in AnnexFindings) report.Add(finding.Category, "seed " + plan.Seed + " " + finding.Detail);
        }

        private static bool Overlap(PlanRect a, PlanRect b, float inset) =>
            Math.Min(a.XMax, b.XMax) - Math.Max(a.X, b.X) > inset && Math.Min(a.ZMax, b.ZMax) - Math.Max(a.Z, b.Z) > inset;

        private static List<(string Category, string Detail)> AnnexFindings;

        // The annex is identical in its own frame for every seed, so inspect it once.
        internal static List<(string Category, string Detail)> InspectAnnex(List<AnnexPlan.Part> parts)
        {
            var findings = new List<(string Category, string Detail)>();
            // Walk surface: landing deck, ramp, then the upper decks must chain without a gap.
            float reach = 0f;
            float[][] spans =
            {
                new[] { 0f, AnnexPlan.StairStart + .035f },
                new[] { AnnexPlan.StairStart, AnnexPlan.StairEnd },
                new[] { AnnexPlan.StairEnd - .035f, AnnexPlan.BalconyEnd },
                new[] { AnnexPlan.BalconyEnd, AnnexPlan.CorridorEnd },
                new[] { AnnexPlan.CorridorEnd, AnnexPlan.RoomEnd }
            };
            foreach (float[] span in spans)
            {
                if (span[0] > reach + Tolerance)
                    findings.Add((AnnexDeckGap, string.Format(CultureInfo.InvariantCulture, "walk surface gap {0:F3}..{1:F3}", reach, span[0])));
                reach = Math.Max(reach, span[1]);
            }
            // Perimeter of the walkable route; each must be closed by a parapet or wall at least 0.95 m high.
            const float stairHalf = AnnexPlan.StairWidth * .5f, balconyHalf = AnnexPlan.BalconyWidth * .5f;
            const float corridorHalf = AnnexPlan.CorridorWidth * .5f, roomHalf = AnnexPlan.RoomWidth * .5f;
            for (int side = -1; side <= 1; side += 2)
            {
                Perimeter(parts, side * stairHalf, .1f, side * stairHalf, AnnexPlan.StairEnd, findings, "stair side " + side);
                Perimeter(parts, side * balconyHalf, AnnexPlan.StairEnd, side * balconyHalf, AnnexPlan.BalconyEnd, findings, "balcony side " + side);
                Perimeter(parts, side * stairHalf, AnnexPlan.StairEnd, side * balconyHalf, AnnexPlan.StairEnd, findings, "balcony stair edge " + side);
                Perimeter(parts, side * corridorHalf, AnnexPlan.BalconyEnd, side * balconyHalf, AnnexPlan.BalconyEnd, findings, "balcony far edge " + side);
                Perimeter(parts, side * corridorHalf, AnnexPlan.BalconyEnd, side * corridorHalf, AnnexPlan.CorridorEnd, findings, "corridor side " + side);
                Perimeter(parts, side * corridorHalf, AnnexPlan.CorridorEnd, side * roomHalf, AnnexPlan.CorridorEnd, findings, "room return " + side);
                Perimeter(parts, side * roomHalf, AnnexPlan.CorridorEnd, side * roomHalf, AnnexPlan.RoomEnd, findings, "room side " + side);
            }
            Perimeter(parts, -roomHalf, AnnexPlan.RoomEnd, roomHalf, AnnexPlan.RoomEnd, findings, "room end");
            return findings;
        }

        private static float WalkHeight(float z)
        {
            if (z <= AnnexPlan.StairStart) return 0f;
            if (z >= AnnexPlan.StairEnd) return AnnexPlan.UpperFloor;
            return AnnexPlan.UpperFloor * (z - AnnexPlan.StairStart) / (AnnexPlan.StairEnd - AnnexPlan.StairStart);
        }

        private static void Perimeter(List<AnnexPlan.Part> parts, float x0, float z0, float x1, float z1,
            List<(string Category, string Detail)> findings, string label)
        {
            float length = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            int samples = Math.Max(2, (int)(length / .05f));
            float run = 0f, worst = 0f;
            for (int s = 0; s <= samples; s++)
            {
                float t = s / (float)samples;
                float x = x0 + (x1 - x0) * t, z = z0 + (z1 - z0) * t;
                // Probe a band just inside the edge: the guard rail may stand a little inboard of the deck lip.
                bool closed = false;
                float walk = WalkHeight(z);
                foreach (AnnexPlan.Part part in parts)
                {
                    if (part.Name != AnnexPlan.ParapetPiece && part.Name != AnnexPlan.WallPiece) continue;
                    if (Blocks(part, x, z, walk)) { closed = true; break; }
                }
                run = closed ? 0f : run + length / samples;
                worst = Math.Max(worst, run);
            }
            // A 0.6 m capsule cannot pass a gap narrower than 0.5 m; smaller seams are reported but harmless.
            if (worst >= .5f)
                findings.Add((AnnexOpenSide, string.Format(CultureInfo.InvariantCulture, "{0}: {1:F2} m open", label, worst)));
        }

        private static bool Blocks(AnnexPlan.Part part, float x, float z, float walk)
        {
            const float band = .2f;
            float hx = part.SizeX * .5f;
            if (x < part.X - hx - band || x > part.X + hx + band) return false;
            double pitch = -part.Pitch * Math.PI / 180.0;
            float cos = (float)Math.Cos(pitch), sin = (float)Math.Sin(pitch);
            // Length runs along local Z tilted upward by the pitch.
            float along = (z - part.Z) / Math.Max(.0001f, cos);
            if (Math.Abs(along) > part.SizeZ * .5f + band) return false;
            float centreY = part.Y + along * sin;
            float halfY = part.SizeY * .5f / Math.Max(.0001f, cos);
            if (Math.Abs(part.Pitch) < .001f) halfY = part.SizeY * .5f;
            return centreY - halfY <= walk + .1f && centreY + halfY >= walk + .95f;
        }

        // ----- Furniture and story tableaux -----

        private static void CheckFootprints(EstatePlan plan, List<WallFootprint> furniture, List<WallFootprint> stories,
            List<(int Room, float X, float Z)> approaches, bool storyCollision, CoverageReport report)
        {
            for (int a = 0; a < stories.Count; a++)
            {
                PlanRect sa = plan.FootprintRect(stories[a]);
                foreach (WallFootprint f in furniture)
                    if (f.Room == stories[a].Room && Overlap(sa, plan.FootprintRect(f), .01f))
                        report.Add(StoryOverlap, "seed " + plan.Seed + " " + stories[a].Label + " overlaps the " + f.Label + " in room " + f.Room);
                for (int b = a + 1; b < stories.Count; b++)
                    if (stories[a].Label != stories[b].Label && Overlap(sa, plan.FootprintRect(stories[b]), .01f))
                        report.Add(StoryOverlap, "seed " + plan.Seed + " " + stories[a].Label + " overlaps " + stories[b].Label);
                foreach (var approach in approaches)
                    if (approach.Room == stories[a].Room && Inside(sa, approach.X, approach.Z, PlayerRadius))
                        report.Add(ApproachBlocked, "seed " + plan.Seed + " " + stories[a].Label + " covers the study approach");
            }
            if (!storyCollision)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (WallFootprint s in stories)
                    if (seen.Add(s.Label))
                        report.Add(FurnitureClipThrough, "seed " + plan.Seed + " " + s.Label + " in room " + s.Room + " can be walked and seen through");
            }
        }

        private static bool Inside(PlanRect r, float x, float z, float radius) =>
            x > r.X - radius && x < r.XMax + radius && z > r.Z - radius && z < r.ZMax + radius;

        // ----- Raster traversal -----

        private const byte Open = 1, Reached = 2;

        private static void CheckTraversal(EstatePlan plan, List<PlanBox> solids, List<PlanRect> blockers,
            List<(int Room, float X, float Z)> approaches, CoverageReport report)
        {
            // Walkable floor: rooms, porch and the annex landing outside the annex door.
            var floors = new List<PlanRect>(plan.Rooms);
            floors.Add(plan.PorchRect);
            plan.AnnexToPlan(-AnnexPlan.StairWidth * .5f, 0f, out float lx0, out float lz0);
            plan.AnnexToPlan(AnnexPlan.StairWidth * .5f, AnnexPlan.StairStart, out float lx1, out float lz1);
            PlanRect landing = PlanRect.MinMax(Math.Min(lx0, lx1), Math.Min(lz0, lz1), Math.Max(lx0, lx1), Math.Max(lz0, lz1));
            floors.Add(landing);
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (PlanRect f in floors)
            {
                minX = Math.Min(minX, f.X); minZ = Math.Min(minZ, f.Z);
                maxX = Math.Max(maxX, f.XMax); maxZ = Math.Max(maxZ, f.ZMax);
            }
            int w = (int)Math.Ceiling((maxX - minX) / RasterCell) + 1, h = (int)Math.Ceiling((maxZ - minZ) / RasterCell) + 1;
            var floor = new byte[w * h];
            foreach (PlanRect f in floors)
            {
                // Cell centres inside the half-open rect [X, XMax) x [Z, ZMax).
                int x0 = Math.Max(0, (int)Math.Ceiling((f.X - minX) / RasterCell - .5f));
                int x1 = Math.Min(w - 1, (int)Math.Ceiling((f.XMax - minX) / RasterCell - .5f) - 1);
                int z0 = Math.Max(0, (int)Math.Ceiling((f.Z - minZ) / RasterCell - .5f));
                int z1 = Math.Min(h - 1, (int)Math.Ceiling((f.ZMax - minZ) / RasterCell - .5f) - 1);
                for (int ix = x0; ix <= x1; ix++)
                for (int iz = z0; iz <= z1; iz++) floor[ix * h + iz] = Open;
            }
            // The porch rails (from the plan, as built) and the landing parapets bound the open floor edges;
            // everything outside is void. CheckPorchRails proves the rails close the porch.
            foreach (PlanBox s in solids) blockers.Add(PlanRect.MinMax(s.MinX, s.MinZ, s.MaxX, s.MaxZ));
            foreach (PlanBox rail in plan.PorchRails) blockers.Add(PlanRect.MinMax(rail.MinX, rail.MinZ, rail.MaxX, rail.MaxZ));

            var raster = new byte[floor.Length];
            var queue = new int[floor.Length];
            Array.Copy(floor, raster, floor.Length);
            Traverse(plan, blockers, approaches, PlayerRadius, "player", report, raster, queue, w, h, minX, minZ);
            Array.Copy(floor, raster, floor.Length);
            Traverse(plan, blockers, null, AgentRadius, "guard", report, raster, queue, w, h, minX, minZ);
        }

        private static void Traverse(EstatePlan plan, List<PlanRect> blockers,
            List<(int Room, float X, float Z)> approaches, float radius, string who, CoverageReport report,
            byte[] raster, int[] queue, int w, int h, float minX, float minZ)
        {
            foreach (PlanRect o in blockers) Erode(raster, w, h, minX, minZ, o, radius);
            // Cells outside the floors were never open, so the void bounds the walk without extra work.
            int start = Nearest(raster, w, h, minX, minZ, 0f, -EstatePlan.CellSize);
            if (start < 0) { report.Add(RoomUnreachable, "seed " + plan.Seed + " " + who + ": no free floor at the exit"); return; }
            int head = 0, tail = 0;
            Enqueue(raster, queue, start, ref tail);
            int lastColumn = (w - 1) * h;
            while (head < tail)
            {
                int c = queue[head++];
                int z = c % h;
                if (z < h - 1) Enqueue(raster, queue, c + 1, ref tail);
                if (c < lastColumn) Enqueue(raster, queue, c + h, ref tail);
                if (z > 0) Enqueue(raster, queue, c - 1, ref tail);
                if (c >= h) Enqueue(raster, queue, c - h, ref tail);
            }

            for (int i = 0; i < plan.Rooms.Length; i++)
                if (!AnyReached(raster, w, h, minX, minZ, plan.Rooms[i]))
                    report.Add(RoomUnreachable, "seed " + plan.Seed + " " + who + " cannot reach room " + i);
            for (int i = 0; i < plan.Cells.Length; i++)
            for (int dir = 0; dir < 2; dir++)
            {
                PlanDoor door = plan.Door(i, dir);
                if (!door.Exists || plan.IsAnnexEntrance(i, dir)) continue;
                if (!PointReached(raster, w, h, minX, minZ, door.X, door.Z, .25f))
                    report.Add(DoorUnreachable, "seed " + plan.Seed + " " + who + " cannot pass door " + i + "/" + dir);
            }
            PlanDoor annexDoor = plan.Door(plan.AnnexRoom, plan.AnnexWall);
            plan.AnnexToPlan(0f, AnnexPlan.StairStart * .5f, out float ax, out float az);
            if (!PointReached(raster, w, h, minX, minZ, annexDoor.X, annexDoor.Z, .25f) ||
                !PointReached(raster, w, h, minX, minZ, ax, az, .3f))
                report.Add(AnnexUnreachable, "seed " + plan.Seed + " " + who + " cannot reach the annex landing");
            if (approaches != null)
                foreach (var approach in approaches)
                    if (!PointReached(raster, w, h, minX, minZ, approach.X, approach.Z, .2f))
                        report.Add(ApproachBlocked, "seed " + plan.Seed + " " + who + " cannot reach the study approach in room " + approach.Room);
        }

        private static void Enqueue(byte[] raster, int[] queue, int cell, ref int tail)
        {
            if (raster[cell] != Open) return;
            raster[cell] = Reached;
            queue[tail++] = cell;
        }

        private static void Erode(byte[] raster, int w, int h, float minX, float minZ, PlanRect o, float radius)
        {
            int x0 = Math.Max(0, (int)Math.Floor((o.X - radius - minX) / RasterCell));
            int x1 = Math.Min(w - 1, (int)Math.Ceiling((o.XMax + radius - minX) / RasterCell));
            int z0 = Math.Max(0, (int)Math.Floor((o.Z - radius - minZ) / RasterCell));
            int z1 = Math.Min(h - 1, (int)Math.Ceiling((o.ZMax + radius - minZ) / RasterCell));
            float r2 = radius * radius;
            for (int ix = x0; ix <= x1; ix++)
            {
                float x = minX + (ix + .5f) * RasterCell;
                float dx = Math.Max(0f, Math.Max(o.X - x, x - o.XMax));
                int row = ix * h;
                for (int iz = z0; iz <= z1; iz++)
                {
                    float z = minZ + (iz + .5f) * RasterCell;
                    float dz = Math.Max(0f, Math.Max(o.Z - z, z - o.ZMax));
                    if (dx * dx + dz * dz < r2) raster[row + iz] = 0;
                }
            }
        }

        private static int Nearest(byte[] raster, int w, int h, float minX, float minZ, float x, float z)
        {
            int cx = (int)((x - minX) / RasterCell), cz = (int)((z - minZ) / RasterCell);
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int ix = Math.Max(0, cx - 10); ix <= Math.Min(w - 1, cx + 10); ix++)
            for (int iz = Math.Max(0, cz - 10); iz <= Math.Min(h - 1, cz + 10); iz++)
            {
                if (raster[ix * h + iz] != Open) continue;
                float dx = minX + (ix + .5f) * RasterCell - x, dz = minZ + (iz + .5f) * RasterCell - z;
                float d = dx * dx + dz * dz;
                if (d < bestDistance) { bestDistance = d; best = ix * h + iz; }
            }
            return best;
        }

        private static bool AnyReached(byte[] raster, int w, int h, float minX, float minZ, PlanRect r)
        {
            int x0 = Math.Max(0, (int)((r.X - minX) / RasterCell)), x1 = Math.Min(w - 1, (int)((r.XMax - minX) / RasterCell));
            int z0 = Math.Max(0, (int)((r.Z - minZ) / RasterCell)), z1 = Math.Min(h - 1, (int)((r.ZMax - minZ) / RasterCell));
            for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
                if (raster[ix * h + iz] == Reached) return true;
            return false;
        }

        private static bool PointReached(byte[] raster, int w, int h, float minX, float minZ, float x, float z, float within) =>
            AnyReached(raster, w, h, minX, minZ, PlanRect.MinMax(x - within, z - within, x + within, z + within));

        // ----- Layout survey (topology and quality) -----

        public sealed class Survey
        {
            public string Topology;
            public int Rooms, Loops, DeadEnds, Junctions, MaxDepth, AnnexDepth, Galleries, NarrowRooms, LargeRooms;
            public int RoomsOnCycles, LootRooms, ResourceRooms, NestRooms, NestsNextToFoyer, DistinctProportions;
            public float AnnexRouteMetres, FarthestRouteMetres, MinRoomArea, MaxRoomArea;
            public bool AnnexOnCycle;
            public int PlannedLoot, PlannedResources, PlannedPatrols, PlannedEnemies, MinEnemyDepth, BestFourLoot, HideSpots;
            // Planned spawn points that a story proxy now covers; ModularLayout relocates them inside the room.
            public int SpawnsUnderStories;
        }

        public static Survey Measure(EstatePlan plan, GridSpawnPoint[] spawns)
        {
            int n = plan.Cells.Length;
            var survey = new Survey { Rooms = n, Topology = ModularGrid.TopologySignature(plan.Cells) };
            var adjacency = new List<int>[n];
            int edges = 0;
            for (int i = 0; i < n; i++)
            {
                adjacency[i] = new List<int>(4);
                for (int dir = 0; dir < 4; dir++)
                {
                    if ((plan.Cells[i].Openings & (1 << dir)) == 0) continue;
                    int j = plan.RoomAt(plan.Cells[i].X + Dx[dir], plan.Cells[i].Z + Dz[dir]);
                    if (j < 0) continue;
                    adjacency[i].Add(j);
                    if (j > i) edges++;
                }
                int degree = adjacency[i].Count;
                if (i > 0 && degree == 1) survey.DeadEnds++;
                if (degree >= 3) survey.Junctions++;
                if ((plan.Galleries[i] & 3) != 0)
                    for (int dir = 0; dir < 2; dir++)
                        if ((plan.Galleries[i] & (1 << dir)) != 0) survey.Galleries++;
                PlanRect r = plan.Rooms[i];
                float area = r.Width * r.Depth;
                survey.MinRoomArea = i == 0 ? area : Math.Min(survey.MinRoomArea, area);
                survey.MaxRoomArea = Math.Max(survey.MaxRoomArea, area);
                float shortSide = Math.Min(r.Width, r.Depth), longSide = Math.Max(r.Width, r.Depth);
                if (shortSide < 5f && longSide / shortSide >= 1.3f) survey.NarrowRooms++;
                if (area >= 50f) survey.LargeRooms++;
                if (plan.Cells[i].Role == GridRoomRole.EnemyNest)
                {
                    survey.NestRooms++;
                    if (adjacency[i].Contains(0)) survey.NestsNextToFoyer++;
                }
                if (plan.Cells[i].Role == GridRoomRole.ResourceCache) survey.ResourceRooms++;
            }
            var shapes = new HashSet<string>(StringComparer.Ordinal);
            foreach (PlanRect r in plan.Rooms)
                shapes.Add(r.Width.ToString("F2", CultureInfo.InvariantCulture) + "x" + r.Depth.ToString("F2", CultureInfo.InvariantCulture));
            survey.DistinctProportions = shapes.Count;
            survey.Loops = edges - n + 1;

            // Metric route lengths over door centres (Dijkstra on rooms, doors as waypoints).
            var depth = new int[n];
            var metres = new float[n];
            for (int i = 0; i < n; i++) { depth[i] = -1; metres[i] = float.MaxValue; }
            depth[0] = 0;
            metres[0] = Distance(0f, -EstatePlan.CellSize, plan.Door(0, 2).X, plan.Door(0, 2).Z) +
                Distance(plan.Door(0, 2).X, plan.Door(0, 2).Z, plan.Rooms[0].CenterX, plan.Rooms[0].CenterZ);
            var queue = new Queue<int>();
            queue.Enqueue(0);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int j in adjacency[i])
                    if (depth[j] < 0) { depth[j] = depth[i] + 1; queue.Enqueue(j); }
            }
            var done = new bool[n];
            for (int step = 0; step < n; step++)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                    if (!done[i] && (best < 0 || metres[i] < metres[best])) best = i;
                if (best < 0 || metres[best] == float.MaxValue) break;
                done[best] = true;
                for (int dir = 0; dir < 4; dir++)
                {
                    if ((plan.Cells[best].Openings & (1 << dir)) == 0) continue;
                    int j = plan.RoomAt(plan.Cells[best].X + Dx[dir], plan.Cells[best].Z + Dz[dir]);
                    if (j < 0) continue;
                    PlanDoor door = plan.Door(best, dir);
                    float via = metres[best] + Distance(plan.Rooms[best].CenterX, plan.Rooms[best].CenterZ, door.X, door.Z) +
                        Distance(door.X, door.Z, plan.Rooms[j].CenterX, plan.Rooms[j].CenterZ);
                    if (via < metres[j]) metres[j] = via;
                }
            }
            for (int i = 0; i < n; i++)
            {
                survey.MaxDepth = Math.Max(survey.MaxDepth, depth[i]);
                if (metres[i] < float.MaxValue) survey.FarthestRouteMetres = Math.Max(survey.FarthestRouteMetres, metres[i]);
            }
            survey.AnnexDepth = depth[plan.AnnexRoom];
            PlanDoor annexDoor = plan.Door(plan.AnnexRoom, plan.AnnexWall);
            survey.AnnexRouteMetres = metres[plan.AnnexRoom] + Distance(plan.Rooms[plan.AnnexRoom].CenterX,
                plan.Rooms[plan.AnnexRoom].CenterZ, annexDoor.X, annexDoor.Z) + AnnexPlan.StairLength +
                (AnnexPlan.RoomEnd - AnnexPlan.StairEnd) * .5f;

            // Rooms in the foyer's 2-edge-connected component have a second, independent way back.
            bool[] cyclic = OnCycles(adjacency);
            for (int i = 0; i < n; i++) if (cyclic[i]) survey.RoomsOnCycles++;
            survey.AnnexOnCycle = cyclic[plan.AnnexRoom];
            if (spawns != null)
            {
                var loot = new HashSet<int>();
                var values = new List<int>();
                survey.MinEnemyDepth = int.MaxValue;
                foreach (GridSpawnPoint p in spawns)
                {
                    if (p.Kind == GridSpawnKind.Loot)
                    {
                        loot.Add(p.RoomIndex);
                        survey.PlannedLoot++;
                        values.Add(ExpeditionRules.LootValue(p.RoomDepth));
                    }
                    else if (p.Kind == GridSpawnKind.Resource) survey.PlannedResources++;
                    else if (p.Kind == GridSpawnKind.Patrol) survey.PlannedPatrols++;
                    else
                    {
                        survey.PlannedEnemies++;
                        survey.MinEnemyDepth = Math.Min(survey.MinEnemyDepth, p.RoomDepth);
                    }
                }
                if (survey.MinEnemyDepth == int.MaxValue) survey.MinEnemyDepth = -1;
                var storyRects = new List<PlanRect>();
                foreach (StoryPlacement story in plan.Stories())
                    for (int part = 0; part < EstatePlan.StorySolidCount(story.Story); part++)
                        storyRects.Add(plan.FootprintRect(EstatePlan.StorySolid(story, part)));
                foreach (GridSpawnPoint p in spawns)
                {
                    PlanRect room = plan.Rooms[p.RoomIndex];
                    float x = room.CenterX + p.LocalX * room.Width, z = room.CenterZ + p.LocalZ * room.Depth;
                    foreach (PlanRect r in storyRects)
                        if (Inside(r, x, z, PlayerRadius)) { survey.SpawnsUnderStories++; break; }
                }
                survey.LootRooms = loot.Count;
                values.Sort();
                values.Reverse();
                for (int i = 0; i < Math.Min(4, values.Count); i++) survey.BestFourLoot += values[i];
                // Every loot room with a closed wall gets an under-desk hide, plus the annex study.
                var closed = new List<int>(4);
                foreach (int room in loot)
                {
                    plan.CollectClosedWalls(room, closed);
                    if (closed.Count > 0) survey.HideSpots++;
                }
                survey.HideSpots++;
            }
            return survey;
        }

        private static float Distance(float ax, float az, float bx, float bz) =>
            (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        // Rooms that lie on some cycle (not separated from the rest by a single bridge on every route).
        private static bool[] OnCycles(List<int>[] adjacency)
        {
            int n = adjacency.Length, time = 0;
            var order = new int[n];
            var low = new int[n];
            var parent = new int[n];
            var cyclic = new bool[n];
            for (int i = 0; i < n; i++) { order[i] = -1; parent[i] = -1; }
            var bridges = new HashSet<long>();
            var stack = new Stack<(int Node, int Next)>();
            for (int root = 0; root < n; root++)
            {
                if (order[root] >= 0) continue;
                stack.Push((root, 0));
                order[root] = low[root] = time++;
                while (stack.Count > 0)
                {
                    var top = stack.Pop();
                    int u = top.Node;
                    if (top.Next < adjacency[u].Count)
                    {
                        stack.Push((u, top.Next + 1));
                        int v = adjacency[u][top.Next];
                        if (order[v] < 0)
                        {
                            parent[v] = u;
                            order[v] = low[v] = time++;
                            stack.Push((v, 0));
                        }
                        else if (v != parent[u]) low[u] = Math.Min(low[u], order[v]);
                    }
                    else if (parent[u] >= 0)
                    {
                        int p = parent[u];
                        low[p] = Math.Min(low[p], low[u]);
                        if (low[u] > order[p]) bridges.Add(((long)Math.Min(u, p) << 32) | (uint)Math.Max(u, p));
                    }
                }
            }
            for (int u = 0; u < n; u++)
                foreach (int v in adjacency[u])
                    if (!bridges.Contains(((long)Math.Min(u, v) << 32) | (uint)Math.Max(u, v))) cyclic[u] = true;
            return cyclic;
        }

        public static string Describe(CoverageReport report)
        {
            var text = new StringBuilder();
            var keys = new List<string>(report.Counts.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
                text.Append(key).Append('=').Append(report.Counts[key].ToString(CultureInfo.InvariantCulture)).Append(' ');
            return text.ToString().TrimEnd();
        }
    }
}
