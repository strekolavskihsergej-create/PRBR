using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace BlackRussia
{
    /// <summary>Синхронизация денег и позиции с сервером игры (HTTP /api/profile).</summary>
    public class CloudSave : MonoBehaviour
    {
        [System.Serializable]
        public class Profile
        {
            public string username;
            public int money;
            public Position position;
            public string storage;
        }

        [System.Serializable]
        public class Position
        {
            public float x;
            public float y;
            public float z;
        }

        public string baseUrl = "https://black-russia-server-ozgr.onrender.com";
        public Hud hud;
        public PlayerCharacter player;
        public CarController car;
        public CarSeat seat;
        public float pushInterval = 60f;

        public string Username { get; private set; }
        public string LastStatus { get; private set; } = "не синхронизировано";
        public bool Busy { get; private set; }

        float timer;

        void Start()
        {
            Username = PlayerPrefs.GetString("br.username", "");
            if (string.IsNullOrEmpty(Username))
            {
                Username = "player" + Random.Range(1000, 9999);
                PlayerPrefs.SetString("br.username", Username);
                PlayerPrefs.Save();
            }

            StartCoroutine(Pull());
        }

        void Update()
        {
            timer += Time.unscaledDeltaTime;
            if (timer < pushInterval) return;
            timer = 0f;
            StartCoroutine(Push());
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) StartCoroutine(Push());
        }

        public IEnumerator Pull()
        {
            while (Busy) yield return null;
            Busy = true;

            using (UnityWebRequest req = UnityWebRequest.Get(baseUrl + "/api/profile/" + UnityWebRequest.EscapeURL(Username)))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    Profile profile = JsonUtility.FromJson<Profile>(req.downloadHandler.text);
                    if (profile != null && hud != null && profile.money > 0) hud.money = profile.money;
                    LastStatus = "загружено с сервера";
                }
                else
                {
                    LastStatus = "сервер недоступен (" + req.responseCode + ")";
                }
            }

            Busy = false;
        }

        public IEnumerator Push()
        {
            while (Busy) yield return null;
            Busy = true;

            Transform t = seat != null && seat.Occupied && car != null ? car.transform : (player != null ? player.transform : null);
            Vector3 p = t != null ? t.position : Vector3.zero;

            var profile = new Profile
            {
                username = Username,
                money = hud != null ? hud.money : 0,
                position = new Position { x = p.x, y = p.y, z = p.z }
            };

            string json = JsonUtility.ToJson(profile);
            using (UnityWebRequest req = new UnityWebRequest(baseUrl + "/api/profile/" + UnityWebRequest.EscapeURL(Username), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 8;
                yield return req.SendWebRequest();

                LastStatus = req.result == UnityWebRequest.Result.Success
                    ? "сохранено на сервере"
                    : "сервер недоступен (" + req.responseCode + ")";
            }

            Busy = false;
        }
    }
}
