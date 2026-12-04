using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Cyclaw.EditorTools
{
    /// <summary>Watches every visible car while the game runs: inside another car, off the ground, or standing far too long.</summary>
    public static class CyclawTrafficAudit
    {
        private static readonly Dictionary<string, (int n, Vector3 p, float worst)> Found = new Dictionary<string, (int, Vector3, float)>();
        private static readonly Dictionary<MonoBehaviour, (Vector3 p, float t)> Still = new Dictionary<MonoBehaviour, (Vector3, float)>();
        private static readonly RaycastHit[] Hits = new RaycastHit[24];
        private static int _frames, _most;
        private static readonly Dictionary<MonoBehaviour, Queue<string>> Past = new Dictionary<MonoBehaviour, Queue<string>>();
        public static readonly List<string> Trace = new List<string>();
        private static float _t0;

        [MenuItem("Cyclaw/Play-test Robot/Audit traffic")]
        public static void Go()
        {
            Found.Clear(); Still.Clear(); Past.Clear(); Trace.Clear(); _frames = _most = 0; _t0 = Time.time;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static string Report
        {
            get
            {
                var sb = new StringBuilder($"{Time.time - _t0:0}s frames={_frames} most cars within 80 m={_most} problems={Found.Count}\n");
                foreach (var kv in Found.OrderByDescending(k => k.Value.n).Take(40)) sb.AppendLine($"{kv.Key}: n={kv.Value.n} worst={kv.Value.worst:0.00} at {kv.Value.p:0}");
                return sb.ToString();
            }
        }

        private static void Note(string key, Vector3 p, float v)
        {
            Found.TryGetValue(key, out var f);
            Found[key] = Mathf.Abs(v) > Mathf.Abs(f.worst) ? (f.n + 1, p, v) : (f.n + 1, f.p, f.worst);
        }

        /// <summary>What a tyre should stand on: the highest paved surface or terrain near that height, never a hedge or kerb stone.</summary>
        public static bool Floor(Vector3 p, out float y)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 3f, Vector3.down, Hits, 12f, CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore);
            y = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                string s = Hits[i].collider.name;
                if (s.Contains("Road") || s.Contains("Street") || s.Contains("Kaido_Main") || s.Contains("Junction") || s.Contains("BikeLane") || s.Contains("ShopLot") || s.StartsWith("Terrain")) y = Mathf.Max(y, Hits[i].point.y);
            }
            return y > -1000f;
        }

        private static string Who(MonoBehaviour m) => $"{m.name}#{m.transform.GetSiblingIndex()}" + (m is TrafficCar c ? $"(way{c.Way}{(c.Swing > 0.02f ? " passing" : "")})" : "");

        private static void Tick()
        {
            if (!Application.isPlaying) { EditorApplication.update -= Tick; return; }
            var gm = CyclawGameManager.Instance;
            if (gm == null || !gm.WorldLive || Time.deltaTime <= 0f || ++_frames % 4 != 0) return;
            var cars = Object.FindObjectsByType<TrafficCar>().Cast<MonoBehaviour>().Concat(Object.FindObjectsByType<TownCar>()).Where(c => { var b = c.GetComponent<BoxCollider>(); return b != null && b.enabled && c.gameObject.activeInHierarchy; }).ToList();
            Vector3 pl = gm.player.transform.position;
            _most = Mathf.Max(_most, cars.Count(c => (c.transform.position - pl).sqrMagnitude < 6400f));
            for (int i = 0; i < cars.Count; i++)
            {
                var a = cars[i]; var ca = a.GetComponent<BoxCollider>(); Transform t = a.transform;
                if (a is TownCar tw)
                {
                    if (!Past.TryGetValue(a, out var h)) Past[a] = h = new Queue<string>();
                    h.Enqueue($"{t.position.x:0.0},{t.position.z:0.0} yaw{t.eulerAngles.y:0} {tw.State}"); if (h.Count > 6) h.Dequeue();
                }
                foreach (float z in new[] { -0.36f, 0.36f })
                {
                    Vector3 w = t.TransformPoint(new Vector3(0, 0, ca.size.z * z));
                    if (Floor(w, out float y) && Mathf.Abs(w.y - y) > 0.12f) Note($"{(w.y > y ? "floating" : "sunk")} {a.GetType().Name} near {Mathf.Round(w.x / 40f) * 40f},{Mathf.Round(w.z / 40f) * 40f}", w, w.y - y);
                }
                for (int j = i + 1; j < cars.Count; j++)
                {
                    var b = cars[j];
                    if ((b.transform.position - t.position).sqrMagnitude > 64f) continue;
                    var cb = b.GetComponent<BoxCollider>();
                    if (Physics.ComputePenetration(ca, t.position, t.rotation, cb, b.transform.position, b.transform.rotation, out _, out float d) && d > 0.04f)
                    {
                        if (a is TownCar && b is TownCar && Trace.Count < 4 && Past.ContainsKey(a) && Past.ContainsKey(b)) Trace.Add($"d={d:0.00}\n A {string.Join(" | ", Past[a])}\n B {string.Join(" | ", Past[b])}");
                        Note($"OVERLAP {Who(a)} / {Who(b)}", t.position, d);
                    }
                }
                if (!Still.TryGetValue(a, out var s) || (s.p - t.position).sqrMagnitude > 1f) Still[a] = (t.position, Time.time);
                else if (Time.time - s.t > 40f && !(a is TrafficCar tc && tc.Hold)) Note($"STUCK {a.name}#{a.transform.GetSiblingIndex()}", t.position, Time.time - s.t);
            }
        }
    }
}
