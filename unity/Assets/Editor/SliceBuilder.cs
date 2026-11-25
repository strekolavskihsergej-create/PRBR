using System.Collections.Generic;
using System.IO;
using BlackRussia;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Собирает вертикальный срез: улица с бордюрами и рамп-заездами, дома, машина,
/// пешеход, камера от третьего лица и HUD. Запуск в batchmode:
/// -executeMethod SliceBuilder.BuildSlice
/// </summary>
public static class SliceBuilder
{
    const string ScenePath = "Assets/Scenes/BlackRussia.unity";
    const int CarLayer = 6;
    const int PlayerLayer = 7;
    const int GroundMask = 1;

    static readonly System.Random rnd = new System.Random(20261125);
    static Font font;
    static Sprite circle;
    static Minimap minimap;

    static TapButton nightButton;
    static readonly List<GangZone> gangZones = new List<GangZone>();

    static readonly Vector3[] ZoneSpots =
    {
        new Vector3(30f, 0.02f, 30f),
        new Vector3(-30f, 0.02f, -30f),
        new Vector3(30f, 0.02f, -30f)
    };
    static readonly string[] ZoneNames = { "Северные", "Заводские", "Красные" };
    static readonly Color[] ZoneColors =
    {
        new Color(0.30f, 0.45f, 0.90f),
        new Color(0.30f, 0.65f, 0.38f),
        new Color(0.82f, 0.26f, 0.26f)
    };

    static readonly Vector3[] JobSpots =
    {
        new Vector3(-36f, 0.15f, -62.2f),
        new Vector3(62.2f, 0.15f, -36f),
        new Vector3(36f, 0.15f, 62.2f),
        new Vector3(-62.2f, 0.15f, 36f)
    };
    static readonly float[] JobYaw = { 180f, 90f, 0f, 270f };
    static readonly string[] JobTitles = { "Курьер", "Мойка", "Такси", "Магазин" };
    static readonly int[] JobPays = { 1500, 2200, 3000, 1200 };

    static readonly Vector3[] RingRoute =
    {
        new Vector3(-52f, 0.62f, -57f), new Vector3(0f, 0.62f, -57f), new Vector3(52f, 0.62f, -57f),
        new Vector3(57f, 0.62f, -52f), new Vector3(57f, 0.62f, 0f), new Vector3(57f, 0.62f, 52f),
        new Vector3(52f, 0.62f, 57f), new Vector3(0f, 0.62f, 57f), new Vector3(-52f, 0.62f, 57f),
        new Vector3(-57f, 0.62f, 52f), new Vector3(-57f, 0.62f, 0f), new Vector3(-57f, 0.62f, -52f)
    };

    static Material matAsphalt, matRoad, matSidewalk, matCurb, matLine, matCar, matGlass,
                    matWheel, matPlayer, matMetal, matLamp, matLampLight, matBox;
    static Material[] facades;

    [MenuItem("Black Russia/1. Построить вертикальный срез")]
    public static void BuildSlice()
    {
        SetupProject();
        SetupLayers();
        EnsureFolders();
        font = LoadFont();
        circle = MakeCircleSprite();
        CreateMaterials();

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        SetupLighting();
        BuildStreet();

        CarController car;
        Transform carRoot = BuildCar(out car);
        PlayerCharacter player = BuildPlayer();
        ThirdPersonCamera cam = SetupCamera(player.transform);
        Hud hud = BuildHud(car);

        GameObject game = new GameObject("Game");
        InputHub hub = game.AddComponent<InputHub>();
        game.AddComponent<PerformanceSetup>();
        CarSeat seat = game.AddComponent<CarSeat>();
        seat.car = car;
        seat.player = player;
        seat.cam = cam;
        seat.hud = hud;
        seat.seatExit = carRoot.Find("SeatExit");

        var canvas = GameObject.Find("HUD").GetComponent<Canvas>();
        var joy = canvas.transform.Find("Joystick").GetComponent<VirtualJoystick>();
        var brake = canvas.transform.Find("Brake").GetComponent<HoldButton>();
        var gasPedal = canvas.transform.Find("Gas").GetComponent<HoldButton>();
        var action = canvas.transform.Find("Action").GetComponent<TapButton>();
        hub.joystick = joy;
        hub.brakeButton = brake;
        hub.gasButton = gasPedal;
        hub.actionButton = action;

        hub.fireButton = canvas.transform.Find("Combat/Fire").GetComponent<HoldButton>();
        hub.aimButton = canvas.transform.Find("Combat/Aim").GetComponent<TapButton>();
        hub.reloadButton = canvas.transform.Find("Combat/ReloadBtn").GetComponent<TapButton>();
        hub.weaponButtons = new[]
        {
            canvas.transform.Find("Combat/Slot0").GetComponent<TapButton>(),
            canvas.transform.Find("Combat/Slot1").GetComponent<TapButton>(),
            canvas.transform.Find("Combat/Slot2").GetComponent<TapButton>(),
            canvas.transform.Find("Combat/Slot3").GetComponent<TapButton>()
        };

        cam.Attach(player.transform, 5.5f, 2.4f);

        // Точки работы.
        var jobs = Object.FindObjectsByType<JobPoint>(FindObjectsSortMode.None);
        foreach (var job in jobs)
        {
            job.hud = hud;
            job.seat = seat;
            job.player = player;
        }

        // Бой и здоровье.
        hud.seat = seat;

        var playerCombat = player.GetComponent<PlayerCombat>();
        playerCombat.target = player.GetComponent<CombatTarget>();
        playerCombat.player = player;
        playerCombat.seat = seat;
        playerCombat.hud = hud;
        playerCombat.zones = gangZones.ToArray();
        playerCombat.respawnPoint = PlayerSpawn + new Vector3(0f, 0.3f, 0f);

        var weapons = player.GetComponent<WeaponSystem>();
        weapons.cameraRig = cam;
        weapons.player = player;
        weapons.seat = seat;
        weapons.hud = hud;

        foreach (var zone in gangZones) zone.hud = hud;

        // Радар.
        minimap.player = player.transform;
        minimap.car = car;

        // День и ночь.
        var dayNight = game.AddComponent<DayNight>();
        dayNight.sun = RenderSettings.sun;
        dayNight.worldCamera = cam.GetComponent<Camera>();
        dayNight.headlights = carRoot.GetComponentsInChildren<Light>(true);
        dayNight.toggleButton = nightButton;

        // Облачное сохранение (сервер отдаёт /api/profile).
        var cloud = game.AddComponent<CloudSave>();
        cloud.hud = hud;
        cloud.player = player;
        cloud.car = car;
        cloud.seat = seat;

        // Сохранение прогресса.
        var save = game.AddComponent<SaveProgress>();
        save.hud = hud;
        save.player = player;
        save.car = car;
        save.seat = seat;

        car.GetComponent<CarController>().hasDriver = false;

        SanityCheck(carRoot, player);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        bool saved = EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[BlackRussia] Срез собран, сцена сохранена: " + saved + " -> " + ScenePath);
    }

