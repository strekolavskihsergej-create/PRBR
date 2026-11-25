using System.Collections;
using System.IO;
using System.Reflection;
using BlackRussia;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlackRussia.Tests
{
    /// <summary>
    /// Прогон вертикального среза в реальном PlayMode: ходьба, посадка, разгон,
    /// задний ход после удержания тормоза, заезд на бордюр 0.15 м и HUD.
    /// Ввод подставляется в InputHub через рефлексию — Update хаба отключается,
    /// дальше работают настоящие игровые скрипты и физика.
    /// </summary>
    public class SlicePlayTests
    {
        static readonly PropertyInfo MoveProp = typeof(InputHub).GetProperty("Move");
        static readonly PropertyInfo BrakeProp = typeof(InputHub).GetProperty("Brake");
        static readonly PropertyInfo GasProp = typeof(InputHub).GetProperty("Gas");
        static readonly FieldInfo ActionField = typeof(InputHub).GetField("actionQueued", BindingFlags.Instance | BindingFlags.NonPublic);

        InputHub hub;
        CarController car;
        PlayerCharacter player;
        Hud hud;
        CarSeat seat;
        ThirdPersonCamera cam;

        [UnitySetUp]
        public IEnumerator LoadSlice()
        {
            PlayerPrefs.DeleteAll();
            SceneManager.LoadScene("BlackRussia", LoadSceneMode.Single);
            yield return null;
            yield return null;
            yield return new WaitForFixedUpdate();

            hub = Object.FindAnyObjectByType<InputHub>();
            car = Object.FindAnyObjectByType<CarController>();
            player = Object.FindAnyObjectByType<PlayerCharacter>();
            hud = Object.FindAnyObjectByType<Hud>();
            seat = Object.FindAnyObjectByType<CarSeat>();
            cam = Object.FindAnyObjectByType<ThirdPersonCamera>();

            Assert.IsNotNull(hub, "InputHub не найден в сцене");
            Assert.IsNotNull(car, "CarController не найден в сцене");
            Assert.IsNotNull(player, "PlayerCharacter не найден в сцене");
            Assert.IsNotNull(hud, "Hud не найден в сцене");
            Assert.IsNotNull(seat, "CarSeat не найден в сцене");
            Assert.IsNotNull(cam, "ThirdPersonCamera не найден в сцене");

            // Хаб больше не перетирает состояние ввода каждый кадр — ввод задаём мы.
            hub.enabled = false;
            Move = Vector2.zero;
            Brake = false;
        }

        // ------------------------------------------------------------ ввод

        Vector2 Move
        {
            get { return (Vector2)MoveProp.GetValue(hub); }
            set { MoveProp.GetSetMethod(true).Invoke(hub, new object[] { value }); }
        }

        bool Brake
        {
            get { return (bool)BrakeProp.GetValue(hub); }
            set { BrakeProp.GetSetMethod(true).Invoke(hub, new object[] { value }); }
        }

        bool Gas
        {
            get { return (bool)GasProp.GetValue(hub); }
            set { GasProp.GetSetMethod(true).Invoke(hub, new object[] { value }); }
        }

        void PressAction()
        {
            ActionField.SetValue(hub, true);
        }

        Vector2 CameraRelative(Vector3 worldDir)
        {
            Camera c = Camera.main;
            if (c == null) return new Vector2(worldDir.x, worldDir.z);
            Vector3 local = Quaternion.Inverse(c.transform.rotation) * worldDir;
            return new Vector2(local.x, local.z);
        }

        // ------------------------------------------------------------ сценарии

        [UnityTest]
        public IEnumerator _01_Hud_ShowsMoneyAndFps()
        {
            yield return new WaitForSeconds(1.1f);

            Assert.IsNotNull(hud.moneyText, "HUD: нет текста денег");
            Assert.AreEqual(Hud.FormatMoney(15000), hud.moneyText.text, "HUD: деньги показаны неверно");
            Assert.AreEqual("15 000 ₽", hud.moneyText.text, "HUD: ожидался формат «15 000 ₽»");

            Assert.IsNotNull(hud.fpsText, "HUD: нет текста FPS");
            string fps = hud.fpsText.text;
            Debug.Log("[Slice] HUD: деньги='" + hud.moneyText.text + "', FPS='" + fps + "'");
            Assert.That(fps, Does.Match(@"^\d+ FPS$"), "HUD: FPS не обновился, текст = '" + fps + "'");
            Assert.Greater(int.Parse(fps.Split(' ')[0]), 0, "HUD: FPS равен нулю");

            Assert.That(hud.ammoText.text, Does.Contain("Кулаки"), "HUD не показывает оружие");
            Assert.AreEqual(1f, hud.healthFill.fillAmount, 0.01f, "Полоса здоровья не заполнена");
        }

        [UnityTest]
        public IEnumerator _02_Walking_MovesAndStops()
        {
            var map = Object.FindAnyObjectByType<Minimap>();
            Assert.IsNotNull(map, "В HUD нет радара");
            Assert.IsNotNull(map.carMarker, "На радаре нет метки машины");
            Assert.AreEqual(4, map.jobMarkers.Length, "На радаре не все точки работы");
            Assert.AreNotEqual(Vector2.zero, map.carMarker.anchoredPosition, "Метка машины не легла на радар");
            Assert.AreNotEqual(Vector2.zero, map.roadLines[0].sizeDelta, "Дорога на радаре не нарисована");

            Vector3 start = player.transform.position;

            Move = new Vector2(0f, 1f);
            yield return new WaitForSeconds(1.5f);
            Move = Vector2.zero;
            yield return new WaitForSeconds(0.6f);

            float walked = Vector3.Distance(start, player.transform.position);
            Debug.Log("[Slice] Ходьба: пройдено " + walked.ToString("0.00") + " м за 1.5 с");
            Assert.Greater(walked, 2.5f, "Игрок почти не сдвинулся — ходьба не работает");
            Assert.Greater(player.transform.position.z, start.z + 1f, "Игрок идёт не туда, куда смотрит камера");

            Vector3 stopped = player.transform.position;
            yield return new WaitForSeconds(0.4f);
            Assert.Less(Vector3.Distance(stopped, player.transform.position), 0.15f, "Игрок не останавливается после отпускания джойстика");
        }

        [UnityTest]
        public IEnumerator _03_Seat_EnterCarSwitchesControlAndCamera()
        {
            yield return WalkToCar();

            Assert.IsFalse(seat.Occupied, "Игрок оказался в машине без нажатия кнопки");
            Assert.IsTrue(hud.actionButton.activeSelf, "Кнопка «Сесть» не появилась рядом с машиной");
            Assert.AreEqual("Сесть", hud.actionLabel.text, "Подпись кнопки действия не «Сесть»");

            PressAction();
            yield return null;
            yield return null;

            Assert.IsTrue(seat.Occupied, "Посадка не произошла");
            Assert.IsTrue(car.hasDriver, "CarController.hasDriver не включился");
            Assert.IsFalse(player.gameObject.activeSelf, "Игрок не спрятался в машине");
            Assert.AreSame(car, hud.car, "HUD не переключился на машину");
            Assert.AreSame(car.cameraTarget, cam.target, "Камера не переехала к машине");
            Assert.AreEqual("Выйти", hud.actionLabel.text, "Подпись кнопки действия не «Выйти»");

            PressAction();
            yield return null;
            yield return null;

            Assert.IsFalse(seat.Occupied, "Выход из машины не сработал");
            Assert.IsFalse(car.hasDriver, "hasDriver не выключился после выхода");
            Assert.IsTrue(player.gameObject.activeSelf, "Игрок не вернулся на улицу");
            Assert.AreSame(player.transform, cam.target, "Камера не вернулась к игроку");
            Assert.Less(Vector3.Distance(player.transform.position, car.transform.position), 4.5f, "Игрок вышел слишком далеко от машины");
        }

        [UnityTest]
        public IEnumerator _04_Drive_AcceleratesAndShowsSpeed()
        {
            yield return SeatInCar();

            Move = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2.5f);

            float speed = car.SpeedKmh;
            var rb = car.GetComponent<Rigidbody>();
            var groundedField = typeof(CarController).GetField("grounded", BindingFlags.Instance | BindingFlags.NonPublic);
            Debug.Log("[Slice] Разгон: " + speed.ToString("0.0") + " км/ч за 2.5 с; sleeping=" + rb.IsSleeping() +
                      ", kinematic=" + rb.isKinematic + ", grounded=" + (groundedField != null ? groundedField.GetValue(car) : null) +
                      ", vel=" + rb.linearVelocity.ToString("0.000") + ", move=" + hub.Move + ", hasDriver=" + car.hasDriver);
            Assert.Greater(speed, 25f, "Машина не разгоняется (скорость " + speed.ToString("0.0") + " км/ч)");
            Assert.LessOrEqual(speed, car.maxSpeedKmh + 1f, "Машина превысила максималку");

            var engine = car.GetComponent<EngineSound>();
            Assert.IsNotNull(engine, "У машины нет звука двигателя");
            var source = engine.Source;
            Assert.IsNotNull(source, "Источник звука двигателя не создан");
            Assert.IsNotNull(source.clip, "Клип двигателя не сгенерирован");
            Assert.Greater(source.volume, 0f, "Звук двигателя выключен при вождении");
            Assert.Greater(source.pitch, 1.2f, "Тон двигателя не растёт со скоростью: " + source.pitch.ToString("0.00"));

            Assert.IsTrue(hud.speedText.enabled, "HUD не показывает скорость при вождении");
            Assert.That(hud.speedText.text, Does.Contain("км/ч"), "HUD: скорость без единиц, текст = '" + hud.speedText.text + "'");
            Assert.That(hud.speedText.text, Does.Not.Contain("R"), "HUD показывает задний ход при движении вперёд");

            Move = Vector2.zero;
            yield return null;
        }

        [UnityTest]
        public IEnumerator _05_Reverse_AfterHoldingBrake()
        {
            yield return SeatInCar();

            Move = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2f);
            Move = Vector2.zero;

            float t0 = Time.time;
            Brake = true;
            while (!car.Reversing && Time.time - t0 < 5f) yield return null;

            Assert.IsTrue(car.Reversing, "Задний ход не включился после удержания тормоза " + (Time.time - t0).ToString("0.00") + " с");
            Assert.Less(Time.time - t0, 3f, "Задний ход включается слишком поздно — " + (Time.time - t0).ToString("0.00") + " с");

            yield return new WaitForSeconds(1.5f);

            float reverse = car.SpeedKmh;
            Debug.Log("[Slice] Задний ход: " + reverse.ToString("0.0") + " км/ч, HUD = '" + hud.speedText.text + "'");
            Assert.IsTrue(car.Reversing, "Задний ход сбросился, хотя тормоз удерживается");
            Assert.Greater(reverse, 4f, "Машина почти не едет назад");
            Assert.LessOrEqual(reverse, car.reverseSpeedKmh + 1f, "Задний ход быстрее заданного лимита");
            Assert.That(hud.speedText.text, Does.Contain("R"), "HUD не показывает индикатор заднего хода");

            Brake = false;
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(car.Reversing, "Задний ход не отключился после отпускания тормоза");
        }

        [UnityTest]
        public IEnumerator _06_Curb_CarClimbs15cmStep()
        {
            yield return SeatInCar();

            // Отдельная ровная площадка и плита высотой 0.15 м — геометрия бордюра из сцены.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "TestGround";
            ground.transform.position = new Vector3(1000f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(80f, 1f, 80f);

            var curb = GameObject.CreatePrimitive(PrimitiveType.Cube);
            curb.name = "TestCurb";
            curb.transform.position = new Vector3(1000f, 0.075f, -2f);
            curb.transform.localScale = new Vector3(60f, 0.15f, 20f);

            var rb = car.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = new Vector3(1000f, 0.62f, -26f);
            rb.rotation = Quaternion.identity;
            Physics.SyncTransforms();

            yield return new WaitForFixedUpdate();
            float startY = car.transform.position.y;

            Move = new Vector2(0f, 1f);
            float maxY = startY;
            float t0 = Time.time;
            while (Time.time - t0 < 2.4f)
            {
                if (car.transform.position.y > maxY) maxY = car.transform.position.y;
                yield return null;
            }
            Move = Vector2.zero;
            yield return new WaitForSeconds(0.6f);

            float finalY = car.transform.position.y;
            Debug.Log("[Slice] Бордюр: старт y=" + startY.ToString("0.00") + ", максимум y=" + maxY.ToString("0.00") +
                      ", после подъёма y=" + finalY.ToString("0.00") + ", подъём " + (maxY - startY).ToString("0.00") +
                      " м, z=" + car.transform.position.z.ToString("0.0"));

            Assert.Greater(car.transform.position.z, -12f, "Машина застряла перед бордюром (z=" + car.transform.position.z.ToString("0.0") + ")");
            Assert.Greater(maxY - startY, 0.1f, "Машина не заехала на бордюр 0.15 м (подъём " + (maxY - startY).ToString("0.00") + " м)");
            Assert.Less(maxY - startY, 0.35f, "Машина взлетает над бордюром (подъём " + (maxY - startY).ToString("0.00") + " м)");
            Assert.Greater(finalY, startY + 0.1f, "Машина не удержалась на бордюре (y=" + finalY.ToString("0.00") + ")");
        }

        [UnityTest]
        public IEnumerator _07_Job_PaysMoney()
        {
            // Порталы работ разбросаны по кольцу — идём до ближайшего, не завися от порядка в сцене.
            JobPoint[] jobs = Object.FindObjectsByType<JobPoint>(FindObjectsSortMode.None);
            Assert.Greater(jobs.Length, 0, "В сцене нет точек работы");

            JobPoint job = jobs[0];
            float best = float.MaxValue;
            for (int i = 0; i < jobs.Length; i++)
            {
                if (jobs[i].stand == null) continue;
                float d = Vector3.Distance(player.transform.position, jobs[i].stand.position);
                if (d < best) { best = d; job = jobs[i]; }
            }

            Assert.IsNotNull(job.stand, "У точки работы нет стойки");

            int before = hud.money;

            float t0 = Time.time;
            while (Vector3.Distance(player.transform.position, job.stand.position) > 2.2f && Time.time - t0 < 10f)
            {
                Vector3 dir = job.stand.position - player.transform.position;
                dir.y = 0f;
                Move = CameraRelative(dir.normalized);
                yield return null;
            }
            Move = Vector2.zero;
            yield return new WaitForSeconds(0.3f);

            float dist = Vector3.Distance(player.transform.position, job.stand.position);
            Assert.Less(dist, 2.8f, "Игрок не дошёл до работы, осталось " + dist.ToString("0.0") + " м");
            Assert.AreEqual(job.title, hud.actionLabel.text, "Кнопка действия не показывает название работы");

            PressAction();
            yield return null;
            yield return null;

            Assert.AreEqual(before + job.pay, hud.money, "Зарплата не начислилась");
            Assert.AreEqual(Hud.FormatMoney(before + job.pay), hud.moneyText.text, "HUD не обновил деньги после смены");
            Assert.IsTrue(hud.toastText.enabled, "Всплывающее сообщение о зарплате не показано");
            Debug.Log("[Slice] Работа: было " + before + ", стало " + hud.money + ", HUD = '" + hud.moneyText.text + "'");
        }

        [UnityTest]
        public IEnumerator _08_Save_PersistsMoney()
        {
            var save = Object.FindAnyObjectByType<SaveProgress>();
            Assert.IsNotNull(save, "В сцене нет сохранения прогресса");

            hud.money = 22222;
            yield return null;
            save.Save();

            Assert.AreEqual(22222, PlayerPrefs.GetInt("br.money", -1), "Деньги не сохранились в PlayerPrefs");

            PlayerPrefs.SetInt("br.money", 31337);
            save.Load();
            Assert.AreEqual(31337, hud.money, "Загрузка не вернула сохранённые деньги");
            Debug.Log("[Slice] Сохранение: записано 22222, загружено " + hud.money);
        }

        [UnityTest]
        public IEnumerator _09_Preview_RendersFrame()
        {
            // Камера с RenderTexture рендерится самим URP на следующем кадре игры.
            var camGo = new GameObject("PreviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 320f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.68f, 0.76f).linear;
            camGo.transform.position = new Vector3(-52f, 3.4f, -57.5f);
            camGo.transform.LookAt(new Vector3(-22f, 1.2f, -54.5f));

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;

            yield return null;
            yield return null;

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);

            // В RenderTexture приходят линейные значения — переводим в sRGB, иначе кадр тёмный.
            Color[] pixels = tex.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                pixels[i] = new Color(Mathf.LinearToGammaSpace(c.r), Mathf.LinearToGammaSpace(c.g), Mathf.LinearToGammaSpace(c.b), 1f);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            RenderTexture.active = previous;

            const string dir = "D:/ZaharRP-Client/builds";
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(dir + "/slice-preview.png", tex.EncodeToPNG());

            cam.targetTexture = null;
            Object.Destroy(tex);
            Object.Destroy(rt);
            Object.Destroy(camGo);

            Assert.IsTrue(File.Exists(dir + "/slice-preview.png"), "Кадр не сохранился");
            Debug.Log("[Slice] Кадр сцены: " + dir + "/slice-preview.png");
        }

        [UnityTest]
        public IEnumerator _10_Traffic_CarsDriveRing()
        {
            var traffic = Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(traffic.Length, 4, "На кольце нет NPC-машин");

            var before = new Vector3[traffic.Length];
            for (int i = 0; i < traffic.Length; i++) before[i] = traffic[i].transform.position;

            yield return new WaitForSeconds(1.2f);

            int moved = 0;
            for (int i = 0; i < traffic.Length; i++)
            {
                if (Vector3.Distance(before[i], traffic[i].transform.position) > 0.5f) moved++;
            }

            Debug.Log("[Slice] Трафик: машин " + traffic.Length + ", сдвинулось " + moved);
            Assert.GreaterOrEqual(moved, 3, "NPC-машины стоят на месте");
        }

        [UnityTest]
        public IEnumerator _11_Night_SwitchesLights()
        {
            var dayNight = Object.FindAnyObjectByType<DayNight>();
            Assert.IsNotNull(dayNight, "В сцене нет переключателя день/ночь");
            Assert.IsNotNull(dayNight.toggleButton, "Нет кнопки НОЧЬ");

            float dayIntensity = dayNight.sun != null ? dayNight.sun.intensity : 0f;

            dayNight.toggleButton.Pressed = true;
            yield return null;
            yield return null;

            Assert.IsTrue(dayNight.night, "Ночь не включилась");
            Assert.Less(dayNight.sun.intensity, dayIntensity * 0.5f, "Солнце не погасло ночью");

            var lights = car.GetComponentsInChildren<Light>(true);
            Assert.GreaterOrEqual(lights.Length, 2, "У машины нет фар");
            Assert.IsTrue(lights[0].enabled, "Фары не включились ночью");

            dayNight.toggleButton.Pressed = true;
            yield return null;
            yield return null;

            Assert.IsFalse(dayNight.night, "День не вернулся");
            Assert.IsFalse(lights[0].enabled, "Фары не выключились днём");
            Debug.Log("[Slice] Ночь: солнце " + dayNight.sun.intensity.ToString("0.00") + " днём, фары переключаются");
        }

        [UnityTest]
        public IEnumerator _12_GasButton_DrivesCar()
        {
            yield return SeatInCar();

            Assert.IsNotNull(hub.gasButton, "В HUD нет кнопки ГАЗ");

            Move = Vector2.zero;
            Gas = true;
            yield return new WaitForSeconds(1.5f);
            Gas = false;

            Debug.Log("[Slice] Кнопка ГАЗ: " + car.SpeedKmh.ToString("0.0") + " км/ч");
            Assert.Greater(car.SpeedKmh, 12f, "Машина не едет от кнопки ГАЗ");
        }

        [UnityTest]
        public IEnumerator _13_Cloud_PushesAndPullsProfile()
        {
            var cloud = Object.FindAnyObjectByType<CloudSave>();
            Assert.IsNotNull(cloud, "Нет облачного сохранения");

            // Стартовый Pull к боевому серверу может быть ещё в полёте.
            float wait = 0f;
            while (cloud.Busy && wait < 15f) { wait += Time.deltaTime; yield return null; }

            cloud.baseUrl = "http://127.0.0.1:3000";
            hud.money = 4321;

            yield return cloud.Push();

            if (!cloud.LastStatus.StartsWith("сохранено"))
                Assert.Ignore("сервер не запущен: " + cloud.LastStatus);

            hud.money = 0;
            yield return cloud.Pull();

            Assert.AreEqual(4321, hud.money, "Сервер не вернул сохранённые деньги");
            Debug.Log("[Slice] Облако: " + cloud.LastStatus + ", деньги " + hud.money);
        }

        [UnityTest]
        public IEnumerator _14_Pistol_ShootsGangMember()
        {
            var weapons = player.GetComponent<WeaponSystem>();
            Assert.IsNotNull(weapons, "У игрока нет оружия");

            weapons.Select(1);
            yield return null;

            Assert.AreEqual("Пистолет", weapons.CurrentWeapon.name, "Не переключилось на пистолет");
            Assert.That(hud.ammoText.text, Does.Contain("Пистолет"), "HUD не показал пистолет");

            GangMember member = Object.FindObjectsByType<GangMember>(FindObjectsSortMode.None)[0];
            Assert.IsNotNull(member, "Нет бандитов");

            member.transform.position = player.transform.position + player.transform.forward * 3f + Vector3.up * 0.1f;
            Physics.SyncTransforms();

            CombatTarget target = member.GetComponent<CombatTarget>();
            int before = target.Health;
            int magBefore = weapons.AmmoInMag;

            bool fired = weapons.TryFire();
            yield return null;

            Assert.IsTrue(fired, "Пистолет не выстрелил");
            Assert.Less(target.Health, before, "Пуля не попала в бандита (" + target.Health + ")");
            Assert.AreEqual(magBefore - 1, weapons.AmmoInMag, "Патрон не потратился");
            Debug.Log("[Slice] Пистолет: урон " + (before - target.Health) + ", в магазине " + weapons.AmmoInMag);
        }

        [UnityTest]
        public IEnumerator _15_Melee_PunchesGangMember()
        {
            var weapons = player.GetComponent<WeaponSystem>();
            weapons.Select(0);
            yield return null;

            Assert.IsTrue(weapons.CurrentWeapon.melee, "Первый слот — не кулаки");

            GangMember member = Object.FindObjectsByType<GangMember>(FindObjectsSortMode.None)[0];
            member.transform.position = player.transform.position + player.transform.forward * 1.2f + Vector3.up * 0.05f;
            Physics.SyncTransforms();

            CombatTarget target = member.GetComponent<CombatTarget>();
            int before = target.Health;

            bool hit = weapons.TryFire();
            yield return null;

            Assert.IsTrue(hit, "Удар не сработал");
            Assert.Less(target.Health, before, "Кулак не достал бандита (" + target.Health + ")");
            Debug.Log("[Slice] Кулаки: урон " + (before - target.Health));
        }

        [UnityTest]
        public IEnumerator _16_Reload_FillsMagazine()
        {
            var weapons = player.GetComponent<WeaponSystem>();
            weapons.Select(1);
            yield return new WaitForSeconds(0.3f);

            weapons.TryFire();
            yield return new WaitForSeconds(0.3f);

            int afterShot = weapons.AmmoInMag;
            Assert.Less(afterShot, weapons.CurrentWeapon.magSize, "Магазин не уменьшился после выстрела");

            weapons.Reload();
            yield return new WaitForSeconds(1.4f);

            Assert.AreEqual(weapons.CurrentWeapon.magSize, weapons.AmmoInMag, "Перезарядка не восстановила магазин");
            Debug.Log("[Slice] Перезарядка: " + afterShot + " -> " + weapons.AmmoInMag);
        }

        [UnityTest]
        public IEnumerator _17_Gangs_ClearingZoneCapturesIt()
        {
            var zones = Object.FindObjectsByType<GangZone>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(zones.Length, 3, "В городе меньше трёх районов");

            GangZone zone = zones[0];
            var members = Object.FindObjectsByType<GangMember>(FindObjectsSortMode.None);

            int killed = 0;
            for (int i = 0; i < members.Length; i++)
            {
                if (members[i].zone != zone) continue;
                members[i].GetComponent<CombatTarget>().ApplyDamage(999, members[i].transform.position, Vector3.forward);
                killed++;
            }

            yield return null;

            Assert.GreaterOrEqual(killed, 3, "В районе было меньше трёх бойцов");
            Assert.IsTrue(zone.captured, "Район не перешёл к игроку после зачистки");
            Debug.Log("[Slice] Банды: район «" + zone.zoneName + "» забран, бойцов " + killed);
        }

        [UnityTest]
        public IEnumerator _18_Gangs_AttackPlayerInTheirTurf()
        {
            // Берём район с живыми бойцами (сцена свежая — все районы чужие).
            GangZone[] zones = Object.FindObjectsByType<GangZone>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(zones.Length, 1, "В городе нет районов");

            GangZone zone = null;
            GangMember[] allMembers = Object.FindObjectsByType<GangMember>(FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null || zones[i].captured) continue;
                int alive = 0;
                for (int j = 0; j < allMembers.Length; j++)
                    if (allMembers[j] != null && allMembers[j].zone == zones[i] && allMembers[j].GetComponent<CombatTarget>().IsAlive) alive++;
                if (alive > 0) { zone = zones[i]; break; }
            }
            Assert.IsNotNull(zone, "Нет района с живыми бойцами");

            // Игрок пешком, ставим в центр чужого района.
            CombatTarget combat = player.GetComponent<CombatTarget>();
            Assert.IsNotNull(combat, "У игрока нет здоровья");
            combat.maxHealth = 500;
            combat.ResetHealth();

            player.transform.position = zone.transform.position + new Vector3(0f, 0.2f, 0f);
            Physics.SyncTransforms();

            int healthBefore = combat.Health;
            float t0 = Time.time;
            while (Time.time - t0 < 2.5f)
            {
                // Держим игрока в районе, чтобы бойцы не потеряли цель и продолжали атаку.
                if (Vector3.Distance(player.transform.position, zone.transform.position) > zone.radius * 0.6f)
                {
                    player.transform.position = zone.transform.position + new Vector3(0f, 0.2f, 0f);
                    Physics.SyncTransforms();
                }
                yield return null;
            }

            int healthAfter = combat.Health;
            Debug.Log("[Slice] Банды атакуют игрока: здоровье " + healthBefore + " -> " + healthAfter);

            Assert.Less(healthAfter, healthBefore, "Бойцы не сняли здоровье игроку — остались стоять на месте");
        }

        // ------------------------------------------------------------ помощники

        IEnumerator WalkToCar()
        {
            float t0 = Time.time;
            while (Vector3.Distance(player.transform.position, car.transform.position) > 2.8f && Time.time - t0 < 12f)
            {
                Vector3 toCar = car.transform.position - player.transform.position;
                toCar.y = 0f;
                Move = CameraRelative(toCar.normalized);
                yield return null;
            }

            Move = Vector2.zero;
            yield return new WaitForSeconds(0.3f);

            float dist = Vector3.Distance(player.transform.position, car.transform.position);
            Assert.Less(dist, 3.4f, "Игрок не смог дойти до машины, осталось " + dist.ToString("0.0") + " м");
            Assert.Greater(dist, 0.5f, "Игрок стоит вплотную к машине и застрял");
        }

        IEnumerator SeatInCar()
        {
            yield return WalkToCar();

            PressAction();
            yield return null;
            yield return null;

            Assert.IsTrue(seat.Occupied, "Не удалось сесть в машину для этого теста");
            Assert.IsTrue(car.hasDriver, "hasDriver не включился при посадке");

            // Ставим машину на прямую ровную дорогу, вдали от домов и бордюров.
            var rb = car.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = new Vector3(-40f, 0.62f, -54f);
            rb.rotation = Quaternion.Euler(0f, 90f, 0f);
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
        }
    }
}
