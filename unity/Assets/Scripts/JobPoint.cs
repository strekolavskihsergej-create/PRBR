using UnityEngine;

namespace BlackRussia
{
    /// <summary>Точка работы: подходишь, жмёшь «Работать» — зарплата на HUD.</summary>
    public class JobPoint : MonoBehaviour
    {
        public Hud hud;
        public CarSeat seat;
        public PlayerCharacter player;
        public Transform stand;
        public float radius = 3.2f;
        public string title = "Работа";
        public int pay = 2000;
        public float cooldown = 3f;

        float readyAt;

        void Update()
        {
            if (hud == null || player == null || InputHub.I == null) return;

            bool onFoot = (seat == null || !seat.Occupied) && player.gameObject.activeSelf;
            Vector3 point = stand != null ? stand.position : transform.position;
            bool near = onFoot && Vector3.Distance(player.transform.position, point) <= radius;
            bool ready = Time.time >= readyAt;

            hud.SetInteract(this, near, ready ? title : "Перерыв");
            if (!near || !ready || hud.interactOwner != this) return;

            if (!InputHub.I.ConsumeAction()) return;

            readyAt = Time.time + cooldown;
            hud.AddMoney(pay);
            hud.Toast(title + " · +" + Hud.FormatMoney(pay));
        }
    }
}
