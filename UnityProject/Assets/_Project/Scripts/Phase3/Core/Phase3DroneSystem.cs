using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    // Pure C# 5 Phase 3 Hauler Drone Overhaul:
    // - 24-slot cargo bed with mid-sweep auto-compression when UsedSlots >= 18
    // - Fleet-scaled cruise speed (18/22/26/30 m/s, +35% with Swarm Overclock) & search radius (28/36/46/60m)
    // - Fast Hub return clamped to [3.5s, 12.0s]
    // - Multi-pile sweep protocol + active salvage assist beam targeting
    public static class Phase3DroneService
    {
        public const int DroneCargoCapacity = Phase3Catalog.Phase3DroneCargoCapacity; // 24
        public const float ArrivalRadius = 1.6f;
        public const float MinReturnSeconds = 3.5f;
        public const float MaxReturnSeconds = 12.0f;
        public const float SweepWaitTimeoutSeconds = 1.8f;
        public const float MaxCarryDistanceFromPlayer = 20.0f;
        public const int AutoCompressSlotThreshold = 18;
        public const int ReturnRawThreshold = 18;
        public const float AssistRangeToPlayer = 24.0f;
        public const float AssistTargetSearchRadius = 18.0f;

        static readonly float[] BaseCruiseSpeeds = { 18f, 22f, 26f, 30f };
        static readonly float[] BaseSearchRadii = { 28f, 36f, 46f, 60f };
        static readonly List<HaulerDroneState> scratchOrderedDrones = new List<HaulerDroneState>(4);

        static int ClampFleetCount(int ownedDrones)
        {
            if (ownedDrones <= 1) return 1;
            if (ownedDrones >= Phase3Catalog.MaxDrones) return Phase3Catalog.MaxDrones;
            return ownedDrones;
        }

        public static float GetCruiseSpeed(int ownedDrones, bool hasOverclockPerk)
        {
            float baseSpeed = BaseCruiseSpeeds[ClampFleetCount(ownedDrones) - 1];
            return hasOverclockPerk ? baseSpeed * 1.35f : baseSpeed;
        }

        public static float GetSearchRadius(int ownedDrones)
        {
            return BaseSearchRadii[ClampFleetCount(ownedDrones) - 1];
        }

        public static float ComputeReturnDuration(Vec3 pickupPos, Vec3 hubPos, int ownedDrones, bool hasOverclockPerk)
        {
            float speed = GetCruiseSpeed(ownedDrones, hasOverclockPerk);
            float dist = Vec3.Distance(pickupPos, hubPos);
            float duration = (dist * 2f) / speed;
            if (duration < MinReturnSeconds) return MinReturnSeconds;
            if (duration > MaxReturnSeconds) return MaxReturnSeconds;
            return duration;
        }

        public static float ComputeAssistDps(int ownedDrones, int highestToolLevel, bool hasOverclockPerk)
        {
            if (ownedDrones <= 0) return 0f;
            float toolScale = 1f + 0.35f * Math.Max(0, highestToolLevel - 1);
            return 12f * ownedDrones * toolScale * (hasOverclockPerk ? 1.35f : 1f);
        }

        public static bool IsAssistEligible(Phase3PartState part, int highestToolLevel)
        {
            return part != null && part.hp > 0f && !part.isLocked && !part.isTitanCore &&
                part.requiredToolLevel <= highestToolLevel;
        }

        public static int FindAssistTargetIndex(
            Vec3 playerPos,
            int aimedPartIndex,
            int highestToolLevel,
            List<Phase3PartState> parts,
            Phase3PartGrid grid)
        {
            if (parts == null || parts.Count == 0) return -1;

            if (aimedPartIndex >= 0 && aimedPartIndex < parts.Count &&
                IsAssistEligible(parts[aimedPartIndex], highestToolLevel))
            {
                return aimedPartIndex;
            }

            float maxSqr = AssistTargetSearchRadius * AssistTargetSearchRadius;
            int bestIdx = -1;
            float bestSqr = float.MaxValue;

            if (grid != null)
            {
                int count = grid.Query(playerPos, AssistTargetSearchRadius, false);
                for (int j = 0; j < count; j++)
                {
                    int idx = grid.matches[j];
                    Phase3PartState p = parts[idx];
                    if (!IsAssistEligible(p, highestToolLevel)) continue;
                    float sqr = Vec3.SqrDistance(playerPos, p.position);
                    if (sqr > maxSqr) continue;
                    if (sqr < bestSqr || (sqr == bestSqr && (bestIdx < 0 || idx < bestIdx)))
                    {
                        bestSqr = sqr;
                        bestIdx = idx;
                    }
                }
                return bestIdx;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                Phase3PartState p = parts[i];
                if (!IsAssistEligible(p, highestToolLevel)) continue;
                float sqr = Vec3.SqrDistance(playerPos, p.position);
                if (sqr > maxSqr) continue;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public static int RunSameFrameCollection(
            Vec3 playerPos,
            float playerPickupRadius,
            BatchInventory playerBag,
            bool vehicleCollectActive,
            Vec3 vehiclePos,
            float vehicleRadius,
            BatchInventory vehicleCargo,
            List<HaulerDroneState> drones,
            List<GroundPile2> piles,
            Vec3 hubPos,
            ref int nextBatchId,
            out int playerPicked,
            out int vehiclePicked,
            out int dronePicked)
        {
            return RunSameFrameCollection(
                playerPos, playerPickupRadius, playerBag,
                vehicleCollectActive, vehiclePos, vehicleRadius, vehicleCargo,
                drones, piles, hubPos, false,
                ref nextBatchId, out playerPicked, out vehiclePicked, out dronePicked);
        }

        public static int RunSameFrameCollection(
            Vec3 playerPos,
            float playerPickupRadius,
            BatchInventory playerBag,
            bool vehicleCollectActive,
            Vec3 vehiclePos,
            float vehicleRadius,
            BatchInventory vehicleCargo,
            List<HaulerDroneState> drones,
            List<GroundPile2> piles,
            Vec3 hubPos,
            bool hasOverclockPerk,
            ref int nextBatchId,
            out int playerPicked,
            out int vehiclePicked,
            out int dronePicked)
        {
            playerPicked = 0;
            vehiclePicked = 0;
            dronePicked = 0;

            if (piles == null) return 0;

            // 1. Player priority
            if (playerBag != null && playerBag.FreeSlots > 0)
            {
                playerPicked = CollectNear(playerPos, playerPickupRadius, playerBag, piles, ref nextBatchId);
            }

            // 2. Vehicle priority
            if (vehicleCollectActive && vehicleCargo != null && vehicleCargo.FreeSlots > 0)
            {
                vehiclePicked = CollectNear(vehiclePos, vehicleRadius, vehicleCargo, piles, ref nextBatchId);
            }

            // 3. Drones in ascending stable droneId order
            if (drones != null && drones.Count > 0)
            {
                int fleetCount = ClampFleetCount(drones.Count);
                float searchRadius = GetSearchRadius(fleetCount);

                scratchOrderedDrones.Clear();
                for (int i = 0; i < drones.Count; i++) scratchOrderedDrones.Add(drones[i]);
                if (scratchOrderedDrones.Count > 1)
                    SortDronesById(scratchOrderedDrones);

                for (int i = 0; i < scratchOrderedDrones.Count; i++)
                {
                    HaulerDroneState d = scratchOrderedDrones[i];
                    if (d == null || d.phase == DronePhase.Returning || d.cargo == null) continue;

                    GroundPile2 pile = FindTargetOrNearestPile(d, playerPos, searchRadius, piles);
                    if (pile == null)
                    {
                        if (d.cargo.TotalRawCount > 0)
                        {
                            if (d.cargo.FreeSlots == 0 || d.cargo.TotalRawCount >= ReturnRawThreshold ||
                                d.sweepWaitSeconds >= SweepWaitTimeoutSeconds ||
                                Vec3.Distance(d.position, playerPos) > MaxCarryDistanceFromPlayer)
                            {
                                TransitionToReturning(d, hubPos, fleetCount, hasOverclockPerk);
                            }
                            else
                            {
                                d.phase = DronePhase.Seeking;
                                d.targetPileId = 0;
                            }
                        }
                        else
                        {
                            d.phase = DronePhase.Idle;
                            d.targetPileId = 0;
                            d.sweepWaitSeconds = 0f;
                        }
                        continue;
                    }

                    d.targetPileId = pile.pileId;
                    d.phase = DronePhase.Seeking;

                    if (Vec3.Distance(d.position, pile.position) <= ArrivalRadius)
                    {
                        int moved = BatchTransferService.TryTransfer(pile.stock, d.cargo, ref nextBatchId);
                        if (pile.stock.TotalRawCount == 0) piles.Remove(pile);

                        if (moved > 0)
                        {
                            dronePicked += moved;
                            d.sweepWaitSeconds = 0f;
                            if (d.cargo.UsedSlots >= AutoCompressSlotThreshold)
                                CompressionService.CompressInventory(d.cargo, ref nextBatchId);

                            if (d.cargo.FreeSlots == 0 || d.cargo.TotalRawCount >= ReturnRawThreshold)
                            {
                                TransitionToReturning(d, hubPos, fleetCount, hasOverclockPerk);
                            }
                            else
                            {
                                GroundPile2 nextPile = FindTargetOrNearestPile(d, playerPos, searchRadius, piles);
                                if (nextPile != null)
                                {
                                    d.phase = DronePhase.Seeking;
                                    d.targetPileId = nextPile.pileId;
                                }
                                else if (Vec3.Distance(d.position, playerPos) > MaxCarryDistanceFromPlayer)
                                {
                                    TransitionToReturning(d, hubPos, fleetCount, hasOverclockPerk);
                                }
                                else
                                {
                                    d.phase = DronePhase.Seeking;
                                    d.targetPileId = 0;
                                }
                            }
                        }
                        else if (d.cargo.TotalRawCount > 0)
                        {
                            // Target pile couldn't fit remaining free slots -> return what we already carry
                            TransitionToReturning(d, hubPos, fleetCount, hasOverclockPerk);
                        }
                    }
                }
            }

            return playerPicked + vehiclePicked + dronePicked;
        }

        public static int TickDrones(
            List<HaulerDroneState> drones,
            float dt,
            Vec3 playerPos,
            Vec3 hubPos,
            List<GroundPile2> piles,
            Phase3Economy economy,
            int sortingPercent,
            bool hasOverclockPerk)
        {
            if (drones == null || drones.Count == 0 || dt <= 0f) return 0;

            int totalDelivered = 0;
            int fleetCount = ClampFleetCount(drones.Count);
            float speed = GetCruiseSpeed(fleetCount, hasOverclockPerk);
            float searchRadius = GetSearchRadius(fleetCount);

            scratchOrderedDrones.Clear();
            for (int i = 0; i < drones.Count; i++) scratchOrderedDrones.Add(drones[i]);
            if (scratchOrderedDrones.Count > 1)
                SortDronesById(scratchOrderedDrones);

            for (int i = 0; i < scratchOrderedDrones.Count; i++)
            {
                HaulerDroneState d = scratchOrderedDrones[i];
                if (d == null) continue;

                if (d.phase == DronePhase.Returning)
                {
                    d.sweepWaitSeconds = 0f;
                    d.returnRemainingSeconds = Math.Max(0f, d.returnRemainingSeconds - dt);
                    MoveToward(ref d.position, hubPos, speed * dt);
                    if (d.returnRemainingSeconds <= 0f)
                    {
                        d.position = hubPos;
                        if (d.cargo != null && d.cargo.TotalRawCount > 0 && economy != null)
                        {
                            totalDelivered += economy.SellInventory(d.cargo, sortingPercent);
                        }
                        d.phase = DronePhase.Idle;
                        d.targetPileId = 0;
                        d.sweepWaitSeconds = 0f;
                    }
                    continue;
                }

                GroundPile2 pile = FindTargetOrNearestPile(d, playerPos, searchRadius, piles);
                if (pile != null)
                {
                    d.phase = DronePhase.Seeking;
                    d.targetPileId = pile.pileId;
                    d.sweepWaitSeconds = 0f;
                    MoveToward(ref d.position, pile.position, speed * dt);
                }
                else if (d.cargo != null && d.cargo.TotalRawCount > 0)
                {
                    d.sweepWaitSeconds = Math.Min(5f, d.sweepWaitSeconds + dt);
                    if (d.cargo.FreeSlots == 0 || d.cargo.TotalRawCount >= ReturnRawThreshold ||
                        d.sweepWaitSeconds >= SweepWaitTimeoutSeconds ||
                        Vec3.Distance(d.position, playerPos) > MaxCarryDistanceFromPlayer)
                    {
                        TransitionToReturning(d, hubPos, fleetCount, hasOverclockPerk);
                    }
                    else
                    {
                        d.phase = DronePhase.Seeking;
                        d.targetPileId = 0;
                        Vec3 escort = new Vec3(
                            playerPos.x + (d.droneId % 2 == 0 ? 1.8f : -1.8f),
                            playerPos.y + 2.2f,
                            playerPos.z - 1.2f);
                        MoveToward(ref d.position, escort, speed * 0.65f * dt);
                    }
                }
                else
                {
                    d.phase = DronePhase.Idle;
                    d.targetPileId = 0;
                    d.sweepWaitSeconds = 0f;
                    Vec3 escort = new Vec3(
                        playerPos.x + (d.droneId % 2 == 0 ? 1.8f : -1.8f),
                        playerPos.y + 2.2f,
                        playerPos.z - 1.2f);
                    MoveToward(ref d.position, escort, speed * 0.7f * dt);
                }
            }

            return totalDelivered;
        }

        static void SortDronesById(List<HaulerDroneState> list)
        {
            int n = list.Count;
            for (int i = 1; i < n; i++)
            {
                HaulerDroneState key = list[i];
                int keyId = key != null ? key.droneId : int.MinValue;
                int j = i - 1;
                while (j >= 0)
                {
                    HaulerDroneState cur = list[j];
                    int curId = cur != null ? cur.droneId : int.MinValue;
                    if (curId <= keyId) break;
                    list[j + 1] = cur;
                    j--;
                }
                list[j + 1] = key;
            }
        }

        static void SortPilesById(List<GroundPile2> list)
        {
            int n = list.Count;
            for (int i = 1; i < n; i++)
            {
                GroundPile2 key = list[i];
                int keyId = key.pileId;
                int j = i - 1;
                while (j >= 0 && list[j].pileId > keyId)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = key;
            }
        }

        static void TransitionToReturning(HaulerDroneState d, Vec3 hubPos, int fleetCount, bool hasOverclockPerk)
        {
            d.phase = DronePhase.Returning;
            d.targetPileId = 0;
            d.sweepWaitSeconds = 0f;
            d.returnRemainingSeconds = ComputeReturnDuration(d.position, hubPos, fleetCount, hasOverclockPerk);
        }

        static int CollectNear(Vec3 origin, float radius, BatchInventory target, List<GroundPile2> piles, ref int nextBatchId)
        {
            if (piles.Count == 0) return 0;
            float sqrR = radius * radius;
            int total = 0;
            bool sorted = true;
            for (int k = 1; k < piles.Count; k++)
            {
                if (piles[k - 1].pileId > piles[k].pileId) { sorted = false; break; }
            }
            if (!sorted) SortPilesById(piles);

            for (int i = 0; i < piles.Count && target.FreeSlots > 0; )
            {
                GroundPile2 p = piles[i];
                if (Vec3.SqrDistance(origin, p.position) <= sqrR)
                {
                    total += BatchTransferService.TryTransfer(p.stock, target, ref nextBatchId);
                    if (p.stock.TotalRawCount == 0) { piles.RemoveAt(i); continue; }
                }
                i++;
            }
            return total;
        }

        static GroundPile2 FindTargetOrNearestPile(HaulerDroneState drone, Vec3 playerPos, float searchRadius, List<GroundPile2> piles)
        {
            if (piles == null || piles.Count == 0 || drone == null || drone.cargo == null || drone.cargo.FreeSlots <= 0)
                return null;
            float sqrSearch = searchRadius * searchRadius;
            GroundPile2 best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < piles.Count; i++)
            {
                GroundPile2 p = piles[i];
                if (p == null || p.stock.TotalRawCount <= 0) continue;

                bool anyFits = false;
                for (int b = 0; b < p.stock.batches.Count; b++)
                {
                    ScrapBatch batch = p.stock.batches[b];
                    if (!batch.isCompressed || batch.SlotCost <= drone.cargo.FreeSlots) { anyFits = true; break; }
                }
                if (!anyFits) continue;

                if (Vec3.SqrDistance(playerPos, p.position) > sqrSearch) continue;
                float dist = Vec3.SqrDistance(drone.position, p.position);
                if (dist < bestDist || (dist == bestDist && best != null && p.pileId < best.pileId))
                {
                    bestDist = dist;
                    best = p;
                }
            }
            return best;
        }

        static void MoveToward(ref Vec3 pos, Vec3 target, float maxStep)
        {
            float dist = Vec3.Distance(pos, target);
            if (dist <= maxStep || dist <= 0.0001f) { pos = target; return; }
            float t = maxStep / dist;
            pos = new Vec3(
                pos.x + (target.x - pos.x) * t,
                pos.y + (target.y - pos.y) * t,
                pos.z + (target.z - pos.z) * t);
        }
    }
}
