using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ScrapBreaker.Phase2;
using Object = UnityEngine.Object;

namespace ScrapBreaker
{
    public static class Phase2SceneBuilder
    {
        const string Root = "Assets/_Project/";
        const string SharedGenerated = Root + "Generated/";
        const string Generated = Root + "Generated/Phase2/";
        const string ScenePath = Root + "Scenes/Phase2_Proto.unity";

        [MenuItem("Scrap Breaker/Build Phase 2 Prototype")]
        public static void BuildPhase2()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(SharedGenerated);
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory(Root + "Scenes");
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnsurePipelineAndLightingAssets(out var litMat, out var skyMat, out var volumeProfile);

            // Cold Night Lighting + Skybox + Global Volume (Bloom + ACES Tonemapping + ColorAdjustments)
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = Hex("7FA6D9");
            moon.intensity = 0.85f;
            moon.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            moon.shadows = LightShadows.Soft;
            RenderSettings.sun = moon;
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("1D2D4D");
            RenderSettings.ambientEquatorColor = Hex("162138");
            RenderSettings.ambientGroundColor = Hex("0C111C");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Hex("101A2E");
            RenderSettings.fogDensity = 0.0065f;

            SpawnLamp("Hub_SafeGreen", new Vector3(4.5f, 3.2f, -1.5f), "2CE89B", 6f, 12f);
            SpawnLamp("Hub_WorkWarm", new Vector3(-1.5f, 3.2f, 1.5f), "FFF2CC", 12f, 12f);
            SpawnLamp("Titan_PlazaCyan", new Vector3(0f, 6.5f, 60f), "56BED1", 14f, 24f);

            var globalVolume = new GameObject("ColdNight_GlobalVolume").AddComponent<Volume>();
            globalVolume.isGlobal = true;
            globalVolume.sharedProfile = volumeProfile;

            // Ground & perimeter walls using world-space weathered PBR (zero plastic flatness or UV stretching!)
            var pavingMat = LoadOrCreateMaterial(Generated + "Phase2_PavingMat.mat", "ScrapBreaker/IndustrialWorldPBR");
            pavingMat.SetColor("_BaseColor", Hex("1A2029"));
            pavingMat.SetColor("_AltColor", Hex("10141B"));
            pavingMat.SetFloat("_Metallic", 0.04f);
            pavingMat.SetFloat("_Smoothness", 0.16f);
            pavingMat.SetFloat("_SmoothnessVar", 0.42f);
            pavingMat.SetFloat("_GrainScale", 2.8f);
            pavingMat.SetFloat("_MacroScale", 0.14f);
            pavingMat.SetFloat("_PanelScale", 0.18f);
            pavingMat.SetFloat("_SeamStrength", 0.25f);
            pavingMat.SetFloat("_BumpStrength", 0.45f);
            var wallMat = LoadOrCreateMaterial(Generated + "Phase2_WallMat.mat", "ScrapBreaker/IndustrialWorldPBR");
            wallMat.SetColor("_BaseColor", Hex("29313C"));
            wallMat.SetColor("_AltColor", Hex("191E26"));
            wallMat.SetFloat("_Metallic", 0.72f);
            wallMat.SetFloat("_Smoothness", 0.36f);
            wallMat.SetFloat("_SmoothnessVar", 0.30f);
            wallMat.SetFloat("_GrainScale", 3.0f);
            wallMat.SetFloat("_MacroScale", 0.24f);
            wallMat.SetFloat("_PanelScale", 0.38f);
            wallMat.SetFloat("_SeamStrength", 0.45f);
            wallMat.SetFloat("_BumpStrength", 0.40f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Phase2_Paving";
            floor.layer = 9;
            floor.transform.position = new Vector3(0f, -0.25f, 38f);
            floor.transform.localScale = new Vector3(110f, 0.5f, 120f);
            floor.GetComponent<Renderer>().sharedMaterial = pavingMat;

            void AddWall(string wName, Vector3 pos, Vector3 scale)
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = wName;
                wall.transform.position = pos;
                wall.transform.localScale = scale;
                wall.GetComponent<Renderer>().sharedMaterial = wallMat;
            }
            AddWall("Barrier_West",  new Vector3(-54.5f, 1.5f, 38f), new Vector3(1f, 3f, 120f));
            AddWall("Barrier_East",  new Vector3( 54.5f, 1.5f, 38f), new Vector3(1f, 3f, 120f));
            AddWall("Barrier_South", new Vector3(0f, 1.5f, -21.5f),  new Vector3(110f, 3f, 1f));
            AddWall("Barrier_North", new Vector3(0f, 1.5f,  97.5f),  new Vector3(110f, 3f, 1f));

