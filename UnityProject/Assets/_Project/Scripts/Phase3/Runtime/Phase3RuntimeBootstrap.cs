using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ScrapBreaker.Phase2;
using UnityEngine;
using UnityEngine.UI;

namespace ScrapBreaker.Phase3
{
    [DisallowMultipleComponent]
    public sealed class Phase3RuntimeBootstrap : MonoBehaviour
    {
        public FirstPersonController player;
        public Transform hubTransform;
        public Transform unloadPlatformTransform;
        public Transform[] chunkRoots;
        public Transform[] partTransforms;
        public Transform[] vehicleTransforms;
        public GameObject[] toolModelPrefabs;
        public GameObject[] scrapPrefabs;
        public GameObject[] titanPrefabs;
        public Material scrapMaterial;
        public GameObject droneModelPrefab;
        public GameObject c4ModelPrefab;
        public GameObject compressedOrbPrefab;
        public GameObject[] loosePickupPrefabs;
        public ParticleSystem hitSparks;
        public ParticleSystem hitBurst;
        public Material weaponBeamMaterial;
        public Material weaponRingMaterial;

        public AudioSource sfxSource;
        public AudioSource bgmSourceA;
        public AudioSource bgmSourceB;
        public AudioClip bgmHub, bgmRuinsBase, bgmRuinsIntense, bgmDeepPit, bgmTitan;
        public AudioClip sfxHitWood, sfxHitMetal, sfxHitBlocked, sfxBreakBurst, sfxPickupPip;
        public AudioClip sfxSellTick, sfxSellComplete, sfxBagFull, sfxPerkAppear, sfxPerkSelect, sfxUiClick;
        public AudioClip sfxSawLoop, sfxSawOverheat, sfxTrikeDump;
        public AudioClip sfxBreakerHit, sfxBreakerSlam, sfxC4Plant, sfxC4Beep, sfxC4Explode;
        public AudioClip sfxCryoSpray, sfxCryoShatter, sfxAcidSplash, sfxBlackHolePull, sfxBlackHoleCollapse;
        public AudioClip sfxDroneHum, sfxDroneDeliver, sfxTitanPartDown, sfxTitanCoreUnlock;

        public Phase3SaveSnapshot state = new Phase3SaveSnapshot();
        public List<Phase3PartState> authoredTemplate = new List<Phase3PartState>();

        // Keep the schema at the JSON root. The optional runtime fields live alongside it
        // so existing snapshot readers and the editor's backup test see the same world.
        [Serializable]
        sealed class Timers
        {
            public float[] secondary = new float[8];
            public float heat, sprint, relay, primary;
            public double playSeconds; // Optional on older saves. Menu and cinematic time are excluded.
            public bool hot, sprintArmed;
            public int gadget;
            public bool Valid()
            {
                if (!(playSeconds >= 0 && playSeconds < long.MaxValue) ||
                    secondary == null || secondary.Length != 8 || gadget < 0 || gadget > 3 ||
                    !(heat >= 0 && heat <= 1 && sprint >= 0 && sprint <= 15 && relay >= 0 && relay <= 10 && primary >= 0 && primary <= 2)) return false;
                for (int i = 0; i < 8; i++)
                    if (!(secondary[i] >= 0 && secondary[i] <= Phase3Catalog.Tools[i].secondaryCooldown)) return false;
                return true;
            }
            public bool MatchesPerks(Phase3PerkState perks)
            {
                if (perks == null) return false;
                if ((sprintArmed || sprint > 0) && !perks.WasPerkChosen(17)) return false;
                if (relay > 0 && !perks.picked[2]) return false;
                return true;
            }
        }
        Timers clock = new Timers();
        const string SaveFile = "phase3_world.json";
        BoxCollider unloadDeck;
        Phase2AtomicSaveStorage disk;
        bool ready, readOnly, dirty, urgent, manual, shop, paused, draft, suppressFire;
        bool titleOpen = true, hasExistingSave, confirmNew, migratedExpandedSave;
        bool victoryCutscenePlayed;
        Phase3VictoryCutscene victoryFilm;
        Text replayVictory;
        int migratedOldPartCount;
        Vector3 playCameraPosition;
        Quaternion playCameraRotation;
        float playFov, guideUntil;
        float due, retry, now, bannerEnd, nextSound, scanEnd, nextHum, nextPip, nextFallSound, nextSellSound;
        int driving = -1, nearest = -1, cleared, armorLeft;
        ulong activeMask;
        Vector3 spawn;
        readonly Vec3[] garages = new Vec3[3];
        readonly float[] garageHeadings = new float[3];
        int initialSeed;
        readonly Dictionary<Transform,int> hitIndex = new Dictionary<Transform,int>();
        readonly Dictionary<int,int> byId = new Dictionary<int,int>();
        readonly Vector3[] mounts = {new Vector3(0,1.7f,.35f),new Vector3(0,3.18f,1.1f),new Vector3(0,1.78f,.35f)};
        readonly GameObject[] toolViews = new GameObject[8];
        readonly List<Phase3DamageCandidate> hits = new List<Phase3DamageCandidate>(512);
        readonly List<Phase3DamageResult> results = new List<Phase3DamageResult>(512);
        readonly RaycastHit[] surfaceHits = new RaycastHit[32];
        readonly Collider[] overlaps = new Collider[32];
        Camera eye;
        Transform head;
        AudioSource sawAudio, pickupAudio, comboAudio;
        WorldZone zone;
        int aim = -1, pickupCombo;
        float aimRange, recoil, charge, speed, pitch, look, elapsed, hover, nextRam, skiffPulseCd, vehPitch, vehRoll;
        float trauma, shakeClock, pickupComboUntil;
        double hitStopUntil;
        float preHitStopScale = 1f;
        Vector3 contact;
        bool weak, recalled, allowHubSale;
        Phase3Economy Money => state.economy;
        Phase3PerkState Perks => state.perks;
        ToolSpec Tool => Phase3Catalog.Tools[state.equippedToolIndex];
        VehicleState Ride => driving >= 0 ? state.vehicles[driving] : null;
        Vec3 Hub => V(hubTransform.position);
        // The rectangular deck is 18 x 14 m. A circular trigger would re-arm in its corners.
        // Convert distance to the edge into the radial coordinate expected by VehicleState.
        Vec3 ClosestDockPoint(Vec3 position)
        {
            var deck = unloadPlatformTransform;
            Vector3 local = deck.InverseTransformPoint(U(position));
            Vector3 half = unloadDeck ? unloadDeck.size*.5f : new Vector3(9,0,7);
            Vector3 center = unloadDeck ? unloadDeck.center : Vector3.zero;
            half.y = 2/Mathf.Max(.001f,Mathf.Abs(deck.lossyScale.y));
            Vector3 nearestPoint = Vector3.Max(center-half,Vector3.Min(center+half,local));
            return V(deck.TransformPoint(nearestPoint));
        }
        bool AtHub => Vec3.SqrDistance(state.playerPos,Hub) <= 64f;
        static Vec3 V(Vector3 a) => new Vec3(a.x,a.y,a.z);
        static Vector3 U(Vec3 a) => new Vector3(a.x,a.y,a.z);
        static bool Inside(Vec3 a) => Vec3.IsFinite(a) && Mathf.Abs(a.x) < 194.8f &&
            Mathf.Abs(a.z) < 194.8f && a.y > -13.5f && a.y < 39;

        [NonSerialized] Phase3PropPlacement[] catalogPlacements;
        Phase3PropPlacement[] CatalogPlacements
        {
            get { EnsureCatalogTemplate(); return catalogPlacements; }
        }

        public void EnsureCatalogTemplate()
        {
            if (authoredTemplate == null) authoredTemplate = new List<Phase3PartState>();
            if (authoredTemplate.Count == 0 || catalogPlacements == null || catalogPlacements.Length != authoredTemplate.Count)
            {
                var catalog = Phase3WorldCatalog.BuildCatalog();
                if (authoredTemplate.Count == 0) authoredTemplate = catalog.template;
                catalogPlacements = catalog.placements;
            }
        }
        static void Active(GameObject obj, bool value)
        {
            if (obj.activeSelf != value) obj.SetActive(value);
        }

        // No scene mutation. Editor validation and a real new game follow the same path.
        public Phase3SaveSnapshot CreateFreshSnapshot()
        {
            EnsureCatalogTemplate();
            // A second run can start while the camera is mounted on a vehicle far from the hub.
            var fresh = new Phase3SaveSnapshot { playerPos = V(ready ? spawn : player.Position) };
            if (ready) fresh.runSeed = initialSeed;
            else if (state != null) fresh.runSeed = state.runSeed;
            fresh.perks.seed = fresh.runSeed;
            fresh.parts.Capacity = authoredTemplate.Count;
            var armor = new List<Phase3PartState>(13);
            int[] counts = new int[4];
            foreach (var source in authoredTemplate)
            {
                var p = Phase3SaveSnapshot.FreshPart(source);
                fresh.parts.Add(p);
                if (p.isTitanCore || p.isTitanPart) armor.Add(p);
                if (p.isTitanCore) fresh.titan.corePartId = p.id;
                else if (p.isTitanPart)
                {
                    int g = p.titanGroup;
                    if (g < 0 || g > 3 || counts[g] == 3) throw new InvalidDataException("Invalid Titan group");
                    fresh.titan.GetGroupIds(g)[counts[g]++] = p.id;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                var slot = ready ? garages[i] : V(vehicleTransforms[i].position);
                var spec = VehicleCatalog.Specs[i];
                fresh.vehicles.Add(new VehicleState {
                    vehicleId = spec.vehicleId, kind = spec.kind, position = slot, garageSlotPos = slot,
                    yawDegrees = ready ? garageHeadings[i] : vehicleTransforms[i].eulerAngles.y, unloadLock = true,
                    cargo = new BatchInventory(spec.cargoCapacities[0])
                });
            }
            fresh.titan.Bind(armor);
            return fresh;
        }

        public bool ValidateSnapshot(Phase3SaveSnapshot s)
        {
            EnsureCatalogTemplate();
            if (s == null || s.layoutVersion != 1 || s.vehicles == null || s.vehicles.Count != 3 ||
                s.economy == null || s.economy.startingGrant != 0 || s.perks == null ||
                s.perks.seed != s.runSeed || s.runSeed < 0 || s.runSeed > 1000000000) return false;
            long cost = 0;
            for (int i = 0; i < 3; i++)
            {
                var car = s.vehicles[i];
                Vec3 home = ready ? garages[i] : V(vehicleTransforms[i].position);
                if (car == null || car.kind != (VehicleKind)i || car.recallLocked ||
                    Vec3.SqrDistance(car.garageSlotPos,home) > .0004f || (!car.owned && car.cargoTier != 0)) return false;
            }
            if (!s.Validate(authoredTemplate)) return false;
            var e = s.economy;
            for (int i = 1; i < e.highestToolLevel; i++) cost += Phase3Catalog.Tools[i].price;
            for (int i = 1; i <= e.bagTier; i++) cost += Phase3Catalog.BagPrices[i];
            for (int i = 1; i <= e.magnetTier; i++) cost += Phase3Catalog.MagnetPrices[i];
            for (int i = 1; i <= e.sortingTier; i++) cost += Phase3Catalog.SortingPrices[i];
            for (int i = 0; i < e.ownedDrones; i++) cost += Phase3Catalog.DronePrices[i];
            for (int i = 0; i < 4; i++) cost += e.gadgetCounts[i] * Phase2ShopDefs.GadgetPrices[i];
            foreach (var v in s.vehicles)
            {
                if (v.owned) cost += v.Spec.price;
                for (int k = 1; k <= v.cargoTier; k++) cost += v.Spec.cargoUpgradePrices[k];
            }
            if (e.spentTotal < cost) return false;
            for (int i = 0; i < s.parts.Count; i++)
            {
                var p = s.parts[i];
                if (p.unitPrice <= 0 || p.unitPrice > 10000 || p.pieces < 3)
                    return false;
            }
            var perks = s.perks;
            if (perks.firstSaleGranted != (e.soldRawCount > 0)) return false;
            int earned = (e.soldRawCount > 0 ? 1 : 0) + Math.Min(14, Mathf.FloorToInt(s.ComputeClearRatio()/.065f+.0001f));
            int expectedDrafts = Math.Max(s.migratedDraftFloor, earned);
            if (perks.draftsIssued != expectedDrafts) return false;
            return true;
        }

        Phase3SaveSnapshot Read(string json)
        {
            EnsureCatalogTemplate();
            migratedExpandedSave = false;
            migratedOldPartCount = 0;
            var s = JsonUtility.FromJson<Phase3SaveSnapshot>(json);
            bool expanded = false;
            int oldCount = 0;
            if (s != null)
            {
                if (s.parts != null && s.parts.Count > 0 && s.parts.Count < authoredTemplate.Count)
                {
                    oldCount = s.parts.Count;
                    expanded = s.TryExpandFromPrefix(authoredTemplate);
                }
                s.UpgradeLegacyCapacities();
            }
            if (!ValidateSnapshot(s)) return null;
            var timers = new Timers();
            JsonUtility.FromJsonOverwrite(json,timers);
            if (!timers.Valid() || !timers.MatchesPerks(s.perks)) return null;
            clock = timers;
            migratedExpandedSave = expanded;
            migratedOldPartCount = oldCount;
            return s;
        }

        Vec3 markedPosition;
        float markedHeading;
        void MarkMovement(Vec3 pos, float heading)
        {
            if (Vec3.SqrDistance(pos,markedPosition) < 4 && Mathf.Abs(Mathf.DeltaAngle(heading,markedHeading)) < 12) return;
            markedPosition = pos;
            markedHeading = heading;
            Changed();
        }

        void Changed(bool important = false)
        {
            if (readOnly) return;
            if (!dirty) due = Time.unscaledTime + 45;
            dirty = true;
            urgent |= important;
        }

        // Keep the v3 JSON format. Cache small blocks of the parts array, never a mutable
        // snapshot. Validate checks authored fields; compare all remaining fields exactly.
        const int PageSize = 32;
        [Serializable] sealed class PartPage { public List<Phase3PartState> parts = new List<Phase3PartState>(PageSize); }
        struct PartStamp
        {
            public Vec3 pos;
            public float hp, ice, acid, tick;
            public int mask, melt, caster;
            public bool locked, marked;
            public string name;
            public bool Matches(Phase3PartState p)
            {
                return hp == p.hp && pos.x == p.position.x && pos.y == p.position.y && pos.z == p.position.z &&
                    mask == p.paidMask && melt == p.meltStacks && locked == p.isLocked && marked == p.resonantMarked &&
                    ice == p.status.cryoRemaining && acid == p.status.acidRemaining && tick == p.status.acidNextTickDelay &&
                    caster == p.status.acidCasterLevel && name == p.displayName;
            }
            public void Capture(Phase3PartState p)
            {
                pos = p.position; hp = p.hp; mask = p.paidMask; melt = p.meltStacks; name = p.displayName;
                locked = p.isLocked; marked = p.resonantMarked; ice = p.status.cryoRemaining;
                acid = p.status.acidRemaining; tick = p.status.acidNextTickDelay; caster = p.status.acidCasterLevel;
            }
        }
        readonly PartPage page = new PartPage();
        readonly List<Phase3PartState> emptyParts = new List<Phase3PartState>();
        readonly StringBuilder json = new StringBuilder();
        PartStamp[] stamps;
        string[] pages;

        void CacheParts(List<Phase3PartState> parts)
        {
            if (stamps == null || stamps.Length != parts.Count)
            {
                stamps = new PartStamp[parts.Count];
                pages = new string[(parts.Count+PageSize-1)/PageSize];
                json.EnsureCapacity(512 * parts.Count + 4096);
            }
            for (int n = 0; n < pages.Length; n++)
            {
                int begin = n * PageSize, end = Math.Min(begin + PageSize,parts.Count);
                int i = begin;
                if (pages[n] != null)
                    while (i < end && stamps[i].Matches(parts[i])) i++;
                if (i == end) continue;
                page.parts.Clear();
                for (i = begin; i < end; i++) page.parts.Add(parts[i]);
                string block = JsonUtility.ToJson(page);
                if (!block.StartsWith("{\"parts\":[",StringComparison.Ordinal) || !block.EndsWith("]}",StringComparison.Ordinal))
                    throw new InvalidDataException("无法编码部件列表");
                pages[n] = block;
                for (i = begin; i < end; i++) stamps[i].Capture(parts[i]);
            }
            page.parts.Clear();
        }

        string SerializeWorld(Phase3SaveSnapshot snapshot, Timers timers)
        {
            if (!ValidateSnapshot(snapshot) || !timers.Valid() || !timers.MatchesPerks(snapshot.perks))
                throw new InvalidDataException("快照未通过守恒检查");
            var parts = snapshot.parts;
            CacheParts(parts);
            string header;
            // Only the main thread touches the live list. Restore it even on serializer failure.
            try { snapshot.parts = emptyParts; header = JsonUtility.ToJson(snapshot); }
            finally { snapshot.parts = parts; }
            const string marker = "\"parts\":[]";
            int at = header.IndexOf(marker,StringComparison.Ordinal);
            if (at < 0) throw new InvalidDataException("无法编码存档");
            at += marker.Length-1;
            json.Clear().Append(header,0,at);
            int prefix = "{\"parts\":[".Length;
            for (int n = 0; n < pages.Length; n++)
            {
                if (n > 0) json.Append(',');
                json.Append(pages[n],prefix,pages[n].Length-prefix-2);
            }
            string tail = JsonUtility.ToJson(timers);
            return json.Append(header,at,header.Length-at-1).Append(',').Append(tail,1,tail.Length-1).ToString();
        }

        // Single writer, one immutable payload in flight. New changes coalesce in dirty,
        // never in an unbounded queue. No Unity APIs or live state on the worker.
        readonly object writeGate = new object();
        Thread writer;
        string pendingJson;
        Exception writeError;
        volatile bool writing;
        bool stopWriter, quitSaved;

        void WriteLoop()
        {
            for (;;)
            {
                string payload;
                lock (writeGate)
                {
                    while (!writing && !stopWriter) Monitor.Wait(writeGate);
                    if (!writing) return;
                    payload = pendingJson;
                    pendingJson = null;
                }
                Exception error = null;
                try { disk.WriteAtomic(payload); }
                catch (Exception ex) { error = ex; }
                payload = null;
                lock (writeGate)
                {
                    writeError = error;
                    writing = false;
                    Monitor.PulseAll(writeGate);
                }
            }
        }

        void SaveFailed(Exception ex)
        {
            dirty = urgent = true;
            retry = Time.unscaledTime + 5;
            Banner("保存失败，已保留上一份进度");
            Debug.LogException(ex);
        }
        void FinishWrite(bool wait)
        {
            if (writing && !wait) return;
            if (wait)
                lock (writeGate)
                    while (writing) Monitor.Wait(writeGate);
            if (writeError != null)
            {
                SaveFailed(writeError);
                writeError = null;
            }
        }
        bool Flush(bool feedback = false)
        {
            if (feedback) return FlushSync(true);
            if (!ready || titleOpen || readOnly || !dirty || writing) return false;
            FinishWrite(false);
            if (Time.unscaledTime < retry) return false;
            try
            {
                string payload = SerializeWorld(state,clock);
                if (writer == null)
                {
                    writer = new Thread(WriteLoop) { IsBackground = true, Name = "Phase 3 save" };
                    writer.Start();
                }
                lock (writeGate)
                {
                    pendingJson = payload;
                    writing = true;
                    Monitor.PulseAll(writeGate);
                }
                dirty = urgent = false;
                retry = 0;
                return true;
            }
            catch (Exception ex) { SaveFailed(ex); return false; }
        }

        bool FlushSync(bool feedback = false)
        {
            FinishWrite(true);
            // Title browsing never creates a phantom save or rotates a recovered backup.
            if (!ready || titleOpen || readOnly) return true;
            try
            {
                disk.WriteAtomic(SerializeWorld(state,clock));
                hasExistingSave = true;
                dirty = urgent = manual = false;
                retry = 0;
                if (feedback) Banner("世界进度已保存");
                return true;
            }
            catch (Exception ex) { SaveFailed(ex); return false; }
        }

        void LateUpdate()
        {
            if (!ready) return;
            FinishWrite(false);
            if (manual) FlushSync(true);
            else if (dirty && !writing && Time.unscaledTime >= retry && (urgent || Time.unscaledTime >= due)) Flush(false);
            manual = false;
            // The flyover uses the same instanced skyline, even while gameplay is suspended.
            if (farField != null) farField.Render(scrapMaterial);
        }
        void OnApplicationPause(bool value) { if (value && !quitSaved) FlushSync(); }
        void OnApplicationQuit() { if (!quitSaved) FlushSync(); }

        void Start()
        {
            // A legacy scene still has thousands of Part_* children and no pooled prefab slots.
            // Bail out before opening the save file or trying to migrate against a stale layout.
            if (chunkRoots == null || chunkRoots.Length != WorldChunkGrid.TotalChunks ||
                scrapPrefabs == null || scrapPrefabs.Length != Phase3WorldCatalog.ScrapPrefabCount ||
                titanPrefabs == null || titanPrefabs.Length != Phase3WorldCatalog.TitanPrefabCount ||
                !scrapMaterial || !scrapMaterial.enableInstancing)
            {
                Debug.LogError("场景资源未更新。请执行 Scrap Breaker / Build Phase 3 World (390m)，再执行 Validate Phase 3。", this);
                enabled = false;
                return;
            }
            for (int k = 0; k < scrapPrefabs.Length + titanPrefabs.Length; k++)
            {
                var prefab = k < scrapPrefabs.Length ? scrapPrefabs[k] : titanPrefabs[k - scrapPrefabs.Length];
                var group = prefab ? prefab.GetComponent<LODGroup>() : null;
                if (group && group.lodCount == 3 && prefab.GetComponent<BoxCollider>()) continue;
                Debug.LogError("缺少碰撞盒或 LOD2，请重新生成 Phase 3 场景并验证预制体。槽位 " + k, this);
                enabled = false;
                return;
            }
            EnsureCatalogTemplate();
            spawn = player.Position;
            unloadDeck = unloadPlatformTransform.GetComponent<BoxCollider>();
            eye = player.view;
            if (eye) eye.farClipPlane = 720f;
            RenderSettings.fogDensity = 0.00115f;
            head = eye.transform;
            var initial = CreateFreshSnapshot();
            if (!ValidateSnapshot(initial))
            {
                Debug.LogError("Phase 3 新局模板无效，请执行 Validate Phase 3。",this);
                enabled = false;
                return;
            }
            state = initial;
            initialSeed = initial.runSeed;
            for (int i = 0; i < 3; i++)
            {
                garages[i] = initial.vehicles[i].garageSlotPos;
                garageHeadings[i] = initial.vehicles[i].yawDegrees;
            }
            bool archivedOldLayout = false;
            try
            {
                disk = new Phase2AtomicSaveStorage(Application.persistentDataPath, SaveFile);
                var loaded = disk.LoadWithBackup(Read);
                hasExistingSave = loaded != null;
                state = loaded ?? initial;
                if (migratedExpandedSave)
                {
                    TryBackupBeforeExpansion(disk, migratedOldPartCount);
                    Debug.Log($"Phase 3 已无损迁移旧档（{migratedOldPartCount} → {authoredTemplate.Count} 件），全部进度与资产完整保留。");
                }
            }
            catch (Exception ex)
            {
                if (TryArchiveOutdatedLayoutSave(disk, authoredTemplate.Count))
                {
                    archivedOldLayout = true;
                    state = initial;
                    Debug.Log("Phase 3 检测到旧版地图存档（部件数与新版不一致），已自动归档并开启新存档。");
                }
                else
                {
                    readOnly = true;
                    Debug.LogWarning("Phase 3 只读试玩，保留主档和备份。 " + ex.Message);
                }
            }
            for (int i = 0; i < toolViews.Length; i++)
            {
                toolViews[i] = Instantiate(toolModelPrefabs[i],head,false);
                Active(toolViews[i],false);
            }
            InitStreaming();
            InitQuality();
            InitEffects();
            InitUI();
            if (!readOnly) CacheParts(state.parts);
            ready = true;
            ApplyWorld();
            OpenTitle();
            if (archivedOldLayout) titleStatus.text = "地图已更新，旧存档已归档";
        }

        void ApplyWorld()
        {
            // A completed save remains replayable, including after returning to the title.
            victoryCutscenePlayed = state.victory;
            cleared = 0;
            Array.Clear(droneYaw, 0, droneYaw.Length);
            Array.Clear(droneLift, 0, droneLift.Length);
            Array.Clear(droneSpacing, 0, droneSpacing.Length);
            Array.Clear(droneAssistActive, 0, droneAssistActive.Length);
            fallingParts.Clear();
            Array.Clear(isFalling, 0, isFalling.Length);
            jiggleCount = 0;
            Array.Clear(isJiggling, 0, isJiggling.Length);
            closeChanges.Clear();
            nextChanges.Clear();
            farChanges.Clear();
            for (int i = 0; i < state.parts.Count; i++)
            {
                if (!isTitanSlot[i] && (shown[i] & Visible) != 0)
                {
                    ReleasePooledView(i, false);
                    visibleCount--;
                }
                if (!isTitanSlot[i]) shown[i] = 0;
            }
            if (farField != null) farField.ClearAll();

            grid.Build(state.parts);
            titanParts.Clear();
            for (int i = 0; i < state.parts.Count; i++)
            {
                var p = state.parts[i];
                p.displayName = authoredTemplate[i].displayName;
                if (isTitanSlot[i])
                {
                    if (partTransforms[i]) partTransforms[i].position = U(p.position);
                    titanParts.Add(p);
                }
                statusList.Track(i,p);
                if (p.hp <= 0) cleared++;
            }
            // Titan12System searches its bound list on each damage batch.
            state.titan.Bind(titanParts);
            armorLeft = state.titan.TotalRemainingArmorParts;

            // Load-time gravity sanity sweep (only drops truly midair saved props with gap > 0.35m)
            Phase3StackSolver.ComputeLoadTimeDrops(state.parts, CatalogPlacements, grid, solverDrops);
            for (int k = 0; k < solverDrops.Count; k++)
            {
                var d = solverDrops[k];
                int idx = d.partIndex;
                var part = state.parts[idx];
                if (part == null || part.hp <= 0f || part.isTitanPart || part.isTitanCore) continue;
                float targetY = Mathf.Min(part.position.y, d.targetY);
                if (part.position.y - targetY <= 0.35f) continue;
                isFalling[idx] = true;
                activeFallTargets[idx] = targetY;
                fallingParts.Add(new FallSlot { partIdx = idx, targetY = targetY, velocity = 0f });
            }

            for (int i = 0; i < 3; i++)
            {
                var car = state.vehicles[i];
                var root = vehicleTransforms[i];
                if (root.parent && UnderChunk(root)) root.SetParent(transform,true);
                if (!Inside(car.position)) car.RecallToGarage();
                if (Vec3.SqrDistance(car.position,ClosestDockPoint(car.position)) <= 1) car.unloadLock = true;
                root.SetPositionAndRotation(U(car.position),Quaternion.Euler(0,car.yawDegrees,0));
                Active(root.gameObject,car.owned);
            }
            Vector3 start = U(state.playerPos);
            UpdateChunks(state.playerPos,true);
            if (farField != null)
            {
                for (int i = 0; i < state.parts.Count; i++)
                {
                    if (!isTitanSlot[i] && state.parts[i].hp > 0f && (shown[i] & Visible) == 0)
                        farField.Add(i, partPrefabKind[i], PartMatrix(i));
                }
            }
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++)
            {
                var car = state.vehicles[i];
                if (!car.owned) continue;
                var rot = Quaternion.Euler(0,car.yawDegrees,0);
                if (Obstructed(i,U(car.position),rot))
                {
                    car.RecallToGarage();
                    vehicleTransforms[i].SetPositionAndRotation(U(car.position),Quaternion.Euler(0,car.yawDegrees,0));
                }
            }
            Physics.SyncTransforms();
            if (!Inside(state.playerPos) || !SafeFoot(start,out start))
            {
                start = spawn;
                for (int i = 0; i < 3; i++)
                    if (state.vehicles[i].owned && Vec3.SqrDistance(state.playerPos,state.vehicles[i].position) < 16 &&
                        FindExit(i,out var beside)) { start = beside; break; }
            }
            player.Place(start,0);
            state.playerPos = V(start);
            markedPosition = state.playerPos;
            markedHeading = 0;
            if (streamFocus.x != start.x || streamFocus.z != start.z) UpdateChunks(state.playerPos,true);
            allowHubSale = !AtHub;
            SyncViews();
        }

        static void TryBackupBeforeExpansion(Phase2AtomicSaveStorage storage, int oldCount)
        {
            if (storage == null || oldCount <= 0 || !File.Exists(storage.SavePath)) return;
            try
            {
                string dir = Path.GetDirectoryName(storage.SavePath);
                string dst = Path.Combine(dir, "phase3_world_pre_expand_" + oldCount + ".json");
                if (!File.Exists(dst)) File.Copy(storage.SavePath, dst);
            }
            catch { }
        }

