using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    public struct StackDropTarget
    {
        public int partIndex;
        public float targetY;
    }

    // Pure C# 5 simultaneous multi-layer stack collapse solver with strictly downward clamping.
    public static class Phase3StackSolver
    {
        sealed class SolverScratch
        {
            public readonly List<int> candidates = new List<int>(256);
            public readonly List<Vec3> singleOrigin = new List<Vec3>(1);
            public int[] seenStamp = new int[0];
            public int[] unsupportedStamp = new int[0];
            public float[] settledTopY = new float[0];
            public int stampCounter;

            public void EnsureCapacity(int partCount)
            {
                if (seenStamp.Length >= partCount) return;
                int cap = Math.Max(partCount, seenStamp.Length == 0 ? 1024 : seenStamp.Length * 2);
                seenStamp = new int[cap];
                unsupportedStamp = new int[cap];
                settledTopY = new float[cap];
            }
        }

        [ThreadStatic]
        static SolverScratch tlsScratch;

        static SolverScratch GetScratch(int partCount)
        {
            SolverScratch s = tlsScratch;
            if (s == null)
            {
                s = new SolverScratch();
                tlsScratch = s;
            }
            s.EnsureCapacity(partCount);
            return s;
        }

        static PartFootprint GetFootprintFor(Phase3PropPlacement[] placements, int index)
        {
            if (placements != null && index >= 0 && index < placements.Length)
            {
                Phase3PropPlacement pl = placements[index];
                return Phase3WorldCatalog.GetFootprint(pl.prefabKind, pl.scale);
            }
            return new PartFootprint { radiusXZ = 0.65f, height = 1.0f };
        }

        // In-place insertion sort on small-to-medium candidate lists (zero GC allocation).
        static void SortCandidatesByYAscending(List<int> candidates, List<Phase3PartState> parts)
        {
            int n = candidates.Count;
            for (int i = 1; i < n; i++)
            {
                int key = candidates[i];
                float keyY = parts[key].position.y;
                int j = i - 1;
                while (j >= 0)
                {
                    int other = candidates[j];
                    float otherY = parts[other].position.y;
                    if (otherY < keyY || (otherY == keyY && other <= key)) break;
                    candidates[j + 1] = other;
                    j--;
                }
                candidates[j + 1] = key;
            }
        }

        public static void ComputeUnsupportedDrops(
            List<Phase3PartState> parts,
            Phase3PropPlacement[] placements,
            Phase3PartGrid grid,
            Vec3 brokenOrMovedPos,
            bool[] isAlreadyFalling,
            List<StackDropTarget> outDrops)
        {
            if (outDrops == null) return;
            outDrops.Clear();
            if (parts == null || grid == null || parts.Count == 0) return;

            SolverScratch s = GetScratch(parts.Count);
            s.singleOrigin.Clear();
            s.singleOrigin.Add(brokenOrMovedPos);
            ComputeUnsupportedDropsInternal(parts, placements, grid, s.singleOrigin, isAlreadyFalling, null, outDrops, s);
        }

        public static void ComputeUnsupportedDrops(
            List<Phase3PartState> parts,
            Phase3PropPlacement[] placements,
            Phase3PartGrid grid,
            List<Vec3> brokenOrMovedPositions,
            bool[] isAlreadyFalling,
            List<StackDropTarget> outDrops)
        {
            ComputeUnsupportedDrops(parts, placements, grid, brokenOrMovedPositions, isAlreadyFalling, null, outDrops);
        }

        public static void ComputeUnsupportedDrops(
            List<Phase3PartState> parts,
            Phase3PropPlacement[] placements,
            Phase3PartGrid grid,
            List<Vec3> brokenOrMovedPositions,
            bool[] isAlreadyFalling,
            float[] activeFallTargets,
            List<StackDropTarget> outDrops)
        {
            if (outDrops == null) return;
            outDrops.Clear();
            if (parts == null || grid == null || parts.Count == 0 ||
                brokenOrMovedPositions == null || brokenOrMovedPositions.Count == 0)
                return;

            SolverScratch s = GetScratch(parts.Count);
            ComputeUnsupportedDropsInternal(parts, placements, grid, brokenOrMovedPositions, isAlreadyFalling, activeFallTargets, outDrops, s);
        }

        static void ComputeUnsupportedDropsInternal(
            List<Phase3PartState> parts,
            Phase3PropPlacement[] placements,
            Phase3PartGrid grid,
            List<Vec3> brokenOrMovedPositions,
            bool[] isAlreadyFalling,
            float[] activeFallTargets,
            List<StackDropTarget> outDrops,
            SolverScratch scratch)
        {
            int curStamp = ++scratch.stampCounter;
            if (curStamp == int.MaxValue)
            {
                Array.Clear(scratch.seenStamp, 0, scratch.seenStamp.Length);
                Array.Clear(scratch.unsupportedStamp, 0, scratch.unsupportedStamp.Length);
                curStamp = scratch.stampCounter = 1;
            }

            List<int> candidates = scratch.candidates;
            candidates.Clear();

            for (int o = 0; o < brokenOrMovedPositions.Count; o++)
            {
                Vec3 origin = brokenOrMovedPositions[o];
                int qCount = grid.Query(origin, 3.2f, false);
                for (int j = 0; j < qCount; j++)
                {
                    int idx = grid.matches[j];
                    if (scratch.seenStamp[idx] == curStamp) continue;
                    Phase3PartState p = parts[idx];
                    if (p == null || p.hp <= 0f || p.isTitanPart || p.isTitanCore) continue;
                    if (isAlreadyFalling != null && isAlreadyFalling[idx]) continue;
                    float dx = p.position.x - origin.x;
                    float dz = p.position.z - origin.z;
                    if (dx * dx + dz * dz > 3.2f * 3.2f) continue;
                    if (p.position.y < origin.y - 0.15f) continue;

                    scratch.seenStamp[idx] = curStamp;
                    candidates.Add(idx);
                }
            }

            if (candidates.Count == 0) return;
            SortCandidatesByYAscending(candidates, parts);

            for (int c = 0; c < candidates.Count; c++)
            {
                int idx = candidates[c];
                Phase3PartState p = parts[idx];
                float groundY = Phase3WorldCatalog.GetGroundSupportY(p.position.x, p.position.z, p.position.y);
                if (p.position.y <= groundY + 0.08f) continue;

                PartFootprint fpP = GetFootprintFor(placements, idx);
                bool supported = false;
                float highestValidSupportTopY = groundY;

                int qCount = grid.Query(p.position, 4.5f, false);
                for (int j = 0; j < qCount; j++)
                {
                    int sIdx = grid.matches[j];
                    if (sIdx == idx) continue;
                    Phase3PartState sup = parts[sIdx];
                    if (sup == null || sup.hp <= 0f || sup.isTitanPart || sup.isTitanCore) continue;
                    if (sup.position.y >= p.position.y - 0.12f) continue;

                    PartFootprint fpS = GetFootprintFor(placements, sIdx);
                    float dx = p.position.x - sup.position.x;
                    float dz = p.position.z - sup.position.z;
                    float maxDist = fpS.radiusXZ + fpP.radiusXZ * 0.45f;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > maxDist * maxDist) continue;

                    if (scratch.unsupportedStamp[sIdx] == curStamp)
                    {
                        float uTop = scratch.settledTopY[sIdx];
                        if (uTop <= p.position.y + 0.05f && uTop > highestValidSupportTopY)
                            highestValidSupportTopY = uTop;
                        continue;
                    }

                    if (isAlreadyFalling != null && isAlreadyFalling[sIdx])
                    {
                        if (activeFallTargets != null)
                        {
                            float fTop = activeFallTargets[sIdx] + fpS.height;
                            if (fTop <= p.position.y + 0.05f && fTop > highestValidSupportTopY)
                                highestValidSupportTopY = fTop;
                        }
                        continue;
                    }

                    // Ignore taller/embedded base props whose top exceeds P.position.y,
                    // while preserving intact same-parent cluster bases in 1..16462.
                    float sTop = sup.position.y + fpS.height;
                    if (sTop > p.position.y + 0.05f)
                    {
                        if (sup.parentObjectId == p.parentObjectId && distSq <= 0.12f)
                        {
                            supported = true;
                            break;
                        }
                        continue;
                    }

                    if (sTop > highestValidSupportTopY) highestValidSupportTopY = sTop;
                    if (p.position.y <= sTop + 0.35f)
                    {
                        supported = true;
                        break;
                    }
                }

                if (supported) continue;

                // Strictly downward clamping: targetY <= p.position.y always!
                float targetY = Math.Min(p.position.y, Math.Max(groundY, highestValidSupportTopY));
                scratch.unsupportedStamp[idx] = curStamp;
                scratch.settledTopY[idx] = targetY + fpP.height;

                if (p.position.y - targetY > 0.01f)
                {
                    outDrops.Add(new StackDropTarget { partIndex = idx, targetY = targetY });
                }
            }
        }

        // Load-time sanity sweep: checks all alive non-Titan parts above ground + 0.35m,
        // preserving intact legacy 1..16462 clusters (including embedded same-parent bases) while dropping truly midair saved props.
        public static void ComputeLoadTimeDrops(
            List<Phase3PartState> parts,
            Phase3PropPlacement[] placements,
            Phase3PartGrid grid,
            List<StackDropTarget> outDrops)
        {
            if (outDrops == null) return;
            outDrops.Clear();
            if (parts == null || grid == null || parts.Count == 0) return;

            SolverScratch scratch = GetScratch(parts.Count);
            int curStamp = ++scratch.stampCounter;
            if (curStamp == int.MaxValue)
            {
                Array.Clear(scratch.seenStamp, 0, scratch.seenStamp.Length);
                Array.Clear(scratch.unsupportedStamp, 0, scratch.unsupportedStamp.Length);
                curStamp = scratch.stampCounter = 1;
            }

            List<int> elevated = scratch.candidates;
            elevated.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                Phase3PartState p = parts[i];
                if (p == null || p.hp <= 0f || p.isTitanPart || p.isTitanCore) continue;
                float groundY = Phase3WorldCatalog.GetGroundSupportY(p.position.x, p.position.z, p.position.y);
                if (p.position.y - groundY > 0.35f) elevated.Add(i);
            }

            if (elevated.Count == 0) return;
            SortCandidatesByYAscending(elevated, parts);

            for (int c = 0; c < elevated.Count; c++)
            {
                int idx = elevated[c];
                Phase3PartState p = parts[idx];
                float groundY = Phase3WorldCatalog.GetGroundSupportY(p.position.x, p.position.z, p.position.y);
                PartFootprint fpP = GetFootprintFor(placements, idx);
                bool supported = false;
                float highestValidSupportTopY = groundY;

                int qCount = grid.Query(p.position, 4.5f, false);
                for (int j = 0; j < qCount; j++)
                {
                    int sIdx = grid.matches[j];
                    if (sIdx == idx) continue;
                    Phase3PartState sup = parts[sIdx];
                    if (sup == null || sup.hp <= 0f || sup.isTitanPart || sup.isTitanCore) continue;
                    if (sup.position.y >= p.position.y - 0.12f) continue;

                    PartFootprint fpS = GetFootprintFor(placements, sIdx);
                    float dx = p.position.x - sup.position.x;
                    float dz = p.position.z - sup.position.z;
                    float maxDist = fpS.radiusXZ + fpP.radiusXZ * 0.45f;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > maxDist * maxDist) continue;

                    if (scratch.unsupportedStamp[sIdx] == curStamp)
                    {
                        float uTop = scratch.settledTopY[sIdx];
                        if (uTop <= p.position.y + 0.05f && uTop > highestValidSupportTopY)
                            highestValidSupportTopY = uTop;
                        continue;
                    }

                    float sTop = sup.position.y + fpS.height;
                    if (sTop > p.position.y + 0.05f)
                    {
                        // In legacy 1..16462 clusters, stacked tiers sit directly on the same-cluster base center
                        // even when the base prop (e.g. OilDrum, CarWreck, TransformerBank) is taller than 1.02 * baseScale.
                        if (sup.parentObjectId == p.parentObjectId && distSq <= 0.12f)
                        {
                            supported = true;
                            break;
                        }
                        continue;
                    }

                    if (sTop > highestValidSupportTopY) highestValidSupportTopY = sTop;
                    if (p.position.y <= sTop + 0.35f)
                    {
                        supported = true;
                        break;
                    }
                }

                if (supported) continue;

                float targetY = Math.Min(p.position.y, Math.Max(groundY, highestValidSupportTopY));
                if (p.position.y - targetY > 0.35f)
                {
                    scratch.unsupportedStamp[idx] = curStamp;
                    scratch.settledTopY[idx] = targetY + fpP.height;
                    outDrops.Add(new StackDropTarget { partIndex = idx, targetY = targetY });
                }
            }
        }
    }
}