            // Load GLB helpers
            GameObject LoadModel(string name)
            {
                string path = Root + "Art/Models/" + name + ".glb";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) throw new FileNotFoundException("Missing model: " + path);
                var inst = Object.Instantiate(prefab);
                inst.name = name;
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = litMat;
                string outPrefab = Generated + name + ".prefab";
                var saved = PrefabUtility.SaveAsPrefabAsset(inst, outPrefab);
                Object.DestroyImmediate(inst);
                return saved;
            }

            var hubPrefab = LoadModel("Hub_RecyclingStation");
            var breakerPrefab = LoadModel("Tool_PneumaticBreaker");
            var dronePrefab = LoadModel("Drone_Hauler");
            var c4Prefab = LoadModel("Gadget_C4");
            var cryoPrefab = LoadModel("Gadget_CryoSpray");
            var acidPrefab = LoadModel("Gadget_AcidBomb");
            var blackHolePrefab = LoadModel("Gadget_BlackHole");
            var orbPrefab = LoadModel("Pickup_CompressedOrb");
            var girderPrefab = LoadModel("Scrap_SteelGirder");
            var carPrefab = LoadModel("Scrap_CarWreck");
            var cratePrefab = LoadModel("Scrap_WoodCrate");
            var tirePrefab = LoadModel("Scrap_TireStack");
            var drumPrefab = LoadModel("Scrap_OilDrum");
            var genPrefab = LoadModel("Scrap_Generator");
            var titanPlatePrefab = LoadModel("Titan_OuterPlate");
            var titanCorePrefab = LoadModel("Titan_Core");
            var pMetal = LoadModel("Pickup_MetalChunk");
            var pCircuit = LoadModel("Pickup_CircuitCore");
            var pGold = LoadModel("Pickup_RareGold");

            var hub = (GameObject)PrefabUtility.InstantiatePrefab(hubPrefab);
            hub.transform.position = new Vector3(0f, 0f, -2.5f);
            FitLocalBoxCollider(hub);

            var operatorObj = new GameObject("Operator").AddComponent<FirstPersonController>();
            operatorObj.gameObject.layer = 10;
            var cc = operatorObj.GetComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.31f; cc.center = Vector3.up * 0.9f;
            var cam = new GameObject("Helmet").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.nearClipPlane = 0.035f; cam.fieldOfView = 68f;
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<MasterCeiling>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            operatorObj.view = cam;
            operatorObj.Place(new Vector3(0f, 0.04f, 3f), 0f);

            var boot = new GameObject("Phase2_Bootstrap").AddComponent<Phase2RuntimeBootstrap>();
            boot.player = operatorObj;
            boot.hubTransform = hub.transform;
            boot.breakerModelPrefab = breakerPrefab;
            boot.droneModelPrefab = dronePrefab;
            boot.c4ModelPrefab = c4Prefab;
            boot.cryoModelPrefab = cryoPrefab;
            boot.acidModelPrefab = acidPrefab;
            boot.blackHoleModelPrefab = blackHolePrefab;
            boot.compressedOrbPrefab = orbPrefab;
            boot.loosePickupPrefabs = new[] { pMetal, pCircuit, pGold };