        // Only archives valid saves from an older map part count so map density updates never trap players in read-only mode.
        static bool TryArchiveOutdatedLayoutSave(Phase2AtomicSaveStorage storage, int expectedParts)
        {
            if (storage == null || !File.Exists(storage.SavePath)) return false;
            try
            {
                var old = JsonUtility.FromJson<Phase3SaveSnapshot>(File.ReadAllText(storage.SavePath));
                if (old == null || old.schemaVersion != 3 || old.parts == null || old.parts.Count == 0 ||
                    old.parts.Count == expectedParts) return false;
                string tag = "phase3_world_old_" + old.parts.Count;
                string dir = Path.GetDirectoryName(storage.SavePath);
                string dstMain = Path.Combine(dir, tag + ".json");
                string dstBak = Path.Combine(dir, tag + ".json.bak");
                if (File.Exists(dstMain)) File.Delete(dstMain);
                File.Move(storage.SavePath, dstMain);
                if (File.Exists(storage.BackupPath))
                {
                    if (File.Exists(dstBak)) File.Delete(dstBak);
                    File.Move(storage.BackupPath, dstBak);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        // Stage a complete new world before rotating the old run out of both live save slots.
        static void InstallNewWorld(Phase2AtomicSaveStorage storage, string payload, bool existing)
        {
            if (!existing)
            {
                if (File.Exists(storage.SavePath) || File.Exists(storage.BackupPath))
                    throw new IOException("存档已发生变化，请重新启动游戏");
                storage.WriteAtomic(payload);
                return;
            }

            // A missing or corrupt main file must never become the manual archive.
            if (storage.RecoveredFromBackup)
                storage.WriteAtomic(File.ReadAllText(storage.BackupPath));
            string directory = Path.GetDirectoryName(storage.SavePath);
            string name = "phase3_world_manual_" + DateTime.UtcNow.Ticks + ".json";
            string archive = Path.Combine(directory,name);
            var staged = new Phase2AtomicSaveStorage(directory,name + ".new");
            if (!File.Exists(storage.SavePath) || File.Exists(archive) || File.Exists(archive + ".bak"))
                throw new IOException("无法归档当前存档");
            staged.WriteAtomic(payload);
            bool movedBackup = false;
            try
            {
                if (File.Exists(storage.BackupPath))
                {
                    File.Move(storage.BackupPath,archive + ".bak");
                    movedBackup = true;
                }
                File.Replace(staged.SavePath,storage.SavePath,archive,true);
            }
            catch
            {
                if (movedBackup && !File.Exists(storage.BackupPath))
                    File.Move(archive + ".bak",storage.BackupPath);
                throw;
            }
            finally
            {
                if (File.Exists(staged.SavePath)) File.Delete(staged.SavePath);
            }
        }

        void StartNewGame()
        {
            if (!FlushSync()) return;
            if (hasExistingSave && !confirmNew)
            {
                confirmNew = true;
                newButton.text = "确认归档旧档并开始新局？";
                return;
            }
            CancelConfirmation();
            Phase3SaveSnapshot fresh;
            var freshClock = new Timers();
            try
            {
                fresh = CreateFreshSnapshot();
                string payload = SerializeWorld(fresh,freshClock);
                if (!readOnly) InstallNewWorld(disk,payload,hasExistingSave);
            }
            catch (Exception ex)
            {
                titleStatus.text = "新局创建失败，请检查存档目录后重试";
                Debug.LogException(ex);
                return;
            }

            state = fresh;
            clock = freshClock;
            migratedExpandedSave = false;
            hasExistingSave = !readOnly;
            dirty = urgent = manual = weak = recalled = false;
            driving = nearest = aim = -1;
            hits.Clear();
            results.Clear();
            fallingParts.Clear();
            jiggleCount = 0;
            stepPhase = gait = speed = look = pitch = recoil = charge = elapsed = hover = nextRam = skiffPulseCd = vehPitch = vehRoll = retry = 0;
            nextSound = nextHum = nextPip = nextFallSound = nextSellSound = nextPickupText = nextWeakText = nextComboSound = 0;
            nextRamSound = nextDrillSound = nextBreakSound = nextDroneSound = nextChillSound = nextBeepSound = 0;
            scanCount = pickupCombo = pendingPickup = streak = popupCursor = 0;
            scanEnd = pickupComboUntil = comboTime = comboGroup.alpha = 0;
            for (int i = 0; i < popups.Length; i++) popups[i].life = popups[i].group.alpha = 0;
            ClearAllVfx();
            lastCompleted = lastTool = lastGadget = lastDroneStatusKey = -1;
            EnterGame(true);
        }

        void OpenTitle()
        {
            titleOpen = true;
            shop = paused = draft = false;
            speed = 0;
            SetCursor();
            Active(toolViews[state.equippedToolIndex],false);
            playCameraPosition = head.localPosition;
            playCameraRotation = head.localRotation;
            playFov = eye.fieldOfView;
            head.SetPositionAndRotation(new Vector3(-12,13,-73),Quaternion.Euler(11,34,0));
            eye.fieldOfView = 58;
            UpdateChunks(V(head.position + head.forward*35),true);
            feedback.text = "";
            titleStatus.text = readOnly ? "只读试玩 · 主档与备份均已保留，本次进度不会保存" :
                migratedExpandedSave ? "地图已加密至 " + state.parts.Count.ToString("N0") + " 件 · 原有进度已完整保留" :
                disk.RecoveredFromBackup ? "已从备份恢复进度" : "";
            Active(continueButton.transform.parent.gameObject,hasExistingSave);
            if (hasExistingSave)
            {
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                continueButton.text = "继续存档  ·  $" + Money.wallet.ToString("N0",culture) + "  ·  " +
                    (100f*cleared/state.parts.Count).ToString("F1",culture) + "%";
            }
            titleButtons.anchoredPosition = new Vector2(0,hasExistingSave ? 0 : 35);
            CancelConfirmation();
            ShowControls(false);
        }

        void EnterGame(bool newRun = false)
        {
            titleOpen = false;
            if (newRun) ApplyWorld();
            else head.SetLocalPositionAndRotation(playCameraPosition,playCameraRotation);
            eye.fieldOfView = playFov;
            if (!newRun) UpdateChunks(state.playerPos,true);
            if (driving < 0) Equip(state.equippedToolIndex);
            if (!readOnly && (disk.RecoveredFromBackup || migratedExpandedSave)) Changed(true);
            guideUntil = Money.soldRawCount == 0 && cleared == 0 ? elapsed + 16 : 0;
            UpdateDraft();
            SetCursor();
            RefreshHUD();
        }

        bool UnderChunk(Transform tr)
        {
            for (int i = 0; i < chunkRoots.Length; i++) if (tr.IsChildOf(chunkRoots[i])) return true;
            return false;
        }

        const byte Visible = 1, Solid = 2, Cast = 4;
        const int StreamBudget = 128;
        const float CollisionRadius = 42f;
        const float LeadRadius = 46f;
        const int FarFieldBuckets = 9; // 0..7 scrapPrefabs + 8 titanPrefabs[0]
        Phase3PartGrid grid;
        Phase3StatusList statusList;
        readonly List<Phase3PartState> titanParts = new List<Phase3PartState>(13);
        readonly List<MeshRenderer> casters = new List<MeshRenderer>();
        readonly List<MeshRenderer> renderScratch = new List<MeshRenderer>();
        Collider[] partCollider;
        int[] casterStart;
        byte[] shown;
        byte[] partPrefabKind;
        float[] partYaw;
        float[] partScale;
        bool[] isTitanSlot;
        bool[] isFalling;
        float[] activeFallTargets;
        bool[] isJiggling;
        PooledScrapView[] activeViewRefs;
        ScrapViewPool viewPool;
        Phase3FarFieldRenderer farField;
        Transform streamedRoot;
        Vec3 streamFocus, ahead;
        bool prefetch, checkAhead;
        int visibleCount, shadowCount, budgetFrame = -1, budgetLeft;
        float castRadius, activeViewRadius = 56f;

        sealed class PooledScrapView
        {
            public byte kind;
            public GameObject go;
            public Transform tr;
            public BoxCollider col;
            public MeshRenderer shadowCaster;
            public bool shadowsOn;
        }

        sealed class ScrapViewPool
        {
            readonly Stack<PooledScrapView>[] buckets = new Stack<PooledScrapView>[FarFieldBuckets];
            readonly GameObject[] prefabs = new GameObject[FarFieldBuckets];
            readonly Material scrapMat;
            readonly Transform parent;
            readonly List<MeshRenderer> scratch = new List<MeshRenderer>(8);

            public ScrapViewPool(Transform parent, GameObject[] scrapPrefabs, GameObject[] titanPrefabs, Material scrapMat, int[] kindCounts)
            {
                this.parent = parent;
                this.scrapMat = scrapMat;
                for (int k = 0; k < FarFieldBuckets; k++)
                {
                    prefabs[k] = k < 8
                        ? (scrapPrefabs != null && k < scrapPrefabs.Length ? scrapPrefabs[k] : null)
                        : (titanPrefabs != null && titanPrefabs.Length > 0 ? titanPrefabs[0] : null);
                    int warm = kindCounts != null && k < kindCounts.Length ? Mathf.Min(96, kindCounts[k] / 14 + 4) : 16;
                    buckets[k] = new Stack<PooledScrapView>(Mathf.Max(8, warm));
                    if (prefabs[k])
                        for (int w = 0; w < warm; w++)
                            buckets[k].Push(Create(k));
                }
            }

            PooledScrapView Create(int kind)
            {
                var go = Instantiate(prefabs[kind], parent, false);
                var col = go.GetComponent<BoxCollider>();
                if (!col) col = RuntimeFitBoxCollider(go);
                col.enabled = false;
                scratch.Clear();
                go.GetComponentsInChildren(true, scratch);
                // M2 bakes one LOD0 caster. Never infer shadow eligibility from a mesh name.
                MeshRenderer caster = null;
                for (int i = 0; i < scratch.Count; i++)
                {
                    var mr = scratch[i];
                    if (kind == 8 && scrapMat) mr.sharedMaterial = scrapMat;
                    if (mr.shadowCastingMode == ShadowCastingMode.Off) continue;
                    caster = mr;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
                scratch.Clear();
                go.SetActive(false);
                return new PooledScrapView
                {
                    kind = (byte)kind,
                    go = go,
                    tr = go.transform,
                    col = col,
                    shadowCaster = caster,
                    shadowsOn = false
                };
            }

            public PooledScrapView Acquire(byte kind)
            {
                int k = kind < FarFieldBuckets ? kind : 0;
                if (buckets[k].Count > 0) return buckets[k].Pop();
                if (!prefabs[k]) return null;
                return Create(k);
            }

            public void Release(PooledScrapView view)
            {
                if (view == null) return;
                if (view.col) view.col.enabled = false;
                if (view.shadowsOn)
                {
                    if (view.shadowCaster) view.shadowCaster.shadowCastingMode = ShadowCastingMode.Off;
                    view.shadowsOn = false;
                }
                if (view.go.activeSelf) view.go.SetActive(false);
                buckets[view.kind].Push(view);
            }
        }

        sealed class Phase3FarFieldRenderer
        {
            const int MaxBatch = 1023;
            sealed class Bucket
            {
                public Mesh lod2Mesh;
                public Matrix4x4 localMatrix;
                public bool hasLocalOffset;
                public int[] partIndices;
                // The arrays submitted to Unity are the dense store. Swap-remove can
                // cross a 1023-instance boundary without repacking the rest of a kind.
                public Matrix4x4[][] slices;
                public int count;
                public void Store(int slot, Matrix4x4 world)
                {
                    slices[slot / MaxBatch][slot % MaxBatch] = hasLocalOffset ? world * localMatrix : world;
                }
            }

            readonly Bucket[] buckets = new Bucket[FarFieldBuckets];
            readonly int[] farSlot;
            readonly byte[] farBucket;
            int totalInstancedCount;

            public int TotalInstancedCount { get { return totalInstancedCount; } }

            public Phase3FarFieldRenderer(int partCount, GameObject[] scrapPrefabs, GameObject[] titanPrefabs, int[] kindCounts)
            {
                farSlot = new int[partCount];
                farBucket = new byte[partCount];
                for (int i = 0; i < partCount; i++) farSlot[i] = -1;

                for (int k = 0; k < FarFieldBuckets; k++)
                {
                    GameObject prefab = k < 8
                        ? (scrapPrefabs != null && k < scrapPrefabs.Length ? scrapPrefabs[k] : null)
                        : (titanPrefabs != null && titanPrefabs.Length > 0 ? titanPrefabs[0] : null);
                    int cap = kindCounts != null && k < kindCounts.Length ? Mathf.Max(1, kindCounts[k]) : 1;
                    int numSlices = (cap + MaxBatch - 1) / MaxBatch;
                    var slices = new Matrix4x4[numSlices][];
                    for (int s = 0; s < numSlices; s++)
                        slices[s] = new Matrix4x4[Math.Min(MaxBatch, cap - s * MaxBatch)];
                    Mesh lodMesh = ResolveLod2Mesh(prefab, out Matrix4x4 localMat, out bool hasOffset);
                    buckets[k] = new Bucket
                    {
                        lod2Mesh = lodMesh,
                        localMatrix = localMat,
                        hasLocalOffset = hasOffset,
                        partIndices = new int[cap],
                        slices = slices
                    };
                }
            }

            static Mesh ResolveLod2Mesh(GameObject prefab, out Matrix4x4 localMatrix, out bool hasOffset)
            {
                localMatrix = Matrix4x4.identity;
                hasOffset = false;
                if (!prefab) return null;

                Transform chosen = null;
                Mesh mesh = null;

                var lg = prefab.GetComponent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    if (lods != null && lods.Length > 0)
                    {
                        var rs = lods[lods.Length - 1].renderers;
                        if (rs != null)
                        {
                            for (int i = 0; i < rs.Length; i++)
                            {
                                if (!rs[i]) continue;
                                var mf = rs[i].GetComponent<MeshFilter>();
                                if (mf && mf.sharedMesh) { chosen = mf.transform; mesh = mf.sharedMesh; break; }
                            }
                        }
                    }
                }
                if (!mesh)
                {
                    var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                    for (int i = 0; i < filters.Length; i++)
                    {
                        if (filters[i].sharedMesh && filters[i].gameObject.name.EndsWith("_LOD2", StringComparison.Ordinal))
                        { chosen = filters[i].transform; mesh = filters[i].sharedMesh; break; }
                    }
                    if (!mesh)
                    {
                        for (int i = 0; i < filters.Length; i++)
                        {
                            if (filters[i].sharedMesh && filters[i].gameObject.name.EndsWith("_LOD1", StringComparison.Ordinal))
                            { chosen = filters[i].transform; mesh = filters[i].sharedMesh; break; }
                        }
                    }
                    if (!mesh && filters.Length > 0 && filters[0].sharedMesh)
                    { chosen = filters[0].transform; mesh = filters[0].sharedMesh; }
                }
                if (chosen && chosen != prefab.transform)
                {
                    localMatrix = prefab.transform.worldToLocalMatrix * chosen.localToWorldMatrix;
                    hasOffset = localMatrix != Matrix4x4.identity;
                }
                return mesh;
            }

            public void ClearAll()
            {
                for (int k = 0; k < FarFieldBuckets; k++) buckets[k].count = 0;
                for (int i = 0; i < farSlot.Length; i++) farSlot[i] = -1;
                totalInstancedCount = 0;
            }

            public void Add(int partIdx, byte kind, Matrix4x4 worldMatrix)
            {
                if (farSlot[partIdx] >= 0) { UpdateTransform(partIdx, worldMatrix); return; }
                byte bk = kind < FarFieldBuckets ? kind : (byte)0;
                var b = buckets[bk];
                if (b.count >= b.partIndices.Length) throw new InvalidOperationException("Invalid catalog bucket capacity.");
                int slot = b.count++;
                b.partIndices[slot] = partIdx;
                b.Store(slot, worldMatrix);
                farSlot[partIdx] = slot;
                farBucket[partIdx] = bk;
                totalInstancedCount++;
            }

            public void Remove(int partIdx)
            {
                int slot = farSlot[partIdx];
                if (slot < 0) return;
                var b = buckets[farBucket[partIdx]];
                int last = --b.count;
                if (slot != last)
                {
                    int moved = b.partIndices[last];
                    b.partIndices[slot] = moved;
                    b.slices[slot / MaxBatch][slot % MaxBatch] = b.slices[last / MaxBatch][last % MaxBatch];
                    farSlot[moved] = slot;
                }
                farSlot[partIdx] = -1;
                totalInstancedCount--;
            }

            public void UpdateTransform(int partIdx, Matrix4x4 worldMatrix)
            {
                int slot = farSlot[partIdx];
                if (slot < 0) return;
                var b = buckets[farBucket[partIdx]];
                b.Store(slot, worldMatrix);
            }

            public void Render(Material mat)
            {
                if (!mat) return;
                for (int k = 0; k < FarFieldBuckets; k++)
                {
                    var b = buckets[k];
                    if (b.count == 0 || !b.lod2Mesh) continue;
                    int left = b.count;
                    int sliceIdx = 0;
                    while (left > 0)
                    {
                        int batch = left > MaxBatch ? MaxBatch : left;
                        Graphics.DrawMeshInstanced(b.lod2Mesh, 0, mat, b.slices[sliceIdx], batch, null, ShadowCastingMode.Off, true);
                        left -= batch;
                        sliceIdx++;
                    }
                }
            }
        }

        static BoxCollider RuntimeFitBoxCollider(GameObject root)
        {
            var box = root.GetComponent<BoxCollider>();
            if (!box) box = root.AddComponent<BoxCollider>();
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds localBounds = new Bounds();
            Matrix4x4 rootInv = root.transform.worldToLocalMatrix;
            for (int i = 0; i < filters.Length; i++)
            {
                var mesh = filters[i].sharedMesh;
                if (!mesh) continue;
                Bounds mb = mesh.bounds;
                Matrix4x4 toRoot = rootInv * filters[i].transform.localToWorldMatrix;
                Vector3 min = mb.min, max = mb.max;
                for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                for (int cz = 0; cz < 2; cz++)
                {
                    Vector3 p = toRoot.MultiplyPoint3x4(new Vector3(cx == 0 ? min.x : max.x, cy == 0 ? min.y : max.y, cz == 0 ? min.z : max.z));
                    if (!hasBounds) { localBounds = new Bounds(p, Vector3.zero); hasBounds = true; }
                    else localBounds.Encapsulate(p);
                }
            }
            if (hasBounds)
            {
                box.center = localBounds.center;
                box.size = new Vector3(Mathf.Max(0.45f, localBounds.size.x), Mathf.Max(0.45f, localBounds.size.y), Mathf.Max(0.45f, localBounds.size.z));
            }
            return box;
        }

        Matrix4x4 PartMatrix(int i)
        {
            var p = state.parts[i];
            float sc = partScale[i];
            return Matrix4x4.TRS(U(p.position), Quaternion.Euler(0f, partYaw[i], 0f), new Vector3(sc, sc, sc));
        }

        sealed class StreamQueue
        {
            readonly int[] items;
            readonly bool[] queued;
            int head, tail, count;
            public StreamQueue(int size) { items = new int[size]; queued = new bool[size]; }
            public void Add(int i)
            {
                if (queued[i]) return;
                queued[i] = true;
                items[tail] = i;
                tail = (tail+1)%items.Length;
                count++;
            }
            public int Pop()
            {
                if (count == 0) return -1;
                int i = items[head];
                head = (head+1)%items.Length;
                count--;
                queued[i] = false;
                return i;
            }
            public void Clear() { while (Pop() >= 0) {} }
        }
        StreamQueue closeChanges, nextChanges, farChanges;

        void InitStreaming()
        {
            EnsureCatalogTemplate();
            var placements = CatalogPlacements;
            int count = authoredTemplate.Count;
            partTransforms = new Transform[count];
            grid = new Phase3PartGrid(count);
            statusList = new Phase3StatusList(count);
            partCollider = new Collider[count];
            casterStart = new int[count + 1];
            shown = new byte[count];
            partPrefabKind = new byte[count];
            partYaw = new float[count];
            partScale = new float[count];
            isTitanSlot = new bool[count];
            isFalling = new bool[count];
            activeFallTargets = new float[count];
            isJiggling = new bool[count];
            activeViewRefs = new PooledScrapView[count];
            closeChanges = new StreamQueue(count);
            nextChanges = new StreamQueue(count);
            farChanges = new StreamQueue(count);

            streamedRoot = new GameObject("Streamed scrap").transform;
            streamedRoot.SetParent(transform, false);

            var kindCounts = new int[FarFieldBuckets];
            for (int i = 0; i < count; i++)
            {
                var p = authoredTemplate[i];
                byId[p.id] = i;
                var pl = placements[i];
                partPrefabKind[i] = pl.prefabKind;
                partYaw[i] = pl.yawDeg;
                partScale[i] = pl.scale > 0.01f ? pl.scale : 1f;
                bool titan = p.isTitanPart || p.isTitanCore;
                isTitanSlot[i] = titan;
                if (titan)
                {
                    int ti = Mathf.Clamp(pl.prefabKind - 8, 0, titanPrefabs != null ? titanPrefabs.Length - 1 : 0);
                    GameObject prefab = titanPrefabs != null && ti < titanPrefabs.Length ? titanPrefabs[ti] : null;
                    if (prefab)
                    {
                        Transform parent = chunkRoots != null && p.chunkIndex >= 0 && p.chunkIndex < chunkRoots.Length && chunkRoots[p.chunkIndex]
                            ? chunkRoots[p.chunkIndex] : transform;
                        var go = Instantiate(prefab, U(p.position), Quaternion.Euler(0f, partYaw[i], 0f), parent);
                        go.transform.localScale = Vector3.one * partScale[i];
                        partTransforms[i] = go.transform;
                        hitIndex[go.transform] = i;
                        var col = go.GetComponent<BoxCollider>();
                        if (!col) col = RuntimeFitBoxCollider(go);
                        partCollider[i] = col;
                        casterStart[i] = casters.Count;
                        renderScratch.Clear();
                        go.GetComponentsInChildren(true, renderScratch);
                        for (int r = 0; r < renderScratch.Count; r++)
                        {
                            var mr = renderScratch[r];
                            if (mr.shadowCastingMode != ShadowCastingMode.Off) casters.Add(mr);
                        }
                        if (col && col.enabled) shown[i] |= Solid;
                        if (casterStart[i] != casters.Count) shown[i] |= Cast;
                        if (go.activeSelf) shown[i] |= Visible;
                        if ((shown[i] & Visible) != 0) visibleCount++;
                        if ((shown[i] & Cast) != 0) shadowCount++;
                    }
                    casterStart[i + 1] = casters.Count;
                }
                else
                {
                    byte bk = pl.prefabKind < FarFieldBuckets ? pl.prefabKind : (byte)0;
                    partPrefabKind[i] = bk;
                    kindCounts[bk]++;
                    casterStart[i + 1] = casters.Count;
                }
            }
            renderScratch.Clear();
            viewPool = new ScrapViewPool(streamedRoot, scrapPrefabs, titanPrefabs, scrapMaterial, kindCounts);
            farField = new Phase3FarFieldRenderer(count, scrapPrefabs, titanPrefabs, kindCounts);
        }

        void ReleasePooledView(int i, bool addToFarFieldIfAlive)
        {
            var view = activeViewRefs[i];
            if (view != null)
            {
                if (isJiggling[i]) ResetJiggleForPart(i);
                if (view.shadowsOn) shadowCount--;
                hitIndex.Remove(view.tr);
                viewPool.Release(view);
                activeViewRefs[i] = null;
                partTransforms[i] = null;
                partCollider[i] = null;
            }
            if (addToFarFieldIfAlive && farField != null && state.parts[i].hp > 0f)
                farField.Add(i, partPrefabKind[i], PartMatrix(i));
        }

        byte Desired(int i)
        {
            var p = state.parts[i];
            if (p.hp <= 0f) return 0;
            float dx = p.position.x - streamFocus.x, dz = p.position.z - streamFocus.z;
            float d = dx * dx + dz * dz;
            if (isTitanSlot[i])
            {
                byte tBits = Visible | Solid;
                if (d <= castRadius * castRadius && casterStart[i] < casterStart[i + 1]) tBits |= Cast;
                return tBits;
            }
            if (d > activeViewRadius * activeViewRadius && !isFalling[i] && !isJiggling[i])
                return 0;

            byte bits = Visible;
            if (d <= CollisionRadius * CollisionRadius) bits |= Solid;
            else if (prefetch && d <= LeadRadius * LeadRadius)
            {
                float x = p.position.x - ahead.x, z = p.position.z - ahead.z;
                if (x * x + z * z <= CollisionRadius * CollisionRadius) bits |= Solid;
            }
            if (d <= castRadius * castRadius) bits |= Cast;
            return bits;
        }

        void SetPart(int i, byte bits)
        {
            if (bits == 0 && !isTitanSlot[i] && farField != null && state.parts[i].hp <= 0f)
                farField.Remove(i);
            int diff = shown[i] ^ bits;
            if (diff == 0) return;

            if (isTitanSlot[i])
            {
                if ((diff & Solid) != 0 && partCollider[i]) partCollider[i].enabled = (bits & Solid) != 0;
                if ((diff & Cast) != 0)
                {
                    bool on = (bits & Cast) != 0;
                    shadowCount += on ? 1 : -1;
                    for (int k = casterStart[i]; k < casterStart[i + 1]; k++)
                        casters[k].shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }
                if ((diff & Visible) != 0)
                {
                    bool on = (bits & Visible) != 0;
                    visibleCount += on ? 1 : -1;
                    if (partTransforms[i]) Active(partTransforms[i].gameObject, on);
                }
                shown[i] = bits;
                return;
            }

            if ((diff & Visible) != 0)
            {
                bool on = (bits & Visible) != 0;
                if (on)
                {
                    var view = viewPool.Acquire(partPrefabKind[i]);
                    if (view == null) return;
                    if (farField != null) farField.Remove(i);
                    var p = state.parts[i];
                    view.tr.SetPositionAndRotation(U(p.position), Quaternion.Euler(0f, partYaw[i], 0f));
                    view.tr.localScale = Vector3.one * partScale[i];
                    if (view.col) view.col.enabled = (bits & Solid) != 0;
                    bool castOn = (bits & Cast) != 0 && view.shadowCaster;
                    if (castOn)
                    {
                        view.shadowCaster.shadowCastingMode = ShadowCastingMode.On;
                        view.shadowsOn = true;
                        shadowCount++;
                    }
                    Active(view.go, true);
                    activeViewRefs[i] = view;
                    partTransforms[i] = view.tr;
                    partCollider[i] = view.col;
                    hitIndex[view.tr] = i;
                    visibleCount++;
                    shown[i] = (byte)(castOn ? bits : (bits & ~Cast));
                }
                else
                {
                    visibleCount--;
                    ReleasePooledView(i, true);
                    shown[i] = 0;
                }
                return;
            }

            var activeView = activeViewRefs[i];
            if (activeView == null) { shown[i] = 0; return; }
            if ((diff & Solid) != 0 && activeView.col) activeView.col.enabled = (bits & Solid) != 0;
            if ((diff & Cast) != 0)
            {
                bool on = (bits & Cast) != 0 && activeView.shadowCaster;
                if (on != activeView.shadowsOn)
                {
                    shadowCount += on ? 1 : -1;
                    activeView.shadowsOn = on;
                    activeView.shadowCaster.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }
            }
            shown[i] = bits;
        }

        static bool Crosses(float near, float far, float radius)
            => near <= radius*radius && far >= radius*radius;

        void QueueChanges(Vec3 old)
        {
            const int size = Phase3PartGrid.GridSize;
            const float step = Phase3PartGrid.CellSize;
            float halfX = step * .5f + Mathf.Abs(streamFocus.x - old.x) * .5f;
            float halfZ = step * .5f + Mathf.Abs(streamFocus.z - old.z) * .5f;
            float x0 = (streamFocus.x + old.x) * .5f + WorldChunkGrid.WorldHalfSize - step * .5f;
            float z0 = (streamFocus.z + old.z) * .5f + WorldChunkGrid.WorldHalfSize - step * .5f;
            float maxRing = Mathf.Max(activeViewRadius, Mathf.Max(LeadRadius, castRadius));
            float maxRingSq = maxRing * maxRing;
            // Restrict the swept circles to their bounding cells, including exact edge contacts.
            int minX = Mathf.Max(0, Mathf.CeilToInt((x0 - halfX - maxRing) / step));
            int maxX = Mathf.Min(size - 1, Mathf.FloorToInt((x0 + halfX + maxRing) / step));
            int minZ = Mathf.Max(0, Mathf.CeilToInt((z0 - halfZ - maxRing) / step));
            int maxZ = Mathf.Min(size - 1, Mathf.FloorToInt((z0 + halfZ + maxRing) / step));
            for (int cz = minZ; cz <= maxZ; cz++)
            for (int cx = minX; cx <= maxX; cx++)
            {
                int first = grid.cellHead[cz * size + cx];
                if (first < 0) continue;
                float x = Mathf.Abs(cx * step - x0), z = Mathf.Abs(cz * step - z0);
                float nx = Mathf.Max(0, x - halfX), nz = Mathf.Max(0, z - halfZ);
                float near = nx * nx + nz * nz;
                if (near > maxRingSq) continue;
                float far = (x + halfX) * (x + halfX) + (z + halfZ) * (z + halfZ);
                if (!Crosses(near, far, activeViewRadius) &&
                    !Crosses(near, far, castRadius) &&
                    !Crosses(near, far, CollisionRadius) &&
                    !(checkAhead && near <= LeadRadius * LeadRadius && far >= CollisionRadius * CollisionRadius)) continue;
                for (int i = first; i >= 0; i = grid.partNext[i])
                {
                    byte target = Desired(i);
                    if (target == shown[i]) continue;
                    if ((target & Solid) != 0 && (shown[i] & Solid) == 0)
                    {
                        Vec3 a = state.parts[i].position;
                        float dx = a.x - streamFocus.x, dz = a.z - streamFocus.z;
                        if (dx * dx + dz * dz <= CollisionRadius * CollisionRadius) closeChanges.Add(i);
                        else nextChanges.Add(i);
                    }
                    else if ((target & Visible) != 0 && (shown[i] & Visible) == 0)
                    {
                        nextChanges.Add(i);
                    }
                    else farChanges.Add(i);
                }
            }
        }

        int SwitchCost(int index, int diff)
        {
            int castCost = 0;
            if ((diff & Cast) != 0)
                castCost = isTitanSlot[index] ? (casterStart[index + 1] - casterStart[index]) : 1;
            return ((diff & Visible) != 0 ? 1 : 0) + ((diff & Solid) != 0 ? 1 : 0) + castCost;
        }

        void UpdateChunks(Vec3 focus, bool immediate = false)
        {
            int frameBudget = driving >= 0 ? 220 : StreamBudget;
            if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; budgetLeft = frameBudget; }
            ulong changed = activeMask != WorldChunkGrid.AllChunksMask ? WorldChunkGrid.AllChunksMask : 0UL;
            if (changed != 0UL)
            {
                if (chunkRoots != null)
                {
                    for (int i = 0; i < WorldChunkGrid.TotalChunks && i < chunkRoots.Length; i++)
                        if (chunkRoots[i]) Active(chunkRoots[i].gameObject, true);
                }
                activeMask = WorldChunkGrid.AllChunksMask;
            }
            zone = WorldChunkGrid.GetZoneAt(focus);
            Vec3 old = streamFocus;
            streamFocus = focus;
            checkAhead = prefetch;
            prefetch = false;
            if (immediate || Mathf.Abs(old.x - focus.x) > 8f || Mathf.Abs(old.z - focus.z) > 8f)
            {
                closeChanges.Clear();
                nextChanges.Clear();
                farChanges.Clear();
                for (int i = 0; i < shown.Length; i++) SetPart(i, Desired(i));
                budgetLeft = frameBudget;
                return;
            }
            float vx = focus.x - old.x, vz = focus.z - old.z;
            // Predict 120 ms of travel, capped by the 4 m lead band. Even a boosted
            // skiff travels less than 1.25 m per frame at 60 Hz.
            float travel = Mathf.Sqrt(vx * vx + vz * vz);
            prefetch = travel > .001f;
            checkAhead |= prefetch;
            if (prefetch)
            {
                float lead = Mathf.Min((LeadRadius - CollisionRadius) / travel, .12f / Mathf.Max(.001f, Time.deltaTime));
                ahead = new Vec3(focus.x + vx * lead, focus.y, focus.z + vz * lead);
            }
            if (checkAhead || changed != 0UL || vx != 0f || vz != 0f) QueueChanges(old);
            while (budgetLeft > 0)
            {
                int i = closeChanges.Pop();
                if (i < 0) i = nextChanges.Pop();
                if (i < 0) i = farChanges.Pop();
                if (i < 0) break;
                byte target = Desired(i);
                int diff = target ^ shown[i];
                if (diff == 0) continue;
                int cost = SwitchCost(i, diff);
                if (cost > budgetLeft && budgetLeft < frameBudget)
                {
                    if ((target & Solid) != 0) closeChanges.Add(i);
                    else if ((target & Visible) != 0) nextChanges.Add(i);
                    else farChanges.Add(i);
                    break;
                }
                SetPart(i, target);
                budgetLeft -= cost;
            }
        }

        void BeginVictory()
        {
            paused = false;
            Active(pausePanel, false);
            victoryCutscenePlayed = true;
            ResetImpact();
            SawSound(false);
            ClearAllVfx();
            charge = 0;
            victoryFilm.Begin(toolViews[state.equippedToolIndex], cleared, clock.playSeconds);
        }

        void EndVictory()
        {
            victoryFilm.Stop();
            SetCursor(); // Also suppresses the skip/continue click until both triggers are up.
            if (!isActiveAndEnabled) return;
            if (Perks.pendingCount > 0) UpdateDraft();
            RefreshHUD();
        }

        void Update()
        {
            if (!ready) return;
            now = Time.unscaledTime;
            if (victoryFilm.Playing)
            {
                UpdateMusic(Time.unscaledDeltaTime);
                if (victoryFilm.Tick(Time.unscaledDeltaTime)) EndVictory();
                return;
            }
            MonitorFrames();
            TickHitStop();
            if (titleOpen)
            {
                UpdateMusic(Time.unscaledDeltaTime);
                TitleInput();
                return;
            }
            float dt = Mathf.Min(.1f,Time.deltaTime);
            if (Input.GetKeyDown(KeyCode.F5))
            {
                if (readOnly) Banner("只读试玩 · 不会覆盖损坏的存档");
                else manual = true;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (shop) shop = false;
                else if (!draft) paused = !paused;
                SetCursor();
            }
            else if (Input.GetKeyDown(KeyCode.F) && !paused && !draft)
            {
                if (shop || (AtHub && driving < 0))
                {
                    shop = !shop;
                    if (shop) RefreshShop();
                    SetCursor();
                }
                else Banner("请步行到回收站信标 8 米内");
            }
            else if (shop || draft || paused) MenuInput();
            else if (dt > 0) Simulate(dt);

            UpdateMusic(Time.unscaledDeltaTime);
            if (titleOpen || victoryFilm.Playing) return;
            TickTrauma(Time.unscaledDeltaTime);
            if (!shop && !draft && !paused) TickFeedback(Time.unscaledDeltaTime);
            RefreshHUD();
        }

        void Simulate(float dt)
        {
            elapsed += dt;
            clock.playSeconds += Time.unscaledDeltaTime;
            recalled = false;
            if (suppressFire && !Input.GetMouseButton(0) && !Input.GetMouseButton(1)) suppressFire = false;
            if ((clock.sprint > 0 && clock.sprint <= dt) || (clock.relay > 0 && clock.relay <= dt)) Changed();
            clock.primary = Mathf.Max(0,clock.primary-dt);
            skiffPulseCd = Mathf.Max(0f, skiffPulseCd - dt);
            clock.sprint = Mathf.Max(0,clock.sprint-dt);
            clock.relay = Mathf.Max(0,clock.relay-dt);
            for (int i = 0; i < 8; i++)
            {
                if (clock.secondary[i] <= 0) continue;
                clock.secondary[i] = Mathf.Max(0,clock.secondary[i]-dt);
                if (clock.secondary[i] == 0) Changed();
            }
            if (driving < 0) Walk(); else Drive(dt);
            UpdateChunks(state.playerPos);
            Aim();
            if (driving < 0 && Input.GetKeyDown(KeyCode.V)) Scan();
            if (driving < 0 && Input.GetKeyDown(KeyCode.G)) Deploy();
            if (driving < 0 && Input.GetKeyDown(KeyCode.Q)) { clock.gadget = (clock.gadget+1)%4; Changed(); }
            TickTools(dt);
            TickStatus(dt);
            TickFallingParts(dt);
            TickHitJiggles(dt);
            long beforeDelivery = Money.wallet;
            TickDrones(dt);
            CollectAndSell();
            // Drones and the player can settle together. Only actual proceeds get a dollar sign.
            long paid = Money.wallet - beforeDelivery;
            if (paid > 0) FloatText(new Vector2(-796,-392),"+$" + paid.ToString("N0"),Gold);
            Perks.EvaluateMilestones(Money.soldRawCount > 0, (float)cleared/state.parts.Count);
            // Finish the damage/delivery batch before capturing the camera and run totals.
            // A milestone on this same frame stays queued until the film releases input.
            bool finale = state.titan.coreDestroyed && !victoryCutscenePlayed;
            if (!finale) UpdateDraft();
            SyncViews();
            TickEffects(dt);
            if (finale) BeginVictory();
        }

        // Ground queries deliberately ignore loose scrap, player, parts and vehicle roofs.
        int PartIndex(Transform t)
        {
            while (t)
            {
                if (hitIndex.TryGetValue(t,out int index)) return index;
                t = t.parent;
            }
            return -1;
        }
        bool Ground(Vector3 point, float up, float down, out Vector3 ground)
        {
            int count = Physics.RaycastNonAlloc(point+Vector3.up*up,Vector3.down,surfaceHits,up+down,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            ground = point;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = surfaceHits[i];
                if (h.normal.y < .7f || h.distance >= best) continue;
                Transform t = h.collider.transform;
                if (t.IsChildOf(player.transform) || PartIndex(t) >= 0 ||
                    t.IsChildOf(vehicleTransforms[0]) || t.IsChildOf(vehicleTransforms[1]) || t.IsChildOf(vehicleTransforms[2])) continue;
                best = h.distance;
                ground = h.point + Vector3.up*.045f;
            }
            return best < float.PositiveInfinity;
        }
        bool SafeFoot(Vector3 candidate,out Vector3 destination)
        {
            if (!Ground(candidate,1.1f,3.5f,out destination) || !Inside(V(destination))) return false;
            int n = Physics.OverlapCapsuleNonAlloc(destination+Vector3.up*.42f,destination+Vector3.up*1.53f,
                .32f,overlaps,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!overlaps[i].transform.IsChildOf(player.transform)) return false;
            return n < overlaps.Length;
        }
        void Walk()
        {
            player.Walk(Perks.MoveSpeedMultiplier * (clock.sprint > 0 ? 1.1f : 1));
            if (!Inside(V(player.Position))) { player.Place(spawn,0); Banner("已返回回收站安全点"); }
            Vec3 pos = V(player.Position);
            float dx = pos.x-state.playerPos.x, dz = pos.z-state.playerPos.z;
            float stride = Mathf.Min(Mathf.Sqrt(dx*dx+dz*dz),.75f);
            stepPhase = Mathf.Repeat(stepPhase+stride*1.95f,Mathf.PI*2);
            gait = Mathf.MoveTowards(gait,Mathf.Clamp01(stride/Mathf.Max(.001f,Time.deltaTime*5)),Time.deltaTime*6);
            MarkMovement(pos,0);
            state.playerPos = pos;
            nearest = -1;
            float best = 5.2f*5.2f;
            for (int i = 0; i < 3; i++)
            {
                var car = state.vehicles[i];
                float sq = Vec3.SqrDistance(car.position,pos);
                if (car.owned && sq < best) { nearest = i; best = sq; }
            }
            int slot = state.equippedToolIndex;
            float scroll = Input.mouseScrollDelta.y;
            if (scroll != 0) slot = (slot + (scroll > 0 ? 1 : -1) + Money.highestToolLevel) % Money.highestToolLevel;
            for (int i = 0; i < 8; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1+i))
                {
                    if (i < Money.highestToolLevel) slot = i;
                    else Banner("该工具尚未解锁");
                }
            if (slot != state.equippedToolIndex) { Equip(slot); Changed(); }
            if (nearest < 0 || !Input.GetKeyDown(KeyCode.E)) return;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) { LoadBed(nearest); return; }
            driving = nearest;
            speed = look = pitch = charge = vehPitch = vehRoll = hover = 0;
            ClearAllVfx();
            player.Board(vehicleTransforms[driving]);
            head.localPosition = mounts[driving];
            state.playerPos = Ride.position;
            Active(toolViews[slot],false);
            suppressFire = true;
            Changed();
        }

