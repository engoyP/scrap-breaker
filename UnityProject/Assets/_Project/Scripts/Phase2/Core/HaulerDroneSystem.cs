using System;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    public enum DronePhase { Idle, Seeking, Returning }

    [Serializable]
    public sealed class HaulerDroneState
    {
        public int droneId;
        public DronePhase phase;
        public int targetPileId; // Informational only; zero cross-frame reservation!
        public float returnRemainingSeconds;
        public float sweepWaitSeconds;
        public Vec3 position;
        public BatchInventory cargo = new BatchInventory(8);

        public bool Valid { get { return IsValid(false); } }

        public bool IsValid(bool phase3Mode)
        {
            if (droneId <= 0 || targetPileId < 0 || !Vec3.IsFinite(position) || cargo == null || !cargo.Valid)
                return false;
            if (float.IsNaN(returnRemainingSeconds) || float.IsInfinity(returnRemainingSeconds) || returnRemainingSeconds < 0f)
                return false;
            if (float.IsNaN(sweepWaitSeconds) || float.IsInfinity(sweepWaitSeconds) || sweepWaitSeconds < 0f || sweepWaitSeconds > 5f)
                return false;

            if (phase3Mode)
            {
                if (cargo.capacitySlots != 24) return false;
                if (phase == DronePhase.Returning)
                {
                    if (cargo.TotalRawCount <= 0) return false;
                }
                else
                {
                    if (cargo.TotalRawCount > 24) return false;
                }
                return true;
            }

            if (cargo.capacitySlots != 8) return false;
            if (phase == DronePhase.Returning && cargo.TotalRawCount <= 0) return false;
            if (phase != DronePhase.Returning && cargo.TotalRawCount > 0) return false;
            return true;
        }
    }

    // GDD §6 & §8: Automated Hauler Drone controller.
    // 8 slots per trip, minimum 30s round-trip scaled by distance, single-step atomic pickup on arrival,
    // deterministic collection order: Player -> Vehicle -> Drones (sorted by stable droneId).
    public static class HaulerDroneService
    {
        public const float BaseRoundTripSeconds = 30f;
        public const float DroneCruiseSpeed = 9f;
        public const float PickupSearchRadius = 22f;
        public const float ArrivalRadius = 1.6f;

        static readonly List<HaulerDroneState> scratchOrderedDrones = new List<HaulerDroneState>();

        // Enforces minimum 30s delivery cycle (8 slots / 30s rate cap per GDD §6) scaled by map distance.
        public static float ComputeReturnDuration(Vec3 pickupPos, Vec3 hubPos)
        {
            float dist = Vec3.Distance(pickupPos, hubPos);
            return Math.Max(BaseRoundTripSeconds, (dist * 2f) / DroneCruiseSpeed);
        }

        // Single-frame unified collection step enforcing GDD §8 priority:
        // 1) Player Bag -> 2) Vehicle Cargo Bed (if active/sucking) -> 3) Drones in ascending droneId order.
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

            // 3. Drones in ascending stable droneId order (zero-alloc reusable scratch buffer)
            if (drones != null && drones.Count > 0)
            {
                scratchOrderedDrones.Clear();
                for (int i = 0; i < drones.Count; i++) scratchOrderedDrones.Add(drones[i]);
                if (scratchOrderedDrones.Count > 1)
                    scratchOrderedDrones.Sort(delegate(HaulerDroneState a, HaulerDroneState b) { return a.droneId.CompareTo(b.droneId); });

                for (int i = 0; i < scratchOrderedDrones.Count; i++)
                {
                    var d = scratchOrderedDrones[i];
                    if (d.phase == DronePhase.Returning || d.cargo.TotalRawCount > 0) continue;

                    GroundPile2 pile = FindTargetOrNearestPile(d, playerPos, piles);
                    if (pile == null) { d.phase = DronePhase.Idle; d.targetPileId = 0; continue; }

                    d.targetPileId = pile.pileId;
                    d.phase = DronePhase.Seeking;

                    if (Vec3.Distance(d.position, pile.position) <= ArrivalRadius)
                    {
                        int moved = BatchTransferService.TryTransfer(pile.stock, d.cargo, ref nextBatchId);
                        if (pile.stock.TotalRawCount == 0) piles.Remove(pile);
                        if (moved > 0)
                        {
                            dronePicked += moved;
                            d.phase = DronePhase.Returning;
                            d.targetPileId = 0;
                            d.returnRemainingSeconds = ComputeReturnDuration(d.position, hubPos);
                        }
                    }
                }
            }

            return playerPicked + vehiclePicked + dronePicked;
        }

        // Advances drone flight/return timers and executes hub delivery upon return completion.
        public static int TickDrones(
            List<HaulerDroneState> drones,
            float dt,
            Vec3 playerPos,
            Vec3 hubPos,
            List<GroundPile2> piles,
            Phase2Economy economy,
            int sortingPercent)
        {
            if (drones == null || drones.Count == 0 || dt <= 0f) return 0;
            int totalDelivered = 0;

            scratchOrderedDrones.Clear();
            for (int i = 0; i < drones.Count; i++) scratchOrderedDrones.Add(drones[i]);
            if (scratchOrderedDrones.Count > 1)
                scratchOrderedDrones.Sort(delegate(HaulerDroneState a, HaulerDroneState b) { return a.droneId.CompareTo(b.droneId); });

            for (int i = 0; i < scratchOrderedDrones.Count; i++)
            {
                var d = scratchOrderedDrones[i];
                if (d.phase == DronePhase.Returning)
                {
                    d.returnRemainingSeconds = Math.Max(0f, d.returnRemainingSeconds - dt);
                    MoveToward(ref d.position, hubPos, DroneCruiseSpeed * dt);
                    if (d.returnRemainingSeconds <= 0f)
                    {
                        d.position = hubPos;
                        if (d.cargo.TotalRawCount > 0 && economy != null)
                        {
                            totalDelivered += economy.SellInventory(d.cargo, sortingPercent);
                        }
                        d.phase = DronePhase.Idle;
                        d.targetPileId = 0;
                    }
                }
                else
                {
                    GroundPile2 pile = FindTargetOrNearestPile(d, playerPos, piles);
                    if (pile != null)
                    {
                        d.phase = DronePhase.Seeking;
                        d.targetPileId = pile.pileId;
                        MoveToward(ref d.position, pile.position, DroneCruiseSpeed * dt);
                    }
                    else
                    {
                        d.phase = DronePhase.Idle;
                        d.targetPileId = 0;
                        // Hover gently near player offset
                        Vec3 escort = new Vec3(playerPos.x + (d.droneId % 2 == 0 ? 1.8f : -1.8f), playerPos.y + 2.2f, playerPos.z - 1.2f);
                        MoveToward(ref d.position, escort, DroneCruiseSpeed * 0.7f * dt);
                    }
                }
            }
            return totalDelivered;
        }

        static int CollectNear(Vec3 origin, float radius, BatchInventory target, List<GroundPile2> piles, ref int nextBatchId)
        {
            if (piles.Count == 0) return 0;
            float sqrR = radius * radius;
            int total = 0;
            // Only sort if not already in ascending pileId order (fast O(n) check avoids per-frame sort CPU cost)
            bool sorted = true;
            for (int k = 1; k < piles.Count; k++)
            {
                if (piles[k - 1].pileId > piles[k].pileId) { sorted = false; break; }
            }
            if (!sorted)
                piles.Sort(delegate(GroundPile2 a, GroundPile2 b) { return a.pileId.CompareTo(b.pileId); });

            for (int i = 0; i < piles.Count && target.FreeSlots > 0; )
            {
                var p = piles[i];
                if (Vec3.SqrDistance(origin, p.position) <= sqrR)
                {
                    total += BatchTransferService.TryTransfer(p.stock, target, ref nextBatchId);
                    if (p.stock.TotalRawCount == 0) { piles.RemoveAt(i); continue; }
                }
                i++;
            }
            return total;
        }

        static GroundPile2 FindTargetOrNearestPile(HaulerDroneState drone, Vec3 playerPos, List<GroundPile2> piles)
        {
            if (piles == null || piles.Count == 0) return null;
            float sqrSearch = PickupSearchRadius * PickupSearchRadius;
            GroundPile2 best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < piles.Count; i++)
            {
                var p = piles[i];
                if (p == null || p.stock.TotalRawCount <= 0) continue;
                // Only pick piles that have at least one batch fitting the drone's capacity!
                bool anyFits = false;
                for (int b = 0; b < p.stock.batches.Count; b++)
                {
                    var batch = p.stock.batches[b];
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
            pos = new Vec3(pos.x + (target.x - pos.x) * t, pos.y + (target.y - pos.y) * t, pos.z + (target.z - pos.z) * t);
        }
    }
}
