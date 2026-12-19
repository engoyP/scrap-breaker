using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using static ScrapBreaker.Phase3.Phase3RuntimeBootstrap;

namespace ScrapBreaker.Phase3
{
    // Driven only by the bootstrap. No second camera, independent Update, timeline asset
    // or simulation clock. All shot times are absolute, including the drone wake samples.
    internal sealed class Phase3VictoryCutscene : System.IDisposable
    {
        const float OrbitAt = 5f, FlyAt = 13f, HubAt = 19f, EndAt = 26f, DetonateAt = 1.45f;
        const float Scope = 2.39f, Width = 1920f, Height = Width / Scope;
        static readonly Vector3 Plaza = new Vector3(0, 2.5f, 14);
        static readonly Vector3 Reactor = Plaza + Vector3.up * 6.24f;
        static readonly Color Amber = new Color(1, .76f, .37f);
        static readonly Color Aqua = new Color(.32f, .94f, 1);
        static readonly Color White = new Color(.92f, .97f, 1);
        static readonly Color Slate = new Color(.022f, .055f, .089f, .94f);
        static readonly Color GoldBeam = new Color(1f, .52f, .085f);
        static readonly Color BlueBeam = new Color(.05f, .78f, 1f);

        readonly Phase3RuntimeBootstrap game;
        readonly Camera eye;
        readonly Transform head, stage, reactor;
        readonly Canvas hud, overlay;
        readonly AudioSource cue;
        readonly Light flash;
        readonly ParticleSystem sparks, embers;
        readonly LineRenderer[] rings = new LineRenderer[3];
        readonly LineRenderer column;
        readonly Vector3[] circle = new Vector3[96];
        readonly LineRenderer[] trails = new LineRenderer[4];
        readonly Transform[] engines;
        readonly DronePose[] formation = new DronePose[4];

        // The four prewarmed Haulers double as ceremonial escorts, even on a no-drone run.
        // Only their presentation moves. Drone jobs, cargo and ownership remain untouched.
        struct DronePose
        {
            public Transform model;
            Vector3 position, scale;
            Quaternion rotation;
            bool visible;

            public void Capture()
            {
                position = model.position;
                rotation = model.rotation;
                scale = model.localScale;
                visible = model.gameObject.activeSelf;
                model.gameObject.SetActive(false);
            }

            public void Restore()
            {
                if (!model) return;
                model.SetPositionAndRotation(position, rotation);
                model.localScale = scale;
                model.gameObject.SetActive(visible);
            }
        }

        Transform parent;
        Vector3 localPosition, localScale;
        Quaternion localRotation;
        float fov;
        GameObject tool;
        bool showTool, controllerEnabled, hudEnabled;
        double time;
        int shot;
        public bool Playing { get; private set; }

