using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BlackRussia
{
    /// <summary>Assembles the playable slice when any scene loads: city, light story, post-processing, hero, camera, touch UI, first job.</summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SetupLight();
            CityBuilder.Build(1337);
            long cityMs = clock.ElapsedMilliseconds;
            TrafficSpawner.Spawn(7);
            SetupLook();

            var player = PlayerController.Create(new Vector3(0f, 0.2f, 0f));
            var rig = CameraRig.Create(player.transform);
            player.Rig = rig;
            SetupPostProcessing(Camera.main);

            var ui = TouchUi.Create();
            player.Ui = ui;
            Pedestrian.Spawn(11, 48, player.transform);
            var wanted = new GameObject("Wanted").AddComponent<WantedSystem>();
            wanted.Init(player, ui);
            var quests = new GameObject("Quests").AddComponent<QuestSystem>();
            quests.Init(player, ui);
            var jobs = new GameObject("Jobs").AddComponent<JobSystem>();
            jobs.Player = player.transform;
            jobs.Ui = ui;

            // RP layer: needs, job centre / ATMs / shops, gangs and turf, then the map that shows all of it.
            var needs = new GameObject("Needs").AddComponent<NeedsSystem>();
            needs.Init(player, ui);
            new GameObject("Combat").AddComponent<Combat>().Init(player, ui);
            CityServices.Init(ui);
            var gangs = new GameObject("Gangs").AddComponent<GangSystem>();
            gangs.Init(player, ui);
            CityMap.Create(ui, player.transform);
            new GameObject("Save").AddComponent<SaveSystem>().Init(ui);
            DevTools.Spawn(); // счётчик FPS и консоль: только Development-сборка и редактор
            Debug.Log($"[Старт] город {cityMs} мс, весь мир {clock.ElapsedMilliseconds} мс, блоков {CityBuilder.Blocks}×{CityBuilder.Blocks}");
        }

        static void SetupLight()
        {
            // Тёплое солнце под углом: фасады получают свет и тень, длинные тени от домов ложатся на улицу.
            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.9f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(52f, -32f, 0f);
            RenderSettings.sun = sun;
        }

        static void SetupLook()
        {
            // Небо даёт и фон, и рассеянный свет, и отражения в стёклах.
            var sky = Resources.Load<Material>("Sky/DaySky");
            if (sky != null)
            {
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 1.15f;
                RenderSettings.reflectionIntensity = 0.9f;
            }
            else
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = Color.Lerp(Palette.SkyTop, Palette.PanelBlue, 0.2f);
                RenderSettings.ambientEquatorColor = Color.Lerp(Palette.SkyHorizon, Palette.Sidewalk, 0.3f);
                RenderSettings.ambientGroundColor = Color.Lerp(Palette.Asphalt, Palette.Brick, 0.25f);
                RenderSettings.skybox = null;
            }
            DynamicGI.UpdateEnvironment();

            // Лёгкая дымка вдали скрывает край города.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.86f);
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 215f;
        }

        static void SetupPostProcessing(Camera cam)
        {
            cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.SkyHorizon;
            // Город 420 м: дальше 230 м всё равно скрыто дымкой, а считать это на телефоне дорого.
            cam.farClipPlane = 230f;
            CityBuilder.ApplyCullDistances(cam);
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.35f);
            bloom.threshold.Override(0.95f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.25f);
            color.saturation.Override(12f);
            color.contrast.Override(14f);
            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(8f);

            var go = new GameObject("Global Volume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }
    }
}
