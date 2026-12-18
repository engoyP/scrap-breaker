using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ScrapBreaker
{

    public static class Phase1SceneBuilder
    {
        const string Root = "Assets/_Project/";
        const string Generated = Root + "Generated/";
        const string Scene = Root + "Scenes/Phase1.unity";
        static Material palette;
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        // All phases share Art/Models. Only rebuild prefabs for this scene.
        static readonly string[] Phase1Models = {
            "Tool_Hammer", "Tool_CircularSaw", "Vehicle_DumpTrike", "Hub_RecyclingStation",
            "Scrap_WoodCrate", "Scrap_TireStack", "Scrap_OilDrum", "Scrap_CarWreck", "Scrap_Generator",
            "Pickup_MetalChunk", "Pickup_CircuitCore", "Pickup_RareGold"
        };

        [MenuItem("Scrap Breaker/Build Phase 1")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory(Root + "Scenes");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigurePipeline();
            ConfigurePalette();
            models.Clear();
            foreach (string model in Phase1Models)
                ImportModel(Root + "Art/Models/" + model + ".glb");
            var game = new GameObject("Scrap Breaker").AddComponent<GameBootstrap>();
            game.gameObject.AddComponent<HUDController>().game = game;
            game.sound = ConfigureAudio(game.gameObject);
            game.tool = game.gameObject.AddComponent<ToolController>();
            game.tool.tools = new[] {Tool("Hammer",1,20,.8f,2.65f), Tool("CircularSaw",2,110,0,3)};
            game.cards = Cards();
            game.pickups = new[] {models["Pickup_MetalChunk"],models["Pickup_CircuitCore"],models["Pickup_RareGold"]};
            game.player = Player();
            game.sparks = Sparks();
            Lighting();
            Yard(game);
            Layout(game);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new IOException(Scene);
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(s => string.Equals(s.path,Scene,StringComparison.OrdinalIgnoreCase));
            if (index < 0) scenes.Add(new EditorBuildSettingsScene(Scene,true));
            else scenes[index].enabled = true;
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"Phase 1 built: {game.parts.Length} parts, {models.Count} models. Press Play.");
        }

        static T Require<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new FileNotFoundException(typeof(T).Name + " missing at " + path);
            return asset;
        }

        static T Data<T>(string name) where T : ScriptableObject
        {
            string path = Generated + name + ".asset";
            var item = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!item)
            {
                item = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(item,path);
            }
            EditorUtility.SetDirty(item);
            return item;
        }

        static Material Surface(string name, string shader)
        {
            string path = Generated + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                var program = Shader.Find(shader);
                if (!program) throw new InvalidDataException("Missing shader " + shader);
                material = new Material(program);
                AssetDatabase.CreateAsset(material,path);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void ConfigurePipeline()
        {
            var renderer = Data<UniversalRendererData>("ColdNightRenderer");
            if (renderer.rendererFeatures.Count == 0)
            {
                var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ao.name = "Yard SSAO";
                var fields = new SerializedObject(ao);
                var settings = fields.FindProperty("m_Settings");
                settings.FindPropertyRelative("Intensity").floatValue = .45f;
                settings.FindPropertyRelative("Radius").floatValue = .35f;
                settings.FindPropertyRelative("DirectLightingStrength").floatValue = .25f;
                fields.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.AddObjectToAsset(ao, renderer);
                renderer.rendererFeatures.Add(ao);
                renderer.SetDirty();
            }
            string path = Generated + "ColdNightURP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (!pipeline)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline,path);
            }
            pipeline.shadowDistance = 65;
            pipeline.supportsHDR = true;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(pipeline);
        }

        static Texture2D Map(string id, bool srgb)
        {
            var path = Root + "Art/Textures/palette_" + id + "_512.png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = srgb;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return Require<Texture2D>(path);
        }

        static void ConfigurePalette()
        {
            palette = Surface("ColdNightLit","Universal Render Pipeline/Lit");
            palette.SetTexture("_BaseMap",Map("albedo",true));
            palette.SetTexture("_MetallicGlossMap",Map("metallic_smooth",false));
            palette.SetTexture("_EmissionMap",Map("emission",true));
            palette.SetColor("_EmissionColor",Color.white * 2.2f);
            palette.SetFloat("_Smoothness",1);
            palette.SetFloat("_SmoothnessTextureChannel",0);
            palette.EnableKeyword("_METALLICSPECGLOSSMAP");
            palette.EnableKeyword("_EMISSION");
            palette.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        static void ImportModel(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var root = Object.Instantiate(Require<GameObject>(path));
            root.name = name;
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length != 1 || !filters[0].sharedMesh)
                throw new InvalidDataException("Expected a single Blender mesh in " + path);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterial = palette;
            models.Add(name, PrefabUtility.SaveAsPrefabAsset(root, Generated + name + ".prefab"));
            Object.DestroyImmediate(root);
        }

        static GameObject Place(string name, Vector3 pos)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(models[name]);
            obj.transform.position = pos;
            return obj;
        }

        static ToolData Tool(string name, int level, float damage, float delay, float reach)
        {
            var data = Data<ToolData>(name);
            data.model = models["Tool_" + name];
            data.level = level;
            data.damage = damage;
            data.interval = delay;
            data.range = reach;
            return data;
        }

        static PerkData[] Cards()
        {
            string[] titles = {"增压冲击","磁场延伸","精密分拣","冷却鳍片","动力步伐","加高护栏"};
            string[] details = {"工具伤害 +15%","拾取范围 +1 米","交付收益 +5%（最高 +15%）","圆锯每秒多散热 8%","移动速度 +10%","车斗容量 +16"};
            var cards = new PerkData[titles.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                var card = Data<PerkData>("Card_" + (Perk)i);
                card.id = (Perk)i;
                card.title = titles[i];
                card.description = details[i];
                cards[i] = card;
            }
            return cards;
        }

        static AudioManager ConfigureAudio(GameObject host)
        {
            var manager = host.AddComponent<AudioManager>();
            manager.mixer = Require<AudioMixer>(Root + "Audio/ColdNight.mixer");
            foreach (var group in new[] {"Music/MusicDuck","UI","Ambience","SFX"})
                if (manager.mixer.FindMatchingGroups("Master/" + group).Length != 1)
                    throw new InvalidDataException("Missing mixer group " + group);
            AudioClip Music(string id) => Require<AudioClip>(Root + "Audio/bgm/bgm_" + id + ".ogg");
            AudioClip Fx(string id) => Require<AudioClip>(Root + "Audio/sfx/sfx_" + id + ".wav");
            manager.music = new[] {Music("hub_chill"),Music("ruins_t1_t2_base"),Music("ruins_t1_t2_intense")};
            manager.wood = new[] {Fx("hit_wood_01"),Fx("hit_wood_02"),Fx("hit_wood_03")};
            manager.metal = new[] {Fx("hit_metal_01"),Fx("hit_metal_02"),Fx("hit_metal_03")};
            manager.blocked = new[] {Fx("hit_blocked_01"),Fx("hit_blocked_02")};
            manager.saw = Fx("saw_loop");
            manager.burst = Fx("break_burst");
            manager.pip = Fx("pickup_pip");
            manager.full = Fx("bag_full");
            manager.tick = Fx("sell_coin_tick");
            manager.complete = Fx("sell_complete");
            manager.appear = Fx("perk_appear");
            manager.select = Fx("perk_select");
            return manager;
        }

        static FirstPersonController Player()
        {
            var player = new GameObject("Operator").AddComponent<FirstPersonController>();
            player.gameObject.layer = 10;
            var body = player.GetComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = .31f;
            body.center = Vector3.up * .9f;
            var view = new GameObject("Helmet").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.nearClipPlane = .035f;
            view.fieldOfView = 68;
            view.gameObject.AddComponent<AudioListener>();
            view.gameObject.AddComponent<MasterCeiling>();
            view.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            player.view = view;
            player.Place(new Vector3(0,.04f,2),0);
            return player;
        }

        static Color Hex(string code)
        {
            ColorUtility.TryParseHtmlString("#" + code,out var color);
            return color;
        }

        static Light Lamp(string name, LightType type, Vector3 point, string color, float power)
        {
            var lamp = new GameObject(name).AddComponent<Light>();
            lamp.type = type;
            lamp.transform.position = point;
            lamp.color = Hex(color);
            lamp.intensity = power;
            lamp.range = 12;
            return lamp;
        }

        static T Setting<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var item)) return item;
            item = profile.Add<T>(false);
            AssetDatabase.AddObjectToAsset(item, profile);
            return item;
        }

        static void Lighting()
        {
            var sun = Lamp("Moon",LightType.Directional,Vector3.up*10,"7FA6D9",.85f);
            sun.transform.rotation = Quaternion.Euler(42,-35,0);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.skybox = Surface("NightSky","ScrapBreaker/ColdNight");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("1D2D4D");
            RenderSettings.ambientEquatorColor = Hex("162138");
            RenderSettings.ambientGroundColor = Hex("0C111C");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Hex("101A2E");
            RenderSettings.fogDensity = .0065f;
            Lamp("Arrival",LightType.Point,new Vector3(5,3,0),"2CE89B",6);
            Lamp("Work light",LightType.Point,new Vector3(-1,3,2),"FFF2CC",14);
            var volume = new GameObject("Cold Night").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = Data<VolumeProfile>("ColdNightVolume");
            volume.sharedProfile = profile;
            var bloom = Setting<Bloom>(profile);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(.42f);
            bloom.scatter.Override(.62f);
            Setting<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            var grade = Setting<ColorAdjustments>(profile);
            grade.postExposure.Override(.15f);
            grade.contrast.Override(8);
            grade.saturation.Override(6);
            foreach (var setting in profile.components) EditorUtility.SetDirty(setting);
        }

        static ParticleSystem Sparks()
        {
            var sparks = new GameObject("Break chips").AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 64;
            main.startLifetime = .35f;
            main.startSpeed = 3;
            main.startSize = .06f;
            main.startColor = Hex("FF9F1C");
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .15f;
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                Surface("BreakChips","Universal Render Pipeline/Particles/Unlit");
            return sparks;
        }

        static GameObject SolidBlock(string name, Vector3 center, Vector3 size, string color,
            float metallic = .72f, float smoothness = .5f)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.position = center;
            block.transform.localScale = size;
            var material = Surface("Yard_" + color,"Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor",Hex(color));
            material.SetFloat("_Metallic",metallic);
            material.SetFloat("_Smoothness",smoothness);
            block.GetComponent<Renderer>().sharedMaterial = material;
            return block;
        }

        // Pack decorative geometry into shared palette meshes at build time. No
        // colliders, per-panel materials, runtime scripts or additional lights.
        sealed class YardTrim
        {
            readonly Mesh cube;
            readonly List<CombineInstance> blocks = new List<CombineInstance>();
            readonly List<Vector2> uv = new List<Vector2>();

            public YardTrim(Mesh cube) => this.cube = cube;

            public void Box(int cell, Vector3 center, Vector3 size, Vector3 angles = default)
            {
                blocks.Add(new CombineInstance {
                    mesh = cube, transform = Matrix4x4.TRS(center, Quaternion.Euler(angles), size)
                });
                // palette_map.json uses an 8 x 8 grid, numbered from the upper left.
                var point = new Vector2((cell % 8 + .5f) / 8, 1 - (cell / 8 + .5f) / 8);
                for (int i = 0; i < cube.vertexCount; i++) uv.Add(point);
            }

            public Mesh Bake(string name)
            {
                string path = Generated + name + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (!mesh)
                {
                    mesh = new Mesh {name = name};
                    AssetDatabase.CreateAsset(mesh,path);
                }
                mesh.Clear();
                mesh.CombineMeshes(blocks.ToArray());
                mesh.SetUVs(0,uv);
                EditorUtility.SetDirty(mesh);
                blocks.Clear();
                uv.Clear();
                return mesh;
            }
        }

        static Transform Decor(Mesh mesh, Vector3 position, float yaw = 0, bool castShadows = true)
        {
            var item = new GameObject(mesh.name);
            item.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = palette;
            if (!castShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return item.transform;
        }

        static Transform BeaconShutter(YardTrim trim, Transform vehicle)
        {
            // Two rotating louvers reveal the fixed amber lens through opposite
            // windows. The GLB stays rigid and no dynamic spot light is needed.
            for (int i = 0; i < 12; i++)
            {
                if (i % 6 >= 3) continue;
                var angle = new Vector3(0,i * 30,0);
                var center = Quaternion.Euler(angle) * Vector3.forward * .116f;
                trim.Box(13,center,new Vector3(.063f,.118f,.011f),angle);
            }
            var shutter = Decor(trim.Bake("Beacon shutter"),Vector3.zero,castShadows:false);
            shutter.SetParent(vehicle,false);
            // Lens centre in the bottom-centred, Y-up DumpTrike export.
            shutter.localPosition = new Vector3(0,2.266f,.3733f);
            return shutter;
        }

        static void RoadMarkings(YardTrim trim, Vector3 unload)
        {
            // Recessed-looking dark lane between two concrete service pads.
            trim.Box(3,new Vector3(1,.003f,-1),new Vector3(23,.006f,13));
            trim.Box(1,new Vector3(6,.003f,35),new Vector3(5.9f,.006f,59));
            for (int side = -1; side <= 1; side += 2)
            {
                float pad = side < 0 ? -7.5f : 17.5f;
                trim.Box(2,new Vector3(pad,.003f,45),new Vector3(16,.006f,39));
                for (int row = 0; row < 4; row++)
                {
                    float z = 30 + row * 10;
                    trim.Box(1,new Vector3(pad,.008f,z-4),new Vector3(16,.004f,.055f));
                    for (int edge = -1; edge <= 1; edge += 2)
                        trim.Box(58,new Vector3(pad + edge*7,.009f,z),new Vector3(.09f,.006f,5.8f));
                }
                for (int i = 1; i <= 12; i++)
                    trim.Box(32,new Vector3(6+side*2.6f,.012f,i*5),new Vector3(.1f,.024f,3));
                for (int i = 0; i < 2; i++)
                    trim.Box(32,new Vector3(6+side*.63f,.015f,22.5f+i),new Vector3(1.29f,.01f,.19f),
                        new Vector3(0,side*25,0));
            }
            Decor(trim.Bake("ServiceAprons"),Vector3.zero,castShadows:false);

            // The outside edge of the emerald frame is the exact 7.2 x 5.4 m sell zone.
            trim.Box(6,new Vector3(0,.01f,0),new Vector3(7.2f,.018f,5.4f));
            for (int side = -1; side <= 1; side += 2)
            {
                trim.Box(43,new Vector3(side*3.53f,.023f,0),new Vector3(.14f,.008f,5.4f));
                trim.Box(43,new Vector3(0,.023f,side*2.63f),new Vector3(6.92f,.008f,.14f));
                for (int i = -1; i <= 1; i++)
                    trim.Box(57,new Vector3(side*.56f,.023f,i),new Vector3(1.14f,.008f,.17f),
                        new Vector3(0,-side*25,0));
                for (int i = -3; i <= 3; i++)
                    trim.Box(4,new Vector3(side*2.6f,.023f,i*.64f),new Vector3(.88f,.008f,.3f),
                        new Vector3(0,-side*20,0));
            }
            Decor(trim.Bake("Unload deck"),unload,castShadows:false);
        }

        static void TierGate(YardTrim trim)
        {
            // Carry the gate on the perimeter masts. Only scanner lines reach
            // the pavement so that even the two shoulders stay fully traversable.
            for (int i = 0; i < 26; i++)
                trim.Box(13,new Vector3(-37.5f+i*3,6.35f,0),new Vector3(3.36f,.13f,.4f),
                    new Vector3(0,0,i%2 == 0 ? 26.565f : -26.565f));
            trim.Box(5,new Vector3(6,6.35f,0),new Vector3(3,1.56f,1.04f));
            for (int side = -1; side <= 1; side += 2)
            {
                trim.Box(4,new Vector3(0,6.35f+side*.75f,0),new Vector3(78,.22f,.96f));
                float x = 6 + side*3.8f;
                trim.Box(4,new Vector3(x,4.05f,0),new Vector3(.46f,3.12f,.85f));
                trim.Box(32,new Vector3(x,2.6f,0),new Vector3(.56f,.24f,.96f));
                trim.Box(44,new Vector3(x,1.25f,0),new Vector3(.036f,2.5f,.036f));
                trim.Box(44,new Vector3(x,.02f,0),new Vector3(.52f,.018f,.52f));
                var slope = new Vector3(0,0,-side*45);
                trim.Box(13,new Vector3(x-side*.72f,4.85f,0),new Vector3(2.12f,.36f,.84f),slope);
                trim.Box(44,new Vector3(x-side*.86f,4.71f,0),new Vector3(2,.08f,.68f),slope);
                trim.Box(44,new Vector3(x-side*.27f,3.41f,0),new Vector3(.08f,1.38f,.68f));
                trim.Box(44,new Vector3(6+side*1.12f,5.45f,0),new Vector3(2.22f,.08f,.68f));

                // Back-to-back segment signs, T2 outbound and T1 on return.
                int cell = side < 0 ? 44 : 52;
                float z = side*.55f, letter = 6 + side*.56f, digit = 6 - side*.56f;
                trim.Box(cell,new Vector3(letter,6.83f,z),new Vector3(.88f,.16f,.06f));
                trim.Box(cell,new Vector3(letter,6.27f,z),new Vector3(.16f,.96f,.06f));
                if (side < 0)
                {
                    for (int i = -1; i <= 1; i++)
                        trim.Box(cell,new Vector3(digit,6.35f+i*.48f,z),new Vector3(.84f,.16f,.06f));
                    for (int i = -1; i <= 1; i += 2)
                        trim.Box(cell,new Vector3(digit+i*.34f,6.35f+i*.24f,z),new Vector3(.16f,.32f,.06f));
                }
                else
                {
                    trim.Box(cell,new Vector3(digit,6.35f,z),new Vector3(.16f,1.12f,.06f));
                    trim.Box(cell,new Vector3(digit+.21f,6.83f,z),new Vector3(.26f,.16f,.06f));
                }
            }
            Decor(trim.Bake("T1-T2 Gantry"),new Vector3(0,0,25));
        }

        static void Floodlights(YardTrim trim)
        {
            trim.Box(13,new Vector3(0,.28f,0),new Vector3(.82f,.56f,.82f));
            trim.Box(58,new Vector3(0,3.35f,0),new Vector3(.28f,6.7f,.28f));
            trim.Box(4,new Vector3(0,6.2f,.74f),new Vector3(.24f,.2f,1.7f));
            trim.Box(4,new Vector3(0,5.7f,.65f),new Vector3(.14f,.14f,1.64f),new Vector3(-38,0,0));
            var tilt = new Vector3(32,0,0);
            var head = new Vector3(0,6.2f,1.62f);
            trim.Box(13,head,new Vector3(2.28f,.94f,.32f),tilt);
            for (int col = -1; col <= 1; col += 2)
                for (int row = -1; row <= 1; row += 2)
                    trim.Box(51,head+Quaternion.Euler(tilt)*new Vector3(col*.54f,row*.19f,.18f),
                        new Vector3(.92f,.24f,.06f),tilt);
            var mast = trim.Bake("Perimeter floodlight");
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = -1; i <= 1; i++)
                    Decor(mast,new Vector3(39*side,2,25+30*i),-90*side);
                Decor(mast,new Vector3(16*side,2,74),180);
                Decor(mast,new Vector3(16*side,2,-14));
            }
        }

        static void Yard(GameBootstrap game)
        {
            var paving = SolidBlock("Paving",new Vector3(0,-.25f,30),new Vector3(80,.5f,90),"141B29",.05f,.25f);
            paving.layer = 9;
            for (int side = -1; side <= 1; side += 2)
            {
                SolidBlock("Barrier",new Vector3(39*side,1,30),new Vector3(1,2,90),"38465A");
                SolidBlock("Barrier",new Vector3(0,1,30+44*side),new Vector3(80,2,1),"38465A");
            }
            var station = Place("Hub_RecyclingStation",new Vector3(0,0,-2.4f));
            var hubBox = station.AddComponent<BoxCollider>();
            hubBox.center = new Vector3(0,1.7f,0);
            hubBox.size = new Vector3(6.5f,3.4f,3.8f);
            game.terminal = new GameObject("Delivery").AddComponent<ShopTerminal>();
            game.terminal.transform.position = Vector3.zero;
            game.platform = new GameObject("Unload").AddComponent<HubUnloadZone>();
            game.platform.transform.position = new Vector3(7,0,0);
            var trim = new YardTrim(paving.GetComponent<MeshFilter>().sharedMesh);
            RoadMarkings(trim,game.platform.transform.position);
            TierGate(trim);
            Floodlights(trim);
            var trike = Place("Vehicle_DumpTrike",new Vector3(-6,0,2));
            trike.layer = 8;
            var shell = trike.AddComponent<BoxCollider>();
            shell.center = Vector3.up * .7f;
            shell.size = new Vector3(1.65f,1.4f,2.78f);
            game.trike = trike.AddComponent<DumpTrikeController>();
            game.trike.garage = trike.transform.position;
            game.trike.beaconShutter = BeaconShutter(trim,trike.transform);
            trike.SetActive(false);
        }

        // Retain the original GLB hit volumes in metres, including the underside
        // pivot. Mesh revisions and visual yaw must not affect raycasts or driving.
        static Vector3 ScrapSize(string model) => model switch
        {
            "WoodCrate" => new Vector3(1.024f,1.006f,1.068f),
            "TireStack" => new Vector3(1.0174484f,.91867256f,1.0173138f),
            "OilDrum" => new Vector3(.796f,1.0680001f,.796f),
            "CarWreck" => new Vector3(1.88f,1.6042247f,4.2135f),
            "Generator" => new Vector3(1.9f,1.536f,1.15f),
            _ => throw new InvalidDataException("Missing scrap dimensions for " + model)
        };

        static float ScrapYaw(string model, int id)
        {
            // Long wrecks stay close to their facing. Round props can spin freely.
            float range = model switch { "CarWreck" => 3, "Generator" => 6, "WoodCrate" => 8, _ => 180 };
            const int yardSeed = 0x59415244;
            float heading = RunSeed.Index(yardSeed,id,1,5) == 4 ? 0 : 180;
            return heading + range * (RunSeed.Index(yardSeed,id,0,2001) - 1000) / 1000f;
        }

        static void Layout(GameBootstrap game)
        {
            var parts = new List<ScrapPart>();
            void Spawn(string model, float x, float z, int hp, int pieces, int price, int pickup, bool starter = false)
            {
                var item = new GameObject("Scrap_" + model);
                item.transform.position = new Vector3(x,0,z);
                var visual = Place(item.name,Vector3.zero);
                visual.transform.SetParent(item.transform,false);
                if (!starter) visual.transform.Rotate(0,ScrapYaw(model,parts.Count+1),0,Space.World);
                var box = item.AddComponent<BoxCollider>();
                box.size = ScrapSize(model);
                box.center = Vector3.up * (box.size.y * .5f);
                var data = Data<ScrapObjectData>(model + (starter ? "_Intro" : ""));
                data.tier = price >= 20 ? 2 : 1;
                data.wood = model == "WoodCrate";
                data.hp = hp;
                data.pieces = pieces;
                data.price = price;
                data.pickup = pickup;
                var part = item.AddComponent<ScrapPart>();
                part.data = data;
                part.state = new PartState { id = parts.Count + 1, hp = hp };
                parts.Add(part);
            }
            Spawn("WoodCrate",-.85f,7,60,6,5,0,true);
            Spawn("WoodCrate",.85f,7,60,6,5,0,true);
            string[] light = {"WoodCrate","TireStack","OilDrum"};
            for (int i = 0; i < 15; i++)
                Spawn(light[i%3], -12 + i%5 * 3.5f, 11 + i/5 * 5, 60 + 20*(i%3),5,10,0);
            for (int i = 0; i < 14; i++)
            {
                int lane = i%4;
                Spawn(i%2 == 0 ? "CarWreck" : "Generator",lane < 2 ? -12 + lane*9 : 12 + (lane-2)*8,
                    30 + i/4*10, i%2 == 0 ? 660 : 480, 15, 30, 1+i%2);
            }
            game.parts = parts.ToArray();
        }
    }
}
