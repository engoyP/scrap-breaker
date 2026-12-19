using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using ScrapBreaker.Phase2;
using ScrapBreaker.Phase3;

// Standalone .NET Framework tests. The editor validator exercises the actual authored scene and JsonUtility.
static class Phase3Rules
{
    static int checks;
    static readonly Vec3 Hub = new Vec3(0, 0, -95);
    static readonly DataContractJsonSerializer Json = new DataContractJsonSerializer(typeof(Phase3SaveSnapshot));

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Check " + (checks + 1) + " failed: " + message);
        ++checks;
    }

    static int Main()
    {
        try
        {
            ToolsAndShop();
            Vehicles();
            Titan();
            Scatter();
            World();
            DenseWorld();
            Perks();
            SaveAndRecovery();
            ArenaAndCatalogParity();
            RealPrefixMigrationAndTamper();
            Phase3DroneOverhaul();
            ProgressiveDeltasAndPerks();
            StackCollapseAndGroundSupport();
            Console.WriteLine("ALL PHASE 3 RULE CHECKS PASSED (" + checks + " assertions).");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    static Phase3PartState Part(int id, int level)
    {
        return new Phase3PartState {
            id = id, parentObjectId = id, requiredToolLevel = level, maxHp = 100, hp = 100,
            pieces = 8, unitPrice = 10, zoneId = 1, position = new Vec3(0, 0, -50), chunkIndex = 6
        };
    }

    static void ToolsAndShop()
    {
        string[] models = { "Hammer", "CircularSaw", "PneumaticBreaker", "ThermalTorch",
                            "SonicResonator", "PlasmaCutter", "MagnetCannon", "QuantumRay" };
        int[] prices = { 0, 900, 4800, 19500, 68000, 235000, 760000, 2250000 };
        var e = new Phase3Economy();
        Check(Phase3Catalog.Tools.Length == 8 && e.highestToolLevel == 1, "free hammer and eight slots");
        for (int i = 0; i < models.Length; i++)
        {
            var spec = Phase3Catalog.Tools[i];
            string label = "Lv." + (i + 1);
            Check(spec.index == i && spec.level == i + 1 && spec.modelName == "Tool_" + models[i], label + " prefab");
            Check(spec.price == prices[i] && spec.primaryInterval > 0 && spec.primaryDamage > 0 && spec.range > 0,
                  label + " price and attack");
            Check(spec.continuous == (i % 2 == 1) && spec.producesCompressed == (i == 7), label + " modes");
            if (i > 0)
            {
                long spent = e.spentTotal;
                e.wallet = prices[i] - 1;
                Check(Phase3Catalog.GetNextMilestoneToolPrice(i) == prices[i] && !e.BuyNextTool() &&
                      e.spentTotal == spent && e.wallet == prices[i] - 1 && e.highestToolLevel == i,
                      label + " one short leaves ledger intact");
                ++e.wallet;
                Check(e.BuyNextTool() && e.highestToolLevel == i + 1 && e.wallet == 0 && e.spentTotal == spent + prices[i],
                      label + " exact purchase");
            }
            var part = Part(1, i + 1);
            var source = i == 7 ? DamageSourceKind.QuantumHandheld : DamageSourceKind.ToolNormal;
            Check(part.ApplyHit(i, 200, spec.damageType, source, true) == 0 && part.hp == 100, label + " hardness");
            Check(part.ApplyHit(i + 1, 50, spec.damageType, source, false) == 2 && part.paidMask == 3 && part.hp == 50,
                  label + " crosses 75/50 once");
            Check(part.ApplyHit(i + 1, 100, spec.damageType, source, false) == 6 && part.paidMask == 15 &&
                  part.ApplyHit(i + 1, 100, spec.damageType, source, false) == 0, label + " final payout only once");
        }
        Check(e.spentTotal == 3338200 && !e.BuyNextTool() && Phase3Catalog.GetNextMilestoneToolPrice(8) == 0,
              "total tool spend and terminal state");
        Check(Phase3Catalog.Tools[7].secondaryCooldown == 25 && Phase3Catalog.Tools[7].damageType == DamageType.Quantum,
              "quantum orbital timer");
        var p = Part(1, 5);
        p.status.ApplyAcid(4);
        p.status.ApplyCryo();
        p.ApplyHit(3, 100, DamageType.Blunt, DamageSourceKind.ToolNormal, true, true);
        Check(p.EffectiveHardness == 4 && p.hp == 100, "acid and piercing never double bypass");
        p.ApplyHit(4, 20, DamageType.Blunt, DamageSourceKind.ToolNormal, true);
        Check(p.hp == 60, "weak point plus cryo capped at x2");
        e.wallet = 500000;
        for (int i = 0; i < 6; i++) Check(e.BuyBagUpgrade() && e.bag.capacitySlots == e.BagCapacity, "bag tier " + i);
        for (int i = 0; i < 4; i++) Check(e.BuyMagnetUpgrade(), "magnet tier " + i);
        for (int i = 0; i < 3; i++) Check(e.BuySortingUpgrade(), "sorting tier " + i);
        Check(e.BagCapacity == 520 && e.MagnetRadius == 22f && e.SortingPercent == 15 &&
              !e.BuyBagUpgrade() && !e.BuyMagnetUpgrade() && !e.BuySortingUpgrade(), "upgrade caps");
        Check(Phase3Catalog.MaxCarryPerConsumable == 5 && Phase2ShopDefs.MaxCarryPerConsumable == 2,
              "Phase 3 vs Phase 2 gadget stock cap");
        foreach (Phase2Gadget g in Enum.GetValues(typeof(Phase2Gadget)))
        {
            long before = e.wallet;
            for (int k = 0; k < Phase3Catalog.MaxCarryPerConsumable; k++)
                Check(e.BuyGadget(g), g + " buy " + k);
            Check(!e.BuyGadget(g) &&
                  before - e.wallet == Phase3Catalog.MaxCarryPerConsumable * Phase2ShopDefs.GadgetPrices[(int)g],
                  g + " stock cap");
            for (int k = 0; k < Phase3Catalog.MaxCarryPerConsumable; k++)
                Check(e.ConsumeGadget(g), g + " consume " + k);
            Check(!e.ConsumeGadget(g), g + " cannot go negative");
        }
        e.bag.batches.Add(ScrapBatch.CreateLoose(1, 3, 5, false));
        e.bag.batches.Add(ScrapBatch.CreateLoose(2, 3, 5, true));
        int next = 3;
        CompressionService.CompressInventory(e.bag, ref next);
        Check(e.SellInventory(e.bag, 5) == 6 && e.soldBaseValue == 30 && e.soldBonusValue == 8,
              "whole quote floor with 15% normal and 40% refined, no extra benefit from compression");
    }

    static VehicleState Vehicle(int i)
    {
        var garage = new Vec3(-12 + i * 12, 0, -92);
        return new VehicleState {
            kind = (VehicleKind)i, vehicleId = i + 1, garageSlotPos = garage, position = garage,
            cargo = new BatchInventory(VehicleCatalog.Specs[i].cargoCapacities[0])
        };
    }

    static void Vehicles()
    {
        Check(VehicleCatalog.Specs.Length == 3, "three vehicles");
        int[] prices = { 1600, 22000, 145000 };
        int[] maxSlots = { 460, 1200, 2400 };
        float[] vacRadii = { 6.0f, 13.0f, 22.0f };
        for (int i = 0; i < 3; i++)
        {
            var v = Vehicle(i);
            var e = new Phase3Economy { wallet = prices[i] };
            Check(v.Valid && v.GetMountedDrillLevel(8) == 0 && !e.BuyVehicleCargoUpgrade(v), "locked vehicle " + i);
            Check(e.BuyVehicle(v) && e.wallet == 0 && !e.BuyVehicle(v), v.kind + " purchase");
            Check(v.GetMountedDrillLevel(8) == (i == 1 ? 6 : 0) && v.GetMountedDrillLevel(4) == (i == 1 ? 4 : 0),
                  v.kind + " drill capped by ownership and level 6");
            Check(v.Spec.isHover == (i == 2) && v.Spec.vacuumRadius == vacRadii[i], v.kind + " wake");
            e.wallet = 600000;
            Check(e.BuyVehicleCargoUpgrade(v) && e.BuyVehicleCargoUpgrade(v) && !e.BuyVehicleCargoUpgrade(v) &&
                  v.cargo.capacitySlots == maxSlots[i] && v.Valid, v.kind + " cargo tiers");
            int next = 2;
            v.cargo.batches.Add(ScrapBatch.CreateLoose(1, 31, 10, true));
            Check(v.CompressCargo(ref next) == (i == 1 ? 2 : 0) && v.cargo.UsedSlots == (i == 1 ? 16 : 31),
                  v.kind + " 30 + 1 compression");
            Check(v.CompressCargo(ref next) == 0 && v.cargo.TotalBaseValue == 310, v.kind + " compression idempotence");
            long prior = e.wallet;
            var pad = v.garageSlotPos; // Intentionally overlap to detect accidental settlement on teleport.
            v.position = new Vec3(80, -8, 85);
            v.yawDegrees = 120;
            v.unloadLock = false;
            v.RecallToGarage();
            Check(Vec3.Distance(pad, v.position) == 0 && v.yawDegrees == 0 && v.unloadLock && !v.recallLocked,
                  v.kind + " garage recall");
            Check(v.TryHubAutoUnload(pad, 3, 5, true, 0, e, 0) == 0 && e.wallet == prior && v.cargo.TotalRawCount == 31,
                  v.kind + " no recall sale");
            v.position.x += 5;
            Check(v.TryHubAutoUnload(pad, 3, 5, true, 0, e, 0) == 0 && v.unloadLock, v.kind + " hysteresis");
            v.position.x += 0.01f;
            Check(v.TryHubAutoUnload(pad, 3, 5, true, 0, e, 0) == 0 && !v.unloadLock, v.kind + " leave to rearm");
            v.position = pad;
            Check(v.TryHubAutoUnload(pad, 3, 5, false, 0, e, 0) == 0 &&
                  v.TryHubAutoUnload(pad, 3, 5, true, 7, e, 0) == 0 &&
                  v.TryHubAutoUnload(pad, 3, 5, true, -7, e, 0) == 0, v.kind + " driver and signed speed gates");
            Check(v.TryHubAutoUnload(pad, 3, 5, true, 1, e, 0) == 31 && v.unloadLock && e.wallet == prior + 387,
                  v.kind + " unload exactly once");
            v.cargo.batches.Add(ScrapBatch.CreateLoose(next++, 1, 25, false));
            Check(v.TryHubAutoUnload(pad, 3, 5, true, 0, e, 0) == 0 && v.cargo.TotalRawCount == 1, v.kind + " no repeat sale");
        }
    }

    // The template and the live snapshot must never share part instances.
    static Phase3SaveSnapshot Fresh()
    {
        var s = new Phase3SaveSnapshot { playerPos = Hub };
        for (int i = 0; i < 3; i++) s.vehicles.Add(Vehicle(i));
        for (int i = 0; i <= 12; i++)
        {
            var p = Part(100 + i, i < 6 ? 7 : 8);
            p.zoneId = 6;
            p.parentObjectId = 90;
            p.position = new Vec3(i + 1, 3, 20);
            p.chunkIndex = 10;
            s.parts.Add(p);
            if (i == 12) s.titan.corePartId = p.id;
            else s.titan.GetGroupIds(i / 3)[i % 3] = p.id;
        }
        var large = Part(200, 1);
        large.pieces = 164;
        s.parts.Add(large);
        s.parts.Add(Part(201, 2));
        s.titan.Bind(s.parts);
        return s;
    }

    static void Titan()
    {
        var s = Fresh();
        var template = Fresh().parts;
        var core = s.parts[12];
        Check(s.Validate(template) && s.titan.TotalRemainingArmorParts == 12 && core.isLocked, "fresh Titan locks");
        var hits = new List<Phase3DamageCandidate>();
        var results = new List<Phase3DamageResult>();
        bool advanced, unlocked;
        var plate = s.parts[0];
        plate.status.ApplyAcid(8);
        plate.ApplyHit(6, 100, DamageType.Blunt, DamageSourceKind.VehicleAttachment, true, true);
        Check(plate.EffectiveHardness == 7 && plate.hp == 100, "acid plus drill cannot bypass Titan armor");
        s.economy.startingGrant = s.economy.wallet = 3338200;
        for (int level = 2; level <= 8; level++) Check(s.economy.BuyNextTool(), "Titan test setup Lv." + level);

        // Every blast names all plates, the core and duplicate contacts. Reversing input must not spill damage.
        for (int i = 12; i >= 0; i--)
            hits.Add(new Phase3DamageCandidate { part = s.parts[i], rawDamage = 100 });
        hits.Add(hits[12]);
        for (int group = 0; group < 4; ++group)
        {
            int level = group < 2 ? 7 : 8;
            Phase3DamageResolver.ResolveBatchInto(hits, level - 1, DamageType.Quantum, DamageSourceKind.OrbitalStrike,
                2000, false, s.titan, results, out advanced, out unlocked);
            Check(results.Count == 0 && !advanced && !unlocked, "armor hardness group " + group);
            bool defer = group == 1;
            Phase3DamageResolver.ResolveBatchInto(hits, 8, DamageType.Quantum, DamageSourceKind.QuantumHandheld,
                2000, true, s.titan, results, out advanced, out unlocked, defer);
            if (defer)
            {
                Check(!advanced && !unlocked && s.titan.currentUnlockedGroup == 1 && s.parts[6].isLocked,
                      "deferred refresh keeps next armor locked");
                s.titan.RefreshAfterBatch(out advanced, out unlocked);
            }
            Check(results.Count == 3 && s.titan.RemainingInGroup(group) == 0 &&
                  s.titan.TotalRemainingArmorParts == 9 - group * 3, "one group per batch " + group);
            Check(advanced == (group < 3) && unlocked == (group == 3) && s.titan.currentUnlockedGroup == group + 1,
                  "group/core events " + group);
            Check(s.parts[(group + 1) * 3].hp == 100 && !s.parts[(group + 1) * 3].isLocked,
                  "next group untouched until next batch " + group);
            foreach (var r in results)
            {
                Check(r.part.titanGroup == group && r.broke && r.droppedPieces == 8 && r.produceCompressed,
                      "quantum armor drop " + r.part.id);
                s.economy.bag.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, r.droppedPieces, r.part.unitPrice, false));
                CompressionService.CompressInventory(s.economy.bag, ref s.nextBatchId);
                s.economy.SellInventory(s.economy.bag);
            }
            Check(s.Validate(template), "post-batch conservation " + group);
        }
        foreach (DamageSourceKind source in Enum.GetValues(typeof(DamageSourceKind)))
        {
            int level = source == DamageSourceKind.QuantumHandheld ? 7 : 8;
            Check(core.ApplyHit(level, 100, DamageType.Quantum, source, true, true) == 0 && core.hp == 100,
                  "core rejects " + source + " at level " + level);
        }
        Phase3DamageResolver.ResolveBatchInto(hits, 8, DamageType.Quantum, DamageSourceKind.QuantumHandheld,
            100, true, s.titan, results, out advanced, out unlocked);
        Check(results.Count == 1 && results[0].part == core && s.titan.coreDestroyed && !advanced && !unlocked,
              "direct Lv.8 quantum closes core without second unlock event");
        s.economy.bag.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, results[0].droppedPieces, core.unitPrice, false));
        Check(!s.Validate(template), "dead core cannot be saved without victory");
        s.victory = true;
        Check(s.Validate(template) && Math.Abs(s.ComputeClearRatio() - 13f / 15) < 0.0001f, "valid victory with scrap left");
        var restored = Decode(Encode(s));
        restored.titan.Bind(restored.parts);
        Check(restored.Validate(template) && restored.titan.coreDestroyed && restored.titan.TotalRemainingArmorParts == 0,
              "victory retains all four cleared groups and destroyed core after reload");
        int paidBefore = restored.economy.bag.TotalRawCount;
        Check(restored.parts[12].ApplyHit(8,100,DamageType.Quantum,DamageSourceKind.QuantumHandheld,true) == 0 &&
              restored.economy.bag.TotalRawCount == paidBefore, "destroyed core cannot pay twice after reload");

        var low = Part(1, 1);
        var high = Part(2, 1);
        low.parentObjectId = high.parentObjectId;
        hits.Clear();
        hits.Add(new Phase3DamageCandidate { part = low, rawDamage = 90 });
        hits.Add(new Phase3DamageCandidate { part = high, rawDamage = 40, isPrimary = true, hitWeakpoint = true });
        hits.Add(hits[1]);
        Phase3DamageResolver.ResolveBatchInto(hits, 1, DamageType.Blunt, DamageSourceKind.ToolNormal,
            80, false, null, results, out advanced, out unlocked);
        Check(results.Count == 2 && high.hp == 36 && low.hp == 84 && hits[0].part == low,
              "duplicate primary and weakpoint share one post-multiplier parent budget");
    }

    // The framework runner links Core only. Exercise the same bag, save and sale invariants
    // using fixed drop distributions. The editor audits the runtime splitter for every part.
    static void Scatter()
    {
        int[][] distributions = {
            new[] {1}, new[] {1,1}, new[] {2,2}, new[] {1,2,2}, new[] {3,4,4},
            new[] {3,3,3,3}, new[] {3,3,3,4}, new[] {10,10,11,11}, new[] {25,25,25,25}
        };
        foreach (int[] shares in distributions)
        foreach (bool refine in new[] {false,true})
        {
            int raw = 0;
            foreach (int n in shares) raw += n;
            const int price = 619; // Check rounding on a single refined unit, even across multiple sales.
            long baseValue = (long)raw*price;
            var s = Fresh();
            var template = Fresh().parts;
            var p = s.parts[13];
            // Pay 75/50/25% first. A one-piece remainder is a real four-piece starter crate.
            p.pieces = template[13].pieces = raw+3;
            p.unitPrice = template[13].unitPrice = price;
            int prior = p.ApplyHit(1,75,DamageType.Blunt,DamageSourceKind.ToolNormal,false);
            Check(prior == 3 && p.paidMask == 7, "all three threshold pieces paid before scatter " + raw);
            s.economy.bag.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++,prior,price,false));
            Check(s.economy.SellInventory(s.economy.bag) == prior && s.Validate(template), "partial sale " + raw);
            int dropped = p.ApplyHit(1,100,DamageType.Blunt,DamageSourceKind.ToolNormal,false);
            Check(dropped == raw && p.paidMask == 15 &&
                  p.ApplyHit(1,100,DamageType.Blunt,DamageSourceKind.ToolNormal,false) == 0,
                  "break pays only the remainder once, count " + raw);

            var source = new BatchInventory(raw);
            if (refine) source.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++,1,price,true));
            int normal = dropped - (refine ? 1 : 0);
            if (normal > 0) source.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++,normal,price,false));
            int groundRaw = 0;
            long groundValue = 0, groundRefined = 0;
            for (int i = 0; i < shares.Length; i++)
            {
                double angle = s.nextPileId*2.399963;
                float radius = shares.Length == 1 ? 0 : .72f+.34f*(i%3);
                var pile = new GroundPile2 {
                    pileId = s.nextPileId++, visualKind = p.pickupKind,
                    position = new Vec3(p.position.x + (float)Math.Cos(angle)*radius,p.position.y,
                                        p.position.z + (float)Math.Sin(angle)*radius)
                };
                int moved = BatchTransferService.TryTransfer(source,pile.stock,ref s.nextBatchId,shares[i]);
                Check(moved == shares[i] && pile.Valid && pile.stock.TotalRefinedBaseValue == (refine && i == 0 ? price : 0),
                      "only first nugget may contain exactly one refined piece " + raw + "/" + i);
                groundRaw += pile.stock.TotalRawCount;
                groundValue += pile.stock.TotalBaseValue;
                groundRefined += pile.stock.TotalRefinedBaseValue;
                s.groundPiles.Add(pile);
            }
            Check(source.TotalRawCount == 0 && groundRaw == dropped && groundValue == baseValue &&
                  groundRefined == (refine ? price : 0) && s.Validate(template), "scatter conservation " + raw);
            s = Decode(Encode(s));
            Check(s.Validate(template) && s.groundPiles.Count == shares.Length, "scatter save/reload " + raw);
            var e = s.economy;
            while (s.groundPiles.Count > 0)
            {
                int bag, car, drones;
                int moved = HaulerDroneService.RunSameFrameCollection(p.position,2,e.bag,false,Hub,0,null,null,
                    s.groundPiles,Hub,ref s.nextBatchId,out bag,out car,out drones);
                Check(moved > 0 && moved == bag && car == 0 && drones == 0 && s.Validate(template),
                      "pickup or partial pile transfer " + raw);
                Check(e.SellInventory(e.bag) == moved && s.Validate(template), "scatter sale " + raw);
            }
            long total = baseValue + (long)prior*price;
            Check(e.soldRawCount == p.pieces && e.soldBaseValue == total && e.soldBonusValue == groundRefined/4 &&
                  e.wallet == total + groundRefined/4, "refined bonus credited once across all sales " + raw);
        }
    }

    static void World()
    {
        Check(WorldChunkGrid.WorldSize == 390 && WorldChunkGrid.WorldHalfSize == 195 &&
              WorldChunkGrid.ChunkSize == 65 && WorldChunkGrid.GridDim == 6 &&
              WorldChunkGrid.TotalChunks == 36 && WorldChunkGrid.AllChunksMask == ((1UL << 36) - 1UL),
              "390m 6x6 world grid");
        for (int i = 0; i < 36; i++)
        {
            int ix = i % 6, iz = i / 6;
            var corner = new Vec3(-195 + 65 * ix, -8, -195 + 65 * iz);
            int x, z;
            Check(WorldChunkGrid.GetChunkCoords(corner, out x, out z) == i && x == ix && z == iz,
                  "inclusive chunk boundary " + i);
            corner.x += 64.99f;
            corner.z += 64.99f;
            corner.y = 15;
            ulong expectedMask = 0UL;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (ix + dx >= 0 && ix + dx < 6 && iz + dz >= 0 && iz + dz < 6)
                        expectedMask |= 1UL << ((iz + dz) * 6 + (ix + dx));
            ulong mask = WorldChunkGrid.ComputeActiveChunkMask(corner);
            Check(mask == expectedMask && WorldChunkGrid.IsChunkActive(mask, i), "neighbor mask chunk " + i);
        }
        Check(WorldChunkGrid.GetChunkIndex(new Vec3(-196, 0, -196)) == 0 &&
              WorldChunkGrid.GetChunkIndex(new Vec3(195, 0, 195)) == 35, "clamped 390m map edges");
        Check(WorldChunkGrid.GetLegacy260ChunkIndex(new Vec3(-130, 0, -130)) == 0 &&
              WorldChunkGrid.GetLegacy260ChunkIndex(new Vec3(129, 0, 129)) == 15, "legacy 260m chunk helper");
        Check(!WorldChunkGrid.IsChunkActive(ulong.MaxValue, -1) && !WorldChunkGrid.IsChunkActive(ulong.MaxValue, 36) &&
              !WorldChunkGrid.IsChunkActive(WorldChunkGrid.ComputeActiveChunkMask(new Vec3(-195, 0, -195)), 35),
              "inactive and invalid chunks");
        var landmarks = new[] { Hub, new Vec3(0, 0, -50), new Vec3(-85, 0, 0), new Vec3(85, 4.5f, 5),
            new Vec3(-85, 0, 90), new Vec3(90, -8, 90), new Vec3(0, 2.5f, 0) };
        var labels = new HashSet<string>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            var zone = WorldChunkGrid.GetZoneAt(landmarks[i]);
            Check((int)zone == i && labels.Add(WorldChunkGrid.GetZoneLabel(zone)), "world landmark " + i);
        }
        Check(WorldChunkGrid.GetZoneAt(new Vec3(54, 0, 50)) == WorldZone.T5_EnergyPit, "T5 rim staging transformers belong to T5");
    }

    static void DenseWorld()
    {
        var template = Fresh();
        var run = Fresh();
        var random = new Random(9839);
        while (template.parts.Count < 9839)
        {
            int i = template.parts.Count;
            var p = Part(i + 1000, random.Next(1, 9));
            p.position = new Vec3((float)random.NextDouble()*390-195, random.Next(-8, 12),
                                  (float)random.NextDouble()*390-195);
            if (i <= 47) p.position = new Vec3(-130 + (i-15)*8.125f, 0, -65);
            p.chunkIndex = WorldChunkGrid.GetChunkIndex(p.position);
            p.zoneId = 1 + i%6;
            p.displayName = "堆叠·废料 " + i;
            p.pickupKind = i%3;
            p.isWood = i%2 == 0;
            p.isLocked = i%17 == 0;
            template.parts.Add(p);
            run.parts.Add(Phase3SaveSnapshot.FreshPart(p));
        }
        Check(run.Validate(template.parts), "9839-part validation");
        var source = run.parts[27];
        source.hp = 37;
        source.meltStacks = 5;
        source.resonantMarked = true;
        source.paidMask = 3;
        source.status.ApplyCryo();
        source.status.ApplyAcid(Phase3Catalog.AcidGadgetSourceLevel);
        var copy = Phase3SaveSnapshot.FreshPart(source);
        Check(copy != source && copy.status != source.status && copy.hp == copy.maxHp &&
              copy.paidMask == 0 && copy.meltStacks == 0 && !copy.resonantMarked &&
              !copy.status.HasCryo && !copy.status.HasAcid && source.status.HasAcid &&
              copy.displayName == source.displayName, "fresh part owns independent defaults and name");
        run.parts[27] = copy;
        for (int i = 0; i < 13; i++) run.parts[i] = Phase3SaveSnapshot.FreshPart(template.parts[i]);
        run.titan.Bind(run.parts);
        Check(run.Validate(template.parts), "field copy round trip incl. 13 titan records");
        run.parts[9838].unitPrice++;
        Check(!run.Validate(template.parts), "late price edit rejected with warm validation cache");
        run.parts[9838].unitPrice--;
        run.parts[9838].hp = 0;
        run.parts[9838].paidMask = 15;
        Check(!run.Validate(template.parts), "paid tail cannot disappear");
        run.parts[9838] = Phase3SaveSnapshot.FreshPart(template.parts[9838]);
        run.titan.group3Ids[2] = run.parts[9838].id;
        Check(!run.Validate(template.parts), "ordinary id cannot replace indexed titan");
        run.titan.group3Ids[2] = template.titan.group3Ids[2];
        run.titan.corePartId = run.parts[6].id;
        Check(!run.Validate(template.parts), "stale core reference rejected");
        run.titan.corePartId = template.titan.corePartId;
        Check(run.Validate(template.parts) && run.Validate(template.parts), "no stale ids after failed validation");

        var grid = new Phase3PartGrid(run.parts.Count);
        grid.Build(run.parts);
        Check(Phase3PartGrid.GridSize == 48 && Phase3PartGrid.CellSize == 8.125f && grid.cellHead.Length == 2304 &&
              Phase3PartGrid.Coord(-196) == 0 && Phase3PartGrid.Coord(195) == 47 &&
              Phase3PartGrid.Coord(0) == 24, "48-square grid boundaries");
        int[] linked = new int[run.parts.Count];
        foreach (int first in grid.cellHead)
            for (int i = first; i >= 0; i = grid.partNext[i]) linked[i]++;
        Check(Array.TrueForAll(linked, n => n == 1), "every authored index linked once");
        float[] radii = { 2.4f, 4.5f, 5, 7.5f, 10.5f, 16.5f, 45, 0, 48 };
        for (int k = 0; k < 90; k++)
        {
            var center = k < 33 ? run.parts[15+k].position :
                new Vec3(random.Next(-205,206), random.Next(-9,10), random.Next(-205,206));
            float radius = radii[k%radii.Length], r2 = radius*radius;
            int count = grid.Query(center,radius,true);
            int j = 0;
            bool equal = true;
            for (int i = 0; i < run.parts.Count; i++)
            {
                while (j < count && grid.matches[j] < i) j++;
                if (j < count && grid.matches[j] == i) continue;
                var v = run.parts[i].position;
                float dx = v.x-center.x, dz = v.z-center.z;
                // XZ is a superset of the exact 3D, cone, scan and vertical support predicates.
                if (dx*dx+dz*dz <= r2) equal = false;
            }
            for (int i = 1; i < count; i++) equal &= grid.matches[i-1] < grid.matches[i];
            Check(equal, "no grid misses or reordered ties " + k);
        }
        run.parts[9838].position = new Vec3(-195, 5, 195);
        grid.Build(run.parts);
        run.parts[9838].position.y -= 4;
        int nFound = grid.Query(new Vec3(-195, 1, 195), 0);
        Check(Array.IndexOf(grid.matches, 9838, 0, nFound) >= 0, "rebuild after new run and vertical settling");

        var active = new Phase3StatusList(run.parts.Count);
        run.parts[25].status.ApplyAcid(Phase3Catalog.AcidGadgetSourceLevel);
        run.parts[26].status.ApplyCryo();
        run.parts[27].status.ApplyCryo();
        for (int i = 0; i < run.parts.Count; i++) active.Track(i,run.parts[i]);
        active.Track(25,run.parts[25]);
        Check(active.Count == 3, "restore active effects once despite refresh");
        run.parts[26].status.Clear();
        active.Track(26,run.parts[26]);
        Check(active.Count == 2 && active.activeStatusParts[1] == 27, "swap last into expired middle slot");
        run.parts[27].hp = 0;
        active.Track(27,run.parts[27]);
        active.Remove(27);
        Check(active.Count == 1 && active.activeStatusParts[0] == 25, "damaged part removed once");
        run.parts[25].status.Tick(6);
        active.Track(25,run.parts[25]);
        Check(active.Count == 0, "no idle status work");
        run.parts[25].status.ApplyCryo();
        active.Track(25,run.parts[25]);
        Check(active.Count == 1 && active.activeStatusParts[0] == 25, "reactivate after expiry");

        long[] bins = new long[8];
        for (int i = 15; i < run.parts.Count; i++)
            run.parts[i].paidMask = (1 << (i%5))-1;
        for (int level = 1; level <= 8; level++)
        {
            run.economy.highestToolLevel = level;
            foreach (long wallet in new long[] {0, 1100, 1250000, 3100000, 5000000})
            {
                run.economy.wallet = wallet;
                long liquid = wallet+1800, expected = wallet;
                for (int l = level; l < 8; l++)
                {
                    foreach (var p in run.parts)
                        if (p.zoneId <= 5 && !p.isLocked && p.requiredToolLevel <= l &&
                            (level == l || p.requiredToolLevel == l))
                            liquid += (long)(p.pieces-Phase2PartState.PaidPieces(p.paidMask,p.pieces))*p.unitPrice;
                    liquid -= Phase3Catalog.Tools[l].price;
                    expected = Math.Min(expected, liquid);
                }
                Check(run.OptionalBudget(wallet+1800,bins) == Math.Max(0,expected), "single pass reservation at " + level);
            }
        }
    }

    static void Perks()
    {
        var p = new Phase3PerkState();
        var replay = new Phase3PerkState();
        p.EvaluateMilestones(false, 0.064f);
        Check(!p.firstSaleGranted && p.pendingCount == 0 && !p.Choose(0), "no early draft");
        replay.EvaluateMilestones(true, 1);
        Check(replay.pendingCount == 15 && replay.draftsIssued == 15, "batched milestone catch-up");
        for (int i = 0; i < 15; i++)
        {
            float ratio = i * 0.065f;
            p.EvaluateMilestones(true, ratio);
            p.EvaluateMilestones(true, ratio);
            Check(p.Valid && p.pendingCount == 1 && p.draftsIssued == i + 1 && p.firstSaleGranted,
                  "idempotent milestone " + i);
            var c = p.currentChoices;
            Check(c.Length == 3 && new HashSet<int>(c).Count == 3 && !p.Choose(-1) && !p.Choose(3),
                  "unique offers and invalid slots " + i);
            for (int k = 0; k < 3; k++)
            {
                bool legal = i >= 13 ? c[k] == 15 + k : c[k] >= 0 && c[k] < (i == 0 ? 4 : 15) && !p.picked[c[k]];
                Check(legal && c[k] == replay.currentChoices[k], "seeded legal choice " + i + "/" + k);
            }
            int slot = i < 13 ? i % 3 : i - 13;
            Check(p.Choose(slot) && replay.Choose(slot) && p.pendingCount == 0 && p.draftsCompleted == i + 1 &&
                  (i >= 13 || p.picked[c[slot]]), "choose exactly once " + i);
        }
        p.EvaluateMilestones(true, 1);
        Check(p.Valid && p.draftsCompleted == 15 && p.pendingCount == 0 && !p.Choose(1) &&
              p.oneShotSaleBonusPct == 5 && p.oneShotNextHitBonus, "two fallback drafts and no sixteenth draft");
        bool cs, ch, csp;
        Check(p.ReplayHistory(out cs, out ch, out csp) && cs && ch && !csp, "full perk history replay");
        Check(p.WasPerkChosen(15) && p.WasPerkChosen(16) && !p.WasPerkChosen(17), "one-shot perk provenance");
        var history = Decode(Encode(new Phase3SaveSnapshot { perks = p })).perks;
        Check(history.ReplayHistory(out cs,out ch,out csp) && cs && ch && !csp, "15 drafts survive reload");
        history.chosenSlotHistory[14] = 2;
        Check(!history.ReplayHistory(out cs,out ch,out csp), "changed fallback slot cannot explain existing hit bonus");
        history.oneShotNextHitBonus = false;
        Check(history.ReplayHistory(out cs,out ch,out csp) && cs && !ch && csp, "sprint fallback provenance");
        history.chosenSlotHistory[0] = 3;
        Check(!history.ReplayHistory(out cs,out ch,out csp), "invalid opening draft slot rejected");
        // Verify P1-01 perk effects (cargo +20%, singularity isolated from global pickup) & P2-03 int.MinValue seed safety.
        var minSeedPerk = new Phase3PerkState { seed = int.MinValue };
        minSeedPerk.EvaluateMilestones(true, 0.20f);
        Check(minSeedPerk.Valid && minSeedPerk.Choose(0) && minSeedPerk.Choose(0), "int.MinValue seed safe");
        var pSingularity = new Phase3PerkState();
        pSingularity.picked[7] = true;
        Check(Math.Abs(pSingularity.PickupRadiusMultiplier - 1f) < 0.0001f &&
              Math.Abs(pSingularity.SingularityRadiusMultiplier - 1.2f) < 0.0001f, "singularity perk does not pollute walking magnet");
        var vBonus = Vehicle(1);
        var eBonus = new Phase3Economy { wallet = 500000 };
        Check(eBonus.BuyVehicle(vBonus), "buy mech for cargo bonus test");
        vBonus.ApplyCargoCapacityBonus(true);
        Check(vBonus.cargo.capacitySlots == 312 && vBonus.IsValid(true) && !vBonus.IsValid(false), "cargo perk +20% tier 0");
        Check(eBonus.BuyVehicleCargoUpgrade(vBonus, true) && vBonus.cargo.capacitySlots == 720 && vBonus.IsValid(true), "cargo perk +20% tier 1");
        Check(Phase3Catalog.AcidGadgetSourceLevel == 3, "acid gadget fixed source level");
    }

    static string Encode(Phase3SaveSnapshot s)
    {
        using (var stream = new MemoryStream())
        {
            Json.WriteObject(stream, s);
            return Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    static Phase3SaveSnapshot Decode(string text)
    {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)))
            return (Phase3SaveSnapshot)Json.ReadObject(stream);
    }

    static Phase3SaveSnapshot Populated(List<Phase3PartState> template)
    {
        var s = Fresh();
        var e = s.economy;
        e.wallet = e.startingGrant = 600000;
        Check(e.BuyNextTool() && e.BuySortingUpgrade() && e.BuyGadget(Phase2Gadget.C4), "purchase setup");
        s.equippedToolIndex = 1;
        for (int i = 0; i < 3; i++) Check(e.BuyVehicle(s.vehicles[i]), "vehicle purchase " + i);
        for (int i = 0; i < 4; i++) Check(e.BuyDrone(s.drones, Hub, ref s.nextDroneId), "drone purchase " + i);
        Check(!e.BuyDrone(s.drones, Hub, ref s.nextDroneId) && s.nextDroneId == 5, "four-drone cap");
        var p = s.parts[13];
        var pile = new GroundPile2 { pileId = s.nextPileId++, position = p.position };
        int count = p.ApplyHit(1, 100, DamageType.Blunt, DamageSourceKind.ToolNormal, false);
        pile.stock.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, count, p.unitPrice, false));
        s.groundPiles.Add(pile);
        Check(s.Validate(template), "full ground yield");
        Check(BatchTransferService.TryTransfer(pile.stock, e.bag, ref s.nextBatchId) == 12 &&
              e.SellInventory(e.bag) == 12 && e.soldBaseValue == 120 && e.soldBonusValue == 3, "first sale");
        for (int i = 0; i < 3; i++)
        {
            var v = s.vehicles[i];
            Check(BatchTransferService.TryTransfer(pile.stock, v.cargo, ref s.nextBatchId, 12) == 12, "cargo transfer " + i);
            v.RecallToGarage();
        }
        Check(s.vehicles[1].CompressCargo(ref s.nextBatchId) == 1 && s.Validate(template), "saved compressed cargo");
        for (int i = 0; i < s.drones.Count; i++) s.drones[i].position = p.position;
        int bag, vehicle, drones;
        Phase3DroneService.RunSameFrameCollection(p.position, 2, e.bag, false, Hub, 0, null, s.drones, s.groundPiles,
            Hub, ref s.nextBatchId, out bag, out vehicle, out drones);
        Check(bag == 12 && vehicle == 0 && drones == 96 && pile.stock.TotalRawCount == 8, "four returning 24-slot drones and bag");
        Check(CompressionService.CollapseLoosePiles(s.groundPiles, p.position, 5, ref s.nextBatchId, ref s.nextPileId) == 1 &&
              CompressionService.CollapseLoosePiles(s.groundPiles, p.position, 5, ref s.nextBatchId, ref s.nextPileId) == 0,
              "black hole leaves existing compressed pile unchanged");
        p = s.parts[14];
        p.status.ApplyCryo();
        p.status.ApplyAcid(Phase3Catalog.AcidGadgetSourceLevel);
        p.status.Tick(0.25f);
        p.meltStacks = 2;
        p.resonantMarked = true;
        count = p.ApplyHit(2, 50, DamageType.Cut, DamageSourceKind.ToolNormal, false);
        var loose = new GroundPile2 { pileId = s.nextPileId++, position = p.position };
        loose.stock.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, count, p.unitPrice, true));
        s.groundPiles.Add(loose);
        Check(e.ConsumeGadget(Phase2Gadget.C4), "C4 consumed once");
        s.activeC4s.Add(new C4ChargeState { chargeId = s.nextChargeId++, targetPartId = p.id,
            fallbackPosition = p.position, hardnessCap = 3, remainingFuse = 1.75f });
        s.perks.EvaluateMilestones(true, s.ComputeClearRatio());
        Check(count == 2 && s.perks.pendingCount == 2 && s.Validate(template), "sold + bag + vehicles + drones + ground");
        return s;
    }

    static void SaveAndRecovery()
    {
        var template = Fresh().parts;
        var fresh = Fresh();
        Check(fresh.Validate(template) && !fresh.Validate(null), "new game and missing authoring");
        var s = Populated(template);
        string payload = Encode(s);
        var copy = Decode(payload);
        Check(copy.Validate(template), "populated JSON round trip");
        copy.titan.Bind(copy.parts);
        Check(copy.titan.TotalRemainingArmorParts == 12 && copy.drones[3].phase == DronePhase.Returning &&
              copy.parts[14].status.acidNextTickDelay == 0.75f && copy.activeC4s[0].remainingFuse == 1.75f &&
              copy.vehicles[1].unloadLock && copy.perks.currentChoices[1] == s.perks.currentChoices[1], "resumable state");

        // Decode independently for each mutation to ensure one rejection cannot mask a later regression.
        Action<string, Action<Phase3SaveSnapshot>> reject = (label, mutate) => {
            var bad = Decode(payload);
            mutate(bad);
            Check(!bad.Validate(template), "reject " + label);
        };
        reject("wrong schema", x => x.schemaVersion = 2);
        reject("out of bounds", x => x.playerPos.z = 198);
        var edgePlayer = Decode(payload);
        edgePlayer.playerPos.z = 196;
        Check(edgePlayer.Validate(template), "accept 196m within 197m expanded bound");
        reject("missing part", x => x.parts.RemoveAt(4));
        reject("reordered parts", x => x.parts.Reverse());
        reject("moved part horizontally", x => x.parts[13].position.x += 1);
        reject("lifted part upward", x => x.parts[13].position.y += 0.5f);
        var settled = Decode(payload);
        settled.parts[13].position.y = -0.5f; // Stacked prop settled down under gravity
        Check(settled.Validate(template), "allow downward gravity settle on stacked parts");
        reject("hardness", x => x.parts[13].requiredToolLevel++);
        reject("unit price", x => x.parts[13].unitPrice++);
        reject("HP NaN", x => x.parts[14].hp = float.NaN);
        reject("paid mask", x => x.parts[14].paidMask = 1);
        reject("invalid acid timer", x => x.parts[14].status.acidNextTickDelay = 4);
        reject("invalid melt", x => x.parts[14].meltStacks = 6);
        reject("unearned wallet", x => x.economy.wallet++);
        reject("inflated quote", x => { x.economy.soldBonusValue += 50; x.economy.wallet += 50; });
        reject("raw count only", x => x.economy.soldRawCount++);
        reject("base value only", x => x.economy.bag.batches[0].items[0].unitBasePrice++);
        reject("oversized bag", x => x.economy.bag.capacitySlots++);
        reject("tool not owned", x => x.equippedToolIndex = 2);
        reject("lost cargo", x => x.vehicles[2].cargo.Clear());
        reject("unowned vehicle cargo", x => x.vehicles[0].owned = false);
        reject("vehicle capacity", x => x.vehicles[0].cargoTier++);
        reject("duplicate vehicle", x => x.vehicles[2] = x.vehicles[0]);
        reject("duplicate batch inside compressed cargo", x =>
            x.vehicles[1].cargo.batches[0].items[0].batchId = x.economy.bag.batches[0].batchId);
        reject("duplicate pile", x => x.groundPiles[0].pileId = x.groundPiles[1].pileId);
        reject("missing drone", x => x.drones.RemoveAt(0));
        reject("duplicate drone", x => x.drones[3].droneId = x.drones[0].droneId);
        var seekingCarry = Decode(payload);
        seekingCarry.drones[0].phase = DronePhase.Seeking;
        Check(seekingCarry.Validate(template), "seeking drone carrying cargo allowed in phase 3 sweep");
        reject("invalid drone sweep wait", x => x.drones[0].sweepWaitSeconds = 5.1f);
        reject("forged drone cargo capacity", x => x.drones[0].cargo.capacitySlots = 8);
        reject("excess gadget", x => x.economy.gadgetCounts[3] = Phase3Catalog.MaxCarryPerConsumable + 1);
        reject("unknown C4 target", x => x.activeC4s[0].targetPartId = 9999);
        reject("invalid C4 fuse", x => x.activeC4s[0].remainingFuse = -1);
        reject("batch counter reuse", x => x.nextBatchId--);
        reject("pile counter reuse", x => x.nextPileId--);
        reject("drone counter reuse", x => x.nextDroneId--);
        reject("drone counter jump", x => x.nextDroneId++);
        reject("charge counter reuse", x => x.nextChargeId--);
        reject("forged acid caster level", x => x.parts[14].status.acidCasterLevel = 8);
        reject("forged loose sub-batch ID", x => x.economy.bag.batches[0].items[0].batchId = 999);
        reject("forged premature oneShotSaleBonusPct", x => x.perks.oneShotSaleBonusPct = 5);
        reject("forged premature oneShotNextHitBonus", x => x.perks.oneShotNextHitBonus = true);
        reject("forged picked perk history", x => { x.perks.Choose(0); x.perks.picked[0] = !x.perks.picked[0]; });
        reject("pending count", x => x.perks.pendingCount++);
        reject("missing offer", x => x.perks.currentChoices = new int[0]);
        reject("duplicate armor ID", x => x.titan.group1Ids[1] = x.titan.group1Ids[0]);
        reject("premature armor unlock", x => x.parts[3].isLocked = false);
        reject("damage to locked armor", x => x.parts[3].hp = 99);
        reject("premature core unlock", x => { x.titan.coreUnlocked = true; x.parts[12].isLocked = false; });
        reject("false victory", x => x.victory = true);
        reject("forged migratedDraftFloor above draftsIssued", x => x.migratedDraftFloor = x.perks.draftsIssued + 1);
        reject("forged migratedDraftFloor on zero sales", x => {
            var z = Decode(Encode(fresh));
            z.migratedDraftFloor = 1;
            Check(!z.Validate(template), "forged migratedDraftFloor zero sales");
            x.migratedDraftFloor = -1;
        });

        // Lossless prefix-layout save expansion (e.g., 9,839 parts -> ~16,000 parts):
        // preserves wallet, cleared parts, perks, vehicles, and strict conservation!
        var expandedTemplate = new List<Phase3PartState>(template.Count + 12);
        for (int i = 0; i < template.Count; i++) expandedTemplate.Add(template[i]);
        for (int extra = 0; extra < 12; extra++)
        {
            expandedTemplate.Add(new Phase3PartState {
                id = 5000 + extra, parentObjectId = 6000 + extra, zoneId = 1, requiredToolLevel = 1,
                maxHp = 24, hp = 24, pieces = 3, unitPrice = 2, pickupKind = 0,
                chunkIndex = WorldChunkGrid.GetChunkIndex(new Vec3(-40f + extra * 3f, 0f, -60f)),
                displayName = "新增密堆 #" + extra, position = new Vec3(-40f + extra * 3f, 0f, -60f)
            });
        }
        var migrated = Decode(payload);
        Check(migrated.TryExpandFromPrefix(expandedTemplate), "lossless prefix save expansion succeeds");
        Check(migrated.parts.Count == expandedTemplate.Count, "expanded part count matches new world");
        Check(migrated.economy.wallet == s.economy.wallet && migrated.economy.soldRawCount == s.economy.soldRawCount,
            "wallet and sold history preserved across expansion");
        Check(migrated.perks.draftsIssued == s.perks.draftsIssued && migrated.migratedDraftFloor == s.perks.draftsIssued,
            "earned milestone draft floor preserved across expansion");
        Check(migrated.parts[13].hp == 0f && migrated.parts[template.Count].hp == 24f && migrated.parts[template.Count].paidMask == 0,
            "original broken parts stay broken and new parts start intact");
        Check(migrated.Validate(expandedTemplate), "expanded save passes full conservation check");

        var tamperedOld = Decode(payload);
        tamperedOld.economy.wallet += 1;
        Check(!tamperedOld.TryExpandFromPrefix(expandedTemplate), "tampered old save rejected by prefix expansion");

        var wrongPrefix = new List<Phase3PartState>(expandedTemplate);
        wrongPrefix[0] = Phase3SaveSnapshot.FreshPart(expandedTemplate[0]);
        wrongPrefix[0].id = 99999;
        var mismatchedOld = Decode(payload);
        Check(!mismatchedOld.TryExpandFromPrefix(wrongPrefix), "mismatched prefix layout rejected");

        string dir = Path.Combine(Path.GetTempPath(), "Scrap Phase3 " + Guid.NewGuid().ToString("N"));
        var storage = new Phase2AtomicSaveStorage(dir, "phase3_world.json");
        Func<string, Phase3SaveSnapshot> load = text => {
            var candidate = Decode(text);
            return candidate.Validate(template) ? candidate : null;
        };
        try
        {
            Check(storage.LoadWithBackup(load) == null, "no prior save");
            Check(!File.Exists(storage.SavePath) && !File.Exists(storage.BackupPath) && !File.Exists(storage.TempPath),
                  "checking Continue on first launch creates no save");
            storage.WriteAtomic(Encode(fresh));
            var firstRun = storage.LoadWithBackup(load);
            Check(firstRun != null && firstRun.ComputeClearRatio() == 0 && firstRun.economy.soldRawCount == 0 &&
                  firstRun.economy.wallet == 0 && firstRun.equippedToolIndex == 0 && firstRun.economy.highestToolLevel == 1,
                  "new run is immediately resumable with first steps eligible");
            Check(firstRun.groundPiles.Count == 0 && firstRun.activeC4s.Count == 0 && firstRun.drones.Count == 0 &&
                  firstRun.perks.pendingCount == 0 && firstRun.perks.draftsCompleted == 0 && !firstRun.victory,
                  "no pending charges, pickups, drone cargo or draft from another run");
            foreach (var vehicle in firstRun.vehicles)
                Check(!vehicle.owned && vehicle.cargo.TotalRawCount == 0 &&
                      Vec3.SqrDistance(vehicle.position,vehicle.garageSlotPos) == 0, "new run garage " + vehicle.kind);
            storage.WriteAtomic(payload);
            var preview = storage.LoadWithBackup(load);
            Check(preview != null && !storage.RecoveredFromBackup && preview.economy.wallet == s.economy.wallet &&
                  preview.ComputeClearRatio() == 1f/template.Count && preview.perks.pendingCount == 2,
                  "Continue uses primary progress and retains queued choices");
            Check(File.ReadAllText(storage.SavePath) == payload && File.ReadAllText(storage.BackupPath) == Encode(fresh),
                  "reading title progress leaves both slots untouched");
            copy.economy.wallet++;
            storage.WriteAtomic(Encode(copy)); // Valid JSON with an invalid ledger.
            var restored = storage.LoadWithBackup(load);
            Check(storage.RecoveredFromBackup && restored != null && restored.economy.wallet == s.economy.wallet,
                  "recover semantic corruption");
            storage.WriteAtomic(Encode(restored));
            Check(!storage.RecoveredFromBackup && File.ReadAllText(storage.BackupPath) == payload &&
                  !File.Exists(storage.TempPath), "repair does not rotate corrupt primary into backup");
            File.Delete(storage.SavePath);
            var backupOnly = storage.LoadWithBackup(load);
            Check(storage.RecoveredFromBackup && backupOnly != null && backupOnly.economy.wallet == s.economy.wallet &&
                  !File.Exists(storage.SavePath), "Continue with only a backup does not eagerly create a primary");
            storage.WriteAtomic(File.ReadAllText(storage.BackupPath));
            Check(!storage.RecoveredFromBackup && File.ReadAllText(storage.SavePath) == payload &&
                  File.ReadAllText(storage.BackupPath) == payload, "backup-only run promoted intact before archival");
            File.WriteAllText(storage.SavePath, "{");
            File.WriteAllText(storage.BackupPath, "[");
            bool refused = false;
            try { storage.LoadWithBackup(load); }
            catch (InvalidDataException) { refused = true; }
            Check(refused && File.ReadAllText(storage.SavePath) == "{" && File.ReadAllText(storage.BackupPath) == "[",
                  "both corrupt files preserved");
        }
        finally
        {
            File.Delete(storage.TempPath);
            File.Delete(storage.SavePath);
            File.Delete(storage.BackupPath);
            Directory.Delete(dir);
        }
    }

    static Phase3SaveSnapshot SnapshotFromCatalog(Phase3WorldCatalogData cat, int prefixCount = -1, bool legacy260Chunks = false)
    {
        int count = prefixCount > 0 ? prefixCount : cat.template.Count;
        var s = new Phase3SaveSnapshot { playerPos = Hub };
        for (int i = 0; i < 3; i++) s.vehicles.Add(Vehicle(i));
        s.parts.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            var fp = Phase3SaveSnapshot.FreshPart(cat.template[i]);
            if (legacy260Chunks) fp.chunkIndex = WorldChunkGrid.GetLegacy260ChunkIndex(fp.position);
            s.parts.Add(fp);
        }
        Array.Copy(cat.group0Ids, s.titan.group0Ids, 3);
        Array.Copy(cat.group1Ids, s.titan.group1Ids, 3);
        Array.Copy(cat.group2Ids, s.titan.group2Ids, 3);
        Array.Copy(cat.group3Ids, s.titan.group3Ids, 3);
        s.titan.corePartId = cat.corePartId;
        s.titan.Bind(s.parts);
        return s;
    }

    static void ArenaAndCatalogParity()
    {
        Check(WorldChunkGrid.WorldSize == 390f && WorldChunkGrid.GridDim == 6 &&
              WorldChunkGrid.TotalChunks == 36 && WorldChunkGrid.AllChunksMask == ((1UL << 36) - 1UL) &&
              Phase3PartGrid.GridSize == 48 && Phase3PartGrid.CellSize == 8.125f,
              "arena and spatial grid constants");

        var catA = Phase3WorldCatalog.BuildCatalog();
        var catB = Phase3WorldCatalog.BuildCatalog();
        int n = catA.template.Count;
        Check(n > Phase3WorldCatalog.PrefixV2PartCount && n == 27846 &&
              catB.template.Count == n && catA.placements.Length == n && catB.placements.Length == n,
              "expanded catalog count (" + n + ") and deterministic length");

        for (int i = 0; i < n; i++)
        {
            var a = catA.template[i];
            var b = catB.template[i];
            var pa = catA.placements[i];
            var pb = catB.placements[i];
            if (a.id != i + 1 || a.id != b.id || a.parentObjectId != b.parentObjectId ||
                a.zoneId != b.zoneId || a.requiredToolLevel != b.requiredToolLevel ||
                a.maxHp != b.maxHp || a.pieces != b.pieces || a.unitPrice != b.unitPrice ||
                a.chunkIndex != b.chunkIndex || a.chunkIndex != WorldChunkGrid.GetChunkIndex(a.position) ||
                Vec3.SqrDistance(a.position, b.position) > 0f ||
                pa.prefabKind != pb.prefabKind || pa.scale != pb.scale || pa.yawDeg != pb.yawDeg)
            {
                Check(false, "catalog determinism / chunk parity mismatch at index " + i);
            }
        }
        Check(true, "catalog deterministic parity and 6x6 chunkIndex across all " + n + " parts");

        long sumHp1 = 0, sumPcs1 = 0, sumPrice1 = 0;
        for (int i = 0; i < Phase3WorldCatalog.PrefixV1PartCount; i++)
        {
            var p = catA.template[i];
            sumHp1 += p.maxHp;
            sumPcs1 += p.pieces;
            sumPrice1 += p.unitPrice;
        }
        var lastV1 = catA.template[Phase3WorldCatalog.PrefixV1PartCount - 1];
        Check(sumHp1 == 16554062L && sumPcs1 == 47227L && sumPrice1 == 727247L &&
              lastV1.id == 9839 && lastV1.parentObjectId == 9000 && lastV1.zoneId == 6 &&
              lastV1.requiredToolLevel == 8 && lastV1.maxHp == 450000 && lastV1.pieces == 40 && lastV1.unitPrice == 4000,
              "1..9839 prefix checksum and final record parity");

        long sumHp2 = sumHp1, sumPcs2 = sumPcs1, sumPrice2 = sumPrice1;
        for (int i = Phase3WorldCatalog.PrefixV1PartCount; i < Phase3WorldCatalog.PrefixV2PartCount; i++)
        {
            var p = catA.template[i];
            sumHp2 += p.maxHp;
            sumPcs2 += p.pieces;
            sumPrice2 += p.unitPrice;
        }
        var lastV2 = catA.template[Phase3WorldCatalog.PrefixV2PartCount - 1];
        Check(sumHp2 == 22406778L && sumPcs2 == 70793L && sumPrice2 == 1046135L &&
              lastV2.id == 16462 && lastV2.parentObjectId == 4281 && lastV2.zoneId == 5 &&
              lastV2.requiredToolLevel == 7 && lastV2.maxHp == 8200 && lastV2.pieces == 8 && lastV2.unitPrice == 410,
              "1..16462 prefix checksum and final record parity");

        bool zonesAligned = true;
        bool expPropsValid = true;
        for (int i = Phase3WorldCatalog.PrefixV2PartCount; i < n; i++)
        {
            var p = catA.template[i];
            if (p.zoneId != (int)WorldChunkGrid.GetZoneAt(p.position)) zonesAligned = false;
            if (catA.placements[i].prefabKind >= Phase3WorldCatalog.ScrapPrefabCount ||
                p.unitPrice < 1 || p.unitPrice > 10000 || p.pieces < 3 || p.maxHp <= 0)
                expPropsValid = false;
        }
        Check(zonesAligned && expPropsValid, "expansion zone alignment and LOD2 scrap prefab parity");

        var freshFull = SnapshotFromCatalog(catA);
        Check(freshFull.Validate(catA.template), "full expanded catalog snapshot validates cleanly");

        // Full 7-gate CheckProgression closure across T1..T5 (0 perks, 0 sorting, 0 grants)
        long[] gateRevenue = new long[8];
        for (int i = 0; i < n; i++)
        {
            var p = catA.template[i];
            if (p.zoneId <= 5 && !p.isLocked && p.requiredToolLevel >= 1 && p.requiredToolLevel <= 7)
                gateRevenue[p.requiredToolLevel] += (long)p.pieces * p.unitPrice;
        }
        long cumulativeCash = 0;
        for (int gate = 1; gate <= 7; gate++)
        {
            cumulativeCash += gateRevenue[gate];
            long nextToolPrice = Phase3Catalog.Tools[gate].price;
            Check(cumulativeCash >= nextToolPrice,
                  "7-gate progression closure at Lv." + (gate + 1) + " (" + cumulativeCash + " >= " + nextToolPrice + ")");
            cumulativeCash -= nextToolPrice;
        }

        // 4-5 hour playthrough pacing validation (Act 1..8)
        var actMinutes = new float[8];
        float estMinutes = Phase3PlaythroughPacing.EstimateMinutes(catA.template, actMinutes);
        float estHours = Phase3PlaythroughPacing.EstimateHours(catA.template);
        Check(estMinutes >= 240f && estMinutes <= 300f &&
              estHours >= 4.0f && estHours <= 5.0f &&
              Math.Abs(estMinutes - Phase3PlaythroughPacing.EstimateMinutes(catA.template)) < 0.01f,
              "playthrough pacing calibrated to 4-5h (" + estMinutes.ToString("F2") + "m / " + estHours.ToString("F2") + "h)");
        for (int act = 0; act < 8; act++)
        {
            Check(actMinutes[act] >= 10f,
                  "Act " + (act + 1) + " pacing >= 10m (" + actMinutes[act].ToString("F2") + "m)");
        }
    }

    static Phase3SaveSnapshot BuildLegacyPrefixSave(Phase3WorldCatalogData cat, int prefixCount, bool withCargoPerk)
    {
        var s = SnapshotFromCatalog(cat, prefixCount, true);
        s.playerPos = new Vec3(-82f, 0f, 18f);
        s.economy.bagTier = 3;
        s.economy.bag = new BatchInventory(Phase3Catalog.LegacyBagCapacities[3]);
        s.economy.highestToolLevel = 3;
        s.equippedToolIndex = 2;

        if (withCargoPerk)
        {
            s.runSeed = 202600;
            s.perks.seed = 202600;
        }

        int[] legacyVehicleTiers = { 1, 2, 0 };
        for (int i = 0; i < 3; i++)
        {
            var v = s.vehicles[i];
            v.owned = true;
            v.cargoTier = legacyVehicleTiers[i];
            int legacyBase = VehicleCatalog.LegacyCargoCapacities[i][v.cargoTier];
            int legacyCap = withCargoPerk ? (legacyBase * 120) / 100 : legacyBase;
            v.cargo = new BatchInventory(legacyCap);
            v.position = new Vec3(-40f + i * 25f, 0f, 10f);
            v.yawDegrees = 35f + i * 15f;
        }

        s.economy.ownedDrones = 2;
        s.drones.Add(new HaulerDroneState
        {
            droneId = 1, phase = DronePhase.Idle, position = new Vec3(-80f, 2f, 18f),
            cargo = new BatchInventory(Phase3Catalog.LegacyDroneCargoCapacity)
        });
        s.drones.Add(new HaulerDroneState
        {
            droneId = 2, phase = DronePhase.Returning, returnRemainingSeconds = 12f,
            position = new Vec3(-40f, 4f, -30f),
            cargo = new BatchInventory(Phase3Catalog.LegacyDroneCargoCapacity)
        });
        s.nextDroneId = 3;

        // Break real prefix parts and account every piece across sold + bag + drone
        int[] breakIndices = prefixCount > 10000 ? new[] { 0, 500, 10000 } : new[] { 0, 500 };
        int bagTarget = 0;
        for (int b = 0; b < breakIndices.Length; b++)
        {
            var part = s.parts[breakIndices[b]];
            int dropped = part.ApplyHit(s.economy.highestToolLevel, part.maxHp + 10f, DamageType.Blunt, DamageSourceKind.ToolNormal, false);
            if (b == 0)
            {
                s.economy.bag.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, dropped, part.unitPrice, false));
                bagTarget = dropped;
            }
            else if (b == 1)
            {
                s.drones[1].cargo.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, dropped, part.unitPrice, false));
            }
            else
            {
                var tmp = new BatchInventory(64);
                tmp.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, dropped, part.unitPrice, false));
                s.economy.SellInventory(tmp);
            }
        }
        if (prefixCount <= 10000)
        {
            // Ensure firstSaleGranted == true for 9839 prefix as well
            var extraPart = s.parts[1];
            int extraDrop = extraPart.ApplyHit(1, extraPart.maxHp + 1f, DamageType.Blunt, DamageSourceKind.ToolNormal, false);
            var tmp = new BatchInventory(64);
            tmp.batches.Add(ScrapBatch.CreateLoose(s.nextBatchId++, extraDrop, extraPart.unitPrice, false));
            s.economy.SellInventory(tmp);
        }
        Check(bagTarget > 0, "legacy prefix test setup broke starter part");

        s.economy.spentTotal = 50000;
        s.economy.startingGrant = s.economy.wallet + s.economy.spentTotal - s.economy.soldBaseValue - s.economy.soldBonusValue;
        if (s.economy.startingGrant < 0)
        {
            s.economy.wallet += -s.economy.startingGrant;
            s.economy.startingGrant = 0;
        }
        s.perks.EvaluateMilestones(true, s.ComputeClearRatio());
        if (withCargoPerk) Check(s.perks.Choose(2) && s.perks.HasVehicleCargoBonus, "legitimate cargo perk draft");
        return s;
    }

    static void RealPrefixMigrationAndTamper()
    {
        var cat = Phase3WorldCatalog.BuildCatalog();

        int[] prefixSizes = { Phase3WorldCatalog.PrefixV1PartCount, Phase3WorldCatalog.PrefixV2PartCount };
        bool[] perkFlags = { false, true };
        for (int idx = 0; idx < prefixSizes.Length; idx++)
        {
            int prefixCount = prefixSizes[idx];
            bool withCargoPerk = perkFlags[idx];
            var legacy = BuildLegacyPrefixSave(cat, prefixCount, withCargoPerk);
            string json = Encode(legacy);
            var migrated = Decode(json);
            migrated.titan.Bind(migrated.parts);

            Check(migrated.TryExpandFromPrefix(cat.template),
                  "real legacy prefix expansion " + prefixCount + " -> " + cat.template.Count);
            Check(migrated.parts.Count == cat.template.Count, "expanded part count " + prefixCount);
            Check(migrated.parts[0].chunkIndex == cat.template[0].chunkIndex &&
                  migrated.parts[prefixCount - 1].chunkIndex == cat.template[prefixCount - 1].chunkIndex,
                  "legacy 4x4 chunkIndex remapped to 6x6 for " + prefixCount);
            Check(migrated.economy.bag.capacitySlots == Phase3Catalog.BagCapacities[3],
                  "legacy bag capacity upgraded to 104");
            int expectedTrikeCap = withCargoPerk ? (220 * 120) / 100 : 220;
            int expectedMechCap = withCargoPerk ? (1200 * 120) / 100 : 1200;
            int expectedSkiffCap = withCargoPerk ? (480 * 120) / 100 : 480;
            Check(migrated.vehicles[0].cargo.capacitySlots == expectedTrikeCap &&
                  migrated.vehicles[1].cargo.capacitySlots == expectedMechCap &&
                  migrated.vehicles[2].cargo.capacitySlots == expectedSkiffCap,
                  "legacy vehicle capacities upgraded losslessly " + prefixCount);
            Check(migrated.drones[0].cargo.capacitySlots == 24 && migrated.drones[1].cargo.capacitySlots == 24,
                  "legacy 8-slot drones upgraded to 24-slot");
            Check(Vec3.SqrDistance(migrated.playerPos, legacy.playerPos) == 0f &&
                  Vec3.SqrDistance(migrated.vehicles[1].position, legacy.vehicles[1].position) == 0f &&
                  migrated.economy.wallet == legacy.economy.wallet &&
                  migrated.economy.highestToolLevel == legacy.economy.highestToolLevel &&
                  migrated.parts[0].hp == 0f && migrated.parts[prefixCount].hp == cat.template[prefixCount].maxHp,
                  "coordinates, wallet, tools, perks, and cleared progress preserved " + prefixCount);
            Check(migrated.Validate(cat.template), "migrated save passes full Validate " + prefixCount);
        }

        // Tamper resistance during UpgradeLegacyCapacities + TryExpandFromPrefix
        var baseLegacy = BuildLegacyPrefixSave(cat, Phase3WorldCatalog.PrefixV2PartCount, false);
        string baseLegacyJson = Encode(baseLegacy);

        var forgedBag = Decode(baseLegacyJson);
        forgedBag.economy.bag.capacitySlots = Phase3Catalog.LegacyBagCapacities[3] + 1;
        forgedBag.UpgradeLegacyCapacities();
        Check(forgedBag.economy.bag.capacitySlots == Phase3Catalog.LegacyBagCapacities[3] + 1 &&
              !forgedBag.TryExpandFromPrefix(cat.template), "forged legacy bag capacity rejected");

        var forgedDrone = Decode(baseLegacyJson);
        forgedDrone.drones[0].cargo.capacitySlots = Phase3Catalog.LegacyDroneCargoCapacity + 1;
        forgedDrone.UpgradeLegacyCapacities();
        Check(forgedDrone.drones[0].cargo.capacitySlots == Phase3Catalog.LegacyDroneCargoCapacity + 1 &&
              !forgedDrone.TryExpandFromPrefix(cat.template), "forged legacy drone capacity rejected");

        var forgedVehicle = Decode(baseLegacyJson);
        forgedVehicle.vehicles[1].cargo.capacitySlots = VehicleCatalog.LegacyCargoCapacities[1][2] + 1;
        Check(!forgedVehicle.TryExpandFromPrefix(cat.template), "forged legacy vehicle capacity rejected");

        var forgedGadget = Decode(baseLegacyJson);
        forgedGadget.economy.gadgetCounts[0] = Phase3Catalog.MaxCarryPerConsumable + 1;
        Check(!forgedGadget.TryExpandFromPrefix(cat.template), "forged gadget count > 5 rejected");

        var validGadget = Decode(baseLegacyJson);
        validGadget.economy.gadgetCounts[0] = Phase3Catalog.MaxCarryPerConsumable;
        Check(validGadget.TryExpandFromPrefix(cat.template), "gadget count == 5 accepted");

        var oobPos = SnapshotFromCatalog(cat);
        oobPos.playerPos = new Vec3(0f, 0f, 197.1f);
        Check(!oobPos.Validate(cat.template), "playerPos > 197f rejected");
        oobPos.playerPos = new Vec3(-196f, 0f, 196f);
        Check(oobPos.Validate(cat.template), "playerPos within 197f accepted");
    }

    static void Phase3DroneOverhaul()
    {
        Check(Phase3DroneService.DroneCargoCapacity == 24 &&
              Phase3DroneService.MinReturnSeconds == 3.5f &&
              Phase3DroneService.MaxReturnSeconds == 12.0f &&
              Phase3DroneService.SweepWaitTimeoutSeconds == 1.8f &&
              Phase3DroneService.AutoCompressSlotThreshold == 18,
              "Phase 3 drone constants");

        // HaulerDroneState.IsValid(phase3Mode) vs Phase 2 mode
        var d3 = new HaulerDroneState
        {
            droneId = 1, phase = DronePhase.Seeking, position = new Vec3(0, 0, 0),
            cargo = new BatchInventory(24)
        };
        d3.cargo.batches.Add(ScrapBatch.CreateLoose(101, 4, 10, false));
        Check(d3.IsValid(true) && !d3.IsValid(false) && !d3.Valid, "24-slot Seeking drone valid only in phase3Mode");
        d3.sweepWaitSeconds = 5.1f;
        Check(!d3.IsValid(true), "sweepWaitSeconds > 5 rejected");
        d3.sweepWaitSeconds = 0f;

        var d2 = new HaulerDroneState { droneId = 1, phase = DronePhase.Idle, cargo = new BatchInventory(8) };
        Check(d2.Valid && !d2.IsValid(true), "8-slot Phase 2 drone preserved");

        // Multi-pile sweep: picks 4-piece pile1 and stays Seeking for pile2, then returns after 1.8s wait
        var drones = new List<HaulerDroneState>
        {
            new HaulerDroneState { droneId = 1, phase = DronePhase.Idle, position = new Vec3(0, 0, 0), cargo = new BatchInventory(24) }
        };
        var piles = new List<GroundPile2>
        {
            new GroundPile2 { pileId = 1, position = new Vec3(0.5f, 0, 0) },
            new GroundPile2 { pileId = 2, position = new Vec3(6f, 0, 0) }
        };
        piles[0].stock.batches.Add(ScrapBatch.CreateLoose(201, 4, 10, false));
        piles[1].stock.batches.Add(ScrapBatch.CreateLoose(202, 4, 15, false));

        int nextBatch = 300;
        int pPicked, vPicked, dPicked;
        Phase3DroneService.RunSameFrameCollection(new Vec3(0, 0, 0), 0f, null, false, Hub, 0f, null,
            drones, piles, Hub, false, ref nextBatch, out pPicked, out vPicked, out dPicked);
        Check(dPicked == 4 && piles.Count == 1 && drones[0].phase == DronePhase.Seeking &&
              drones[0].targetPileId == 2 && drones[0].cargo.TotalRawCount == 4,
              "drone stays Seeking for nearby pile2 after small 4-piece pickup");

        // Move to pile2 and collect
        drones[0].position = piles[0].position;
        Phase3DroneService.RunSameFrameCollection(new Vec3(0, 0, 0), 0f, null, false, Hub, 0f, null,
            drones, piles, Hub, false, ref nextBatch, out pPicked, out vPicked, out dPicked);
        Check(dPicked == 4 && piles.Count == 0 && drones[0].phase == DronePhase.Seeking &&
              drones[0].cargo.TotalRawCount == 8, "drone keeps sweeping after second small pile");

        // Wait timeout 1.8s triggers Returning
        var econ = new Phase3Economy();
        Phase3DroneService.TickDrones(drones, 1.0f, new Vec3(0, 0, 0), Hub, piles, econ, 0, false);
        Check(drones[0].phase == DronePhase.Seeking && drones[0].sweepWaitSeconds >= 0.99f,
              "drone waits before 1.8s sweep timeout");
        Phase3DroneService.TickDrones(drones, 0.9f, new Vec3(0, 0, 0), Hub, piles, econ, 0, false);
        Check(drones[0].phase == DronePhase.Returning &&
              drones[0].returnRemainingSeconds >= 3.5f && drones[0].returnRemainingSeconds <= 12.0f,
              "sweepWaitSeconds >= 1.8s triggers fast Hub return in [3.5s, 12.0s]");

        // Deliver to Hub
        Phase3DroneService.TickDrones(drones, drones[0].returnRemainingSeconds + 0.1f, new Vec3(0, 0, 0), Hub, piles, econ, 0, false);
        Check(drones[0].phase == DronePhase.Idle && econ.soldRawCount == 8 && econ.wallet == 100,
              "fast return completes Hub sale");

        // Auto-compression at UsedSlots >= 18
        var compPile = new GroundPile2 { pileId = 3, position = new Vec3(0.4f, 0, 0) };
        compPile.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 10, 10, false));
        compPile.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 10, 20, false));
        piles.Add(compPile);
        drones[0].position = new Vec3(0, 0, 0);
        Phase3DroneService.RunSameFrameCollection(new Vec3(0, 0, 0), 0f, null, false, Hub, 0f, null,
            drones, piles, Hub, false, ref nextBatch, out pPicked, out vPicked, out dPicked);
        Check(dPicked == 20 && drones[0].cargo.TotalRawCount == 20 && drones[0].cargo.UsedSlots == 10 &&
              drones[0].phase == DronePhase.Returning,
              "auto-compression at UsedSlots >= 18 shrinks 20 slots to 10 and returns");

        // Fast return clamping & fleet scaling
        Check(Phase3DroneService.ComputeReturnDuration(Hub, Hub, 1, false) == 3.5f &&
              Phase3DroneService.ComputeReturnDuration(new Vec3(-190, 0, 190), Hub, 1, false) == 12.0f,
              "return duration clamped to [3.5s, 12.0s]");
        float midDur = Phase3DroneService.ComputeReturnDuration(new Vec3(0, 0, -35), Hub, 1, false);
        Check(midDur > 3.5f && midDur < 12.0f, "intermediate return duration scales cleanly");
        float[] expSpeeds = { 18f, 22f, 26f, 30f };
        float[] expRadii = { 28f, 36f, 46f, 60f };
        for (int f = 1; f <= 4; f++)
        {
            Check(Math.Abs(Phase3DroneService.GetCruiseSpeed(f, false) - expSpeeds[f - 1]) < 0.001f &&
                  Math.Abs(Phase3DroneService.GetCruiseSpeed(f, true) - expSpeeds[f - 1] * 1.35f) < 0.001f &&
                  Math.Abs(Phase3DroneService.GetSearchRadius(f) - expRadii[f - 1]) < 0.001f,
                  "fleet speed and radius scaling " + f);
        }

        // ComputeAssistDps & FindAssistTargetIndex (skips locked parts, Titan Core, and high-hardness parts)
        Check(Phase3DroneService.ComputeAssistDps(0, 5, false) == 0f, "zero drones -> zero assist DPS");
        float dps1 = Phase3DroneService.ComputeAssistDps(1, 1, false);
        float dps4 = Phase3DroneService.ComputeAssistDps(4, 6, false);
        float dps4Oc = Phase3DroneService.ComputeAssistDps(4, 6, true);
        Check(dps1 == 12f && dps4 > dps1 && Math.Abs(dps4Oc - dps4 * 1.35f) < 0.01f,
              "assist DPS scales with fleet, tool level, and overclock");

        var assistParts = new List<Phase3PartState>
        {
            new Phase3PartState { id = 1, requiredToolLevel = 1, maxHp = 100, hp = 100, isLocked = true, position = new Vec3(2, 0, 0) },
            new Phase3PartState { id = 2, requiredToolLevel = 8, maxHp = 100, hp = 100, isTitanCore = true, position = new Vec3(3, 0, 0) },
            new Phase3PartState { id = 3, requiredToolLevel = 5, maxHp = 100, hp = 100, position = new Vec3(4, 0, 0) },
            new Phase3PartState { id = 4, requiredToolLevel = 2, maxHp = 100, hp = 100, position = new Vec3(10, 0, 0) },
            new Phase3PartState { id = 5, requiredToolLevel = 1, maxHp = 100, hp = 100, position = new Vec3(5, 0, 0) }
        };
        var assistGrid = new Phase3PartGrid(assistParts.Count);
        assistGrid.Build(assistParts);
        Check(Phase3DroneService.FindAssistTargetIndex(new Vec3(0, 0, 0), 0, 8, assistParts, assistGrid) == 2 &&
              Phase3DroneService.FindAssistTargetIndex(new Vec3(0, 0, 0), 1, 8, assistParts, assistGrid) == 2 &&
              Phase3DroneService.FindAssistTargetIndex(new Vec3(0, 0, 0), 2, 3, assistParts, assistGrid) == 4 &&
              Phase3DroneService.FindAssistTargetIndex(new Vec3(0, 0, 0), 3, 3, assistParts, assistGrid) == 3,
              "FindAssistTargetIndex skips locked, Titan Core, and too-hard targets");
    }

    static void ProgressiveDeltasAndPerks()
    {
        // Strictly increasing deltas on BagCapacities, MagnetRadii, SortingPercents, and all 3 Vehicles
        for (int i = 2; i < Phase3Catalog.BagCapacities.Length; i++)
            Check(Phase3Catalog.BagCapacities[i] - Phase3Catalog.BagCapacities[i - 1] >
                  Phase3Catalog.BagCapacities[i - 1] - Phase3Catalog.BagCapacities[i - 2],
                  "bag delta strictly increasing at " + i);
        for (int i = 2; i < Phase3Catalog.MagnetRadii.Length; i++)
            Check(Phase3Catalog.MagnetRadii[i] - Phase3Catalog.MagnetRadii[i - 1] >
                  Phase3Catalog.MagnetRadii[i - 1] - Phase3Catalog.MagnetRadii[i - 2],
                  "magnet delta strictly increasing at " + i);
        for (int i = 2; i < Phase3Catalog.SortingPercents.Length; i++)
            Check(Phase3Catalog.SortingPercents[i] - Phase3Catalog.SortingPercents[i - 1] >
                  Phase3Catalog.SortingPercents[i - 1] - Phase3Catalog.SortingPercents[i - 2],
                  "sorting delta strictly increasing at " + i);
        int[] expectedSorting = { 0, 3, 8, 15 };
        var sortEcon = new Phase3Economy { wallet = 50000 };
        for (int tier = 0; tier < expectedSorting.Length; tier++)
        {
            Check(sortEcon.SortingPercent == expectedSorting[tier], "sorting tier " + tier + " percent");
            sortEcon.bag.batches.Add(ScrapBatch.CreateLoose(10 + tier, 10, 100, false));
            long bonusBefore = sortEcon.soldBonusValue;
            sortEcon.SellInventory(sortEcon.bag);
            Check(sortEcon.soldBonusValue - bonusBefore == expectedSorting[tier] * 10L,
                  "SellInventory applies " + expectedSorting[tier] + "% sorting bonus");
            if (tier + 1 < expectedSorting.Length) Check(sortEcon.BuySortingUpgrade(), "buy sorting tier " + (tier + 1));
        }
        for (int v = 0; v < 3; v++)
        {
            var caps = VehicleCatalog.Specs[v].cargoCapacities;
            Check(caps[2] - caps[1] > caps[1] - caps[0], "vehicle " + v + " cargo delta strictly increasing");
        }
        for (int t = 1; t < Phase3Catalog.Tools.Length; t++)
        {
            Check(Phase3Catalog.Tools[t].baseDps > Phase3Catalog.Tools[t - 1].baseDps &&
                  Phase3Catalog.Tools[t].range > Phase3Catalog.Tools[t - 1].range,
                  "tool DPS and range strictly increasing at Lv." + (t + 1));
        }

        // Every rebalanced price <= baseline price (zero existing-save lockout)
        long[] baseToolPrices = { 0, 1200, 6500, 24000, 78000, 260000, 820000, 2400000 };
        for (int i = 0; i < 8; i++)
            Check(Phase3Catalog.Tools[i].price <= baseToolPrices[i], "tool price <= baseline " + i);
        long[] baseDronePrices = { 3800, 11000, 28000, 68000 };
        for (int i = 0; i < 4; i++)
            Check(Phase3Catalog.DronePrices[i] <= baseDronePrices[i], "drone price <= baseline " + i);
        long[] baseVehiclePrices = { 3200, 45000, 320000 };
        long[][] baseVehicleCargoPrices =
        {
            new long[] { 0, 4500, 16000 },
            new long[] { 0, 28000, 95000 },
            new long[] { 0, 105000, 320000 }
        };
        for (int i = 0; i < 3; i++)
        {
            Check(VehicleCatalog.Specs[i].price <= baseVehiclePrices[i], "vehicle price <= baseline " + i);
            for (int t = 0; t < VehicleCatalog.Specs[i].cargoUpgradePrices.Length; t++)
                Check(VehicleCatalog.Specs[i].cargoUpgradePrices[t] <= baseVehicleCargoPrices[i][t],
                      "vehicle " + i + " cargo upgrade price <= baseline " + t);
        }
        long[] baseBagPrices = { 0, 180, 950, 3600, 12000, 42000, 125000 };
        for (int i = 0; i < Phase3Catalog.BagPrices.Length; i++)
            Check(Phase3Catalog.BagPrices[i] <= baseBagPrices[i], "bag price <= baseline " + i);
        long[] baseMagnetPrices = { 0, 320, 1500, 5800, 22000 };
        for (int i = 0; i < Phase3Catalog.MagnetPrices.Length; i++)
            Check(Phase3Catalog.MagnetPrices[i] <= baseMagnetPrices[i], "magnet price <= baseline " + i);
        long[] baseSortingPrices = { 0, 900, 7500, 55000 };
        for (int i = 0; i < Phase3Catalog.SortingPrices.Length; i++)
            Check(Phase3Catalog.SortingPrices[i] <= baseSortingPrices[i], "sorting price <= baseline " + i);
        int[] baseGadgetPrices = { 250, 220, 240, 320 };
        for (int i = 0; i < Phase2ShopDefs.GadgetPrices.Length; i++)
            Check(Phase2ShopDefs.GadgetPrices[i] <= baseGadgetPrices[i], "gadget price <= baseline " + i);

        // Buffed Phase3PerkState multipliers & ReplayHistory invariance
        var pk = new Phase3PerkState();
        pk.picked[0] = true;
        Check(Math.Abs(pk.DamageMultiplier - 1.18f) < 0.0001f, "perk 0 damage +18%");
        pk.picked[14] = true;
        Check(Math.Abs(pk.DamageMultiplier - 1.32f) < 0.0001f, "perk 0+14 damage +32%");
        pk.picked[1] = true;
        Check(Math.Abs(pk.WeakpointDamageMultiplier - 1.15f) < 0.0001f, "perk 1 weakpoint +15%");
        pk.picked[7] = true;
        Check(Math.Abs(pk.SingularityRadiusMultiplier - 1.20f) < 0.0001f &&
              Math.Abs(pk.PickupRadiusMultiplier - 1.0f) < 0.0001f, "perk 7 singularity +20% isolated");
        pk.picked[8] = true;
        Check(Math.Abs(pk.MoveSpeedMultiplier - 1.08f) < 0.0001f, "perk 8 move +8%");
        pk.picked[9] = true;
        Check(Math.Abs(pk.MoveSpeedMultiplier - 1.16f) < 0.0001f, "perk 8+9 move +16%");
        pk.picked[10] = true;
        Check(Math.Abs(pk.PickupRadiusMultiplier - 1.12f) < 0.0001f, "perk 10 pickup +12%");
        pk.picked[11] = true;
        Check(Math.Abs(pk.PickupRadiusMultiplier - 1.24f) < 0.0001f, "perk 10+11 pickup +24%");
        pk.picked[12] = true;
        Check(Math.Abs(pk.CooldownMultiplier - 0.90f) < 0.0001f, "perk 12 cooldown -10%");
        pk.picked[13] = true;
        Check(Math.Abs(pk.CooldownMultiplier - 0.80f) < 0.0001f, "perk 12+13 cooldown -20%");
    }

    static void StackCollapseAndGroundSupport()
    {
        // Elevated-deck gating in GetGroundSupportY (ground Y=0 under elevated decks never snaps up!)
        Check(Phase3WorldCatalog.GetGroundSupportY(80f, 20f, 0f) == 0f &&
              Phase3WorldCatalog.GetGroundSupportY(80f, 20f, 4.34f) == 0f &&
              Phase3WorldCatalog.GetGroundSupportY(80f, 20f, 4.35f) == 4.5f &&
              Phase3WorldCatalog.GetGroundSupportY(80f, 20f, 4.5f) == 4.5f,
              "T3_UpperDeck elevated-deck gating");
        Check(Phase3WorldCatalog.GetGroundSupportY(-80f, 100f, 0f) == 0f &&
              Phase3WorldCatalog.GetGroundSupportY(-80f, 100f, 3.0f) == 3.0f &&
              Phase3WorldCatalog.GetGroundSupportY(-150f, 120f, 0f) == 0f &&
              Phase3WorldCatalog.GetGroundSupportY(-150f, 120f, 3.0f) == 3.0f,
              "T4 inner & outer drydock elevated-deck gating");
        Check(Phase3WorldCatalog.GetGroundSupportY(0f, 14f, 0f) == 0f &&
              Phase3WorldCatalog.GetGroundSupportY(0f, 14f, 2.5f) == 2.5f &&
              Phase3WorldCatalog.GetGroundSupportY(90f, 90f, -8.0f) == -8.0f,
              "T6 plaza gating and T5 pit floor");

        // 3-tier vertical stack collapse + adjacent taller TransformerBank + Titan immunity + strictly downward clamp
        var parts = new List<Phase3PartState>
        {
            new Phase3PartState { id = 1, maxHp = 100, hp = 0, position = new Vec3(11.5f, 0f, 10f) },     // broken tier 0
            new Phase3PartState { id = 2, maxHp = 100, hp = 100, position = new Vec3(11.5f, 1.02f, 10f) }, // tier 1
            new Phase3PartState { id = 3, maxHp = 100, hp = 100, position = new Vec3(11.5f, 2.04f, 10f) }, // tier 2
            new Phase3PartState { id = 4, maxHp = 100, hp = 100, position = new Vec3(10.0f, 0f, 10f) },    // adjacent TransformerBank (3.83m tall)
            new Phase3PartState { id = 5, maxHp = 100, hp = 100, isTitanPart = true, position = new Vec3(11.5f, 3.1f, 10f) }
        };
        var placements = new[]
        {
            new Phase3PropPlacement { partId = 1, prefabKind = (byte)ScrapPrefabKind.WoodCrate, scale = 1f },
            new Phase3PropPlacement { partId = 2, prefabKind = (byte)ScrapPrefabKind.WoodCrate, scale = 1f },
            new Phase3PropPlacement { partId = 3, prefabKind = (byte)ScrapPrefabKind.WoodCrate, scale = 1f },
            new Phase3PropPlacement { partId = 4, prefabKind = (byte)ScrapPrefabKind.TransformerBank, scale = 1f },
            new Phase3PropPlacement { partId = 5, prefabKind = (byte)ScrapPrefabKind.TitanArmorWing, scale = 1f }
        };
        var grid = new Phase3PartGrid(parts.Count);
        grid.Build(parts);
        var drops = new List<StackDropTarget>();
        Phase3StackSolver.ComputeUnsupportedDrops(parts, placements, grid, parts[0].position, null, drops);
        Check(drops.Count == 2 && drops[0].partIndex == 1 && drops[1].partIndex == 2,
              "tiers 1 and 2 collapse simultaneously when tier 0 breaks (Titan excluded)");
        Check(drops[0].targetY == 0f &&
              Math.Abs(drops[1].targetY - Phase3WorldCatalog.GetFootprint((byte)ScrapPrefabKind.WoodCrate, 1f).height) < 0.001f,
              "adjacent taller TransformerBank ignored and tier 2 stacks cleanly on settled tier 1");
        for (int i = 0; i < drops.Count; i++)
            Check(drops[i].targetY <= parts[drops[i].partIndex].position.y, "strictly downward targetY <= position.y");

        // Zero false drops on intact 27,846-part catalog
        var cat = Phase3WorldCatalog.BuildCatalog();
        var catGrid = new Phase3PartGrid(cat.template.Count);
        catGrid.Build(cat.template);
        Phase3StackSolver.ComputeLoadTimeDrops(cat.template, cat.placements, catGrid, drops);
        Check(drops.Count == 0, "ComputeLoadTimeDrops returns 0 false drops on intact " + cat.template.Count + "-part catalog");

        // Floating midair part IS detected and clamped downward
        var modParts = new List<Phase3PartState>(cat.template.Count);
        for (int i = 0; i < cat.template.Count; i++) modParts.Add(Phase3SaveSnapshot.FreshPart(cat.template[i]));
        modParts[2].position.y = 12f;
        catGrid.Build(modParts);
        Phase3StackSolver.ComputeLoadTimeDrops(modParts, cat.placements, catGrid, drops);
        Check(drops.Count == 1 && drops[0].partIndex == 2 && drops[0].targetY < modParts[2].position.y && drops[0].targetY == 0f,
              "ComputeLoadTimeDrops catches floating part and drops downward to ground");

        // Regression test (Gate 2 Challenger): breaking side crate id=17 next to intact center base id=16
        // must NOT drop stacked id=21 (same parentObjectId, embedded inside id=16's top); breaking id=16 MUST drop id=21 to 0m.
        var regParts = new List<Phase3PartState>(cat.template.Count);
        for (int i = 0; i < cat.template.Count; i++) regParts.Add(Phase3SaveSnapshot.FreshPart(cat.template[i]));
        int idx16 = 15, idx17 = 16, idx21 = 20;
        var p16 = regParts[idx16];
        var p17 = regParts[idx17];
        var p21 = regParts[idx21];
        Check(p16.id == 16 && p17.id == 17 && p21.id == 21 &&
              p16.parentObjectId == p21.parentObjectId && p17.parentObjectId == p21.parentObjectId &&
              p21.position.y > 1.0f,
              "catalog cluster layout parity for id=16, 17, 21");

        catGrid.Build(regParts);
        p17.hp = 0f;
        Phase3StackSolver.ComputeUnsupportedDrops(regParts, cat.placements, catGrid, p17.position, null, drops);
        bool droppedSupportedParentPart = false;
        for (int i = 0; i < drops.Count; i++)
        {
            if (drops[i].partIndex == idx21 || regParts[drops[i].partIndex].parentObjectId == p21.parentObjectId)
                droppedSupportedParentPart = true;
        }
        Check(!droppedSupportedParentPart,
              "breaking side crate id=17 with intact center base id=16 does not drop id=21 or supported siblings");

        p16.hp = 0f;
        Phase3StackSolver.ComputeUnsupportedDrops(regParts, cat.placements, catGrid, p16.position, null, drops);
        bool dropped21ToGround = false;
        for (int i = 0; i < drops.Count; i++)
        {
            if (drops[i].partIndex == idx21)
                dropped21ToGround = drops[i].targetY <= p21.position.y && Math.Abs(drops[i].targetY) < 0.001f;
        }
        Check(dropped21ToGround,
              "breaking center base id=16 afterwards drops id=21 cleanly downward to 0m");
    }
}
