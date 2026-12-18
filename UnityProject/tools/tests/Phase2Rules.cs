using System;
using System.IO;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

static class Phase2Rules
{
    static int checks;

    static void Assert(bool cond, string msg)
    {
        checks++;
        if (!cond) throw new Exception("FAIL [" + checks + "]: " + msg);
    }

    static void Main()
    {
        try
        {
            TestOnePassNonReentrantCompression();
            TestAtomicPartialAndIndivisibleTransfer();
            TestElementalStatusCryoAcidAndCap();
            TestDamageDeduplicationAndParentBudget();
            TestC4AttachedAndFallbackDetonation();
            TestProtoTitanPostBatchCoreUnlock();
            TestHaulerDroneSameFramePriorityAndReturn();
            TestPhase2SaveSnapshotConservationAndTamperRejection();
            TestDeepSeekAuditRegressions();
            TestRound2AuditP2Regressions();
            Console.WriteLine("ALL PHASE 2 RULE CHECKS PASSED (" + checks + " assertions).");
        }
        catch (Exception ex)
        {
            Console.WriteLine("EXCEPTION at check #" + checks + ": " + ex.Message);
            Environment.Exit(1);
        }
    }

    static void TestDeepSeekAuditRegressions()
    {
        // P0-01 Regression: Fresh new-game state with startingGrant=2500 MUST pass Validate()!
        var tmpl = new List<Phase2PartState>
        {
            new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 800, hp = 800, pieces = 20, unitPrice = 200, isTitanCore = true, isLocked = true }
        };
        var fresh = new Phase2SaveSnapshot();
        for (int i = 0; i < tmpl.Count; i++)
        {
            var t = tmpl[i];
            fresh.parts.Add(new Phase2PartState
            {
                id = t.id, parentObjectId = t.parentObjectId, tier = t.tier, maxHp = t.maxHp, hp = t.maxHp,
                pieces = t.pieces, unitPrice = t.unitPrice, isTitanPart = t.isTitanPart, isTitanCore = t.isTitanCore, isLocked = t.isLocked
            });
        }
        fresh.economy.startingGrant = 2500;
        fresh.economy.wallet = 2500;
        fresh.economy.soldBaseValue = 0;
        fresh.playerPos = new Vec3(0, 0.04f, 3f);
        fresh.protoTitan.outerPartIds = new[] { 1, 2, 3 };
        fresh.protoTitan.corePartId = 4;
        fresh.protoTitan.Bind(fresh.parts);
        Assert(fresh.Validate(tmpl), "P0-01: Fresh new-game snapshot with startingGrant=2500 passes Validate()");

        // P1-08 Regression: Out-of-bounds playerPos rejected by Validate()
        fresh.playerPos = new Vec3(999f, -50f, 0f);
        Assert(!fresh.Validate(tmpl), "P1-08: Out-of-bounds playerPos rejected by Validate()");
        fresh.playerPos = new Vec3(0, 0.04f, 3f);

        // P1-05 Regression: Close-range drone return duration strictly enforces >= 30s round-trip rate cap!
        float closeDur = HaulerDroneService.ComputeReturnDuration(new Vec3(1f, 0f, 0f), new Vec3(0f, 0f, 0f));
        Assert(closeDur >= 30f, "P1-05: Drone round-trip duration >= 30s even on close piles");

        // P1-07 Regression: C4 attached to HIGHER part ID (id=19) sharing parent with lower part ID (id=17)
        // MUST deal full 900 primary damage to id=19 before splash touches id=17!
        var plate17 = new Phase2PartState { id = 17, parentObjectId = 900, tier = 3, maxHp = 1800, hp = 1800, pieces = 20, unitPrice = 140, position = new Vec3(0, 0, 2) };
        var plate19 = new Phase2PartState { id = 19, parentObjectId = 900, tier = 3, maxHp = 1800, hp = 1800, pieces = 20, unitPrice = 140, position = new Vec3(0, 0, 0) };
        var c4List = new List<C4ChargeState> { C4Service.Plant(1, plate19, plate19.position) };
        var detRes = new List<DamageResultItem>();
        bool c4Unlocked;
        C4Service.TickChargesInto(c4List, 3.0f, new List<Phase2PartState> { plate17, plate19 }, null, detRes, out c4Unlocked);
        Assert(Math.Abs(plate19.hp - 900f) < 0.01f, "P1-07: Primary target id=19 takes full 900 C4 damage before splash!");
        Assert(Math.Abs(plate17.hp - 1800f) < 0.01f, "P1-07: Shared parent budget prevents splash double-dipping after primary consumes 900");