            // Strictly route AudioSource through ColdNight.mixer SFX bus (never bare AudioSource per Art/Audio Spec §5)
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(Root + "Audio/ColdNight.mixer");
            if (!mixer) throw new FileNotFoundException("Missing AudioMixer: " + Root + "Audio/ColdNight.mixer");
            var sfxGroups = mixer.FindMatchingGroups("SFX");
            if (sfxGroups == null || sfxGroups.Length == 0)
                throw new InvalidDataException("ColdNight.mixer missing SFX AudioMixerGroup.");
            boot.sfxSource = boot.gameObject.AddComponent<AudioSource>();
            boot.sfxSource.playOnAwake = false;
            boot.sfxSource.spatialBlend = 0f;
            boot.sfxSource.outputAudioMixerGroup = sfxGroups[0];

            AudioClip LoadSfx(string n)
            {
                string path = Root + "Audio/sfx/" + n + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (!clip) throw new FileNotFoundException("Missing SFX clip: " + path);
                return clip;
            }
            boot.sfxBreakerHit = LoadSfx("sfx_breaker_hit");
            boot.sfxBreakerSlam = LoadSfx("sfx_breaker_slam");
            boot.sfxC4Plant = LoadSfx("sfx_c4_plant");
            boot.sfxC4Beep = LoadSfx("sfx_c4_beep");
            boot.sfxC4Explode = LoadSfx("sfx_c4_explode");
            boot.sfxCryoSpray = LoadSfx("sfx_cryo_spray");
            boot.sfxCryoShatter = LoadSfx("sfx_cryo_shatter");
            boot.sfxAcidSplash = LoadSfx("sfx_acid_splash");
            boot.sfxBlackHolePull = LoadSfx("sfx_blackhole_pull");
            boot.sfxBlackHoleCollapse = LoadSfx("sfx_blackhole_collapse");
            boot.sfxDroneHum = LoadSfx("sfx_drone_hum");
            boot.sfxDroneDeliver = LoadSfx("sfx_drone_deliver");
            boot.sfxTitanPartDown = LoadSfx("sfx_titan_part_down");
            boot.sfxTitanCoreUnlock = LoadSfx("sfx_titan_core_unlock");

            var transforms = new List<Transform>();
            var template = new List<Phase2PartState>();
            int nextId = 1;

