using UnityEngine;

namespace BlackRussia
{
    /// <summary>The first playable loop: courier jobs. Pick up a parcel at one road crossing, deliver it to another, get paid, repeat.</summary>
    public class JobSystem : MonoBehaviour
    {
        public Transform Player;
        public TouchUi Ui;

        enum Phase { ToPickup, ToDropoff }
        Phase phase;
        Vector3 pickup, dropoff;
        int reward;
        Transform marker;

        void Start()
        {
            Ui.SetMoney(Wallet.Money);
            marker = MakeMarker();
            NextJob();
        }

        Transform MakeMarker()
        {
            // A cube tipped onto its corner, stretched into a glowing diamond pillar.
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "JobMarker";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(Palette.Accent, 1.6f);
            go.transform.localScale = new Vector3(1.6f, 9f, 1.6f);
            return go.transform;
        }

        void NextJob()
        {
            var pts = CityBuilder.Crossings;
            var from = Player.position;
            do { pickup = pts[Random.Range(0, pts.Count)]; } while ((pickup - from).magnitude < 70f);
            do { dropoff = pts[Random.Range(0, pts.Count)]; } while ((dropoff - pickup).magnitude < 120f);
            reward = Mathf.RoundToInt(Random.Range(300f, 800f) / 50f) * 50;
            phase = Phase.ToPickup;
        }

        void Update()
        {
            // An NPC quest takes over the objective line and the marker.
            bool busy = QuestSystem.Busy;
            if (marker.gameObject.activeSelf == busy) marker.gameObject.SetActive(!busy);
            if (busy) return;
            var target = phase == Phase.ToPickup ? pickup : dropoff;
            var flat = new Vector3(Player.position.x - target.x, 0f, Player.position.z - target.z);
            float dist = flat.magnitude;

            marker.position = new Vector3(target.x, 4.5f + Mathf.Sin(Time.time * 2f) * 0.3f, target.z);
            marker.rotation = Quaternion.Euler(0f, Time.time * 60f, 0f);
            Ui.SetObjective((phase == Phase.ToPickup ? "Курьер: заберите посылку" : "Курьер: доставьте посылку") + $"  ·  {Mathf.RoundToInt(dist)} м  ·  ₽{reward}");

            if (dist > 4f) return;
            if (phase == Phase.ToPickup)
            {
                phase = Phase.ToDropoff;
                Ui.Toast("Посылка у вас!");
            }
            else
            {
                Wallet.Add(reward);
                Ui.SetMoney(Wallet.Money);
                Ui.Toast($"+₽{reward}");
                NextJob();
            }
        }
    }
}
