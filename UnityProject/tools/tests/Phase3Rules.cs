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
        int[] prices = { 0, 1200, 6500, 24000, 78000, 260000, 820000, 2400000 };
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
        Check(e.spentTotal == 3589700 && !e.BuyNextTool() && Phase3Catalog.GetNextMilestoneToolPrice(8) == 0,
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
        Check(e.BagCapacity == 500 && e.MagnetRadius == 14 && e.SortingPercent == 15 &&
              !e.BuyBagUpgrade() && !e.BuyMagnetUpgrade() && !e.BuySortingUpgrade(), "upgrade caps");
        foreach (Phase2Gadget g in Enum.GetValues(typeof(Phase2Gadget)))
        {
            long before = e.wallet;
            Check(e.BuyGadget(g) && e.BuyGadget(g) && !e.BuyGadget(g) &&
                  before - e.wallet == 2 * Phase2ShopDefs.GadgetPrices[(int)g], g + " stock cap");
            Check(e.ConsumeGadget(g) && e.ConsumeGadget(g) && !e.ConsumeGadget(g), g + " cannot go negative");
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
        int[] prices = { 3200, 45000, 320000 };
        int[] maxSlots = { 280, 750, 1500 };
        for (int i = 0; i < 3; i++)
        {
            var v = Vehicle(i);
            var e = new Phase3Economy { wallet = prices[i] };
            Check(v.Valid && v.GetMountedDrillLevel(8) == 0 && !e.BuyVehicleCargoUpgrade(v), "locked vehicle " + i);
            Check(e.BuyVehicle(v) && e.wallet == 0 && !e.BuyVehicle(v), v.kind + " purchase");
            Check(v.GetMountedDrillLevel(8) == (i == 1 ? 6 : 0) && v.GetMountedDrillLevel(4) == (i == 1 ? 4 : 0),
                  v.kind + " drill capped by ownership and level 6");
            Check(v.Spec.isHover == (i == 2) && (i != 2 || v.Spec.vacuumRadius == 14), v.kind + " wake");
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
        large.pieces = 100;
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
        s.economy.startingGrant = s.economy.wallet = 3589700;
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
        Check(WorldChunkGrid.WorldSize == 260 && WorldChunkGrid.ChunkSize == 65 &&
              WorldChunkGrid.GridDim == 4 && WorldChunkGrid.TotalChunks == 16, "260m world grid");
        int[] masks = { 0x0033, 0x0077, 0x00ee, 0x00cc, 0x0333, 0x0777, 0x0eee, 0x0ccc,
                        0x3330, 0x7770, 0xeee0, 0xccc0, 0x3300, 0x7700, 0xee00, 0xcc00 };
        for (int i = 0; i < 16; i++)
        {
            var corner = new Vec3(-130 + 65 * (i % 4), -8, -130 + 65 * (i / 4));
            int x, z;
            Check(WorldChunkGrid.GetChunkCoords(corner, out x, out z) == i && x == i % 4 && z == i / 4,
                  "inclusive chunk boundary " + i);
            corner.x += 64.99f;
            corner.z += 64.99f;
            corner.y = 15;
            int mask = WorldChunkGrid.ComputeActiveChunkMask(corner);
            Check(mask == masks[i] && WorldChunkGrid.IsChunkActive(mask, i), "neighbor mask chunk " + i);
        }
        Check(WorldChunkGrid.GetChunkIndex(new Vec3(-131, 0, -131)) == 0 &&
              WorldChunkGrid.GetChunkIndex(new Vec3(130, 0, 130)) == 15, "clamped map edges");
        Check(!WorldChunkGrid.IsChunkActive(-1, -1) && !WorldChunkGrid.IsChunkActive(-1, 16) &&
              !WorldChunkGrid.IsChunkActive(masks[0], 15), "inactive and invalid chunks");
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
            p.position = new Vec3((float)random.NextDouble()*260-130, random.Next(-8, 12),
                                  (float)random.NextDouble()*260-130);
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
        Check(Phase3PartGrid.CellSize == 8.125f && grid.cellHead.Length == 1024 &&
              Phase3PartGrid.Coord(-131) == 0 && Phase3PartGrid.Coord(130) == 31 &&
              Phase3PartGrid.Coord(0) == 16, "32-square grid boundaries");
        int[] linked = new int[run.parts.Count];
        foreach (int first in grid.cellHead)
            for (int i = first; i >= 0; i = grid.partNext[i]) linked[i]++;
        Check(Array.TrueForAll(linked, n => n == 1), "every authored index linked once");
        float[] radii = { 2.4f, 4.5f, 5, 7.5f, 10.5f, 16.5f, 45, 0, 48 };
        for (int k = 0; k < 90; k++)
        {
            var center = k < 33 ? run.parts[15+k].position :
                new Vec3(random.Next(-142,143), random.Next(-9,10), random.Next(-142,143));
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
        run.parts[9838].position = new Vec3(-130, 5, 130);
        grid.Build(run.parts);
        run.parts[9838].position.y -= 4;
        int nFound = grid.Query(new Vec3(-130, 1, 130), 0);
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
        Check(vBonus.cargo.capacitySlots == 288 && vBonus.IsValid(true) && !vBonus.IsValid(false), "cargo perk +20% tier 0");
        Check(eBonus.BuyVehicleCargoUpgrade(vBonus, true) && vBonus.cargo.capacitySlots == 540 && vBonus.IsValid(true), "cargo perk +20% tier 1");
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
              e.SellInventory(e.bag) == 12 && e.soldBaseValue == 120 && e.soldBonusValue == 6, "first sale");
        for (int i = 0; i < 3; i++)
        {
            var v = s.vehicles[i];
            Check(BatchTransferService.TryTransfer(pile.stock, v.cargo, ref s.nextBatchId, 12) == 12, "cargo transfer " + i);
            v.RecallToGarage();
        }
        Check(s.vehicles[1].CompressCargo(ref s.nextBatchId) == 1 && s.Validate(template), "saved compressed cargo");
        for (int i = 0; i < s.drones.Count; i++) s.drones[i].position = p.position;
        int bag, vehicle, drones;
        HaulerDroneService.RunSameFrameCollection(p.position, 2, e.bag, false, Hub, 0, null, s.drones, s.groundPiles,
            Hub, ref s.nextBatchId, out bag, out vehicle, out drones);
        Check(bag == 12 && vehicle == 0 && drones == 32 && pile.stock.TotalRawCount == 8, "four returning drones and bag");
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
        reject("out of bounds", x => x.playerPos.z = 140);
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
        reject("idle drone carries cargo", x => x.drones[0].phase = DronePhase.Idle);
        reject("excess gadget", x => x.economy.gadgetCounts[3] = 3);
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
}
