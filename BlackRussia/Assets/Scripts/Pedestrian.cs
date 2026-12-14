using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// A passer-by that strolls the sidewalk grid. Sidewalk lines run 7.3 m either side of every road centre;
    /// every crossing of two lines is a node, and a pedestrian walks node to node, sometimes pausing, hopping out of a speeding car's way.
    /// </summary>
    public class Pedestrian : MonoBehaviour
    {
        public static readonly List<Pedestrian> All = new List<Pedestrian>();

        const float LineOffset = 7.3f, KerbHeight = 0.3f, RunSpeed = 5f;
        static float[] xs, zs;
        static Transform watcher;
        static readonly int[] Dx = { 1, -1, 0, 0 };
        static readonly int[] Dz = { 0, 0, 1, -1 };
        static readonly string[] Lines =
        {
            "Не мешай, я спешу!", "Классная сегодня погода.", "Говорят, курьерам хорошо платят.",
            "Который час не подскажешь?", "Осторожнее на дорогах!", "Здорово! Как жизнь?",
            "Опять пробки в центре…", "Тут рядом неплохой магазин.", "Город не спит, а я устал.",
        };

        Humanoid human;
        int fx, fz, tx, tz;
        float walkSpeed, speed, pause, runUntil, talkUntil, flipLock, downUntil, downPose;

        /// <summary>Bullets left before this passer-by dies. Two hits: the first one scares, the second kills.</summary>
        public int Hp = 2;
        public bool IsDown => Time.time < downUntil;

        public static void Spawn(int seed, int count, Transform player)
        {
            watcher = player;
            var set = new SortedSet<float>();
            foreach (var c in CityBuilder.Crossings) { set.Add(c.x); }
            var lx = new List<float>();
            foreach (var c in set) { lx.Add(c - LineOffset); lx.Add(c + LineOffset); }
            xs = zs = lx.ToArray(); // the city is square, so both axes share the same lines

            var rng = new System.Random(seed);
            var root = new GameObject("Pedestrians").transform;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Pedestrian");
                go.transform.SetParent(root, false);
                var p = go.AddComponent<Pedestrian>();
                p.human = Humanoid.Build(go.transform,
                    Pick(Palette.NpcCloth, rng), Pick(Palette.NpcPants, rng), Pick(Palette.NpcHair, rng), Pick(Palette.NpcSkin, rng),
                    Humanoid.CitizenModels[rng.Next(Humanoid.CitizenModels.Length)]);
                p.walkSpeed = 1.2f + (float)rng.NextDouble() * 0.5f;
                p.fx = rng.Next(xs.Length);
                p.fz = rng.Next(zs.Length);
                p.tx = p.fx; p.tz = p.fz;
                go.transform.position = new Vector3(xs[p.fx], KerbHeight, zs[p.fz]);
                p.Arrive();
            }
        }

        static Color Pick(Color[] set, System.Random rng) => set[rng.Next(set.Length)];

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>The pedestrian stops, turns to the player and says something.</summary>
        public string Talk(Transform other)
        {
            talkUntil = Time.time + 3f;
            var d = other.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            return "— " + Lines[Random.Range(0, Lines.Length)];
        }

        /// <summary>A bullet hit: the passer-by drops; a wounded one gets up and runs, a killed one stays down for a while.</summary>
        public void Shot(bool killed)
        {
            downUntil = Time.time + (killed ? 20f : 2.5f);
            downPose = 1f;
            runUntil = downUntil + 5f;
        }

        // Дальше этого расстояния от героя прохожий пересаживается на тротуар у героя, но не ближе RecycleMin (людей дальше 48 м не рисуют).
        const float RecycleFar = 130f, RecycleMin = 62f, RecycleMax = 118f;
        float recycleAt;

        static int Nearest(float[] lines, float v)
        {
            int best = 0;
            for (int i = 1; i < lines.Length; i++) if (Mathf.Abs(lines[i] - v) < Mathf.Abs(lines[best] - v)) best = i;
            return best;
        }

        void Relocate()
        {
            recycleAt = Time.time + 1f;
            if (watcher == null) return;
            var wp = watcher.position;
            int ix = Nearest(xs, wp.x), iz = Nearest(zs, wp.z);
            for (int tries = 0; tries < 14; tries++)
            {
                int nx = Mathf.Clamp(ix + Random.Range(-8, 9), 0, xs.Length - 1);
                int nz = Mathf.Clamp(iz + Random.Range(-8, 9), 0, zs.Length - 1);
                float dx = xs[nx] - wp.x, dz = zs[nz] - wp.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < RecycleMin || d > RecycleMax) continue;
                fx = tx = nx; fz = tz = nz;
                pause = 0f;
                speed = walkSpeed;
                transform.position = new Vector3(xs[nx], KerbHeight, zs[nz]);
                Arrive();
                return;
            }
        }

        static bool OnRoad(Vector3 p)
        {
            float rx = Mathf.Abs(p.x - Mathf.Round(p.x / CityBuilder.Cell) * CityBuilder.Cell);
            float rz = Mathf.Abs(p.z - Mathf.Round(p.z / CityBuilder.Cell) * CityBuilder.Cell);
            return rx < CityBuilder.RoadWidth * 0.5f || rz < CityBuilder.RoadWidth * 0.5f;
        }

        /// <summary>Reached a node: pick the next one, mostly straight on, rarely an about-turn.</summary>
        void Arrive()
        {
            int px = tx - fx, pz = tz - fz;
            fx = tx; fz = tz;
            int[] ok = new int[4]; int[] w = new int[4]; int n = 0, total = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = fx + Dx[d], nz = fz + Dz[d];
                if (nx < 0 || nz < 0 || nx >= xs.Length || nz >= zs.Length) continue;
                if (Dx[d] == -px && Dz[d] == -pz && (px != 0 || pz != 0)) continue;
                ok[n] = d; w[n] = (Dx[d] == px && Dz[d] == pz) ? 4 : 2; total += w[n]; n++;
            }
            if (n == 0) { tx = fx - px; tz = fz - pz; return; }
            int roll = Random.Range(0, total), pick = 0;
            while (roll >= w[pick]) { roll -= w[pick]; pick++; }
            tx = fx + Dx[ok[pick]]; tz = fz + Dz[ok[pick]];
            if (Random.value < 0.15f) pause = Random.Range(2f, 5f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (Time.time < downUntil) { SetPose(1f); return; }
            if (downPose > 0f) { downPose = Mathf.MoveTowards(downPose, 0f, 3f * dt); SetPose(downPose); return; }
            if (Hp <= 0) Hp = 2; // a dead passer-by is back on their feet, fresh
            CheckHit();
            float far2 = watcher == null ? 0f : (watcher.position - transform.position).sqrMagnitude;
            // Город большой, а людей мало: ушедшего далеко прохожего переносим на тротуар поблизости от героя (за пределом видимости).
            if (far2 > RecycleFar * RecycleFar && Time.time >= recycleAt) { Relocate(); return; }
            bool near = watcher == null || far2 < 48f * 48f;
            // Дальше 48 м человека не рисуем вовсе: на теле 12 тысяч треугольников.
            if (human.Root.gameObject.activeSelf != near) human.Root.gameObject.SetActive(near);

            if (Time.time < talkUntil || pause > 0f)
            {
                pause -= dt;
                if (near) human.Animate(0f, RunSpeed);
                return;
            }

            var pos = transform.position;
            var node = new Vector3(xs[tx], pos.y, zs[tz]);
            var to = node - pos; to.y = 0f;

            if (DangerAhead(pos, to) && Time.time > flipLock)
            {
                // A fast car is bearing down: turn back along the sidewalk and run.
                flipLock = Time.time + 1f;
                (fx, tx) = (tx, fx); (fz, tz) = (tz, fz);
                node = new Vector3(xs[tx], pos.y, zs[tz]);
                to = node - pos; to.y = 0f;
            }

            speed = Mathf.MoveTowards(speed, Time.time < runUntil ? RunSpeed : walkSpeed, 12f * dt);
            float step = speed * dt;
            if (to.magnitude <= step) { pos = new Vector3(node.x, pos.y, node.z); Arrive(); }
            else { pos += to.normalized * step; }

            pos.y = Mathf.MoveTowards(pos.y, OnRoad(pos) ? 0f : KerbHeight, 3f * dt);
            transform.position = pos;
            if (to.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 540f * dt);
            if (near) human.Animate(speed, RunSpeed);
        }

        void SetPose(float t)
        {
            // Knocked over: tipped onto the back, no more than that.
            human.Root.localRotation = Quaternion.Euler(-85f * t, 0f, 0f);
            human.Root.localPosition = new Vector3(0f, 0.18f * t, 0f);
        }

        /// <summary>A fast car running into us knocks us down for a few seconds; if the player was at the wheel, that is a crime.</summary>
        void CheckHit()
        {
            foreach (var v in VehicleController.All)
            {
                if (Mathf.Abs(v.ForwardSpeed) < 6f) continue;
                var rel = transform.position - v.transform.position; rel.y = 0f;
                if (rel.magnitude > 1.7f) continue;
                downUntil = Time.time + 3.5f;
                downPose = 1f;
                runUntil = downUntil + 2f;
                transform.position += v.transform.forward * Mathf.Sign(v.ForwardSpeed) * 0.8f;
                if (v.HasDriver) WantedSystem.Report(transform.position, "Сбит пешеход!", false);
                return;
            }
        }

        /// <summary>True when a fast car heads our way and we are walking towards it; also starts the sprint.</summary>
        bool DangerAhead(Vector3 pos, Vector3 to)
        {
            foreach (var v in VehicleController.All)
            {
                if (Mathf.Abs(v.ForwardSpeed) < 5f) continue;
                var rel = pos - v.transform.position; rel.y = 0f;
                float d = rel.magnitude;
                if (d > 10f) continue;
                var heading = v.transform.forward * Mathf.Sign(v.ForwardSpeed);
                if (Vector3.Dot(heading, rel) < d * 0.5f) continue;
                runUntil = Time.time + 1.5f;
                return Vector3.Dot(to, rel) < 0f;
            }
            return false;
        }
    }
}
