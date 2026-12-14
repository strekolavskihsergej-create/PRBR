using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>Parks a handful of cars in the lanes between crossings, nose along the road, right-hand traffic.</summary>
    public static class TrafficSpawner
    {
        public static void Spawn(int seed, int count = 36)
        {
            var rng = new System.Random(seed);
            var paints = new[] { Palette.CarBlue, Palette.CarYellow, Palette.CarWhite, Palette.CarGreen, Palette.Accent };

            var spots = new List<(Vector3 pos, float yaw)>();
            const int n = CityBuilder.Nodes;
            float mid0 = (n - 1) * 0.5f;
            for (int a = 0; a < n; a++)
            {
                float line = (a - mid0) * CityBuilder.Cell;
                for (int b = 0; b < n - 1; b++)
                {
                    float mid = (b - mid0 + 0.5f) * CityBuilder.Cell;
                    // Road running along Z (x = line): right lane heads +Z, left lane heads -Z.
                    spots.Add((new Vector3(line + 3f, 0f, mid), 0f));
                    spots.Add((new Vector3(line - 3f, 0f, mid), 180f));
                    // Road running along X (z = line): right lane heads -X... mirrored so traffic circles consistently.
                    spots.Add((new Vector3(mid, 0f, line - 3f), 90f));
                    spots.Add((new Vector3(mid, 0f, line + 3f), -90f));
                }
            }

            var root = new GameObject("Traffic").transform;
            root.gameObject.AddComponent<TrafficCuller>();
            for (int i = 0; i < count && spots.Count > 0; i++)
            {
                int k = rng.Next(spots.Count);
                var s = spots[k];
                spots.RemoveAt(k);
                var car = VehicleController.Create(s.pos, s.yaw, paints[rng.Next(paints.Length)],
                    VehicleController.CivilianModels[rng.Next(VehicleController.CivilianModels.Length)]);
                car.transform.SetParent(root, true);
            }
        }
    }

    /// <summary>Припаркованные машины дальше 125 м от камеры не рисуются: их сорок штук, и у каждой несколько деталей.</summary>
    public sealed class TrafficCuller : MonoBehaviour
    {
        const float Range = 125f;
        float next;

        void Update()
        {
            var cam = Camera.main;
            if (cam == null || Time.time < next) return;
            next = Time.time + 0.4f;
            var at = cam.transform.position;
            foreach (Transform car in transform)
            {
                var vis = car.Find("Visual");
                if (vis == null) continue;
                var d = car.position - at; d.y = 0f;
                bool on = d.sqrMagnitude < Range * Range;
                if (vis.gameObject.activeSelf != on) vis.gameObject.SetActive(on);
            }
        }
    }
}
