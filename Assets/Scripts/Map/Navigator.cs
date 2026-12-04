using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// The way to the destination: along the course, or in free roam the shortest way through every real street of the town.
    /// Knows how far it still is and where the next turn comes.
    /// </summary>
    public class Navigator
    {
        public readonly List<Vector3> Route = new List<Vector3>();
        private readonly List<float> _cum = new List<float>();
        /// <summary>Counts up whenever the line changes.</summary>
        public int Version { get; private set; }
        public float Remaining { get; private set; }
        public float Length => _cum.Count > 0 ? _cum[_cum.Count - 1] : 0f;
        public float Done01 => _start > 1f ? Mathf.Clamp01(1f - Remaining / _start) : 0f;
        /// <summary>Next bend worth announcing: signed angle (negative = left) and metres to it; 0 = straight on.</summary>
        public float TurnAngle { get; private set; }
        public float TurnDistance { get; private set; }
        public bool Wrong { get; private set; }
        public bool Active => Route.Count > 1;

        private float _start, _retry, _s;
        private Vector3 _goal;
        private bool _free;

        public void Clear() { if (Route.Count == 0) return; Route.Clear(); _cum.Clear(); Remaining = TurnAngle = 0f; Version++; }

        private void Use(List<Vector3> pts)
        {
            Route.Clear(); _cum.Clear();
            foreach (var p in pts)
            {
                if (Route.Count > 0 && Flat(p - Route[Route.Count - 1]).sqrMagnitude < 0.25f) continue;
                _cum.Add(Route.Count == 0 ? 0f : _cum[_cum.Count - 1] + Flat(p - Route[Route.Count - 1]).magnitude);
                Route.Add(p);
            }
            _s = 0f;
            Version++;
        }

        public void FollowCourse(KoganeiMapAnchor map)
        {
            var l = new List<Vector3>();
            for (float s = 0f; s < map.ActiveRouteLength; s += 5f) l.Add(map.SampleRouteByDistance(s, 0f, out _));
            l.Add(map.SampleRouteByDistance(map.ActiveRouteLength, 0f, out _));
            _free = false;
            Use(l);
            _start = Remaining = Length;
        }

        public void GoTo(Vector3 from, Vector3 goal)
        {
            _free = true; _goal = goal;
            Use(StreetGraph.Find(from, goal));
            _start = Remaining = Mathf.Max(1f, Length);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private Vector3 At(float s, out Vector3 dir)
        {
            s = Mathf.Clamp(s, 0f, Length); int i = 0;
            int lo = 0, hi = _cum.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (_cum[m] <= s) lo = m; else hi = m; }
            i = lo;
            dir = Flat(Route[i + 1] - Route[i]).normalized;
            return Vector3.Lerp(Route[i], Route[i + 1], (s - _cum[i]) / Mathf.Max(0.01f, _cum[i + 1] - _cum[i]));
        }

        public void Tick(Vector3 p, Vector3 forward, float speed)
        {
            if (!Active) { TurnAngle = 0f; return; }
            float best = float.MaxValue, at = _s;
            for (int i = 0; i < Route.Count - 1; i++)
            {
                if (_cum[i + 1] < _s - 45f || _cum[i] > _s + 130f) continue; // a route may cross itself
                Vector3 ab = Flat(Route[i + 1] - Route[i]), ap = Flat(p - Route[i]);
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.01f, ab.sqrMagnitude)), d = (ap - ab * t).sqrMagnitude;
                if (d < best) { best = d; at = Mathf.Lerp(_cum[i], _cum[i + 1], t); }
            }
            float off = Mathf.Sqrt(best);
            _s = at;
            Remaining = Length - _s + (_free && off > 8f ? off : 0f);
            if (_free && off > 24f && Time.time > _retry) { _retry = Time.time + 2f; float total = _start; GoTo(p, _goal); _start = Mathf.Max(total, Length); return; }

            At(_s + 2f, out Vector3 here);
            Wrong = speed > 0.8f && off < 20f && Vector3.Dot(forward, here) < -0.5f;
            // The first place ahead where the road bends clearly within a short distance
            TurnAngle = 0f; TurnDistance = Length - _s;
            for (float d = 4f; d < 260f && _s + d + 16f < Length; d += 4f)
            {
                At(_s + d - 4f, out Vector3 a); At(_s + d + 16f, out Vector3 b);
                float ang = Vector3.SignedAngle(a, b, Vector3.up);
                if (Mathf.Abs(ang) < 34f) continue;
                for (float e = d + 4f; e < d + 22f; e += 4f) { At(_s + e + 16f, out Vector3 c); float x = Vector3.SignedAngle(a, c, Vector3.up); if (Mathf.Abs(x) > Mathf.Abs(ang)) ang = x; }
                TurnAngle = ang; TurnDistance = d + 8f;
                break;
            }
        }
    }

    /// <summary>Every street and lane of the town as a graph (the vertices of OpenStreetMap ways that meet are shared).</summary>
    public static class StreetGraph
    {
        private static readonly List<Vector3> Nodes = new List<Vector3>();
        private static readonly List<List<(int to, float cost)>> Links = new List<List<(int, float)>>();
        private static KoganeiTown _built;

        private static void Build()
        {
            var town = KoganeiTown.Instance;
            if (town == null || _built == town) return;
            _built = town; Nodes.Clear(); Links.Clear();
            town.Read();
            var ids = new Dictionary<Vector2Int, int>(); var ends = new List<int>();
            int Id(Vector3 p)
            {
                var k = new Vector2Int(Mathf.RoundToInt(p.x * 5f), Mathf.RoundToInt(p.z * 5f));
                if (!ids.TryGetValue(k, out int i)) { ids[k] = i = Nodes.Count; Nodes.Add(p); Links.Add(new List<(int, float)>()); }
                return i;
            }
            void Join(int a, int b, float k) { if (a == b) return; float d = (Nodes[a] - Nodes[b]).magnitude * k; Links[a].Add((b, d)); Links[b].Add((a, d)); }
            foreach (var st in town.Streets)
            {
                int last = -1;
                foreach (var p in st.pts) { int i = Id(p); if (last >= 0) Join(last, i, st.width < 3.7f ? 1.5f : st.main ? 0.92f : 1f); last = i; }
                ends.Add(Id(st.pts[0])); ends.Add(Id(st.pts[st.pts.Length - 1]));
            }
            // Loose ends that stop just short of another street
            foreach (int e in ends)
            {
                if (Links[e].Count > 1) continue;
                int best = -1; float bd = 11f * 11f;
                for (int i = 0; i < Nodes.Count; i++)
                {
                    if (i == e || Links[e].Count > 0 && i == Links[e][0].to) continue;
                    float d = (Nodes[i] - Nodes[e]).sqrMagnitude;
                    if (d < bd) { bd = d; best = i; }
                }
                if (best >= 0) Join(e, best, 1.2f);
            }
        }

        private static int Nearest(Vector3 p, HashSet<int> only = null)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (only != null && !only.Contains(i)) continue;
                float x = Nodes[i].x - p.x, z = Nodes[i].z - p.z, d = x * x + z * z;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public static List<Vector3> Find(Vector3 from, Vector3 to)
        {
            Build();
            var path = new List<Vector3>();
            if (Nodes.Count == 0) { path.Add(from); path.Add(to); return path; }
            int a = Nearest(from);
            // A* over everything reachable; if the goal lies on an island, the closest reachable corner will do
            var cost = new Dictionary<int, float> { [a] = 0f }; var prev = new Dictionary<int, int>(); var done = new HashSet<int>();
            var heap = new SortedSet<(float f, int n)> { (0f, a) };
            int goal = Nearest(to), end = a; float nearest = float.MaxValue;
            float H(int n) { float x = Nodes[n].x - Nodes[goal].x, z = Nodes[n].z - Nodes[goal].z; return Mathf.Sqrt(x * x + z * z) * 0.9f; }
            while (heap.Count > 0)
            {
                var top = heap.Min; heap.Remove(top);
                int n = top.n; if (!done.Add(n)) continue;
                float h = H(n); if (h < nearest) { nearest = h; end = n; }
                if (n == goal) break;
                foreach (var (m, d) in Links[n])
                {
                    float c = cost[n] + d;
                    if (done.Contains(m) || cost.TryGetValue(m, out float old) && old <= c) continue;
                    cost[m] = c; prev[m] = n; heap.Add((c + H(m), m));
                }
            }
            for (int n = end; ; n = prev[n]) { path.Add(Nodes[n]); if (n == a || !prev.ContainsKey(n)) break; }
            path.Reverse();
            // Do not send the rider back to the corner behind them
            while (path.Count > 2)
            {
                Vector3 s = path[1] - path[0], r = from - path[0]; s.y = r.y = 0f;
                if (Vector3.Dot(s, r) <= 0f || r.magnitude > s.magnitude * 1.5f + 12f) break;
                float t = Vector3.Dot(s, r) / Mathf.Max(0.01f, s.sqrMagnitude);
                if (t >= 1f) { path.RemoveAt(0); continue; }
                path[0] += (path[1] - path[0]) * t; break;
            }
            path.Add(to);
            return path;
        }
    }
}
