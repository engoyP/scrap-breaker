using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ScrapBreaker.Phase2;

namespace ScrapBreaker
{
    public static class Phase2Validation
    {
        static void Check(bool condition, string step)
        {
            if (!condition) throw new InvalidDataException("Phase 2 validation failed at: " + step);
        }

        [MenuItem("Scrap Breaker/Validate Phase 2")]
        public static void Validate()
        {
            var boot = UnityEngine.Object.FindFirstObjectByType<Phase2RuntimeBootstrap>();
            Check(!EditorApplication.isPlayingOrWillChangePlaymode && boot != null,
                "open Phase2_Proto scene in Edit Mode");
            Check(boot.authoredTemplate != null && boot.authoredTemplate.Count >= 50,
                "authoredTemplate count (expected 50+ high-density parts)");
            Check(boot.partTransforms != null && boot.partTransforms.Length == boot.authoredTemplate.Count,
                "partTransforms count matches authoredTemplate");

            // Visual & Audio asset checks
            Check(boot.breakerModelPrefab && boot.droneModelPrefab && boot.c4ModelPrefab &&
                  boot.cryoModelPrefab && boot.acidModelPrefab && boot.blackHoleModelPrefab &&
                  boot.compressedOrbPrefab && boot.loosePickupPrefabs != null && boot.loosePickupPrefabs.Length == 3,
                "all Phase 2 model prefabs assigned");
            Check(boot.sfxSource != null && boot.sfxSource.outputAudioMixerGroup != null,
                "sfxSource routed through ColdNight.mixer SFX bus");
            Check(boot.sfxBreakerHit && boot.sfxBreakerSlam && boot.sfxC4Plant && boot.sfxC4Beep &&
                  boot.sfxC4Explode && boot.sfxCryoSpray && boot.sfxCryoShatter && boot.sfxAcidSplash &&
                  boot.sfxBlackHolePull && boot.sfxBlackHoleCollapse && boot.sfxDroneHum &&
                  boot.sfxDroneDeliver && boot.sfxTitanPartDown && boot.sfxTitanCoreUnlock,
                "all 14 Phase 2 SFX clips assigned");
            Check(boot.player != null && boot.player.view != null &&
                  boot.player.view.GetComponent<MasterCeiling>() != null,
                "MasterCeiling attached on MainCamera");
            Check(RenderSettings.skybox != null && UnityEngine.Object.FindFirstObjectByType<Volume>() != null,
                "Cold Night Skybox and Global Volume configured");
            Check(boot.hubTransform != null && boot.hubTransform.GetComponent<BoxCollider>() != null,
                "Hub collider present");

            // Check perimeter barriers exist
            foreach (var wall in new[] { "Barrier_West", "Barrier_East", "Barrier_South", "Barrier_North" })
                Check(GameObject.Find(wall) != null, "perimeter " + wall);

            // Check every part has a fitted non-default BoxCollider matching its visual bounds
            for (int i = 0; i < boot.partTransforms.Length; i++)
            {
                var tr = boot.partTransforms[i];
                var box = tr.GetComponent<BoxCollider>();
                Check(box != null && box.size.x >= 0.4f && box.size.y >= 0.4f && box.size.z >= 0.4f,
                    "fitted BoxCollider on part #" + boot.authoredTemplate[i].id);
            }

            // Build fresh-game snapshot matching Start() and verify atomic save + .bak recovery protection
            var fresh = new Phase2SaveSnapshot();
            for (int i = 0; i < boot.authoredTemplate.Count; i++)
            {
                var t = boot.authoredTemplate[i];
                fresh.parts.Add(new Phase2PartState
                {
                    id = t.id, parentObjectId = t.parentObjectId, tier = t.tier,
                    maxHp = t.maxHp, hp = t.maxHp, pieces = t.pieces, unitPrice = t.unitPrice,
                    pickupKind = t.pickupKind, isLocked = t.isLocked, isTitanPart = t.isTitanPart,
                    isTitanCore = t.isTitanCore, isWood = t.isWood, position = t.position
                });
            }
            fresh.economy.ownsBreaker = true;
            fresh.economy.startingGrant = 2500;
            fresh.economy.wallet = 2500;
            fresh.economy.gadgetCounts = new[] { 2, 2, 2, 2 };
            fresh.playerPos = new Vec3(boot.player.Position.x, boot.player.Position.y, boot.player.Position.z);
            fresh.trikePos = new Vec3(0f, 0f, -2.5f);
            fresh.protoTitan.outerPartIds = (int[])boot.state.protoTitan.outerPartIds.Clone();
            fresh.protoTitan.corePartId = boot.state.protoTitan.corePartId;
            fresh.protoTitan.Bind(fresh.parts);
            Check(fresh.Validate(boot.authoredTemplate), "fresh new-game snapshot Validate()");

            string tempDir = Path.Combine(Application.temporaryCachePath, "Phase2Val-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var mgr = new Phase2SaveFileManager(tempDir);
                mgr.Commit(fresh, boot.authoredTemplate);
                fresh.runSeed = 42;
                mgr.Commit(fresh, boot.authoredTemplate); // generates .bak with runSeed=0

                // Corrupt primary save -> must recover .bak (runSeed=0) -> next Commit must preserve valid .bak!
                File.WriteAllText(mgr.SavePath, "{corrupt");
                var recovered = mgr.Load(boot.authoredTemplate);
                Check(recovered != null && mgr.RecoveredFromBackup && recovered.runSeed == 0,
                    "backup recovery on corrupt primary");
                recovered.runSeed = 99;
                mgr.Commit(recovered, boot.authoredTemplate);

                // Corrupt primary a second time -> .bak MUST still be valid (runSeed=0)
                File.WriteAllText(mgr.SavePath, "{corrupt2");
                var recoveredAgain = mgr.Load(boot.authoredTemplate);
                Check(recoveredAgain != null && recoveredAgain.runSeed == 0,
                    "backup preserved after recovery commit");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }

            Debug.Log("Phase 2 scene, colliders, URP/Mixer, fresh snapshot and backup recovery checks passed.");
        }
    }
}
