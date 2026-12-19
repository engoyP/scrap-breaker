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
            public bool hot, sprintArmed;
            public int gadget;
            public bool Valid()
            {
                if (secondary == null || secondary.Length != 8 || gadget < 0 || gadget > 3 ||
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
        int migratedOldPartCount;
        Vector3 playCameraPosition;
        Quaternion playCameraRotation;
        float playFov, guideUntil;
        float due, retry, now, bannerEnd, nextSound, scanEnd, nextHum, nextPip;
        int driving = -1, nearest = -1, activeMask = -1, cleared, armorLeft;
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
        float aimRange, recoil, charge, speed, pitch, look, elapsed, hover, nextRam;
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
        static bool Inside(Vec3 a) => Vec3.IsFinite(a) && Mathf.Abs(a.x) < 129.8f &&
            Mathf.Abs(a.z) < 129.8f && a.y > -13.5f && a.y < 39;
        static void Active(GameObject obj, bool value)
        {
            if (obj.activeSelf != value) obj.SetActive(value);
        }

        // No scene mutation. Editor validation and a real new game follow the same path.
        public Phase3SaveSnapshot CreateFreshSnapshot()
        {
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
            migratedExpandedSave = false;
            migratedOldPartCount = 0;
            var s = JsonUtility.FromJson<Phase3SaveSnapshot>(json);
            bool expanded = false;
            int oldCount = 0;
            if (s != null && s.parts != null && s.parts.Count > 0 && s.parts.Count < authoredTemplate.Count)
            {
                oldCount = s.parts.Count;
                expanded = s.TryExpandFromPrefix(authoredTemplate);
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
        }
        void OnApplicationPause(bool value) { if (value && !quitSaved) FlushSync(); }
        void OnApplicationQuit() { if (!quitSaved) FlushSync(); }

        void Start()
        {
            spawn = player.Position;
            unloadDeck = unloadPlatformTransform.GetComponent<BoxCollider>();
            eye = player.view;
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
            for (int i = 0; i < authoredTemplate.Count; i++)
            {
                hitIndex.Add(partTransforms[i],i);
                byId.Add(authoredTemplate[i].id,i);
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
            cleared = 0;
            grid.Build(state.parts);
            titanParts.Clear();
            for (int i = 0; i < state.parts.Count; i++)
            {
                var p = state.parts[i];
                p.displayName = authoredTemplate[i].displayName;
                partTransforms[i].position = U(p.position);
                if (p.isTitanCore || p.isTitanPart) titanParts.Add(p);
                statusList.Track(i,p);
                if (p.hp <= 0) cleared++;
            }
            // Titan12System searches its bound list on each damage batch.
            state.titan.Bind(titanParts);
            armorLeft = state.titan.TotalRemainingArmorParts;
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
            Physics.SyncTransforms();
            if (migratedExpandedSave)
            {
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
            }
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
            singleDrone.Clear();
            stepPhase = gait = speed = look = pitch = recoil = charge = elapsed = hover = nextRam = retry = 0;
            nextSound = nextHum = nextPip = nextPickupText = nextWeakText = nextComboSound = 0;
            fallingCount = scanCount = pickupCombo = pendingPickup = streak = popupCursor = 0;
            scanEnd = pickupComboUntil = comboTime = comboGroup.alpha = 0;
            for (int i = 0; i < popups.Length; i++) popups[i].life = popups[i].group.alpha = 0;
            ClearAllVfx();
            lastCompleted = lastTool = lastGadget = -1;
            EnterGame(true);
        }

        void OpenTitle()
        {
            titleOpen = true;
            shop = paused = draft = false;
            speed = 0;
            SetCursor();
            Active(toolViews[state.equippedToolIndex],false);
            ClearAllVfx();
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
        const int StreamBudget = 96;
        const float CollisionRadius = 48;
        Phase3PartGrid grid;
        Phase3StatusList statusList;
        readonly List<Phase3PartState> titanParts = new List<Phase3PartState>(13);
        readonly List<MeshRenderer> casters = new List<MeshRenderer>();
        readonly List<MeshRenderer> renderScratch = new List<MeshRenderer>();
        Collider[] partCollider;
        int[] casterStart;
        byte[] shown;
        Vec3 streamFocus, ahead;
        const float LeadRadius = CollisionRadius+4;
        bool prefetch, checkAhead;
        int visibleCount, shadowCount, budgetFrame = -1, budgetLeft;
        float castRadius;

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
            int count = partTransforms.Length;
            grid = new Phase3PartGrid(count);
            statusList = new Phase3StatusList(count);
            partCollider = new Collider[count];
            casterStart = new int[count+1];
            shown = new byte[count];
            closeChanges = new StreamQueue(count);
            nextChanges = new StreamQueue(count);
            farChanges = new StreamQueue(count);
            // A root SetActive recursively wakes every active child. Keep authored chunk
            // membership in the mask, but switch ordinary objects independently at runtime.
            var streamed = new GameObject("Streamed scrap").transform;
            streamed.SetParent(transform,false);
            for (int i = 0; i < count; i++)
            {
                var tr = partTransforms[i];
                var p = authoredTemplate[i];
                if (!p.isTitanPart && !p.isTitanCore) tr.SetParent(streamed,true);
                partCollider[i] = tr.GetComponent<BoxCollider>();
                casterStart[i] = casters.Count;
                tr.GetComponentsInChildren(true,renderScratch);
                foreach (var mesh in renderScratch)
                    if (mesh.shadowCastingMode != ShadowCastingMode.Off) casters.Add(mesh);
                if (partCollider[i] && partCollider[i].enabled) shown[i] |= Solid;
                if (casterStart[i] != casters.Count) shown[i] |= Cast;
                if (tr.gameObject.activeSelf) shown[i] |= Visible;
                if ((shown[i] & Visible) != 0) visibleCount++;
                if ((shown[i] & Cast) != 0) shadowCount++;
            }
            casterStart[count] = casters.Count;
            renderScratch.Clear();
        }

        // Render EVERY alive scrap part across the entire 260m x 260m map simultaneously (zero distance/chunk hiding!).
        // Performance stays smooth via ultra-light LOD2 (no shadows), near-only dynamic shadows, and near-only colliders.
        byte Desired(int i)
        {
            var p = state.parts[i];
            if (p.hp <= 0) return 0;
            bool titan = p.isTitanCore || p.isTitanPart;
            byte bits = Visible;
            float dx = p.position.x-streamFocus.x, dz = p.position.z-streamFocus.z;
            float d = dx*dx + dz*dz;
            if (titan || d <= CollisionRadius*CollisionRadius) bits |= Solid;
            else if (prefetch && d <= LeadRadius*LeadRadius)
            {
                float x = p.position.x-ahead.x, z = p.position.z-ahead.z;
                if (x*x+z*z <= CollisionRadius*CollisionRadius) bits |= Solid;
            }
            if (d <= castRadius*castRadius && casterStart[i] < casterStart[i+1]) bits |= Cast;
            return bits;
        }

        void SetPart(int i, byte bits)
        {
            int diff = shown[i] ^ bits;
            if (diff == 0) return;
            if ((diff & Solid) != 0 && partCollider[i]) partCollider[i].enabled = (bits & Solid) != 0;
            if ((diff & Cast) != 0)
            {
                bool on = (bits & Cast) != 0;
                shadowCount += on ? 1 : -1;
                for (int k = casterStart[i]; k < casterStart[i+1]; k++)
                    casters[k].shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            if ((diff & Visible) != 0)
            {
                bool on = (bits & Visible) != 0;
                visibleCount += on ? 1 : -1;
                Active(partTransforms[i].gameObject,on);
            }
            shown[i] = bits;
        }

        static bool Crosses(float near, float far, float radius)
            => near <= radius*radius && far >= radius*radius;

        void QueueChanges(Vec3 old, int changedMask)
        {
            // Since all alive parts remain visually rendered across the entire 260m map,
            // movement only needs to update near-field colliders (48m) and dynamic shadows (14-36m)!
            const int size = Phase3PartGrid.GridSize;
            const float step = Phase3PartGrid.CellSize;
            float halfX = step*.5f + Mathf.Abs(streamFocus.x-old.x)*.5f;
            float halfZ = step*.5f + Mathf.Abs(streamFocus.z-old.z)*.5f;
            float x0 = (streamFocus.x+old.x)*.5f + 130f-step*.5f;
            float z0 = (streamFocus.z+old.z)*.5f + 130f-step*.5f;
            float maxRing = Mathf.Max(LeadRadius, castRadius);
            float maxRingSq = maxRing * maxRing;
            for (int cell = 0; cell < grid.cellHead.Length; cell++)
            {
                int first = grid.cellHead[cell];
                if (first < 0) continue;
                float x = Mathf.Abs(cell%size*step-x0), z = Mathf.Abs(cell/size*step-z0);
                float nx = Mathf.Max(0,x-halfX), nz = Mathf.Max(0,z-halfZ);
                float near = nx*nx+nz*nz;
                if (near > maxRingSq) continue;
                float far = (x+halfX)*(x+halfX)+(z+halfZ)*(z+halfZ);
                if (!Crosses(near,far,castRadius) && !Crosses(near,far,CollisionRadius) &&
                    !(checkAhead && near <= LeadRadius*LeadRadius && far >= CollisionRadius*CollisionRadius)) continue;
                for (int i = first; i >= 0; i = grid.partNext[i])
                {
                    byte target = Desired(i);
                    if (target == shown[i]) continue;
                    if ((target & Solid) != 0 && (shown[i] & Solid) == 0)
                    {
                        Vec3 a = state.parts[i].position;
                        float dx = a.x-streamFocus.x, dz = a.z-streamFocus.z;
                        if (dx*dx+dz*dz <= CollisionRadius*CollisionRadius) closeChanges.Add(i);
                        else nextChanges.Add(i);
                    }
                    else farChanges.Add(i);
                }
            }
        }

        int SwitchCost(int index, int diff)
        {
            return ((diff & Visible) != 0 ? 1 : 0) + ((diff & Solid) != 0 ? 1 : 0) +
                ((diff & Cast) != 0 ? casterStart[index+1]-casterStart[index] : 0);
        }

        void UpdateChunks(Vec3 focus, bool immediate = false)
        {
            int frameBudget = driving >= 0 ? 160 : StreamBudget;
            if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; budgetLeft = frameBudget; }
            // Keep all 16 chunk roots visually active so every single scrap pile & Titan part on the 260m map renders at once!
            const int allChunksMask = 65535;
            int changed = activeMask != allChunksMask ? allChunksMask : 0;
            if (changed != 0)
            {
                for (int i = 0; i < 16; i++)
                    Active(chunkRoots[i].gameObject, true);
                activeMask = allChunksMask;
            }
            zone = WorldChunkGrid.GetZoneAt(focus);
            Vec3 old = streamFocus;
            streamFocus = focus;
            checkAhead = prefetch;
            prefetch = false;
            if (immediate || Mathf.Abs(old.x-focus.x) > 8 || Mathf.Abs(old.z-focus.z) > 8)
            {
                closeChanges.Clear();
                nextChanges.Clear();
                farChanges.Clear();
                for (int i = 0; i < shown.Length; i++) SetPart(i,Desired(i));
                budgetLeft = frameBudget;
                return;
            }
            // During a fast boost, spend spare slots on next frame's leading edge only.
            // Check the old edge once more when stopping, so no extra colliders remain.
            float vx = focus.x-old.x, vz = focus.z-old.z;
            prefetch = vx*vx+vz*vz > 1.25f*1.25f;
            checkAhead |= prefetch;
            ahead = new Vec3(focus.x+vx,focus.y,focus.z+vz);
            if (checkAhead || changed != 0 || vx != 0 || vz != 0) QueueChanges(old,changed);
            // Re-evaluate on dequeue: a reversal or destruction invalidates stale requests.
            while (budgetLeft > 0)
            {
                int i = closeChanges.Pop();
                if (i < 0) i = nextChanges.Pop();
                if (i < 0) i = farChanges.Pop();
                if (i < 0) break;
                byte target = Desired(i);
                int diff = target ^ shown[i];
                if (diff == 0) continue;
                int cost = SwitchCost(i,diff);
                if (cost > budgetLeft && budgetLeft < frameBudget)
                {
                    if ((target & Solid) != 0) closeChanges.Add(i); else farChanges.Add(i);
                    break;
                }
                SetPart(i,target);
                budgetLeft -= cost;
            }
        }

        void Update()
        {
            if (!ready) return;
            now = Time.unscaledTime;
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
            if (titleOpen) return;
            TickTrauma(Time.unscaledDeltaTime);
            if (!shop && !draft && !paused) TickFeedback(Time.unscaledDeltaTime);
            RefreshHUD();
        }

        void Simulate(float dt)
        {
            elapsed += dt;
            recalled = false;
            if (suppressFire && !Input.GetMouseButton(0) && !Input.GetMouseButton(1)) suppressFire = false;
            if ((clock.sprint > 0 && clock.sprint <= dt) || (clock.relay > 0 && clock.relay <= dt)) Changed();
            clock.primary = Mathf.Max(0,clock.primary-dt);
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
            long beforeDelivery = Money.wallet;
            TickDrones(dt);
            CollectAndSell();
            // Drones and the player can settle together. Only actual proceeds get a dollar sign.
            long paid = Money.wallet - beforeDelivery;
            if (paid > 0) FloatText(new Vector2(-796,-392),"+$" + paid.ToString("N0"),Gold);
            Perks.EvaluateMilestones(Money.soldRawCount > 0, (float)cleared/state.parts.Count);
            UpdateDraft();
            SyncViews();
            TickEffects(dt);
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
            speed = look = pitch = charge = 0;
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
                state.playerPos = V(destination);
                speed = 0;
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
            if (index == driving) { state.playerPos = car.position; speed = look = pitch = 0; }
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
            float accel = Input.GetAxisRaw("Vertical");
            float limit = spec.moveSpeed * (Input.GetKey(KeyCode.LeftShift) ? spec.boostMultiplier : 1);
            speed = Mathf.MoveTowards(speed,Input.GetKey(KeyCode.Space) ? 0 : accel*limit,
                dt*(Input.GetKey(KeyCode.Space) ? 55 : 22));
            float yaw = Mathf.Repeat(car.yawDegrees + Input.GetAxisRaw("Horizontal")*spec.turnSpeed*dt,360);
            look = Mathf.Clamp(look + Input.GetAxisRaw("Mouse X")*2,-100,100);
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y")*2,-65,78);
            head.localRotation = Quaternion.Euler(pitch,look,0);
            var rotation = Quaternion.Euler(0,yaw,0);
            Vector3 pos = U(car.position);
            int steps = Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(speed)*dt/.45f));
            for (int k = 0; k < steps; k++)
            {
                Vector3 next = pos + rotation * Vector3.forward * (speed*dt/steps);
                if (Mathf.Abs(next.x) > 127 || Mathf.Abs(next.z) > 127 ||
                    !Ground(next,1.05f,2.5f,out Vector3 floor)) { speed = 0; break; }
                next.y = floor.y + (spec.isHover ? .65f : 0);
                if (Obstructed(driving,next,rotation)) { speed = 0; break; }
                pos = next;
                car.yawDegrees = yaw;
            }
            MarkMovement(V(pos),car.yawDegrees);
            hover = spec.isHover ? .07f*Mathf.Sin(elapsed*2.7f) : 0;
            root.SetPositionAndRotation(pos + Vector3.up*hover,Quaternion.Euler(0,car.yawDegrees,0));
            state.playerPos = car.position = V(pos);

            if (accel > 0 && spec.ramHardnessLevel > 0 && elapsed >= nextRam)
            {
                nextRam = elapsed+.4f;
                hits.Clear();
                Area(pos + root.forward*(Hull[driving].z+.45f),Hull[driving].x+1.25f,
                    (driving == 0 ? 55 : 260)*(Perks.picked[3] ? 2 : 1));
                if (hits.Count > 0) Resolve(spec.ramHardnessLevel,DamageType.Blunt,DamageSourceKind.VehicleAttachment,1000);
            }
        }

        void TickDrones(float dt)
        {
            // TickDrones in Phase 2 owns a different ledger. Keep its collection order and
            // travel limits, and settle returning cargo directly into this world's ledger.
            float step = HaulerDroneService.DroneCruiseSpeed * dt * (Perks.picked[6] ? 1.25f : 1);
            for (int i = 0; i < state.drones.Count; i++)
            {
                var d = state.drones[i];
                Vec3 goal = state.playerPos;
                bool returning = d.phase == DronePhase.Returning;
                if (returning)
                {
                    goal = Hub;
                    d.returnRemainingSeconds = Mathf.Max(0,d.returnRemainingSeconds-dt);
                    Changed();
                    if (d.returnRemainingSeconds == 0)
                    {
                        d.position = goal;
                        int amount = Money.SellInventory(d.cargo);
                        d.phase = DronePhase.Idle;
                        d.targetPileId = 0;
                        if (amount > 0)
                        {
                            if (Perks.picked[2]) clock.relay = 10;
                            Sound(sfxDroneDeliver);
                            Changed(true);
                        }
                        continue;
                    }
                }
                else
                {
                    goal.x += i%2 == 0 ? -1.9f : 1.9f;
                    goal.y += 2.3f + .5f*(i/2);
                    goal.z -= 1.5f + 1.4f*(i/2);
                    if (d.targetPileId > 0)
                        for (int j = 0; j < state.groundPiles.Count; j++)
                        {
                            var pile = state.groundPiles[j];
                            if (pile.pileId == d.targetPileId) { goal = pile.position; break; }
                        }
                }
                var next = V(Vector3.MoveTowards(U(d.position),U(goal),step));
                if (Vec3.SqrDistance(next,d.position) > .000001f) Changed();
                d.position = next;
            }
            if (state.drones.Count > 0 && elapsed > nextHum)
            {
                Sound(sfxDroneHum,.21f);
                nextHum = elapsed + 6;
            }
        }

        readonly List<HaulerDroneState> singleDrone = new List<HaulerDroneState>(1);
        void CollectAndSell()
        {
            var car = Ride;
            if (state.groundPiles.Count > 0)
            {
                float radius = Money.MagnetRadius * Perks.PickupRadiusMultiplier;
                bool suction = !recalled && car != null && !car.recallLocked &&
                    (car.Spec.isHover || (car.Spec.supportsCompression && Input.GetMouseButton(1) && !suppressFire));
                // Soft outer magnetic pull halo: draws nearby collectible nuggets visibly into the bag/vehicle before snapping in!
                var targetInv = car == null ? Money.bag : (suction ? car.cargo : null);
                if (targetInv != null && targetInv.FreeSlots > 0)
                {
                    float pullOuter = Mathf.Max(4.8f, (car == null ? radius : car.Spec.vacuumRadius) * 1.75f);
                    float pullSqr = pullOuter * pullOuter;
                    float pullStep = Mathf.Min(1f, Time.deltaTime) * 16f;
                    Vector3 pullGoal = U(state.playerPos) + Vector3.up * .35f;
                    for (int i = 0; i < state.groundPiles.Count; i++)
                    {
                        var pile = state.groundPiles[i];
                        if (Vec3.SqrDistance(pile.position, state.playerPos) > pullSqr) continue;
                        pile.position = V(Vector3.MoveTowards(U(pile.position), pullGoal, pullStep));
                    }
                }
                int picked = HaulerDroneService.RunSameFrameCollection(state.playerPos,radius,car == null ? Money.bag : null,
                    suction,state.playerPos,car != null ? car.Spec.vacuumRadius : 0,car?.cargo,
                    null,state.groundPiles,Hub,ref state.nextBatchId,out int walked,out int driven,out _);
                // Validated, ascending drone IDs. A single reusable slot avoids delegate sort allocations.
                for (int i = 0; i < state.drones.Count; i++)
                {
                    if (state.drones[i].phase == DronePhase.Returning) continue;
                    singleDrone.Clear();
                    singleDrone.Add(state.drones[i]);
                    picked += HaulerDroneService.RunSameFrameCollection(state.playerPos,0,null,false,state.playerPos,0,null,
                        singleDrone,state.groundPiles,Hub,ref state.nextBatchId,out _,out _,out _);
                }
                if (picked > 0) Changed();
                if (walked+driven > 0) pendingPickup += walked+driven;
                if (walked+driven > 0 && elapsed > nextPip)
                {
                    nextPip = elapsed+.075f;
                    if ((car?.cargo ?? Money.bag).FreeSlots == 0) Sound(sfxBagFull);
                    else PlayPickupPip();
                }
            }
            else
                for (int i = 0; i < state.drones.Count; i++)
                {
                    var d = state.drones[i];
                    if (d.phase == DronePhase.Seeking) { d.phase = DronePhase.Idle; d.targetPileId = 0; }
                }
            if (recalled) return;
            int sold = 0;
            if (car != null)
            {
                bool locked = car.unloadLock;
                sold = car.TryHubAutoUnload(ClosestDockPoint(car.position),.02f,1,Mathf.Abs(speed) <= 2,
                    Mathf.Abs(speed),Money,Perks.oneShotSaleBonusPct);
                if (locked != car.unloadLock) Changed();
            }
            else if (!AtHub) allowHubSale = true;
            else if ((allowHubSale || Input.GetKeyDown(KeyCode.E)) && Money.bag.TotalRawCount > 0)
                sold = Money.SellInventory(Money.bag,Perks.oneShotSaleBonusPct);
            if (sold <= 0) return;
            Perks.oneShotSaleBonusPct = 0;
            if (Perks.picked[2]) clock.relay = 10;
            Sound(car != null ? sfxTrikeDump : sfxSellTick);
            Sound(sfxSellComplete,.65f);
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
                if (recalled || driving != 1) return;
                if (right) PlayMagnetVortex(End(8.5f), 8.5f);
                if (!left || clock.primary > 0) return;
                clock.primary = .14f;
                int level = Ride.GetMountedDrillLevel(Money.highestToolLevel);
                hits.Clear();
                Add(Target(8.5f),Phase3Catalog.Tools[level-1].baseDps*.14f,true);
                Vector3 drillEnd = End(8.5f);
                if (Resolve(level,DamageType.Blunt,DamageSourceKind.VehicleAttachment,2000))
                {
                    PlayVehicleDrillVfx(drillEnd);
                    Sound(sfxBreakerHit,.42f);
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
                float pullRange = 18 * Perks.SingularityRadiusMultiplier;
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
            float reach = secondary && t == 3 ? 16 : spec.range;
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
                    if (secondary) Area(player.Position,5.5f,amount);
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

        bool Resolve(int level,DamageType type,DamageSourceKind source,float budget,bool compressed = false,bool deferTitanRefresh = false)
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
                if (!r.broke) continue;
                if (r.droppedPieces > 0)
                    FloatAt(aim >= 0 && state.parts[aim] == p ? contact : U(p.position) + Vector3.up,
                        Pieces(r.droppedPieces),Cyan,1);
                int index = byId[p.id];
                SetPart(index,0);
                statusList.Remove(index);
                broken++;
                cleared++;
                if (p.isTitanPart && !p.isTitanCore) { armorLeft--; Sound(sfxTitanPartDown); }
                if (p.isTitanCore)
                {
                    state.victory = true;
                    Banner("泰坦核心已解构 · 主线完成，仍可继续清理废墟");
                }
            }
            if (broken > 0)
            {
                Physics.SyncTransforms();
                for (int i = 0; i < results.Count; i++)
                {
                    var r = results[i];
                    if (r.broke && !r.part.isTitanPart && !r.part.isTitanCore)
                        EnqueueUnsupportedAbove(U(r.part.position));
                }
                RegisterBreaks(broken);
                if (source == DamageSourceKind.ToolNormal || source == DamageSourceKind.QuantumHandheld)
                    EmitBreakShatter(contact, state.equippedToolIndex, broken);
                Sound(sfxBreakBurst);
                AddTrauma(.38f);
                HitStop(.032f, .12f);
                if (clock.sprintArmed) { clock.sprint = 15; clock.sprintArmed = false; }
            }
            else if (source == DamageSourceKind.ToolNormal || source == DamageSourceKind.QuantumHandheld)
            {
                AddTrauma(.12f);
            }
            if (frozen && (type == DamageType.Blunt || type == DamageType.Explosive)) Sound(sfxCryoShatter);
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
                pos.x = Math.Max(-128.5f,Math.Min(128.5f,pos.x + (float)Math.Cos(ang)*dist));
                pos.z = Math.Max(-128.5f,Math.Min(128.5f,pos.z + (float)Math.Sin(ang)*dist));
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

        void Deploy()
        {
            var g = (Phase2Gadget)clock.gadget;
            if (Money.gadgetCounts[clock.gadget] == 0) { Banner("库存不足 · 在回收站购买补给"); return; }
            float range = g == Phase2Gadget.CryoSpray || g == Phase2Gadget.AcidBomb ? 8.5f : 12;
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
                if (Money.BagCapacity < 15 && !state.vehicles[1].owned && !state.vehicles[2].owned)
                { Banner("请先扩容背包或购买带吸盘的载具，以便搬运整包零件"); return; }
                int n = CompressionService.CollapseLoosePiles(state.groundPiles,center,12*Perks.SingularityRadiusMultiplier,
                    ref state.nextBatchId,ref state.nextPileId);
                if (n == 0) { Banner("附近没有可压缩的松散零件"); return; }
                Sound(sfxBlackHolePull);
                PlayBlackHoleVfx(U(center), 6.5f);
                Sound(sfxBlackHoleCollapse);
            }
            else
            {
                bool acid = g == Phase2Gadget.AcidBomb;
                int count = 0;
                // The collider hit may be outside the radius measured from the part pivot.
                int n = grid.Query(center,acid ? 5 : 4.5f);
                for (int k = -1; k < n; k++)
                {
                    if (k == -1 && target == null) continue;
                    int index = k == -1 ? aim : grid.matches[k];
                    var p = state.parts[index];
                    if (p.isLocked || p.isTitanCore || p.hp <= 0 ||
                        (k >= 0 && (p == target || Vec3.SqrDistance(p.position,center) > (acid ? 25 : 20.25f)))) continue;
                    if (acid) p.status.ApplyAcid(Phase3Catalog.AcidGadgetSourceLevel);
                    else p.status.ApplyCryo();
                    statusList.Track(index,p);
                    count++;
                }
                if (count == 0) { Banner("范围内没有可作用的部件"); return; }
                Sound(acid ? sfxAcidSplash : sfxCryoSpray);
                PlayGadgetSplashVfx(U(center), acid);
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
            bool anyC4Detonated = false;
            for (int i = state.activeC4s.Count-1; i >= 0; i--)
            {
                var c = state.activeC4s[i];
                float before = c.remainingFuse;
                c.remainingFuse -= dt;
                if (c.remainingFuse > 0)
                {
                    if (Mathf.CeilToInt(before) != Mathf.CeilToInt(c.remainingFuse)) Sound(sfxC4Beep);
                    continue;
                }
                state.activeC4s.RemoveAt(i);
                anyC4Detonated = true;
                hits.Clear();
                Phase3PartState primary = byId.TryGetValue(c.targetPartId,out int index) ? state.parts[index] : null;
                float blastMult = Perks.picked[0] ? 1.12f : 1f;
                Add(primary,C4Service.PrimaryDamage*blastMult,true);
                float range = C4Service.SplashRadius*(Perks.picked[4] ? 1.2f : 1);
                float first = range*range, second = first;
                Phase3PartState a = null,b = null;
                int n = grid.Query(c.fallbackPosition,range,true);
                for (int k = 0; k < n; k++)
                {
                    var p = state.parts[grid.matches[k]];
                    if (p == primary || p.isLocked || p.hp <= 0 || p.EffectiveHardness > c.hardnessCap) continue;
                    float d = Vec3.SqrDistance(p.position,c.fallbackPosition);
                    if (d <= first) { second = first; b = a; first = d; a = p; }
                    else if (d <= second) { second = d; b = p; }
                }
                Add(a,C4Service.SplashDamage*blastMult);
                Add(b,C4Service.SplashDamage*blastMult);
                Resolve(c.hardnessCap,DamageType.Explosive,DamageSourceKind.GadgetExplosive,1800*blastMult,false,true);
                PlayC4BlastVfx(U(c.fallbackPosition), range);
                AddTrauma(.60f);
                Sound(sfxC4Explode);
            }
            if (anyC4Detonated)
            {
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

        void InitEffects()
        {
            int[] warm = {24,16,12,6,4,4};
            for (int i = 0; i < pool.Length; i++)
            {
                pool[i] = new List<Transform>(warm[i]);
                for (int k = 0; k < warm[i]; k++) CreateProxy(i);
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
        void OnDisable() => ResetImpact();
        void OnDestroy()
        {
            if (writer != null)
            {
                lock (writeGate) { stopWriter = true; Monitor.PulseAll(writeGate); }
                writer.Join();
            }
            RestoreHitStop();
            RestoreQuality();
            if (fallbackBeamMat) Destroy(fallbackBeamMat);
            if (font) Destroy(font);
        }
        void AddTrauma(float amount)
        {
            if (!impactEnabled) return;
            trauma = Mathf.Clamp01(trauma + Mathf.Max(0f, amount));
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
            pickupAudio.pitch = 1f + pickupCombo * .052f;
            pickupAudio.PlayOneShot(sfxPickupPip, .78f);
        }
        void Sound(AudioClip clip,float volume = 1)
        {
            if (clip) sfxSource.PlayOneShot(clip,volume);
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
        readonly FallSlot[] fallingParts = new FallSlot[64];
        int fallingCount;
        readonly Vector3[] landings = new Vector3[64];

        void EnqueueUnsupportedAbove(Vector3 brokenPos)
        {
            int count = grid.Query(V(brokenPos),2.4f,true);
            for (int j = 0; j < count; j++)
            {
                int i = grid.matches[j];
                var p = state.parts[i];
                if (p.hp <= 0 || p.isTitanPart || p.isTitanCore) continue;
                float dx = p.position.x - brokenPos.x;
                float dz = p.position.z - brokenPos.z;
                if (dx * dx + dz * dz > 2.4f * 2.4f || p.position.y <= brokenPos.y + 0.25f) continue;

                float supportY = FindSupportY(i, U(p.position));
                if (p.position.y - supportY <= 0.08f) continue;

                // Update existing slot or append new falling slot (zero GC)
                int slot = -1;
                for (int k = 0; k < fallingCount; k++)
                    if (fallingParts[k].partIdx == i) { slot = k; break; }
                if (slot >= 0)
                {
                    fallingParts[slot].targetY = Mathf.Min(fallingParts[slot].targetY, supportY);
                }
                else if (fallingCount < fallingParts.Length)
                {
                    fallingParts[fallingCount++] = new FallSlot { partIdx = i, targetY = supportY, velocity = 0f };
                }
            }
        }

        float FindSupportY(int selfIdx, Vector3 pos)
        {
            Transform selfTr = partTransforms[selfIdx];
            int count = Physics.RaycastNonAlloc(pos + Vector3.up * 0.35f, Vector3.down, surfaceHits, 25f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float highest = -9f;
            for (int i = 0; i < count; i++)
            {
                var h = surfaceHits[i];
                if (h.normal.y < 0.65f) continue;
                Transform t = h.collider.transform;
                if (t.IsChildOf(selfTr) || t.IsChildOf(player.transform) ||
                    t.IsChildOf(vehicleTransforms[0]) || t.IsChildOf(vehicleTransforms[1]) || t.IsChildOf(vehicleTransforms[2])) continue;
                if (h.point.y <= pos.y + 0.05f && h.point.y > highest) highest = h.point.y;
            }
            return highest > -8.9f ? highest : pos.y;
        }

        void TickFallingParts(float dt)
        {
            if (fallingCount == 0) return;
            int landedCount = 0;
            for (int k = fallingCount - 1; k >= 0; k--)
            {
                ref FallSlot f = ref fallingParts[k];
                var p = state.parts[f.partIdx];
                if (p.hp <= 0)
                {
                    fallingParts[k] = fallingParts[--fallingCount];
                    continue;
                }
                f.velocity = Mathf.Min(22f, f.velocity + 20f * dt);
                float nextY = p.position.y - f.velocity * dt;
                bool landed = nextY <= f.targetY;
                if (landed) nextY = f.targetY;
                p.position.y = nextY;
                Vector3 wp = U(p.position);
                partTransforms[f.partIdx].position = wp;
                if (landed)
                {
                    Sparks(wp);
                    Sound(p.isWood ? sfxHitWood : sfxHitMetal, .55f);
                    Changed();
                    fallingParts[k] = fallingParts[--fallingCount];
                    landings[landedCount++] = wp;
                }
            }
            if (landedCount == 0) return;
            Physics.SyncTransforms();
            for (int k = 0; k < landedCount; k++) EnqueueUnsupportedAbove(landings[k]);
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
            incoming.volume = Mathf.MoveTowards(incoming.volume, .52f, dt * .28f);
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
                        StartRing(0, slamPos, hdr, .45f, 5.8f, .24f, .44f, .22f);
                        StartRing(1, slamPos, dustCol, .25f, 4.4f, .15f, .36f, .48f);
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

        void PlayGadgetSplashVfx(Vector3 center, bool acid)
        {
            Color col = acid ? new Color(1.05f, 3.9f, 0.25f, 1f) : new Color(0.35f, 2.9f, 4.5f, 1f);
            Color lCol = acid ? new Color(0.45f, 1.0f, 0.16f) : new Color(0.30f, 0.85f, 1.0f);
            StartRing(0, center, col, .25f, 5.0f, .20f, .44f, .24f);
            StartRing(1, center, col * .75f, .15f, 3.2f, .12f, .34f, .55f);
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
        void SyncViews()
        {
            Array.Copy(used,previousUsed,used.Length);
            Array.Clear(used,0,used.Length);
            int count = 0, farthest = 0;
            for (int i = 0; i < state.groundPiles.Count; i++)
            {
                var p = state.groundPiles[i];
                float d = Vec3.SqrDistance(state.playerPos,p.position);
                if (d > 65*65 || !WorldChunkGrid.IsChunkActive(activeMask,WorldChunkGrid.GetChunkIndex(p.position))) continue;
                if (count < ProxyLimit)
                {
                    proxyIndices[count] = i;
                    proxyDistance[count] = d;
                    if (d > proxyDistance[farthest]) farthest = count;
                    count++;
                }
                else if (d < proxyDistance[farthest])
                {
                    proxyIndices[farthest] = i;
                    proxyDistance[farthest] = d;
                    for (int k = 0; k < count; k++)
                        if (proxyDistance[k] > proxyDistance[farthest]) farthest = k;
                }
            }
            for (int i = 0; i < count; i++)
            {
                var p = state.groundPiles[proxyIndices[i]];
                float bob = 0.08f * Mathf.Sin(elapsed * 3.2f + p.pileId);
                float spin = (elapsed * 95f + p.pileId * 37f) % 360f;
                Proxy(p.visualKind, U(p.position) + Vector3.up * bob, spin);
            }
            foreach (var d in state.drones)
                Proxy(4,U(d.position) + Vector3.up*(d.phase == DronePhase.Idle ? 0 : 1.6f), 0f);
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
            Active(pausePanel,paused);
            Active(draftPanel,draft);
            Active(hud,!open);
            if (open) { ResetImpact(); SawSound(false); charge = 0; }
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
            // All alive scrap across the full 260m x 260m map always stays visible;
            // quality tiers tune LOD sharpness, dynamic shadow radius, and MSAA/AA!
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
            int count = visibleCount;
            foreach (var p in titanParts)
                if (p.hp > 0 && !WorldChunkGrid.IsChunkActive(activeMask,p.chunkIndex)) count--;
            return count;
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
            perfText.text = string.Format("{0:0} FPS  |  {1:0.0} ms  |  激活 {2}  |  阴影 {3}  |  {4}",
                sampleFrames/sampleSeconds,1000*sampleSeconds/sampleFrames,VisibleParts(),shadowCount,QualityNames[quality]);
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
                Entry(5+i,Phase2ShopDefs.GadgetLabels[i]+"   "+Money.gadgetCounts[i]+"/2",
                    Money.gadgetCounts[i] < Phase2ShopDefs.MaxCarryPerConsumable ? Phase2ShopDefs.GadgetPrices[i] : -1);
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
        readonly string[] distances = new string[385];
        readonly string[] seconds = new string[26];
        readonly string[] locks = new string[9];
        Font font;
        GameObject hud, shopPanel, draftPanel, pausePanel, targetBox;
        Text location, progress, boss, arrow, meters, wallet, bag, cargo, drones, gadget, title, cooldown, feedback,
            label, requirement, hint, shopTitle, recommendation, draftTitle, saveWarning;
        Image clearBar, bagBar, heatBar, targetBar, dot;
        int scanCount, lastUsed = -1, lastCap, lastCargo = -1, lastVehicle = -2, lastCapacity,
            lastDrones = -1, lastGadget = -1, lastCompleted = -1, lastLevel = -1, lastTool = -1;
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
            comboLabels = new string[state.parts.Count+1];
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
            comboLabel.text = comboLabels[streak];
            comboGroup.alpha = 1;
            if (now < nextComboSound || !sfxSellTick) return;
            nextComboSound = now+.12f;
            comboAudio.pitch = 1.04f + Mathf.Min(streak-2,8)*.05f;
            comboAudio.PlayOneShot(sfxSellTick,.38f);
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

        static RectTransform Element(Transform parent,string name,float x,float y,float w,float h)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = new Vector2(x,y);
            return rect;
        }
        static Image Box(Transform parent,float x,float y,float w,float h,Color color)
        {
            var image = Element(parent,"Panel",x,y,w,h).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }
        Text Caption(Transform parent,float x,float y,float width,int size,Color tint,string text = "",float height = 34)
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

            pausePanel = Box(root,0,0,728,570,panel).gameObject;
            var pause = pausePanel.transform;
            Box(pause,0,283,728,4,Cyan);
            Caption(pause,0,227,700,29,Cyan,"作业暂停",48);
            Caption(pause,0,173,704,18,Ice,"1–8 或滚轮切换工具   ·   Q 切换道具   ·   G 使用   ·   V 扫描");
            pauseVolume = MenuButton(pause,110,VolumeLabels[volumeIndex],Ice);
            pauseQuality = MenuButton(pause,41,QualityLabels[quality],Ice);
            pauseImpact = MenuButton(pause,-28,ImpactLabel,Ice);
            returnButton = MenuButton(pause,-97,"返回主菜单",Cyan);
            quitButton = MenuButton(pause,-166,readOnly ? "退出只读试玩" : "保存并退出游戏",Mint);
            Caption(pause,0,-238,700,19,Dim,readOnly ? "只读试玩    /    ESC 恢复作业" : "F3 性能监视    /    F5 保存进度    /    ESC 恢复作业");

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
            var left = Box(ui,-796,-476,276,92,Ink).transform;
            Box(left,-136,0,3,92,Mint);
            wallet = Caption(left,-40,29,184,21,Mint);
            drones = Caption(left,82,29,104,13,Dim);
            bag = Caption(left,0,3,258,14,Ice);
            bagBar = Gauge(left,0,-10,244,Cyan);
            cargo = Caption(left,0,-29,262,13,Gold);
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
            meters.text = distances[Mathf.Min(384,Mathf.RoundToInt(Vec3.Distance(state.playerPos,Hub)))];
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
            if (lastDrones != Money.ownedDrones) { lastDrones = Money.ownedDrones; drones.text = "无人机  "+lastDrones+"/4"; }
            int vi = driving >= 0 ? driving : nearest;
            int load = vi >= 0 ? state.vehicles[vi].cargo.UsedSlots : 0;
            int cap = vi >= 0 ? state.vehicles[vi].cargo.capacitySlots : 0;
            if (lastVehicle != vi || lastCargo != load || lastCapacity != cap)
            {
                lastVehicle = vi; lastCargo = load; lastCapacity = cap;
                cargo.text = vi < 0 ? "V  稀土扫描     /     F5  保存" : state.vehicles[vi].Spec.name+"    "+load+" / "+cap+" 格";
            }
            int t = state.equippedToolIndex;
            if (lastTool != t || lastLevel != Money.highestToolLevel)
            {
                lastTool = t; lastLevel = Money.highestToolLevel;
                for (int i = 0; i < slots.Length; i++) slots[i].color = i == t ? Cyan : i < lastLevel ? Ice : Dim;
                title.text = Tool.name+"    /    "+Tool.secondaryDesc;
            }
            int stock = Money.gadgetCounts[clock.gadget];
            if (lastGadget != clock.gadget*10+stock)
            {
                lastGadget = clock.gadget*10+stock;
                gadget.text = "Q   "+Phase2ShopDefs.GadgetLabels[clock.gadget]+"   ×"+stock+"      /      G   使用";
            }
            cooldown.text = t == 1 && clock.hot ? "过热" : seconds[Mathf.CeilToInt(clock.secondary[t])];
            heatBar.color = t == 1 ? Gold : Cyan;
            Fill(heatBar,t == 1 ? clock.heat : 1-clock.secondary[t]/Tool.secondaryCooldown);
            hint.text = driving == 1 ? "左键  车载钻    右键  吸盘    C  压缩    R  召回    E  下车" :
                driving >= 0 ? "Shift  加速    空格  制动    低速驶入绿区卸货    R  召回    E  下车" :
                nearest >= 0 ? "E  驾驶      Shift + E  背包装车" :
                AtHub ? "F  打开回收终端      E  交付背包" : Tool.primaryDesc;
            var part = Target(45);
            bool show = part != null && part.hp > 0;
            Active(targetBox,show);
            if (!show) dot.color = Ice;
            if (show)
            {
                int level = driving < 0 ? Tool.level : Ride.GetMountedDrillLevel(Money.highestToolLevel);
                bool blocked = part.isLocked || part.EffectiveHardness > level;
                bool far = aimRange > (driving < 0 ? Tool.range : 8.5f);
                dot.color = blocked ? Gold : weak ? Mint : Cyan;
                label.text = part.displayName;
                targetBar.color = dot.color;
                Fill(targetBar,part.hp/part.maxHp);
                requirement.text = part.isLocked ? "护盾锁定 · 先拆当前组" : part.isTitanCore ? "核心 · 手持量子左键直射" :
                    blocked ? locks[part.EffectiveHardness] : far ? "距离过远" : part.resonantMarked ? "共振标记" :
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
