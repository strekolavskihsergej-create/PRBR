using UnityEngine;

namespace BlackRussia
{
    /// <summary>Посадка в машину и выход: подсказка, кнопка, переключение камеры.</summary>
    public class CarSeat : MonoBehaviour
    {
        public CarController car;
        public PlayerCharacter player;
        public ThirdPersonCamera cam;
        public Hud hud;
        public Transform seatExit;
        public float radius = 3.5f;

        public bool Occupied { get; private set; }

        void Update()
        {
            if (car == null || player == null || InputHub.I == null) return;

            bool can = Occupied || Vector3.Distance(player.transform.position, car.transform.position) <= radius;

            if (hud != null) hud.SetInteract(this, can, Occupied ? "Выйти" : "Сесть");

            if (can && (hud == null || hud.interactOwner == this) && InputHub.I.ConsumeAction()) Toggle();
        }

        void Toggle()
        {
            Occupied = !Occupied;

            if (Occupied)
            {
                player.controlEnabled = false;
                player.gameObject.SetActive(false);
                car.hasDriver = true;
                if (cam != null) cam.Attach(car.cameraTarget != null ? car.cameraTarget : car.transform, 8f, 3.2f);
                if (hud != null) hud.car = car;
            }
            else
            {
                Vector3 p = seatExit != null
                    ? seatExit.position
                    : car.transform.position + car.transform.right * -2.4f + Vector3.up * 0.2f;

                player.transform.position = p;
                player.gameObject.SetActive(true);
                player.controlEnabled = true;

                car.hasDriver = false;
                if (cam != null) cam.Attach(player.transform, 5.5f, 2.4f);
                if (hud != null) hud.car = null;
            }
        }
    }
}
