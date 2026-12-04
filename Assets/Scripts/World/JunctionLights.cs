using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// A complete signalled junction: every road that enters it has its own light, stop line and crossing. Roads of the main direction
    /// share one phase, the crossing roads the other. Where a course has its own signal (master), both always agree.
    /// Positions are the real ones (OpenStreetMap, Resources/koganei_main_roads).
    /// </summary>
    public class JunctionLights : MonoBehaviour
    {
        public class Arm
        {
            public TrafficRoad road;             // null for a back street
            public Vector3 from, inward;         // centre line point on the stop line, direction of travel into the junction
            public float half, sgn, s0, stop;    // half width, side of s0 the arm lies on, metres from the centre to the stop line
            public bool cross, covered;          // crossing phase / the course signal already shows and judges this approach
            public float prev = float.NaN;
            public Renderer[] lamps;
            public Vector3 Right => Vector3.Cross(Vector3.up, inward);
        }

        private const float GreenA = 14f, GreenB = 9f, Yellow = 3f, Clear = 2f, Cycle = GreenA + GreenB + 2f * (Yellow + Clear);
        public readonly List<Arm> Arms = new List<Arm>();
        public TrafficSignalZone Master { get; private set; }
        public Vector3 Centre { get; private set; }
        public string PlaceName { get; private set; }
        private CyclawGameManager _gm;
        private float _t;
        private SignalColor _a = SignalColor.Green, _b = SignalColor.Red;

        public SignalColor Of(bool cross) => cross ? _b : _a;

        /// <summary>What somebody coming from here sees.</summary>
        public SignalColor Toward(Vector3 from, Vector3 forward)
        {
            Arm best = null; float k = -9f; Vector3 to = Centre - from; to.y = 0f; to.Normalize();
            foreach (var a in Arms) { float d = Vector3.Dot(a.inward, to) + Vector3.Dot(a.inward, forward) * 0.5f; if (d > k) { k = d; best = a; } }
            return best == null ? _a : Of(best.cross);
        }

        // ------------------------------------------------------------ finding the roads that meet here
        public static List<(Vector3 p, string name)> ReadPlaces()
        {
            var l = new List<(Vector3, string)>();
            foreach (string line in Resources.Load<TextAsset>("koganei_main_roads").text.Split('\n'))
            {
                if (line.Length < 3 || line[0] != 'J') continue;
                string[] w = line.Trim().Split(' ');
                l.Add((new Vector3(float.Parse(w[1], CultureInfo.InvariantCulture), 0, float.Parse(w[2], CultureInfo.InvariantCulture)), w[3] == "-" ? "" : w[3]));
            }
            return l;
        }

        /// <summary>False when no second road meets the first one here: then it is only a crossing.</summary>
        public bool Find(CyclawGameManager gm, List<TrafficRoad> roads, Vector3 at, string placeName)
        {
            _gm = gm; PlaceName = placeName;
            var map = gm.mapAnchor;
            TrafficRoad main = null; float mainAt = 0f;
            foreach (var r in roads)
            {
                float s = r.path.Project(at, out float off);
                if (off > 13f) continue;
                if (main == null || r.halfHint > main.halfHint + 0.5f) { main = r; mainAt = s; }
            }
            // The exact centre is where two main roads cross, otherwise the surveyed point on the road
            Vector3 c = main != null ? main.path.Sample(mainAt, 0f, out _) : at;
            float best = 4f;
            if (main != null)
                foreach (var o in roads)
                    if (o != main)
                        for (float s = mainAt - 18f; s <= mainAt + 18f; s += 0.5f) { Vector3 q = main.path.Sample(s, 0f, out _); o.path.Project(q, out float off); if (off < best) { best = off; c = q; } }
            // A side street decides where exactly the middle is
            if (main != null && best >= 4f && KoganeiTown.Instance != null)
            {
                KoganeiTown.Instance.Read();
                float sum = 0f, weight = 0f;
                foreach (var st in KoganeiTown.Instance.Streets)
                {
                    if (st.width < 4.4f || (st.pts[0] - c).sqrMagnitude > 700f * 700f) continue;
                    st.path.Project(c, out float o0); if (o0 > 16f) continue;
                    Vector3 far = st.path.Sample(st.path.Project(c, out _) < st.path.Length * 0.5f ? 24f + st.path.Project(c, out _) : st.path.Project(c, out _) - 24f, 0f, out _);
                    main.path.Project(far, out float away); if (away < 12f) continue;
                    float bo = 99f, bs = 0f;
                    for (float s = mainAt - 16f; s <= mainAt + 16f; s += 0.5f) { st.path.Project(main.path.Sample(s, 0f, out _), out float off); if (off < bo) { bo = off; bs = s; } }
                    if (bo < 9f) { sum += bs; weight += 1f; }
                }
                if (weight > 0f) c = main.path.Sample(sum / weight, 0f, out _);
            }
            map.RoadY(c + Vector3.up * 60f, 130f, out float cy); c.y = cy;
            Centre = transform.position = c;

            void AddArm(TrafficRoad road, RoadPath path, float s0, float sgn, float hint)
            {
                if (sgn > 0f ? s0 + 24f > path.Length : s0 < 24f) return;
                Vector3 a = path.Sample(s0 + sgn * 24f, 0f, out _), b = path.Sample(s0 + sgn * 10f, 0f, out _);
                Vector3 dir = a - b; dir.y = 0f; dir.Normalize();
                foreach (var e in Arms) if (Vector3.Angle(-e.inward, dir) < 30f) return;
                Arms.Add(new Arm { road = road, inward = -dir, half = hint, sgn = sgn, s0 = s0, from = b });
                _paths.Add(path);
            }
            foreach (var r in roads)
            {
                float s = r.path.Project(c, out float off);
                if (off > 6f) continue;
                AddArm(r, r.path, s, 1f, r.halfHint); AddArm(r, r.path, s, -1f, r.halfHint);
            }
            int wide = Arms.Count;
            if (KoganeiTown.Instance != null)
            {
                KoganeiTown.Instance.Read();
                foreach (var st in KoganeiTown.Instance.Streets)
                {
                    if (st.width < 4.4f || (st.pts[0] - c).sqrMagnitude > 700f * 700f) continue;
                    float s = st.path.Project(c, out float off);
                    if (off > 9f) continue;
                    Vector3 mid = st.path.Sample(Mathf.Clamp(s < st.path.Length * 0.5f ? s + 24f : s - 24f, 0f, st.path.Length), 0f, out _);
                    bool same = false;
                    foreach (var r in roads) { r.path.Project(mid, out float o2); if (o2 < r.halfHint + 1.5f) same = true; }
                    if (same) continue;
                    AddArm(null, st.path, s, 1f, st.width * 0.5f); AddArm(null, st.path, s, -1f, st.width * 0.5f);
                }
            }
            if (Arms.Count < 3) return false;

            // Main direction: the widest main road, straight through
            Arm lead = Arms[0];
            foreach (var a in Arms) if (a.road != null && a.road == main) { lead = a; break; }
            foreach (var a in Arms) a.cross = !(a == lead || (lead.road != null ? a.road == lead.road : Vector3.Dot(a.inward, lead.inward) < -0.8f));
            foreach (var a in Arms) if (!a.cross && a != lead && a.road == null && Vector3.Dot(a.inward, lead.inward) > -0.5f) a.cross = true;
            if (!Arms.Exists(a => a.cross)) return false;

            for (int i = 0; i < Arms.Count; i++)
            {
                var a = Arms[i]; float need = 6f;
                foreach (var o in Arms)
                {
                    if (o.cross == a.cross) continue;
                    float cos = Mathf.Abs(Vector3.Dot(a.inward, o.inward)), sin = Mathf.Max(0.5f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
                    need = Mathf.Max(need, (o.half + a.half * cos) / sin + 1.2f);
                }
                a.stop = Mathf.Min(need + 5.2f, 30f);
                a.from = _paths[i].Sample(a.s0 + a.sgn * a.stop, 0f, out Vector3 f);
                a.inward = f * -a.sgn;
            }
            return true;
        }
        private readonly List<RoadPath> _paths = new List<RoadPath>();

        /// <summary>Is the course signal at this crossing the one that guards this junction?</summary>
        public bool Guards(Vector3 crossing, Vector3 travel)
        {
            Vector3 d = Centre - crossing; d.y = 0f;
            return d.magnitude < 5f || d.magnitude < 16f && Vector3.Dot(d, travel) > -2f || d.magnitude < 36f && Vector3.Dot(d, travel) > 1f && Vector3.Dot(d.normalized, travel) > 0.6f;
        }

        public void SetMaster(TrafficSignalZone z, Vector3 line, Vector3 travel, Vector3 backLine, bool bothWays)
        {
            Master = z;
            bool swap = false;
            foreach (var a in Arms)
            {
                void Cover(Vector3 l, Vector3 t)
                {
                    if (Vector3.Dot(a.inward, t) < 0.8f) return;
                    Vector3 d = l - Centre; d.y = 0f;
                    if (Vector3.Dot(d, -a.inward) < 2f || Vector3.Cross(d, a.inward).magnitude > a.half + 6f) return;
                    a.covered = true;
                    a.stop = Mathf.Abs(Vector3.Dot(d, a.inward)); a.from = Centre - a.inward * a.stop;
                    if (a.cross) swap = true;
                }
                Cover(line, travel);
                if (bothWays) Cover(backLine, -travel);
            }
            // The course signal always runs the main phase
            if (swap) foreach (var a in Arms) a.cross = !a.cross;
        }

        // ------------------------------------------------------------ lights, paint, traffic
        private readonly Dictionary<Material, List<CombineInstance>> _solid = new Dictionary<Material, List<CombineInstance>>();

        public void Build(float phase)
        {
            _t = phase % Cycle;
            foreach (var a in Arms)
            {
                a.half = Mathf.Min(Measure(a), a.half + 0.9f);
                if (a.road != null)
                {
                    float line = a.road.path.Project(a.from, out _), across = a.stop;
                    foreach (var o in Arms) if (o.road == a.road && o != a) across = o.stop;
                    var st = new TrafficStop { lights = this, cross = a.cross, box = a.stop + across * 0.8f };
                    if (a.sgn < 0f) st.fwd = line; else st.back = line;
                    a.road.stops.Add(st);
                }
                if (a.covered) continue;
                if (!ZebraMap.Has(a.from + a.inward * 3f, a.inward, a.half)) Paint(a);
                Head(a);
            }
            foreach (var kv in _solid)
            {
                var m = new Mesh { name = "JunctionParts", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(kv.Value.ToArray(), true, true);
                var g = new GameObject("Parts"); g.transform.SetParent(transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
                _own.Add(m);
            }
            _solid.Clear();
            Show();
        }
        private readonly List<Mesh> _own = new List<Mesh>();
        private void OnDestroy() { foreach (var m in _own) Destroy(m); }

        // Half width of the carriageway at the stop line, from the road surface itself
        private float Measure(Arm a)
        {
            float w = 0f;
            foreach (float side in new[] { -1f, 1f })
            {
                float l = 1.5f;
                for (; l < 13f; l += 0.25f)
                {
                    var k = _gm.mapAnchor.SurfaceAt(a.from + a.Right * (side * l) + Vector3.up * 2f);
                    if (k == RoadSurfaceKind.Sidewalk || k == RoadSurfaceKind.OffRoad && !(a.half > 8f && l < 4f)) break;
                }
                w += l * 0.5f;
            }
            return Mathf.Clamp(w, 2.2f, 11.5f);
        }

        private void Part(Material m, Vector3 p, Quaternion q, Vector3 size, float r)
        {
            if (!_solid.TryGetValue(m, out var l)) _solid[m] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = CyclawMesh.RoundedBox(size, r), transform = transform.worldToLocalMatrix * Matrix4x4.TRS(p, q, Vector3.one) });
        }

        private void Strip(Arm a, float back, float lat, float length, float width, Material m)
        {
            Vector3 p = a.from - a.inward * back + a.Right * lat, h = a.inward * 0.6f;
            Vector3 f = Ground(p + h) - Ground(p - h), r = Ground(p + a.Right * 0.5f) - Ground(p - a.Right * 0.5f);
            if (Mathf.Abs(f.y) > 0.25f || Mathf.Abs(r.y) > 0.2f) { f = a.inward; r = a.Right; }
            Part(m, Ground(p) + Vector3.up * 0.012f, Quaternion.LookRotation(f, Vector3.Cross(f, r)), new Vector3(width, 0.02f, length), 0.008f);
        }

        private void Paint(Arm a)
        {
            Material white = CyclawPalette.GetLitMaterial("RoadPaint", CyclawPalette.Hex("#F3F1EA"), 0.1f);
            for (float x = -a.half + 0.5f; x < a.half - 0.2f; x += 0.95f) Strip(a, -2.9f, x, 3f, 0.46f, white);
            // Traffic keeps left: the line covers the half of the road that leads in
            for (float x = -a.half + 0.6f; x < -0.4f; x += 1.2f) Strip(a, 0.2f, x, 0.42f, 1.24f, white);
        }

        private Vector3 Ground(Vector3 p) { _gm.mapAnchor.RoadY(p + Vector3.up * 3f, 12f, out float y); p.y = y; return p; }

        private void Head(Arm a)
        {
            Vector3 left = -a.Right, spot = Vector3.zero; bool ok = false; float over = 0f;
            // Japanese signals hang beyond the junction, over the approaching lane; the near corner is the second choice
            float far = a.stop;
            foreach (var o in Arms) if (Vector3.Dot(o.inward, a.inward) < -0.7f) far = o.stop - 1f;
            foreach (float ahead in new[] { a.stop + far * 0.75f, a.stop + far, a.stop + far + 4f, 5.5f, 1.5f, -1.5f })
            {
                for (float o = a.half + 0.35f; o < a.half + 6f && !ok; o += 0.35f)
                {
                    Vector3 p = Ground(a.from + a.inward * ahead + left * o);
                    var k = _gm.mapAnchor.SurfaceAt(p + Vector3.up * 2f);
                    if (k != RoadSurfaceKind.Sidewalk && k != RoadSurfaceKind.OffRoad) continue;
                    if (Physics.CheckCapsule(p + Vector3.up * 0.9f, p + Vector3.up * 5.6f, 0.22f, CyclawLayers.WorldMask)) continue;
                    ok = true; spot = p; over = o;
                }
                if (ok) break;
            }
            if (!ok) { spot = Ground(a.from + left * (a.half + 0.4f)); over = a.half + 0.4f; }

            Material pole = CyclawPalette.GetLitMaterial("PoleGrey", CyclawPalette.Hex("#C9D2DA"), 0.45f, 0.25f), box = CyclawPalette.GetLitMaterial("SignalBox", CyclawPalette.Hex("#3C4654"), 0.4f), visor = CyclawPalette.GetLitMaterial("SignalVisor", CyclawPalette.Hex("#232A34"), 0.3f);
            Quaternion q = Quaternion.LookRotation(a.inward);
            float reach = Mathf.Clamp(over - a.half * 0.45f, 1.1f, 5f);
            Part(pole, spot + Vector3.up * 2.95f, q, new Vector3(0.18f, 5.9f, 0.18f), 0.08f);
            Part(pole, spot + Vector3.up * 5.6f + a.Right * (reach * 0.5f), q, new Vector3(reach, 0.11f, 0.11f), 0.05f);
            Vector3 head = spot + Vector3.up * 5.35f + a.Right * reach;
            Part(box, head, q, new Vector3(1.72f, 0.60f, 0.26f), 0.12f);
            a.lamps = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                Vector3 c = head + q * new Vector3(-0.53f + i * 0.53f, 0, -0.15f);
                Part(visor, c + q * new Vector3(0, 0.225f, -0.12f), q * Quaternion.Euler(6, 0, 0), new Vector3(0.44f, 0.03f, 0.26f), 0.014f);
                var l = ChunkyCharacter.Part("Lamp", PrimitiveType.Sphere, transform, Vector3.zero, new Vector3(0.43f, 0.43f, 0.12f), visor);
                l.SetPositionAndRotation(c, q);
                a.lamps[i] = l.GetComponent<Renderer>();
            }
            var col = new GameObject("SignalPole") { layer = gameObject.layer }; // solid for riders and cars
            col.transform.SetParent(transform, true); col.transform.SetPositionAndRotation(spot, q);
            var cc = col.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 2.9f, 0); cc.height = 5.8f; cc.radius = 0.1f;
        }

        // ------------------------------------------------------------ running
        private void Update()
        {
            if (_gm == null || !_gm.WorldLive) return;
            SignalColor a, b;
            if (Master != null)
            {
                a = Master.Color; b = Master.CrossColor;
            }
            else
            {
                _t = (_t + Time.deltaTime) % Cycle;
                float u = _t - GreenA - Yellow - Clear;
                a = _t < GreenA ? SignalColor.Green : _t < GreenA + Yellow ? SignalColor.Yellow : SignalColor.Red;
                b = u < 0f ? SignalColor.Red : u < GreenB ? SignalColor.Green : u < GreenB + Yellow ? SignalColor.Yellow : SignalColor.Red;
            }
            if (a != _a || b != _b) { _a = a; _b = b; Show(); }
            Judge();
        }

        private void Show()
        {
            foreach (var a in Arms)
            {
                if (a.lamps == null) continue;
                var c = Of(a.cross);
                a.lamps[0].sharedMaterial = c == SignalColor.Green ? TrafficSignalZone.LampGreen : TrafficSignalZone.Off;
                a.lamps[1].sharedMaterial = c == SignalColor.Yellow ? TrafficSignalZone.LampYellow : TrafficSignalZone.Off;
                a.lamps[2].sharedMaterial = c == SignalColor.Red ? TrafficSignalZone.LampRed : TrafficSignalZone.Off;
            }
        }

        // The rider may come from any of the roads
        private void Judge()
        {
            var p = _gm.player;
            if (_gm.State != GameState.Playing || (p.transform.position - Centre).sqrMagnitude > 75f * 75f) return;
            Vector3 front = p.transform.position + p.transform.forward * 0.95f;
            foreach (var a in Arms)
            {
                if (a.covered) continue;
                Vector3 r = front - a.from; r.y = 0f;
                float d = -Vector3.Dot(r, a.inward), was = a.prev;
                bool on = Mathf.Abs(Vector3.Dot(r, a.Right)) < a.half + 1.2f && Vector3.Dot(p.transform.forward, a.inward) > 0.6f && !p.IsCrashed;
                a.prev = on ? d : float.NaN;
                if (!on || d < -0.6f || d > 40f) { if (on && was >= -0.35f && d < -0.35f) Cross(a); continue; }
                var c = Of(a.cross);
                int m = Mathf.Max(0, Mathf.RoundToInt(d));
                if (c == SignalColor.Red) _gm.RegisterAheadAlert(p.CurrentSpeed < 0.5f && d < 10f ? "赤信号  青になるまで待とう" : $"赤信号  {m}m 先の停止線で [S] 停止！", p.CurrentSpeed < 0.5f && d < 10f ? AlertTone.Safe : AlertTone.Danger, d);
                else if (c == SignalColor.Yellow) _gm.RegisterAheadAlert($"黄信号  止まれるなら停止線で停止（{m}m）", AlertTone.Warning, d);
                else _gm.RegisterAheadAlert($"青信号  左右を見て進もう（{m}m）", AlertTone.Safe, d + 12f);
                if (was >= -0.35f && d < -0.35f) Cross(a);
            }
        }

        private void Cross(Arm a)
        {
            if (Of(a.cross) == SignalColor.Red && !_gm.player.IsDismounted) _gm.ReportViolation(ViolationType.RedLight, a.from);
        }

        /// <summary>Metres to the stop line if somebody travelling here has to wait for this junction, otherwise a large number.</summary>
        public float RedAhead(Vector3 pos, Vector3 fwd)
        {
            float best = 999f;
            foreach (var a in Arms)
            {
                Vector3 r = pos - a.from; r.y = 0f;
                float d = -Vector3.Dot(r, a.inward);
                if (d > -0.3f && d < 60f && Mathf.Abs(Vector3.Dot(r, a.Right)) < a.half + 1.2f && Vector3.Dot(fwd, a.inward) > 0.6f && Of(a.cross) != SignalColor.Green) best = Mathf.Min(best, d);
            }
            return best;
        }
    }

    /// <summary>Where the map already has painted crossings, so nothing is painted twice.</summary>
    public static class ZebraMap
    {
        private static HashSet<Vector2Int> _cells;

        public static bool Has(Vector3 p, Vector3 along, float half)
        {
            if (_cells == null)
            {
                _cells = new HashSet<Vector2Int>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>())
                    if ((mf.name.Contains("Crosswalk_Markings") || mf.name.StartsWith("Zebra") || mf.name.StartsWith("Crossings_")) && mf.sharedMesh != null && mf.sharedMesh.isReadable && mf.GetComponent<Renderer>().enabled)
                        foreach (var v in mf.sharedMesh.vertices) { Vector3 w = mf.transform.TransformPoint(v); _cells.Add(new Vector2Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.z))); }
            }
            Vector3 r = Vector3.Cross(Vector3.up, along); int n = 0;
            for (float a = -6f; a <= 6f; a += 1f) for (float l = -half; l <= half; l += 1f) { Vector3 q = p + along * a + r * l; if (_cells.Contains(new Vector2Int(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.z)))) n++; }
            return n > half * 1.5f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] private static void Reset() => _cells = null;
    }
}
