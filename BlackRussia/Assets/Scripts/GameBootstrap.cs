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
            SetupLight();
            CityBuilder.Build(1337);
            TrafficSpawner.Spawn(7);
            SetupLook();

            var player = PlayerController.Create(new Vector3(0f, 0.2f, 0f));
            var rig = CameraRig.Create(player.transform);
            player.Rig = rig;
            SetupPostProcessing(Camera.main);

            var ui = TouchUi.Create();
            player.Ui = ui;
            Pedestrian.Spawn(11, 36, player.transform);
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
        }

        static void SetupLight()
        {
            // Warm low sun from the side so building faces get light/shadow variation.
            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Palette.Sun;
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
        }

        static void SetupLook()
        {
            // Gradient ambient keeps the shaded sides alive: cool sky, neutral equator, dark warm ground.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(Palette.SkyTop, Palette.PanelBlue, 0.2f);
            RenderSettings.ambientEquatorColor = Color.Lerp(Palette.SkyHorizon, Palette.Sidewalk, 0.3f);
            RenderSettings.ambientGroundColor = Color.Lerp(Palette.Asphalt, Palette.Brick, 0.25f);
            RenderSettings.skybox = null;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Palette.SkyHorizon;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 260f;
        }

        static void SetupPostProcessing(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.SkyHorizon;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.3f);
            bloom.threshold.Override(1.0f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(8f);
            color.contrast.Override(5f);

            var go = new GameObject("Global Volume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }
    }
}