        // P1-06 Regression: coreJustUnlocked out-flag reports true on exact unlock batch!
        var p1 = new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 200, hp = 0, paidMask = 15, pieces = 5, unitPrice = 100, isTitanPart = true };
        var p2 = new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 200, hp = 0, paidMask = 15, pieces = 5, unitPrice = 100, isTitanPart = true };
        var p3 = new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 200, hp = 100, paidMask = 3, pieces = 5, unitPrice = 100, isTitanPart = true, position = new Vec3(0, 0, 2) };
        var core = new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 800, hp = 800, pieces = 20, unitPrice = 200, isTitanCore = true };
        var titan = new ProtoTitanSystem { outerPartIds = new[] { 1, 2, 3 }, corePartId = 4 };
        var allP = new List<Phase2PartState> { p1, p2, p3, core };
        titan.Bind(allP);
        bool unlockedFlag;
        PneumaticBreakerLogic.StrikeInto(p3, p3.position, false, allP, titan, detRes, out unlockedFlag, 1f);
        Assert(unlockedFlag && titan.coreUnlocked, "P1-06: coreJustUnlocked fires true on exact frame last outer plate breaks");
    }

    static void TestOnePassNonReentrantCompression()
    {
        int nextBatch = 1;
        var inv = new BatchInventory(100);
        inv.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 25, 40, false));
        inv.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 20, 80, true)); // 45 raw -> 2 packages (30 + 15)

        int beforeRaw = inv.TotalRawCount;
        long beforeVal = inv.TotalBaseValue;
        long beforeRefined = inv.TotalRefinedBaseValue;
        Assert(inv.UsedSlots == 45, "uncompressed slots = 45");

        int packed = CompressionService.CompressInventory(inv, ref nextBatch);
        Assert(packed == 2, "45 raw compresses into 2 packages (30 + 15)");
        Assert(inv.TotalRawCount == beforeRaw && inv.TotalBaseValue == beforeVal && inv.TotalRefinedBaseValue == beforeRefined,
            "compression preserves exact raw count, base value, and refined value");
        Assert(inv.UsedSlots == 15 + 8, "30->15 slots and 15->ceil(15/2)=8 slots = 23");

        // Second compression MUST be strictly non-reentrant (0 new packages, slots unchanged!)
        int secondPass = CompressionService.CompressInventory(inv, ref nextBatch);
        Assert(secondPass == 0 && inv.UsedSlots == 23, "compression is strictly non-reentrant");

        // Black Hole collapse on loose + already-compressed ground piles
        int nextPile = 1;
        var piles = new List<GroundPile2>();
        var p1 = new GroundPile2 { pileId = nextPile++, visualKind = 0, position = new Vec3(2, 0, 0) };
        p1.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 12, 30, false));
        var p2 = new GroundPile2 { pileId = nextPile++, visualKind = 1, position = new Vec3(5, 0, 0) };
        p2.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 11, 50, true));
        var pFar = new GroundPile2 { pileId = nextPile++, visualKind = 0, position = new Vec3(25, 0, 0) };
        pFar.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 5, 20, false));
        piles.Add(p1); piles.Add(p2); piles.Add(pFar);

        int orbs = CompressionService.CollapseLoosePiles(piles, new Vec3(0, 0, 0), 12f, ref nextBatch, ref nextPile);
        Assert(orbs == 1, "23 loose items within 12m collapse into 1 orb");
        Assert(piles.Count == 2, "far pile untouched + 1 compressed orb pile");
        Assert(piles[1].visualKind == 3 && piles[1].stock.TotalRawCount == 23 && piles[1].stock.UsedSlots == 12,
            "orb holds 23 raw items in ceil(23/2)=12 slots");

        // Second Black Hole at exact same spot MUST NOT re-compress the orb!
        int secondOrbs = CompressionService.CollapseLoosePiles(piles, new Vec3(0, 0, 0), 12f, ref nextBatch, ref nextPile);
        Assert(secondOrbs == 0 && piles[1].stock.UsedSlots == 12, "black hole never re-compresses existing orbs");
    }

    static void TestAtomicPartialAndIndivisibleTransfer()
    {
        int nextBatch = 500;
        var src = new BatchInventory(100);
        src.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 20, 100, false)); // compress to 10 slots
        CompressionService.CompressInventory(src, ref nextBatch);
        src.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 7, 50, false));   // loose 7 slots

        // Target only has 8 free slots: MUST skip indivisible 10-slot compressed package and take 7 loose items!
        var dst = new BatchInventory(8);
        int moved = BatchTransferService.TryTransfer(src, dst, ref nextBatch);
        Assert(moved == 7, "skips indivisible 10-slot package and transfers 7 loose items");
        Assert(dst.UsedSlots == 7 && dst.TotalBaseValue == 350, "dst receives exact loose value");
        Assert(src.TotalRawCount == 20 && src.UsedSlots == 10 && src.TotalBaseValue == 2000, "src keeps intact compressed orb");

        // Now expand target to 18 slots: compressed package moves whole
        dst.capacitySlots = 18;
        int moved2 = BatchTransferService.TryTransfer(src, dst, ref nextBatch);
        Assert(moved2 == 20 && src.TotalRawCount == 0 && dst.TotalRawCount == 27 && dst.TotalBaseValue == 2350,
            "whole compressed package transfers when capacity fits with zero value loss");
    }

    static void TestElementalStatusCryoAcidAndCap()
    {
        var part = new Phase2PartState
        {
            id = 1, parentObjectId = 1, tier = 3, maxHp = 1000, hp = 1000, pieces = 10, unitPrice = 100
        };
        // Lv.2 tool blocked on tier 3 before Acid
        Assert(part.ApplyRawHit(2, 100f, DamageType.Blunt, false) == 0 && part.hp == 1000f, "Lv.2 blocked on T3");

        // Apply Cryo + Acid together (they coexist!)
        part.status.ApplyCryo();
        part.status.ApplyAcid(2);
        Assert(part.status.HasCryo && part.status.HasAcid, "Cryo and Acid coexist");
        Assert(part.EffectiveHardness == 2, "Acid lowers normal T3 hardness to 2");

        // Hardness bypass + Cryo (+40%) + Weakpoint (+60%) -> exact 2.0x cap!
        float mult = part.status.ComputeMultiplier(DamageType.Blunt, true);
        Assert(Math.Abs(mult - 2.0f) < 0.0001f, "Weakpoint + Cryo capped at 2.0x");
        Assert(Math.Abs(part.status.ComputeMultiplier(DamageType.Cut, true) - 1.6f) < 0.0001f, "Cut ignores Cryo bonus");

        part.ApplyRawHit(2, 100f, DamageType.Blunt, true);
        Assert(Math.Abs(part.hp - 800f) < 0.01f, "Lv.2 hits acid-softened T3 for 200 dmg (2.0x)");

        // Acid + Piercing bonus MUST NOT stack to lower hardness by 2!
        var t4Part = new Phase2PartState { id = 2, parentObjectId = 2, tier = 4, maxHp = 1000, hp = 1000, pieces = 10, unitPrice = 200 };
        t4Part.status.ApplyAcid(2);
        Assert(t4Part.ApplyRawHit(2, 100f, DamageType.Explosive, false, true) == 0 && t4Part.hp == 1000f,
            "Acid + Piercing do not stack to bypass 2 tiers");

        // Tick timers across save-like split steps: 2.4s + 3.6s = 6.0s -> 6 ticks, hardness restored to 3!
        int t1 = part.status.Tick(2.4f);
        Assert(t1 == 2 && part.status.HasAcid, "2.4s triggers 2 acid ticks");
        int t2 = part.status.Tick(3.6f);
        Assert(t2 == 4 && !part.status.HasAcid && part.EffectiveHardness == 3, "6.0s expires acid and restores hardness to 3");
    }

    static void TestDamageDeduplicationAndParentBudget()
    {
        var p1 = new Phase2PartState { id = 10, parentObjectId = 50, tier = 1, maxHp = 500, hp = 500, pieces = 5, unitPrice = 20 };
        var p2 = new Phase2PartState { id = 11, parentObjectId = 50, tier = 1, maxHp = 500, hp = 500, pieces = 5, unitPrice = 20 };
        // Duplicate collider hits on p1 + sibling p2 sharing parentObjectId=50 with total parent budget 300
        var cands = new List<DamageCandidate>
        {
            new DamageCandidate { part = p1, rawDamage = 200f },
            new DamageCandidate { part = p1, rawDamage = 200f }, // duplicate partId!
            new DamageCandidate { part = p2, rawDamage = 200f }  // only 100 budget left for parent 50!
        };
        DamageBatchResolver.ResolveBatch(cands, 3, DamageType.Blunt, 300f, null);
        Assert(Math.Abs(p1.hp - 300f) < 0.01f, "p1 deduplicated and takes 200 dmg once");
        Assert(Math.Abs(p2.hp - 400f) < 0.01f, "p2 capped by shared parent budget (100 remaining)");
    }

    static void TestC4AttachedAndFallbackDetonation()
    {
        var target = new Phase2PartState { id = 1, parentObjectId = 1, tier = 3, maxHp = 1000, hp = 1000, pieces = 10, unitPrice = 90, position = new Vec3(0, 0, 0) };
        var n1 = new Phase2PartState { id = 2, parentObjectId = 2, tier = 2, maxHp = 500, hp = 500, pieces = 10, unitPrice = 40, position = new Vec3(2, 0, 0) };
        var n2 = new Phase2PartState { id = 3, parentObjectId = 3, tier = 2, maxHp = 500, hp = 500, pieces = 10, unitPrice = 40, position = new Vec3(3, 0, 0) };
        var n3 = new Phase2PartState { id = 4, parentObjectId = 4, tier = 2, maxHp = 500, hp = 500, pieces = 10, unitPrice = 40, position = new Vec3(4, 0, 0) };
        var all = new List<Phase2PartState> { target, n1, n2, n3 };

        var charges = new List<C4ChargeState> { C4Service.Plant(1, target, target.position) };
        // Destroy attached target BEFORE C4 fuse finishes: C4 must still resolve splash at fallbackPosition (max 2 neighbors)!
        target.hp = 0f;
        target.paidMask = 15;
        var res = C4Service.TickCharges(charges, 3.0f, all, null);
        Assert(charges.Count == 0, "C4 consumed on detonation");
        Assert(res.Count == 2, "max 2 adjacent splash targets damaged from fallbackPosition");
        Assert(n1.hp < 500f && n2.hp < 500f && n3.hp == 500f, "3rd neighbor untouched (MaxSplashTargets=2)");
    }

    static void TestProtoTitanPostBatchCoreUnlock()
    {
        var o1 = new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 200, hp = 0, paidMask = 15, pieces = 5, unitPrice = 100, isTitanPart = true, position = new Vec3(2, 0, 0) };
        var o2 = new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 200, hp = 0, paidMask = 15, pieces = 5, unitPrice = 100, isTitanPart = true, position = new Vec3(-2, 0, 0) };
        var o3 = new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 200, hp = 100, paidMask = 3, pieces = 5, unitPrice = 100, isTitanPart = true, position = new Vec3(0, 0, 2) };
        var core = new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 1000, hp = 1000, pieces = 20, unitPrice = 200, isTitanCore = true, position = new Vec3(0, 0, 0) };
        var parts = new List<Phase2PartState> { o1, o2, o3, core };

        var titan = new ProtoTitanSystem { outerPartIds = new[] { 1, 2, 3 }, corePartId = 4 };
        titan.Bind(parts);
        Assert(core.isLocked && !titan.coreUnlocked, "Core starts locked while outer plate 3 alive");

        // Titan plates & Core are immune to Acid hardness reduction!
        o3.status.ApplyAcid(2);
        Assert(o3.EffectiveHardness == 3, "Titan part immune to Acid hardness drop");

        // Big AOE slam hits BOTH o3 and core in same batch: o3 dies, Core MUST stay untouched during this batch, then unlock AFTER!
        PneumaticBreakerLogic.GroundSlam(new Vec3(0, 0, 1), parts, titan, 2.0f);
        Assert(o3.hp == 0f, "outer plate 3 destroyed");
        Assert(core.hp == 1000f, "Core took ZERO spill damage on the unlock tick!");
        Assert(titan.coreUnlocked && !core.isLocked, "Core unlocked strictly after batch completion");

        // Next strike damages unlocked Core normally
        PneumaticBreakerLogic.Strike(core, core.position, false, parts, titan, 1.0f);
        Assert(core.hp < 1000f, "Unlocked Core takes damage on subsequent hit");
    }

    static void TestHaulerDroneSameFramePriorityAndReturn()
    {
        int nextBatch = 800;
        var hub = new Vec3(0, 0, 0);
        var pPos = new Vec3(10, 0, 0);
        var pile = new GroundPile2 { pileId = 1, visualKind = 0, position = pPos };
        pile.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 5, 50, false));
        var piles = new List<GroundPile2> { pile };

        // Player bag has 2 free slots, Drone #1 & Drone #2 both stand right on the pile:
        // Same-frame priority MUST give 2 to Player, 3 to Drone #1, 0 to Drone #2 (exact conservation = 5)!
        var playerBag = new BatchInventory(2);
        var d1 = new HaulerDroneState { droneId = 1, position = pPos, cargo = new BatchInventory(8) };
        var d2 = new HaulerDroneState { droneId = 2, position = pPos, cargo = new BatchInventory(8) };
        var drones = new List<HaulerDroneState> { d2, d1 }; // Intentionally unsorted!

        int pPick, vPick, dPick;
        HaulerDroneService.RunSameFrameCollection(
            pPos, 3f, playerBag, false, hub, 0f, null, drones, piles, hub, ref nextBatch,
            out pPick, out vPick, out dPick);

        Assert(pPick == 2 && dPick == 3 && piles.Count == 0, "Player gets 2, Drone #1 gets 3, pile emptied");
        Assert(d1.cargo.TotalRawCount == 3 && d1.phase == DronePhase.Returning && d2.cargo.TotalRawCount == 0,
            "Stable droneId order gives remainder to Drone #1 first");

        // Drone #1 returns & delivers via Economy
        var econ = new Phase2Economy();
        int deliv = HaulerDroneService.TickDrones(drones, 35f, pPos, hub, piles, econ, 15);
        Assert(deliv == 3 && d1.cargo.TotalRawCount == 0 && d1.phase == DronePhase.Idle, "Drone delivers 3 and clears cargo");
        Assert(econ.soldRawCount == 3 && econ.soldBaseValue == 150 && econ.wallet == 172, "150 * 1.15 = 172 (floor)");
    }

    static void TestPhase2SaveSnapshotConservationAndTamperRejection()
    {
        var tmpl = new List<Phase2PartState>
        {
            new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true },
            new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 800, hp = 800, pieces = 20, unitPrice = 200, isTitanCore = true, isLocked = true }
        };

        var snap = new Phase2SaveSnapshot();
        for (int i = 0; i < tmpl.Count; i++)
        {
            var t = tmpl[i];
            snap.parts.Add(new Phase2PartState
            {
                id = t.id, parentObjectId = t.parentObjectId, tier = t.tier, maxHp = t.maxHp, hp = t.maxHp,
                pieces = t.pieces, unitPrice = t.unitPrice, isTitanPart = t.isTitanPart, isTitanCore = t.isTitanCore, isLocked = t.isLocked
            });
        }
        snap.protoTitan.outerPartIds = new[] { 1, 2, 3 };
        snap.protoTitan.corePartId = 4;
        snap.protoTitan.Bind(snap.parts);

        // Partial hit part 1 (drops 1 piece at 75% threshold) -> move into Drone #1 cargo returning
        int dropped = snap.parts[0].ApplyRawHit(3, 120f, DamageType.Blunt, false);
        Assert(dropped == 1, "1 piece dropped at 75% HP");
        snap.economy.ownedDrones = 1;
        snap.nextDroneId = 2;
        var drone = new HaulerDroneState { droneId = 1, phase = DronePhase.Returning, returnRemainingSeconds = 12f, cargo = new BatchInventory(8) };
        drone.cargo.batches.Add(ScrapBatch.CreateLoose(101, 1, 100, false));
        snap.nextBatchId = 102;
        snap.drones.Add(drone);

        Assert(snap.Validate(tmpl), "Valid snapshot with partial HP + returning drone cargo passes conservation check");

        // Tamper test: duplicate a batch in bag -> breaks raw item conservation -> MUST FAIL Validate()!
        snap.economy.bag.batches.Add(ScrapBatch.CreateLoose(102, 1, 100, false));
        snap.nextBatchId = 103;
        Assert(!snap.Validate(tmpl), "Tampered snapshot with unaccounted extra scrap rejected");
    }

    static void TestRound2AuditP2Regressions()
    {
        // 1. P1-02: Elemental timers MUST still decay on locked parts (never frozen/stored until unlock)
        var lockedCore = new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 800, hp = 800, pieces = 20, unitPrice = 200, isTitanCore = true, isLocked = true };
        lockedCore.status.ApplyCryo();
        lockedCore.status.ApplyAcid(3);
        lockedCore.status.Tick(9.0f);
        Assert(!lockedCore.status.HasCryo && !lockedCore.status.HasAcid && lockedCore.status.acidCasterLevel == 0,
            "P1-02: Cryo/Acid timers expire normally even while part is locked");

        // 2. P1-03: Real filesystem atomic save + backup recovery MUST preserve known-good .bak on next commit
        string tempDir = Path.Combine(Path.GetTempPath(), "ScrapP2SaveTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new Phase2AtomicSaveStorage(tempDir, "test_p2.json");
            storage.WriteAtomic("VALID_V1");
            storage.WriteAtomic("VALID_V2"); // primary=V2, .bak=V1
            Assert(File.ReadAllText(storage.SavePath) == "VALID_V2" && File.ReadAllText(storage.BackupPath) == "VALID_V1",
                "P1-03: Second commit rotates previous primary into .bak");

            // Corrupt primary -> Load recovers .bak (V1)
            File.WriteAllText(storage.SavePath, "CORRUPT_PRIMARY");
            string loaded = storage.LoadWithBackup(s => s.StartsWith("VALID_") ? s : null);
            Assert(loaded == "VALID_V1" && storage.RecoveredFromBackup,
                "P1-03: Corrupt primary falls back to valid .bak");

            // First commit after recovery -> replaces corrupt primary WITHOUT overwriting .bak!
            storage.WriteAtomic("VALID_V3");
            Assert(!storage.RecoveredFromBackup, "P1-03: Recovered flag clears after atomic repair");
            Assert(File.ReadAllText(storage.SavePath) == "VALID_V3" && File.ReadAllText(storage.BackupPath) == "VALID_V1",
                "P1-03: Known-good .bak preserved instead of overwritten by corrupt primary");
            Assert(!File.Exists(storage.TempPath), "P1-03: No leftover .tmp file after commit");

            // Corrupt primary again -> still recovers valid .bak (V1)
            File.WriteAllText(storage.SavePath, "CORRUPT_AGAIN");
            string loaded2 = storage.LoadWithBackup(s => s.StartsWith("VALID_") ? s : null);
            Assert(loaded2 == "VALID_V1", "P1-03: Second primary failure still recovers preserved .bak");

            // Corrupt both -> throws InvalidDataException and preserves both files
            File.WriteAllText(storage.BackupPath, "CORRUPT_BAK");
            bool bothFailed = false;
            try { storage.LoadWithBackup(s => s.StartsWith("VALID_") ? s : null); }
            catch (InvalidDataException) { bothFailed = true; }
            Assert(bothFailed && File.Exists(storage.SavePath) && File.Exists(storage.BackupPath),
                "P1-03/P2-05: Both corrupt throws InvalidDataException and preserves files");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        // 3. P1-05 full cycle: Close-range drone MUST NOT deliver at 29.9s and MUST deliver at >=30s, exactly once
        {
            int nextBatch = 1000;
            var hub = new Vec3(0, 0, 0);
            var near = new Vec3(1f, 0, 0);
            var pile = new GroundPile2 { pileId = 1, visualKind = 0, position = near };
            pile.stock.batches.Add(ScrapBatch.CreateLoose(nextBatch++, 4, 25, false));
            var piles = new List<GroundPile2> { pile };
            var d = new HaulerDroneState { droneId = 1, position = near, cargo = new BatchInventory(8) };
            var drones = new List<HaulerDroneState> { d };
            var econ = new Phase2Economy();
            int pP, vP, dP;
            HaulerDroneService.RunSameFrameCollection(near, 0f, null, false, hub, 0f, null, drones, piles, hub, ref nextBatch, out pP, out vP, out dP);
            Assert(dP == 4 && d.phase == DronePhase.Returning, "P1-05: Drone picks up close pile");
            int earlyDeliv = HaulerDroneService.TickDrones(drones, 29.9f, near, hub, piles, econ, 0);
            Assert(earlyDeliv == 0 && d.phase == DronePhase.Returning && econ.soldRawCount == 0,
                "P1-05: Drone has NOT delivered after 29.9s");
            int finalDeliv = HaulerDroneService.TickDrones(drones, 0.2f, near, hub, piles, econ, 0);
            Assert(finalDeliv == 4 && d.phase == DronePhase.Idle && econ.soldRawCount == 4,
                "P1-05: Drone delivers once after >=30s");
            int repeatDeliv = HaulerDroneService.TickDrones(drones, 5.0f, near, hub, piles, econ, 0);
            Assert(repeatDeliv == 0 && econ.soldRawCount == 4, "P1-05: Drone never double-delivers");
        }

        // 4. P2-01: Per-part fixed Acid caster level + damage scaling + refresh keeps fixed level + clamp/Valid checks
        {
            var t2Part = new Phase2PartState { id = 1, parentObjectId = 1, tier = 2, maxHp = 500, hp = 500, pieces = 5, unitPrice = 20 };
            var t3Part = new Phase2PartState { id = 2, parentObjectId = 2, tier = 3, maxHp = 500, hp = 500, pieces = 5, unitPrice = 20 };
            t2Part.status.ApplyAcid(1, 99f); // clamped to 6f, fixed Lv.1 -> 15 dmg/tick
            t2Part.status.ApplyAcid(3, 6f);  // refresh duration only, keeps fixed Lv.1
            Assert(t2Part.status.acidRemaining <= ElementalStatusState.AcidDuration + 0.001f && t2Part.status.acidCasterLevel == 1,
                "P2-01: Acid duration clamped and refresh preserves fixed caster level");
            t3Part.status.ApplyAcid(3);      // fixed Lv.3 -> 45 dmg/tick

            var cands = new List<DamageCandidate>
            {
                new DamageCandidate { part = t2Part, rawDamage = ElementalStatusState.ComputeAcidTickDamage(t2Part.status.acidCasterLevel), toolLevelOverride = t2Part.status.acidCasterLevel },
                new DamageCandidate { part = t3Part, rawDamage = ElementalStatusState.ComputeAcidTickDamage(t3Part.status.acidCasterLevel), toolLevelOverride = t3Part.status.acidCasterLevel }
            };
            var res = new List<DamageResultItem>();
            bool unl;
            DamageBatchResolver.ResolveBatchInto(cands, 1, DamageType.AcidTick, 180f, null, res, out unl);
            Assert(Math.Abs(t2Part.hp - 485f) < 0.01f && Math.Abs(t3Part.hp - 455f) < 0.01f,
                "P2-01: Per-part acid caster levels deal 15 (Lv.1) and 45 (Lv.3) independently in same batch");

            var badStatus = new ElementalStatusState { acidRemaining = 3f, acidNextTickDelay = 0f, acidCasterLevel = 3 };
            Assert(!badStatus.Valid, "P2-01: Active acid with acidNextTickDelay==0 rejected by Valid");
            var badLvl = new ElementalStatusState { acidRemaining = 3f, acidNextTickDelay = 0.5f, acidCasterLevel = 99 };
            Assert(!badLvl.Valid, "P2-01: Out-of-range acidCasterLevel rejected by Valid");
        }

        // 5. P2-02: Parent budget enforced on FINAL post-multiplier damage + per-candidate piercing + no caller sort mutation + empty batch unlock
        {
            var a = new Phase2PartState { id = 20, parentObjectId = 77, tier = 1, maxHp = 1000, hp = 1000, pieces = 10, unitPrice = 20 };
            var b = new Phase2PartState { id = 10, parentObjectId = 77, tier = 1, maxHp = 1000, hp = 1000, pieces = 10, unitPrice = 20 };
            a.status.ApplyCryo();
            b.status.ApplyCryo();
            var callerList = new List<DamageCandidate>
            {
                new DamageCandidate { part = a, rawDamage = 200f, hitWeakpoint = true, isPrimary = false },
                new DamageCandidate { part = b, rawDamage = 200f, hitWeakpoint = true, isPrimary = false }
            };
            var res = new List<DamageResultItem>();
            bool unl;
            DamageBatchResolver.ResolveBatchInto(callerList, 3, DamageType.Blunt, 300f, null, res, out unl);
            float totalDealt = (1000f - a.hp) + (1000f - b.hp);
            Assert(totalDealt <= 300.01f, "P2-02: Cryo+Weakpoint 2.0x cannot exceed parent final damage budget (300)");
            Assert(callerList[0].part.id == 20 && callerList[1].part.id == 10,
                "P2-02: ResolveBatchInto does not mutate caller candidate list order");

            // Per-candidate piercing must NOT leak to splash target
            var mainT4 = new Phase2PartState { id = 30, parentObjectId = 30, tier = 4, maxHp = 500, hp = 500, pieces = 5, unitPrice = 50 };
            var splashT4 = new Phase2PartState { id = 31, parentObjectId = 31, tier = 4, maxHp = 500, hp = 500, pieces = 5, unitPrice = 50 };
            var pierceList = new List<DamageCandidate>
            {
                new DamageCandidate { part = mainT4, rawDamage = 100f, isPrimary = true, piercingBonus = true },
                new DamageCandidate { part = splashT4, rawDamage = 100f, isPrimary = false, piercingBonus = false }
            };
            DamageBatchResolver.ResolveBatchInto(pierceList, 3, DamageType.Explosive, 200f, null, res, out unl);
            Assert(mainT4.hp == 400f && splashT4.hp == 500f, "P2-02: Per-candidate piercing only applies to marked primary target");

            // Empty batch still refreshes Proto-Titan unlock if outer plates were externally zeroed
            var o1 = new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 100, hp = 0, paidMask = 15, pieces = 4, unitPrice = 10, isTitanPart = true };
            var o2 = new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 100, hp = 0, paidMask = 15, pieces = 4, unitPrice = 10, isTitanPart = true };
            var o3 = new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 100, hp = 10, paidMask = 7, pieces = 4, unitPrice = 10, isTitanPart = true };
            var c = new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 500, hp = 500, pieces = 10, unitPrice = 50, isTitanCore = true };
            var titan = new ProtoTitanSystem { outerPartIds = new[] { 1, 2, 3 }, corePartId = 4 };
            titan.Bind(new List<Phase2PartState> { o1, o2, o3, c });
            o3.hp = 0f; o3.paidMask = 15;
            DamageBatchResolver.ResolveBatchInto(new List<DamageCandidate>(), 3, DamageType.Blunt, 100f, titan, res, out unl);
            Assert(unl && titan.coreUnlocked, "P2-02: Empty candidate batch still refreshes Proto-Titan unlock");
        }

        // 6. P2-03: Two C4s expiring on the SAME frame MUST NOT spill second C4 splash onto freshly unlocked Titan Core!
        {
            var o1 = new Phase2PartState { id = 17, parentObjectId = 900, tier = 3, maxHp = 1800, hp = 0, paidMask = 15, pieces = 20, unitPrice = 140, isTitanPart = true, position = new Vec3(0, 0, 2.65f) };
            var o2 = new Phase2PartState { id = 18, parentObjectId = 900, tier = 3, maxHp = 1800, hp = 0, paidMask = 15, pieces = 20, unitPrice = 140, isTitanPart = true, position = new Vec3(2.295f, 0, -1.325f) };
            var o3 = new Phase2PartState { id = 19, parentObjectId = 900, tier = 3, maxHp = 1800, hp = 400, paidMask = 7, pieces = 20, unitPrice = 140, isTitanPart = true, position = new Vec3(-2.295f, 0, -1.325f) };
            var core = new Phase2PartState { id = 20, parentObjectId = 900, tier = 3, maxHp = 2800, hp = 2800, pieces = 36, unitPrice = 260, isTitanCore = true, position = new Vec3(0, 0, 0) };
            var all = new List<Phase2PartState> { o1, o2, o3, core };
            var titan = new ProtoTitanSystem { outerPartIds = new[] { 17, 18, 19 }, corePartId = 20 };
            titan.Bind(all);

            var c4a = C4Service.Plant(1, o3, o3.position);
            var c4b = C4Service.Plant(2, null, new Vec3(0, 0, 1.0f)); // Right next to Core!
            var list = new List<C4ChargeState> { c4a, c4b };
            var res = new List<DamageResultItem>();
            bool unlocked;
            C4Service.TickChargesInto(list, 3.0f, all, titan, res, out unlocked);
            Assert(o3.hp == 0f && core.hp == 2800f && unlocked && titan.coreUnlocked,
                "P2-03: Multi-C4 same-frame detonation unlocks Core strictly post-frame with ZERO core spill");
        }

        // 7. P2-06: Whole-sale floor prevents losing 1 coin across normal + refined sub-batches
        {
            var econ = new Phase2Economy();
            var stock = new BatchInventory(48);
            stock.batches.Add(ScrapBatch.CreateLoose(1, 1, 16, false)); // 16 * 5% = 0.8
            stock.batches.Add(ScrapBatch.CreateLoose(2, 1, 2, true));   // 2 * 30% = 0.6 -> combined 1.4 -> floor = 1
            int sold = econ.SellInventory(stock, 5);
            Assert(sold == 2 && econ.soldBaseValue == 18 && econ.soldBonusValue == 1 && econ.wallet == 19,
                "P2-06: Whole-sale floor yields bonus=1 instead of split floor 0+0=0");
        }

        // 8. P2-04: Save snapshot tamper rejections (duplicate IDs, lagging counters, immutable fields, capacity, null titan, victory mismatch)
        {
            var tmpl = new List<Phase2PartState>
            {
                new Phase2PartState { id = 1, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true, position = new Vec3(1, 0, 1) },
                new Phase2PartState { id = 2, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true, position = new Vec3(-1, 0, 1) },
                new Phase2PartState { id = 3, parentObjectId = 900, tier = 3, maxHp = 400, hp = 400, pieces = 10, unitPrice = 100, isTitanPart = true, position = new Vec3(0, 0, -1) },
                new Phase2PartState { id = 4, parentObjectId = 900, tier = 3, maxHp = 800, hp = 800, pieces = 20, unitPrice = 200, isTitanCore = true, isLocked = true, position = new Vec3(0, 0, 0) }
            };
            Func<Phase2SaveSnapshot> makeValid = () =>
            {
                var s = new Phase2SaveSnapshot { playerPos = new Vec3(0, 0.04f, 3f), trikePos = new Vec3(0, 0, -2.5f) };
                for (int i = 0; i < tmpl.Count; i++)
                {
                    var t = tmpl[i];
                    s.parts.Add(new Phase2PartState
                    {
                        id = t.id, parentObjectId = t.parentObjectId, tier = t.tier, maxHp = t.maxHp, hp = t.maxHp,
                        pieces = t.pieces, unitPrice = t.unitPrice, isTitanPart = t.isTitanPart,
                        isTitanCore = t.isTitanCore, isLocked = t.isLocked, position = t.position
                    });
                }
                s.economy.startingGrant = 2500;
                s.economy.wallet = 2500;
                s.protoTitan.outerPartIds = new[] { 1, 2, 3 };
                s.protoTitan.corePartId = 4;
                s.protoTitan.Bind(s.parts);
                return s;
            };

            var s0 = makeValid();
            Assert(s0.Validate(tmpl), "P2-04: Baseline snapshot valid");

            var sCap = makeValid(); sCap.economy.bag.capacitySlots = 512;
            Assert(!sCap.Validate(tmpl), "P2-04: Tampered bag capacity rejected");

            var sTier = makeValid(); sTier.parts[0].tier = 1;
            Assert(!sTier.Validate(tmpl), "P2-04: Tampered part tier rejected");

            var sParent = makeValid(); sParent.parts[0].parentObjectId = 123;
            Assert(!sParent.Validate(tmpl), "P2-04: Tampered parentObjectId rejected");

            var sNullTitan = makeValid(); sNullTitan.protoTitan = null;
            Assert(!sNullTitan.Validate(tmpl), "P2-04: Null protoTitan rejected");

            var sVictory = makeValid(); sVictory.victory = true;
            Assert(!sVictory.Validate(tmpl), "P2-04: Inconsistent victory flag rejected");

            var sSpent = makeValid(); sSpent.economy.spentTotal = -100; sSpent.economy.wallet = 2600;
            Assert(!sSpent.Validate(tmpl), "P2-04: Negative spentTotal rejected");

            var sLagCounter = makeValid();
            sLagCounter.parts[0].ApplyRawHit(3, 120f, DamageType.Blunt, false);
            var pileA = new GroundPile2 { pileId = 200, visualKind = 0, position = new Vec3(0, 0, 5) };
            pileA.stock.batches.Add(ScrapBatch.CreateLoose(200, 1, 100, false));
            sLagCounter.groundPiles.Add(pileA);
            Assert(!sLagCounter.Validate(tmpl), "P2-04: Lagging nextPileId/nextBatchId counter rejected");
            sLagCounter.nextPileId = 201; sLagCounter.nextBatchId = 201;
            Assert(sLagCounter.Validate(tmpl), "P2-04: Updated monotonic counters accepted");
        }

        // 9. P2-09 & P2-13: CreateLoose guards, >30 black hole multi-orb offset, vehicle priority over drone, maxRawItems
        {
            bool threw = false;
            try { ScrapBatch.CreateLoose(0, 5, 10, false); } catch (ArgumentOutOfRangeException) { threw = true; }
            Assert(threw, "P2-09: CreateLoose rejects invalid batchId<=0");

            var dupInv = new BatchInventory(20);
            dupInv.batches.Add(ScrapBatch.CreateLoose(10, 2, 10, false));
            dupInv.batches.Add(ScrapBatch.CreateLoose(10, 2, 10, false));
            Assert(!dupInv.Valid, "P2-09: BatchInventory.Valid rejects duplicate batchId");

            int nb = 1, np = 1;
            var piles = new List<GroundPile2>();
            var big = new GroundPile2 { pileId = np++, visualKind = 0, position = new Vec3(1, 0, 0) };
            big.stock.batches.Add(ScrapBatch.CreateLoose(nb++, 45, 20, false));
            piles.Add(big);
            int orbs = CompressionService.CollapseLoosePiles(piles, new Vec3(0, 0, 0), 10f, ref nb, ref np);
            Assert(orbs == 2 && piles.Count == 2 && Vec3.Distance(piles[0].position, piles[1].position) > 0.5f,
                "P2-09: >30 loose collapse spawns 2 non-overlapping compressed orbs with conserved items");

            // Vehicle priority before Drone when vehicleCollectActive == true
            var pPos = new Vec3(0, 0, 0);
            var pile = new GroundPile2 { pileId = 1, visualKind = 0, position = pPos };
            pile.stock.batches.Add(ScrapBatch.CreateLoose(nb++, 6, 30, false));
            var vPiles = new List<GroundPile2> { pile };
            var vBag = new BatchInventory(1);
            var vCargo = new BatchInventory(2);
            var vDrone = new HaulerDroneState { droneId = 1, position = pPos, cargo = new BatchInventory(8) };
            int pP, vP, dP;
            HaulerDroneService.RunSameFrameCollection(
                pPos, 3f, vBag, true, pPos, 4f, vCargo, new List<HaulerDroneState> { vDrone }, vPiles, pPos, ref nb,
                out pP, out vP, out dP);
            Assert(pP == 1 && vP == 2 && dP == 3, "P2-13: Same-frame priority Player(1) -> Vehicle(2) -> Drone(3)");

            // maxRawItems cap in BatchTransferService
            var src = new BatchInventory(20);
            src.batches.Add(ScrapBatch.CreateLoose(nb++, 10, 15, false));
            var dst = new BatchInventory(20);
            int moved = BatchTransferService.TryTransfer(src, dst, ref nb, 4);
            Assert(moved == 4 && dst.TotalRawCount == 4 && src.TotalRawCount == 6,
                "P2-13: BatchTransferService respects maxRawItems cap");
        }

        // 10. P2-14: NaN/Infinity damage protection + floating-point threshold boundary tolerance
        {
            var p = new Phase2PartState { id = 1, parentObjectId = 1, tier = 1, maxHp = 100, hp = 100, pieces = 4, unitPrice = 10 };
            Assert(p.ApplyRawHit(3, float.NaN, DamageType.Blunt, false) == 0 && !float.IsNaN(p.hp),
                "P2-14: NaN damage safely ignored without corrupting HP");
            Assert(p.ApplyRawHit(3, float.PositiveInfinity, DamageType.Blunt, false) == 0 && p.hp == 100f,
                "P2-14: Infinity damage safely ignored");
            Assert(Phase2PartState.IsPaidMaskConsistent(75.0004f, 100, 1),
                "P2-14: Float round-trip jitter near 75% threshold accepted");
            Assert(!Phase2PartState.IsPaidMaskConsistent(0.5f, 100, 15),
                "P2-14: Alive part (hp>0) cannot match dead paidMask=15");
        }
    }
}
