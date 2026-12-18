using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace ScrapBreaker.Phase2
{
    public sealed class Phase2SaveFileManager
    {
        readonly Phase2AtomicSaveStorage storage;
        float dirtyAt = -1f;
        float retryAfter = -1f;
        bool urgent;

        public bool RecoveredFromBackup { get { return storage.RecoveredFromBackup; } }
        public bool HasPending { get { return dirtyAt >= 0f; } }
        public string SavePath { get { return storage.SavePath; } }
        public string BackupPath { get { return storage.BackupPath; } }

        public Phase2SaveFileManager(string directory = null)
        {
            string dir = string.IsNullOrEmpty(directory) ? Application.persistentDataPath : directory;
            storage = new Phase2AtomicSaveStorage(dir, "phase2_proto.json");
        }

        // Coalesces high-frequency changes into a 3s window; critical transactions flush immediately at frame end.
        public void RequestSave(float now, bool immediate = false)
        {
            if (dirtyAt < 0f) dirtyAt = now;
            if (immediate) urgent = true;
        }

        public bool IsDue(float now)
        {
            if (dirtyAt < 0f) return false;
            if (retryAfter > 0f && now < retryAfter) return false;
            return urgent || (now - dirtyAt >= 3.0f);
        }

        public void DeferRetry(float now, float backoffSeconds = 5.0f)
        {
            urgent = false;
            retryAfter = now + backoffSeconds;
        }

        public void Commit(Phase2SaveSnapshot snapshot, List<Phase2PartState> template)
        {
            if (snapshot == null || !snapshot.Validate(template))
                throw new InvalidDataException("Refused to write invalid Phase 2 snapshot.");

            string json = JsonUtility.ToJson(snapshot, true);
            storage.WriteAtomic(json);

            dirtyAt = -1f;
            retryAfter = -1f;
            urgent = false;
        }

        public void ClearPending()
        {
            dirtyAt = -1f;
            retryAfter = -1f;
            urgent = false;
        }

        public Phase2SaveSnapshot Load(List<Phase2PartState> template)
        {
            return storage.LoadWithBackup(
                raw =>
                {
                    var snap = JsonUtility.FromJson<Phase2SaveSnapshot>(raw);
                    return snap != null && snap.Validate(template) ? snap : null;
                },
                (path, ex) => Debug.LogWarning("Phase 2 save read failed at " + path + ": " + ex.Message));
        }
    }

    // Unity Runtime driver for Phase 2 System Prototype:
    // Pneumatic Breaker (Lv.3) + C4 + Cryo + Acid + BlackHole + Hauler Drones + 3-Part Proto-Titan.
    public sealed class Phase2RuntimeBootstrap : MonoBehaviour
    {
        const int PlayerLayer = 10;
        const int MaxVisiblePileProxies = 300;

        public FirstPersonController player;
        public Transform hubTransform;
        public GameObject breakerModelPrefab;
        public GameObject droneModelPrefab;
        public GameObject c4ModelPrefab;
        public GameObject cryoModelPrefab;
        public GameObject acidModelPrefab;
        public GameObject blackHoleModelPrefab;
        public GameObject compressedOrbPrefab;
        public GameObject[] loosePickupPrefabs;
        public Transform[] partTransforms;
        public AudioSource sfxSource;
        public AudioClip sfxBreakerHit, sfxBreakerSlam, sfxC4Plant, sfxC4Beep, sfxC4Explode;
        public AudioClip sfxCryoSpray, sfxCryoShatter, sfxAcidSplash, sfxBlackHolePull, sfxBlackHoleCollapse;
        public AudioClip sfxDroneHum, sfxDroneDeliver, sfxTitanPartDown, sfxTitanCoreUnlock;

        public Phase2SaveSnapshot state = new Phase2SaveSnapshot();
        public List<Phase2PartState> authoredTemplate = new List<Phase2PartState>();

        Phase2SaveFileManager saveManager;
        GameObject breakerViewInstance;
        readonly Dictionary<int, Transform> partViewById = new Dictionary<int, Transform>();
        readonly Dictionary<int, GameObject> droneViews = new Dictionary<int, GameObject>();
        readonly Dictionary<int, GameObject> c4Views = new Dictionary<int, GameObject>();
        readonly Dictionary<int, GameObject> pileViews = new Dictionary<int, GameObject>();
        readonly List<DamageCandidate> scratchAcidCandidates = new List<DamageCandidate>();
        readonly List<DamageResultItem> scratchResults = new List<DamageResultItem>();
        readonly HashSet<int> scratchActiveIds = new HashSet<int>();
        readonly List<int> scratchRemoveIds = new List<int>();
        readonly List<int> scratchPileIndices = new List<int>();
        Comparison<int> cachedPileComparer;
        Vec3 pileSortOrigin;
        Vector3 spawnPos;
        int activeGadgetIndex;
        float strikeCooldown;
        float slamCooldown;
        float droneHumCooldown;
        string statusBanner;
        float statusUntil;
        bool saveLoadCorrupted;
        string saveLoadError;

        // Cached HUD strings to minimize per-frame GC allocations
        long cachedWallet = -1;
        int cachedBagSlots = -1, cachedBagCap = -1, cachedTitanOuter = -1, cachedGadgetIdx = -1, cachedGadgetQty = -1;
        string hudWalletText = "$0", hudBagText = "0/48", hudTitanText = "", hudGadgetText = "";

        void Start()
        {
            cachedPileComparer = ComparePileByDistance;
            spawnPos = player != null ? player.Position : new Vector3(0f, 0.04f, 3f);
            saveManager = new Phase2SaveFileManager();
            for (int i = 0; i < authoredTemplate.Count && i < partTransforms.Length; i++)
                partViewById[authoredTemplate[i].id] = partTransforms[i];

            Phase2SaveSnapshot loaded = null;
            try
            {
                loaded = saveManager.Load(authoredTemplate);
            }
            catch (Exception ex)
            {
                saveLoadCorrupted = true;
                saveLoadError = ex.Message;
                Debug.LogError("Phase 2 save corrupted (files preserved): " + ex.Message);
            }

            if (loaded != null)
            {
                state = loaded;
                state.protoTitan.Bind(state.parts);
                Vector3 safePos = new Vector3(state.playerPos.x, state.playerPos.y, state.playerPos.z);
                if (safePos.y < -2f || Mathf.Abs(safePos.x) > 54f || safePos.z < -21f || safePos.z > 97f)
                    safePos = spawnPos;
                if (player != null) player.Place(safePos, 0f);
                state.playerPos = ToVec3(safePos);
                if (saveManager.RecoveredFromBackup)
                    ShowStatus("主存档损坏，已从有效备份恢复");
                SyncVisualsFromState();
            }
            else
            {
                InitializeFreshState();
                if (saveLoadCorrupted)
                    ShowStatus("存档与备份均损坏，已保留原文件（当前只读试玩）");
            }

            if (breakerModelPrefab != null && player != null && player.view != null)
            {
                breakerViewInstance = Instantiate(breakerModelPrefab, player.view.transform, false);
                breakerViewInstance.transform.localPosition = new Vector3(0.32f, -0.30f, 0.56f);
                breakerViewInstance.transform.localRotation = Quaternion.Euler(4f, -12f, 0f);
                breakerViewInstance.SetActive(state.economy.ownsBreaker);
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void InitializeFreshState()
        {
            state.parts.Clear();
            state.groundPiles.Clear();
            state.activeC4s.Clear();
            state.drones.Clear();
            for (int i = 0; i < authoredTemplate.Count; i++)
            {
                var t = authoredTemplate[i];
                state.parts.Add(new Phase2PartState
                {
                    id = t.id, parentObjectId = t.parentObjectId, tier = t.tier,
                    maxHp = t.maxHp, hp = t.maxHp, pieces = t.pieces, unitPrice = t.unitPrice,
                    pickupKind = t.pickupKind, isLocked = t.isLocked, isTitanPart = t.isTitanPart,
                    isTitanCore = t.isTitanCore, isWood = t.isWood, position = t.position
                });
            }
            state.economy.ownsBreaker = true;
            state.economy.startingGrant = 2500;
            state.economy.wallet = 2500;
            state.economy.soldBaseValue = 0;
            state.economy.soldBonusValue = 0;
            state.economy.soldRawCount = 0;
            state.economy.spentTotal = 0;
            state.economy.ownedDrones = 0;
            state.economy.gadgetCounts[0] = 2; // C4
            state.economy.gadgetCounts[1] = 2; // Cryo
            state.economy.gadgetCounts[2] = 2; // Acid
            state.economy.gadgetCounts[3] = 2; // BlackHole
            state.playerPos = ToVec3(spawnPos);
            state.trikePos = new Vec3(0f, 0f, -2.5f);
            state.victory = false;
            state.protoTitan.Bind(state.parts);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            strikeCooldown = Mathf.Max(0f, strikeCooldown - dt);
            slamCooldown = Mathf.Max(0f, slamCooldown - dt);
            droneHumCooldown = Mathf.Max(0f, droneHumCooldown - dt);
            if (Time.time > statusUntil) statusBanner = null;

            if (player != null)
            {
                player.Walk(1f);
                if (player.Position.y < -3f)
                {
                    player.Place(spawnPos, 0f);
                    ShowStatus("已自动返回回收站安全点");
                }
                state.playerPos = ToVec3(player.Position);
            }

            if (breakerViewInstance != null && breakerViewInstance.activeSelf != state.economy.ownsBreaker)
                breakerViewInstance.SetActive(state.economy.ownsBreaker);

            // 1. Cycle gadgets with Q
            if (Input.GetKeyDown(KeyCode.Q))
                activeGadgetIndex = (activeGadgetIndex + 1) % 4;

            // 2. Pneumatic Breaker primary strike (LMB) & Ground Slam (RMB) gated by ownsBreaker
            if (Input.GetMouseButtonDown(0) && strikeCooldown <= 0f)
            {
                if (!state.economy.ownsBreaker)
                {
                    ShowStatus("尚未拥有气动铆钉锤（回收站按 N 购买）");
                }
                else
                {
                    strikeCooldown = 0.55f;
                    var hitPart = RaycastPart(3.8f, out var hitPt);
                    if (hitPart != null)
                    {
                        bool cryoBonus = hitPart.status != null && hitPart.status.HasCryo;
                        bool unlockedCore;
                        PneumaticBreakerLogic.StrikeInto(
                            hitPart, ToVec3(hitPt), false, state.parts, state.protoTitan, scratchResults, out unlockedCore, 1f);
                        PlayClip(sfxBreakerHit);
                        if (cryoBonus && scratchResults.Count > 0) PlayClip(sfxCryoShatter);
                        HandleDamageResults(scratchResults, unlockedCore);
                    }
                }
            }
            else if (Input.GetMouseButtonDown(1) && slamCooldown <= 0f)
            {
                if (!state.economy.ownsBreaker)
                {
                    ShowStatus("尚未拥有气动铆钉锤（回收站按 N 购买）");
                }
                else
                {
                    slamCooldown = 1.4f;
                    bool unlockedCore;
                    PneumaticBreakerLogic.GroundSlamInto(
                        state.playerPos, state.parts, state.protoTitan, scratchResults, out unlockedCore, 1f);
                    PlayClip(sfxBreakerSlam);
                    if (HasAnyCryoHit(scratchResults)) PlayClip(sfxCryoShatter);
                    HandleDamageResults(scratchResults, unlockedCore);
                }
            }

            // 3. Deploy active gadget with G
            if (Input.GetKeyDown(KeyCode.G)) UseActiveGadget();

            // 4. Hub Station: Auto-sell bag + Buy Drone (B) + Restock current gadget (R) + Buy Breaker (N)
            Vec3 hubPos = hubTransform != null ? ToVec3(hubTransform.position) : new Vec3(0, 0, 0);
            if (Vec3.Distance(state.playerPos, hubPos) <= 5.5f)
            {
                if (state.economy.bag.TotalRawCount > 0)
                {
                    int sold = state.economy.SellInventory(state.economy.bag, 10);
                    if (sold > 0)
                    {
                        ShowStatus("已交付 " + sold + " 件");
                        RequestSaveIfWritable(true);
                    }
                }
                if (Input.GetKeyDown(KeyCode.B))
                {
                    if (state.economy.ownedDrones >= Phase2ShopDefs.MaxDrones)
                        ShowStatus("已达搬运无人机上限 (" + Phase2ShopDefs.MaxDrones + ")");
                    else if (state.economy.BuyDrone(state.drones, hubPos, ref state.nextDroneId))
                    {
                        ShowStatus("已部署搬运无人机 #" + state.drones.Count);
                        RequestSaveIfWritable(true);
                    }
                    else
                    {
                        int nextPrice = state.economy.ownedDrones == 0 ? Phase2ShopDefs.Drone1Price : Phase2ShopDefs.Drone2Price;
                        ShowStatus("资金不足：无人机需 $" + nextPrice);
                    }
                }
                if (Input.GetKeyDown(KeyCode.R))
                {
                    var g = (Phase2Gadget)activeGadgetIndex;
                    if (state.economy.gadgetCounts[activeGadgetIndex] >= Phase2ShopDefs.MaxCarryPerConsumable)
                        ShowStatus(Phase2ShopDefs.GadgetLabels[activeGadgetIndex] + " 已达携带上限");
                    else if (state.economy.BuyGadget(g))
                    {
                        ShowStatus("已补给 " + Phase2ShopDefs.GadgetLabels[activeGadgetIndex] + " x" + state.economy.gadgetCounts[activeGadgetIndex]);
                        RequestSaveIfWritable(true);
                    }
                    else
                        ShowStatus("资金不足：需 $" + Phase2ShopDefs.GadgetPrices[activeGadgetIndex]);
                }
                if (Input.GetKeyDown(KeyCode.N) && !state.economy.ownsBreaker)
                {
                    if (state.economy.BuyBreaker())
                    {
                        ShowStatus("已购入 Lv.3 气动铆钉锤");
                        RequestSaveIfWritable(true);
                    }
                    else
                        ShowStatus("资金不足：气动锤需 $" + Phase2ShopDefs.PneumaticBreakerPrice);
                }
            }

            // 5. Tick elemental status (Acid DoT) & C4 fuses (zero-alloc)
            TickAcidStatuses(dt);
            bool anyC4Beep = CheckC4SecondCrossing(dt);
            if (anyC4Beep) PlayClip(sfxC4Beep);

            bool c4UnlockedCore;
            C4Service.TickChargesInto(state.activeC4s, dt, state.parts, state.protoTitan, scratchResults, out c4UnlockedCore);
            if (scratchResults.Count > 0 || c4UnlockedCore)
            {
                PlayClip(sfxC4Explode);
                if (HasAnyCryoHit(scratchResults)) PlayClip(sfxCryoShatter);
                HandleDamageResults(scratchResults, c4UnlockedCore);
            }

            // 6. Tick Hauler Drones BEFORE collection so freshly loaded drones never lose dt on their pickup frame
            int delivered = HaulerDroneService.TickDrones(
                state.drones, dt, state.playerPos, hubPos, state.groundPiles, state.economy, 10);
            if (delivered > 0)
            {
                PlayClip(sfxDroneDeliver);
                ShowStatus("无人机交付 +" + delivered + " 件");
                RequestSaveIfWritable(true);
            }
            else if (state.drones.Count > 0 && droneHumCooldown <= 0f)
            {
                droneHumCooldown = 4.5f;
                PlayClip(sfxDroneHum);
            }

            // 7. Unified same-frame collection (Player -> Vehicle -> Drones by stable droneId)
            int pPick, vPick, dPick;
            int totalPicked = HaulerDroneService.RunSameFrameCollection(
                state.playerPos, 3.2f, state.economy.bag,
                false, state.trikePos, 0f, state.economy.cargo,
                state.drones, state.groundPiles, hubPos, ref state.nextBatchId,
                out pPick, out vPick, out dPick);
            if (totalPicked > 0) RequestSaveIfWritable(false);

            // 8. Manual Save F5: commit immediately and report true outcome only after persistence succeeds
            if (Input.GetKeyDown(KeyCode.F5))
            {
                if (saveLoadCorrupted)
                    ShowStatus("原存档损坏已只读锁定，请先备份/清理损坏存档");
                else
                    TryCommitSave(true);
            }

            SyncVisualsFromState();
        }

        void LateUpdate()
        {
            if (!saveLoadCorrupted && saveManager != null && saveManager.IsDue(Time.unscaledTime))
                TryCommitSave(false);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && !saveLoadCorrupted && saveManager != null && saveManager.HasPending)
                TryCommitSave(false);
        }

        void OnApplicationQuit()
        {
            if (!saveLoadCorrupted && saveManager != null && saveManager.HasPending)
                TryCommitSave(false);
        }

        void RequestSaveIfWritable(bool immediate)
        {
            if (!saveLoadCorrupted && saveManager != null)
                saveManager.RequestSave(Time.unscaledTime, immediate);
        }

        bool TryCommitSave(bool showSuccessBanner)
        {
            try
            {
                saveManager.Commit(state, authoredTemplate);
                if (showSuccessBanner) ShowStatus("已保存 Phase 2 进度");
                return true;
            }
            catch (Exception ex)
            {
                saveManager.DeferRetry(Time.unscaledTime, 5.0f);
                ShowStatus("Phase 2 保存失败：" + ex.Message);
                Debug.LogException(ex);
                return false;
            }
        }

        bool CheckC4SecondCrossing(float dt)
        {
            for (int i = 0; i < state.activeC4s.Count; i++)
            {
                float before = state.activeC4s[i].remainingFuse;
                float after = before - dt;
                if (after > 0f && Mathf.FloorToInt(before) != Mathf.FloorToInt(after))
                    return true;
            }
            return false;
        }

        static bool HasAnyCryoHit(List<DamageResultItem> results)
        {
            if (results == null) return false;
            for (int i = 0; i < results.Count; i++)
                if (results[i].part != null && results[i].part.status != null && results[i].part.status.HasCryo)
                    return true;
            return false;
        }

        void UseActiveGadget()
        {
            var g = (Phase2Gadget)activeGadgetIndex;
            if (state.economy.gadgetCounts[activeGadgetIndex] <= 0)
            {
                ShowStatus("道具库存不足（回收站按 R 补给）");
                return;
            }

            float range = (g == Phase2Gadget.CryoSpray || g == Phase2Gadget.AcidBomb) ? 8.5f : 12f;
            var hitPart = RaycastPart(range, out var hitPt);
            Vec3 aimPos = hitPart != null ? hitPart.position : ToVec3(hitPt);

            if (g == Phase2Gadget.C4)
            {
                if (hitPart != null && hitPart.isLocked)
                {
                    ShowStatus("锁定目标无法贴附 C4");
                    return;
                }
                if (!state.economy.ConsumeGadget(g)) return;
                state.activeC4s.Add(C4Service.Plant(state.nextChargeId++, hitPart, aimPos));
                PlayClip(sfxC4Plant);
                ShowStatus("已安放定时 C4 (3.0s)");
            }
            else if (g == Phase2Gadget.CryoSpray)
            {
                int affected = 0;
                for (int i = 0; i < state.parts.Count; i++)
                {
                    var p = state.parts[i];
                    if (p.hp > 0f && !p.isLocked && Vec3.Distance(aimPos, p.position) <= 4.5f)
                        affected++;
                }
                if (affected == 0)
                {
                    ShowStatus("范围内无可脆化目标（未消耗）");
                    return;
                }
                if (!state.economy.ConsumeGadget(g)) return;
                for (int i = 0; i < state.parts.Count; i++)
                {
                    var p = state.parts[i];
                    if (p.hp > 0f && !p.isLocked && Vec3.Distance(aimPos, p.position) <= 4.5f)
                        p.status.ApplyCryo();
                }
                PlayClip(sfxCryoSpray);
                ShowStatus("液氮脆化生效 x" + affected + " (8s · 钝击/爆炸 +40%)");
            }
            else if (g == Phase2Gadget.AcidBomb)
            {
                int affected = 0;
                for (int i = 0; i < state.parts.Count; i++)
                {
                    var p = state.parts[i];
                    if (p.hp > 0f && !p.isLocked && Vec3.Distance(aimPos, p.position) <= 5.0f)
                        affected++;
                }
                if (affected == 0)
                {
                    ShowStatus("范围内无可腐蚀目标（未消耗）");
                    return;
                }
                if (!state.economy.ConsumeGadget(g)) return;
                for (int i = 0; i < state.parts.Count; i++)
                {
                    var p = state.parts[i];
                    if (p.hp > 0f && !p.isLocked && Vec3.Distance(aimPos, p.position) <= 5.0f)
                        p.status.ApplyAcid(3);
                }
                PlayClip(sfxAcidSplash);
                ShowStatus("强酸腐蚀区生效 x" + affected + " (6s · 普通目标硬度 -1)");
            }
            else if (g == Phase2Gadget.BlackHole)
            {
                int looseCount = CountLoosePilesInRadius(aimPos, 12f);
                if (looseCount == 0)
                {
                    ShowStatus("12m 内无松散零件可压缩（未消耗）");
                    return;
                }
                if (!state.economy.ConsumeGadget(g)) return;
                PlayClip(sfxBlackHolePull);
                int orbs = CompressionService.CollapseLoosePiles(
                    state.groundPiles, aimPos, 12f, ref state.nextBatchId, ref state.nextPileId);
                PlayClip(sfxBlackHoleCollapse);
                ShowStatus("奇点坍缩完成 · 生成 " + orbs + " 个高密压缩球");
            }
            RequestSaveIfWritable(false);
        }

        int CountLoosePilesInRadius(Vec3 center, float radius)
        {
            float sqrR = radius * radius;
            int found = 0;
            for (int i = 0; i < state.groundPiles.Count; i++)
            {
                var pile = state.groundPiles[i];
                if (pile == null || !pile.Valid) continue;
                if (Vec3.SqrDistance(pile.position, center) > sqrR) continue;
                for (int b = 0; b < pile.stock.batches.Count; b++)
                    if (!pile.stock.batches[b].isCompressed) { found++; break; }
            }
            return found;
        }

        void TickAcidStatuses(float dt)
        {
            scratchAcidCandidates.Clear();
            for (int i = 0; i < state.parts.Count; i++)
            {
                var p = state.parts[i];
                if (p.hp <= 0f)
                {
                    p.status.Clear();
                    continue;
                }
                int fixedCaster = p.status.acidCasterLevel;
                int ticks = p.status.Tick(dt);
                if (ticks > 0 && !p.isLocked && fixedCaster >= 1)
                {
                    scratchAcidCandidates.Add(new DamageCandidate
                    {
                        part = p,
                        rawDamage = ElementalStatusState.ComputeAcidTickDamage(fixedCaster) * ticks,
                        hitWeakpoint = false,
                        isPrimary = false,
                        toolLevelOverride = fixedCaster
                    });
                }
            }
            if (scratchAcidCandidates.Count > 0)
            {
                bool unlockedCore;
                DamageBatchResolver.ResolveBatchInto(
                    scratchAcidCandidates, 1, DamageType.AcidTick, 180f, state.protoTitan, scratchResults, out unlockedCore);
                HandleDamageResults(scratchResults, unlockedCore);
            }
        }

        void HandleDamageResults(List<DamageResultItem> results, bool coreJustUnlocked)
        {
            bool hasResults = results != null && results.Count > 0;
            if (!hasResults && !coreJustUnlocked) return;

            if (hasResults)
            {
                for (int i = 0; i < results.Count; i++)
                {
                    var r = results[i];
                    if (r.droppedPieces > 0)
                    {
                        var pile = new GroundPile2
                        {
                            pileId = state.nextPileId++,
                            visualKind = r.part.pickupKind,
                            position = new Vec3(r.part.position.x, 0.16f, r.part.position.z)
                        };
                        pile.stock.batches.Add(ScrapBatch.CreateLoose(
                            state.nextBatchId++, r.droppedPieces, r.part.unitPrice, false));
                        state.groundPiles.Add(pile);
                    }
                    if (r.broke) r.part.status.Clear();
                    if (r.broke && r.part.isTitanPart) PlayClip(sfxTitanPartDown);
                    if (r.broke && r.part.isTitanCore && !state.victory)
                    {
                        state.victory = true;
                        ShowStatus("原型泰坦核心已解构！Phase 2 验收通过！");
                        RequestSaveIfWritable(true);
                    }
                }
            }
            if (coreJustUnlocked)
            {
                PlayClip(sfxTitanCoreUnlock);
                ShowStatus("全部 3 块外甲已破除 · 泰坦核心已解锁！");
            }
            RequestSaveIfWritable(false);
        }

        Phase2PartState RaycastPart(float maxDist, out Vector3 hitPoint)
        {
            hitPoint = Vector3.zero;
            if (player == null || player.view == null) return null;

            Vector3 origin = player.view.transform.position;
            Vector3 dir = player.view.transform.forward;
            hitPoint = origin + dir * Mathf.Min(maxDist, 6f);
            if (dir.y < -0.05f)
            {
                float tGround = -origin.y / dir.y;
                if (tGround > 0.5f && tGround <= maxDist)
                    hitPoint = origin + dir * tGround;
            }

            var ray = new Ray(origin, dir);
            RaycastHit hit;
            int mask = ~(1 << PlayerLayer);
            if (Physics.Raycast(ray, out hit, maxDist, mask, QueryTriggerInteraction.Ignore))
            {
                hitPoint = hit.point;
                for (int i = 0; i < state.parts.Count; i++)
                {
                    if (state.parts[i].hp <= 0f) continue;
                    Transform tr;
                    if (partViewById.TryGetValue(state.parts[i].id, out tr) && tr != null &&
                        (hit.transform == tr || hit.transform.IsChildOf(tr)))
                        return state.parts[i];
                }
            }
            return null;
        }

        void SyncVisualsFromState()
        {
            for (int i = 0; i < state.parts.Count; i++)
            {
                Transform tr;
                if (partViewById.TryGetValue(state.parts[i].id, out tr) && tr != null)
                {
                    bool active = state.parts[i].hp > 0f;
                    if (tr.gameObject.activeSelf != active) tr.gameObject.SetActive(active);
                }
            }

            // Sync drone transforms + prune removed drones (zero-alloc)
            scratchActiveIds.Clear();
            for (int i = 0; i < state.drones.Count; i++)
            {
                var d = state.drones[i];
                scratchActiveIds.Add(d.droneId);
                GameObject go;
                if (!droneViews.TryGetValue(d.droneId, out go) && droneModelPrefab != null)
                {
                    go = Instantiate(droneModelPrefab);
                    go.name = "Drone_" + d.droneId;
                    droneViews[d.droneId] = go;
                }
                if (go != null) go.transform.position = new Vector3(d.position.x, Mathf.Max(1.4f, d.position.y), d.position.z);
            }
            PruneViews(droneViews);

            // Sync planted C4 visuals + prune detonated C4s (zero-alloc)
            scratchActiveIds.Clear();
            for (int i = 0; i < state.activeC4s.Count; i++)
            {
                var c4 = state.activeC4s[i];
                scratchActiveIds.Add(c4.chargeId);
                GameObject go;
                if (!c4Views.TryGetValue(c4.chargeId, out go) && c4ModelPrefab != null)
                {
                    go = Instantiate(c4ModelPrefab);
                    go.name = "C4_" + c4.chargeId;
                    c4Views[c4.chargeId] = go;
                }
                if (go != null)
                {
                    Vec3 pos = c4.fallbackPosition;
                    go.transform.position = new Vector3(pos.x, Mathf.Max(0.25f, pos.y + 0.65f), pos.z);
                }
            }
            PruneViews(c4Views);

            // Sync ground pile proxies (capped at 300 active proxies, nearest-to-player priority per GDD §8, zero-alloc)
            scratchActiveIds.Clear();
            int pileCount = state.groundPiles.Count;
            if (pileCount <= MaxVisiblePileProxies)
            {
                for (int i = 0; i < pileCount; i++)
                    UpdatePileView(state.groundPiles[i]);
            }
            else
            {
                scratchPileIndices.Clear();
                for (int i = 0; i < pileCount; i++) scratchPileIndices.Add(i);
                pileSortOrigin = state.playerPos;
                scratchPileIndices.Sort(cachedPileComparer);
                for (int i = 0; i < MaxVisiblePileProxies; i++)
                    UpdatePileView(state.groundPiles[scratchPileIndices[i]]);
            }
            PruneViews(pileViews);
        }

        int ComparePileByDistance(int a, int b)
        {
            float da = Vec3.SqrDistance(pileSortOrigin, state.groundPiles[a].position);
            float db = Vec3.SqrDistance(pileSortOrigin, state.groundPiles[b].position);
            int cmp = da.CompareTo(db);
            return cmp != 0 ? cmp : state.groundPiles[a].pileId.CompareTo(state.groundPiles[b].pileId);
        }

        void UpdatePileView(GroundPile2 p)
        {
            scratchActiveIds.Add(p.pileId);
            GameObject go;
            if (!pileViews.TryGetValue(p.pileId, out go))
            {
                var prefab = p.visualKind == 3 ? compressedOrbPrefab :
                    (loosePickupPrefabs != null && p.visualKind >= 0 && p.visualKind < loosePickupPrefabs.Length ? loosePickupPrefabs[p.visualKind] : null);
                if (prefab != null)
                {
                    go = Instantiate(prefab);
                    pileViews[p.pileId] = go;
                }
            }
            if (go != null) go.transform.position = new Vector3(p.position.x, p.position.y, p.position.z);
        }

        void PruneViews(Dictionary<int, GameObject> map)
        {
            scratchRemoveIds.Clear();
            foreach (var kv in map)
                if (!scratchActiveIds.Contains(kv.Key)) scratchRemoveIds.Add(kv.Key);
            for (int i = 0; i < scratchRemoveIds.Count; i++)
            {
                int id = scratchRemoveIds[i];
                if (map[id] != null) Destroy(map[id]);
                map.Remove(id);
            }
        }

        void OnGUI()
        {
            if (cachedWallet != state.economy.wallet)
            {
                cachedWallet = state.economy.wallet;
                hudWalletText = "$ " + cachedWallet;
            }
            int used = state.economy.bag.UsedSlots;
            if (cachedBagSlots != used || cachedBagCap != state.economy.bag.capacitySlots)
            {
                cachedBagSlots = used;
                cachedBagCap = state.economy.bag.capacitySlots;
                hudBagText = "背包 " + used + " / " + cachedBagCap + " 格";
            }
            int outerLeft = state.protoTitan.RemainingOuterPlates;
            if (cachedTitanOuter != outerLeft)
            {
                cachedTitanOuter = outerLeft;
                hudTitanText = outerLeft > 0 ? "原型泰坦外甲剩余: " + outerLeft + " / 3" : "原型泰坦核心已解锁！";
            }
            int qty = state.economy.gadgetCounts[activeGadgetIndex];
            if (cachedGadgetIdx != activeGadgetIndex || cachedGadgetQty != qty)
            {
                cachedGadgetIdx = activeGadgetIndex;
                cachedGadgetQty = qty;
                hudGadgetText = "[Q切换/G使用/R补给] " + Phase2ShopDefs.GadgetLabels[activeGadgetIndex] + " x" + qty;
            }

            GUI.Label(new Rect(24, 20, 460, 28), hudTitanText);
            GUI.Label(new Rect(24, 48, 520, 24), "回收站: [B]买无人机  [R]补给当前道具  [F5]手动保存");
            if (saveLoadCorrupted && !string.IsNullOrEmpty(saveLoadError))
                GUI.Label(new Rect(24, 76, 680, 28), "存档异常(已保留原文件): " + saveLoadError);
            GUI.Label(new Rect(24, Screen.height - 96, 260, 28), hudWalletText);
            GUI.Label(new Rect(24, Screen.height - 64, 260, 28), hudBagText);
            GUI.Label(new Rect(Screen.width - 390, Screen.height - 64, 370, 28), hudGadgetText);
            if (!string.IsNullOrEmpty(statusBanner))
                GUI.Label(new Rect(Screen.width * 0.5f - 240, Screen.height - 96, 480, 28), statusBanner);
        }

        void PlayClip(AudioClip clip)
        {
            if (sfxSource != null && clip != null) sfxSource.PlayOneShot(clip);
        }

        void ShowStatus(string text) { statusBanner = text; statusUntil = Time.time + 2.6f; }
        static Vec3 ToVec3(Vector3 v) { return new Vec3(v.x, v.y, v.z); }
    }
}