    [MenuItem("Black Russia/3. Проверить сцену")]
    public static void VerifyScene()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Physics.SyncTransforms();

        int fails = 0;

        var car = Object.FindAnyObjectByType<CarController>();
        var player = Object.FindAnyObjectByType<PlayerCharacter>();
        var cam = Object.FindAnyObjectByType<ThirdPersonCamera>();
        var hud = Object.FindAnyObjectByType<Hud>();
        var seat = Object.FindAnyObjectByType<CarSeat>();
        var hub = Object.FindAnyObjectByType<InputHub>();
        var joystick = Object.FindAnyObjectByType<VirtualJoystick>();

        Check(ref fails, "CarController", car != null);
        Check(ref fails, "Car.cameraTarget", car != null && car.cameraTarget != null);
        Check(ref fails, "Car wheelPivots x4", car != null && car.wheelPivots != null && car.wheelPivots.Length == 4);
        Check(ref fails, "Car Rigidbody", car != null && car.GetComponent<Rigidbody>() != null);
        Check(ref fails, "Car BoxCollider", car != null && car.GetComponent<BoxCollider>() != null);
        Check(ref fails, "Player", player != null);
        Check(ref fails, "Player CharacterController", player != null && player.GetComponent<CharacterController>() != null);
        Check(ref fails, "Camera", cam != null);
        Check(ref fails, "Camera.target", cam != null && cam.target != null);
        Check(ref fails, "HUD", hud != null);
        Check(ref fails, "HUD.moneyText", hud != null && hud.moneyText != null);
        Check(ref fails, "HUD.fpsText", hud != null && hud.fpsText != null);
        Check(ref fails, "HUD.speedText", hud != null && hud.speedText != null);
        Check(ref fails, "HUD.actionButton", hud != null && hud.actionButton != null);
        Check(ref fails, "HUD.actionLabel", hud != null && hud.actionLabel != null);
        Check(ref fails, "CarSeat", seat != null);
        Check(ref fails, "CarSeat.car", seat != null && seat.car != null);
        Check(ref fails, "CarSeat.player", seat != null && seat.player != null);
        Check(ref fails, "CarSeat.cam", seat != null && seat.cam != null);
        Check(ref fails, "CarSeat.hud", seat != null && seat.hud != null);
        Check(ref fails, "CarSeat.seatExit", seat != null && seat.seatExit != null);
        Check(ref fails, "InputHub", hub != null);
        Check(ref fails, "InputHub.joystick", hub != null && hub.joystick == joystick && joystick != null);
        Check(ref fails, "InputHub.brakeButton", hub != null && hub.brakeButton != null);
        Check(ref fails, "InputHub.actionButton", hub != null && hub.actionButton != null);
        Check(ref fails, "EventSystem", Object.FindAnyObjectByType<EventSystem>() != null);
        Check(ref fails, "EngineSound", car != null && car.GetComponent<AudioSource>() != null);
        Check(ref fails, "JobPoint", Object.FindAnyObjectByType<JobPoint>() != null);
        Check(ref fails, "JobPoint.stand", (Object.FindAnyObjectByType<JobPoint>() is JobPoint jp) && jp.stand != null);
        Check(ref fails, "SaveProgress", Object.FindAnyObjectByType<SaveProgress>() != null);
        Check(ref fails, "Minimap", Object.FindAnyObjectByType<Minimap>() != null);
        Check(ref fails, "DayNight", Object.FindAnyObjectByType<DayNight>() != null);
        Check(ref fails, "CloudSave", Object.FindAnyObjectByType<CloudSave>() != null);
        Check(ref fails, "Traffic x6", Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None).Length >= 6);
        Check(ref fails, "Jobs x4", Object.FindObjectsByType<JobPoint>(FindObjectsSortMode.None).Length >= 4);
        Check(ref fails, "Headlights", car != null && car.GetComponentsInChildren<Light>(true).Length >= 2);
        Check(ref fails, "InputHub.gasButton", hub != null && hub.gasButton != null);
        Check(ref fails, "WeaponSystem", player != null && player.GetComponent<WeaponSystem>() != null);
        Check(ref fails, "PlayerCombat", Object.FindAnyObjectByType<PlayerCombat>() != null);
        Check(ref fails, "GangZones x3", Object.FindObjectsByType<GangZone>(FindObjectsSortMode.None).Length >= 3);
        Check(ref fails, "GangMembers x9", Object.FindObjectsByType<GangMember>(FindObjectsSortMode.None).Length >= 9);
        Check(ref fails, "HUD.healthFill", hud != null && hud.healthFill != null);
        Check(ref fails, "HUD.ammoText", hud != null && hud.ammoText != null);
        Check(ref fails, "HUD.combatRoot", hud != null && hud.combatRoot != null);
        Check(ref fails, "InputHub.fireButton", hub != null && hub.fireButton != null);
        Check(ref fails, "InputHub.weaponButtons x4", hub != null && hub.weaponButtons != null && hub.weaponButtons.Length == 4);
        Check(ref fails, "HUD.toastText", hud != null && hud.toastText != null);

        Debug.Log("[BlackRussia] Проверка сцены: " + (fails == 0 ? "OK, всё связано" : ("ошибок " + fails)));
    }

    static void Check(ref int fails, string name, bool ok)
    {
        if (ok) return;
        fails++;
        Debug.LogError("[BlackRussia] Не связано: " + name);
    }

    static void SanityCheck(Transform carRoot, PlayerCharacter player)
    {
        Physics.SyncTransforms();

        bool carOk = carRoot != null;
        bool playerOk = player != null;
        bool hudOk = GameObject.Find("HUD") != null;

        RaycastHit carGround = default(RaycastHit);
        bool carOnGround = false;
        if (carOk) carOnGround = Physics.Raycast(carRoot.position + Vector3.up * 0.1f, Vector3.down, out carGround, 2f, GroundMask, QueryTriggerInteraction.Ignore);

        RaycastHit playerGround = default(RaycastHit);
        bool playerOnGround = false;
        if (playerOk) playerOnGround = Physics.Raycast(player.transform.position + Vector3.up * 0.2f, Vector3.down, out playerGround, 2f, GroundMask, QueryTriggerInteraction.Ignore);

        Debug.Log("[BlackRussia] Проверка ссылок: машина=" + carOk + ", игрок=" + playerOk + ", HUD=" + hudOk);
        Debug.Log("[BlackRussia] Проверка земли: машина=" + carOnGround + " y=" + (carOnGround ? carGround.point.y.ToString("0.00") : "нет") +
                  ", игрок=" + playerOnGround + " y=" + (playerOnGround ? playerGround.point.y.ToString("0.00") : "нет"));
    }

    // ---------------------------------------------------------------- настройки

    static void SetupProject()
    {
        PlayerSettings.companyName = "ZaharRP";
        PlayerSettings.productName = "Black Russia";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        // Старый Input + uGUI: включаем оба бэкенда, чтобы работали тач и клавиатура.
        var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (ps != null && ps.Length > 0)
        {
            var so = new SerializedObject(ps[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop != null && prop.intValue != 2)
            {
                prop.intValue = 2;
                so.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
            }
        }
    }

    static void SetupLayers()
    {
        var tm = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tm == null || tm.Length == 0) return;

        var so = new SerializedObject(tm[0]);
        var layers = so.FindProperty("layers");
        if (layers == null) return;

        if (layers.arraySize > CarLayer) layers.GetArrayElementAtIndex(CarLayer).stringValue = "Car";
        if (layers.arraySize > PlayerLayer) layers.GetArrayElementAtIndex(PlayerLayer).stringValue = "Player";
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
    }

    static void EnsureFolders()
    {
        string[] dirs = { "Assets/Materials", "Assets/Art", "Assets/Art/UI", "Assets/Textures", "Assets/Scenes" };
        foreach (string d in dirs)
        {
            if (AssetDatabase.IsValidFolder(d)) continue;
            string parent = Path.GetDirectoryName(d).Replace('\\', '/');
            string name = Path.GetFileName(d);
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    static Font LoadFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    // ---------------------------------------------------------------- материалы

    static Material Mat(string name, Color srgb, float smoothness = 0.15f, float metallic = 0f)
    {
        string path = "Assets/Materials/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", srgb.linear);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Emissive(string name, Color srgb, Color emission)
    {
        Material m = Mat(name, srgb, 0.4f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission.linear * 1.6f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material FacadeMat(string name, Color wall, Color window, Color lit, int seed)
    {
        string texPath = "Assets/Textures/" + name + ".png";
        if (!File.Exists(Abs(texPath))) File.WriteAllBytes(Abs(texPath), MakeFacadeTexture(wall, window, lit, seed).EncodeToPNG());
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);

        var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (ti != null)
        {
            ti.textureType = TextureImporterType.Default;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 512;
            ti.SaveAndReimport();
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        string path = "Assets/Materials/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.mainTextureScale = new Vector2(1f, 1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D MakeFacadeTexture(Color wall, Color window, Color lit, int seed)
    {
        const int S = 256;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color[S * S];
        var r = new System.Random(seed);

        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float n = 0.9f + 0.1f * (float)r.NextDouble();
                px[y * S + x] = new Color(wall.r * n, wall.g * n, wall.b * n, 1f);
            }
        }

        // Межэтажная полоса снизу плитки.
        for (int y = 0; y < 12; y++)
            for (int x = 0; x < S; x++)
                px[y * S + x] = wall * 0.72f;

        // Два окна в плитке (плитка = 4 м x 3 м).
        DrawWindow(px, S, 24, 84, 74, 168, window, lit, r);
        DrawWindow(px, S, 142, 84, 74, 168, window, lit, r);

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static void DrawWindow(Color[] px, int S, int x0, int y0, int w, int h, Color window, Color lit, System.Random r)
    {
        bool isLit = r.NextDouble() < 0.35;
        Color glass = isLit ? lit : window;

        for (int y = y0; y < y0 + h; y++)
        {
            for (int x = x0; x < x0 + w; x++)
            {
                bool frame = x < x0 + 4 || x >= x0 + w - 4 || y < y0 + 4 || y >= y0 + h - 4;
                bool cross = Mathf.Abs(x - (x0 + w / 2)) < 2 || Mathf.Abs(y - (y0 + h / 2)) < 2;
                Color c = frame || cross ? new Color(0.87f, 0.87f, 0.85f) : glass;
                px[y * S + x] = c;
            }
        }
    }

    static Sprite MakeCircleSprite()
    {
        string texPath = "Assets/Art/UI/circle.png";
        if (!File.Exists(Abs(texPath)))
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color[S * S];
            var center = new Vector2(S / 2f - 0.5f, S / 2f - 0.5f);
            float radius = S / 2f - 1.5f;

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(Abs(texPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (ti != null)
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(texPath);
    }

    static void CreateMaterials()
    {
        matAsphalt = Mat("Asphalt", new Color(0.20f, 0.20f, 0.22f), 0.1f);
        matRoad = Mat("Road", new Color(0.16f, 0.16f, 0.18f), 0.2f);
        matSidewalk = Mat("Sidewalk", new Color(0.58f, 0.57f, 0.55f), 0.1f);
        matCurb = Mat("Curb", new Color(0.76f, 0.75f, 0.71f), 0.1f);
        matLine = Mat("Marking", new Color(0.94f, 0.94f, 0.90f), 0.1f);
        matCar = Mat("CarBody", new Color(0.66f, 0.12f, 0.13f), 0.65f, 0.1f);
        matGlass = Mat("CarGlass", new Color(0.10f, 0.14f, 0.19f), 0.9f, 0.2f);
        matWheel = Mat("Wheel", new Color(0.07f, 0.07f, 0.08f), 0.2f);
        matPlayer = Mat("PlayerBody", new Color(0.18f, 0.36f, 0.72f), 0.3f);
        matMetal = Mat("Metal", new Color(0.35f, 0.36f, 0.38f), 0.55f, 0.6f);
        matLamp = Emissive("LampGlow", new Color(1f, 0.96f, 0.82f), new Color(1f, 0.92f, 0.72f));
        matLampLight = Mat("LampPost", new Color(0.22f, 0.23f, 0.24f), 0.5f, 0.4f);
        matBox = Mat("Prop", new Color(0.30f, 0.32f, 0.30f), 0.2f);

        facades = new[]
        {
            FacadeMat("FacadeA", new Color(0.62f, 0.58f, 0.52f), new Color(0.16f, 0.19f, 0.24f), new Color(1f, 0.87f, 0.62f), 11),
            FacadeMat("FacadeB", new Color(0.52f, 0.50f, 0.50f), new Color(0.14f, 0.17f, 0.22f), new Color(1f, 0.9f, 0.68f), 22),
            FacadeMat("FacadeC", new Color(0.72f, 0.66f, 0.56f), new Color(0.18f, 0.21f, 0.26f), new Color(1f, 0.84f, 0.58f), 33),
            FacadeMat("FacadeD", new Color(0.45f, 0.45f, 0.47f), new Color(0.12f, 0.15f, 0.2f), new Color(1f, 0.88f, 0.66f), 44)
        };
    }

    // ---------------------------------------------------------------- сцена

    static void SetupLighting()
    {
        var lightGo = new GameObject("Sun");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.97f, 0.9f);
        light.intensity = 1.25f;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.85f;
        lightGo.transform.rotation = Quaternion.Euler(52f, -38f, 0f);

        RenderSettings.sun = light;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.63f).linear;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.76f).linear;
        RenderSettings.fogStartDistance = 70f;
        RenderSettings.fogEndDistance = 170f;
    }

    // ---------------------------------------------------------------- улица

    static readonly Vector3 CarSpawn = new Vector3(-25f, 0.62f, -54f);
    static readonly Vector3 PlayerSpawn = new Vector3(-31f, 0.2f, -61.6f);
    static readonly Vector3 JobSpawn = new Vector3(-36f, 0.15f, -62.2f);

    static void BuildStreet()
    {
        Box("Ground", new Vector3(0f, -0.2f, 0f), new Vector3(320f, 0.4f, 320f), matAsphalt);

        // Кольцевая дорога: квадрат 120x120, полоса 12 м, углы — прямые перекрёстки.
        Box("RoadS", new Vector3(0f, 0.01f, -54f), new Vector3(120f, 0.02f, 12f), matRoad);
        Box("RoadN", new Vector3(0f, 0.01f, 54f), new Vector3(120f, 0.02f, 12f), matRoad);
        Box("RoadW", new Vector3(-54f, 0.01f, 0f), new Vector3(12f, 0.02f, 96f), matRoad);
        Box("RoadE", new Vector3(54f, 0.01f, 0f), new Vector3(12f, 0.02f, 96f), matRoad);

        // Тротуары: наружные 60..65 и внутренние 43..48.
        Box("WalkOutS", new Vector3(0f, 0.075f, -62.5f), new Vector3(130f, 0.15f, 5f), matSidewalk);
        Box("WalkOutN", new Vector3(0f, 0.075f, 62.5f), new Vector3(130f, 0.15f, 5f), matSidewalk);
        Box("WalkOutW", new Vector3(-62.5f, 0.075f, 0f), new Vector3(5f, 0.15f, 120f), matSidewalk);
        Box("WalkOutE", new Vector3(62.5f, 0.075f, 0f), new Vector3(5f, 0.15f, 120f), matSidewalk);

        // Внутренние тротуары короче на углах — получаются скосы для поворота.
        Box("WalkInS", new Vector3(0f, 0.075f, -45.5f), new Vector3(86f, 0.15f, 5f), matSidewalk);
        Box("WalkInN", new Vector3(0f, 0.075f, 45.5f), new Vector3(86f, 0.15f, 5f), matSidewalk);
        Box("WalkInW", new Vector3(-45.5f, 0.075f, 0f), new Vector3(5f, 0.15f, 86f), matSidewalk);
        Box("WalkInE", new Vector3(45.5f, 0.075f, 0f), new Vector3(5f, 0.15f, 86f), matSidewalk);

        // Бордюры высотой 0.16 м — машина берёт их step-up'ом.
        Box("CurbOutS", new Vector3(0f, 0.08f, -60.06f), new Vector3(120f, 0.16f, 0.14f), matCurb);
        Box("CurbOutN", new Vector3(0f, 0.08f, 60.06f), new Vector3(120f, 0.16f, 0.14f), matCurb);
        Box("CurbOutW", new Vector3(-60.06f, 0.08f, 0f), new Vector3(0.14f, 0.16f, 96f), matCurb);
        Box("CurbOutE", new Vector3(60.06f, 0.08f, 0f), new Vector3(0.14f, 0.16f, 96f), matCurb);

        Box("CurbInS", new Vector3(0f, 0.08f, -47.94f), new Vector3(86f, 0.16f, 0.14f), matCurb);
        Box("CurbInN", new Vector3(0f, 0.08f, 47.94f), new Vector3(86f, 0.16f, 0.14f), matCurb);
        Box("CurbInW", new Vector3(-47.94f, 0.08f, 0f), new Vector3(0.14f, 0.16f, 86f), matCurb);
        Box("CurbInE", new Vector3(47.94f, 0.08f, 0f), new Vector3(0.14f, 0.16f, 86f), matCurb);

        // Прерывистая осевая разметка по всему кольцу.
        for (float t = -52f; t <= 52f; t += 8f)
        {
            Box("Line", new Vector3(t, 0.03f, -54f), new Vector3(3.2f, 0.01f, 0.16f), matLine, true, false);
            Box("Line", new Vector3(t, 0.03f, 54f), new Vector3(3.2f, 0.01f, 0.16f), matLine, true, false);
            Box("Line", new Vector3(-54f, 0.03f, t), new Vector3(0.16f, 0.01f, 3.2f), matLine, true, false);
            Box("Line", new Vector3(54f, 0.03f, t), new Vector3(0.16f, 0.01f, 3.2f), matLine, true, false);
        }

        // Открытые внутренние углы на уровне дороги — скосы на перекрёстках.
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                Box("CornerCut", new Vector3(sx * 45.5f, 0.011f, sz * 45.5f), new Vector3(5f, 0.02f, 5f), matRoad);

        BuildBuildings();
        BuildLamps();
        BuildJobs();
        BuildTraffic();
        BuildGangs();

        // Невидимые стены за домами — на случай щелей между зданиями.
        Box("WallS", new Vector3(0f, 6f, -96f), new Vector3(220f, 12f, 1f), matAsphalt, false, true);
        Box("WallN", new Vector3(0f, 6f, 96f), new Vector3(220f, 12f, 1f), matAsphalt, false, true);
        Box("WallW", new Vector3(-96f, 6f, 0f), new Vector3(1f, 12f, 220f), matAsphalt, false, true);
        Box("WallE", new Vector3(96f, 6f, 0f), new Vector3(1f, 12f, 220f), matAsphalt, false, true);
    }

    static void BuildBuildings()
    {
        // Внешние кварталы вдоль четырёх сторон кольца.
        for (int side = -1; side <= 1; side += 2)
        {
            float x = -65f;
            int i = 0;
            while (x < 62f)
            {
                float width = 9f + (float)rnd.NextDouble() * 3f;
                float depth = 10f + (float)rnd.NextDouble() * 6f;
                float height = 11f + (float)rnd.NextDouble() * 17f;
                PlaceBlock(new Vector3(x + width / 2f, 0f, side * (67f + depth / 2f)), width, depth, height, facades[i % facades.Length]);
                x += width + 1.6f;
                i++;
            }

            float z = -62f;
            i = 0;
            while (z < 62f)
            {
                float depth = 9f + (float)rnd.NextDouble() * 3f;
                float width = 10f + (float)rnd.NextDouble() * 6f;
                float height = 11f + (float)rnd.NextDouble() * 17f;
                PlaceBlock(new Vector3(side * (67f + width / 2f), 0f, z + depth / 2f), width, depth, height, facades[(i + 1) % facades.Length]);
                z += depth + 1.6f;
                i++;
            }
        }

        // Внутренний квартал: четыре дома и проезды между ними.
        int k = 0;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float height = 16f + (float)rnd.NextDouble() * 10f;
                var b = Box("BuildingInner", new Vector3(sx * 16f, height / 2f, sz * 16f), new Vector3(22f, height, 22f), facades[k % facades.Length]);
                SetTiling(b, new Vector2(22f / 4f, height / 3f));
                Box("Parapet", new Vector3(sx * 16f, height + 0.4f, sz * 16f), new Vector3(22.4f, 0.8f, 22.4f), matCurb);
                k++;
            }
        }

        // Дальние силуэты, закрывающие перспективу.
        Box("TowerFar", new Vector3(86f, 26f, -86f), new Vector3(26f, 52f, 26f), facades[3]);
        Box("TowerFar2", new Vector3(-86f, 22f, 86f), new Vector3(24f, 44f, 24f), facades[0]);
    }

    static void PlaceBlock(Vector3 basePos, float width, float depth, float height, Material facade)
    {
        var b = Box("Building", new Vector3(basePos.x, height / 2f, basePos.z), new Vector3(width, height, depth), facade);
        SetTiling(b, new Vector2(Mathf.Max(width, depth) / 4f, height / 3f));
        Box("Parapet", new Vector3(basePos.x, height + 0.4f, basePos.z), new Vector3(width + 0.4f, 0.8f, depth + 0.4f), matCurb);
    }

    static void BuildLamps()
    {
        for (float t = -52f; t <= 52f; t += 26f)
        {
            Lamp(new Vector3(t, 0.15f, -61.2f), 0f);
            Lamp(new Vector3(t, 0.15f, 61.2f), 180f);
            Lamp(new Vector3(-61.2f, 0.15f, t), 90f);
            Lamp(new Vector3(61.2f, 0.15f, t), 270f);
        }
    }

    static void Lamp(Vector3 pos, float yaw)
    {
        var root = new GameObject("Lamp");
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        Part(root.transform, "Post", new Vector3(0f, 2.5f, 0f), new Vector3(0.16f, 5f, 0.16f), matLampLight);
        Part(root.transform, "Arm", new Vector3(0f, 4.95f, 0.7f), new Vector3(0.12f, 0.12f, 1.5f), matLampLight);
        Part(root.transform, "Head", new Vector3(0f, 4.85f, 1.4f), new Vector3(0.35f, 0.16f, 0.7f), matLamp);
    }

    static void Part(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    static void BuildJobs()
    {
        for (int i = 0; i < JobSpots.Length; i++)
        {
            var root = new GameObject("Job" + i);
            root.transform.position = JobSpots[i];
            root.transform.rotation = Quaternion.Euler(0f, JobYaw[i], 0f);

            BoxLocal(root.transform, "Kiosk", new Vector3(0f, 1.15f, 0f), new Vector3(2.2f, 2.3f, 2.2f), matBox);
            Part(root.transform, "Roof", new Vector3(0f, 2.4f, 0f), new Vector3(2.6f, 0.2f, 2.6f), matMetal);
            Part(root.transform, "Sign", new Vector3(0f, 1.9f, -1.14f), new Vector3(1.9f, 0.5f, 0.08f), matLamp);

            var job = root.AddComponent<JobPoint>();
            job.stand = root.transform;
            job.title = JobTitles[i];
            job.pay = JobPays[i];
            job.cooldown = 2f + i;
        }
    }

    static void BuildTraffic()
    {
        Color[] colors =
        {
            new Color(0.17f, 0.22f, 0.33f), new Color(0.82f, 0.82f, 0.80f),
            new Color(0.12f, 0.12f, 0.13f), new Color(0.55f, 0.35f, 0.15f),
            new Color(0.20f, 0.35f, 0.25f), new Color(0.45f, 0.16f, 0.20f)
        };

        var trafficRoot = new GameObject("Traffic");

        for (int i = 0; i < 6; i++)
        {
            var root = new GameObject("Traffic" + i);
            root.transform.SetParent(trafficRoot.transform, false);
            root.layer = CarLayer;
            root.transform.position = RingRoute[i * 2 % RingRoute.Length];

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(1.75f, 1.0f, 4.0f);
            box.center = new Vector3(0f, 0.1f, 0f);

            Material body = Mat("Traffic" + i, colors[i % colors.Length], 0.5f);
            BoxLocal(root.transform, "Body", new Vector3(0f, 0.05f, 0f), new Vector3(1.7f, 0.55f, 3.7f), body);
            BoxLocal(root.transform, "Cabin", new Vector3(0f, 0.5f, -0.1f), new Vector3(1.5f, 0.45f, 1.8f), matGlass);

            for (int w = 0; w < 4; w++)
            {
                var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = "Wheel" + w;
                wheel.layer = CarLayer;
                wheel.transform.SetParent(root.transform, false);
                wheel.transform.localPosition = new Vector3(w % 2 == 0 ? -0.85f : 0.85f, -0.26f, w < 2 ? 1.2f : -1.2f);
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.transform.localScale = new Vector3(0.68f, 0.12f, 0.68f);
                wheel.GetComponent<MeshRenderer>().sharedMaterial = matWheel;
                Object.DestroyImmediate(wheel.GetComponent<Collider>());
            }

            var traffic = root.AddComponent<TrafficCar>();
            traffic.route = RingRoute;
            traffic.index = (i * 2 + 2) % RingRoute.Length;
            traffic.cruiseSpeed = 7f + (i % 3) * 1.5f;
        }
    }

    static void BuildGangs()
    {
        var gangRoot = new GameObject("Gangs");
        Material skin = Mat("Skin", new Color(0.78f, 0.62f, 0.50f), 0.2f);

        for (int z = 0; z < ZoneSpots.Length; z++)
        {
            var zoneGo = new GameObject("Zone" + z);
            zoneGo.transform.SetParent(gangRoot.transform, false);
            zoneGo.transform.position = ZoneSpots[z];

            var pad = BoxLocal(zoneGo.transform, "Turf", new Vector3(0f, 0.02f, 0f), new Vector3(14f, 0.02f, 14f), Mat("Turf" + z, ZoneColors[z] * 0.5f, 0.1f));
            Object.DestroyImmediate(pad.GetComponent<Collider>());

            var zone = zoneGo.AddComponent<GangZone>();
            zone.zoneName = ZoneNames[z];
            zone.gang = z;
            zone.radius = 7.5f;
            zone.marker = pad.GetComponent<MeshRenderer>();
            gangZones.Add(zone);

            for (int m = 0; m < 3; m++)
            {
                float angle = (m * 120f + z * 40f) * Mathf.Deg2Rad;
                Vector3 pos = ZoneSpots[z] + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 4f;

                GangMember member = BuildGangMember(gangRoot.transform, pos, z, m == 2, skin);
                member.zone = zone;
            }
        }
    }

    static GangMember BuildGangMember(Transform parent, Vector3 pos, int gang, bool armed, Material skin)
    {
        var root = new GameObject("Gang" + gang);
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(pos.x, 0.05f, pos.z);

        var cc = root.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.35f;

        Material clothing = Mat("Gang" + gang + "Body", ZoneColors[gang], 0.2f);

        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        body.transform.localScale = new Vector3(0.9f, 0.9f, 0.9f);
        body.GetComponent<MeshRenderer>().sharedMaterial = clothing;
        Object.DestroyImmediate(body.GetComponent<Collider>());

        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 1.72f, 0f);
        head.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
        head.GetComponent<MeshRenderer>().sharedMaterial = skin;
        Object.DestroyImmediate(head.GetComponent<Collider>());

        if (armed)
        {
            var gun = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gun.name = "Gun";
            gun.transform.SetParent(root.transform, false);
            gun.transform.localPosition = new Vector3(0.3f, 1.15f, 0.42f);
            gun.transform.localScale = new Vector3(0.1f, 0.12f, 0.42f);
            gun.GetComponent<MeshRenderer>().sharedMaterial = matMetal;
            Object.DestroyImmediate(gun.GetComponent<Collider>());
        }

        var target = root.AddComponent<CombatTarget>();
        target.maxHealth = armed ? 90 : 70;

        var member = root.AddComponent<GangMember>();
        member.gang = gang;
        member.armed = armed;
        member.health = target;
        return member;
    }

    static GameObject BoxLocal(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    static Transform BuildCar(out CarController controller)
    {
        var root = new GameObject("Car");
        root.layer = CarLayer;
        root.transform.position = CarSpawn;
        root.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1250f;
        rb.linearDamping = 0.05f;
        rb.angularDamping = 3f;
        rb.useGravity = true;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(1.75f, 1.0f, 4.0f);
        box.center = new Vector3(0f, 0f, 0f);

        controller = root.AddComponent<CarController>();
        root.AddComponent<EngineSound>();
        root.AddComponent<BrakeSqueal>();

        // Кузов
        BoxChild(root.transform, "Body", new Vector3(0f, 0.05f, 0f), new Vector3(1.75f, 0.55f, 4f), matCar);
        BoxChild(root.transform, "Cabin", new Vector3(0f, 0.5f, -0.15f), new Vector3(1.55f, 0.45f, 1.9f), matGlass);
        BoxChild(root.transform, "Roof", new Vector3(0f, 0.72f, -0.2f), new Vector3(1.5f, 0.1f, 1.7f), matCar);
        BoxChild(root.transform, "Hood", new Vector3(0f, 0.18f, 1.55f), new Vector3(1.6f, 0.16f, 0.9f), matCar);
        BoxChild(root.transform, "Trunk", new Vector3(0f, 0.2f, -1.7f), new Vector3(1.6f, 0.16f, 0.6f), matCar);

        // Фары и стопы
        BoxChild(root.transform, "HeadL", new Vector3(-0.6f, 0.12f, 2f), new Vector3(0.45f, 0.16f, 0.06f), matLamp);
        BoxChild(root.transform, "HeadR", new Vector3(0.6f, 0.12f, 2f), new Vector3(0.45f, 0.16f, 0.06f), matLamp);
        BoxChild(root.transform, "TailL", new Vector3(-0.62f, 0.15f, -2.02f), new Vector3(0.4f, 0.14f, 0.05f), Emissive("TailGlow", new Color(0.9f, 0.15f, 0.12f), new Color(1f, 0.12f, 0.08f)));
        BoxChild(root.transform, "TailR", new Vector3(0.62f, 0.15f, -2.02f), new Vector3(0.4f, 0.14f, 0.05f), Emissive("TailGlow2", new Color(0.9f, 0.15f, 0.12f), new Color(1f, 0.12f, 0.08f)));

        // Колёса: пустышка-ось + цилиндр, чтобы можно было крутить.
        controller.wheelPivots = new Transform[4];
        Vector3[] wheelPos = {
            new Vector3(-0.88f, -0.26f, 1.32f),
            new Vector3(0.88f, -0.26f, 1.32f),
            new Vector3(-0.88f, -0.26f, -1.32f),
            new Vector3(0.88f, -0.26f, -1.32f)
        };
        for (int i = 0; i < wheelPos.Length; i++)
        {
            var pivot = new GameObject("Wheel" + i);
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = wheelPos[i];
            pivot.layer = CarLayer;

            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "Tire";
            cyl.transform.SetParent(pivot.transform, false);
            cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cyl.transform.localScale = new Vector3(0.72f, 0.12f, 0.72f);
            cyl.GetComponent<MeshRenderer>().sharedMaterial = matWheel;
            Object.DestroyImmediate(cyl.GetComponent<Collider>());

            controller.wheelPivots[i] = pivot.transform;
        }

        // Фары на ночь.
        for (int i = 0; i < 2; i++)
        {
            var lightGo = new GameObject("Headlight" + i);
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(i == 0 ? -0.62f : 0.62f, 0.12f, 2.1f);
            lightGo.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);

            var lamp = lightGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 45f;
            lamp.spotAngle = 65f;
            lamp.intensity = 3.4f;
            lamp.color = new Color(1f, 0.96f, 0.85f);
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
        }

        // Точка камеры.
        var camTarget = new GameObject("CameraTarget");
        camTarget.transform.SetParent(root.transform, false);
        camTarget.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        controller.cameraTarget = camTarget.transform;

        // Точка выхода водителя.
        var exit = new GameObject("SeatExit");
        exit.transform.SetParent(root.transform, false);
        exit.transform.localPosition = new Vector3(-2.4f, -0.45f, 0f);

        return root.transform;
    }

    static PlayerCharacter BuildPlayer()
    {
        var root = new GameObject("Player");
        root.layer = PlayerLayer;
        root.transform.position = PlayerSpawn;

        var cc = root.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.slopeLimit = 50f;
        cc.stepOffset = 0.35f;

        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.layer = PlayerLayer;
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        body.transform.localScale = new Vector3(0.9f, 0.9f, 0.9f);
        body.GetComponent<MeshRenderer>().sharedMaterial = matPlayer;
        Object.DestroyImmediate(body.GetComponent<Collider>());

        BoxChild(root.transform, "Visor", new Vector3(0f, 1.45f, 0.3f), new Vector3(0.32f, 0.18f, 0.2f), matGlass);

        var combat = root.AddComponent<CombatTarget>();
        combat.maxHealth = 100;
        root.AddComponent<PlayerCombat>();

        var weapons = root.AddComponent<WeaponSystem>();
        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(root.transform, false);
        muzzleGo.transform.localPosition = new Vector3(0.28f, 1.25f, 0.55f);
        weapons.muzzle = muzzleGo.transform;

        PlayerCharacter pc = root.AddComponent<PlayerCharacter>();
        var steps = root.AddComponent<Footsteps>();
        steps.player = pc;
        return pc;
    }

    static ThirdPersonCamera SetupCamera(Transform target)
    {
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        var camComp = go.AddComponent<Camera>();
        camComp.clearFlags = CameraClearFlags.SolidColor;
        camComp.backgroundColor = new Color(0.62f, 0.68f, 0.76f).linear;
        camComp.fieldOfView = 55f;
        camComp.nearClipPlane = 0.15f;
        camComp.farClipPlane = 220f;
        go.AddComponent<AudioListener>();

        var tpc = go.AddComponent<ThirdPersonCamera>();
        tpc.target = target;
        tpc.collisionMask = 1;
        tpc.Attach(target, 5.5f, 2.4f);
        return tpc;
    }

    // ---------------------------------------------------------------- HUD

    static Hud BuildHud(CarController car)
    {
        var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        var hud = canvasGo.AddComponent<Hud>();
        hud.car = null;

        // Деньги
        RectTransform moneyPanel = Rect("MoneyPanel", canvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(360f, 76f));
        var moneyBg = moneyPanel.gameObject.AddComponent<Image>();
        moneyBg.color = new Color(0f, 0f, 0f, 0.42f);
        moneyBg.raycastTarget = false;

        Text money = Label(moneyPanel, "15000 ₽", 38, TextAnchor.MiddleCenter, new Color(0.95f, 0.92f, 0.86f));
        hud.moneyText = money;

        // Здоровье.
        RectTransform hpRect = Rect("Health", canvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -112f), new Vector2(320f, 34f));
        var hpBg = hpRect.gameObject.AddComponent<Image>();
        hpBg.color = new Color(0f, 0f, 0f, 0.45f);
        hpBg.raycastTarget = false;

        RectTransform hpFillRt = Rect("Fill", hpRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(312f, 26f));
        var hpFill = hpFillRt.gameObject.AddComponent<Image>();
        hpFill.color = new Color(0.3f, 0.75f, 0.35f);
        hpFill.type = Image.Type.Filled;
        hpFill.fillMethod = Image.FillMethod.Horizontal;
        hpFill.fillOrigin = 0;
        hpFill.fillAmount = 1f;
        hpFill.raycastTarget = false;
        hud.healthFill = hpFill;

        // Район.
        RectTransform zoneRect = Rect("Zone", canvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -152f), new Vector2(440f, 36f));
        Text zoneLabel = Label(zoneRect, "", 26, TextAnchor.MiddleLeft, new Color(0.86f, 0.9f, 0.96f, 0.9f));
        hud.zoneText = zoneLabel;

        // FPS
        RectTransform fpsRect = Rect("Fps", canvas.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(200f, 56f));
        Text fps = Label(fpsRect, "— FPS", 30, TextAnchor.MiddleRight, new Color(0.85f, 0.95f, 0.85f));
        hud.fpsText = fps;

        // Скорость
        RectTransform speedRect = Rect("Speed", canvas.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 34f), new Vector2(320f, 70f));
        Text speed = Label(speedRect, "0 км/ч", 42, TextAnchor.MiddleRight, new Color(0.95f, 0.95f, 0.95f));
        hud.speedText = speed;
        speed.enabled = false;

        // Джойстик
        RectTransform joyRect = Rect("Joystick", canvas.transform, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(250f, 250f), new Vector2(300f, 300f));
        var joyBg = joyRect.gameObject.AddComponent<Image>();
        joyBg.sprite = circle;
        joyBg.color = new Color(0f, 0f, 0f, 0.35f);

        RectTransform knobRect = Rect("Knob", joyRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 130f));
        var knobImg = knobRect.gameObject.AddComponent<Image>();
        knobImg.sprite = circle;
        knobImg.color = new Color(1f, 1f, 1f, 0.55f);

        var joystick = joyRect.gameObject.AddComponent<VirtualJoystick>();
        joystick.area = joyRect;
        joystick.knob = knobRect;
        joystick.radius = 110f;

        // Тормоз
        RectTransform brakeRect = Rect("Brake", canvas.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-230f, 250f), new Vector2(210f, 210f));
        var brakeImg = brakeRect.gameObject.AddComponent<Image>();
        brakeImg.sprite = circle;
        brakeImg.color = new Color(0.72f, 0.16f, 0.16f, 0.82f);
        brakeRect.gameObject.AddComponent<HoldButton>();
        Label(brakeRect, "ТОРМОЗ", 26, TextAnchor.MiddleCenter, new Color(1f, 0.96f, 0.94f));

        // Действие (сесть / выйти)
        RectTransform actRect = Rect("Action", canvas.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-230f, 480f), new Vector2(170f, 170f));
        var actImg = actRect.gameObject.AddComponent<Image>();
        actImg.sprite = circle;
        actImg.color = new Color(0.16f, 0.62f, 0.32f, 0.88f);
        actRect.gameObject.AddComponent<TapButton>();
        Text actLabel = Label(actRect, "Сесть", 30, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f));

        hud.actionButton = actRect.gameObject;
        hud.actionLabel = actLabel;
        actRect.gameObject.SetActive(false);

        // Боевой блок: виден только пешком.
        var combatGo = new GameObject("Combat", typeof(RectTransform));
        combatGo.transform.SetParent(canvas.transform, false);
        var combatRt = combatGo.GetComponent<RectTransform>();
        combatRt.anchorMin = Vector2.zero;
        combatRt.anchorMax = Vector2.one;
        combatRt.offsetMin = Vector2.zero;
        combatRt.offsetMax = Vector2.zero;
        hud.combatRoot = combatGo;

        RectTransform fireRect = Rect("Fire", combatGo.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-250f, 270f), new Vector2(220f, 220f));
        var fireImg = fireRect.gameObject.AddComponent<Image>();
        fireImg.sprite = circle;
        fireImg.color = new Color(0.72f, 0.18f, 0.16f, 0.88f);
        fireRect.gameObject.AddComponent<HoldButton>();
        Label(fireRect, "ОГОНЬ", 30, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.92f));

        RectTransform aimRect = Rect("Aim", combatGo.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-500f, 340f), new Vector2(170f, 170f));
        var aimImg = aimRect.gameObject.AddComponent<Image>();
        aimImg.sprite = circle;
        aimImg.color = new Color(0.22f, 0.34f, 0.48f, 0.85f);
        aimRect.gameObject.AddComponent<TapButton>();
        Label(aimRect, "ПРИЦЕЛ", 24, TextAnchor.MiddleCenter, new Color(0.92f, 0.96f, 1f));

        RectTransform reloadRect = Rect("ReloadBtn", combatGo.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-500f, 160f), new Vector2(170f, 140f));
        var reloadImg = reloadRect.gameObject.AddComponent<Image>();
        reloadImg.sprite = circle;
        reloadImg.color = new Color(0.28f, 0.28f, 0.32f, 0.85f);
        reloadRect.gameObject.AddComponent<TapButton>();
        Label(reloadRect, "ПЕРЕЗ.", 24, TextAnchor.MiddleCenter, new Color(0.92f, 0.94f, 0.98f));

        hud.weaponLabels = new Text[4];
        for (int i = 0; i < 4; i++)
        {
            RectTransform slot = Rect("Slot" + i, combatGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-195f + i * 130f, 70f), new Vector2(110f, 76f));
            var slotImg = slot.gameObject.AddComponent<Image>();
            slotImg.color = new Color(0f, 0f, 0f, 0.5f);
            slot.gameObject.AddComponent<TapButton>();
            hud.weaponLabels[i] = Label(slot, (i + 1).ToString(), 34, TextAnchor.MiddleCenter, new Color(0.85f, 0.85f, 0.9f, 0.75f));
        }

        RectTransform ammoRect = Rect("Ammo", combatGo.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 120f), new Vector2(420f, 56f));
        Text ammoText = Label(ammoRect, "", 32, TextAnchor.MiddleRight, new Color(0.96f, 0.95f, 0.9f));
        hud.ammoText = ammoText;

        RectTransform crossRect = Rect("Crosshair", combatGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
        var crossImg = crossRect.gameObject.AddComponent<Image>();
        crossImg.sprite = circle;
        crossImg.color = new Color(1f, 1f, 1f, 0.85f);
        crossImg.raycastTarget = false;
        hud.crosshair = crossRect.gameObject;

        // Подсказка по управлению
        RectTransform hintRect = Rect("Hint", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(1200f, 46f));
        Label(hintRect, "Джойстик — газ и поворот   ·   ТОРМОЗ — стоп и задний ход", 26, TextAnchor.MiddleCenter, new Color(0.9f, 0.93f, 0.97f, 0.75f));

        // Всплывающие сообщения (зарплата).
        RectTransform toastRect = Rect("Toast", canvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -110f), new Vector2(460f, 52f));
        Text toast = Label(toastRect, "", 32, TextAnchor.MiddleLeft, new Color(0.72f, 0.96f, 0.62f));
        toastRect.anchoredPosition = new Vector2(24f, -196f);
        toast.enabled = false;
        hud.toastText = toast;

        // Газ отдельной кнопкой, чтобы не тянуть джойстик до упора.
        RectTransform gasRect = Rect("Gas", canvas.transform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-470f, 250f), new Vector2(190f, 190f));
        var gasImg = gasRect.gameObject.AddComponent<Image>();
        gasImg.sprite = circle;
        gasImg.color = new Color(0.18f, 0.52f, 0.30f, 0.82f);
        gasRect.gameObject.AddComponent<HoldButton>();
        Label(gasRect, "ГАЗ", 28, TextAnchor.MiddleCenter, new Color(1f, 0.97f, 0.94f));

        hud.gasButton = gasRect.gameObject;
        hud.brakeButton = brakeRect.gameObject;

        // Переключатель день/ночь.
        RectTransform nightRect = Rect("Night", canvas.transform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-130f, -116f), new Vector2(180f, 72f));
        var nightImg = nightRect.gameObject.AddComponent<Image>();
        nightImg.color = new Color(0f, 0f, 0f, 0.42f);
        nightButton = nightRect.gameObject.AddComponent<TapButton>();
        Label(nightRect, "НОЧЬ", 30, TextAnchor.MiddleCenter, new Color(0.9f, 0.93f, 1f));

        // Радар.
        RectTransform mapRect = Rect("Minimap", canvas.transform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-176f, -330f), new Vector2(280f, 280f));
        var mapBg = mapRect.gameObject.AddComponent<Image>();
        mapBg.color = new Color(0.04f, 0.06f, 0.08f, 0.62f);
        mapBg.raycastTarget = false;
        mapRect.gameObject.AddComponent<RectMask2D>();

        var content = new GameObject("MapContent", typeof(RectTransform));
        content.transform.SetParent(mapRect, false);
        var contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = Vector2.zero;
        contentRt.anchorMax = Vector2.one;
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        minimap = canvasGo.AddComponent<Minimap>();
        minimap.pixelsPerMeter = 1.4f;
        minimap.roadCenters = new[]
        {
            new Vector2(0f, -54f), new Vector2(0f, 54f), new Vector2(-54f, 0f), new Vector2(54f, 0f)
        };
        minimap.roadSizes = new[]
        {
            new Vector2(120f, 12f), new Vector2(120f, 12f), new Vector2(12f, 96f), new Vector2(12f, 96f)
        };
        minimap.roadLines = new RectTransform[minimap.roadCenters.Length];
        for (int i = 0; i < minimap.roadLines.Length; i++)
            minimap.roadLines[i] = MapDot(content.transform, "Road" + i, 0f, new Color(0.5f, 0.53f, 0.57f, 0.9f));

        minimap.jobMarkers = new RectTransform[JobSpots.Length];
        minimap.jobPositions = new Vector3[JobSpots.Length];
        for (int i = 0; i < JobSpots.Length; i++)
        {
            minimap.jobMarkers[i] = MapDot(content.transform, "JobMark" + i, 14f, new Color(0.98f, 0.82f, 0.28f, 0.95f));
            minimap.jobPositions[i] = JobSpots[i];
        }

        minimap.carMarker = MapDot(content.transform, "CarMark", 18f, new Color(0.95f, 0.42f, 0.35f, 1f));
        MapDot(content.transform, "PlayerMark", 14f, new Color(0.4f, 0.78f, 1f, 1f));

        return hud;
    }

    static RectTransform MapDot(Transform parent, string name, float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size > 0f ? new Vector2(size, size) : Vector2.zero;

        var img = go.GetComponent<Image>();
        if (size > 0f) img.sprite = circle;
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static Text Label(Transform parent, string text, int size, TextAnchor anchor, Color color)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // ---------------------------------------------------------------- примитивы

    static string Abs(string projectRelative)
    {
        return Path.Combine(Directory.GetParent(Application.dataPath).FullName, projectRelative);
    }

    static GameObject Box(string name, Vector3 pos, Vector3 size, Material mat, bool render = true, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.position = pos;
        go.transform.localScale = size;

        var mr = go.GetComponent<MeshRenderer>();
        if (render) mr.sharedMaterial = mat;
        else mr.enabled = false;

        var col = go.GetComponent<Collider>();
        if (!collider && col != null) Object.DestroyImmediate(col);
        return go;
    }

    static GameObject BoxChild(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static void SetTiling(GameObject go, Vector2 tiling)
    {
        var mr = go.GetComponent<MeshRenderer>();
        if (mr == null) return;
        var mpb = new MaterialPropertyBlock();
        mr.GetPropertyBlock(mpb);
        mpb.SetVector("_BaseMap_ST", new Vector4(tiling.x, tiling.y, 0f, 0f));
        mr.SetPropertyBlock(mpb);
    }
}
