using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// The rest of Koganei: every house, flat block, car park and park around the courses, built at start-up from one small text file
    /// (footprints: 国土地理院, streets and parks: OpenStreetMap). One atlas material, one mesh per 120 m cell.
    /// Also owns the street network that residents and local cars use in free roam.
    /// </summary>
    public class KoganeiTown : MonoBehaviour
    {
        public TextAsset data;
        /// <summary>Ready-made houses and street furniture; may be missing.</summary>
        public TownKit kit;
        public Material townMat, leafMat, leafMat2, barkMat;
        public Mesh leafMesh, trunkMesh;

        public const float Cell = 120f;
        /// <summary>Riders are turned back at this edge; beyond it the streets are only scenery.</summary>
        public static readonly Rect Bounds = Rect.MinMaxRect(-520f, -915f, 760f, 965f);

        /// <summary>from / to: the part residents use; it ends at the kerb where the street meets a main road.</summary>
        public class Street { public float width, from, to; /* carries the through traffic; mouth blocked by a pole or fence */ public bool main, closed; public Vector3[] pts; public RoadPath path; }
        public readonly List<Street> Streets = new List<Street>();
        private readonly Dictionary<Vector2Int, List<(Street st, float s)>> _streetGrid = new Dictionary<Vector2Int, List<(Street, float)>>();

        private class Bld { public int kind, floors, seed; public float y; public Vector2[] p; public bool shop; }
        private class Patch { public char kind; public Vector3[] p; }
        private class CellData { public readonly List<Bld> b = new List<Bld>(); public readonly List<Patch> patches = new List<Patch>(); public readonly List<(char k, Vector3 p, float yaw, int seed)> props = new List<(char, Vector3, float, int)>(); }
        private readonly Dictionary<Vector2Int, CellData> _cells = new Dictionary<Vector2Int, CellData>();
        private bool _read;
        private static readonly List<Vector3> _open = new List<Vector3>();
        private static bool Open(Vector3 p) { foreach (var o in _open) if ((p.x - o.x) * (p.x - o.x) + (p.z - o.y) * (p.z - o.y) < o.z * o.z) return true; return false; }

        public static KoganeiTown Instance { get; private set; }
        private void Awake()
        {
            Instance = this;
            if (townMat != null) townMat = new Material(townMat); // lit windows at night must not edit the asset
        }

        public void SetNight(bool night) { if (kit != null) kit.SetNight(night); if (townMat != null) townMat.SetColor("_EmissionColor", night ? Color.white * 1.15f : Color.black); }
        private void OnDestroy() { if (kit != null) kit.SetNight(false); }
        private void Start()
        {
            var gm = CyclawGameManager.Instance;
            StartCoroutine(BuildAll(gm != null && gm.player != null ? gm.player.transform.position : Vector3.zero));
        }

        private static Vector2Int Key(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));

        // ------------------------------------------------------------ data
        public void Read()
        {
            if (_read || data == null) return;
            _read = true;
            _open.Clear();
            CellData At(Vector2Int k) { if (!_cells.TryGetValue(k, out var c)) _cells[k] = c = new CellData(); return c; }
            foreach (string line in data.text.Split('\n'))
            {
                if (line.Length < 3) continue;
                string[] w = line.Split(' ');
                float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                switch (w[0][0])
                {
                    case 'B':
                    {
                        var b = new Bld { kind = int.Parse(w[1]), floors = int.Parse(w[2]), seed = int.Parse(w[3]), y = F(4), shop = w[5] == "1", p = new Vector2[(w.Length - 6) / 2] };
                        Vector2 c = Vector2.zero;
                        for (int i = 0; i < b.p.Length; i++) { b.p[i] = new Vector2(F(6 + i * 2), F(7 + i * 2)); c += b.p[i]; }
                        c /= b.p.Length;
                        At(Key(c.x, c.y)).b.Add(b);
                        break;
                    }
                    case 'R':
                    {
                        var s = new Street { width = F(1), pts = new Vector3[(w.Length - 2) / 3] };
                        for (int i = 0; i < s.pts.Length; i++) s.pts[i] = new Vector3(F(2 + i * 3), F(3 + i * 3), F(4 + i * 3));
                        s.path = new RoadPath(s.pts);
                        if (!s.path.Valid || s.path.Length < 8f) break;
                        s.to = s.path.Length;
                        Streets.Add(s);
                        for (float d = 0f; d <= s.path.Length; d += 12f)
                        {
                            Vector3 p = s.path.Sample(d, 0f, out _);
                            var k = new Vector2Int(Mathf.FloorToInt(p.x / 40f), Mathf.FloorToInt(p.z / 40f));
                            if (!_streetGrid.TryGetValue(k, out var l)) _streetGrid[k] = l = new List<(Street, float)>();
                            l.Add((s, d));
                        }
                        break;
                    }
                    case 'A':
                    {
                        var p = new Patch { kind = w[1][0], p = new Vector3[(w.Length - 2) / 3] };
                        Vector3 c = Vector3.zero;
                        for (int i = 0; i < p.p.Length; i++) { p.p[i] = new Vector3(F(2 + i * 3), F(3 + i * 3), F(4 + i * 3)); c += p.p[i]; }
                        c /= p.p.Length;
                        At(Key(c.x, c.z)).patches.Add(p);
                        break;
                    }
                    case 'X': _open.Add(new Vector3(F(1), F(2), F(3))); break; // a place without random trees
                    case 'O': // object: kind x y z yaw seed
                        At(Key(F(2), F(4))).props.Add((w[1][0], new Vector3(F(2), F(3), F(4)), F(5), int.Parse(w[6])));
                        break;
                }
            }
            TrimAtMainRoads();
        }

        private void TrimAtMainRoads()
        {
            var through = new List<RoadPath>();
            foreach (string line in Resources.Load<TextAsset>("koganei_main_roads").text.Split('\n'))
            {
                string[] w = line.Trim().Split(' ');
                if (w[0] != "M" || w[2] != "1") continue;
                var l = new List<Vector3>();
                for (int i = 6; i + 1 < w.Length; i += 2) l.Add(new Vector3(float.Parse(w[i], CultureInfo.InvariantCulture), 0, float.Parse(w[i + 1], CultureInfo.InvariantCulture)));
                through.Add(new RoadPath(l));
            }
            foreach (var s in Streets)
            {
                s.main = s.width >= 9.5f;
                if (s.width < 6f || s.main) continue;
                foreach (var r in through)
                {
                    bool on = true;
                    foreach (float k in new[] { 0.2f, 0.5f, 0.8f }) { r.Project(s.path.Sample(s.path.Length * k, 0f, out _), out float off); on &= off < 6f; }
                    s.main |= on;
                }
            }
            foreach (var s in Streets)
            {
                if (s.main) continue;
                float Cut(Vector3 end)
                {
                    float c = 0f;
                    foreach (var m in Streets) if (m.main) { m.path.Project(end, out float off); float edge = m.width * 0.5f + 3.4f; if (off < edge) c = Mathf.Max(c, edge - off); }
                    return c;
                }
                s.from = Cut(s.pts[0]); s.to = s.path.Length - Cut(s.pts[s.pts.Length - 1]);
            }
        }

        /// <summary>Random spot on a street, between min and max metres from the point.</summary>
        public bool RandomStreetSpot(Vector3 near, float min, float max, float maxWidth, out Street st, out float s)
        {
            st = null; s = 0f;
            for (int tries = 0; tries < 24; tries++)
            {
                Vector2 q = Random.insideUnitCircle.normalized * Random.Range(min, max);
                var k = new Vector2Int(Mathf.FloorToInt((near.x + q.x) / 40f), Mathf.FloorToInt((near.z + q.y) / 40f));
                if (!_streetGrid.TryGetValue(k, out var l)) continue;
                var pick = l[Random.Range(0, l.Count)];
                if (pick.st.width > maxWidth || pick.s < pick.st.from || pick.s > pick.st.to) continue;
                Vector3 p = pick.st.path.Sample(pick.s, 0f, out _);
                float d = new Vector2(p.x - near.x, p.z - near.z).magnitude;
                if (d < min || d > max || !Bounds.Contains(new Vector2(p.x, p.z))) continue;
                st = pick.st; s = pick.s;
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------ building
        public IEnumerator BuildAll(Vector3 centre)
        {
            Read();
            var keys = new List<Vector2Int>(_cells.Keys);
            float D(Vector2Int k) => new Vector2((k.x + 0.5f) * Cell - centre.x, (k.y + 0.5f) * Cell - centre.z).sqrMagnitude;
            keys.Sort((a, b) => D(a).CompareTo(D(b)));
            float t = Time.realtimeSinceStartup;
            foreach (var k in keys)
            {
                BuildCell(k);
                // The part you can see is ready before the first picture; the rest streams in
                if (Application.isPlaying && D(k) > 330f * 330f && Time.realtimeSinceStartup - t > 0.010f) { yield return null; t = Time.realtimeSinceStartup; }
            }
        }

        public void BuildNow() { var e = BuildAll(Vector3.zero); while (e.MoveNext()) { } }

        private class Geo
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect r)
            {
                Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMin, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMin));
                for (int i = 0; i < 4; i++) n.Add(nn);
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Rect r)
            {
                Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.center.x, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMin));
                for (int i = 0; i < 3; i++) n.Add(nn);
                t.Add(k); t.Add(k + 1); t.Add(k + 2);
            }

            /// <summary>Box standing on p, turned by q, without a bottom.</summary>
            public void Box(Vector3 p, Quaternion q, Vector3 size, int pal, float topX = 1f, float topZ = 1f)
            {
                Rect r = Pal(pal);
                Vector3 V(float x, float y, float z) => p + q * new Vector3(x * size.x * 0.5f * (y > 0 ? topX : 1f), y * size.y, z * size.z * 0.5f * (y > 0 ? topZ : 1f));
                Vector3 a = V(-1, 0, -1), b = V(1, 0, -1), c = V(1, 0, 1), d = V(-1, 0, 1), e = V(-1, 1, -1), f = V(1, 1, -1), g = V(1, 1, 1), h = V(-1, 1, 1);
                Quad(a, e, f, b, r); Quad(b, f, g, c, r); Quad(c, g, h, d, r); Quad(d, h, e, a, r); Quad(e, h, g, f, r);
            }

            /// <summary>Flat polygon (counter-clockwise from above) by ear clipping.</summary>
            public void Cap(Vector3[] p, Rect r)
            {
                var idx = new List<int>();
                for (int i = 0; i < p.Length; i++) idx.Add(i);
                int k = v.Count;
                foreach (var q in p) { v.Add(q); n.Add(Vector3.up); uv.Add(r.center); }
                float X(Vector3 a, Vector3 b, Vector3 c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
                int guard = 400;
                while (idx.Count > 2 && guard-- > 0)
                {
                    bool cut = false;
                    for (int i = 0; i < idx.Count && !cut; i++)
                    {
                        int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                        if (X(p[ia], p[ib], p[ic]) <= 0.0001f) { if (idx.Count > 3 && Mathf.Abs(X(p[ia], p[ib], p[ic])) < 0.0001f) { idx.RemoveAt(i); cut = true; } continue; }
                        bool ear = true;
                        foreach (int o in idx)
                        {
                            if (o == ia || o == ib || o == ic) continue;
                            if (X(p[ia], p[ib], p[o]) >= 0 && X(p[ib], p[ic], p[o]) >= 0 && X(p[ic], p[ia], p[o]) >= 0) { ear = false; break; }
                        }
                        if (!ear) continue;
                        t.Add(k + ia); t.Add(k + ic); t.Add(k + ib);
                        idx.RemoveAt(i); cut = true;
                    }
                    if (!cut) break;
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        // Atlas: 8x8 tiles, row 0 on top; the bottom row holds 32 flat colours
        private static Rect Tile(int col, int row, float u0 = 0f, float u1 = 1f) { const float e = 0.0012f; return Rect.MinMaxRect((col + u0) / 8f + e, 1f - (row + 1) / 8f + e, (col + u1) / 8f - e, 1f - row / 8f - e); }
        private static Rect Pal(int i) { const float e = 0.004f; float x = i % 16 / 16f, y = i < 16 ? 0.0625f : 0f; return Rect.MinMaxRect(x + e, y + e, x + 0.0625f - e, y + 0.0625f - e); }

        private void BuildCell(Vector2Int key)
        {
            var c = _cells[key];
            Geo solid = new Geo(), flat = new Geo();
            var rng = new System.Random(key.x * 7919 + key.y * 104729);
            var leaves = new List<(Vector3 p, float s)>();
            var root = new GameObject($"Town_{key.x}_{key.y}").transform;
            root.SetParent(transform, false);
            if (!Application.isPlaying) root.gameObject.hideFlags = HideFlags.DontSave;
            _cell = root;
            foreach (var p in c.patches) Ground(solid, flat, p, rng, leaves);
            foreach (var b in c.b) if (!Ready(b, root)) Building(solid, b);
            foreach (var o in c.props) if (o.k == 'k') Furnish(o.p, o.yaw, o.seed, root); else if (o.k == 'f') { if (Application.isPlaying && kit != null) { var v = new GameObject("Visitors").AddComponent<FestivalVisitors>(); v.transform.SetParent(root, false); v.transform.position = o.p; v.radius = o.seed; } } else Prop(solid, o.k, o.p, o.yaw, o.seed, leaves);
            GameObject Add(string n, Mesh m, Material mat)
            {
                var g = new GameObject(n);
                g.transform.SetParent(root, false);
                if (!Application.isPlaying) g.hideFlags = HideFlags.DontSave;
                g.AddComponent<MeshFilter>().sharedMesh = m;
                g.AddComponent<MeshRenderer>().sharedMaterial = mat;
                return g;
            }
            if (solid.v.Count > 0)
            {
                Mesh m = solid.ToMesh("TownSolid");
                Add("TownSolid", m, townMat).AddComponent<MeshCollider>().sharedMesh = m;
            }
            if (flat.v.Count > 0) Add("TownFlat", flat.ToMesh("TownFlat"), townMat).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (leaves.Count == 0) return;
            for (int set = 0; set < 2; set++)
            {
                var la = new List<CombineInstance>();
                for (int i = set; i < leaves.Count; i += 2) la.Add(new CombineInstance { mesh = leafMesh, transform = Matrix4x4.TRS(leaves[i].p, Quaternion.Euler(0, i * 77f, 0), Vector3.one * leaves[i].s) });
                if (la.Count == 0) continue;
                var lm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = "TownLeaves" };
                lm.CombineMeshes(la.ToArray());
                Add("TownLeaves", lm, set == 0 ? leafMat : leafMat2);
            }
            var ta = new List<CombineInstance>();
            foreach (var l in leaves) ta.Add(new CombineInstance { mesh = trunkMesh, transform = Matrix4x4.TRS(l.p, Quaternion.identity, Vector3.one * l.s) });
            var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = "TownTrunks" };
            tm.CombineMeshes(ta.ToArray());
            Add("TownTrunks", tm, barkMat).AddComponent<MeshCollider>().sharedMesh = tm;
        }

        // A ready-made building on the surveyed plot, its front to the nearest street
        private bool Ready(Bld b, Transform root)
        {
            if (kit == null || b.p.Length < 4) return false;
            float area = 0f, best = float.MaxValue, w = 0f, d = 0f; Vector2 ax = Vector2.right, mid = Vector2.zero;
            for (int i = 0; i < b.p.Length; i++) { Vector2 p = b.p[i], q = b.p[(i + 1) % b.p.Length]; area += p.x * q.y - q.x * p.y; }
            area = Mathf.Abs(area) * 0.5f;
            for (int i = 0; i < b.p.Length; i++)
            {
                Vector2 u = b.p[(i + 1) % b.p.Length] - b.p[i]; if (u.sqrMagnitude < 1f) continue; u.Normalize();
                Vector2 v = new Vector2(-u.y, u.x); float a0 = 1e9f, a1 = -1e9f, c0 = 1e9f, c1 = -1e9f;
                foreach (var p in b.p) { float a = Vector2.Dot(p, u), c = Vector2.Dot(p, v); a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); c0 = Mathf.Min(c0, c); c1 = Mathf.Max(c1, c); }
                if ((a1 - a0) * (c1 - c0) >= best) continue;
                best = (a1 - a0) * (c1 - c0); w = a1 - a0; d = c1 - c0; ax = u; mid = u * ((a0 + a1) * 0.5f) + v * ((c0 + c1) * 0.5f);
            }
            if (best < 18f) return false;
            float full = area / best;

            Vector2 to = Vector2.down; float near = 70f; bool onMain = false;
            var k = new Vector2Int(Mathf.FloorToInt(mid.x / 40f), Mathf.FloorToInt(mid.y / 40f));
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                if (_streetGrid.TryGetValue(k + new Vector2Int(x, z), out var l))
                    foreach (var (st, s) in l)
                    {
                        if (st.width < 3.9f) continue;
                        for (float t = -6f; t <= 6f; t += 3f)
                        {
                            Vector3 q = st.path.Sample(Mathf.Clamp(s + t, 0f, st.path.Length), 0f, out _);
                            Vector2 r = new Vector2(q.x, q.z) - mid; float m = r.magnitude - st.width * 0.5f - (st.main ? 4f : 0f); // main roads win at corners
                            if (m < near) { near = m; to = r; onMain = st.main; }
                        }
                    }
            Vector2 ay = new Vector2(-ax.y, ax.x), f = ay; float dot = Mathf.Abs(Vector2.Dot(to, ay)) / d, dotx = Mathf.Abs(Vector2.Dot(to, ax)) / w;
            bool side = dotx > dot;
            f = side ? ax * Mathf.Sign(Vector2.Dot(to, ax)) : ay * Mathf.Sign(Vector2.Dot(to, ay));
            float fw = side ? d : w, fd = side ? w : d;
            int pickSeed = b.seed + Mathf.RoundToInt(mid.x * 3f + mid.y * 7f) % 97 + 97;
            Vector2 r2 = new Vector2(f.y, -f.x); // right hand side seen from the building
            float slim = full > 0.8f ? 1f : 0.9f;
            if (full > 0.62f)
            {
                var e = kit.Match(fw * slim, fd * slim, b.floors, b.shop, pickSeed, out Vector3 scale);
                if (e != null) { Stand(e, mid, f, b.y, scale, root); return true; }
            }
            if (best < 75f) return false;

            // A big plot: a row of buildings along the street, and another behind it when the plot is deep
            var rng = new System.Random(pickSeed);
            bool shops = onMain && near < 26f; int rows = fd > 27f ? 2 : 1; float deep = fd / rows, covered = 0f;
            var set = new List<(TownKit.Building e, Vector2 c, Vector2 f, Vector3 s)>();
            for (int row = 0; row < rows; row++)
            {
                Vector2 face = row == 0 ? f : -f;
                float at = -fw * 0.5f, line = fd * 0.5f - row * fd;
                while (fw * 0.5f - at > 4.2f)
                {
                    float left = fw * 0.5f - at; TownKit.Building best2 = null; float bs = 99f;
                    foreach (var k2 in kit.buildings)
                    {
                        float z = deep / k2.d; if (k2.name == "machiya" && rng.Next(3) > 0) continue;
                        if (k2.w * 0.86f > left || z < 0.72f || k2.home && (b.floors > 3 || shops) || Mathf.Abs(k2.floors - b.floors) > 4) continue;
                        float s = (z > 1.3f ? (z - 1.3f) * 0.8f : 0f) + Mathf.Abs(k2.floors - b.floors) * 0.14f + (shops && row == 0 && !k2.shop ? 0.35f : 0f) + (float)rng.NextDouble() * 0.75f;
                        if (s < bs) { bs = s; best2 = k2; }
                    }
                    if (best2 == null) break;
                    float w2 = best2.w; if (left - w2 < 4.2f) w2 = Mathf.Min(left, best2.w * 1.2f);
                    float d2 = Mathf.Min(deep, best2.d * 1.2f);
                    Vector2 c = mid + r2 * (at + w2 * 0.5f) + f * (row == 0 ? line - d2 * 0.5f : -fd * 0.5f + d2 * 0.5f);
                    int inside = 0; foreach (var q in new[] { c, c + r2 * w2 * 0.42f + f * d2 * 0.42f, c - r2 * w2 * 0.42f + f * d2 * 0.42f, c + r2 * w2 * 0.42f - f * d2 * 0.42f, c - r2 * w2 * 0.42f - f * d2 * 0.42f }) if (Inside(q, b.p)) inside++;
                    if (inside >= 4) { set.Add((best2, c, face, new Vector3(w2 / best2.w, 1f, d2 / best2.d))); covered += w2 * d2; at += w2 + (rng.Next(3) == 0 ? 0.5f : 0.12f); }
                    else at += 3f;
                }
            }
            if (covered < area * 0.42f) return false;
            foreach (var q in set) Stand(q.e, q.c, q.f, b.y, q.s, root);
            return true;
        }

        private static bool Inside(Vector2 p, Vector2[] r)
        {
            bool c = false;
            for (int i = 0, j = r.Length - 1; i < r.Length; j = i++) if (r[i].y > p.y != r[j].y > p.y && p.x < (r[j].x - r[i].x) * (p.y - r[i].y) / (r[j].y - r[i].y) + r[i].x) c = !c;
            return c;
        }

        private static void Stand(TownKit.Building e, Vector2 c, Vector2 f, float y, Vector3 scale, Transform root)
        {
            var g = Instantiate(e.prefab, new Vector3(c.x, y, c.y), Quaternion.LookRotation(new Vector3(f.x, 0, f.y)), root);
            g.name = "House"; g.transform.localScale = scale;
            if (!Application.isPlaying) g.hideFlags = HideFlags.DontSave;
        }

        private void Furnish(Vector3 p, float yaw, int id, Transform root)
        {
            if (kit == null || id < 0 || id >= TownKit.PropIds.Length) return;
            var e = kit.Find(TownKit.PropIds[id]);
            if (e == null) return;
            var g = Instantiate(e.prefab, p, Quaternion.Euler(0, yaw, 0), root);
            g.name = "Prop_" + e.id;
            if (!Application.isPlaying) g.hideFlags = HideFlags.DontSave;
        }

        private static void Building(Geo g, Bld b)
        {
            var rng = new System.Random(b.seed + b.p.Length * 31 + Mathf.RoundToInt(b.p[0].x));
            bool flats = b.kind == 1;
            float fh = flats ? 3.05f : b.kind == 2 ? 2.5f : 2.75f, top = b.y + fh * b.floors;
            int style = flats ? (rng.Next(3) == 0 ? 3 : rng.Next(2) == 0 ? 6 : 2) : rng.Next(6);
            int n = b.p.Length, longest = 0; float best = 0f;
            for (int i = 0; i < n; i++) { float l = (b.p[(i + 1) % n] - b.p[i]).magnitude; if (l > best) { best = l; longest = i; } }
            Vector3 P(Vector2 q, float y) => new Vector3(q.x, y, q.y);

            for (int i = 0; i < n; i++)
            {
                Vector2 a = b.p[i], c = b.p[(i + 1) % n], d = c - a;
                float len = d.magnitude;
                if (len < 0.05f) continue;
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / (flats ? 3.3f : 3.0f)));
                bool south = -d.x / len > 0.6f; // outward normal toward +z: the sunny side gets the balconies
                int door = i == longest ? bays / 2 : -1;
                for (int f = 0; f < b.floors; f++)
                {
                    float y0 = f == 0 ? b.y - 0.8f : b.y + fh * f, y1 = b.y + fh * (f + 1);
                    if (f == 0) g.Quad(P(a, y0), P(a, b.y), P(c, b.y), P(c, y0), Pal(9)); // footing, hides slopes
                    y0 = b.y + fh * f;
                    for (int k = 0; k < bays; k++)
                    {
                        float u0 = k / (float)bays, u1 = (k + 1) / (float)bays;
                        int col;
                        if (len / bays < 1.7f) col = 3;
                        else if (b.kind == 2) col = k == bays / 2 && i == longest ? 5 : 3;
                        else if (f == 0 && b.shop && len > 4f) col = 7;
                        else if (f == 0 && k == door) col = 4;
                        else if (f == 0 && !flats && i == longest && k == door + 1 && rng.Next(3) == 0) col = 5;
                        else if (south && f > 0) col = flats || rng.Next(3) > 0 ? 2 : 0;
                        else { int r = rng.Next(10); col = r < 4 ? 0 : r < 6 ? 1 : r < 8 ? 3 : 6; }
                        Rect t = Tile(col, style);
                        if (len / bays < 1.7f) t = Tile(3, style, 0.30f, 0.55f);
                        g.Quad(P(Vector2.Lerp(a, c, u0), y0), P(Vector2.Lerp(a, c, u0), y1), P(Vector2.Lerp(a, c, u1), y1), P(Vector2.Lerp(a, c, u1), y0), t);
                    }
                }
            }

            // ---- roof
            Vector2 ax = (b.p[(longest + 1) % n] - b.p[longest]).normalized, az = new Vector2(-ax.y, ax.x);
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f, area = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = Vector2.Dot(b.p[i], ax), z = Vector2.Dot(b.p[i], az);
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z);
                area += (b.p[i].x * b.p[(i + 1) % n].y - b.p[(i + 1) % n].x * b.p[i].y) * 0.5f;
            }
            if (b.kind == 0 && area / ((x1 - x0) * (z1 - z0)) > 0.74f)
            {
                const float o = 0.42f;
                if (x1 - x0 < z1 - z0) { (ax, az) = (az, -ax); (x0, x1, z0, z1) = (z0, z1, -x1, -x0); }
                float w = z1 - z0, rise = w * 0.27f + 0.25f, hip = b.seed % 5 < 2 ? Mathf.Min(w * 0.5f, (x1 - x0) * 0.42f) : 0f, zm = (z0 + z1) * 0.5f;
                Vector3 L(float x, float z, float y) { Vector2 q = ax * x + az * z; return new Vector3(q.x, y, q.y); }
                float e = top - 0.10f, r = top + rise;
                Vector3 a0 = L(x0 - o, z0 - o, e), a1 = L(x1 + o, z0 - o, e), b0 = L(x0 - o, z1 + o, e), b1 = L(x1 + o, z1 + o, e);
                Vector3 r0 = L(x0 - (hip > 0 ? -hip : o), zm, r), r1 = L(x1 + (hip > 0 ? -hip : o), zm, r);
                Rect tile = Pal(b.seed % 8), soffit = Pal(12);
                g.Quad(a0, r0, r1, a1, tile); g.Quad(b1, r1, r0, b0, tile);
                if (hip > 0f) { g.Tri(b0, r0, a0, tile); g.Tri(a1, r1, b1, tile); }
                else
                {
                    Rect wall = Tile(3, style, 0.30f, 0.60f);
                    g.Tri(L(x0, z1, top), L(x0, zm, top + rise * 0.96f), L(x0, z0, top), wall);
                    g.Tri(L(x1, z0, top), L(x1, zm, top + rise * 0.96f), L(x1, z1, top), wall);
                }
                g.Quad(a0, a1, b1, b0, soffit); // underside of the eaves
                if (b.seed % 9 == 0) // solar panels
                {
                    Vector3 s0 = Vector3.Lerp(a0, a1, 0.25f), s1 = Vector3.Lerp(a0, a1, 0.75f), t0 = Vector3.Lerp(r0, r1, 0.25f), t1 = Vector3.Lerp(r0, r1, 0.75f), up = Vector3.up * 0.10f;
                    g.Quad(Vector3.Lerp(s0, t0, 0.25f) + up, Vector3.Lerp(s0, t0, 0.8f) + up, Vector3.Lerp(s1, t1, 0.8f) + up, Vector3.Lerp(s1, t1, 0.25f) + up, Pal(19));
                }
                return;
            }
            var cap = new Vector3[n];
            float lip = b.kind == 2 ? 0f : 0.45f;
            for (int i = 0; i < n; i++)
            {
                cap[i] = P(b.p[i], top);
                if (lip <= 0f) continue;
                Vector2 a = b.p[i], c = b.p[(i + 1) % n];
                g.Quad(P(a, top), P(a, top + lip), P(c, top + lip), P(c, top), Pal(flats ? 8 : 26));
                g.Quad(P(c, top), P(c, top + lip), P(a, top + lip), P(a, top), Pal(9));
            }
            g.Cap(cap, Pal(b.kind == 2 ? 6 : 10));
            if (!flats || area < 60f) return;
            Vector2 mid = ax * ((x0 + x1) * 0.5f) + az * ((z0 + z1) * 0.5f);
            Quaternion q0 = Quaternion.LookRotation(new Vector3(az.x, 0, az.y));
            g.Box(P(mid, top), q0, new Vector3(3.4f, 2.3f, 2.8f), 8);
            g.Box(P(mid + ax * 4f, top), q0, new Vector3(1.6f, 1.5f, 1.6f), 17);
            for (int i = 0; i < 3; i++) g.Box(P(mid - ax * (3.5f + i * 1.3f), top), q0, new Vector3(0.95f, 0.8f, 0.6f), 12);
        }

        private static Transform _cell; // parent of what the current cell places
        private static readonly string[] Parked = { "01_JP_Compact_Hatch", "02_JP_Kei_TallWagon", "04_JP_Minivan_MPV", "02_JP_Kei_TallWagon", "01_JP_Compact_Hatch", "03_JP_Kei_Truck", "04_JP_Minivan_MPV", "02_JP_Kei_TallWagon", "01_JP_Compact_Hatch", "10_JP_Delivery_Van" };

        private static void Car(Geo g, Vector3 p, Quaternion q, int seed)
        {
            string id = Parked[seed % Parked.Length];
            var c = VehicleRig.Park(id, _cell, p, q, id[1] == '3' || id[0] == '1' ? TrafficCar.FixedPaint(id) : VehicleRig.Paints[seed / 7 % VehicleRig.Paints.Length]);
            if (!Application.isPlaying) c.hideFlags = HideFlags.DontSave;
        }

        private static bool Inside(Vector3 q, Vector3[] r)
        {
            bool c = false;
            for (int i = 0, j = r.Length - 1; i < r.Length; j = i++)
                if (r[i].z > q.z != r[j].z > q.z && q.x < (r[j].x - r[i].x) * (q.z - r[i].z) / (r[j].z - r[i].z) + r[i].x) c = !c;
            return c;
        }

        private static float EdgeDist(Vector3 q, Vector3[] r)
        {
            float best = 1e9f;
            for (int i = 0; i < r.Length; i++)
            {
                Vector3 a = r[i], ab = r[(i + 1) % r.Length] - a; ab.y = 0f;
                Vector3 ap = q - a; ap.y = 0f;
                best = Mathf.Min(best, (ap - ab * Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.001f, ab.sqrMagnitude))).magnitude);
            }
            return best;
        }

        private static void Ground(Geo solid, Geo flat, Patch p, System.Random rng, List<(Vector3, float)> leaves)
        {
            int col = p.kind == 'P' ? 11 : p.kind == 'F' ? 31 : p.kind == 'S' ? 21 : p.kind == 'C' ? 30 : 22;
            Vector3 c = Vector3.zero, lo = p.p[0], hi = p.p[0];
            foreach (var q in p.p) { c += q; lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
            c /= p.p.Length;
            var cap = new Vector3[p.p.Length];
            for (int i = 0; i < cap.Length; i++) cap[i] = p.p[i] + Vector3.up * 0.05f;
            flat.Cap(cap, Pal(col));

            if (p.kind == 'P')
            {
                int e = 0; float best = 0f;
                for (int i = 0; i < p.p.Length; i++) { float l = (p.p[(i + 1) % p.p.Length] - p.p[i]).magnitude; if (l > best) { best = l; e = i; } }
                Vector3 a = p.p[e], d = p.p[(e + 1) % p.p.Length] - a;
                Vector3 f = new Vector3(d.x, 0, d.z).normalized, inw = new Vector3(-f.z, 0, f.x); // polygon is counter-clockwise: inside is on the left
                float depth = Mathf.Max(hi.x - lo.x, hi.z - lo.z);
                for (int row = 0; row < 2; row++)
                for (float s = 1.6f; s < best - 1.2f; s += 2.6f)
                {
                    Vector3 q = a + d * (s / best) + inw * (2.7f + row * 11.2f);
                    if (!Inside(q, p.p) || EdgeDist(q, p.p) < 1.3f || (row == 1 && depth < 16f)) continue;
                    Vector3 l0 = q + f * 1.3f - inw * 2.3f + Vector3.up * 0.06f, l1 = q + f * 1.3f + inw * 2.3f + Vector3.up * 0.06f, w = f * 0.05f;
                    flat.Quad(l0 - w, l1 - w, l1 + w, l0 + w, Pal(12)); flat.Quad(l0 + w, l1 + w, l1 - w, l0 - w, Pal(12));
                    if (rng.NextDouble() < 0.52) Car(solid, q, Quaternion.LookRotation(rng.NextDouble() < 0.7 ? -inw : inw), rng.Next(1000));
                }
                return;
            }
            float area = (hi.x - lo.x) * (hi.z - lo.z);
            if (p.kind == 'F')
            {
                for (float x = lo.x + 1f; x < hi.x; x += 1.6f)
                for (float z = lo.z + 1f; z < hi.z; z += 4f)
                {
                    Vector3 q = new Vector3(x, c.y, z);
                    if (Inside(q, p.p) && EdgeDist(q, p.p) > 2.2f) flat.Box(q, Quaternion.identity, new Vector3(0.7f, 0.35f, 3.7f), (int)(x / 12f) % 2 == 0 ? 23 : 22, 0.6f, 0.98f);
                }
                return;
            }
            if (p.kind == 'C') return;
            int want = p.kind == 'S' ? Mathf.Clamp((int)(area / 700f), 2, 16) : Mathf.Clamp((int)(area / 90f), 2, 70);
            for (int i = 0; i < want; i++)
            {
                Vector3 q = new Vector3(Mathf.Lerp(lo.x, hi.x, (float)rng.NextDouble()), c.y, Mathf.Lerp(lo.z, hi.z, (float)rng.NextDouble()));
                float ed = EdgeDist(q, p.p);
                if (Open(q) || !Inside(q, p.p) || ed < 1f || (p.kind == 'S' && ed > 4f)) continue;
                // Height from the nearest outline point keeps trees on the slope
                float y = c.y, bd = 1e9f; foreach (var v in p.p) { float dd = (v - q).sqrMagnitude; if (dd < bd) { bd = dd; y = v.y; } }
                leaves.Add((new Vector3(q.x, y - 0.05f, q.z), 0.85f + (float)rng.NextDouble() * 0.5f));
            }
        }

        private static void Prop(Geo g, char k, Vector3 p, float yaw, int seed, List<(Vector3, float)> leaves)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            switch (k)
            {
                case 'T': leaves.Add((p, 0.75f + seed % 40 * 0.01f)); break;
                case 'U': // utility pole; yaw follows the street, seed = distance to the next pole in decimetres (0 = last)
                    g.Box(p, q, new Vector3(0.26f, 8.6f, 0.26f), 9, 0.7f, 0.7f);
                    foreach (float y in new[] { 7.2f, 7.9f }) g.Box(p + Vector3.up * y, q, new Vector3(1.7f, 0.09f, 0.09f), 10);
                    if (seed % 2 == 0) g.Box(p + Vector3.up * 5.6f + q * new Vector3(0.32f, 0, 0), q, new Vector3(0.42f, 0.8f, 0.42f), 17);
                    if (seed > 0)
                        foreach (float x in new[] { -0.75f, 0.75f })
                        {
                            Vector3 a = p + Vector3.up * 8.0f + q * new Vector3(x, 0, 0), b = a + q * Vector3.forward * (seed * 0.1f), m = (a + b) * 0.5f + Vector3.down * 0.55f, w = Vector3.up * 0.018f;
                            g.Quad(a - w, a + w, m + w, m - w, Pal(18)); g.Quad(m - w, m + w, a + w, a - w, Pal(18));
                            g.Quad(m - w, m + w, b + w, b - w, Pal(18)); g.Quad(b - w, b + w, m + w, m - w, Pal(18));
                        }
                    break;
                case 'W': // garden wall, 3 m
                    g.Box(p + Vector3.down * 0.3f, q, new Vector3(3.02f, 1.35f, 0.14f), 26); g.Box(p + Vector3.up * 1.05f, q, new Vector3(3.06f, 0.07f, 0.22f), 9);
                    break;
                case 'H': g.Box(p + Vector3.down * 0.2f, q, new Vector3(3.0f, 1.35f, 0.7f), 23, 0.97f, 0.75f); break;
                case 'V':
                    g.Box(p, q, new Vector3(1.0f, 1.83f, 0.72f), seed % 2 == 0 ? 28 : 14); g.Box(p + Vector3.up * 0.85f + q * new Vector3(0, 0, 0.35f), q, new Vector3(0.82f, 0.8f, 0.05f), 29);
                    break;
                case 'C': Car(g, p, q, seed); break;
            }
        }
    }
}
