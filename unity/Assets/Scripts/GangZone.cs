using UnityEngine;

namespace BlackRussia
{
    /// <summary>Район банды: пока в нём живы бойцы — район чужой, выбей всех — станет твоим.</summary>
    public class GangZone : MonoBehaviour
    {
        public string zoneName = "Район";
        public int gang;
        public float radius = 7.5f;
        public Renderer marker;
        public Hud hud;
        public bool captured;

        public int Alive { get; private set; }

        void Awake()
        {
            Alive = 0;
        }

        public void Register(GangMember member)
        {
            Alive++;
        }

        public void OnMemberKilled(GangMember member)
        {
            Alive = Mathf.Max(0, Alive - 1);
            if (captured || Alive > 0) return;

            captured = true;
            if (marker != null)
            {
                marker.material.color = new Color(0.30f, 0.85f, 0.40f).linear;
            }
            if (hud != null) hud.Toast("Район «" + zoneName + "» теперь ваш");
        }
    }
}
