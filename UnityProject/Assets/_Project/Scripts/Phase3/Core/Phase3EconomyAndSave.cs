using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    // GDD §7: 4 Archetypes + 15 milestone drafts (first sale + every 6.5% cleared weight up to 91%)
    // with fallback one-shot options when pool is exhausted.
    [Serializable]
    public sealed class Phase3PerkState
    {
        public const int TotalMilestones = 15;
        public static readonly string[] PerkNames =
        {
            "引信标记 (爆破·伤害+18%)",
            "弱点打击 (元素·弱点+15%)",
            "回收接力 (自动·交付增伤15%)",
            "重装冲撞 (载具·车斗+20%)",
            "爆破扩容 (爆破·范围+20%)",
            "极寒剥离 (元素·精件增幅)",
            "蜂群超频 (自动·移速&助拆+35%)",
            "奇点共振 (奇点·范围+20%)",
            "轻装冲刺 (通用·移速+8%)",
            "轻装冲刺 II (通用·移速+8%)",
            "扩展磁感 (通用·拾取+12%)",
            "扩展磁感 II (通用·拾取+12%)",
            "急速冷却 (通用·冷却-10%)",
            "急速冷却 II (通用·冷却-10%)",
            "超频出力 (通用·伤害+14%)",
            "临时报价 +5% (一次性)",
            "下次强击 +10% (一次性)",
            "终结疾行 +10% (15s)"
        };

        public int seed = 202603;
        public int draftsIssued;
        public int draftsCompleted;
        public int pendingCount;
        public int[] currentChoices = new int[0];
        public int[] chosenSlotHistory = new int[0];
        public bool[] picked = new bool[15];
        public bool firstSaleGranted;
        public int oneShotSaleBonusPct; // 0 or 5 (still capped by 1.40x)
        public bool oneShotNextHitBonus;

        public float DamageMultiplier
        {
            get
            {
                float m = 1f;
                if (picked[0]) m += 0.18f;
                if (picked[14]) m += 0.14f;
                return m;
            }
        }

        public float WeakpointDamageMultiplier
        {
            get { return picked[1] ? 1.15f : 1f; }
        }

        public float SingularityRadiusMultiplier
        {
            get { return picked[7] ? 1.20f : 1f; }
        }

        public bool HasVehicleCargoBonus
        {
            get { return picked != null && picked.Length > 3 && picked[3]; }
        }

        public float MoveSpeedMultiplier
        {
            get
            {
                float m = 1f;
                if (picked[8]) m += 0.08f;
                if (picked[9]) m += 0.08f;
                return m;
            }
        }

        public float PickupRadiusMultiplier
        {
            get
            {
                float m = 1f;
                if (picked[10]) m += 0.12f;
                if (picked[11]) m += 0.12f;
                return m;
            }
        }

        public float CooldownMultiplier
        {
            get
            {
                float m = 1f;
                if (picked[12]) m -= 0.10f;
                if (picked[13]) m -= 0.10f;
                return Math.Max(0.70f, m);
            }
        }

        public void EvaluateMilestones(bool hasSoldOnce, float clearRatio)
        {
            int targetDrafts = 0;
            if (hasSoldOnce)
            {
                firstSaleGranted = true;
                targetDrafts = 1;
            }
            if (clearRatio > 0f)
            {
                int weightDrafts = Math.Min(14, (int)Math.Floor(clearRatio / 0.065f + 0.0001f));
                targetDrafts += weightDrafts;
            }
            if (targetDrafts > TotalMilestones) targetDrafts = TotalMilestones;
            while (draftsIssued < targetDrafts)
            {
                draftsIssued++;
                pendingCount++;
            }
            EnsureChoicesReady();
        }

        public void EnsureChoicesReady()
        {
            if (pendingCount <= 0 || (currentChoices != null && currentChoices.Length == 3)) return;
            int drawIndex = draftsCompleted;

            // First draft draws 3 from the 4 archetype openers [0..3]
            if (drawIndex == 0)
            {
                int skip = (int)((uint)seed % 4u);
                var list = new List<int>(3);
                for (int i = 0; i < 4; i++) if (i != skip) list.Add(i);
                currentChoices = list.ToArray();
                return;
            }

            var pool = new List<int>();
            for (int i = 0; i < 15; i++) if (!picked[i]) pool.Add(i);

            if (pool.Count < 3)
            {
                // GDD §7 fallback 3 one-shot perks when permanent pool is exhausted
                currentChoices = new[] { 15, 16, 17 };
                return;
            }

            var chosen = new int[3];
            uint h = unchecked((uint)(seed * 31 + drawIndex * 131 + 17));
            for (int k = 0; k < 3; k++)
            {
                int idx = (int)(h % (uint)pool.Count);
                chosen[k] = pool[idx];
                pool.RemoveAt(idx);
                h = unchecked(h * 1103515245u + 12345u);
            }
            currentChoices = chosen;
        }

        public bool Choose(int optionSlot)
        {
            if (pendingCount <= 0 || currentChoices == null || optionSlot < 0 || optionSlot >= currentChoices.Length)
                return false;
            int perkId = currentChoices[optionSlot];
            if (perkId >= 0 && perkId < 15) picked[perkId] = true;
            else if (perkId == 15) oneShotSaleBonusPct = 5;
            else if (perkId == 16) oneShotNextHitBonus = true;
            int oldLen = chosenSlotHistory != null ? chosenSlotHistory.Length : 0;
            var nextHistory = new int[oldLen + 1];
            for (int i = 0; i < oldLen; i++) nextHistory[i] = chosenSlotHistory[i];
            nextHistory[oldLen] = optionSlot;
            chosenSlotHistory = nextHistory;
            pendingCount--;
            draftsCompleted++;
            currentChoices = new int[0];
            EnsureChoicesReady();
            return true;
        }

        public bool ReplayHistory(out bool choseSaleOneShot, out bool choseHitOneShot, out bool choseSprintOneShot)
        {
            choseSaleOneShot = false;
            choseHitOneShot = false;
            choseSprintOneShot = false;
            if (!Valid) return false;
            if (chosenSlotHistory == null || chosenSlotHistory.Length != draftsCompleted) return false;

            var sim = new Phase3PerkState { seed = seed, draftsIssued = draftsIssued, pendingCount = draftsIssued };
            sim.EnsureChoicesReady();
            for (int i = 0; i < draftsCompleted; i++)
            {
                int slot = chosenSlotHistory[i];
                if (sim.currentChoices == null || slot < 0 || slot >= sim.currentChoices.Length) return false;
                int pid = sim.currentChoices[slot];
                if (pid == 15) choseSaleOneShot = true;
                else if (pid == 16) choseHitOneShot = true;
                else if (pid == 17) choseSprintOneShot = true;
                if (!sim.Choose(slot)) return false;
            }
            for (int i = 0; i < 15; i++)
                if (sim.picked[i] != picked[i]) return false;
            if (oneShotSaleBonusPct == 5 && !choseSaleOneShot) return false;
            if (oneShotNextHitBonus && !choseHitOneShot) return false;
            if (pendingCount > 0)
            {
                if (currentChoices == null || currentChoices.Length != 3 ||
                    sim.currentChoices == null || sim.currentChoices.Length != 3) return false;
                for (int i = 0; i < 3; i++)
                    if (sim.currentChoices[i] != currentChoices[i]) return false;
            }
            else if (currentChoices != null && currentChoices.Length != 0)
            {
                return false;
            }
            return true;
        }

        public bool WasPerkChosen(int perkId)
        {
            if (perkId >= 0 && perkId < 15) return picked != null && picked[perkId];
            bool choseSale, choseHit, choseSprint;
            if (!ReplayHistory(out choseSale, out choseHit, out choseSprint)) return false;
            if (perkId == 15) return choseSale;
            if (perkId == 16) return choseHit;
            if (perkId == 17) return choseSprint;
            return false;
        }

        public bool Valid
        {
            get
            {
                if (picked == null || picked.Length != 15) return false;
                if (chosenSlotHistory == null || chosenSlotHistory.Length != draftsCompleted) return false;
                if (draftsIssued < 0 || draftsIssued > TotalMilestones) return false;
                if (draftsCompleted < 0 || draftsCompleted > draftsIssued) return false;
                if (pendingCount != draftsIssued - draftsCompleted) return false;
                if (oneShotSaleBonusPct != 0 && oneShotSaleBonusPct != 5) return false;
                if (pendingCount > 0 && (currentChoices == null || currentChoices.Length != 3)) return false;
                return true;
            }
        }
    }

    [Serializable]
    public sealed class Phase3Economy
    {
        public long wallet;
        public long startingGrant;
        public long soldRawCount;
        public long soldBaseValue;
        public long soldBonusValue;
        public long spentTotal;
        public int highestToolLevel = 1; // 1..8 (sequentially unlocked)
        public int bagTier;              // 0..6
        public int magnetTier;           // 0..4
        public int sortingTier;          // 0..3
        public int ownedDrones;          // 0..4
        public int[] gadgetCounts = new int[4];
        public BatchInventory bag = new BatchInventory(12);

        public int BagCapacity { get { return Phase3Catalog.BagCapacities[bagTier]; } }
        public float MagnetRadius { get { return Phase3Catalog.MagnetRadii[magnetTier]; } }
        public int SortingPercent { get { return Phase3Catalog.SortingPercents[sortingTier]; } }

        public bool BuyNextTool()
        {
            if (highestToolLevel >= 8) return false;
            long price = Phase3Catalog.Tools[highestToolLevel].price;
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            highestToolLevel++;
            return true;
        }

        public bool BuyBagUpgrade()
        {
            if (bagTier + 1 >= Phase3Catalog.BagCapacities.Length) return false;
            long price = Phase3Catalog.BagPrices[bagTier + 1];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            bagTier++;
            bag.capacitySlots = Phase3Catalog.BagCapacities[bagTier];
            return true;
        }

        public bool BuyMagnetUpgrade()
        {
            if (magnetTier + 1 >= Phase3Catalog.MagnetRadii.Length) return false;
            long price = Phase3Catalog.MagnetPrices[magnetTier + 1];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            magnetTier++;
            return true;
        }

        public bool BuySortingUpgrade()
        {
            if (sortingTier + 1 >= Phase3Catalog.SortingPercents.Length) return false;
            long price = Phase3Catalog.SortingPrices[sortingTier + 1];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            sortingTier++;
            return true;
        }

        public bool BuyVehicle(VehicleState vehicle)
        {
            if (vehicle == null || vehicle.owned) return false;
            long price = vehicle.Spec.price;
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            vehicle.owned = true;
            vehicle.RecallToGarage();
            return true;
        }

        public bool BuyVehicleCargoUpgrade(VehicleState vehicle, bool hasCargoBonus = false)
        {
            if (vehicle == null || !vehicle.owned) return false;
            var spec = vehicle.Spec;
            if (vehicle.cargoTier + 1 >= spec.cargoCapacities.Length) return false;
            long price = spec.cargoUpgradePrices[vehicle.cargoTier + 1];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            vehicle.cargoTier++;
            vehicle.cargo.capacitySlots = vehicle.EffectiveCargoCapacity(hasCargoBonus);
            return true;
        }

        public bool BuyDrone(List<HaulerDroneState> drones, Vec3 hubPos, ref int nextDroneId)
        {
            if (ownedDrones >= Phase3Catalog.MaxDrones) return false;
            long price = Phase3Catalog.DronePrices[ownedDrones];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            ownedDrones++;
            if (drones != null)
            {
                drones.Add(new HaulerDroneState
                {
                    droneId = nextDroneId++,
                    phase = DronePhase.Idle,
                    position = hubPos,
                    cargo = new BatchInventory(Phase3Catalog.Phase3DroneCargoCapacity)
                });
            }
            return true;
        }

        public bool BuyGadget(Phase2Gadget kind)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= gadgetCounts.Length) return false;
            if (gadgetCounts[idx] >= Phase3Catalog.MaxCarryPerConsumable) return false;
            int price = Phase2ShopDefs.GadgetPrices[idx];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            gadgetCounts[idx]++;
            return true;
        }

        public bool ConsumeGadget(Phase2Gadget kind)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= gadgetCounts.Length || gadgetCounts[idx] <= 0) return false;
            gadgetCounts[idx]--;
            return true;
        }

        // GDD §4/§6: Whole-sale floor, sorting <= +15%, refined +25% on refined sub-batches only, strict 1.40x cap!
        public int SellInventory(BatchInventory stock, int extraSortingPct = 0)
        {
            if (stock == null || !stock.Valid || stock.TotalRawCount == 0) return 0;
            int sorting = Math.Min(15, Math.Max(0, SortingPercent + extraSortingPct));
            int rawMoved = stock.TotalRawCount;
            long baseVal = stock.TotalBaseValue;
            long refinedBase = stock.TotalRefinedBaseValue;
            long normalBase = baseVal - refinedBase;

            int refinedPct = Math.Min(40, sorting + 25);
            long totalBonus = (normalBase * sorting + refinedBase * refinedPct) / 100L;
            long maxAllowedBonus = (baseVal * 40L) / 100L;
            if (totalBonus > maxAllowedBonus) totalBonus = maxAllowedBonus;

            soldRawCount += rawMoved;
            soldBaseValue += baseVal;
            soldBonusValue += totalBonus;
            wallet += baseVal + totalBonus;
            stock.Clear();
            return rawMoved;
        }
    }

    // Runtime-only indices. Part motion is vertical, so XZ links survive a collapse.
    // Query results are scratch space, consumed before the next query.
    public sealed class Phase3PartGrid
    {
        public const int GridSize = 48;
        public const float CellSize = WorldChunkGrid.WorldSize / GridSize;
        public readonly int[] cellHead = new int[GridSize * GridSize];
        public readonly int[] partNext, matches;

        public Phase3PartGrid(int count)
        {
            partNext = new int[count];
            matches = new int[count];
        }

        public static int Coord(float position)
        {
            return Math.Max(0, Math.Min(GridSize - 1, (int)((position + WorldChunkGrid.WorldHalfSize) / CellSize)));
        }

        public void Build(List<Phase3PartState> parts)
        {
            for (int i = 0; i < cellHead.Length; i++) cellHead[i] = -1;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                Vec3 p = parts[i].position;
                int cell = Coord(p.z) * GridSize + Coord(p.x);
                partNext[i] = cellHead[cell];
                cellHead[cell] = i;
            }
        }

        // Broad phase only. Keep original 3D/angle tests and authored tie order where needed.
        public int Query(Vec3 center, float radius, bool ordered = false)
        {
            int minX = Coord(center.x - radius), maxX = Coord(center.x + radius);
            int minZ = Coord(center.z - radius), maxZ = Coord(center.z + radius);
            int count = 0;
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    for (int i = cellHead[z * GridSize + x]; i >= 0; i = partNext[i])
                        matches[count++] = i;
            if (ordered && count > 1) SortMatches(count);
            return count;
        }

        // Unity Mono's generic Array.Sort allocates a comparer wrapper on each query.
        // In-place heapsort preserves authored order without allocating even on large scans.
        void SortMatches(int count)
        {
            for (int i = count/2 - 1; i >= 0; i--) Sift(i, count);
            while (--count > 0)
            {
                int top = matches[0];
                matches[0] = matches[count];
                matches[count] = top;
                Sift(0, count);
            }
        }

        void Sift(int parent, int count)
        {
            int value = matches[parent];
            for (int child = parent*2+1; child < count; child = parent*2+1)
            {
                if (child+1 < count && matches[child+1] > matches[child]) child++;
                if (matches[child] <= value) break;
                matches[parent] = matches[child];
                parent = child;
            }
            matches[parent] = value;
        }
    }

    internal sealed class Phase3StatusList
    {
        internal readonly int[] activeStatusParts;
        readonly int[] slot;
        readonly bool[] inStatusList;
        internal int Count { get; private set; }

        internal Phase3StatusList(int capacity)
        {
            activeStatusParts = new int[capacity];
            slot = new int[capacity];
            inStatusList = new bool[capacity];
        }

        internal void Track(int index, Phase3PartState part)
        {
            if (part.hp <= 0 || (part.status.cryoRemaining <= 0 && part.status.acidRemaining <= 0))
            {
                Remove(index);
                return;
            }
            if (inStatusList[index]) return;
            inStatusList[index] = true;
            slot[index] = Count;
            activeStatusParts[Count++] = index;
        }

        internal void Remove(int index)
        {
            if (!inStatusList[index]) return;
            int last = activeStatusParts[--Count];
            activeStatusParts[slot[index]] = last;
            slot[last] = slot[index];
            inStatusList[index] = false;
        }
    }

    [Serializable]
    public sealed class Phase3SaveSnapshot
    {
        public int schemaVersion = 3;
        public int layoutVersion = 1;
        public int runSeed = 202603;
        public int nextBatchId = 100;
        public int nextPileId = 100;
        public int nextChargeId = 100;
        public int nextDroneId = 1;
        public int equippedToolIndex;
        public Phase3Economy economy = new Phase3Economy();
        public Phase3PerkState perks = new Phase3PerkState();
        public List<Phase3PartState> parts = new List<Phase3PartState>();
        public List<VehicleState> vehicles = new List<VehicleState>();
        public List<GroundPile2> groundPiles = new List<GroundPile2>();
        public List<C4ChargeState> activeC4s = new List<C4ChargeState>();
        public List<HaulerDroneState> drones = new List<HaulerDroneState>();
        public Titan12System titan = new Titan12System();
        public Vec3 playerPos;
        public bool victory;
        public int migratedDraftFloor;

        internal static Phase3PartState FreshPart(Phase3PartState source)
        {
            // Mutable damage fields and the status object start at their constructor defaults.
            return new Phase3PartState {
                id = source.id, parentObjectId = source.parentObjectId, zoneId = source.zoneId,
                requiredToolLevel = source.requiredToolLevel, maxHp = source.maxHp, hp = source.maxHp,
                pieces = source.pieces, unitPrice = source.unitPrice, pickupKind = source.pickupKind,
                titanGroup = source.titanGroup, chunkIndex = source.chunkIndex, isLocked = source.isLocked,
                isTitanPart = source.isTitanPart, isTitanCore = source.isTitanCore, isWood = source.isWood,
                position = source.position, displayName = source.displayName
            };
        }

        internal long OptionalBudget(long liquid, long[] remaining)
        {
            int owned = economy.highestToolLevel;
            if (owned >= 8) return economy.wallet;
            Array.Clear(remaining, 0, remaining.Length);
            foreach (var p in parts)
            {
                if (p.zoneId > 5 || p.isLocked || p.requiredToolLevel >= 8) continue;
                int gate = Math.Max(owned, p.requiredToolLevel);
                remaining[gate] += (long)(p.pieces - Phase2PartState.PaidPieces(p.paidMask, p.pieces)) * p.unitPrice;
            }
            long limit = economy.wallet;
            for (int level = owned; level < 8; level++)
            {
                liquid += remaining[level] - Phase3Catalog.Tools[level].price;
                limit = Math.Min(limit, liquid);
            }
            return Math.Max(0, limit);
        }

        public float ComputeClearRatio()
        {
            if (parts == null || parts.Count == 0) return 0f;
            int cleared = 0;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].hp <= 0f) cleared++;
            return (float)cleared / parts.Count;
        }

        // Scratch is neither serialized nor shared between validation threads. Only the
        // 13 Titan references need a lookup table. Never retain a world in a static cache.
        sealed class ValidationScratch
        {
            internal readonly HashSet<int> batches = new HashSet<int>(), vehicles = new HashSet<int>(),
                piles = new HashSet<int>(), parts = new HashSet<int>(), charges = new HashSet<int>(),
                titanIds = new HashSet<int>();
            internal readonly Dictionary<int, Phase3PartState> titanParts = new Dictionary<int, Phase3PartState>(13);
        }
        [ThreadStatic] static ValidationScratch validation;

        // Upgrades exact legacy bag/vehicle/drone capacities from pre-expansion saves without forgiving tampered values.
        public void UpgradeLegacyCapacities()
        {
            if (economy != null && economy.bag != null &&
                economy.bagTier >= 0 && economy.bagTier < Phase3Catalog.LegacyBagCapacities.Length &&
                economy.bag.capacitySlots == Phase3Catalog.LegacyBagCapacities[economy.bagTier] &&
                economy.BagCapacity >= economy.bag.capacitySlots)
            {
                economy.bag.capacitySlots = economy.BagCapacity;
            }

            bool hasCargoBonus = perks != null && perks.HasVehicleCargoBonus;
            if (vehicles != null)
            {
                for (int i = 0; i < vehicles.Count; i++)
                {
                    var v = vehicles[i];
                    if (v == null || v.cargo == null) continue;
                    int kindIdx = (int)v.kind;
                    if (kindIdx < 0 || kindIdx >= VehicleCatalog.LegacyCargoCapacities.Length) continue;
                    int[] legacyTiers = VehicleCatalog.LegacyCargoCapacities[kindIdx];
                    if (v.cargoTier < 0 || v.cargoTier >= legacyTiers.Length) continue;
                    int legacyBase = legacyTiers[v.cargoTier];
                    int legacyExpected = hasCargoBonus ? (legacyBase * 120) / 100 : legacyBase;
                    int newExpected = v.EffectiveCargoCapacity(hasCargoBonus);
                    if (v.cargo.capacitySlots == legacyExpected && newExpected >= v.cargo.capacitySlots)
                    {
                        v.cargo.capacitySlots = newExpected;
                    }
                }
            }

            if (drones != null)
            {
                for (int i = 0; i < drones.Count; i++)
                {
                    var d = drones[i];
                    if (d != null && d.cargo != null && d.cargo.capacitySlots == Phase3Catalog.LegacyDroneCargoCapacity)
                    {
                        d.cargo.capacitySlots = Phase3Catalog.Phase3DroneCargoCapacity;
                    }
                }
            }
        }

        // Losslessly expands a valid prefix save (e.g., 9,839 or 16,462 parts -> ~28k parts) without losing
        // wallet, tools, vehicles, perks, or cleared progress, while preserving strict conservation.
        public bool TryExpandFromPrefix(List<Phase3PartState> fullTemplate)
        {
            if (fullTemplate == null || parts == null || parts.Count <= 0 || parts.Count >= fullTemplate.Count)
                return false;
            if (economy == null || perks == null) return false;
            UpgradeLegacyCapacities();
            int oldCount = parts.Count;

            bool anyDiffFromCurrent = false;
            bool allMatchLegacy = true;
            for (int i = 0; i < oldCount; i++)
            {
                var p = parts[i];
                var t = fullTemplate[i];
                if (p == null || t == null) return false;
                if (p.chunkIndex != t.chunkIndex) anyDiffFromCurrent = true;
                if (p.chunkIndex != WorldChunkGrid.GetLegacy260ChunkIndex(t.position)) allMatchLegacy = false;
            }

            bool legacy260Detected = anyDiffFromCurrent && allMatchLegacy;
            var prefix = new List<Phase3PartState>(oldCount);
            for (int i = 0; i < oldCount; i++)
            {
                var t = fullTemplate[i];
                if (legacy260Detected)
                {
                    var legacyT = FreshPart(t);
                    legacyT.chunkIndex = WorldChunkGrid.GetLegacy260ChunkIndex(t.position);
                    prefix.Add(legacyT);
                }
                else
                {
                    prefix.Add(t);
                }
            }

            if (!Validate(prefix)) return false;

            int oldEarned = (economy.soldRawCount > 0 ? 1 : 0) +
                Math.Min(14, (int)Math.Floor(ComputeClearRatio() / 0.065f + 0.0001f));
            int expectedOld = Math.Max(migratedDraftFloor, oldEarned);
            if (perks.firstSaleGranted != (economy.soldRawCount > 0) || perks.draftsIssued != expectedOld)
                return false;

            int prevFloor = migratedDraftFloor;
            int[] savedLegacyChunks = null;
            if (legacy260Detected)
            {
                savedLegacyChunks = new int[oldCount];
                for (int i = 0; i < oldCount; i++)
                {
                    savedLegacyChunks[i] = parts[i].chunkIndex;
                    parts[i].chunkIndex = fullTemplate[i].chunkIndex;
                }
            }
            if (perks.draftsIssued > migratedDraftFloor)
                migratedDraftFloor = perks.draftsIssued;

            parts.Capacity = fullTemplate.Count;
            for (int i = oldCount; i < fullTemplate.Count; i++)
                parts.Add(FreshPart(fullTemplate[i]));

            if (!Validate(fullTemplate))
            {
                parts.RemoveRange(oldCount, parts.Count - oldCount);
                migratedDraftFloor = prevFloor;
                if (savedLegacyChunks != null)
                {
                    for (int i = 0; i < oldCount; i++) parts[i].chunkIndex = savedLegacyChunks[i];
                }
                return false;
            }
            return true;
        }

        // Full conservation + tamper validation across Sold + Bag + 3 Vehicles + 4 Drones + Ground == Paid Parts.
        public bool Validate(List<Phase3PartState> authoredTemplate)
        {
            if (schemaVersion != 3 || layoutVersion != 1 || runSeed < 0 || runSeed > 1000000000) return false;
            if (nextBatchId <= 0 || nextPileId <= 0 || nextChargeId <= 0 || nextDroneId <= 0) return false;
            if (economy == null || perks == null || perks.seed != runSeed || parts == null || authoredTemplate == null || titan == null)
                return false;
            if (migratedDraftFloor < 0 || migratedDraftFloor > Phase3PerkState.TotalMilestones) return false;
            if (migratedDraftFloor > 0 && (economy.soldRawCount <= 0 || migratedDraftFloor > perks.draftsIssued)) return false;
            bool choseSale, choseHit, choseSprint;
            if (!perks.ReplayHistory(out choseSale, out choseHit, out choseSprint)) return false;
            if (parts.Count != authoredTemplate.Count) return false;
            if (economy.highestToolLevel < 1 || economy.highestToolLevel > 8) return false;
            if (equippedToolIndex < 0 || equippedToolIndex >= economy.highestToolLevel) return false;
            if (economy.bagTier < 0 || economy.bagTier >= Phase3Catalog.BagCapacities.Length) return false;
            if (economy.magnetTier < 0 || economy.magnetTier >= Phase3Catalog.MagnetRadii.Length) return false;
            if (economy.sortingTier < 0 || economy.sortingTier >= Phase3Catalog.SortingPercents.Length) return false;
            if (economy.bag == null || economy.bag.capacitySlots != economy.BagCapacity || !economy.bag.Valid) return false;
            if (economy.wallet < 0 || economy.spentTotal < 0 || economy.startingGrant < 0 ||
                economy.soldRawCount < 0 || economy.soldBaseValue < 0 || economy.soldBonusValue < 0)
                return false;
            if (economy.soldBonusValue > (economy.soldBaseValue * 40L) / 100L) return false;
            if (economy.wallet + economy.spentTotal != economy.startingGrant + economy.soldBaseValue + economy.soldBonusValue)
                return false;
            if (!Vec3.IsFinite(playerPos) ||
                Math.Abs(playerPos.x) > 197f || Math.Abs(playerPos.z) > 197f ||
                playerPos.y < -14f || playerPos.y > 40f)
                return false;

            if (economy.ownedDrones < 0 || economy.ownedDrones > Phase3Catalog.MaxDrones) return false;
            if (drones == null || drones.Count != economy.ownedDrones) return false;
            if (economy.gadgetCounts == null || economy.gadgetCounts.Length != 4) return false;
            for (int i = 0; i < 4; i++)
                if (economy.gadgetCounts[i] < 0 || economy.gadgetCounts[i] > Phase3Catalog.MaxCarryPerConsumable) return false;

            var cache = validation ?? (validation = new ValidationScratch());
            var seenBatchIds = cache.batches;
            seenBatchIds.Clear();
            int maxBatchId = 0;
            if (!TrackBatches(economy.bag, seenBatchIds, ref maxBatchId)) return false;

            long accountedRaw = economy.soldRawCount + economy.bag.TotalRawCount;
            long accountedVal = economy.soldBaseValue + economy.bag.TotalBaseValue;

            // Validate 3 vehicles (order, ownership/tier lock, +20% cargo perk awareness)
            if (vehicles == null || vehicles.Count != 3) return false;
            bool hasCargoBonus = perks.HasVehicleCargoBonus;
            var seenVehicleIds = cache.vehicles;
            seenVehicleIds.Clear();
            for (int i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (v == null || v.kind != (VehicleKind)i || v.recallLocked || (!v.owned && v.cargoTier != 0) ||
                    !v.IsValid(hasCargoBonus) || !seenVehicleIds.Add(v.vehicleId)) return false;
                if (!TrackBatches(v.cargo, seenBatchIds, ref maxBatchId)) return false;
                accountedRaw += v.cargo.TotalRawCount;
                accountedVal += v.cargo.TotalBaseValue;
            }

            // Validate ground piles
            if (groundPiles == null) return false;
            var seenPileIds = cache.piles;
            seenPileIds.Clear();
            int maxPileId = 0;
            for (int i = 0; i < groundPiles.Count; i++)
            {
                var p = groundPiles[i];
                if (p == null || !p.Valid || !seenPileIds.Add(p.pileId)) return false;
                if (p.pileId > maxPileId) maxPileId = p.pileId;
                if (!TrackBatches(p.stock, seenBatchIds, ref maxBatchId)) return false;
                accountedRaw += p.stock.TotalRawCount;
                accountedVal += p.stock.TotalBaseValue;
            }

            // Validate drones (strict sequential IDs 1..Count, 24-slot Phase 3 bed, and exact nextDroneId == Count + 1)
            for (int i = 0; i < drones.Count; i++)
            {
                var d = drones[i];
                if (d == null || !d.IsValid(true) || d.droneId != i + 1 || (uint)d.phase > (uint)DronePhase.Returning) return false;
                if (!TrackBatches(d.cargo, seenBatchIds, ref maxBatchId)) return false;
                accountedRaw += d.cargo.TotalRawCount;
                accountedVal += d.cargo.TotalBaseValue;
            }

            if (nextBatchId <= maxBatchId || nextPileId <= maxPileId || nextDroneId != drones.Count + 1) return false;

            // Validate authored parts
            var seenPartIds = cache.parts;
            seenPartIds.Clear();
            cache.titanParts.Clear();
            long paidRaw = 0;
            long paidVal = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var t = authoredTemplate[i];
                if (p == null || t == null || !seenPartIds.Add(p.id)) return false;
                if (p.id != t.id || p.parentObjectId != t.parentObjectId || p.zoneId != t.zoneId ||
                    p.requiredToolLevel != t.requiredToolLevel || p.maxHp != t.maxHp ||
                    p.pieces != t.pieces || p.unitPrice != t.unitPrice || p.pickupKind != t.pickupKind ||
                    p.chunkIndex != t.chunkIndex || p.titanGroup != t.titanGroup ||
                    p.isTitanPart != t.isTitanPart || p.isTitanCore != t.isTitanCore || p.isWood != t.isWood)
                    return false;
                if (!p.isTitanPart && !p.isTitanCore && p.isLocked != t.isLocked) return false;
                if (!Vec3.IsFinite(p.position) ||
                    Math.Abs(p.position.x - t.position.x) > 0.02f ||
                    Math.Abs(p.position.z - t.position.z) > 0.02f ||
                    p.position.y > t.position.y + 0.02f ||
                    p.position.y < -9.0f) return false;
                if (float.IsNaN(p.hp) || float.IsInfinity(p.hp) || p.hp < 0f || p.hp > p.maxHp) return false;
                if (!Phase2PartState.IsPaidMaskConsistent(p.hp, p.maxHp, p.paidMask)) return false;
                if (p.status == null || !p.status.Valid) return false;
                if (p.status.HasAcid && p.status.acidCasterLevel != Phase3Catalog.AcidGadgetSourceLevel) return false;
                if (p.meltStacks < 0 || p.meltStacks > 5) return false;
                if (p.hp <= 0f && (p.status.HasCryo || p.status.HasAcid || p.meltStacks != 0 || p.resonantMarked))
                    return false;

                if (p.isTitanPart || p.isTitanCore) cache.titanParts.Add(p.id, p);
                int paid = Phase2PartState.PaidPieces(p.paidMask, p.pieces);
                paidRaw += paid;
                paidVal += (long)paid * p.unitPrice;
            }

            // Validate C4s
            if (activeC4s == null) return false;
            var seenChargeIds = cache.charges;
            seenChargeIds.Clear();
            int maxChargeId = 0;
            for (int i = 0; i < activeC4s.Count; i++)
            {
                var c = activeC4s[i];
                if (c == null || !c.Valid || !seenChargeIds.Add(c.chargeId)) return false;
                if (c.chargeId > maxChargeId) maxChargeId = c.chargeId;
                if (c.targetPartId > 0 && !seenPartIds.Contains(c.targetPartId)) return false;
            }
            if (nextChargeId <= maxChargeId) return false;

            if (accountedRaw != paidRaw || accountedVal != paidVal) return false;

            // Validate 12-part + core Titan group locks
            var seenTitanIds = cache.titanIds;
            seenTitanIds.Clear();
            bool prevCleared = true;
            for (int g = 0; g < 4; g++)
            {
                var ids = titan.GetGroupIds(g);
                if (ids == null || ids.Length != 3) return false;
                int alive = 0;
                for (int k = 0; k < 3; k++)
                {
                    if (!seenTitanIds.Add(ids[k])) return false;
                    Phase3PartState tp;
                    cache.titanParts.TryGetValue(ids[k], out tp);
                    if (tp == null || !tp.isTitanPart || tp.titanGroup != g) return false;
                    if (tp.isLocked == prevCleared) return false;
                    if (!prevCleared && tp.hp < tp.maxHp) return false;
                    if (tp.hp > 0f) alive++;
                }
                prevCleared = prevCleared && (alive == 0);
            }

            Phase3PartState core;
            cache.titanParts.TryGetValue(titan.corePartId, out core);
            if (core == null || !core.isTitanCore || !seenTitanIds.Add(core.id)) return false;
            if (titan.coreUnlocked != prevCleared) return false;
            if (core.isLocked == prevCleared) return false;
            if (!prevCleared && core.hp < core.maxHp) return false;
            bool coreDead = core.hp <= 0f;
            if (titan.coreDestroyed != coreDead || victory != coreDead) return false;

            return true;
        }

        static bool TrackBatches(BatchInventory inv, HashSet<int> seen, ref int maxId)
        {
            for (int i = 0; i < inv.batches.Count; i++)
            {
                var b = inv.batches[i];
                if (!seen.Add(b.batchId)) return false;
                if (b.batchId > maxId) maxId = b.batchId;
                if (b.isCompressed)
                {
                    for (int k = 0; k < b.items.Count; k++)
                    {
                        int sid = b.items[k].batchId;
                        if (!seen.Add(sid)) return false;
                        if (sid > maxId) maxId = sid;
                    }
                }
                else if (b.items == null || b.items.Count != 1 || b.items[0].batchId != b.batchId)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
