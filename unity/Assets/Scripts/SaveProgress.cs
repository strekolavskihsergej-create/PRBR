using UnityEngine;

namespace BlackRussia
{
    /// <summary>Сохраняет деньги и позицию в PlayerPrefs, чтобы прогресс не терялся.</summary>
    public class SaveProgress : MonoBehaviour
    {
        public Hud hud;
        public PlayerCharacter player;
        public CarController car;
        public CarSeat seat;
        public float autoSaveInterval = 5f;

        const string KeyMoney = "br.money";
        const string KeyInCar = "br.inCar";
        const string KeyX = "br.pos.x";
        const string KeyY = "br.pos.y";
        const string KeyZ = "br.pos.z";
        const string KeyRot = "br.pos.rot";

        float timer;

        void Start()
        {
            Load();
        }

        void Update()
        {
            timer += Time.unscaledDeltaTime;
            if (timer < autoSaveInterval) return;
            timer = 0f;
            Save();
        }

        public void Save()
        {
            if (hud != null) PlayerPrefs.SetInt(KeyMoney, hud.money);

            bool inCar = seat != null && seat.Occupied;
            PlayerPrefs.SetInt(KeyInCar, inCar ? 1 : 0);

            Transform t = inCar && car != null ? car.transform : (player != null ? player.transform : null);
            if (t != null)
            {
                Vector3 p = t.position;
                PlayerPrefs.SetFloat(KeyX, p.x);
                PlayerPrefs.SetFloat(KeyY, p.y);
                PlayerPrefs.SetFloat(KeyZ, p.z);
                PlayerPrefs.SetFloat(KeyRot, t.eulerAngles.y);
            }

            PlayerPrefs.Save();
        }

        public void Load()
        {
            if (!PlayerPrefs.HasKey(KeyMoney)) return;

            if (hud != null) hud.money = PlayerPrefs.GetInt(KeyMoney, hud.money);

            bool inCar = PlayerPrefs.GetInt(KeyInCar, 0) == 1;
            if (!inCar && player != null)
            {
                player.transform.position = new Vector3(
                    PlayerPrefs.GetFloat(KeyX, player.transform.position.x),
                    PlayerPrefs.GetFloat(KeyY, player.transform.position.y),
                    PlayerPrefs.GetFloat(KeyZ, player.transform.position.z));
                player.transform.rotation = Quaternion.Euler(0f, PlayerPrefs.GetFloat(KeyRot, 0f), 0f);
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Save();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) Save();
        }

        void OnApplicationQuit()
        {
            Save();
        }
    }
}
