using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudSave;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.Networking;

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

        const string ProfileKey = "profile", AtKey = "br.localAt", MenuName = "Профиль";
        const float CheckEvery = 20f, RetryEvery = 20f, ConnectTimeout = 25f;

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
        // What the connection is doing right now, the reason it last failed, and what the network probe found.
        string step = "", probe = "", note = "";
        long lastSyncTicks;
        bool busy;
        float nextCheck, nextRetry, noteUntil, nextMenuRefresh;
        Task pending;
        TouchUi ui;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public void Init(TouchUi u)
        {
            Instance = this;
            ui = u;
            ui.AddCornerButton(MenuName, 1, OpenMenu);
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

        void Step(string s)
        {
            step = s;
            Debug.Log("[Save] " + s);
        }

        async Task ConnectAsync()
        {
            if (busy) return;
            // An earlier attempt that never answered may still be running: starting a second one on top of it breaks the sign-in.
            if (pending != null && !pending.IsCompleted) return;
            busy = true;
            state = State.Connecting;
            probe = "";
            try
            {
                pending = ConnectSteps();
                var finished = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(ConnectTimeout)));
                if (finished != pending) throw new TimeoutException($"нет ответа за {ConnectTimeout:0} с");
                await pending; // hands back the original exception, if the attempt failed
                state = State.Online;
                lastError = "";
            }
            catch (Exception e)
            {
                Fail(e);
                _ = ProbeAsync();
            }
            finally { busy = false; }
        }

        async Task ConnectSteps()
        {
            Step("запуск сервисов Unity");
            while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Delay(300);
            if (UnityServices.State == ServicesInitializationState.Uninitialized) await UnityServices.InitializeAsync();
            Step("гостевой вход");
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
            Step("данные аккаунта");
            await RefreshAccountAsync();
            await SyncAsync(false);
        }

        /// <summary>
        /// After a failure: is it the phone's internet, or are the Unity servers unreachable from this network?
        /// Each host answers with any HTTP code (even 404) when the way is open, and with nothing when it is blocked.
        /// </summary>
        async Task ProbeAsync()
        {
            var sb = new StringBuilder("Связь: интернет ");
            sb.Append(Application.internetReachability == NetworkReachability.NotReachable ? "НЕТ" : "есть");
            sb.Append("; вход Unity — ").Append(await PingAsync("player-auth.services.api.unity.com"));
            sb.Append("; сохранения Unity — ").Append(await PingAsync("cloud-save.services.api.unity.com"));
            sb.Append("; контроль (Google) — ").Append(await PingAsync("connectivitycheck.gstatic.com"));
            probe = sb.ToString();
            Debug.Log("[Save] " + probe);
        }

        static async Task<string> PingAsync(string host)
        {
            try
            {
                using (var req = UnityWebRequest.Head("https://" + host + "/"))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();
                    if (req.result == UnityWebRequest.Result.ConnectionError)
                    {
                        string err = req.error ?? "";
                        return "нет ответа (" + (err.Length > 40 ? err.Substring(0, 40) : err) + ")";
                    }
                    return "отвечает";
                }
            }
            catch (Exception e) { return "ошибка (" + e.Message + ")"; }
        }

        async Task RefreshAccountAsync()
        {
            var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
            username = string.IsNullOrEmpty(info.Username) ? null : info.Username;
        }

        void Fail(Exception e)
        {
            state = State.Offline;
            string why = e is RequestFailedException rf ? rf.Message : e.Message;
            lastError = string.IsNullOrEmpty(step) ? why : step + ": " + why;
            nextRetry = Time.time + RetryEvery;
            Debug.LogWarning("[Save] " + lastError);
        }

        /// <summary>
        /// Compares the cloud copy with the local one. A forced pull (right after signing in to an account) always takes the
        /// cloud copy if it exists; otherwise the newer side wins.
        /// </summary>
        async Task SyncAsync(bool forcePull)
        {
            Step("загрузка прогресса");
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
            Step("отправка прогресса");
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
            // An open profile menu follows the connection live: "подключение…" turns into "облако подключено" by itself.
            if (Time.time >= nextMenuRefresh) { nextMenuRefresh = Time.time + 0.4f; RefreshMenu(); }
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
            string cloud = state == State.Online ? "облако подключено" : state == State.Connecting ? $"подключение… ({step})" : "облако недоступно, прогресс хранится на телефоне";
            string last = lastSyncTicks > 0 ? "   Сохранено: " + new DateTime(lastSyncTicks, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM HH:mm") : "";
            var sb = new StringBuilder();
            if (note.Length > 0 && Time.time < noteUntil) sb.Append(note).Append('\n');
            sb.Append(who).Append("\nСтатус: ").Append(cloud).Append('.').Append(last);
            // The reason is shown on screen: nobody can read the phone's log, and "недоступно" alone says nothing.
            if (state == State.Offline && lastError.Length > 0) sb.Append("\nПричина: ").Append(lastError);
            if (state == State.Offline && probe.Length > 0) sb.Append('\n').Append(probe);
            return sb.ToString();
        }

        /// <summary>A short message at the top of the profile menu (saved, no connection, ...) that fades after a few seconds.</summary>
        void Note(string text)
        {
            note = text;
            noteUntil = Time.time + 5f;
            RefreshMenu();
        }

        void RefreshMenu()
        {
            if (ui != null && ui.MenuOpen && ui.MenuTitle == MenuName) ui.SetMenuText(StatusText());
        }

        void OpenMenu()
        {
            if (ui.DialogOpen) return;
            var opts = new List<string>();
            if (username == null) { opts.Add("Создать аккаунт"); opts.Add("Войти"); }
            opts.Add("Сохранить сейчас");
            opts.Add("Повторить связь");
            opts.Add("Закрыть");
            var labels = opts.ToArray();
            note = "";
            ui.ShowMenu(MenuName, StatusText(), labels, i =>
            {
                string o = labels[i];
                if (o == "Закрыть") { ui.CloseMenu(); return; }
                if (o == "Сохранить сейчас")
                {
                    if (state != State.Online || busy) { Note("Сейчас нет связи с облаком."); return; }
                    _ = SaveNowAsync();
                    return;
                }
                if (o == "Повторить связь")
                {
                    if (busy) { Note("Подождите, идёт подключение."); return; }
                    _ = ConnectAsync();
                    Note("Проверяю связь…");
                    return;
                }
                ui.CloseMenu();
                if (o == "Создать аккаунт") OpenForm(true);
                else OpenForm(false);
            }, true); // pinned: opened from a corner button, so walking away from a service point must not close it
        }

        async Task SaveNowAsync()
        {
            busy = true;
            try { await PushAsync(true); Note("Сохранено."); }
            catch (Exception e) { Fail(e); Note("Не удалось сохранить."); }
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
            if (state != State.Online)
            {
                ui.FormMessage("Нет связи с облаком. Закройте форму: причина и кнопка «Повторить связь» в «Профиле».");
                return;
            }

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
