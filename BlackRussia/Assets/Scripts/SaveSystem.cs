using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudSave;
using Unity.Services.Core;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Cloud progress (Unity Cloud Save). The local copy in PlayerPrefs stays the source the game reads, so the game
    /// works offline; this class mirrors it to the cloud and brings it back.
    /// A guest (anonymous) profile is tied to the device: reinstalling the game or clearing its data loses it for good.
    /// To survive that, the player creates an account (username + password) in "Профиль"; on a new device they sign in
    /// and the saved progress is pulled down and applied to the running game.
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        public static SaveSystem Instance;

        const string ProfileKey = "profile", AtKey = "br.localAt";
        const float CheckEvery = 20f, RetryEvery = 60f;

        [Serializable]
        class Profile
        {
            public long savedAt;
            public int money, bank, gang, job, doneC, doneT, doneK;
            public string turf, quests;
            public float food, water;
        }

        enum State { Connecting, Online, Offline }

        State state = State.Connecting;
        string username, lastError = "", lastJson = "";
        long lastSyncTicks;
        bool busy;
        float nextCheck, nextRetry;
        TouchUi ui;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public void Init(TouchUi u)
        {
            Instance = this;
            ui = u;
            ui.AddCornerButton("Профиль", 1, OpenMenu);
            nextCheck = Time.time + CheckEvery;
            _ = ConnectAsync();
        }

        // ---- Snapshot of the local progress ----

        static long LocalAt { get => long.Parse(PlayerPrefs.GetString(AtKey, "0")); set => PlayerPrefs.SetString(AtKey, value.ToString()); }

        static Profile Snapshot() => new Profile
        {
            money = PlayerPrefs.GetInt("br.money", 5000),
            bank = PlayerPrefs.GetInt("br.bank", 0),
            gang = PlayerPrefs.GetInt("br.gang", -1),
            job = PlayerPrefs.GetInt("br.job", (int)JobKind.Courier),
            doneC = PlayerPrefs.GetInt("br.jobdone.1", 0),
            doneT = PlayerPrefs.GetInt("br.jobdone.2", 0),
            doneK = PlayerPrefs.GetInt("br.jobdone.3", 0),
            turf = PlayerPrefs.GetString("br.turf", ""),
            quests = PlayerPrefs.GetString("br.quests", ""),
            food = PlayerPrefs.GetFloat("br.food", 0.8f),
            water = PlayerPrefs.GetFloat("br.water", 0.8f),
        };

        // Food and water drift every second, so they must not count as "progress changed".
        static string ProgressJson()
        {
            var p = Snapshot();
            p.food = p.water = 0f;
            return JsonUtility.ToJson(p);
        }

        void Apply(Profile p)
        {
            PlayerPrefs.SetInt("br.money", p.money);
            PlayerPrefs.SetInt("br.bank", p.bank);
            PlayerPrefs.SetInt("br.gang", p.gang);
            PlayerPrefs.SetInt("br.job", p.job);
            PlayerPrefs.SetInt("br.jobdone.1", p.doneC);
            PlayerPrefs.SetInt("br.jobdone.2", p.doneT);
            PlayerPrefs.SetInt("br.jobdone.3", p.doneK);
            PlayerPrefs.SetString("br.turf", p.turf ?? "");
            PlayerPrefs.SetString("br.quests", p.quests ?? "");
            PlayerPrefs.SetFloat("br.food", p.food);
            PlayerPrefs.SetFloat("br.water", p.water);
            PlayerPrefs.Save();

            // Bring the running game in line with what was just written.
            Wallet.Reload();
            Bank.Reload();
            NeedsSystem.Instance?.Reload();
            GangSystem.Instance?.Reload();
            JobSystem.Instance?.Reload();
            QuestSystem.Instance?.Reload();
            ui.SetMoney(Wallet.Money);
        }

        // ---- Connection ----

        async Task ConnectAsync()
        {
            if (busy) return;
            busy = true;
            state = State.Connecting;
            try
            {
                if (UnityServices.State == ServicesInitializationState.Uninitialized) await UnityServices.InitializeAsync();
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                await RefreshAccountAsync();
                await SyncAsync(false);
                state = State.Online;
                lastError = "";
            }
            catch (Exception e) { Fail(e); }
            finally { busy = false; }
        }

        async Task RefreshAccountAsync()
        {
            var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
            username = string.IsNullOrEmpty(info.Username) ? null : info.Username;
        }

        void Fail(Exception e)
        {
            state = State.Offline;
            lastError = e is RequestFailedException rf ? rf.Message : e.Message;
            nextRetry = Time.time + RetryEvery;
        }

        /// <summary>
        /// Compares the cloud copy with the local one. A forced pull (right after signing in to an account) always takes the
        /// cloud copy if it exists; otherwise the newer side wins.
        /// </summary>
        async Task SyncAsync(bool forcePull)
        {
            var r = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { ProfileKey });
            if (r.TryGetValue(ProfileKey, out var item))
            {
                var cloud = JsonUtility.FromJson<Profile>(item.Value.GetAs<string>());
                if (cloud != null && (forcePull || cloud.savedAt > LocalAt))
                {
                    Apply(cloud);
                    LocalAt = cloud.savedAt;
                    lastJson = ProgressJson();
                    lastSyncTicks = cloud.savedAt;
                    ui.Toast("Прогресс загружен из облака.", 3f);
                    return;
                }
            }
            await PushAsync(true);
        }

        async Task PushAsync(bool always)
        {
            string json = ProgressJson();
            if (!always && json == lastJson) return;
            if (json != lastJson) LocalAt = DateTime.UtcNow.Ticks;
            var p = Snapshot();
            p.savedAt = LocalAt == 0 ? DateTime.UtcNow.Ticks : LocalAt;
            LocalAt = p.savedAt;
            await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object> { { ProfileKey, JsonUtility.ToJson(p) } });
            lastJson = json;
            lastSyncTicks = p.savedAt;
            state = State.Online;
        }

        void Update()
        {
            if (busy || Time.time < nextCheck) return;
            nextCheck = Time.time + CheckEvery;
            if (state == State.Online) _ = GuardedPush();
            else if (Time.time >= nextRetry) _ = ConnectAsync();
        }

        async Task GuardedPush()
        {
            busy = true;
            try { await PushAsync(false); }
            catch (Exception e) { Fail(e); }
            finally { busy = false; }
        }

        void OnApplicationPause(bool paused)
        {
            // Leaving the app is the moment progress is most likely to be lost: push what changed, best effort.
            if (paused && state == State.Online && !busy) _ = GuardedPush();
        }

        // ---- Profile menu ----

        string StatusText()
        {
            string who = username != null ? $"Аккаунт: {username}" : "Гостевой профиль (после переустановки игры прогресс пропадёт)";
            string cloud = state == State.Online ? "облако подключено" : state == State.Connecting ? "подключение…" : "облако недоступно, прогресс хранится на телефоне";
            string last = lastSyncTicks > 0 ? "   Сохранено: " + new DateTime(lastSyncTicks, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM HH:mm") : "";
            return $"{who}\nСтатус: {cloud}.{last}";
        }

        void OpenMenu()
        {
            if (ui.DialogOpen) return;
            var opts = new List<string>();
            if (username == null) { opts.Add("Создать аккаунт"); opts.Add("Войти"); }
            opts.Add("Сохранить сейчас");
            opts.Add("Закрыть");
            var labels = opts.ToArray();
            ui.ShowMenu("Профиль", StatusText(), labels, i =>
            {
                string o = labels[i];
                if (o == "Закрыть") { ui.CloseMenu(); return; }
                if (o == "Сохранить сейчас")
                {
                    if (state != State.Online || busy) { ui.SetMenuText("Сейчас нет связи с облаком.\n" + StatusText()); return; }
                    _ = SaveNowAsync();
                    return;
                }
                ui.CloseMenu();
                if (o == "Создать аккаунт") OpenForm(true);
                else OpenForm(false);
            });
        }

        async Task SaveNowAsync()
        {
            busy = true;
            try { await PushAsync(true); ui.SetMenuText("Сохранено.\n" + StatusText()); }
            catch (Exception e) { Fail(e); ui.SetMenuText("Не удалось сохранить.\n" + StatusText()); }
            finally { busy = false; }
        }

        // ---- Account form ----

        static readonly Regex UserRule = new Regex(@"^[A-Za-z0-9.\-@_]{3,20}$");

        static string PasswordProblem(string p)
        {
            if (p.Length < 8 || p.Length > 30) return "Пароль: от 8 до 30 знаков.";
            if (!Regex.IsMatch(p, "[a-z]") || !Regex.IsMatch(p, "[A-Z]") || !Regex.IsMatch(p, "[0-9]") || !Regex.IsMatch(p, @"[^A-Za-z0-9]"))
                return "Пароль: нужны маленькая и большая буква, цифра и символ.";
            return null;
        }

        void OpenForm(bool register)
        {
            string title = register ? "Создать аккаунт" : "Войти в аккаунт";
            string hint = register
                ? "Имя: 3–20 знаков (латиница, цифры, . - _ @).\nПароль: 8–30 знаков, большая и маленькая буква, цифра, символ."
                : "Вход загрузит прогресс аккаунта и заменит гостевой профиль на этом телефоне.";
            ui.ShowForm(title, hint, register ? "Создать" : "Войти", (user, pass) => _ = SubmitAsync(register, user.Trim(), pass));
        }

        async Task SubmitAsync(bool register, string user, string pass)
        {
            if (!UserRule.IsMatch(user)) { ui.FormMessage("Имя: 3–20 знаков, латиница, цифры и . - _ @"); return; }
            if (register)
            {
                var problem = PasswordProblem(pass);
                if (problem != null) { ui.FormMessage(problem); return; }
            }
            if (busy) { ui.FormMessage("Подождите, идёт синхронизация."); return; }
            if (state != State.Online) { ui.FormMessage("Нет связи с облаком. Попробуйте позже."); return; }

            busy = true;
            ui.FormMessage("Подождите…");
            try
            {
                if (register)
                {
                    await AuthenticationService.Instance.AddUsernamePasswordAsync(user, pass);
                    await RefreshAccountAsync();
                    await PushAsync(true);
                    ui.CloseForm();
                    ui.Toast($"Аккаунт «{username}» создан. Прогресс в облаке.", 3.5f);
                }
                else
                {
                    // Sign out WITHOUT clearing credentials so a wrong password can fall back to the same guest.
                    AuthenticationService.Instance.SignOut(false);
                    try { await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(user, pass); }
                    catch
                    {
                        await AuthenticationService.Instance.SignInAnonymouslyAsync();
                        throw;
                    }
                    await RefreshAccountAsync();
                    await SyncAsync(true);
                    ui.CloseForm();
                    ui.Toast($"Вход выполнен: {username}", 3f);
                }
            }
            catch (Exception e)
            {
                ui.FormMessage(Explain(e, register));
            }
            finally { busy = false; }
        }

        static string Explain(Exception e, bool register)
        {
            if (e is AuthenticationException ae)
            {
                if (ae.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked) return "Это имя уже занято.";
                if (ae.ErrorCode == AuthenticationErrorCodes.InvalidParameters) return register ? "Имя или пароль не подходят. Имя могло быть занято." : "Неверное имя или пароль.";
                if (ae.ErrorCode == AuthenticationErrorCodes.InvalidProvider) return "Вход по паролю не включён в панели проекта Unity.";
            }
            if (e is RequestFailedException rf) return (register ? "Не удалось создать аккаунт: " : "Не удалось войти: ") + rf.Message;
            return e.Message;
        }
    }
}