        public Phase3VictoryCutscene(Phase3RuntimeBootstrap owner, Canvas gameplayCanvas,
            List<Transform> haulers, Transform[] thrusters, Material beam)
        {
            game = owner;
            eye = owner.player.view;
            head = eye.transform;
            hud = gameplayCanvas;
            engines = thrusters;
            stage = new GameObject("Victory | First light").transform;
            stage.SetParent(owner.transform, false);
            stage.gameObject.SetActive(false);
            cue = stage.gameObject.AddComponent<AudioSource>();
            cue.playOnAwake = false;
            cue.spatialBlend = 0;
            cue.outputAudioMixerGroup = owner.sfxSource.outputAudioMixerGroup;

            // The live core is already dead. This visual replica has no gameplay contact.
            reactor = Object.Instantiate(owner.titanPrefabs[2], stage, false).transform;
            var reactorCol = reactor.GetComponent<BoxCollider>();
            if (reactorCol) reactorCol.enabled = false;
            flash = stage.gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.shadows = LightShadows.None;
            flash.range = 34;
            stage.position = Reactor;
            sparks = Burst(owner.hitSparks, 16, .95f, .18f, BlueBeam);
            embers = Burst(owner.hitBurst, 8, 1.65f, .55f, GoldBeam);
            for (int i = 0; i < circle.Length; i++)
            {
                float a = 2f * Mathf.PI * i / circle.Length;
                circle[i] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            }
            for (int i = 0; i < rings.Length; i++)
            {
                rings[i] = Line(owner.weaponRingMaterial ? owner.weaponRingMaterial : beam, circle.Length);
                rings[i].loop = true;
                rings[i].useWorldSpace = false;
                rings[i].SetPositions(circle);
            }
            column = Line(beam, 2);
            column.SetPosition(0, Plaza);
            column.SetPosition(1, Reactor + Vector3.up * 58);
            for (int i = 0; i < formation.Length; i++)
            {
                formation[i].model = haulers[i];
                var line = trails[i] = Line(beam, 6);
                line.startWidth = .26f;
                line.endWidth = .018f;
                line.startColor = i < 2 ? GoldBeam : BlueBeam;
                line.endColor = Color.clear;
            }
            overlay = new GameObject("Victory | Scope", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            overlay.transform.SetParent(owner.transform, false);
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 20;
            BuildOverlay();
            overlay.gameObject.SetActive(false);
        }

        ParticleSystem Burst(ParticleSystem prefab, float speed, float life, float size, Color tint)
        {
            var ps = Object.Instantiate(prefab, stage, false);
            ps.transform.localPosition = Vector3.zero;
            var main = ps.main;
            main.playOnAwake = false;
            main.useUnscaledTime = true;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .4f, speed);
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * .6f, life);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .45f, size);
            main.startColor = tint;
            return ps;
        }

        LineRenderer Line(Material mat, int count)
        {
            var line = new GameObject("Victory | Energy").AddComponent<LineRenderer>();
            line.transform.SetParent(stage, false);
            line.sharedMaterial = mat;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.useWorldSpace = true;
            line.positionCount = count;
            return line;
        }

        public void Begin(GameObject equipped, int cleared, double seconds)
        {
            PrepareTotals(cleared, seconds);
            CaptureSky();
            parent = head.parent;
            localPosition = head.localPosition;
            localRotation = head.localRotation;
            localScale = head.localScale;
            fov = eye.fieldOfView;
            controllerEnabled = game.player.enabled;
            tool = equipped;
            showTool = tool.activeSelf;
            hudEnabled = hud.enabled;
            for (int i = 0; i < formation.Length; i++) formation[i].Capture();

            Playing = true;
            game.player.enabled = false;
            tool.SetActive(false);
            head.SetParent(null, true);
            hud.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            overlay.gameObject.SetActive(true);
            stage.gameObject.SetActive(true);
            Restart();
        }

        void Restart()
        {
            cue.Stop();
            time = 0;
            shot = -1;
            Dawn(0);
            Layout();
            ShowShot(0);
            Draw(0);
        }

        // Return true only on an explicit exit. The last frame holds for reading.
        public bool Tick(float dt)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space)) return true;
            if (skipGroup.alpha > 0 && Clicked(skip, White)) return true;
            if (summary.alpha >= .98f)
            {
                if (Clicked(resume, Aqua)) return true;
                if (Clicked(replay, White)) { Restart(); return false; }
            }
            if (screenWidth != Screen.width || screenHeight != Screen.height)
            {
                Layout();
                if (time >= EndAt) Home(1);
            }
            if (time >= EndAt) return false;

            double previous = time;
            time = System.Math.Min(EndAt, time + Mathf.Min(dt, .1f));
            int next = time < OrbitAt ? 0 : time < FlyAt ? 1 : time < HubAt ? 2 : 3;
            if (shot != next) ShowShot(next);
            if (previous < DetonateAt && time >= DetonateAt)
            {
                sparks.Emit(192);
                embers.Emit(128);
                Play(game.sfxTitanCoreUnlock, .38f);
            }
            Draw((float)time);
            return false;
        }

        void Play(AudioClip clip, float volume)
        {
            if (!clip || cue.isPlaying) return;
            cue.clip = clip;
            cue.volume = volume;
            cue.pitch = .96f;
            cue.Play();
        }

        public void Stop()
        {
            if (!Playing) return;
            Playing = false;
            RestoreSky();
            if (head)
            {
                head.SetParent(parent, false);
                head.SetLocalPositionAndRotation(localPosition, localRotation);
                head.localScale = localScale;
                eye.fieldOfView = fov;
            }
            if (game.player) game.player.enabled = controllerEnabled;
            if (tool) tool.SetActive(showTool);
            if (hud) hud.enabled = hudEnabled;
            for (int i = 0; i < formation.Length; i++) formation[i].Restore();
            if (cue) cue.Stop();
            if (stage) stage.gameObject.SetActive(false);
            if (overlay) overlay.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Stop();
            if (dawnSky) Object.Destroy(dawnSky);
            if (overlay) Object.Destroy(overlay.gameObject);
            if (stage) Object.Destroy(stage.gameObject);
        }

        // Work on a private copy of ColdNight. Never write into the project's shared material.
        static readonly int[] SkyIds =
        {
            Shader.PropertyToID("_ZenithColor"), Shader.PropertyToID("_MidSkyColor"),
            Shader.PropertyToID("_HorizonColor"), Shader.PropertyToID("_IndustrialGlow"),
            Shader.PropertyToID("_MoonColor")
        };
        static readonly int MoonDir = Shader.PropertyToID("_MoonDir");
        static readonly Color[] Morning =
        {
            new Color(.18f,.40f,.64f), new Color(.47f,.71f,.84f), new Color(1f,.78f,.57f),
            new Color(1f,.55f,.24f), new Color(1f,.91f,.68f)
        };
        readonly Color[] night = new Color[SkyIds.Length];
        Color sky, equator, ground, fog, moonColor;
        Light moon;
        Quaternion moonRotation;
        float moonPower;
        Material originalSky, dawnSky;

        void CaptureSky()
        {
            sky = RenderSettings.ambientSkyColor;
            equator = RenderSettings.ambientEquatorColor;
            ground = RenderSettings.ambientGroundColor;
            fog = RenderSettings.fogColor;
            moon = RenderSettings.sun;
            if (moon)
            {
                moonColor = moon.color;
                moonPower = moon.intensity;
                moonRotation = moon.transform.rotation;
            }
            originalSky = RenderSettings.skybox;
            if (!originalSky) return;
            if (!dawnSky || dawnSky.shader != originalSky.shader)
            {
                if (dawnSky) Object.Destroy(dawnSky);
                dawnSky = new Material(originalSky) { hideFlags = HideFlags.DontSave };
            }
            else dawnSky.CopyPropertiesFromMaterial(originalSky);
            for (int i = 0; i < SkyIds.Length; i++)
                if (originalSky.HasProperty(SkyIds[i])) night[i] = originalSky.GetColor(SkyIds[i]);
            RenderSettings.skybox = dawnSky;
        }

        void Dawn(float t)
        {
            RenderSettings.ambientSkyColor = Color.Lerp(sky, new Color(.52f,.67f,.81f), t);
            RenderSettings.ambientEquatorColor = Color.Lerp(equator, new Color(.49f,.42f,.37f), t);
            RenderSettings.ambientGroundColor = Color.Lerp(ground, new Color(.17f,.19f,.23f), t);
            RenderSettings.fogColor = Color.Lerp(fog, new Color(.77f,.73f,.68f), t);
            if (moon)
            {
                moon.color = Color.Lerp(moonColor, new Color(1f,.81f,.61f), t);
                moon.intensity = Mathf.Lerp(moonPower, 2.25f, t);
                // Place the disc just beyond the station beacon, clear of the ledger.
                moon.transform.rotation = Quaternion.Slerp(moonRotation, Quaternion.Euler(13,52,0), t);
            }
            if (!originalSky || !dawnSky) return;
            for (int i = 0; i < SkyIds.Length; i++)
                if (dawnSky.HasProperty(SkyIds[i])) dawnSky.SetColor(SkyIds[i], Color.Lerp(night[i], Morning[i], t));
            if (moon && dawnSky.HasProperty(MoonDir)) dawnSky.SetVector(MoonDir, -moon.transform.forward);
        }

        void RestoreSky()
        {
            RenderSettings.skybox = originalSky;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.fogColor = fog;
            if (!moon) return;
            moon.color = moonColor;
            moon.intensity = moonPower;
            moon.transform.rotation = moonRotation;
        }

        static float Ease(float t) => Mathf.SmoothStep(0, 1, t);

        void ShowShot(int index)
        {
            shot = index;
            bool implosion = index == 0, flying = index == 2;
            reactor.gameObject.SetActive(implosion);
            flash.enabled = column.enabled = implosion;
            for (int i = 0; i < rings.Length; i++) rings[i].enabled = implosion;
            for (int i = 0; i < formation.Length; i++)
            {
                var model = formation[i].model;
                model.gameObject.SetActive(flying);
                if (flying) model.localScale = Vector3.one * 1.5f;
                trails[i].enabled = flying;
            }
            for (int i = 0; i < captions.Length; i++) captions[i].alpha = 0;
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (flying) { Dawn(1); Play(game.sfxDroneDeliver, .29f); }
            if (index == 3) Play(game.sfxSellComplete, .34f);
        }

        void Draw(float t)
        {
            float start = 0, finish = OrbitAt;
            switch (shot)
            {
                case 0: Implode(t); break;
                case 1:
                    start = OrbitAt; finish = FlyAt;
                    Orbit((t - start) / (finish - start));
                    break;
                case 2:
                    start = FlyAt; finish = HubAt;
                    Fly((t - start) / (finish - start));
                    break;
                case 3:
                    start = HubAt; finish = EndAt;
                    Home((t - start) / (finish - start));
                    break;
            }
            captions[shot].alpha = Ease((t - start - .24f) / .55f) * Ease((finish - t - .12f) / .55f);
            summary.alpha = Ease((t - HubAt - 1.2f) / .82f);
            skipGroup.alpha = 1f - Ease((t - HubAt - 1.2f) / .45f);
        }

        // Maintain the composed horizontal angle even when the display needs side mattes.
        void Frame(Vector3 from, Vector3 focus, float horizontalFov, float yaw = 0)
        {
            var rotation = Quaternion.LookRotation(focus - from) * Quaternion.Euler(0, yaw, 0);
            head.SetPositionAndRotation(from, rotation);
            float aspect = Mathf.Clamp(eye.aspect, .1f, Scope);
            eye.fieldOfView = Camera.HorizontalToVerticalFieldOfView(horizontalFov, aspect);
        }

        void Implode(float t)
        {
            float pull = Ease((t - .32f) / 4.68f);
            Vector3 from = Vector3.Lerp(new Vector3(-6, 5.2f, 2), new Vector3(6, 4.1f, -25), pull);
            Frame(from, Reactor - Vector3.up * pull, 79 + 13 * pull);
            float collapse = Ease(t / DetonateAt);
            float age = t - DetonateAt;
            if (age < 0)
            {
                float scale = 1 - collapse;
                reactor.localPosition = Vector3.down * (6.24f * scale);
                reactor.localScale = Vector3.one * (2.4f * scale);
                reactor.localRotation = Quaternion.Euler(0, collapse * 72, 0);
            }
            else if (reactor.gameObject.activeSelf) reactor.gameObject.SetActive(false);
            float glow = 1 - Ease(age / 3.55f);
            flash.color = Color.Lerp(BlueBeam, GoldBeam, collapse);
            flash.intensity = 5 + glow * (9 + 42 * collapse);
            column.widthMultiplier = (.19f + 2.6f * collapse * Mathf.Exp(-Mathf.Max(age,0) * 1.8f)) * glow;
            column.startColor = column.endColor = flash.color;
            for (int i = 0; i < rings.Length; i++)
            {
                var ring = rings[i];
                float wave = Mathf.Clamp01((age - i * .24f) / 3f);
                float radius = (1f - collapse) * (8f + i * 1.3f) + .28f + wave * (2 - wave) * (48 - i * 9);
                float tilt = (1 - collapse) * (i * 54 - 52);
                ring.transform.localRotation = Quaternion.Euler(tilt, t * 32 + 60 * i, 3 * i);
                ring.transform.localPosition = Vector3.down * (Ease(wave * 3) * (5.82f - i * 1.5f));
                ring.transform.localScale = Vector3.one * radius;
                ring.startColor = ring.endColor = i == 1 ? BlueBeam : GoldBeam;
                ring.widthMultiplier = (.21f + .4f * collapse + .055f * Mathf.Sin(7 * t + i)) * (1 - Ease(wave));
            }
        }

        void Orbit(float u)
        {
            // The crane rises off the shipyard, crosses the pit sightline and descends
            // toward the mill chimneys. Keep a little angular velocity at both cuts.
            float sweep = .44f * u + .56f * Ease(u);
            float arc = -.88f + 1.97f * sweep;
            float lift = Mathf.Sin(sweep * Mathf.PI);
            var from = new Vector3(156 * Mathf.Sin(arc), 52 + 82 * lift, 35 - 162 * Mathf.Cos(arc));
            var focus = new Vector3(-78 + 174 * sweep + 32 * lift, 9, 102 - 82 * Ease((sweep - .42f) / .58f));
            Frame(from, focus, 84 + 14 * lift);
            Dawn(Ease(u));
        }

        static Vector3 Flight(float u)
        {
            return new Vector3(3f * Mathf.Sin(u * 5), 14 + 4 * Mathf.Sin(u * Mathf.PI), 28 - 101 * u);
        }

        void Fly(float u)
        {
            var lead = Flight(u);
            float turn = Ease(u);
            for (int i = 0; i < formation.Length; i++)
            {
                int side = (i & 1) == 0 ? -1 : 1;
                float bank = Mathf.Sin(5 * u);
                var model = formation[i].model;
                var offset = new Vector3(side * (i < 2 ? .92f : 3.3f), .19f * Mathf.Sin(12 * u + i)
                    + (i < 2 ? 0 : .52f), i < 2 ? 0 : 2.65f);
                model.SetPositionAndRotation(lead + offset, Quaternion.Euler(6, 180 - 8 * Mathf.Cos(5 * u), 9 * bank - side * 3));
                var origin = engines[i].position;
                for (int j = 0; j < 6; j++)
                    trails[i].SetPosition(j, origin + (Flight(u - .009f * j) - lead) + Vector3.down * (.09f * j));
            }
            var from = lead + Vector3.Lerp(new Vector3(3.8f, 5.8f, 9.8f), new Vector3(-1, 3, 12), turn);
            Frame(from, lead + Vector3.back * (2 * turn), 71 + 6 * turn);
        }

        void Home(float u)
        {
            // Stay on the station side of the north arch at z=-79. Leave negative
            // space on the left for the ledger while the beacon settles on the right.
            var hub = game.hubTransform.position;
            float dolly = 1 - (1 - u) * (1 - u);
            var from = hub + Vector3.Lerp(new Vector3(19, 13, 18), new Vector3(12, 4.2f, 16), dolly);
            Frame(from, hub + Vector3.up * 6.05f, 91 - 4 * dolly, -16 * Ease(u * 3.3f));
        }

        readonly CanvasGroup[] captions = new CanvasGroup[4];
        readonly RectTransform[] mattes = new RectTransform[4];
        readonly Text[] totals = new Text[6];
        RectTransform frame;
        CanvasGroup summary, skipGroup;
        Text skip, resume, replay;
        int screenWidth, screenHeight;

        Text Button(Transform root, float x, float y, float w, string label, Color tint)
        {
            var box = Box(root, x, y, w, 52, new Color(.065f,.15f,.21f,.96f));
            Box(box.transform, 0, -25, w, 2, tint);
            return game.Caption(box.transform, 0, 0, w, 21, tint, label, 52);
        }

        static bool Clicked(Text button, Color normal)
        {
            bool hover = RectTransformUtility.RectangleContainsScreenPoint(button.rectTransform, Input.mousePosition);
            Color color = hover ? Amber : normal;
            if (color != button.color) button.color = color;
            return hover && Input.GetMouseButtonDown(0);
        }

        void BuildOverlay()
        {
            for (int i = 0; i < mattes.Length; i++)
                mattes[i] = Box(overlay.transform, 0, 0, 0, 0, Color.black).rectTransform;
            frame = Element(overlay.transform, "2.39", 0, 0, Width, Height);
            skip = Button(frame, 781, 337, 246, "跳过    Esc  /  空格", White);
            skipGroup = skip.transform.parent.gameObject.AddComponent<CanvasGroup>();
            string[] story =
            {
                "泰坦的最后一次心跳，沿着地下管线传遍了整座废城。",
                "船坞、深坑、炼钢厂……沉寂多年的电网，一段段亮了起来。",
                "回收站呼叫全队。天亮了，沿绿灯返航。",
                "昨夜运回的废钢，今早成了重建这座城的第一根梁。"
            };
            for (int i = 0; i < captions.Length; i++)
            {
                var strip = Box(frame, 0, -331, 900, 58, new Color(.015f,.032f,.05f,.82f));
                captions[i] = strip.gameObject.AddComponent<CanvasGroup>();
                game.Caption(strip.transform, 0, 0, 884, 25, White, story[i], 56);
            }

            var card = Box(frame, -573, 38, 618, 556, Slate);
            var root = card.transform;
            summary = card.gameObject.AddComponent<CanvasGroup>();
            Box(root, -306, 0, 6, 556, Aqua);
            Box(root, 0, 146, 526, 2, new Color(.2f,.36f,.41f));
            game.Caption(root, 0, 223, 526, 18, Aqua, "SCRAP  BREAKER      /      终章").alignment = TextAnchor.MiddleLeft;
            game.Caption(root, 0, 181, 526, 34, White, "主线完成   ·   废城破晓", 53).alignment = TextAnchor.MiddleLeft;
            string[] labels = { "废墟清理进度", "累计回收收入", "已解锁工具", "已购载具", "运输无人机", "作业时长" };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = 111 - 48 * i;
                game.Caption(root, -155, y, 216, 22, White, labels[i], 40).alignment = TextAnchor.MiddleLeft;
                totals[i] = game.Caption(root, 111, y, 304, 25, i == 1 ? Amber : Aqua, "", 42);
                totals[i].alignment = TextAnchor.MiddleRight;
            }
            resume = Button(root, -131, -211, 264, "继续自由探索", Aqua);
            replay = Button(root, 143, -211, 240, "重播通关CG", White);
        }

        void PrepareTotals(int cleared, double seconds)
        {
            // Format once per visit. Replays reuse the very same six strings.
            var state = game.state;
            var money = state.economy;
            int vehicles = 0;
            for (int i = 0; i < state.vehicles.Count; i++) if (state.vehicles[i].owned) vehicles++;
            var culture = CultureInfo.InvariantCulture;
            long whole = (long)seconds;
            totals[0].text = (100d * cleared / state.parts.Count).ToString("F2", culture) + "%";
            totals[1].text = "$" + (money.soldBaseValue + money.soldBonusValue).ToString("N0", culture);
            totals[2].text = money.highestToolLevel + " / " + Phase3Catalog.Tools.Length;
            totals[3].text = vehicles + " / " + state.vehicles.Count;
            totals[4].text = money.ownedDrones + " / " + Phase3Catalog.MaxDrones;
            totals[5].text = string.Format(culture, "{0:00}:{1:00}:{2:00}", whole / 3600, whole / 60 % 60, whole % 60);
        }

        void Layout()
        {
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            float scale = Mathf.Min(screenWidth / Width, screenHeight / Height);
            frame.localScale = Vector3.one * scale;
            float side = Mathf.Max(0, (screenWidth - Width * scale) * .5f);
            float bar = Mathf.Max(0, (screenHeight - Height * scale) * .5f);
            for (int i = 0; i < 2; i++)
            {
                int sign = i * 2 - 1;
                mattes[i].sizeDelta = new Vector2(screenWidth, bar);
                mattes[i].anchoredPosition = new Vector2(0, sign * (screenHeight - bar) * .5f);
                mattes[i+2].sizeDelta = new Vector2(side, screenHeight);
                mattes[i+2].anchoredPosition = new Vector2(sign * (screenWidth - side) * .5f, 0);
            }
        }
    }
}