        void LoadBed(int i)
        {
            var car = state.vehicles[i];
            if (!car.owned) return;
            int moved = BatchTransferService.TryTransfer(Money.bag,car.cargo,ref state.nextBatchId);
            if (moved > 0) { Changed(); Sound(sfxPickupPip); Banner("已装车  +" + moved + " 件"); }
            else Banner("背包空或车斗剩余空间不足");
        }
        bool FindExit(int index,out Vector3 destination)
        {
            var root = vehicleTransforms[index];
            for (int i = 0; i < 8; i++)
            {
                Vector3 direction = Quaternion.Euler(0,(i/2)*45f,0)*root.right;
                Vector3 trial = root.position + direction * ((i%2 == 0 ? 1 : -1) *
                    (index == 0 ? 2.2f : (i < 2 ? 2.95f : 4.35f)));
                if (SafeFoot(trial,out destination)) return true;
            }
            destination = default;
            return false;
        }
        void ExitVehicle()
        {
            if (FindExit(driving,out Vector3 destination))
            {
                player.Place(destination,Ride.yawDegrees);
                vehicleTransforms[driving].SetPositionAndRotation(U(Ride.position), Quaternion.Euler(0f, Ride.yawDegrees, 0f));
                ClearAllVfx();
                state.playerPos = V(destination);
                speed = vehPitch = vehRoll = hover = 0;
                driving = -1;
                Equip(state.equippedToolIndex);
                suppressFire = true;
                Changed();
                return;
            }
            Banner("两侧净空不足 · 移动车辆或按 R 召回");
        }

        static readonly Vector3[] Hull = { new Vector3(.78f,.62f,1.28f),
            new Vector3(1.45f,.96f,2.15f),new Vector3(1.54f,.48f,2.45f) };
        bool Obstructed(int index, Vector3 pos, Quaternion rotation)
        {
            var box = Hull[index];
            int n = Physics.OverlapBoxNonAlloc(pos+Vector3.up*(box.y+.56f),box,overlaps,rotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (c.transform.IsChildOf(vehicleTransforms[index])) continue;
                if (c.bounds.max.y < pos.y+.55f || (c.gameObject.layer == 9 && c.bounds.max.y < pos.y+1f)) continue;
                // A walkable incline can meet the forward edge of the hull.
                if (c is BoxCollider && c.transform.up.y > .7f && c.transform.up.y < .99999f &&
                    c.ClosestPoint(pos+Vector3.up*.15f).y <= pos.y+.2f) continue;
                return true;
            }
            return n == overlaps.Length;
        }

        void Recall(int index)
        {
            var car = state.vehicles[index];
            if (!car.owned) return;
            if (Obstructed(index,U(garages[index]),Quaternion.identity)) { Banner("泊位被占用 · 请先清空车位"); return; }
            car.RecallToGarage();
            vehicleTransforms[index].SetPositionAndRotation(U(car.position),Quaternion.identity);
            if (index == driving)
            {
                state.playerPos = car.position;
                speed = look = pitch = vehPitch = vehRoll = hover = 0;
                head.localRotation = Quaternion.identity;
                ClearAllVfx();
            }
            UpdateChunks(state.playerPos,true);
            recalled = true;
            Changed(true);
            Banner("车辆已归位 · 原货保留");
        }