            void SpawnPart(GameObject prefab, Vector3 pos, float yaw, int parentObjId, int tier, int hp, int pieces, int price, int kind,
                bool locked = false, bool isTitanPart = false, bool isTitanCore = false, bool isWood = false)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                FitLocalBoxCollider(go);
                transforms.Add(go.transform);
                template.Add(new Phase2PartState
                {
                    id = nextId++, parentObjectId = parentObjId, tier = tier, maxHp = hp, hp = hp,
                    pieces = pieces, unitPrice = price, pickupKind = kind, isLocked = locked,
                    isTitanPart = isTitanPart, isTitanCore = isTitanCore, isWood = isWood,
                    position = new Vec3(pos.x, pos.y, pos.z)
                });
            }

            // Zone A: Ultra-dense T1 Scrap Field (64 parts, 4.5m cluster grid starting right in front of Hub!)
            GameObject[] p2T1 = { cratePrefab, tirePrefab, drumPrefab };
            int p2Pid = 100;
            for (float z = 8f; z <= 18f; z += 5.0f)
            {
                for (float x = -22f; x <= 22f; x += 6.2f)
                {
                    int pid = p2Pid++;
                    for (int k = 0; k < 3; k++)
                    {
                        float ang = k * 2.094f + pid * 0.6f;
                        Vector3 off = k == 0 ? Vector3.zero : new Vector3(Mathf.Cos(ang) * 1.65f, 0f, Mathf.Sin(ang) * 1.65f);
                        int idx = (pid + k) % 3;
                        SpawnPart(p2T1[idx], new Vector3(x, 0f, z) + off, pid * 25f + k * 40f, pid, 1, 35, 4, 8, 0, false, false, false, idx == 0);
                    }
                }
            }
            // Zone A2: Dense T2 Car + Scrap Field (60 parts)
            for (float z = 23f; z <= 31f; z += 7.5f)
            {
                for (float x = -24f; x <= 24f; x += 8.0f)
                {
                    int pid = p2Pid++;
                    Vector3 cPos = new Vector3(x, 0f, z);
                    SpawnPart(carPrefab, cPos, (pid % 2 == 0 ? 8f : -8f), pid, 2, 240, 8, 24, 1);
                    for (int s = 0; s < 3; s++)
                    {
                        float ang = s * 2.094f + pid * 0.5f;
                        Vector3 sub = cPos + new Vector3(Mathf.Cos(ang) * 2.4f, 0f, Mathf.Sin(ang) * 2.2f);
                        int idx = (pid + s) % 3;
                        SpawnPart(p2T1[idx], sub, ang * Mathf.Rad2Deg, pid, 2, 140, 5, 16, 1, false, false, false, idx == 0);
                    }
                }
            }

            // Zone B: Ultra-dense T3 Heavy Steel Girder & Generator Field (60 parts)
            for (float z = 38f; z <= 50f; z += 6.0f)
            {
                for (float x = -26f; x <= 26f; x += 8.5f)
                {
                    if (Mathf.Abs(x) < 7f && z > 48f) continue; // Keep Proto Titan plaza clear
                    int pid = p2Pid++;
                    for (int k = 0; k < 3; k++)
                    {
                        float ang = k * 2.094f + pid * 0.8f;
                        Vector3 off = k == 0 ? Vector3.zero : new Vector3(Mathf.Cos(ang) * 2.1f, 0f, Mathf.Sin(ang) * 2.1f);
                        SpawnPart(k == 1 ? genPrefab : girderPrefab, new Vector3(x, 0f, z) + off, k * 45f, pid, 3, 680, 10, 65, 1);
                    }
                }
            }

            // Zone B Center: 3-Part Prototype Titan Reactor + Locked Central Core
            Vector3 titanOrigin = new Vector3(0f, 0f, 60f);
            int[] outerIds = new int[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 p = titanOrigin + new Vector3(Mathf.Sin(rad) * 2.65f, 0f, Mathf.Cos(rad) * 2.65f);
                outerIds[i] = nextId;
                SpawnPart(titanPlatePrefab, p, ang + 180f, 900, 3, 1800, 20, 140, 2, false, true, false);
            }
            int coreId = nextId;
            SpawnPart(titanCorePrefab, titanOrigin, 0f, 900, 3, 2800, 36, 260, 2, true, false, true);

            boot.partTransforms = transforms.ToArray();
            boot.authoredTemplate = template;
            boot.state.protoTitan.outerPartIds = outerIds;
            boot.state.protoTitan.corePartId = coreId;

            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Failed to save " + ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            Debug.Log("Phase 2 Prototype built: " + template.Count + " parts (Cold Night URP + Mixer + local colliders + BuildSettings).");
        }

        // Transforms all child mesh bounds into root local space so rotated prefabs get tight axis-aligned local BoxColliders.
        static void FitLocalBoxCollider(GameObject root)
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
                Vector3 min = mb.min;
                Vector3 max = mb.max;
                for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                for (int cz = 0; cz < 2; cz++)
                {
                    Vector3 corner = new Vector3(cx == 0 ? min.x : max.x, cy == 0 ? min.y : max.y, cz == 0 ? min.z : max.z);
                    Vector3 p = toRoot.MultiplyPoint3x4(corner);
                    if (!hasBounds) { localBounds = new Bounds(p, Vector3.zero); hasBounds = true; }
                    else localBounds.Encapsulate(p);
                }
            }

            if (hasBounds)
            {
                box.center = localBounds.center;
                box.size = new Vector3(
                    Mathf.Max(0.4f, localBounds.size.x),
                    Mathf.Max(0.4f, localBounds.size.y),
                    Mathf.Max(0.4f, localBounds.size.z));
            }
        }

        static void EnsurePipelineAndLightingAssets(out Material litMat, out Material skyMat, out VolumeProfile volumeProfile)
        {
            var renderer = LoadOrCreateData<UniversalRendererData>(SharedGenerated + "ColdNightRenderer.asset");
            if (renderer.rendererFeatures.Count == 0)
            {
                var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ao.name = "Yard SSAO";
                var fields = new SerializedObject(ao);
                var settings = fields.FindProperty("m_Settings");
                settings.FindPropertyRelative("Intensity").floatValue = 0.45f;
                settings.FindPropertyRelative("Radius").floatValue = 0.35f;
                settings.FindPropertyRelative("DirectLightingStrength").floatValue = 0.25f;
                fields.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.AddObjectToAsset(ao, renderer);
                renderer.rendererFeatures.Add(ao);
                renderer.SetDirty();
            }

            string urpPath = SharedGenerated + "ColdNightURP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpPath);
            if (!pipeline)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, urpPath);
            }
            pipeline.shadowDistance = 65f;
            pipeline.supportsHDR = true;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(pipeline);

            litMat = LoadOrCreateMaterial(SharedGenerated + "ColdNightLit.mat", "Universal Render Pipeline/Lit");
            litMat.SetTexture("_BaseMap", ConfigurePaletteMap("albedo", true));
            litMat.SetTexture("_MetallicGlossMap", ConfigurePaletteMap("metallic_smooth", false));
            litMat.SetTexture("_EmissionMap", ConfigurePaletteMap("emission", true));
            litMat.SetColor("_EmissionColor", Color.white * 1.15f);
            litMat.SetFloat("_Smoothness", 0.72f);
            litMat.SetFloat("_SmoothnessTextureChannel", 0f);
            litMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            litMat.EnableKeyword("_EMISSION");
            litMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            skyMat = LoadOrCreateMaterial(SharedGenerated + "NightSky.mat", "ScrapBreaker/ColdNight");

            volumeProfile = LoadOrCreateData<VolumeProfile>(SharedGenerated + "ColdNightVolume.asset");
            var bloom = GetOrAddVolumeSetting<Bloom>(volumeProfile);
            bloom.threshold.Override(1.35f);
            bloom.intensity.Override(0.22f);
            bloom.scatter.Override(0.58f);
            GetOrAddVolumeSetting<Tonemapping>(volumeProfile).mode.Override(TonemappingMode.ACES);
            var grade = GetOrAddVolumeSetting<ColorAdjustments>(volumeProfile);
            grade.postExposure.Override(0.08f);
            grade.contrast.Override(12f);
            grade.saturation.Override(-8f);
            var vignette = GetOrAddVolumeSetting<Vignette>(volumeProfile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            foreach (var c in volumeProfile.components) EditorUtility.SetDirty(c);
        }

        static Texture2D ConfigurePaletteMap(string id, bool srgb)
        {
            string path = Root + "Art/Textures/palette_" + id + "_512.png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.sRGBTexture = srgb;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!tex) throw new FileNotFoundException("Missing palette texture: " + path);
            return tex;
        }

        static T LoadOrCreateData<T>(string path) where T : ScriptableObject
        {
            var item = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!item)
            {
                item = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(item, path);
            }
            EditorUtility.SetDirty(item);
            return item;
        }

        static Material LoadOrCreateMaterial(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) throw new InvalidDataException("Missing shader: " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static T GetOrAddVolumeSetting<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var item)) return item;
            item = profile.Add<T>(false);
            AssetDatabase.AddObjectToAsset(item, profile);
            return item;
        }

        static void SpawnLamp(string name, Vector3 pos, string hex, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.type = LightType.Point;
            l.transform.position = pos;
            l.color = Hex(hex);
            l.intensity = intensity;
            l.range = range;
        }

        static Color Hex(string code)
        {
            ColorUtility.TryParseHtmlString("#" + code, out var color);
            return color;
        }

        static void RegisterSceneInBuildSettings(string scenePath)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    list[i].enabled = true;
                    found = true;
                    break;
                }
            }
            if (!found) list.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