        void Drive(float dt)
        {
            var car = Ride;
            var root = vehicleTransforms[driving];
            var spec = car.Spec;
            if (Input.GetKeyDown(KeyCode.R) || !Inside(car.position)) { speed = 0; Recall(driving); return; }
            if (Input.GetKeyDown(KeyCode.E)) { ExitVehicle(); return; }
            if (spec.supportsCompression && Input.GetKeyDown(KeyCode.C))
            {
                int n = car.CompressCargo(ref state.nextBatchId);
                Banner(n > 0 ? "完成压缩  ×" + n : "车斗中没有松散零件");
                if (n > 0) { Changed(); Sound(sfxBlackHoleCollapse); }
            }
            float previousSpeed = speed;
            float accel = Input.GetAxisRaw("Vertical");
            float turnInput = Input.GetAxisRaw("Horizontal");
            float limit = spec.moveSpeed * (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? spec.boostMultiplier : 1f);
            speed = Mathf.MoveTowards(speed, Input.GetKey(KeyCode.Space) ? 0f : accel * limit,
                dt * (Input.GetKey(KeyCode.Space) ? 55f : 26f));
            float yaw = Mathf.Repeat(car.yawDegrees + turnInput * spec.turnSpeed * dt, 360f);
            look = Mathf.Clamp(look + Input.GetAxisRaw("Mouse X") * 2f, -100f, 100f);
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -65f, 78f);
            head.localRotation = Quaternion.Euler(pitch, look, 0f);
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 pos = U(car.position);
            const float driveWallLimit = WorldChunkGrid.WorldHalfSize - 3f; // 192f
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(speed) * dt / .45f));
            for (int k = 0; k < steps; k++)
            {
                Vector3 next = pos + rotation * Vector3.forward * (speed * dt / steps);
                if (Mathf.Abs(next.x) > driveWallLimit || Mathf.Abs(next.z) > driveWallLimit ||
                    !Ground(next, 1.05f, 2.5f, out Vector3 floor)) { speed = 0f; break; }
                next.y = floor.y + (spec.isHover ? .65f : 0f);
                if (Obstructed(driving, next, rotation)) { speed = 0f; break; }
                pos = next;
                car.yawDegrees = yaw;
            }
            MarkMovement(V(pos), car.yawDegrees);
            hover = spec.isHover ? .08f * Mathf.Sin(elapsed * 2.9f) : 0f;
            float speedRatio = Mathf.Clamp01(Mathf.Abs(speed) / Mathf.Max(1f, spec.moveSpeed));
            // Lean into a change of speed, then settle at cruise and when pushing against a wall.
            float acceleration = Mathf.Clamp((speed - previousSpeed) / Mathf.Max(.001f, dt * 26f), -1f, 1f);
            float pitchTarget = impactEnabled ? -acceleration * (spec.isHover ? 3.4f : 2.1f) : 0f;
            float rollTarget = impactEnabled ? -turnInput * speedRatio * (spec.isHover ? 6f : 3f) : 0f;
            float suspension = 1f - Mathf.Exp(-7f * dt);
            vehPitch = Mathf.Lerp(vehPitch, pitchTarget, suspension);
            vehRoll = Mathf.Lerp(vehRoll, rollTarget, suspension);
            root.SetPositionAndRotation(pos + Vector3.up * hover, Quaternion.Euler(vehPitch, car.yawDegrees, vehRoll));
            state.playerPos = car.position = V(pos);

            if (accel > 0f && !Input.GetKey(KeyCode.Space) && speed >= 0f && spec.ramHardnessLevel > 0 && elapsed >= nextRam)
            {
                float baseRam = driving == 0 ? 140f : driving == 1 ? 650f : 480f;
                float ramDmg = baseRam * (Perks.picked[3] ? 2f : 1f);
                hits.Clear();
                Vector3 nose = pos + Quaternion.Euler(0, car.yawDegrees, 0) * Vector3.forward * (Hull[driving].z + .45f);
                Area(nose, Hull[driving].x + 1.25f, ramDmg);
                // An empty road must not spend the cooldown immediately before impact.
                if (hits.Count > 0 && Resolve(spec.ramHardnessLevel, DamageType.Blunt, DamageSourceKind.VehicleAttachment, ramDmg * 2.5f))
                {
                    nextRam = elapsed + (driving == 1 ? .25f : .28f);
                    EmitSparksEx(nose + Vector3.up * .55f, energy[2], 8, Vector3.up, 2f, 6f, .045f, .095f, .11f, .25f);
                    AddTrauma(.09f + speedRatio * .08f);
                    if (now >= nextRamSound && now >= nextDrillSound)
                    {
                        nextRamSound = now + .12f;
                        Sound(sfxBreakerHit, .46f);
                    }
                }
                else if (hits.Count > 0) nextRam = elapsed + .08f;
            }

            // HoverSkiff Right-Click: 12m Magnetic Pulse Shockwave (2.5s CD, 520 Lv.4 blunt dmg + pulls loose drops)
            if (driving == 2 && Input.GetMouseButtonDown(1) && !suppressFire && skiffPulseCd <= 0f)
            {
                skiffPulseCd = 2.5f * Perks.CooldownMultiplier;
                float pulseDmg = 520f * Perks.DamageMultiplier;
                hits.Clear();
                Area(pos, 12f, pulseDmg);
                Resolve(spec.ramHardnessLevel, DamageType.Blunt, DamageSourceKind.VehicleAttachment, pulseDmg * 2f);
                float pullR = spec.vacuumRadius;
                float pullRSqr = pullR * pullR;
                for (int i = 0; i < state.groundPiles.Count; i++)
                {
                    var pile = state.groundPiles[i];
                    if (Vec3.SqrDistance(pile.position, state.playerPos) <= pullRSqr)
                    {
                        pile.position = V(Vector3.MoveTowards(U(pile.position), pos + Vector3.up * .35f, 10f));
                        Changed();
                    }
                }
                StartRing(0, pos, new Color(0.22f, 2.8f, 4.2f, 1f), 0.6f, 12f, 0.28f, 0.48f, 0.35f);
                StartRing(1, pos, new Color(1.8f, 3.6f, 4.4f, 1f), 0.3f, 8.5f, 0.16f, 0.36f, 0.65f);
                EmitBurstOrbs(pos + Vector3.up * 0.4f, new Color(0.35f, 2.6f, 4.2f, 1f), 18, 3.0f, 8.5f, .18f, .44f, .22f, .48f, 1.4f);
                FlashImpact(pos + Vector3.up * 0.8f, new Color(0.2f, 0.85f, 1f), 12f, 20f, 0.32f);
                Sound(sfxBreakerSlam, .72f);
                AddTrauma(.35f);
            }
        }

        readonly bool[] droneAssistActive = new bool[Phase3Catalog.MaxDrones];
        readonly float[] droneYaw = new float[Phase3Catalog.MaxDrones];
        readonly float[] droneLift = new float[Phase3Catalog.MaxDrones];
        readonly float[] droneSpacing = new float[Phase3Catalog.MaxDrones];
        readonly Vec3[] escortTargets = new Vec3[Phase3Catalog.MaxDrones];
        readonly Vector3[] dronePrevious = new Vector3[Phase3Catalog.MaxDrones];
        readonly Transform[] thrusters = new Transform[Phase3Catalog.MaxDrones];
        readonly int[] tetherIds = new int[Phase3Catalog.MaxDrones];
        readonly Vector3[] tetherEnds = new Vector3[Phase3Catalog.MaxDrones];
        Vector3 assistEnd;

        // Phase3DroneService sorts the fleet to arbitrate pickups. Its idle branch
        // simply snaps to these escort anchors when they are within one cruise step.
        // Recheck every drone before moving any: a just-collected last pile can
        // leave an empty field and a loaded drone waiting for its return timer.
        bool TryFollowEmptyEscort(float dt)
        {
            if (state.groundPiles.Count != 0) return false;
            float step = Phase3DroneService.GetCruiseSpeed(state.drones.Count, Perks.picked[6]) * .7f * dt;
            Vec3 origin = state.playerPos;
            for (int i = 0; i < state.drones.Count; i++)
            {
                var d = state.drones[i];
                if (d.phase != DronePhase.Idle || d.targetPileId != 0 || d.sweepWaitSeconds != 0f ||
                    d.cargo.TotalRawCount != 0) return false;
                var target = new Vec3(origin.x + (d.droneId % 2 == 0 ? 1.8f : -1.8f), origin.y + 2.2f, origin.z - 1.2f);
                if (Vec3.Distance(d.position, target) > step) return false;
                escortTargets[i] = target;
            }
            for (int i = 0; i < state.drones.Count; i++) state.drones[i].position = escortTargets[i];
            return true;
        }

        void TickDrones(float dt)
        {
            int count = state.drones.Count;
            if (count == 0) return;
            Array.Clear(droneAssistActive, 0, count);

            for (int i = 0; i < count; i++) dronePrevious[i] = U(state.drones[i].position);
            int delivered = TryFollowEmptyEscort(dt) ? 0 : Phase3DroneService.TickDrones(
                state.drones, dt, state.playerPos, Hub, state.groundPiles, Money, 0, Perks.picked[6]);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                var d = state.drones[i];
                Vector3 move = U(d.position) - dronePrevious[i];
                if (move.sqrMagnitude > 0 || d.phase != DronePhase.Idle) changed = true;
                if (move.x * move.x + move.z * move.z > .000001f)
                    droneYaw[i] = Mathf.MoveTowardsAngle(droneYaw[i], Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg, dt * 420f);
            }
            if (delivered > 0)
            {
                if (Perks.picked[2]) clock.relay = 10f;
                if (now >= nextDroneSound)
                {
                    nextDroneSound = now + .18f;
                    Sound(sfxDroneDeliver, .68f);
                }
                Changed(true);
            }
            else if (changed) Changed();

            if (elapsed >= nextHum)
            {
                Sound(sfxDroneHum, .10f);
                nextHum = elapsed + 10f;
            }
            // Autonomous assist keeps its own tool level and DPS. Only the beam
            // presentation is hidden in the cab, independently of vehicle damage.
            if (recalled) return;
            int assisting = 0;
            const float range = Phase3DroneService.AssistRangeToPlayer;
            for (int i = 0; i < count; i++)
            {
                var d = state.drones[i];
                if (d.phase != DronePhase.Returning && Vec3.SqrDistance(d.position, state.playerPos) <= range * range)
                {
                    droneAssistActive[i] = true;
                    assisting++;
                }
            }
            if (assisting == 0) return;
            int index = Phase3DroneService.FindAssistTargetIndex(state.playerPos, aim, Money.highestToolLevel, state.parts, grid);
            if (index >= 0)
            {
                var part = state.parts[index];
                float damage = Phase3DroneService.ComputeAssistDps(assisting, Money.highestToolLevel, Perks.picked[6]) * dt;
                hits.Clear();
                Add(part, damage, true);
                if (Resolve(Money.highestToolLevel, DamageType.Cut, DamageSourceKind.ToolNormal, damage * 2f,
                    fromDrone: true) && part.hp > 0)
                {
                    // The root is the bottom pivot. Transform the baked center even when its
                    // collider is temporarily disabled at the edge of the collision ring.
                    var box = partCollider[index] as BoxCollider;
                    assistEnd = box ? box.transform.TransformPoint(box.center) : U(part.position) + Vector3.up * .65f;
                    return;
                }
            }
            Array.Clear(droneAssistActive, 0, count);
        }

        void CollectAndSell()
        {
            var car = Ride;
            if (state.groundPiles.Count > 0)
            {
                float radius = Money.MagnetRadius * Perks.PickupRadiusMultiplier;
                bool suction = !recalled && car != null && !car.recallLocked;
                bool boostPull = suction && (car.Spec.isHover || (Input.GetMouseButton(1) && !suppressFire));
                // Soft outer magnetic pull halo: draws nearby collectible nuggets visibly into the bag/vehicle before snapping in!
                var targetInv = car == null ? Money.bag : (suction ? car.cargo : null);
                if (targetInv != null && targetInv.FreeSlots > 0)
                {
                    float pullOuter = Mathf.Max(4.8f, (car == null ? radius : car.Spec.vacuumRadius) * (boostPull ? 1.75f : 1.45f));
                    float pullSqr = pullOuter * pullOuter;
                    float pullStep = Mathf.Min(1f, Time.deltaTime) * (boostPull ? 18f : 14f);
                    Vector3 pullGoal = U(state.playerPos) + Vector3.up * .35f;
                    for (int i = 0; i < state.groundPiles.Count; i++)
                    {
                        var pile = state.groundPiles[i];
                        if (Vec3.SqrDistance(pile.position, state.playerPos) > pullSqr) continue;
                        pile.position = V(Vector3.MoveTowards(U(pile.position), pullGoal, pullStep));
                    }
                }
                int picked = Phase3DroneService.RunSameFrameCollection(
                    state.playerPos, radius, car == null ? Money.bag : null,
                    suction, state.playerPos, car != null ? car.Spec.vacuumRadius : 0f, car?.cargo,
                    state.drones, state.groundPiles, Hub, Perks.picked[6],
                    ref state.nextBatchId, out int walked, out int driven, out _);
                if (picked > 0) Changed();
                if (walked + driven > 0) pendingPickup += walked + driven;
                if (walked + driven > 0 && elapsed > nextPip)
                {
                    nextPip = elapsed + .075f;
                    if ((car?.cargo ?? Money.bag).FreeSlots == 0) Sound(sfxBagFull);
                    else PlayPickupPip();
                }
            }
            else
                for (int i = 0; i < state.drones.Count; i++)
                {
                    var d = state.drones[i];
                    if (d.phase == DronePhase.Seeking && d.cargo.TotalRawCount == 0) { d.phase = DronePhase.Idle; d.targetPileId = 0; }
                }
            if (recalled) return;
            int sold = 0;
            if (car != null)
            {
                bool locked = car.unloadLock;
                sold = car.TryHubAutoUnload(ClosestDockPoint(car.position), .02f, 1, Mathf.Abs(speed) <= 2,
                    Mathf.Abs(speed), Money, Perks.oneShotSaleBonusPct);
                if (locked != car.unloadLock) Changed();
            }
            else if (!AtHub) allowHubSale = true;
            else if ((allowHubSale || Input.GetKeyDown(KeyCode.E)) && Money.bag.TotalRawCount > 0)
                sold = Money.SellInventory(Money.bag, Perks.oneShotSaleBonusPct);
            if (sold <= 0) return;
            Perks.oneShotSaleBonusPct = 0;
            if (Perks.picked[2]) clock.relay = 10;
            if (elapsed >= nextSellSound)
            {
                nextSellSound = elapsed + 0.08f;
                Sound(car != null ? sfxTrikeDump : sfxSellTick);
                Sound(sfxSellComplete, .65f);
            }
            Changed(true);
            Banner("交付完成   " + sold + " 件");
        }

        void Equip(int slot)
        {
            Active(toolViews[state.equippedToolIndex],false);
            state.equippedToolIndex = slot;
            Active(toolViews[slot],true);
            charge = recoil = 0;
            Pose();
        }
        float stepPhase, gait, sawBuzz;
        int swingSide = 1;
        void Pose()
        {
            int t = state.equippedToolIndex;
            Transform model = toolViews[t].transform;
            float kick = t == 0 ? 64f : t == 1 ? 8f : t == 2 ? 19f : t == 6 ? 14f : 6f;
            var offset = t == 0 ? new Vector3(.31f,-.31f,.58f) : new Vector3(.32f,-.30f,.46f);
            float sway = gait*Mathf.Sin(stepPhase);
            float lift = .004f*Mathf.Sin(elapsed*1.95f) + .007f*gait*Mathf.Sin(stepPhase*2);
            float buzzX = 0f, buzzY = 0f, kickZ = -recoil*.09f - charge*.045f, kickX = 0f, rollExtra = 0f;
            if (t == 0)
            {
                kickX = -recoil * .06f * swingSide;
                rollExtra = recoil * 22f * swingSide - charge * 18f;
            }
            else if (t == 1 && sawBuzz > 0f)
            {
                buzzX = Mathf.Sin(elapsed * 92f) * .007f * sawBuzz;
                buzzY = Mathf.Cos(elapsed * 108f) * .006f * sawBuzz;
                kickZ += .035f * sawBuzz;
            }
            else if (t == 2)
            {
                kickZ = -recoil * .14f;
            }
            else if (t == 3 || t == 5 || t == 7)
            {
                float hum = recoil * .005f;
                buzzX = Mathf.Sin(elapsed * 78f) * hum;
                buzzY = Mathf.Cos(elapsed * 86f) * hum;
            }
            else if (t == 6)
            {
                kickZ = -recoil * .12f;
            }
            model.localPosition = offset + new Vector3(.011f*sway + kickX + buzzX, lift + buzzY, kickZ);
            model.localRotation = Quaternion.Euler(
                (t == 0 ? 14f : -6f) + recoil*kick - charge*24f,
                -17f + (t == 0 ? -recoil*18f*swingSide : 0f),
                (t == 0 ? 16f : 0f) + sway*.8f + rollExtra);
        }

        void Aim()
        {
            aim = -1;
            weak = false;
            aimRange = 45;
            contact = head.position + head.forward*45;
            int count = Physics.RaycastNonAlloc(head.position,head.forward,surfaceHits,45,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = surfaceHits[i];
                if (h.distance >= aimRange) continue;
                Transform t = h.collider.transform;
                if (t.IsChildOf(player.transform) || (driving >= 0 && t.IsChildOf(vehicleTransforms[driving]))) continue;
                aimRange = h.distance;
                contact = h.point;
                aim = PartIndex(t);
                var box = h.collider.bounds;
                weak = aim >= 0 && h.point.y > box.center.y + .43f*box.extents.y;
            }
        }
        Phase3PartState Target(float range) => aim >= 0 && aimRange <= range ? state.parts[aim] : null;
        Vector3 End(float range) => aimRange <= range ? contact : head.position + head.forward*range;
        void Add(Phase3PartState p, float amount, bool primary = false, bool precision = false, int level = 0, bool pierce = false)
        {
            if (p == null || p.hp <= 0 || p.isLocked) return;
            hits.Add(new Phase3DamageCandidate {part=p,rawDamage=amount,isPrimary=primary,hitWeakpoint=precision,
                toolLevelOverride=level,piercingBonus=pierce});
        }
        void Area(Vector3 center,float radius,float damage,Phase3PartState ignore = null)
        {
            Vec3 origin = V(center);
            int count = grid.Query(origin,radius);
            for (int k = 0; k < count; k++)
            {
                var p = state.parts[grid.matches[k]];
                if (p != ignore && Vec3.SqrDistance(p.position,origin) <= radius*radius) Add(p,damage);
            }
        }
        void Cone(float range, float cosine, float damage, bool marksOnly)
        {
            Vector3 origin = head.position, forward = head.forward;
            int count = grid.Query(V(origin),range,true);
            for (int k = 0; k < count; k++)
            {
                int i = grid.matches[k];
                var p = state.parts[i];
                Vector3 to = U(p.position)+Vector3.up-origin;
                if (to.sqrMagnitude > range*range || (marksOnly && !p.resonantMarked)) continue;
                if (!marksOnly && Vector3.Dot(forward,to.normalized) < cosine) continue;
                Add(p,damage,i == aim);
            }
        }

        void TickTools(float dt)
        {
            recoil = Mathf.MoveTowards(recoil,0,dt*4.5f);
            bool left = Input.GetMouseButton(0) && !suppressFire;
            bool right = Input.GetMouseButton(1) && !suppressFire;
            bool pressed = Input.GetMouseButtonDown(1) && !suppressFire;
            int t = state.equippedToolIndex;
            var spec = Tool;
            bool saw = driving < 0 && t == 1;
            bool secondary = pressed && clock.secondary[t] <= 0 && (spec.continuous || clock.primary <= 0);
            var target = Target(spec.range);
            bool valid = target != null && !target.isLocked && target.EffectiveHardness <= spec.level;
            bool wasHot = clock.hot;
            bool cutting = SawHeat.Tick(ref clock.heat,ref clock.hot,dt,0,saw && left,saw && secondary,saw && valid);
            if (clock.hot && !wasHot) Sound(sfxSawOverheat);
            SawSound(cutting && left);
            sawBuzz = Mathf.MoveTowards(sawBuzz, (saw && cutting && left) ? 1f : 0f, dt * 10f);
            if (driving >= 0)
            {
                if (recalled) return;
                if (right && driving != 2 && (driving == 0 || !left) && Ride.cargo.FreeSlots > 0)
                    PlayMagnetVortex(End(Ride.Spec.vacuumRadius), Ride.Spec.vacuumRadius);
                if (driving != 1 || !left || clock.primary > 0) return;
                clock.primary = .14f;
                int level = Ride.GetMountedDrillLevel(Money.highestToolLevel);
                hits.Clear();
                Add(Target(8.5f),Phase3Catalog.Tools[level-1].baseDps*.14f,true);
                Vector3 drillEnd = End(8.5f);
                if (Resolve(level,DamageType.Blunt,DamageSourceKind.VehicleAttachment,2000))
                {
                    PlayVehicleDrillVfx(drillEnd);
                    AddTrauma(.085f);
                    if (now >= nextDrillSound && now >= nextRamSound)
                    {
                        nextDrillSound = now + .18f;
                        Sound(sfxBreakerHit, .39f);
                    }
                }
                else if (Target(8.5f) != null && now >= nextDrillSound)
                {
                    nextDrillSound = now + .35f;
                    Sound(sfxHitBlocked, .42f);
                }
                return;
            }
            if (t == 0 && right && clock.secondary[t] <= 0)
            {
                charge = Mathf.Min(1,charge+dt*1.5f);
                FlashMuzzle(lightColors[0], .6f + charge * 1.6f, 5f, .08f);
            }
            if (t == 0) secondary = !suppressFire && Input.GetMouseButtonUp(1) && charge > 0 && clock.primary <= 0;
            Pose();

            if (t == 6 && right)
            {
                float pullRange = 22f * Perks.SingularityRadiusMultiplier;
                PlayMagnetVortex(End(pullRange), pullRange);
                for (int i = 0; i < state.groundPiles.Count; i++)
                {
                    var pile = state.groundPiles[i];
                    if (Vec3.SqrDistance(pile.position,state.playerPos) > pullRange*pullRange) continue;
                    pile.position = V(Vector3.MoveTowards(U(pile.position),U(state.playerPos)+Vector3.up*.25f,dt*24));
                    Changed();
                }
                return;
            }
            if ((!left && !secondary) || (!secondary && clock.primary > 0) || (t == 0 && right)) return;
            if (saw && !cutting)
            {
                if (target != null && !valid && elapsed >= nextSound) { Sound(sfxHitBlocked); nextSound = elapsed+.35f; }
                return;
            }
            float reach = secondary && t == 3 ? 18f : spec.range;
            target = Target(reach);
            Vector3 point = End(reach);
            bool continuous = spec.continuous && !secondary;
            float amount = secondary ? spec.secondaryDamage : continuous ? spec.baseDps * spec.primaryInterval : spec.primaryDamage;
            float hammerCharge = charge;
            if (t == 0 && secondary) amount = Mathf.Lerp(spec.primaryDamage,spec.secondaryDamage,charge);
            if (t == 1 && target != null && (target.isWood || target.requiredToolLevel <= 2)) amount *= 1.3f;
            amount *= Perks.DamageMultiplier * (clock.relay > 0 ? 1.15f : 1) * (Perks.oneShotNextHitBonus ? 1.1f : 1);
            float directAmount = weak ? amount * Perks.WeakpointDamageMultiplier : amount;
            float radius = spec.aoeRadius;
            var source = DamageSourceKind.ToolNormal;
            bool thermalMeltdown = false;
            hits.Clear();
            switch (t)
            {
                case 2:
                    if (secondary) Area(player.Position,6.5f,amount);
                    else if (target != null)
                    {
                        Add(target,directAmount,true,weak);
                        Area(point,radius,amount*.45f,target);
                    }
                    break;
                case 3:
                    thermalMeltdown = !secondary && target != null && target.meltStacks >= 4;
                    Add(target,thermalMeltdown ? directAmount*2 : directAmount,true,weak);
                    if (secondary || thermalMeltdown) Area(point,radius,amount*.7f,target);
                    break;
                case 4:
                    if (!secondary || (target != null && target.resonantMarked)) Add(target,directAmount,true,weak);
                    Cone(reach,.78f,amount,secondary);
                    break;
                case 5:
                    Add(target,directAmount,true,weak);
                    if (secondary) Cone(reach,.64f,amount,false);
                    break;
                case 6:
                    Add(target,directAmount,true,weak);
                    Area(point,radius,amount*.75f,target);
                    break;
                case 7:
                    if (secondary)
                    {
                        source = DamageSourceKind.OrbitalStrike;
                        Add(target,amount,true);
                        Area(point,radius,amount*.75f,target);
                    }
                    else
                    {
                        // Only one line-of-sight target is ever submitted with this source.
                        source = DamageSourceKind.QuantumHandheld;
                        Add(target,directAmount,true,weak);
                    }
                    break;
                default: Add(target,directAmount,true,weak); break;
            }
            if (t == 0) swingSide = -swingSide;
            recoil = continuous ? .16f : 1;
            charge = 0;
            clock.primary = spec.primaryInterval;
            if (secondary) { clock.secondary[t] = spec.secondaryCooldown * Perks.CooldownMultiplier; Changed(); }
            bool success = Resolve(spec.level,spec.damageType,source,directAmount*2,spec.producesCompressed);
            PlayWeaponAttackVfx(t, secondary, point, reach, radius, success, thermalMeltdown, hammerCharge);
            if (success)
            {
                Perks.oneShotNextHitBonus = false;
                if (t == 3 && !secondary && target != null && target.hp > 0 && valid)
                    target.meltStacks = (target.meltStacks+1)%5;
                if (t == 4)
                    for (int i = 0; i < results.Count; i++)
                        results[i].part.resonantMarked = !secondary && !results[i].broke;
                if (elapsed >= nextSound && !saw)
                {
                    Sound(t == 2 ? (secondary ? sfxBreakerSlam : sfxBreakerHit) :
                        target != null && target.isWood ? sfxHitWood : sfxHitMetal,continuous ? .33f : .8f);
                    nextSound = elapsed+.17f;
                }
            }
            else if (target != null && elapsed >= nextSound)
            {
                EmitSparksEx(point, new Color(0.65f, 0.85f, 1.0f, 1f), 5, (head.position - point).normalized, 3.2f, 6.2f, .04f, .075f, .14f, .28f, .10f);
                Sound(sfxHitBlocked);
                nextSound = elapsed+.35f;
            }
        }

        bool Resolve(int level,DamageType type,DamageSourceKind source,float budget,bool compressed = false,bool deferTitanRefresh = false,bool fromDrone = false)
        {
            if (hits.Count == 0) return false;
            bool frozen = false, refine = false;
            Phase3PartState precisionTarget = null;
            for (int i = 0; i < hits.Count; i++)
            {
                var h = hits[i];
                frozen |= h.part.status.HasCryo;
                if (h.isPrimary && h.hitWeakpoint) precisionTarget = h.part;
                refine |= Perks.picked[5] && h.hitWeakpoint && (h.part.status.HasCryo || h.part.status.HasAcid);
            }
            Phase3DamageResolver.ResolveBatchInto(hits,level,type,source,budget,compressed,state.titan,results,
                out bool advanced,out bool unlocked,deferTitanRefresh);
            if (results.Count == 0) return false;
            int broken = 0;
            int jiggledThisBatch = 0;
            solverOrigins.Clear();
            Vector3 jiggleDir = head ? head.forward : Vector3.forward;
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                var p = r.part;
                // Only a resolved weak hit counts. Blocked rays, splash and acid ticks cannot fake it.
                if (p == precisionTarget && elapsed >= nextWeakText)
                {
                    FloatAt(contact,"弱点!",Gold,-1);
                    nextWeakText = elapsed+.23f;
                }
                if (r.droppedPieces > 0) Drop(r,refine && aim >= 0 && p == state.parts[aim]);
                int index = byId[p.id];
                if (!r.broke)
                {
                    if (!fromDrone && jiggledThisBatch < 4 && type != DamageType.AcidTick)
                    {
                        TriggerHitJiggle(index, jiggleDir);
                        jiggledThisBatch++;
                    }
                    continue;
                }
                if (r.droppedPieces > 0)
                    FloatAt(aim >= 0 && state.parts[aim] == p ? contact : U(p.position) + Vector3.up,
                        Pieces(r.droppedPieces),Cyan,1);
                SetPart(index,0);
                statusList.Remove(index);
                broken++;
                cleared++;
                if (!p.isTitanPart && !p.isTitanCore)
                    solverOrigins.Add(p.position);
                if (p.isTitanPart && !p.isTitanCore) { armorLeft--; Sound(sfxTitanPartDown); }
                if (p.isTitanCore)
                {
                    state.victory = true;
                    Banner("泰坦核心已解构 · 主线完成，仍可继续清理废墟");
                }
            }
            if (broken > 0)
            {
                // Stack support is solved against the catalog grid, without a PhysX query.
                if (solverOrigins.Count > 0)
                {
                    Phase3StackSolver.ComputeUnsupportedDrops(
                        state.parts, CatalogPlacements, grid, solverOrigins,
                        isFalling, activeFallTargets, solverDrops);
                    EnqueueFallDrops(solverDrops);
                }
                RegisterBreaks(broken);
                if (!fromDrone && (source == DamageSourceKind.ToolNormal || source == DamageSourceKind.QuantumHandheld))
                    EmitBreakShatter(contact, state.equippedToolIndex, broken);
                else if (fromDrone && results.Count > 0)
                    EmitBreakShatter(U(results[0].part.position) + Vector3.up * 0.5f, 5, broken);
                if (now >= nextBreakSound)
                {
                    nextBreakSound = now + .095f;
                    Sound(sfxBreakBurst, fromDrone ? .50f : .78f);
                }
                if (!fromDrone)
                {
                    AddTrauma(.38f);
                    HitStop(.032f, .12f);
                }
                if (clock.sprintArmed) { clock.sprint = 15; clock.sprintArmed = false; }
            }
            else if (!fromDrone && (source == DamageSourceKind.ToolNormal || source == DamageSourceKind.QuantumHandheld))
            {
                AddTrauma(.12f);
            }
            if (frozen && (type == DamageType.Blunt || type == DamageType.Explosive) && now >= nextChillSound)
            {
                nextChillSound = now + .16f;
                Sound(sfxCryoShatter, .68f);
            }
            if (advanced) { AddTrauma(.75f); HitStop(.065f, .08f); Banner("下一组泰坦护甲已开放"); }
            if (unlocked) { AddTrauma(.85f); HitStop(.075f, .06f); Sound(sfxTitanCoreUnlock); Banner("核心已暴露 · 仅限手持量子射线左键"); }
            Changed(advanced || unlocked || state.titan.coreDestroyed && broken > 0);
            return true;
        }

        void Drop(Phase3DamageResult result,bool refined)
        {
            var p = result.part;
            int count = result.droppedPieces;
            Vector3 origin = U(p.position);
            if (result.produceCompressed)
            {
                Vector3 pos = origin;
                if (Ground(pos,.7f,30,out Vector3 floor)) pos = floor;
                pos.y += .13f;
                var pile = new GroundPile2 { pileId = state.nextPileId++, visualKind = 3,
                    position = V(pos), stock = new BatchInventory(Mathf.Max(count,30)) };
                if (refined)
                {
                    pile.stock.batches.Add(ScrapBatch.CreateLoose(state.nextBatchId++,1,p.unitPrice,true));
                    count--;
                }
                if (count > 0) pile.stock.batches.Add(ScrapBatch.CreateLoose(state.nextBatchId++,count,p.unitPrice,false));
                // A 12-slot backpack must always be able to lift a whole quantum package.
                if (Money.BagCapacity*2 < ScrapBatch.MaxCompressedRaw && pile.stock.TotalRawCount > Money.BagCapacity*2)
                {
                    var split = new BatchInventory(Money.BagCapacity*2);
                    var packed = new BatchInventory(pile.stock.capacitySlots);
                    while (BatchTransferService.TryTransfer(pile.stock,split,ref state.nextBatchId) > 0)
                    {
                        CompressionService.CompressInventory(split,ref state.nextBatchId);
                        BatchTransferService.TryTransfer(split,packed,ref state.nextBatchId);
                    }
                    pile.stock = packed;
                }
                else CompressionService.CompressInventory(pile.stock,ref state.nextBatchId);
                state.groundPiles.Add(pile);
                return;
            }

            int first = state.groundPiles.Count;
            AppendLooseDrops(state,p,count,refined);
            for (int i = first; i < state.groundPiles.Count; i++)
            {
                var pile = state.groundPiles[i];
                Vector3 pos = U(pile.position);
                if (Ground(pos,1f,30f,out Vector3 floor)) pos = floor;
                pos.y += .13f;
                pile.position = V(pos);
            }
        }

        // Shared by gameplay and the editor audit. Project onto terrain only after splitting.
        public static void AppendLooseDrops(Phase3SaveSnapshot run,Phase3PartState p,int count,bool refined)
        {
            if (count <= 0) return;
            int nuggets = count >= 12 ? 4 : count >= 5 ? 3 : count >= 2 ? 2 : 1;
            int remaining = count;
            for (int n = 0; n < nuggets; n++)
            {
                int share = remaining / (nuggets - n);
                remaining -= share;
                int pid = run.nextPileId++;
                float ang = pid * 2.399963f; // Golden angle
                float dist = nuggets == 1 ? 0f : 0.72f + 0.34f * (n % 3);
                Vec3 pos = p.position;
                pos.x = Math.Max(-193.5f,Math.Min(193.5f,pos.x + (float)Math.Cos(ang)*dist));
                pos.z = Math.Max(-193.5f,Math.Min(193.5f,pos.z + (float)Math.Sin(ang)*dist));
                var pile = new GroundPile2 { pileId = pid, visualKind = p.pickupKind, position = pos };
                pile.stock.capacitySlots = Math.Max(share,30);
                if (refined && n == 0)
                {
                    pile.stock.batches.Add(ScrapBatch.CreateLoose(run.nextBatchId++,1,p.unitPrice,true));
                    share--;
                }
                if (share > 0)
                    pile.stock.batches.Add(ScrapBatch.CreateLoose(run.nextBatchId++,share,p.unitPrice,false));
                run.groundPiles.Add(pile);
            }
        }

        readonly Phase3PartState[] c4SplashParts = new Phase3PartState[10];
        readonly float[] c4SplashDists = new float[10];

        void Deploy()
        {
            var g = (Phase2Gadget)clock.gadget;
            if (Money.gadgetCounts[clock.gadget] == 0) { Banner("库存不足 · 在回收站购买补给"); return; }
            float range = g == Phase2Gadget.CryoSpray || g == Phase2Gadget.AcidBomb ? 14f : 12f;
            var target = Target(range);
            Vec3 center = V(End(range));
            if (g == Phase2Gadget.C4)
            {
                if (aimRange > range || (target != null && (target.isLocked || target.isTitanCore)))
                { Banner("请对准 12 米内可贴附的表面"); return; }
                var c = C4Service.Plant(state.nextChargeId++,null,center);
                if (target != null) c.targetPartId = target.id;
                state.activeC4s.Add(c);
                Sound(sfxC4Plant);
                Banner("C4  已布设   /   3 秒");
            }
            else if (g == Phase2Gadget.BlackHole)
            {
                if (Ground(U(center),.5f,30,out Vector3 floor)) center = V(floor+Vector3.up*.16f);
                center.x = Mathf.Clamp(center.x, -193.5f, 193.5f);
                center.z = Mathf.Clamp(center.z, -193.5f, 193.5f);
                if (Money.BagCapacity * 2 < ScrapBatch.MaxCompressedRaw &&
                    !state.vehicles[0].owned && !state.vehicles[1].owned && !state.vehicles[2].owned)
                { Banner("请先扩容背包或购买载具，以便搬运整包零件"); return; }
                float bhRadius = 20f * Perks.SingularityRadiusMultiplier;
                int n = CompressionService.CollapseLoosePiles(state.groundPiles, center, bhRadius,
                    ref state.nextBatchId, ref state.nextPileId);
                if (n == 0) { Banner("附近没有可压缩的松散零件"); return; }
                Sound(sfxBlackHolePull);
                PlayBlackHoleVfx(U(center), Mathf.Min(10f, bhRadius * 0.45f));
                Sound(sfxBlackHoleCollapse);
            }
            else
            {
                bool acid = g == Phase2Gadget.AcidBomb;
                float splashRadius = acid ? 8.0f : 7.5f;
                float splashSqr = splashRadius * splashRadius;
                int count = 0;
                // The collider hit may be outside the radius measured from the part pivot.
                int n = grid.Query(center, splashRadius);
                for (int k = -1; k < n; k++)
                {
                    if (k == -1 && target == null) continue;
                    int index = k == -1 ? aim : grid.matches[k];
                    var p = state.parts[index];
                    if (p.isLocked || p.isTitanCore || p.hp <= 0 ||
                        (k >= 0 && (p == target || Vec3.SqrDistance(p.position, center) > splashSqr))) continue;
                    if (acid) p.status.ApplyAcid(Phase3Catalog.AcidGadgetSourceLevel);
                    else p.status.ApplyCryo();
                    statusList.Track(index,p);
                    count++;
                }
                if (count == 0) { Banner("范围内没有可作用的部件"); return; }
                Sound(acid ? sfxAcidSplash : sfxCryoSpray);
                PlayGadgetSplashVfx(U(center), acid, splashRadius);
            }
            Money.ConsumeGadget(g);
            Changed();
        }

        void TickStatus(float dt)
        {
            if (statusList.Count == 0 && state.activeC4s.Count == 0) return;
            hits.Clear();
            for (int k = statusList.Count-1; k >= 0; k--)
            {
                int index = statusList.activeStatusParts[k];
                var p = state.parts[index];
                var s = p.status;
                int caster = s.acidCasterLevel;
                int ticks = s.Tick(dt);
                if (s.HasAcid && s.acidNextTickDelay <= ElementalStatusState.TimerEpsilon)
                    s.acidNextTickDelay = .00011f;
                if (ticks > 0 && caster > 0)
                    Add(p,ticks*ElementalStatusState.ComputeAcidTickDamage(caster),false,false,caster,false);
                statusList.Track(index,p);
                if (s.cryoRemaining <= 0 && s.acidRemaining <= 0) Changed();
            }
            Resolve(1,DamageType.AcidTick,DamageSourceKind.GadgetAcid,480);
            float closestBlastSq = float.PositiveInfinity;
            Vector3 blastCenter = default;
            float blastRadius = 0f;
            for (int i = state.activeC4s.Count-1; i >= 0; i--)
            {
                var c = state.activeC4s[i];
                float before = c.remainingFuse;
                c.remainingFuse -= dt;
                if (c.remainingFuse > 0)
                {
                    if (Mathf.CeilToInt(before) != Mathf.CeilToInt(c.remainingFuse) && now >= nextBeepSound)
                    {
                        nextBeepSound = now + .12f;
                        Sound(sfxC4Beep, .55f);
                    }
                    continue;
                }
                state.activeC4s.RemoveAt(i);
                hits.Clear();
                Phase3PartState primary = byId.TryGetValue(c.targetPartId,out int index) ? state.parts[index] : null;
                const float c4PrimaryDmg = 1600f;
                const float c4SplashDmg = 950f;
                const float c4BaseRadius = 8.5f;
                float blastMult = Perks.picked[0] ? 1.18f : 1f;
                Add(primary, c4PrimaryDmg * blastMult, true);
                float range = c4BaseRadius * (Perks.picked[4] ? 1.2f : 1f);
                float rangeSq = range * range;
                int splashFound = 0;
                int n = grid.Query(c.fallbackPosition, range, true);
                for (int k = 0; k < n; k++)
                {
                    var p = state.parts[grid.matches[k]];
                    if (p == primary || p.isLocked || p.hp <= 0 || p.EffectiveHardness > c.hardnessCap) continue;
                    float dSq = Vec3.SqrDistance(p.position, c.fallbackPosition);
                    if (dSq > rangeSq) continue;
                    if (splashFound < c4SplashParts.Length)
                    {
                        int ins = splashFound++;
                        while (ins > 0 && c4SplashDists[ins - 1] > dSq)
                        {
                            c4SplashDists[ins] = c4SplashDists[ins - 1];
                            c4SplashParts[ins] = c4SplashParts[ins - 1];
                            ins--;
                        }
                        c4SplashDists[ins] = dSq;
                        c4SplashParts[ins] = p;
                    }
                    else if (dSq < c4SplashDists[c4SplashParts.Length - 1])
                    {
                        int ins = c4SplashParts.Length - 1;
                        while (ins > 0 && c4SplashDists[ins - 1] > dSq)
                        {
                            c4SplashDists[ins] = c4SplashDists[ins - 1];
                            c4SplashParts[ins] = c4SplashParts[ins - 1];
                            ins--;
                        }
                        c4SplashDists[ins] = dSq;
                        c4SplashParts[ins] = p;
                    }
                }
                for (int k = 0; k < splashFound; k++)
                {
                    float dist = Mathf.Sqrt(c4SplashDists[k]);
                    float falloff = Mathf.Max(0.45f, 1f - (dist / range) * 0.55f);
                    Add(c4SplashParts[k], c4SplashDmg * blastMult * falloff);
                    c4SplashParts[k] = null;
                }
                Resolve(c.hardnessCap, DamageType.Explosive, DamageSourceKind.GadgetExplosive, c4PrimaryDmg * 2f * blastMult, false, true);
                float distanceSq = Vec3.SqrDistance(state.playerPos, c.fallbackPosition);
                if (distanceSq < closestBlastSq)
                {
                    closestBlastSq = distanceSq;
                    blastCenter = U(c.fallbackPosition);
                    blastRadius = range;
                }
            }
            if (blastRadius > 0f)
            {
                // All charges deal damage. The two pooled rings and the sound cue
                // represent the nearest explosion when several fuses finish together.
                PlayC4BlastVfx(blastCenter, blastRadius);
                AddTrauma(.60f);
                Sound(sfxC4Explode);
                Changed();
                state.titan.RefreshAfterBatch(out bool advanced,out bool unlocked);
                if (advanced) Banner("下一组泰坦护甲已开放");
                if (unlocked) { Sound(sfxTitanCoreUnlock); Banner("核心已暴露 · 仅限手持量子射线左键"); }
                if (advanced || unlocked) Changed(true);
            }
        }

        // Presentation is independent of the number of raw pieces and of the simulation clock.
        const int ProxyLimit = 300;
        const int BeamCount = 9; // 0:main, 1:accent, 2:ringA, 3:ringB, 4:orbitalCore, 5:orbitalHelix, 6..8:arcs[0..2]
        const int MainPts = 16, RingPts = 40, OrbitalPts = 20, HelixPts = 32, ArcPts = 8;
        readonly List<Transform>[] pool = new List<Transform>[6];
        readonly int[] used = new int[6], previousUsed = new int[6];
        readonly int[] proxyIndices = new int[ProxyLimit];
        readonly float[] proxyDistance = new float[ProxyLimit];
        readonly LineRenderer[] beams = new LineRenderer[BeamCount];
        readonly float[] lineLife = new float[BeamCount];
        readonly float[] lineMaxLife = new float[BeamCount];
        readonly float[] lineBaseStartW = new float[BeamCount];
        readonly float[] lineBaseEndW = new float[BeamCount];
        readonly Color[] lineStartCol = new Color[BeamCount];
        readonly Color[] lineEndCol = new Color[BeamCount];
        readonly Color[] energy = {
            new Color(2.5f, 1.85f, 0.95f, 1f), // 0 Hammer: forged steel-gold
            new Color(3.4f, 1.35f, 0.25f, 1f), // 1 Circular Saw: welding spark orange
            new Color(3.2f, 2.00f, 0.35f, 1f), // 2 Pneumatic Breaker: kinetic amber
            new Color(4.0f, 0.62f, 0.05f, 1f), // 3 Thermal Torch: molten flame
            new Color(0.18f, 3.10f, 1.75f, 1f),// 4 Sonic Resonator: emerald resonance
            new Color(0.12f, 2.90f, 4.20f, 1f),// 5 Plasma Cutter: ionized ice-cyan
            new Color(2.10f, 0.28f, 4.20f, 1f),// 6 Magnet Cannon: singularity violet
            new Color(4.20f, 2.75f, 0.28f, 1f) // 7 Quantum Ray: celestial quantum gold
        };
        readonly Color[] lightColors = {
            new Color(1.00f, 0.68f, 0.28f),
            new Color(1.00f, 0.48f, 0.14f),
            new Color(1.00f, 0.72f, 0.20f),
            new Color(1.00f, 0.34f, 0.08f),
            new Color(0.16f, 0.96f, 0.62f),
            new Color(0.18f, 0.84f, 1.00f),
            new Color(0.72f, 0.26f, 1.00f),
            new Color(1.00f, 0.84f, 0.28f)
        };
        Material fallbackBeamMat;
        Light muzzleLight, impactLight;
        float muzzleLightLife, muzzleLightMax, muzzleLightPeak;
        float impactLightLife, impactLightMax, impactLightPeak;
        // Animated shockwave ring state (ringA = beams[2], ringB = beams[3])
        readonly Vector3[] ringCenters = new Vector3[2];
        readonly float[] ringStartR = new float[2];
        readonly float[] ringEndR = new float[2];
        readonly float[] ringLift = new float[2];
        // Animated weapon beam/wave state
        enum BeamAnimKind { None, HammerArc, PlasmaSweep, SonicWave, FlameStream, MagnetHelix, QuantumHelix, MagnetVortex }
        BeamAnimKind beamAnim;
        Vector3 fxOrigin, fxTarget, fxForward, fxRight, fxUp;
        Vector3 orbitalTarget;
        float fxAnimParam;
        int fxAnimDir = 1;
        uint fxRng = 0x51A7F00Du;
        AudioSource incoming;

        readonly LineRenderer[] droneAssistBeams = new LineRenderer[Phase3Catalog.MaxDrones];
        readonly LineRenderer[] droneTetherBeams = new LineRenderer[Phase3Catalog.MaxDrones];
        readonly LineRenderer[] droneTrails = new LineRenderer[Phase3Catalog.MaxDrones];
        readonly AudioSource[] sfxPool = new AudioSource[6];
        int sfxCursor;

        void InitEffects()
        {
            int[] warm = {24,16,12,6,4,4};
            for (int i = 0; i < pool.Length; i++)
            {
                pool[i] = new List<Transform>(warm[i]);
                for (int k = 0; k < warm[i]; k++) CreateProxy(i);
            }
            for (int i = 0; i < sfxPool.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                sfxPool[i] = src;
            }
            sawAudio = gameObject.AddComponent<AudioSource>();
            sawAudio.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
            sawAudio.loop = true;
            sawAudio.clip = sfxSawLoop;
            sawAudio.volume = .6f;
            pickupAudio = gameObject.AddComponent<AudioSource>();
            pickupAudio.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
            pickupAudio.playOnAwake = false;
            pickupAudio.spatialBlend = 0f;
            comboAudio = gameObject.AddComponent<AudioSource>();
            comboAudio.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
            comboAudio.playOnAwake = false;
            comboAudio.spatialBlend = 0f;
            bgmSourceA.volume = bgmSourceB.volume = 0;

            Material beamMat = weaponBeamMaterial;
            if (!beamMat)
            {
                fallbackBeamMat = new Material(hitSparks.GetComponent<ParticleSystemRenderer>().sharedMaterial);
                beamMat = fallbackBeamMat;
            }
            Material ringMat = weaponRingMaterial ? weaponRingMaterial : beamMat;

            string[] names = { "FX_Main", "FX_Accent", "FX_RingA", "FX_RingB", "FX_OrbitalCore", "FX_OrbitalHelix", "FX_Arc0", "FX_Arc1", "FX_Arc2" };
            int[] counts = { MainPts, MainPts, RingPts, RingPts, OrbitalPts, HelixPts, ArcPts, ArcPts, ArcPts };
            for (int i = 0; i < BeamCount; i++)
            {
                var line = new GameObject(names[i]).AddComponent<LineRenderer>();
                line.transform.SetParent(transform,false);
                line.sharedMaterial = (i == 2 || i == 3) ? ringMat : beamMat;
                line.useWorldSpace = true;
                line.enabled = false;
                line.loop = i == 2 || i == 3;
                line.positionCount = counts[i];
                line.numCapVertices = (i == 2 || i == 3) ? 0 : 4;
                line.numCornerVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                beams[i] = line;
            }

            for (int i = 0; i < Phase3Catalog.MaxDrones; i++)
            {
                var assist = new GameObject("FX_DroneAssist_" + i).AddComponent<LineRenderer>();
                assist.transform.SetParent(transform, false);
                assist.sharedMaterial = beamMat;
                assist.useWorldSpace = true;
                assist.enabled = false;
                assist.positionCount = 2;
                assist.numCapVertices = 3;
                assist.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                assist.receiveShadows = false;
                assist.startColor = new Color(0.25f, 2.8f, 3.8f, 0.95f);
                assist.endColor = new Color(3.6f, 2.5f, 0.55f, 0.95f);
                droneAssistBeams[i] = assist;

                var tether = new GameObject("FX_DroneTether_" + i).AddComponent<LineRenderer>();
                tether.transform.SetParent(transform, false);
                tether.sharedMaterial = beamMat;
                tether.useWorldSpace = true;
                tether.enabled = false;
                tether.positionCount = 2;
                tether.numCapVertices = 2;
                tether.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tether.receiveShadows = false;
                tether.startWidth = 0.032f;
                tether.endWidth = 0.055f;
                tether.startColor = new Color(0.28f, 2.4f, 1.9f, 0.78f);
                tether.endColor = new Color(0.45f, 3.2f, 2.6f, 0.90f);
                droneTetherBeams[i] = tether;

                var trail = new GameObject("FX_DroneThruster_" + i).AddComponent<LineRenderer>();
                trail.transform.SetParent(transform, false);
                trail.sharedMaterial = beamMat;
                trail.enabled = false;
                trail.useWorldSpace = true;
                trail.positionCount = 2;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.startColor = new Color(.20f, 1.8f, 2.4f, .64f);
                trail.endColor = new Color(.14f, .82f, 1.7f, .02f);
                droneTrails[i] = trail;
            }

            // 2 pooled shadowless dynamic PointLights (zero shadowmap cost, dramatic muzzle & impact PBR illumination!)
            muzzleLight = new GameObject("FX_MuzzleLight").AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.shadows = LightShadows.None;
            muzzleLight.transform.SetParent(head, false);
            muzzleLight.transform.localPosition = new Vector3(0.24f, -0.14f, 0.72f);
            muzzleLight.enabled = false;

            impactLight = new GameObject("FX_ImpactLight").AddComponent<Light>();
            impactLight.type = LightType.Point;
            impactLight.shadows = LightShadows.None;
            impactLight.transform.SetParent(transform, false);
            impactLight.enabled = false;
        }
        void OnDisable()
        {
            if (victoryFilm != null && victoryFilm.Playing) EndVictory();
            ResetImpact();
            if (ready) ClearAllVfx();
        }
        void OnDestroy()
        {
            if (writer != null)
            {
                lock (writeGate) { stopWriter = true; Monitor.PulseAll(writeGate); }
                writer.Join();
            }
            RestoreHitStop();
            RestoreQuality();
            if (victoryFilm != null) victoryFilm.Dispose();
            if (fallbackBeamMat) Destroy(fallbackBeamMat);
            if (font) Destroy(font);
        }
        void AddTrauma(float amount)
        {
            if (!impactEnabled) return;
            // A break, a ram and a landing can describe one impact. Keep the
            // strongest impulse and let repeated hits reinforce it gently.
            trauma = Mathf.Clamp01(Mathf.Max(trauma, amount) + .16f * Mathf.Min(trauma, amount));
        }
        void ResetImpact()
        {
            RestoreHitStop();
            if (trauma > 0 && head)
            {
                Vector3 e = head.localEulerAngles;
                head.localEulerAngles = new Vector3(e.x,e.y,0);
            }
            trauma = shakeClock = 0;
        }
        void TickTrauma(float unscaledDt)
        {
            if (trauma <= 0f || !head) return;
            trauma = Mathf.Max(0f, trauma - 2.6f * unscaledDt);
            shakeClock += unscaledDt * 32f;
            float shake = trauma * trauma * 1.8f;
            Vector3 e = head.localEulerAngles;
            head.localEulerAngles = new Vector3(e.x, e.y, shake * Mathf.Sin(shakeClock * 1.1f));
        }
        void HitStop(float duration, float slow)
        {
            if (!impactEnabled || shop || draft || paused || duration <= 0f) return;
            if (hitStopUntil <= 0d) preHitStopScale = Time.timeScale;
            hitStopUntil = Math.Max(hitStopUntil, Time.realtimeSinceStartupAsDouble + duration);
            Time.timeScale = Mathf.Min(Time.timeScale, Mathf.Max(0.02f, slow));
        }
        void TickHitStop()
        {
            if (hitStopUntil > 0d && Time.realtimeSinceStartupAsDouble >= hitStopUntil) RestoreHitStop();
        }
        void RestoreHitStop()
        {
            if (hitStopUntil <= 0d) return;
            Time.timeScale = preHitStopScale;
            hitStopUntil = 0d;
        }
        void PlayPickupPip()
        {
            if (!sfxPickupPip || !pickupAudio) return;
            if (now <= pickupComboUntil) pickupCombo = Mathf.Min(10, pickupCombo + 1);
            else pickupCombo = 0;
            pickupComboUntil = now + .45f;
            pickupAudio.pitch = 1f + pickupCombo * .026f;
            pickupAudio.clip = sfxPickupPip;
            pickupAudio.volume = .65f;
            pickupAudio.Play();
        }
        float nextRamSound, nextDrillSound, nextBreakSound, nextDroneSound, nextChillSound, nextBeepSound;
        void Sound(AudioClip clip, float volume = 1f)
        {
            if (!clip) return;
            Sound(clip, volume, UnityEngine.Random.Range(0.96f, 1.05f));
        }

        void Sound(AudioClip clip, float volume, float pitchValue)
        {
            if (!clip) return;
            if (!sfxPool[0]) { sfxSource.PlayOneShot(clip, volume); return; }
            // One voice per source. PlayOneShot on a round-robin source can still
            // accumulate unbounded, pitch-shifting tails during multi-part breaks.
            int slot = sfxCursor;
            for (int i = 0; i < sfxPool.Length; i++)
            {
                int candidate = (sfxCursor + i) % sfxPool.Length;
                if (!sfxPool[candidate].isPlaying) { slot = candidate; break; }
                if (sfxPool[candidate].volume < sfxPool[slot].volume) slot = candidate;
            }
            var src = sfxPool[slot];
            if (src.isPlaying && volume < src.volume && volume < .7f) return;
            sfxCursor = (slot + 1) % sfxPool.Length;
            src.pitch = Mathf.Clamp(pitchValue, .96f, 1.05f);
            src.volume = Mathf.Clamp01(volume);
            src.clip = clip;
            src.Play();
        }

        void SawSound(bool play)
        {
            if (play && !sawAudio.isPlaying) sawAudio.Play();
            else if (!play && sawAudio.isPlaying) sawAudio.Stop();
        }

        struct FallSlot
        {
            public int partIdx;
            public float targetY;
            public float velocity;
        }
        readonly List<FallSlot> fallingParts = new List<FallSlot>(256);
        readonly List<StackDropTarget> solverDrops = new List<StackDropTarget>(256);
        readonly List<Vec3> solverOrigins = new List<Vec3>(64);
        readonly List<Vec3> fallLandings = new List<Vec3>(64);

        struct JiggleSlot
        {
            public int partIdx;
            public float timer;
            public float duration;
            public float baseScale;
            public float baseYaw;
            public Vector3 tiltAxis;
        }
        readonly JiggleSlot[] jiggleSlots = new JiggleSlot[32];
        int jiggleCount;

        void TriggerHitJiggle(int partIdx, Vector3 hitDir)
        {
            if (!impactEnabled || partIdx < 0 || partIdx >= state.parts.Count || isTitanSlot[partIdx]) return;
            if (!partTransforms[partIdx] || state.parts[partIdx].hp <= 0f) return;
            if (isJiggling[partIdx])
            {
                for (int k = 0; k < jiggleCount; k++)
                {
                    if (jiggleSlots[k].partIdx == partIdx)
                    {
                        var slot = jiggleSlots[k];
                        slot.timer = slot.duration = 0.12f;
                        jiggleSlots[k] = slot;
                        return;
                    }
                }
                return;
            }
            if (jiggleCount >= jiggleSlots.Length) return;
            Vector3 axis = new Vector3(-hitDir.z, 0f, hitDir.x);
            if (axis.sqrMagnitude < 0.001f) axis = Vector3.right;
            else axis.Normalize();
            isJiggling[partIdx] = true;
            jiggleSlots[jiggleCount++] = new JiggleSlot
            {
                partIdx = partIdx,
                timer = 0.12f,
                duration = 0.12f,
                baseScale = partScale[partIdx],
                baseYaw = partYaw[partIdx],
                tiltAxis = axis
            };
        }

        void ResetJiggleForPart(int partIdx)
        {
            if (!isJiggling[partIdx]) return;
            for (int k = 0; k < jiggleCount; k++)
            {
                if (jiggleSlots[k].partIdx != partIdx) continue;
                var slot = jiggleSlots[k];
                var tr = partTransforms[partIdx];
                if (tr)
                {
                    tr.localScale = Vector3.one * slot.baseScale;
                    tr.rotation = Quaternion.Euler(0f, slot.baseYaw, 0f);
                }
                jiggleSlots[k] = jiggleSlots[--jiggleCount];
                break;
            }
            isJiggling[partIdx] = false;
        }

        void TickHitJiggles(float dt)
        {
            for (int k = jiggleCount - 1; k >= 0; k--)
            {
                var slot = jiggleSlots[k];
                slot.timer -= dt;
                Transform tr = partTransforms[slot.partIdx];
                if (!impactEnabled || slot.timer <= 0f || !tr || state.parts[slot.partIdx].hp <= 0f)
                {
                    if (tr)
                    {
                        tr.localScale = Vector3.one * slot.baseScale;
                        tr.rotation = Quaternion.Euler(0f, slot.baseYaw, 0f);
                    }
                    isJiggling[slot.partIdx] = false;
                    jiggleSlots[k] = jiggleSlots[--jiggleCount];
                    // A turn, teleport or landing may already have crossed the active ring.
                    SetPart(slot.partIdx, Desired(slot.partIdx));
                    continue;
                }
                float u = 1f - (slot.timer / slot.duration);
                float wave = Mathf.Sin(u * Mathf.PI * 2.5f) * (1f - u);
                float xz = 1f + wave * .045f;
                float y = 1f - wave * .035f;
                tr.localScale = new Vector3(slot.baseScale * xz, slot.baseScale * y, slot.baseScale * xz);
                tr.rotation = Quaternion.AngleAxis(wave * 3.5f, slot.tiltAxis) * Quaternion.Euler(0f, slot.baseYaw, 0f);
                jiggleSlots[k] = slot;
            }
        }

        void EnqueueFallDrops(List<StackDropTarget> drops)
        {
            for (int d = 0; d < drops.Count; d++)
            {
                var drop = drops[d];
                int idx = drop.partIndex;
                if (idx < 0 || idx >= state.parts.Count) continue;
                var p = state.parts[idx];
                if (p == null || p.hp <= 0f || p.isTitanPart || p.isTitanCore) continue;
                float targetY = Mathf.Min(p.position.y, drop.targetY);
                if (p.position.y - targetY <= 0.01f) continue;

                if (isFalling[idx])
                {
                    for (int k = 0; k < fallingParts.Count; k++)
                    {
                        if (fallingParts[k].partIdx == idx)
                        {
                            var slot = fallingParts[k];
                            slot.targetY = Mathf.Min(slot.targetY, targetY);
                            fallingParts[k] = slot;
                            activeFallTargets[idx] = slot.targetY;
                            break;
                        }
                    }
                }
                else
                {
                    isFalling[idx] = true;
                    activeFallTargets[idx] = targetY;
                    fallingParts.Add(new FallSlot { partIdx = idx, targetY = targetY, velocity = 0f });
                    SetPart(idx, Desired(idx));
                }
            }
        }

        void TickFallingParts(float dt)
        {
            if (fallingParts.Count == 0) return;
            fallLandings.Clear();
            float loudest = 0, strongest = 0, landingPitch = 1;
            AudioClip landingClip = null;
            int dustBudget = 6;
            for (int k = fallingParts.Count - 1; k >= 0; k--)
            {
                FallSlot f = fallingParts[k];
                var p = state.parts[f.partIdx];
                if (p.hp <= 0f)
                {
                    isFalling[f.partIdx] = false;
                    int last = fallingParts.Count - 1;
                    if (k != last) fallingParts[k] = fallingParts[last];
                    fallingParts.RemoveAt(last);
                    continue;
                }
                f.velocity = Mathf.Min(24f, f.velocity + 22f * dt);
                float nextY = Mathf.Min(p.position.y, p.position.y - f.velocity * dt);
                bool landed = nextY <= f.targetY;
                if (landed) nextY = Mathf.Min(p.position.y, f.targetY);
                float deltaY = nextY - p.position.y;
                p.position.y = nextY;
                // The charge stores its last world contact. Carry its actual planting
                // offset through a collapse, including saves made during the fall.
                for (int j = 0; j < state.activeC4s.Count; j++)
                {
                    var c = state.activeC4s[j];
                    if (c.targetPartId == p.id) c.fallbackPosition.y += deltaY;
                }
                Vector3 wp = U(p.position);
                if (partTransforms[f.partIdx]) partTransforms[f.partIdx].position = wp;
                else if (farField != null) farField.UpdateTransform(f.partIdx, PartMatrix(f.partIdx));
                if (landed)
                {
                    isFalling[f.partIdx] = false;
                    int last = fallingParts.Count - 1;
                    if (k != last) fallingParts[k] = fallingParts[last];
                    fallingParts.RemoveAt(last);
                    // Release happens after the final position is committed, so PartMatrix
                    // always contains the landing height, including a pending jiggle.
                    SetPart(f.partIdx, Desired(f.partIdx));
                    float distanceSq = Vec3.SqrDistance(p.position, state.playerPos);
                    if (distanceSq < 42f * 42f && dustBudget > 0)
                    {
                        dustBudget--;
                        Sparks(wp);
                        EmitBurstOrbs(wp + Vector3.up * .15f, new Color(1.1f,.95f,.78f,.7f), 5,
                            1.2f, 3.6f, .16f, .34f, .18f, .38f, .25f);
                    }
                    float weight = Mathf.Clamp01(f.velocity / 24f);
                    if (distanceSq <= 14f * 14f) strongest = Mathf.Max(strongest, Mathf.Lerp(.08f, .20f, weight));
                    float volume = Mathf.Lerp(.32f, .72f, weight) * Mathf.Clamp01(1f - distanceSq / (32f * 32f));
                    if (volume > loudest)
                    {
                        loudest = volume;
                        landingPitch = Mathf.Lerp(1.04f, .96f, weight);
                        landingClip = p.isWood ? sfxHitWood : sfxHitMetal;
                    }
                    fallLandings.Add(p.position);
                }
                else
                {
                    fallingParts[k] = f;
                }
            }
            if (fallLandings.Count == 0) return;
            Changed();
            if (strongest > 0f) AddTrauma(strongest);
            if (landingClip && now >= nextFallSound)
            {
                nextFallSound = now + .06f;
                Sound(landingClip, loudest, landingPitch);
            }
            Phase3StackSolver.ComputeUnsupportedDrops(
                state.parts, CatalogPlacements, grid, fallLandings,
                isFalling, activeFallTargets, solverDrops);
            EnqueueFallDrops(solverDrops);
        }

        AudioClip[] playlist;
        int playlistIndex;

        void UpdateMusic(float dt)
        {
            if (playlist == null)
            {
                playlist = new[] { bgmRuinsBase, bgmRuinsIntense, bgmHub, bgmDeepPit, bgmTitan };
                bgmSourceA.loop = false;
                bgmSourceB.loop = false;
                playlistIndex = 0;
            }
            // Continuous non-zone playlist: smoothly crossfades to next track near clip end (never cuts on zone borders!)
            bool needNext = !incoming || !incoming.clip || !incoming.isPlaying ||
                (incoming.clip.length > 4f && incoming.time >= incoming.clip.length - 2.5f);
            if (needNext)
            {
                AudioClip nextClip = playlist[playlistIndex % playlist.Length];
                playlistIndex = (playlistIndex + 1) % playlist.Length;
                var target = incoming == bgmSourceA ? bgmSourceB : bgmSourceA;
                target.clip = nextClip;
                target.volume = 0f;
                target.Play();
                incoming = target;
            }
            var outgoing = incoming == bgmSourceA ? bgmSourceB : bgmSourceA;
            incoming.volume = Mathf.MoveTowards(incoming.volume, victoryFilm.Playing ? .30f : .52f, dt * .28f);
            outgoing.volume = Mathf.MoveTowards(outgoing.volume, 0f, dt * .28f);
            if (outgoing.volume <= 0f && outgoing.isPlaying) outgoing.Stop();
        }
        float FxRand01()
        {
            uint x = fxRng;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            fxRng = x;
            return (x & 0x00FFFFFFu) * (1f / 16777216f);
        }
        float FxRange(float min, float max) => min + (max - min) * FxRand01();
        Vector3 MuzzlePos() => head.TransformPoint(.24f, -.16f, .78f);

        void ClearAllVfx()
        {
            for (int i = 0; i < beams.Length; i++)
            {
                if (beams[i]) beams[i].enabled = false;
                lineLife[i] = 0f;
            }
            Array.Clear(droneAssistActive, 0, droneAssistActive.Length);
            for (int i = 0; i < droneAssistBeams.Length; i++)
            {
                if (droneAssistBeams[i]) droneAssistBeams[i].enabled = false;
                if (droneTetherBeams[i]) droneTetherBeams[i].enabled = false;
                if (droneTrails[i]) droneTrails[i].enabled = false;
            }
            beamAnim = BeamAnimKind.None;
            if (muzzleLight) muzzleLight.enabled = false;
            if (impactLight) impactLight.enabled = false;
            muzzleLightLife = impactLightLife = 0f;
            if (hitSparks) hitSparks.Clear();
            if (hitBurst) hitBurst.Clear();
        }

        void FlashMuzzle(Color col, float intensity, float range, float duration)
        {
            if (!muzzleLight) return;
            float scale = impactEnabled ? 1f : .45f;
            muzzleLight.color = col;
            muzzleLight.range = range;
            muzzleLightPeak = intensity * scale;
            muzzleLight.intensity = muzzleLightPeak;
            muzzleLightLife = muzzleLightMax = Mathf.Max(.04f, duration);
            muzzleLight.enabled = true;
        }

        void FlashImpact(Vector3 point, Color col, float intensity, float range, float duration)
        {
            if (!impactLight) return;
            float scale = impactEnabled ? 1f : .45f;
            Vector3 toCam = head ? (head.position - point) : Vector3.up;
            float len = toCam.magnitude;
            impactLight.transform.position = point + (len > .01f ? toCam / len * Mathf.Min(.45f, len * .35f) : Vector3.up * .3f);
            impactLight.color = col;
            impactLight.range = range;
            impactLightPeak = intensity * scale;
            impactLight.intensity = impactLightPeak;
            impactLightLife = impactLightMax = Mathf.Max(.05f, duration);
            impactLight.enabled = true;
        }

        void StartLine(int slot, Color startCol, Color endCol, float startW, float endW, float duration, int pts = -1)
        {
            var line = beams[slot];
            if (pts > 1 && line.positionCount != pts) line.positionCount = pts;
            line.enabled = true;
            lineStartCol[slot] = startCol;
            lineEndCol[slot] = endCol;
            line.startColor = startCol;
            line.endColor = endCol;
            lineBaseStartW[slot] = startW;
            lineBaseEndW[slot] = endW;
            line.startWidth = startW;
            line.endWidth = endW;
            lineLife[slot] = lineMaxLife[slot] = Mathf.Max(.03f, duration);
        }

        void StartRing(int ringSlot, Vector3 center, Color col, float startRadius, float endRadius, float width, float duration, float lift = .24f)
        {
            int slot = 2 + ringSlot;
            ringCenters[ringSlot] = center;
            ringStartR[ringSlot] = startRadius;
            ringEndR[ringSlot] = endRadius;
            ringLift[ringSlot] = lift;
            StartLine(slot, col, col, width, width, duration, RingPts);
            UpdateRingPositions(ringSlot, 0f);
        }

        void UpdateRingPositions(int ringSlot, float progress)
        {
            var line = beams[2 + ringSlot];
            float ease = 1f - (1f - progress) * (1f - progress);
            float r = Mathf.Lerp(ringStartR[ringSlot], ringEndR[ringSlot], ease);
            Vector3 c = ringCenters[ringSlot];
            float y = ringLift[ringSlot];
            for (int k = 0; k < RingPts; k++)
            {
                float a = k * (Mathf.PI * 2f / RingPts);
                line.SetPosition(k, new Vector3(c.x + Mathf.Cos(a) * r, c.y + y, c.z + Mathf.Sin(a) * r));
            }
        }

        void SetJaggedArc(int arcIndex, Vector3 a, Vector3 b, Color col, float width, float jitter, float duration)
        {
            int slot = 6 + arcIndex;
            StartLine(slot, col, col * .75f, width, width * .45f, duration, ArcPts);
            var line = beams[slot];
            Vector3 dir = b - a;
            Vector3 up = Mathf.Abs(dir.normalized.y) < .92f ? Vector3.up : Vector3.right;
            Vector3 side = Vector3.Cross(dir, up).normalized;
            Vector3 ortho = Vector3.Cross(side, dir).normalized;
            for (int i = 0; i < ArcPts; i++)
            {
                float u = i / (float)(ArcPts - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                Vector3 p = Vector3.Lerp(a, b, u);
                if (i > 0 && i < ArcPts - 1)
                    p += (side * FxRange(-1f, 1f) + ortho * FxRange(-1f, 1f)) * (jitter * env);
                line.SetPosition(i, p);
            }
        }

        static Color32 NormalizeParticleColor(Color hdr)
        {
            float m = Mathf.Max(1f, Mathf.Max(hdr.r, Mathf.Max(hdr.g, hdr.b)));
            return new Color(hdr.r / m, hdr.g / m, hdr.b / m, Mathf.Clamp01(hdr.a));
        }

        void EmitSparksEx(Vector3 origin, Color col, int count, Vector3 dirBias, float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax, float spread = .16f)
        {
            if (!hitSparks || count <= 0) return;
            Color32 pCol = NormalizeParticleColor(col);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 rnd = new Vector3(FxRange(-1f, 1f), FxRange(-.45f, 1f), FxRange(-1f, 1f));
                if (rnd.sqrMagnitude < .001f) rnd = Vector3.up;
                Vector3 vel = (rnd.normalized + dirBias).normalized * FxRange(speedMin, speedMax);
                ep.position = origin + rnd * spread;
                ep.velocity = vel;
                ep.startColor = pCol;
                ep.startSize = FxRange(sizeMin, sizeMax);
                ep.startLifetime = FxRange(lifeMin, lifeMax);
                hitSparks.Emit(ep, 1);
            }
        }

        void EmitBurstOrbs(Vector3 origin, Color col, int count, float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax, float spawnRadius = .22f, bool inward = false)
        {
            if (!hitBurst || count <= 0) return;
            Color32 pCol = NormalizeParticleColor(col);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 rnd = new Vector3(FxRange(-1f, 1f), FxRange(-.35f, 1f), FxRange(-1f, 1f));
                if (rnd.sqrMagnitude < .001f) rnd = Vector3.up;
                Vector3 dir = rnd.normalized;
                float r = spawnRadius * FxRange(.35f, 1f);
                ep.position = origin + dir * r;
                ep.velocity = (inward ? -dir : dir) * FxRange(speedMin, speedMax);
                ep.startColor = pCol;
                ep.startSize = FxRange(sizeMin, sizeMax);
                ep.startLifetime = FxRange(lifeMin, lifeMax);
                hitBurst.Emit(ep, 1);
            }
        }

        void Sparks(Vector3 point)
        {
            EmitSparksEx(point, new Color(1.9f, 1.15f, 0.42f, 1f), 9, Vector3.up * .4f, 3.2f, 6.8f, .05f, .10f, .20f, .42f);
        }

        void EmitBreakShatter(Vector3 point, int toolIdx, int brokenCount)
        {
            Color c = energy[Mathf.Clamp(toolIdx, 0, 7)];
            int n = Mathf.Min(22, 9 + brokenCount * 3);
            EmitSparksEx(point, c * .78f, n, Vector3.up * .6f, 4.5f, 10.5f, .065f, .135f, .24f, .52f, .28f);
            EmitBurstOrbs(point, c * .55f, Mathf.Min(12, 5 + brokenCount * 2), 1.6f, 5.2f, .18f, .42f, .20f, .46f, .35f);
            FlashImpact(point, lightColors[Mathf.Clamp(toolIdx, 0, 7)], 9.5f, 14f, .20f);
        }

        void PlayWeaponAttackVfx(int tool, bool secondary, Vector3 point, float reach, float aoeRadius, bool hitSuccess, bool thermalMeltdown, float hammerCharge)
        {
            Vector3 muzzle = MuzzlePos();
            Vector3 toCam = (head.position - point).normalized;
            Vector3 fwd = head.forward;
            Vector3 right = head.right;
            Vector3 up = head.up;
            Color hdr = energy[tool];
            Color lCol = lightColors[tool];

            switch (tool)
            {
                case 0: // Lv.1 生锈手锤/撬棍: 金属挥击弧光 + 蓄力炽金大重击
                {
                    float dur = secondary ? .24f : .16f;
                    Color arcCol = secondary ? new Color(3.6f, 2.3f, 0.65f, 1f) : new Color(2.2f, 2.3f, 2.5f, .95f);
                    Color tailCol = secondary ? new Color(2.6f, 1.0f, 0.15f, .2f) : new Color(1.4f, 0.9f, 0.45f, .15f);
                    StartLine(0, tailCol, arcCol, secondary ? .04f : .025f, secondary ? .22f : .13f, dur, MainPts);
                    if (secondary)
                        StartLine(1, tailCol * .8f, new Color(4.0f, 3.2f, 1.6f, 1f), .02f, .10f, dur * .85f, MainPts);
                    beamAnim = BeamAnimKind.HammerArc;
                    fxOrigin = head.position + fwd * Mathf.Clamp(aimRange * .72f, 1.0f, 2.25f);
                    fxForward = fwd; fxRight = right; fxUp = up;
                    fxAnimDir = swingSide;
                    fxAnimParam = secondary ? (1.15f + hammerCharge * .45f) : .88f;
                    UpdateAnimatedBeam(0f);
                    FlashMuzzle(lCol, secondary ? 4.2f : 2.0f, 7f, .12f);
                    if (hitSuccess)
                    {
                        EmitSparksEx(point, secondary ? new Color(3.4f, 2.1f, 0.55f, 1f) : hdr, secondary ? 20 : 11, toCam * .8f + Vector3.up * .4f, 3.5f, secondary ? 9.5f : 6.8f, .05f, .11f, .18f, .42f);
                        EmitBurstOrbs(point, secondary ? new Color(2.4f, 1.4f, 0.35f, .9f) : new Color(1.6f, 1.1f, 0.6f, .75f), secondary ? 9 : 4, 1.4f, 4.2f, .14f, .30f, .16f, .34f);
                        FlashImpact(point, lCol, secondary ? 9.0f : 4.5f, secondary ? 12f : 8f, secondary ? .22f : .13f);
                        if (secondary) StartRing(0, point, new Color(3.2f, 1.9f, 0.45f, 1f), .18f, 1.8f + hammerCharge * .9f, .12f, .28f, .14f);
                    }
                    break;
                }
                case 1: // Lv.2 电动圆锯: 狂暴焊接切线火星喷射 + 灼热切缝光弧（随过热更炽红！）
                {
                    Color hotCol = Color.Lerp(hdr, new Color(4.2f, 0.48f, 0.10f, 1f), clock.heat);
                    Color coreCol = new Color(4.0f, 3.2f, 1.8f, 1f);
                    beamAnim = BeamAnimKind.None;
                    if (secondary)
                    {
                        // 猛推切入: 炽白亮橙切入大斜弧 + 扇形猛喷火花
                        StartLine(0, hotCol * .3f, coreCol, .05f, .20f, .20f, MainPts);
                        for (int i = 0; i < MainPts; i++)
                        {
                            float u = i / (float)(MainPts - 1);
                            float ang = Mathf.Lerp(-1.05f, 1.05f, u);
                            Vector3 arcPt = point + right * (Mathf.Sin(ang) * .85f) + up * (Mathf.Cos(ang) * .55f - .2f) + toCam * .15f;
                            beams[0].SetPosition(i, arcPt);
                        }
                        StartLine(1, coreCol, hotCol * .2f, .11f, .02f, .18f, 4);
                        beams[1].SetPosition(0, muzzle);
                        beams[1].SetPosition(1, Vector3.Lerp(muzzle, point, .45f) + up * .08f);
                        beams[1].SetPosition(2, point);
                        beams[1].SetPosition(3, point + (up * .85f - right * .65f + toCam * .4f));
                        StartRing(0, point, hotCol, .15f, 2.2f, .11f, .24f, .16f);
                        EmitSparksEx(point, hotCol, 24, (up * 1.1f - right * .6f + toCam * .9f).normalized * 1.3f, 5.5f, 12f, .055f, .115f, .20f, .46f);
                        EmitBurstOrbs(point, coreCol * .7f, 8, 1.5f, 4.5f, .15f, .32f, .14f, .30f);
                        FlashMuzzle(lCol, 5.5f, 9f, .18f);
                        FlashImpact(point, lCol, 9.5f, 13f, .20f);
                    }
                    else
                    {
                        // 持续高速切割: 刀锋白热切口线 + 切线方向斜射高温火星流
                        Vector3 cutTan = (up * .85f - right * .55f + toCam * .45f).normalized;
                        StartLine(0, coreCol, hotCol, .075f, .03f, .11f, 4);
                        beams[0].SetPosition(0, point - right * .28f + up * FxRange(-.08f, .08f));
                        beams[0].SetPosition(1, point + toCam * .06f);
                        beams[0].SetPosition(2, point + right * .22f + up * FxRange(-.1f, .1f));
                        beams[0].SetPosition(3, point + cutTan * FxRange(.55f, 1.05f));
                        StartLine(1, coreCol, hotCol * .35f, .04f, .012f, .10f, 3);
                        beams[1].SetPosition(0, muzzle);
                        beams[1].SetPosition(1, Vector3.Lerp(muzzle, point, .55f) + new Vector3(FxRange(-.04f, .04f), FxRange(-.04f, .04f), FxRange(-.04f, .04f)));
                        beams[1].SetPosition(2, point);
                        FlashMuzzle(Color.Lerp(lCol, Color.red, clock.heat * .45f), 2.4f + clock.heat * 2.4f, 7f, .12f);
                        if (hitSuccess)
                        {
                            EmitSparksEx(point, hotCol, 12, cutTan * 1.6f, 4.8f, 10.2f, .045f, .095f, .16f, .38f, .10f);
                            EmitBurstOrbs(point, coreCol * .55f, 3, .8f, 2.6f, .10f, .22f, .10f, .22f, .10f);
                            FlashImpact(point, lCol, 5.2f + clock.heat * 2.5f, 9.5f, .12f);
                        }
                    }
                    break;
                }
                case 2: // Lv.3 气动铆钉破碎锤: 活塞冲击气浪 + 双重琥珀震荡环 + 右键 5.5m 震地裂纹波
                {
                    beamAnim = BeamAnimKind.None;
                    Color dustCol = new Color(1.7f, 1.25f, 0.55f, .75f);
                    if (secondary)
                    {
                        Vector3 slamPos = player.Position;
                        StartRing(0, slamPos, hdr, .45f, 6.5f, .24f, .44f, .22f);
                        StartRing(1, slamPos, dustCol, .25f, 4.8f, .15f, .36f, .48f);
                        for (int k = 0; k < 3; k++)
                        {
                            float ang = elapsed * 2.1f + k * (Mathf.PI * 2f / 3f) + FxRange(-.35f, .35f);
                            Vector3 endP = slamPos + new Vector3(Mathf.Cos(ang) * 5.2f, .18f, Mathf.Sin(ang) * 5.2f);
                            SetJaggedArc(k, slamPos + Vector3.up * .25f, endP, hdr, .13f, .42f, .34f);
                        }
                        EmitSparksEx(slamPos + Vector3.up * .3f, hdr, 28, Vector3.up * 1.2f, 5.5f, 12.5f, .06f, .13f, .24f, .52f, 1.1f);
                        EmitBurstOrbs(slamPos + Vector3.up * .35f, dustCol, 16, 2.5f, 6.8f, .24f, .55f, .25f, .56f, 1.2f);
                        FlashMuzzle(lCol, 7.5f, 14f, .26f);
                        FlashImpact(slamPos + Vector3.up * .6f, lCol, 12f, 18f, .32f);
                        AddTrauma(.52f);
                    }
                    else
                    {
                        // 前冲气动冲击束 + 命中双环震荡
                        StartLine(0, new Color(4.0f, 3.0f, 1.4f, 1f), hdr * .75f, .05f, .26f, .19f, 2);
                        beams[0].SetPosition(0, muzzle);
                        beams[0].SetPosition(1, point);
                        StartRing(0, point, hdr, .20f, aoeRadius, .17f, .34f, .20f);
                        StartRing(1, point, dustCol, .12f, aoeRadius * .68f, .10f, .26f, .35f);
                        FlashMuzzle(lCol, 4.2f, 9f, .15f);
                        if (hitSuccess)
                        {
                            EmitSparksEx(point, hdr, 16, toCam * .7f + Vector3.up * .5f, 4.2f, 9.6f, .055f, .115f, .20f, .44f, .22f);
                            EmitBurstOrbs(point, dustCol, 7, 1.5f, 4.4f, .18f, .38f, .20f, .42f, .25f);
                            FlashImpact(point, lCol, 8.2f, 13f, .20f);
                        }
                    }
                    break;
                }
                case 3: // Lv.4 工业热熔焊枪: 摇曳双层高温焰流 + 5层热爆 + 右键16m抛物熔渣火球
                {
                    Color hotCore = new Color(4.4f, 2.8f, 0.7f, 1f);
                    if (secondary)
                    {
                        // 16m 抛物线熔渣火团曳光 + 3.5m 烈焰冲击双环
                        beamAnim = BeamAnimKind.None;
                        StartLine(0, hotCore, hdr, .10f, .28f, .30f, MainPts);
                        StartLine(1, hdr * .7f, new Color(3.2f, 0.25f, 0.02f, .85f), .18f, .42f, .34f, MainPts);
                        float arcH = Mathf.Clamp(Vector3.Distance(muzzle, point) * .20f, .8f, 3.2f);
                        for (int i = 0; i < MainPts; i++)
                        {
                            float u = i / (float)(MainPts - 1);
                            Vector3 p = Vector3.Lerp(muzzle, point, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * arcH);
                            beams[0].SetPosition(i, p);
                            beams[1].SetPosition(i, p + new Vector3(FxRange(-.08f, .08f), FxRange(-.05f, .08f), FxRange(-.08f, .08f)));
                        }
                        StartRing(0, point, hdr, .25f, aoeRadius, .22f, .42f, .24f);
                        StartRing(1, point, hotCore, .15f, aoeRadius * .68f, .14f, .32f, .42f);
                        EmitSparksEx(point, hdr, 26, Vector3.up * 1.1f, 4.5f, 11.5f, .06f, .13f, .26f, .58f, .45f);
                        EmitBurstOrbs(point, hdr * .8f, 16, 1.8f, 5.8f, .24f, .56f, .26f, .58f, .50f);
                        FlashMuzzle(lCol, 5.5f, 11f, .22f);
                        FlashImpact(point, lCol, 12.5f, 18f, .36f);
                        AddTrauma(.42f);
                    }
                    else
                    {
                        // 持续高温摇曳焰流（内白黄芯 + 外烈焰宽火舌）
                        StartLine(0, hotCore, hdr, .075f, .22f, .16f, MainPts);
                        StartLine(1, hdr * .85f, new Color(3.4f, 0.22f, 0.02f, .65f), .14f, .44f, .17f, MainPts);
                        beamAnim = BeamAnimKind.FlameStream;
                        fxOrigin = muzzle; fxTarget = point; fxRight = right; fxUp = up;
                        UpdateAnimatedBeam(0f);
                        FlashMuzzle(lCol, 3.8f, 9f, .14f);
                        EmitSparksEx(point, hdr, thermalMeltdown ? 28 : 9, Vector3.up * 1.0f + toCam * .4f, 3.0f, thermalMeltdown ? 11f : 6.8f, .05f, .11f, .22f, .48f, .20f);
                        EmitBurstOrbs(point, thermalMeltdown ? hotCore * .9f : hdr * .65f, thermalMeltdown ? 15 : 5, 1.2f, thermalMeltdown ? 5.5f : 3.2f, .16f, thermalMeltdown ? .52f : .34f, .18f, .44f, .22f);
                        FlashImpact(point, lCol, thermalMeltdown ? 13f : 6.2f, thermalMeltdown ? 18f : 11f, thermalMeltdown ? .34f : .15f);
                        if (thermalMeltdown)
                        {
                            StartRing(0, point, hotCore, .20f, aoeRadius * 1.1f, .24f, .40f, .26f);
                            StartRing(1, point, hdr, .15f, aoeRadius * .75f, .15f, .30f, .52f);
                            AddTrauma(.46f);
                        }
                    }
                    break;
                }
                case 4: // Lv.5 高频声波震荡器: 推进式三连翠青扇形声波弧 + 右键标记连锁引爆电弧
                {
                    Color mintCore = new Color(1.2f, 3.8f, 2.5f, 1f);
                    if (secondary)
                    {
                        beamAnim = BeamAnimKind.None;
                        StartRing(0, point, hdr, .30f, aoeRadius * 1.1f, .24f, .46f, .28f);
                        StartRing(1, head.position + fwd * 3.5f, mintCore, .40f, aoeRadius * .85f, .16f, .36f, -.4f);
                        // 连锁声波电弧直连被引爆的标记部件（最多 3 条）
                        int arcsDrawn = 0;
                        for (int i = 0; i < results.Count && arcsDrawn < 3; i++)
                        {
                            Vector3 tp = U(results[i].part.position) + Vector3.up * .55f;
                            SetJaggedArc(arcsDrawn++, muzzle, tp, mintCore, .12f, .38f, .30f);
                            EmitBurstOrbs(tp, hdr * .75f, 7, 1.6f, 5.2f, .18f, .42f, .20f, .46f, .32f);
                        }
                        if (arcsDrawn == 0) SetJaggedArc(0, muzzle, point, mintCore, .14f, .35f, .28f);
                        EmitSparksEx(point, mintCore, 24, Vector3.up * .4f, 4.5f, 10.5f, .055f, .12f, .22f, .48f, .6f);
                        FlashMuzzle(lCol, 6.2f, 12f, .24f);
                        FlashImpact(point, lCol, 11.5f, 18f, .34f);
                        AddTrauma(.40f);
                    }
                    else
                    {
                        // 推进式弯曲声波阵面（主波 + 二次谐波向前扫过 10.5m 扇形区！）
                        StartLine(0, hdr * .4f, mintCore, .13f, .13f, .32f, MainPts);
                        StartLine(1, hdr * .25f, hdr * .9f, .085f, .085f, .32f, MainPts);
                        beamAnim = BeamAnimKind.SonicWave;
                        fxOrigin = muzzle; fxForward = fwd; fxRight = right; fxUp = up;
                        fxAnimParam = Mathf.Min(reach, Mathf.Max(4.5f, aimRange + 1.5f));
                        UpdateAnimatedBeam(0f);
                        StartRing(0, point, hdr, .20f, aoeRadius * .75f, .15f, .36f, .22f);
                        EmitSparksEx(point, hdr, 14, toCam * .6f, 3.2f, 7.8f, .05f, .10f, .18f, .40f, .45f);
                        EmitBurstOrbs(point, mintCore * .7f, 8, 1.6f, 4.8f, .16f, .36f, .18f, .40f, .40f);
                        FlashMuzzle(lCol, 4.8f, 10f, .18f);
                        FlashImpact(point, lCol, 7.5f, 13f, .24f);
                    }
                    break;
                }
                case 5: // Lv.6 重型等离子切割枪: 双层聚焦电离激光 + 右键横扫炙热冰蓝切割大弧
                {
                    Color whiteCyan = new Color(2.4f, 3.9f, 4.6f, 1f);
                    if (secondary)
                    {
                        // 横扫炙热等离子切割线（左→右高速横斩）+ 5m 冰蓝冲击环
                        StartLine(0, hdr * .3f, whiteCyan, .08f, .24f, .28f, MainPts);
                        StartLine(1, hdr * .15f, hdr, .16f, .42f, .30f, MainPts);
                        beamAnim = BeamAnimKind.PlasmaSweep;
                        fxOrigin = muzzle; fxTarget = point; fxForward = fwd; fxRight = right; fxUp = up;
                        fxAnimParam = Mathf.Clamp(aimRange, 4.0f, reach);
                        UpdateAnimatedBeam(0f);
                        StartRing(0, point, hdr, .25f, aoeRadius, .20f, .38f, .25f);
                        SetJaggedArc(0, point - right * 2.8f, point + right * 2.8f, whiteCyan, .11f, .32f, .26f);
                        EmitSparksEx(point, whiteCyan, 26, up * .5f + toCam * .8f, 5.5f, 13f, .055f, .12f, .20f, .46f, .8f);
                        EmitBurstOrbs(point, hdr * .8f, 14, 2.0f, 5.8f, .20f, .46f, .20f, .46f, .7f);
                        FlashMuzzle(lCol, 6.5f, 13f, .24f);
                        FlashImpact(point, lCol, 12f, 18f, .32f);
                        AddTrauma(.38f);
                    }
                    else
                    {
                        // 16m 精准高能持续激光（极细刺目白芯 + 脉冲电离外鞘 + 落点电弧溅射）
                        beamAnim = BeamAnimKind.None;
                        StartLine(0, whiteCyan, whiteCyan, .042f, .052f, .14f, 2);
                        beams[0].SetPosition(0, muzzle);
                        beams[0].SetPosition(1, point);
                        StartLine(1, hdr * .75f, hdr * .95f, .11f, .14f, .15f, 2);
                        beams[1].SetPosition(0, muzzle);
                        beams[1].SetPosition(1, point);
                        SetJaggedArc(0, point, point + (toCam * .45f + right * FxRange(-.65f, .65f) + up * FxRange(-.35f, .65f)), whiteCyan, .05f, .16f, .12f);
                        FlashMuzzle(lCol, 3.8f, 9f, .13f);
                        EmitSparksEx(point, whiteCyan, hitSuccess ? 13 : 6, toCam * 1.1f + Vector3.up * .35f, 4.5f, 10.5f, .045f, .095f, .16f, .36f, .12f);
                        EmitBurstOrbs(point, hdr * .75f, hitSuccess ? 5 : 2, 1.0f, 3.2f, .13f, .28f, .12f, .28f, .14f);
                        FlashImpact(point, lCol, 7.6f, 13f, .15f);
                    }
                    break;
                }
                case 6: // Lv.7 引力磁力拆解炮: 双螺旋纠缠紫电引力波 + 坍缩/炸裂双引力环 + 3条撕裂紫电弧
                {
                    Color cyanAccent = new Color(0.55f, 2.4f, 4.2f, 1f);
                    StartLine(0, hdr, new Color(3.4f, 0.9f, 4.5f, 1f), .13f, .26f, .32f, MainPts);
                    StartLine(1, cyanAccent, hdr, .08f, .18f, .32f, MainPts);
                    beamAnim = BeamAnimKind.MagnetHelix;
                    fxOrigin = muzzle; fxTarget = point; fxRight = right; fxUp = up;
                    UpdateAnimatedBeam(0f);
                    // RingA 先向内坍缩，RingB 同时向外爆发紫红引力冲击波！
                    StartRing(0, point, cyanAccent, aoeRadius * .95f, .35f, .18f, .34f, .36f);
                    StartRing(1, point, hdr, .35f, aoeRadius, .24f, .46f, .24f);
                    for (int k = 0; k < 3; k++)
                    {
                        float a = elapsed * 3.1f + k * 2.094f;
                        Vector3 edgeP = point + new Vector3(Mathf.Cos(a) * (aoeRadius * .68f), FxRange(.2f, 1.3f), Mathf.Sin(a) * (aoeRadius * .68f));
                        SetJaggedArc(k, point + Vector3.up * .35f, edgeP, k == 0 ? cyanAccent : hdr, .10f, .45f, .30f);
                    }
                    EmitSparksEx(point, hdr, 22, Vector3.up * .5f, 4.2f, 10.5f, .055f, .12f, .22f, .50f, .65f);
                    EmitBurstOrbs(point, cyanAccent * .85f, 14, 2.4f, 6.2f, .18f, .44f, .22f, .48f, aoeRadius * .48f, inward: true);
                    FlashMuzzle(lCol, 6.0f, 12f, .24f);
                    FlashImpact(point, lCol, 13f, 20f, .36f);
                    AddTrauma(.45f);
                    break;
                }
                case 7: // Lv.8 量子解构射线: 22m 金青双螺旋分子解构射线 / 右键 85m 天穹双层轨道轰击光柱
                {
                    Color goldWhite = new Color(4.6f, 3.8f, 1.6f, 1f);
                    Color phaseCyan = new Color(0.45f, 3.1f, 4.2f, 1f);
                    if (secondary)
                    {
                        Orbital(point);
                    }
                    else
                    {
                        StartLine(0, goldWhite, hdr, .065f, .095f, .15f, MainPts);
                        StartLine(1, phaseCyan, goldWhite, .048f, .072f, .16f, MainPts);
                        beamAnim = BeamAnimKind.QuantumHelix;
                        fxOrigin = muzzle; fxTarget = point; fxRight = right; fxUp = up;
                        UpdateAnimatedBeam(0f);
                        SetJaggedArc(0, point, point + new Vector3(FxRange(-.9f, .9f), FxRange(.2f, 1.2f), FxRange(-.9f, .9f)), phaseCyan, .055f, .22f, .13f);
                        FlashMuzzle(lCol, 4.6f, 11f, .14f);
                        EmitSparksEx(point, goldWhite, hitSuccess ? 14 : 6, Vector3.up * 1.1f + toCam * .5f, 3.5f, 8.8f, .05f, .11f, .20f, .48f, .22f);
                        EmitBurstOrbs(point, phaseCyan * .8f, hitSuccess ? 6 : 2, 1.2f, 3.6f, .14f, .34f, .22f, .52f, .28f);
                        FlashImpact(point, lCol, 9.2f, 15f, .16f);
                    }
                    break;
                }
            }
        }

        void PlayMagnetVortex(Vector3 endPoint, float pullRange)
        {
            Vector3 muzzle = MuzzlePos();
            Color violet = energy[6];
            Color cyan = new Color(0.42f, 2.5f, 4.2f, 1f);
            StartLine(0, cyan, violet * .55f, .06f, .28f, .12f, MainPts);
            StartLine(1, violet, cyan * .55f, .05f, .24f, .12f, MainPts);
            beamAnim = BeamAnimKind.MagnetVortex;
            fxOrigin = muzzle; fxTarget = endPoint; fxRight = head.right; fxUp = head.up;
            fxAnimParam = pullRange;
            UpdateAnimatedBeam(0f);
            FlashMuzzle(lightColors[6], 3.2f, 9f, .12f);
            if (FxRand01() < .55f)
                EmitBurstOrbs(Vector3.Lerp(muzzle, endPoint, FxRange(.35f, .85f)), cyan * .75f, 2, 3.5f, 7.5f, .11f, .24f, .18f, .34f, 1.3f, inward: true);
        }

        void PlayVehicleDrillVfx(Vector3 hitPoint)
        {
            Vector3 muzzle = head.TransformPoint(0f, -.45f, 1.4f);
            Color amber = energy[2];
            beamAnim = BeamAnimKind.None;
            StartLine(0, new Color(4.0f, 3.0f, 1.4f, 1f), amber, .09f, .16f, .14f, 2);
            beams[0].SetPosition(0, muzzle);
            beams[0].SetPosition(1, hitPoint);
            EmitSparksEx(hitPoint, amber, 14, Vector3.up * .7f, 4.0f, 9.5f, .055f, .115f, .18f, .42f, .22f);
            FlashImpact(hitPoint, lightColors[2], 7.0f, 12f, .15f);
        }

        void PlayC4BlastVfx(Vector3 center, float radius)
        {
            Color fire = new Color(4.4f, 1.15f, 0.12f, 1f);
            Color hot = new Color(4.6f, 3.1f, 0.85f, 1f);
            StartRing(0, center, fire, .30f, radius * 1.15f, .32f, .52f, .28f);
            StartRing(1, center, hot, .20f, radius * .78f, .20f, .40f, .65f);
            for (int k = 0; k < 3; k++)
            {
                float ang = k * 2.094f + FxRange(-.4f, .4f);
                SetJaggedArc(k, center + Vector3.up * .3f, center + new Vector3(Mathf.Cos(ang) * radius, FxRange(.4f, 1.8f), Mathf.Sin(ang) * radius), hot, .14f, .5f, .36f);
            }
            EmitSparksEx(center + Vector3.up * .35f, fire, 36, Vector3.up * 1.1f, 6.0f, 15.5f, .07f, .15f, .28f, .65f, .55f);
            EmitBurstOrbs(center + Vector3.up * .4f, hot * .85f, 20, 2.2f, 7.5f, .28f, .68f, .28f, .62f, .65f);
            FlashImpact(center + Vector3.up * .6f, new Color(1f, .48f, .12f), 16f, 24f, .44f);
        }

        void PlayBlackHoleVfx(Vector3 center, float radius)
        {
            Color violet = energy[6];
            Color cyan = new Color(0.55f, 2.6f, 4.4f, 1f);
            StartRing(0, center, violet, radius, .25f, .26f, .52f, .35f);
            StartRing(1, center, cyan, .20f, radius * .65f, .16f, .44f, .55f);
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.094f + elapsed;
                SetJaggedArc(k, center + new Vector3(Mathf.Cos(a) * radius * .75f, .6f, Mathf.Sin(a) * radius * .75f), center + Vector3.up * .4f, violet, .11f, .42f, .38f);
            }
            EmitBurstOrbs(center + Vector3.up * .35f, cyan * .85f, 22, 4.5f, 9.5f, .18f, .42f, .25f, .52f, radius * .65f, inward: true);
            FlashImpact(center + Vector3.up * .5f, lightColors[6], 13f, 20f, .42f);
        }

        void PlayGadgetSplashVfx(Vector3 center, bool acid, float radius)
        {
            Color col = acid ? new Color(1.05f, 3.9f, 0.25f, 1f) : new Color(0.35f, 2.9f, 4.5f, 1f);
            Color lCol = acid ? new Color(0.45f, 1.0f, 0.16f) : new Color(0.30f, 0.85f, 1.0f);
            StartRing(0, center, col, .25f, radius, .20f, .44f, .24f);
            StartRing(1, center, col * .75f, .15f, radius * 0.64f, .12f, .34f, .55f);
            EmitSparksEx(center + Vector3.up * .3f, col, 20, Vector3.up * .8f, 3.2f, 8.5f, .055f, .12f, .24f, .55f, .6f);
            EmitBurstOrbs(center + Vector3.up * .3f, col * .75f, 16, 1.5f, 5.2f, .22f, .52f, .28f, .64f, .75f);
            FlashImpact(center + Vector3.up * .4f, lCol, 10.5f, 16f, .34f);
        }

        void Orbital(Vector3 center)
        {
            AddTrauma(.82f);
            orbitalTarget = center;
            Color coreGold = new Color(4.8f, 4.0f, 1.8f, 1f);
            Color outerGold = new Color(4.2f, 2.3f, 0.25f, 1f);
            StartLine(4, coreGold, outerGold, 1.15f, 1.85f, 1.15f, OrbitalPts);
            StartLine(5, outerGold, new Color(0.55f, 3.2f, 4.5f, 1f), .45f, .70f, 1.15f, HelixPts);
            UpdateOrbitalPositions(0f);
            StartRing(0, center, coreGold, .45f, 8.2f, .34f, .68f, .30f);
            StartRing(1, center, outerGold, .25f, 5.8f, .22f, .54f, .78f);
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.094f + elapsed;
                SetJaggedArc(k, center + Vector3.up * 16f, center + new Vector3(Mathf.Cos(a) * 4.5f, .25f, Mathf.Sin(a) * 4.5f), coreGold, .18f, 1.2f, .55f);
            }
            EmitSparksEx(center + Vector3.up * .4f, coreGold, 44, Vector3.up * 1.3f, 6.5f, 16.5f, .075f, .16f, .32f, .78f, .95f);
            EmitBurstOrbs(center + Vector3.up * .6f, outerGold * .85f, 26, 2.5f, 8.5f, .32f, .78f, .32f, .76f, 1.2f);
            FlashImpact(center + Vector3.up * 1.5f, lightColors[7], 18f, 30f, .65f);
            Sound(sfxC4Explode);
        }

        void UpdateOrbitalPositions(float progress)
        {
            var core = beams[4];
            var helix = beams[5];
            float shrink = 1f - progress * .45f;
            for (int i = 0; i < OrbitalPts; i++)
            {
                float u = i / (float)(OrbitalPts - 1);
                core.SetPosition(i, orbitalTarget + Vector3.up * (85f * (1f - u)));
            }
            float spin = elapsed * 14f;
            for (int i = 0; i < HelixPts; i++)
            {
                float u = i / (float)(HelixPts - 1);
                float h = 85f * (1f - u);
                float ang = spin + u * 22f;
                float r = (1.6f + u * 1.4f) * shrink;
                helix.SetPosition(i, orbitalTarget + new Vector3(Mathf.Cos(ang) * r, h, Mathf.Sin(ang) * r));
            }
        }

        void UpdateAnimatedBeam(float progress)
        {
            var main = beams[0];
            var accent = beams[1];
            switch (beamAnim)
            {
                case BeamAnimKind.HammerArc:
                {
                    float sweep = Mathf.Clamp01(progress * 1.35f);
                    float startAng = -1.25f * fxAnimDir;
                    float endAng = Mathf.Lerp(startAng + .35f * fxAnimDir, 1.25f * fxAnimDir, sweep);
                    float r = fxAnimParam;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = i / (float)(MainPts - 1);
                        float ang = Mathf.Lerp(startAng, endAng, u);
                        Vector3 p = fxOrigin + fxRight * (Mathf.Sin(ang) * r) + fxUp * (Mathf.Cos(ang) * r * .46f - .16f) + fxForward * (Mathf.Cos(ang) * .42f);
                        main.SetPosition(i, p);
                        if (accent.enabled)
                            accent.SetPosition(i, p + fxForward * .08f + fxUp * .06f);
                    }
                    break;
                }
                case BeamAnimKind.FlameStream:
                {
                    Vector3 a = MuzzlePos(), b = fxTarget;
                    float t = elapsed * 24f;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = i / (float)(MainPts - 1);
                        float spread = u * u * .42f;
                        Vector3 p = Vector3.Lerp(a, b, u);
                        float w1 = Mathf.Sin(u * 13f - t) * spread;
                        float w2 = Mathf.Cos(u * 11f - t * 1.2f) * spread + u * .28f;
                        main.SetPosition(i, p + fxRight * (w1 * .65f) + fxUp * (w2 * .65f));
                        if (accent.enabled)
                            accent.SetPosition(i, p + fxRight * (-w1 * 1.15f) + fxUp * (w2 * 1.15f));
                    }
                    break;
                }
                case BeamAnimKind.SonicWave:
                {
                    float frontDist = Mathf.Lerp(1.2f, fxAnimParam, 1f - (1f - progress) * (1f - progress));
                    float halfW = .75f + frontDist * .44f;
                    float backDist = Mathf.Max(.9f, frontDist - 1.8f);
                    float halfW2 = .55f + backDist * .36f;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = (i / (float)(MainPts - 1)) * 2f - 1f;
                        float curve = (1f - u * u) * (.45f + frontDist * .09f);
                        main.SetPosition(i, fxOrigin + fxForward * (frontDist + curve) + fxRight * (u * halfW) + fxUp * (-.12f));
                        if (accent.enabled)
                        {
                            float curve2 = (1f - u * u) * (.35f + backDist * .07f);
                            accent.SetPosition(i, fxOrigin + fxForward * (backDist + curve2) + fxRight * (u * halfW2) + fxUp * (-.18f));
                        }
                    }
                    break;
                }
                case BeamAnimKind.PlasmaSweep:
                {
                    Vector3 a = MuzzlePos();
                    float sweepX = Mathf.Lerp(-3.6f, 3.6f, progress);
                    Vector3 tip = fxTarget + fxRight * sweepX;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = i / (float)(MainPts - 1);
                        float trail = (1f - u) * .55f;
                        Vector3 p = Vector3.Lerp(a, tip, u) - fxRight * (u * trail * 2.2f * (1f - progress));
                        main.SetPosition(i, p);
                        if (accent.enabled) accent.SetPosition(i, p + fxUp * (.04f * Mathf.Sin(u * 18f)));
                    }
                    break;
                }
                case BeamAnimKind.MagnetHelix:
                case BeamAnimKind.QuantumHelix:
                {
                    Vector3 a = MuzzlePos(), b = fxTarget;
                    bool quantum = beamAnim == BeamAnimKind.QuantumHelix;
                    float spin = elapsed * (quantum ? 28f : 18f);
                    float turns = quantum ? 18f : 13f;
                    float amp = quantum ? .19f : .34f;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = i / (float)(MainPts - 1);
                        float env = Mathf.Sin(u * Mathf.PI);
                        Vector3 p = Vector3.Lerp(a, b, u);
                        float ang = spin + u * turns;
                        Vector3 off = (fxRight * Mathf.Cos(ang) + fxUp * Mathf.Sin(ang)) * (amp * env);
                        main.SetPosition(i, quantum ? p : p + off * .55f);
                        if (accent.enabled) accent.SetPosition(i, p - off);
                    }
                    break;
                }
                case BeamAnimKind.MagnetVortex:
                {
                    Vector3 a = MuzzlePos(), b = fxTarget;
                    float spin = elapsed * 20f;
                    for (int i = 0; i < MainPts; i++)
                    {
                        float u = i / (float)(MainPts - 1);
                        float cone = u * (1.25f + u * .9f);
                        Vector3 p = Vector3.Lerp(a, b, u);
                        float ang1 = -spin + u * 11f;
                        float ang2 = ang1 + Mathf.PI;
                        main.SetPosition(i, p + (fxRight * Mathf.Cos(ang1) + fxUp * Mathf.Sin(ang1)) * cone);
                        if (accent.enabled)
                            accent.SetPosition(i, p + (fxRight * Mathf.Cos(ang2) + fxUp * Mathf.Sin(ang2)) * cone);
                    }
                    break;
                }
            }
        }

        void TickEffects(float dt)
        {
            for (int i = 0; i < BeamCount; i++)
            {
                if (!beams[i].enabled) continue;
                lineLife[i] -= dt;
                if (lineLife[i] <= 0f)
                {
                    beams[i].enabled = false;
                    if (i == 0) beamAnim = BeamAnimKind.None;
                    continue;
                }
                float remain = Mathf.Clamp01(lineLife[i] / Mathf.Max(.001f, lineMaxLife[i]));
                float alpha = remain * remain;
                Color sc = lineStartCol[i]; sc.a *= alpha;
                Color ec = lineEndCol[i]; ec.a *= alpha;
                beams[i].startColor = sc;
                beams[i].endColor = ec;
                float wScale = .35f + .65f * remain;
                beams[i].startWidth = lineBaseStartW[i] * wScale;
                beams[i].endWidth = lineBaseEndW[i] * wScale;
            }
            if (beams[0].enabled && beamAnim != BeamAnimKind.None)
            {
                float prog = 1f - Mathf.Clamp01(lineLife[0] / Mathf.Max(.001f, lineMaxLife[0]));
                UpdateAnimatedBeam(prog);
            }
            if (beams[2].enabled) UpdateRingPositions(0, 1f - Mathf.Clamp01(lineLife[2] / Mathf.Max(.001f, lineMaxLife[2])));
            if (beams[3].enabled) UpdateRingPositions(1, 1f - Mathf.Clamp01(lineLife[3] / Mathf.Max(.001f, lineMaxLife[3])));
            if (beams[4].enabled) UpdateOrbitalPositions(1f - Mathf.Clamp01(lineLife[4] / Mathf.Max(.001f, lineMaxLife[4])));

            if (muzzleLight && muzzleLight.enabled)
            {
                muzzleLightLife -= dt;
                if (muzzleLightLife <= 0f) muzzleLight.enabled = false;
                else muzzleLight.intensity = muzzleLightPeak * (muzzleLightLife / muzzleLightMax);
            }
            if (impactLight && impactLight.enabled)
            {
                impactLightLife -= dt;
                if (impactLightLife <= 0f) impactLight.enabled = false;
                else
                {
                    float r = impactLightLife / impactLightMax;
                    impactLight.intensity = impactLightPeak * r * r;
                }
            }
        }

        void CreateProxy(int kind)
        {
            var prefab = kind < 3 ? loosePickupPrefabs[kind] : kind == 3 ? compressedOrbPrefab :
                kind == 4 ? droneModelPrefab : c4ModelPrefab;
            var obj = Instantiate(prefab,transform,false);
            if (kind < 4)
            {
                obj.GetComponentsInChildren(true,renderScratch);
                foreach (var mesh in renderScratch) mesh.shadowCastingMode = ShadowCastingMode.Off;
            }
            else if (kind == 4)
            {
                var thruster = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                thruster.name = "Drone_ThrusterGlow";
                thrusters[pool[kind].Count] = thruster.transform;
                var tCol = thruster.GetComponent<Collider>();
                if (tCol) { tCol.enabled = false; Destroy(tCol); }
                thruster.transform.SetParent(obj.transform, false);
                thruster.transform.localPosition = new Vector3(0f, -0.18f, -0.18f);
                thruster.transform.localScale = new Vector3(0.22f, 0.12f, 0.22f);
                var tMr = thruster.GetComponent<MeshRenderer>();
                if (tMr)
                {
                    tMr.shadowCastingMode = ShadowCastingMode.Off;
                    tMr.receiveShadows = false;
                    if (weaponBeamMaterial) tMr.sharedMaterial = weaponBeamMaterial;
                }
            }
            Active(obj,false);
            pool[kind].Add(obj.transform);
        }
        void Proxy(int kind,Vector3 location,float yawDeg)
        {
            var list = pool[kind];
            int index = used[kind]++;
            if (index == list.Count) CreateProxy(kind);
            var obj = list[index];
            obj.SetPositionAndRotation(location, yawDeg != 0f ? Quaternion.Euler(0f, yawDeg, 0f) : Quaternion.identity);
            Active(obj.gameObject,true);
        }
        // Maintain only the closest 300 pickups. Build a max heap lazily when the cap is exceeded.
        void SiftPickup(int root, int count)
        {
            int index = proxyIndices[root];
            float distance = proxyDistance[root];
            for (int child = 2 * root + 1; child < count; child = 2 * root + 1)
            {
                if (child + 1 < count && proxyDistance[child + 1] > proxyDistance[child]) child++;
                if (proxyDistance[child] <= distance) break;
                proxyIndices[root] = proxyIndices[child];
                proxyDistance[root] = proxyDistance[child];
                root = child;
            }
            proxyIndices[root] = index;
            proxyDistance[root] = distance;
        }

        static void DroneLine(LineRenderer line, bool visible, Vector3 start, Vector3 end, float width, float taper)
        {
            if (line.enabled != visible) line.enabled = visible;
            if (!visible) return;
            line.startWidth = width;
            line.endWidth = width * taper;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        static readonly float[] PickupCenters = { .093f, .128f, .157f, .213f };

        void SyncViews()
        {
            Array.Copy(used,previousUsed,used.Length);
            Array.Clear(used,0,used.Length);
            int count = 0;
            bool heap = false;
            for (int i = 0; i < state.groundPiles.Count; i++)
            {
                var p = state.groundPiles[i];
                float d = Vec3.SqrDistance(state.playerPos, p.position);
                if (d > 65f * 65f) continue;
                if (count < ProxyLimit)
                {
                    proxyIndices[count] = i;
                    proxyDistance[count++] = d;
                    continue;
                }
                if (!heap)
                {
                    for (int k = count / 2 - 1; k >= 0; k--) SiftPickup(k, count);
                    heap = true;
                }
                if (d >= proxyDistance[0]) continue;
                proxyIndices[0] = i;
                proxyDistance[0] = d;
                SiftPickup(0, count);
            }

            // Bind only to pickups actually drawn, after player/vehicle/drone transfers.
            // A consumed pile or a same-frame transition to Returning leaves no stale line.
            int fleet = state.drones.Count;
            Array.Clear(tetherIds, 0, fleet);
            for (int i = 0; i < count; i++)
            {
                var p = state.groundPiles[proxyIndices[i]];
                float bob = .08f * Mathf.Sin(elapsed * 3.2f + p.pileId);
                float spin = (elapsed * 95f + p.pileId * 37f) % 360f;
                Vector3 pos = U(p.position) + Vector3.up * bob;
                Proxy(p.visualKind, pos, spin);
                for (int k = 0; k < fleet; k++)
                {
                    var drone = state.drones[k];
                    if (drone.targetPileId != p.pileId || drone.phase != DronePhase.Seeking ||
                        Vec3.SqrDistance(p.position, drone.position) > 14f * 14f) continue;
                    tetherIds[k] = p.pileId;
                    tetherEnds[k] = pos + Vector3.up * PickupCenters[p.visualKind];
                }
            }
            for (int i = 0; i < fleet; i++)
            {
                var d = state.drones[i];
                float phase = elapsed * 4.2f + d.droneId * 1.7f;
                float bob = .12f * Mathf.Sin(phase);
                float lift = d.phase == DronePhase.Idle ? 0f : 1.6f;
                droneLift[i] = Mathf.MoveTowards(droneLift[i], lift, Time.deltaTime * 7f);
                Vector3 dPos = U(d.position) + Vector3.up * (droneLift[i] + bob);
                // Core escort anchors repeat in pairs. Offset the second pair visually.
                float spacing = i >= 2 && d.phase == DronePhase.Idle ? 1.85f : 0f;
                droneSpacing[i] = Mathf.MoveTowards(droneSpacing[i], spacing, Time.deltaTime * 6f);
                dPos.z -= droneSpacing[i];
                Proxy(4, dPos, droneYaw[i]);
                float fill = Mathf.Clamp01((float)d.cargo.TotalRawCount / Phase3DroneService.DroneCargoCapacity);
                float glow = .20f + fill * .10f + .018f * Mathf.Sin(phase * 1.6f);
                thrusters[i].localScale = new Vector3(glow, glow * .6f, glow);

                bool flying = !titleOpen && !shop && !paused && !draft;
                Vector3 exhaust = thrusters[i].position;
                Vector3 wake = Vector3.ClampMagnitude((U(d.position) - dronePrevious[i]) *
                    (.024f / Mathf.Max(.001f, Time.deltaTime)), .72f);
                DroneLine(droneTrails[i], flying, exhaust, exhaust - Vector3.up * (glow + .09f) - wake, glow * .58f, .12f);
                bool allow = driving < 0 && !recalled && flying && d.phase != DronePhase.Returning;
                if (d.phase == DronePhase.Returning) droneAssistActive[i] = false;
                float wave = Mathf.Sin(elapsed * 8f + i * 1.7f);
                Vector3 muzzle = dPos + pool[4][i].forward * .32f + Vector3.up * .10f;
                DroneLine(droneAssistBeams[i], allow && droneAssistActive[i], muzzle, assistEnd, .042f + .005f * wave, .65f);
                DroneLine(droneTetherBeams[i], allow && tetherIds[i] > 0, dPos - Vector3.up * .10f,
                    tetherEnds[i], .030f + .003f * wave, 1.55f);
            }
            for (int i = state.drones.Count; i < Phase3Catalog.MaxDrones; i++)
            {
                if (droneAssistBeams[i] && droneAssistBeams[i].enabled) droneAssistBeams[i].enabled = false;
                if (droneTetherBeams[i] && droneTetherBeams[i].enabled) droneTetherBeams[i].enabled = false;
                if (droneTrails[i] && droneTrails[i].enabled) droneTrails[i].enabled = false;
            }
            foreach (var c in state.activeC4s) Proxy(5,U(c.fallbackPosition), 0f);
            for (int k = 0; k < used.Length; k++)
                for (int i = used[k]; i < previousUsed[k]; i++)
                    Active(pool[k][i].gameObject,false);
        }

        // Minimum remaining surplus across every future hardness gate. Never count T6
        // proceeds, a prospective bonus, or the same piece in both a part and a stock.
        readonly long[] remainingValue = new long[8];
        long OptionalBudget()
        {
            long liquid = Money.wallet + Money.bag.TotalBaseValue;
            foreach (var v in state.vehicles) liquid += v.cargo.TotalBaseValue;
            foreach (var d in state.drones) liquid += d.cargo.TotalBaseValue;
            foreach (var p in state.groundPiles) liquid += p.stock.TotalBaseValue;
            return state.OptionalBudget(liquid,remainingValue);
        }

        // Input routing is mutually exclusive. Closing a panel never swings a tool.
        void SetCursor()
        {
            bool open = titleOpen || shop || paused || draft;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;
            Active(titlePanel,titleOpen);
            Active(saveWarning.gameObject,readOnly && !titleOpen);
            Active(shopPanel,shop);
            Active(replayVictory.transform.parent.gameObject, state.victory);
            Active(pausePanel,paused);
            Active(draftPanel,draft);
            Active(hud,!open);
            if (open) { ResetImpact(); SawSound(false); ClearAllVfx(); charge = 0; }
            suppressFire = true;
        }
        void UpdateDraft()
        {
            if (Perks.pendingCount <= 0)
            {
                if (draft) { draft = false; SetCursor(); }
                return;
            }
            draft = true;
            shop = paused = false;
            draftTitle.text = "改装许可   /   " + (Perks.draftsCompleted+1) + "  ·  15      选择一项";
            for (int i = 0; i < 3; i++)
                cards[i].text = "0" + (i+1) + "     " + Phase3PerkState.PerkNames[Perks.currentChoices[i]];
            Sound(sfxPerkAppear);
            SetCursor();
            Changed(true);
        }
        void CancelConfirmation()
        {
            confirmNew = false;
            newButton.text = readOnly ? "开始新游戏（只读试玩）" : "开始新游戏";
        }
        void ShowControls(bool show)
        {
            Active(controlsPanel,show);
            titleCard.anchoredPosition = new Vector2(show ? -338 : 0,0);
            controlsButton.text = show ? "收起操作指南" : "操作指南";
        }
        bool Pressed(Text button, Color normal)
        {
            bool over = Hover(button);
            button.color = over ? Gold : normal;
            if (!over || !Input.GetMouseButtonDown(0)) return false;
            Sound(sfxUiClick);
            return true;
        }
        const string QualityPreference = "ScrapBreaker.Phase3.Quality";
        static readonly string[] QualityNames = { "高","均衡","流畅" };
        static readonly string[] QualityLabels = { "画质：高","画质：均衡","画质：流畅" };
        int quality, sampleFrames;
        float sampleSeconds;
        Text titleQuality, pauseQuality, perfText;
        GameObject perfPanel;
        UniversalRenderPipelineAsset pipeline;
        float oldDistance, oldPipelineDistance, oldBias;
        int oldMSAA, oldPipelineMSAA;

        void InitQuality()
        {
            oldBias = QualitySettings.lodBias;
            oldDistance = QualitySettings.shadowDistance;
            oldMSAA = QualitySettings.antiAliasing;
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline)
            {
                oldPipelineDistance = pipeline.shadowDistance;
                oldPipelineMSAA = pipeline.msaaSampleCount;
            }
            quality = Mathf.Clamp(PlayerPrefs.GetInt(QualityPreference,1),0,2);
            ApplyQuality();
        }

        void ApplyQuality()
        {
            bool high = quality == 0, low = quality == 2;
            // All alive scrap across the full 390m x 390m map always stays visible via near ActiveView + far DrawMeshInstanced LOD2;
            // ActiveViewRadius (64/56/50m) > LeadRadius (46m) > CollisionRadius (42m) and > 42m LOD2 transition!
            activeViewRadius = high ? 64f : low ? 50f : 56f;
            castRadius = high ? 32 : low ? 14 : 22;
            QualitySettings.lodBias = high ? 1.25f : low ? .72f : 1.0f;
            QualitySettings.shadowDistance = high ? 68 : low ? 34 : 52;
            QualitySettings.antiAliasing = low ? 0 : 2;
            if (pipeline)
            {
                pipeline.shadowDistance = QualitySettings.shadowDistance;
                pipeline.msaaSampleCount = low ? 1 : 2;
            }
            var data = eye.GetUniversalAdditionalCameraData();
            data.antialiasing = low ? AntialiasingMode.FastApproximateAntialiasing :
                AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.Medium;
            if (ready) UpdateChunks(streamFocus,true);
        }

        void RestoreQuality()
        {
            if (!ready) return;
            QualitySettings.lodBias = oldBias;
            QualitySettings.shadowDistance = oldDistance;
            QualitySettings.antiAliasing = oldMSAA;
            if (!pipeline) return;
            pipeline.shadowDistance = oldPipelineDistance;
            pipeline.msaaSampleCount = oldPipelineMSAA;
        }

        int VisibleParts()
        {
            return visibleCount + (farField != null ? farField.TotalInstancedCount : 0);
        }

        void MonitorFrames()
        {
            if (Input.GetKeyDown(KeyCode.F3))
            {
                Active(perfPanel,!perfPanel.activeSelf);
                sampleFrames = 0;
                sampleSeconds = 0;
            }
            if (!perfPanel.activeSelf) return;
            sampleFrames++;
            sampleSeconds += Time.unscaledDeltaTime;
            if (sampleSeconds < .25f) return;
            perfText.text = string.Format("{0:0} FPS | {1:0.0} ms | 可见 {2} (近{3}) | 阴影 {4} | {5}",
                sampleFrames/sampleSeconds,1000*sampleSeconds/sampleFrames,VisibleParts(),visibleCount,shadowCount,QualityNames[quality]);
            sampleFrames = 0;
            sampleSeconds = 0;
        }

        bool SettingsInput(Text volume, Text impact, Text qualityButton)
        {
            if (Pressed(volume,Ice))
            {
                volumeIndex = (volumeIndex+1)%Volumes.Length;
                AudioListener.volume = Volumes[volumeIndex];
                titleVolume.text = pauseVolume.text = VolumeLabels[volumeIndex];
                PlayerPrefs.SetInt(VolumePreference,volumeIndex);
            }
            else if (Pressed(qualityButton,Ice))
            {
                quality = (quality+1)%QualityNames.Length;
                ApplyQuality();
                titleQuality.text = pauseQuality.text = QualityLabels[quality];
                PlayerPrefs.SetInt(QualityPreference,quality);
            }
            else if (Pressed(impact,Ice))
            {
                impactEnabled = !impactEnabled;
                ResetImpact();
                titleImpact.text = pauseImpact.text = ImpactLabel;
                PlayerPrefs.SetInt(ImpactPreference,impactEnabled ? 1 : 0);
            }
            else return false;
            PlayerPrefs.Save();
            return true;
        }
        void TitleInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelConfirmation();
                ShowControls(false);
                return;
            }
            if (hasExistingSave && Pressed(continueButton,Mint)) EnterGame();
            else if (Pressed(newButton,confirmNew ? Gold : hasExistingSave ? Ice : Mint)) StartNewGame();
            else if (Pressed(controlsButton,Cyan))
            {
                CancelConfirmation();
                ShowControls(!controlsPanel.activeSelf);
            }
            else if (SettingsInput(titleVolume,titleImpact,titleQuality)) CancelConfirmation();
            else if (Pressed(titleQuit,Ice)) QuitGame();
            else if (confirmNew && Input.GetMouseButtonDown(0)) CancelConfirmation();
        }
        void QuitGame()
        {
            if (!FlushSync(true)) return;
            quitSaved = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        void MenuInput()
        {
            bool click = Input.GetMouseButtonDown(0);
            if (paused)
            {
                if (SettingsInput(pauseVolume,pauseImpact,pauseQuality)) return;
                if (state.victory && Pressed(replayVictory,Gold)) { BeginVictory(); return; }
                if (Pressed(returnButton,Cyan))
                {
                    if (FlushSync(true)) OpenTitle();
                }
                else if (Pressed(quitButton,Mint)) QuitGame();
                return;
            }
            if (draft)
            {
                for (int i = 0; i < 3; i++)
                {
                    bool hoverCard = Hover(cards[i]);
                    cards[i].color = hoverCard ? Gold : Ice;
                    if (!Input.GetKeyDown(KeyCode.Alpha1+i) && !(click && hoverCard)) continue;
                    int perk = Perks.currentChoices[i];
                    if (!Perks.Choose(i)) return;
                    if (perk == 3)
                        for (int k = 0; k < state.vehicles.Count; k++)
                            state.vehicles[k].ApplyCargoCapacityBonus(true);
                    if (perk == 17) clock.sprintArmed = true;
                    Sound(sfxPerkSelect);
                    Changed(true);
                    UpdateDraft();
                    return;
                }
            }
            else if (shop)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    bool over = Hover(entries[i]);
                    entries[i].color = over ? Gold : prices[i] < 0 ? Dim : Ice;
                    if (over && click) { Purchase(i); RefreshShop(); return; }
                }
            }
        }
        static bool Hover(Text text) => RectTransformUtility.RectangleContainsScreenPoint(text.rectTransform,Input.mousePosition);
        void Entry(int i,string title,long price)
        {
            prices[i] = price;
            entries[i].text = title + (price > 0 ? "   $" + price.ToString("N0") : price < 0 ? "   /  已满" : "");
        }
        void RefreshShop()
        {
            int n = Money.highestToolLevel;
            int b = Money.bagTier+1, m = Money.magnetTier+1, s = Money.sortingTier+1, d = Money.ownedDrones;
            long price = Phase3Catalog.GetNextMilestoneToolPrice(n);
            shopTitle.text = "回收终端     /     $" + Money.wallet.ToString("N0") + "       可选预算  $" +
                OptionalBudget().ToString("N0") + (n < 8 ? "       下档还差  $" + Math.Max(0,price-Money.wallet).ToString("N0") : "       工具齐备");
            recommendation.text = Phase3Catalog.GetRecommendedZoneHint(n);
            Entry(0,n < 8 ? "Lv."+(n+1)+"  "+Phase3Catalog.Tools[n].name : "全部工具",n < 8 ? price : -1);
            Entry(1,b < 7 ? "背包   →   "+Phase3Catalog.BagCapacities[b]+" 格" : "背包",b < 7 ? Phase3Catalog.BagPrices[b] : -1);
            Entry(2,m < 5 ? "磁铁   →   "+Phase3Catalog.MagnetRadii[m]+" m" : "磁铁",m < 5 ? Phase3Catalog.MagnetPrices[m] : -1);
            Entry(3,s < 4 ? "精密分拣   →   "+Phase3Catalog.SortingPercents[s]+"%" : "精密分拣",s < 4 ? Phase3Catalog.SortingPrices[s] : -1);
            Entry(4,"搬运无人机   "+d+"/4",d < 4 ? Phase3Catalog.DronePrices[d] : -1);
            for (int i = 0; i < 4; i++)
                Entry(5+i,Phase2ShopDefs.GadgetLabels[i]+"   "+Money.gadgetCounts[i]+"/"+Phase3Catalog.MaxCarryPerConsumable,
                    Money.gadgetCounts[i] < Phase3Catalog.MaxCarryPerConsumable ? Phase2ShopDefs.GadgetPrices[i] : -1);
            for (int i = 0; i < 3; i++)
            {
                var v = state.vehicles[i];
                int k = 9+i*3;
                Entry(k,v.Spec.name + (v.owned ? "   ·   召回" : "   ·   购入"),v.owned ? 0 : v.Spec.price);
                if (v.owned && v.cargoTier < 2)
                {
                    int nextCap = v.Spec.cargoCapacities[v.cargoTier+1];
                    if (Perks.HasVehicleCargoBonus) nextCap = (nextCap * 120) / 100;
                    Entry(k+1,"车斗   →   "+nextCap+" 格",v.Spec.cargoUpgradePrices[v.cargoTier+1]);
                }
                else Entry(k+1,v.owned ? "车斗扩容" : "待购车辆",v.owned ? -1 : 0);
                Entry(k+2,v.owned ? "背包 → 车斗    "+v.cargo.UsedSlots+"/"+v.cargo.capacitySlots : "装车服务未启用",0);
            }
        }
        void Purchase(int i)
        {
            if (prices[i] < 0) return;
            if (prices[i] > Money.wallet) { Banner("资金不足 · 还差 $" + (prices[i]-Money.wallet).ToString("N0")); return; }
            if (i != 0 && prices[i] > OptionalBudget()) { Banner("已预留主线工具资金 · 请先回收更多零件"); return; }
            bool ok;
            switch (i)
            {
                case 0:
                    ok = Money.BuyNextTool();
                    if (ok) Equip(Money.highestToolLevel-1);
                    break;
                case 1: ok = Money.BuyBagUpgrade(); break;
                case 2: ok = Money.BuyMagnetUpgrade(); break;
                case 3: ok = Money.BuySortingUpgrade(); break;
                case 4: ok = Money.BuyDrone(state.drones,Hub,ref state.nextDroneId); break;
                case 5: case 6: case 7: case 8: ok = Money.BuyGadget((Phase2Gadget)(i-5)); break;
                default:
                    int index = (i-9)/3;
                    var v = state.vehicles[index];
                    if ((i-9)%3 == 0)
                    {
                        if (v.owned) { Recall(index); return; }
                        if (Obstructed(index,U(garages[index]),Quaternion.identity)) { Banner("车位被占用"); return; }
                        ok = Money.BuyVehicle(v);
                        if (ok)
                        {
                            v.ApplyCargoCapacityBonus(Perks.HasVehicleCargoBonus);
                            vehicleTransforms[index].SetPositionAndRotation(U(v.position),Quaternion.Euler(0,v.yawDegrees,0));
                            Active(vehicleTransforms[index].gameObject,true);
                        }
                    }
                    else if (!v.owned) { Banner("请先购入车辆"); return; }
                    else if ((i-9)%3 == 1) ok = Money.BuyVehicleCargoUpgrade(v,Perks.HasVehicleCargoBonus);
                    else
                    {
                        if (Vec3.Distance(v.position,Hub) > 28) { Banner("请先将车辆召回车库"); return; }
                        LoadBed(index);
                        return;
                    }
                    break;
            }
            if (ok) { Sound(sfxUiClick); Changed(true); Banner("购买成功"); }
        }

        // Retained HUD. No IMGUI layout, scene searches or string formatting on idle frames.
        static readonly Color Ink = new Color(.025f,.055f,.09f,.76f), Steel = new Color(.075f,.14f,.20f,.92f),
            Ice = new Color(.85f,.96f,1), Cyan = new Color(.13f,.91f,1), Gold = new Color(1,.73f,.22f),
            Dim = new Color(.46f,.63f,.72f), Mint = new Color(.23f,1,.68f);
        static readonly string[] Directions = {"↑","↗","→","↘","↓","↙","←","↖"};
        static readonly string[] SlotNames = {"手锤","圆锯","气动","热熔","声波","等离子","磁力","量子"};
        readonly Text[] slots = new Text[8], entries = new Text[18], cards = new Text[3], markers = new Text[16];
        readonly long[] prices = new long[18];
        readonly Vector3[] scans = new Vector3[16];
        readonly string[] distances = new string[560];
        readonly string[] seconds = new string[26];
        readonly string[] locks = new string[9];
        readonly string[] droneLabels = new string[4 * (Phase3Catalog.MaxDrones + 1)];
        readonly string[] droneLoads = new string[Phase3Catalog.MaxDrones * Phase3DroneService.DroneCargoCapacity + 1];
        Text droneLoad;
        int lastDriver = -2;
        Font font;
        GameObject hud, shopPanel, draftPanel, pausePanel, targetBox;
        Text location, progress, boss, arrow, meters, wallet, bag, cargo, drones, gadget, title, cooldown, feedback,
            label, requirement, hint, shopTitle, recommendation, draftTitle, saveWarning;
        Image clearBar, bagBar, heatBar, targetBar, dot;
        int scanCount, lastUsed = -1, lastCap, lastCargo = -1, lastVehicle = -2, lastCapacity,
            lastDrones = -1, lastDroneStatusKey = -1, lastGadget = -1, lastCompleted = -1, lastLevel = -1, lastTool = -1;
        long lastCash = -1;
        const string ImpactPreference = "ScrapBreaker.Phase3.Impact";
        bool impactEnabled;
        string ImpactLabel => impactEnabled ? "震动与顿帧：开" : "震动与顿帧：关";
        const string VolumePreference = "ScrapBreaker.Phase3.Volume";
        static readonly float[] Volumes = {1f,.7f,.4f,0};
        static readonly string[] VolumeLabels = {"主音量：100%","主音量：70%","主音量：40%","主音量：静音"};
        int volumeIndex;
        GameObject titlePanel, controlsPanel, firstSteps;
        RectTransform titleCard, titleButtons;
        Text continueButton, newButton, controlsButton, titleVolume, titleImpact, titleQuit, titleStatus;
        Text pauseVolume, pauseImpact, returnButton, quitButton;

        // Overlay coordinates are in HUD units, independent of the display's aspect ratio.
        // Keep animation state outside the snapshot and leave the run's RNG untouched.
        struct Popup
        {
            public Text text;
            public CanvasGroup group;
            public Vector2 origin;
            public float life, drift;
        }
        const float PopupLife = .82f, ComboWindow = 3.5f;
        readonly Popup[] popups = new Popup[12];
        readonly string[] pieceLabels = new string[129];
        string[] comboLabels;
        Text comboLabel;
        CanvasGroup comboGroup;
        RectTransform hudRect;
        int popupCursor, pendingPickup, streak;
        float nextPickupText, nextWeakText, comboTime, nextComboSound;

        void InitFeedback(Transform ui)
        {
            hudRect = (RectTransform)ui;
            for (int i = 1; i < pieceLabels.Length; i++) pieceLabels[i] = "+" + i + " 件";
            // Most chains are short. Avoid allocating one formatted string per world part on startup.
            comboLabels = new string[257];
            for (int i = 2; i < comboLabels.Length; i++) comboLabels[i] = "连拆 ×" + i;
            for (int i = 0; i < popups.Length; i++)
            {
                Text t = Caption(ui,0,0,280,23,Ice);
                t.fontStyle = FontStyle.Bold;
                popups[i].text = t;
                popups[i].group = t.gameObject.AddComponent<CanvasGroup>();
                popups[i].group.alpha = 0;
            }
            var badge = Box(ui,0,132,160,42,Ink).transform;
            Box(badge,-78,0,4,42,Gold);
            comboLabel = Caption(badge,0,0,156,24,Gold);
            comboGroup = badge.gameObject.AddComponent<CanvasGroup>();
            comboGroup.alpha = 0;
        }

        string Pieces(int count) => count < pieceLabels.Length ? pieceLabels[count] : "+" + count + " 件";

        void FloatAt(Vector3 world,string message,Color tint,int side)
        {
            Vector3 screen = eye.WorldToScreenPoint(world);
            if (screen.z <= 0 || !eye.pixelRect.Contains(screen) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(hudRect,screen,null,out Vector2 local)) return;
            // Keep the reticle clear, including simultaneous weak-point and breakup feedback.
            local.x = Mathf.Clamp(local.x + side*79,-615,615);
            local.y = Mathf.Clamp(local.y + 29,-210,230);
            FloatText(local,message,tint);
        }

        void FloatText(Vector2 origin,string message,Color tint)
        {
            ref Popup p = ref popups[popupCursor];
            p.drift = (popupCursor%3 - 1)*17;
            p.origin = origin;
            p.life = PopupLife;
            p.text.text = message;
            p.text.color = tint;
            p.text.rectTransform.anchoredPosition = origin;
            p.group.alpha = 1;
            popupCursor = (popupCursor+1)%popups.Length;
        }

        void RegisterBreaks(int broken)
        {
            streak = (comboTime > 0 ? streak : 0) + broken;
            comboTime = ComboWindow;
            if (streak < 2) return;
            comboLabel.text = streak < comboLabels.Length ? comboLabels[streak] : "连拆 ×" + streak;
            comboGroup.alpha = 1;
            if (now < nextComboSound || !sfxSellTick) return;
            nextComboSound = now+.12f;
            comboAudio.pitch = 1.02f + Mathf.Min(streak-2,8)*.03f;
            comboAudio.clip = sfxSellTick;
            comboAudio.volume = .32f;
            comboAudio.Play();
        }

        void TickFeedback(float dt)
        {
            // Coalesce dense pickup streams, including the final partial batch after leaving a vein.
            if (pendingPickup > 0 && now >= nextPickupText)
            {
                FloatText(new Vector2(-720,-392),Pieces(pendingPickup),Mint);
                pendingPickup = 0;
                nextPickupText = now+.18f;
            }
            for (int i = 0; i < popups.Length; i++)
            {
                ref Popup p = ref popups[i];
                if (p.life <= 0) continue;
                p.life = Mathf.Max(0,p.life-dt);
                float remaining = p.life/PopupLife;
                float rise = 1-remaining*remaining;
                p.text.rectTransform.anchoredPosition = p.origin + new Vector2(p.drift,61)*rise;
                p.group.alpha = Mathf.SmoothStep(0,1,remaining*1.9f);
            }
            if (comboTime <= 0) return;
            comboTime = Mathf.Max(0,comboTime-dt);
            if (streak < 2) return;
            const float bounce = .24f;
            if (comboTime + dt >= ComboWindow - bounce)
            {
                float t = Mathf.Clamp01((ComboWindow-comboTime)/bounce);
                float scale = 1 + .19f*(1-t)*(1-t)*Mathf.Cos(t*6.28f);
                comboGroup.transform.localScale = Vector3.one*scale;
            }
            if (comboTime < .32f) comboGroup.alpha = comboTime/.32f;
        }

        internal static RectTransform Element(Transform parent,string name,float x,float y,float w,float h)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = new Vector2(x,y);
            return rect;
        }
        internal static Image Box(Transform parent,float x,float y,float w,float h,Color color)
        {
            var image = Element(parent,"Panel",x,y,w,h).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }
        internal Text Caption(Transform parent,float x,float y,float width,int size,Color tint,string text = "",float height = 34)
        {
            Text t = Element(parent,"Label",x,y,width,height).gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = tint;
            t.raycastTarget = false;
            t.text = text;
            return t;
        }
        static Image Gauge(Transform parent,float x,float y,float w,Color tint)
        {
            var bar = Box(parent,x,y,w,5,Steel);
            var fill = Box(bar.transform,-w*.5f,0,w,5,tint);
            fill.rectTransform.pivot = new Vector2(0,.5f);
            return fill;
        }
        static void Fill(Image bar,float ratio)
        {
            var scale = new Vector3(Mathf.Clamp01(ratio),1,1);
            if (bar.rectTransform.localScale != scale) bar.rectTransform.localScale = scale;
        }
        Text MenuButton(Transform parent, float y, string caption, Color tint)
        {
            var row = Box(parent,0,y,520,56,Steel);
            Box(row.transform,-258,0,4,56,tint);
            return Caption(row.transform,0,0,520,22,tint,caption,56);
        }
        void InitMenus(Transform root)
        {
            impactEnabled = PlayerPrefs.GetInt(ImpactPreference,1) != 0;
            volumeIndex = Mathf.Clamp(PlayerPrefs.GetInt(VolumePreference,0),0,Volumes.Length-1);
            AudioListener.volume = Volumes[volumeIndex];
            var panel = new Color(.02f,.047f,.078f,.98f);
            titlePanel = Element(root,"Title",0,0,1920,1080).gameObject;
            titleCard = Box(titlePanel.transform,0,0,688,758,panel).rectTransform;
            Box(titleCard,0,377,688,4,Cyan);
            Caption(titleCard,0,288,670,64,Ice,"SCRAP BREAKER",96).fontStyle = FontStyle.Bold;
            Caption(titleCard,0,214,630,27,Cyan,"废墟拆解者  ·  v1.1",48);
            Box(titleCard,0,169,520,2,Steel);
            titleButtons = Element(titleCard,"Actions",0,0,520,640);
            continueButton = MenuButton(titleButtons,121,"",Mint);
            newButton = MenuButton(titleButtons,51,"开始新游戏",Mint);
            controlsButton = MenuButton(titleButtons,-19,"操作指南",Cyan);
            titleVolume = MenuButton(titleButtons,-89,VolumeLabels[volumeIndex],Ice);
            titleQuality = MenuButton(titleButtons,-159,QualityLabels[quality],Ice);
            titleImpact = MenuButton(titleButtons,-229,ImpactLabel,Ice);
            titleQuit = MenuButton(titleButtons,-299,"退出游戏",Ice);
            titleStatus = Caption(titleCard,0,-351,670,18,Gold);

            controlsPanel = Box(titlePanel.transform,364,0,636,758,panel).gameObject;
            var guide = controlsPanel.transform;
            Box(guide,0,377,636,4,Mint);
            Caption(guide,0,310,600,30,Mint,"操作指南",52);
            string[] keys = {"WASD   /   Shift","Space","左键   /   右键","1–8   /   滚轮","Q   /   G","V","F",
                "E   /   Shift + E","C   /   R","F3","F5","Esc","Alt + Enter"};
            string[] actions = {"移动或驾驶   /   加速","跳跃，驾驶时制动","拆解   /   工具技能","切换已解锁的工具",
                "切换道具   /   使用道具","扫描 45 米内的稀土","步行到回收站打开商店","上下车   /   背包装车",
                "机甲压缩   /   驾驶时召回载具","显示或隐藏性能监视","保存进度","暂停或恢复游戏","切换全屏或窗口"};
            for (int i = 0; i < keys.Length; i++)
            {
                float y = 244-i*46;
                Box(guide,0,y+22,550,1,Steel);
                Caption(guide,-175,y,196,20,Cyan,keys[i]).alignment = TextAnchor.MiddleLeft;
                Caption(guide,104,y,348,20,Ice,actions[i]).alignment = TextAnchor.MiddleLeft;
            }

            pausePanel = Box(root,0,0,728,642,panel).gameObject;
            var pause = pausePanel.transform;
            Box(pause,0,319,728,4,Cyan);
            Caption(pause,0,266,700,29,Cyan,"作业暂停",48);
            Caption(pause,0,215,704,18,Ice,"1–8 或滚轮切换工具   ·   Q 切换道具   ·   G 使用   ·   V 扫描");
            pauseVolume = MenuButton(pause,155,VolumeLabels[volumeIndex],Ice);
            pauseQuality = MenuButton(pause,86,QualityLabels[quality],Ice);
            pauseImpact = MenuButton(pause,17,ImpactLabel,Ice);
            returnButton = MenuButton(pause,-52,"返回主菜单",Cyan);
            quitButton = MenuButton(pause,-121,readOnly ? "退出只读试玩" : "保存并退出游戏",Mint);
            replayVictory = MenuButton(pause,-190,"重播通关CG",Gold);
            Caption(pause,0,-268,700,19,Dim,readOnly ? "只读试玩    /    ESC 恢复作业" : "F3 性能监视    /    F5 保存进度    /    ESC 恢复作业");

            perfPanel = Box(root,736,506,418,42,Ink).gameObject;
            perfText = Caption(perfPanel.transform,0,0,414,15,Mint);
            perfPanel.SetActive(false);
        }
        void InitUI()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] {"Microsoft YaHei","SimHei","Noto Sans CJK SC","Arial"},20);
            var canvas = new GameObject("Operator HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.transform.SetParent(transform,false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scale = canvas.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1920,1080);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = canvas.transform;
            hud = Element(root,"Telemetry",0,0,1920,1080).gameObject;
            var ui = hud.transform;
            firstSteps = Box(ui,0,423,1190,58,Ink).gameObject;
            Box(firstSteps.transform,-593,0,4,58,Mint);
            Caption(firstSteps.transform,0,0,1170,21,Ice,
                "① 走近废料堆左键拆解  →  ② 满包回身后绿色回收站自动卖货  →  ③ 按 F 打开商店升级圆锯与载具",52);
            for (int i = 0; i < distances.Length; i++) distances[i] = i+" m";
            for (int i = 0; i < seconds.Length; i++) seconds[i] = i == 0 ? "就绪" : i+" s";
            for (int i = 1; i <= 8; i++) locks[i] = "需要 Lv."+i+"   "+Phase3Catalog.Tools[i-1].name;
            var top = Box(ui,0,506,1040,42,Ink).transform;
            Box(top,-518,0,3,42,Cyan);
            location = Caption(top,-386,0,248,16,Cyan);
            progress = Caption(top,-144,5,214,14,Ice);
            clearBar = Gauge(top,-144,-11,188,Mint);
            Caption(top,22,0,82,13,Dim,"主信标");
            arrow = Caption(top,74,0,30,19,Mint);
            meters = Caption(top,126,0,72,15,Ice);
            boss = Caption(top,352,0,320,15,Gold);
            var left = Box(ui,-772,-476,324,92,Ink).transform;
            Box(left,-160,0,3,92,Mint);
            wallet = Caption(left,-76,29,162,21,Mint);
            drones = Caption(left,63,29,112,13,Dim);
            droneLoad = Caption(left,138,29,40,12,Ice);
            string[] modes = { "待命", "采集", "协助", "返航" };
            for (int n = 0; n <= Phase3Catalog.MaxDrones; n++)
                for (int m = 0; m < modes.Length; m++)
                    droneLabels[n * 4 + m] = n == 0 ? "无人机 0/4" : "无人机 " + n + "/4 · " + modes[m];
            for (int n = 0; n < droneLoads.Length; n++) droneLoads[n] = n == 0 ? "" : n + "件";
            bag = Caption(left,0,3,300,14,Ice);
            bagBar = Gauge(left,0,-10,292,Mint);
            cargo = Caption(left,0,-29,306,13,Gold);
            var rail = Box(ui,710,-476,448,92,Ink).transform;
            for (int i = 0; i < 8; i++)
                slots[i] = Caption(rail,(i-3.5f)*54,29,54,12,Dim,(i+1)+" "+SlotNames[i]);
            title = Caption(rail,-26,4,356,14,Ice);
            cooldown = Caption(rail,174,4,72,14,Gold);
            heatBar = Gauge(rail,0,-10,416,Cyan);
            gadget = Caption(rail,0,-29,432,13,Mint);
            hint = Caption(ui,0,-396,860,15,Ice);
            dot = Box(ui,0,0,4,4,Cyan);
            for (int i = -1; i <= 1; i += 2)
            {
                Box(ui,12*i,0,7,2,Ice);
                Box(ui,0,12*i,2,7,Ice);
            }
            targetBox = Box(ui,0,-68,284,56,Ink).gameObject;
            label = Caption(targetBox.transform,0,15,274,15,Ice);
            targetBar = Gauge(targetBox.transform,0,0,244,Cyan);
            requirement = Caption(targetBox.transform,0,-15,274,13,Gold);
            for (int i = 0; i < markers.Length; i++)
            {
                markers[i] = Caption(ui,0,0,132,18,Gold,"◇   稀土");
                markers[i].gameObject.SetActive(false);
            }
            InitFeedback(ui);
            shopPanel = Box(root,0,0,1250,668,Ink).gameObject;
            var terminal = shopPanel.transform;
            shopTitle = Caption(terminal,0,280,1204,25,Mint);
            recommendation = Caption(terminal,0,220,1190,20,Gold);
            for (int i = 0; i < entries.Length; i++)
            {
                int col = i < 9 ? i%3 : (i-9)/3;
                int row = i < 9 ? i/3 : 3+(i-9)%3;
                var button = Box(terminal,(col-1)*396,147-row*72,380,57,Steel).transform;
                Box(button,-187,0,4,57,i < 9 ? Cyan : Gold);
                entries[i] = Caption(button,0,0,378,18,Ice,"",56);
            }
            Caption(terminal,0,-284,1120,17,Dim,"点击购买或调用车辆服务     /     预留主线工具费用     /     F 或 ESC 关闭");
            draftPanel = Box(root,0,0,790,452,Ink).gameObject;
            draftTitle = Caption(draftPanel.transform,0,163,740,25,Cyan);
            for (int i = 0; i < 3; i++)
            {
                var button = Box(draftPanel.transform,0,66-i*84,686,68,Steel);
                cards[i] = Caption(button.transform,0,0,680,22,Ice,"",68);
            }
            Caption(draftPanel.transform,0,-177,730,17,Dim,"按 1 / 2 / 3 或点击选择    ·    本次改装在本局生效");
            InitMenus(root);
            feedback = Caption(root,0,294,1150,21,Gold);
            saveWarning = Caption(root,0,321,1000,17,Gold,"只读试玩 · 原存档和备份已保留");
            saveWarning.gameObject.SetActive(readOnly);
            victoryFilm = new Phase3VictoryCutscene(this, canvas.GetComponent<Canvas>(), pool[4], thrusters,
                weaponBeamMaterial ? weaponBeamMaterial : fallbackBeamMat);
        }

        void Banner(string text)
        {
            feedback.text = text;
            feedback.rectTransform.anchoredPosition = new Vector2(0,shop ? -370 : 294);
            bannerEnd = Time.unscaledTime + 2.5f;
        }
        void Scan()
        {
            scanCount = 0;
            float closest = float.PositiveInfinity;
            Vector3 target = Vector3.zero;
            int count = grid.Query(state.playerPos,45,true);
            for (int i = 0; i < count+state.groundPiles.Count; i++)
            {
                Vec3 pos;
                if (i < count)
                {
                    var p = state.parts[grid.matches[i]];
                    if (p.hp <= 0 || p.pickupKind != 2) continue;
                    pos = p.position;
                }
                else
                {
                    var pile = state.groundPiles[i-count];
                    if (pile.visualKind != 2) continue;
                    pos = pile.position;
                }
                float d = Vec3.SqrDistance(pos,state.playerPos);
                if (d > 45*45) continue;
                if (scanCount < scans.Length) scans[scanCount++] = U(pos) + Vector3.up;
                if (d < closest) { closest = d; target = U(pos); }
            }
            scanEnd = elapsed+6;
            if (scanCount == 0) Banner("X 光扫描   /   45 m 范围内未发现稀土");
            else Banner("最近稀土   "+Bearing(target)+"   "+Mathf.CeilToInt(Mathf.Sqrt(closest))+" m");
            Sound(sfxUiClick);
        }
        string Bearing(Vector3 point)
        {
            var delta = point-head.position;
            float angle = Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg-head.eulerAngles.y;
            return Directions[Mathf.RoundToInt(angle/45f)&7];
        }
        void RefreshHUD()
        {
            if (now >= bannerEnd && feedback.text.Length != 0) feedback.text = "";
            if (titleOpen || draft || shop || paused) return;
            Active(firstSteps,elapsed < guideUntil && Money.soldRawCount == 0);
            location.text = WorldChunkGrid.GetZoneLabel(zone);
            arrow.text = Bearing(hubTransform.position);
            meters.text = distances[Mathf.Min(distances.Length-1,Mathf.RoundToInt(Vec3.Distance(state.playerPos,Hub)))];
            if (cleared != lastCompleted)
            {
                lastCompleted = cleared;
                float ratio = (float)cleared/state.parts.Count;
                progress.text = "清理  "+cleared+" / "+state.parts.Count+"    "+ratio.ToString("P1");
                Fill(clearBar,ratio);
                boss.text = state.victory ? "泰坦已解构   /   主线完成" : state.titan.coreUnlocked ? "核心暴露   /   量子直射" :
                    "泰坦   "+(12-armorLeft)+" / 12      护甲组   "+(state.titan.currentUnlockedGroup+1)+" / 4";
            }
            if (lastCash != Money.wallet) { lastCash = Money.wallet; wallet.text = "$ "+lastCash.ToString("N0"); }
            int usedBag = Money.bag.UsedSlots;
            if (usedBag != lastUsed || Money.BagCapacity != lastCap)
            {
                lastUsed = usedBag;
                lastCap = Money.BagCapacity;
                bag.text = (usedBag >= lastCap ? "背包已满 · 回站交付    " : "背包    ")+usedBag+" / "+lastCap;
                Fill(bagBar,(float)usedBag/lastCap);
            }
            int dRet = 0, dAssist = 0, dSeek = 0, dCargo = 0;
            for (int i = 0; i < state.drones.Count; i++)
            {
                var d = state.drones[i];
                if (d == null) continue;
                dCargo += d.cargo != null ? d.cargo.TotalRawCount : 0;
                if (d.phase == DronePhase.Returning) dRet++;
                else if (i < Phase3Catalog.MaxDrones && droneAssistActive[i]) dAssist++;
                else if (d.phase == DronePhase.Seeking) dSeek++;
            }
            int mode = dRet > 0 ? 3 : dAssist > 0 ? 2 : dSeek > 0 ? 1 : 0;
            int dKey = (mode << 16) | dCargo;
            if (dKey != lastDroneStatusKey || Money.ownedDrones != lastDrones)
            {
                lastDroneStatusKey = dKey;
                lastDrones = Money.ownedDrones;
                drones.text = droneLabels[lastDrones * 4 + mode];
                droneLoad.text = dCargo < droneLoads.Length ? droneLoads[dCargo] : dCargo + "件";
                drones.color = lastDrones == 0 ? Dim : mode == 3 ? Gold : mode == 2 ? Cyan : Mint;
            }
            int vi = driving >= 0 ? driving : nearest;
            int load = vi >= 0 ? state.vehicles[vi].cargo.UsedSlots : 0;
            int cap = vi >= 0 ? state.vehicles[vi].cargo.capacitySlots : 0;
            if (lastVehicle != vi || lastCargo != load || lastCapacity != cap)
            {
                lastVehicle = vi; lastCargo = load; lastCapacity = cap;
                cargo.text = vi < 0 ? "V  稀土扫描     /     F5  保存" : state.vehicles[vi].Spec.name+"    "+load+" / "+cap+" 格";
            }
            int t = state.equippedToolIndex;
            if (lastDriver != driving)
            {
                lastDriver = driving;
                lastTool = lastGadget = -1;
            }
            if (lastTool != t || lastLevel != Money.highestToolLevel)
            {
                lastTool = t; lastLevel = Money.highestToolLevel;
                for (int i = 0; i < slots.Length; i++)
                    slots[i].color = driving < 0 && i == t ? Cyan : i < lastLevel ? Ice : Dim;
                title.text = driving == 2 ? "悬浮快艇    /    12 m 磁脉冲" :
                    driving == 1 ? "履带机甲    /    车载钻 Lv." + Ride.GetMountedDrillLevel(lastLevel) :
                    driving == 0 ? "自卸三轮    /    Lv.2 撞击" : Tool.name + "    /    " + Tool.secondaryDesc;
            }
            if (driving >= 0)
            {
                gadget.text = driving == 2 ? "22 m 磁力尾流    ·    低速驶入绿区卸货" :
                    driving == 1 ? "13 m 吸盘    ·    C 压缩车斗" : "6 m 自动吸取    ·    右键加强吸力";
                float remain = driving == 2 ? skiffPulseCd : driving == 1 ? clock.primary : Mathf.Max(0, nextRam - elapsed);
                float duration = driving == 2 ? 2.5f * Perks.CooldownMultiplier : driving == 1 ? .14f : .28f;
                cooldown.text = driving == 2 ? seconds[Mathf.CeilToInt(remain)] : remain > 0 ? "回转" : "就绪";
                heatBar.color = Cyan;
                Fill(heatBar, 1f - remain / duration);
            }
            else
            {
                int stock = Money.gadgetCounts[clock.gadget];
                if (lastGadget != clock.gadget * 10 + stock)
                {
                    lastGadget = clock.gadget * 10 + stock;
                    gadget.text = "Q   " + Phase2ShopDefs.GadgetLabels[clock.gadget] + "   ×" + stock + "      /      G   使用";
                }
                cooldown.text = t == 1 && clock.hot ? "过热" : seconds[Mathf.CeilToInt(clock.secondary[t])];
                heatBar.color = t == 1 ? Gold : Cyan;
                Fill(heatBar,t == 1 ? clock.heat : 1-clock.secondary[t]/Tool.secondaryCooldown);
            }
            hint.text = driving == 1 ? "左键  车载钻    右键  吸盘    C  压缩    R  召回    E  下车" :
                driving == 2 ? "Shift  加速    右键  12m磁脉冲震波    低速驶入绿区卸货    R  召回    E  下车" :
                driving == 0 ? "Shift  加速    空格  制动    右键  强吸    R  召回    E  下车" :
                nearest >= 0 ? "E  驾驶      Shift + E  背包装车" :
                AtHub ? "F  打开回收终端      E  交付背包" : Tool.primaryDesc;
            var part = Target(45);
            bool show = part != null && part.hp > 0;
            Active(targetBox,show);
            if (!show) dot.color = Ice;
            if (show)
            {
                int level = driving < 0 ? Tool.level : driving == 1 ?
                    Ride.GetMountedDrillLevel(Money.highestToolLevel) : Ride.Spec.ramHardnessLevel;
                bool blocked = part.isLocked || part.EffectiveHardness > level || (part.isTitanCore && driving >= 0);
                bool far = driving == 2 ? Vec3.SqrDistance(part.position, state.playerPos) > 12f * 12f :
                    aimRange > (driving < 0 ? Tool.range : driving == 1 ? 8.5f : 3f);
                dot.color = blocked ? Gold : weak && driving < 0 ? Mint : Cyan;
                label.text = part.displayName;
                targetBar.color = dot.color;
                Fill(targetBar,part.hp/part.maxHp);
                requirement.text = part.isLocked ? "护盾锁定 · 先拆当前组" : part.isTitanCore ? "核心 · 手持量子左键直射" :
                    blocked ? locks[part.EffectiveHardness] : far ? "距离过远" : driving == 0 ? "向前撞击" :
                    driving == 2 ? (skiffPulseCd > 0 ? "磁脉冲冷却中" : "右键 磁脉冲") : driving == 1 ? "左键 车载钻" :
                    part.resonantMarked ? "共振标记" :
                    part.status.HasCryo ? "脆化" : part.status.HasAcid ? "酸蚀" : weak ? "弱点" : "可拆解";
            }
            for (int i = 0; i < markers.Length; i++)
            {
                bool visible = i < scanCount && elapsed < scanEnd;
                if (visible)
                {
                    var screen = eye.WorldToScreenPoint(scans[i]);
                    visible = screen.z > 0;
                    if (visible) { screen.z = 0; markers[i].transform.position = screen; }
                }
                Active(markers[i].gameObject,visible);
            }
        }
    }
}
