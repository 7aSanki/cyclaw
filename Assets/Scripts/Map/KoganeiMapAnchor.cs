using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    public enum RoadSurfaceKind
    {
        BikeLane,
        Junction,
        /// <summary>Shop car park: nothing is judged here.</summary>
        Lot,
        Road,
        Sidewalk,
        OffRoad
    }

    /// <summary>
    /// Anchors gameplay routes, spawn points, landmarks, and physical mesh-based lane/sidewalk checks
    /// directly onto the real imported KoganeiMap Maya geometry using exact extracted road centerlines.
    ///
    /// Measured Koganei Map Cross-Sections:
    /// - Shin-Koganei Kaido: Road asphalt width 10.5m (half=5.25m), Blue BikeLane 5.25..6.05m, Sidewalk 6.05..8.05m
    /// - Koganei Kaido:      Road asphalt width 8.5..10.8m (half~4.8m), Sidewalk 4.8..6.8m
    /// Legal Left Riding Lane sits at signedLateral = -3.4m (between -6.1m and +0.8m from centerline).
    /// </summary>
    public class KoganeiMapAnchor : MonoBehaviour
    {
        public Transform mapRoot;
        [NonSerialized] public int groundLayerMask = CyclawLayers.WorldMask;
        [Tooltip("Real streetlight heads, filled by the polish step; used for night lighting.")]
        public Vector3[] lampPositions = new Vector3[0];

        public const float LeftLaneOffset = -4.2f; // Keep-left riding line: close to the left edge (道交法18条), clear of the guardrail

        public Vector3 CampusSpawnPos { get; private set; }
        public Vector3 CampusForward { get; private set; } = Vector3.back;
        public float MayaXSign { get; private set; } = -1f;

        private readonly Dictionary<string, Vector3> _landmarkCenters = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);

        // Exact ordered road centerlines extracted from Maya meshes (ZERO building overlaps!)
        private readonly List<Vector3> _stage13Centerline = new List<Vector3>();
        private readonly List<Vector3> _stage4Centerline = new List<Vector3>();

        /// <summary>One course centreline. A stage uses one; free roam keeps all three alive and binds whichever is asked for.</summary>
        public class Course
        {
            public readonly List<Vector3> line = new List<Vector3>();
            public readonly List<float> cum = new List<float>();
            public readonly Dictionary<int, float> edges = new Dictionary<int, float>();
            public float length;
            /// <summary>From here on the road is a dual carriageway: the oncoming side is beyond the median.</summary>
            public float dividedFrom = float.MaxValue;
        }
        private readonly List<Course> _courses = new List<Course> { new Course() };
        public int Bound { get; private set; }
        public int CourseCount => _courses.Count;
        public void Bind(int i) => Bound = i < _courses.Count ? i : 0;
        private Course C => _courses[Bound];
        private List<Vector3> _activeCenterline => C.line;
        private List<float> _cumLengths => C.cum;

        public IReadOnlyList<Vector3> ActiveStageSpine => _activeCenterline;
        public float ActiveRouteLength { get => C.length; private set => C.length = value; }
        public bool Divided(float s) => s > C.dividedFrom;

        // Tohachi-doro, measured on the road mesh (x, z). The course keeps 5.9 m from the kerb of the westbound carriageway.
        private static readonly float[] TohachiCourse =
        {
            370.9f, 533.5f, 373.4f, 523.5f, 377.3f, 514.5f, 383.6f, 509.4f, 392f, 507.7f, 405f, 507.2f, 420f, 506.8f, 435f, 506.5f, 450f, 506.2f, 465f, 506.1f,
            480f, 506.7f, 495f, 507.8f, 510f, 508.8f, 525f, 510.3f, 537f, 511.7f, 546f, 513.0f, 552.5f, 516.2f, 555.8f, 521.5f, 556f, 528f, 554.5f, 535f, 552.8f, 544f
        };
        private static readonly float[] TohachiRoad =
        {
            -240f, 519.8f, -165f, 517.5f, -90f, 515.5f, -15f, 513.7f, 60f, 512.3f, 135f, 510.6f, 210f, 507.9f, 270f, 505.0f, 315f, 503.2f, 360f, 501.7f, 405f, 500.3f, 435f, 499.7f,
            465f, 499.3f, 480f, 499.8f, 495f, 500.7f, 510f, 501.6f, 525f, 503.0f, 540f, 504.9f, 555f, 507.2f, 570f, 510.0f, 585f, 513.0f, 600f, 516.6f, 615f, 520.8f, 630f, 525.3f,
            645f, 530.1f, 660f, 535.7f, 690f, 547.6f, 720f, 560.3f, 780f, 585.9f, 840f, 611.5f, 900f, 637.2f, 960f, 662.2f
        };
        public Vector3 ActiveGoalPosition { get; private set; }
        public Vector3 ActiveGoalForward { get; private set; } = Vector3.back;

        public void Initialize(Transform root)
        {
            mapRoot = root;
            _landmarkCenters.Clear();
            _stage13Centerline.Clear();
            _stage4Centerline.Clear();

            if (mapRoot != null)
            {
                CacheLandmarks(mapRoot);
                DetectMayaXSign();
            }

            LoadExactCenterlinesFromResources();
            SetupDefaultCampusSpawn();
        }

        private void CacheLandmarks(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                string n = r.gameObject.name;
                if (n.StartsWith("STAGE1_") || n.StartsWith("Campus_") || n.StartsWith("Station_") ||
                    n.StartsWith("Junction_") || n.Contains("Marugen") || n.Contains("FamilyMart") ||
                    n.Contains("McDonalds") || n.Contains("7Eleven") || n.Contains("Anytime"))
                {
                    if (!_landmarkCenters.ContainsKey(n))
                        _landmarkCenters[n] = r.bounds.center;
                }
            }

            string[] groupNames = {
                "Campus_MainBuilding", "Campus_Annex", "Station_SouthRotary",
                "STAGE1_GOAL_McDonalds_Building", "STAGE1_Landmark_MarugenRamen_RoadSign_Pole",
                "STAGE1_Landmark_FamilyMart_Sign_Pole", "Junction_Tohachi_ShinKoganei_Surface",
                "Junction_KoganeiKaido_ShinKoganei_Surface"
            };

            foreach (var gName in groupNames)
            {
                Transform t = FindChildRecursive(root, gName);
                if (t != null)
                {
                    Bounds b = GetCombinedBounds(t);
                    _landmarkCenters[gName] = b.center;
                }
            }
        }

        private void DetectMayaXSign()
        {
            if (_landmarkCenters.TryGetValue("Campus_MainBuilding", out Vector3 campus))
                MayaXSign = campus.x >= 0f ? -1f : 1f;
            else
                MayaXSign = -1f;
        }

        private void LoadExactCenterlinesFromResources()
        {
            TextAsset ta = Resources.Load<TextAsset>("koganei_routes_mats");
            if (ta != null)
            {
                ParseSplineArray(ta.text, "stage13_centerline", _stage13Centerline);
                ParseSplineArray(ta.text, "stage4_centerline", _stage4Centerline);

                if (_stage13Centerline.Count < 4)
                    ParseSplineArray(ta.text, "guide_spine", _stage13Centerline);
                if (_stage4Centerline.Count < 4)
                    ParseSplineArray(ta.text, "kaido_spine", _stage4Centerline);
            }

            if (_stage13Centerline.Count < 4)
            {
                Vector3[] fb =
                {
                    new Vector3(-432.5f, 3.8f, 787.4f),
                    new Vector3(-397.9f, 4.0f, 730.3f),
                    new Vector3(-365.5f, 4.1f, 679.8f),
                    new Vector3(-342.1f, 4.0f, 653.9f),
                    new Vector3(-353.1f, 4.1f, 608.9f),
                    new Vector3(-375.9f, 4.3f, 516.1f),
                    new Vector3(-388.7f, 4.4f, 460.5f),
                    new Vector3(-404.1f, 4.9f, 191.9f),
                    new Vector3(-408.3f, 5.0f, -39.2f)
                };
                foreach (var p in fb) _stage13Centerline.Add(MayaToUnity(p));
            }
        }

        private void ParseSplineArray(string json, string key, List<Vector3> target)
        {
            int keyIdx = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (keyIdx < 0) return;
            int arrStart = json.IndexOf('[', keyIdx);
            if (arrStart < 0) return;

            int depth = 0;
            List<float> nums = new List<float>(3);
            string curNum = "";

            for (int i = arrStart; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '[')
                {
                    depth++;
                    if (depth == 2) { nums.Clear(); curNum = ""; }
                }
                else if (c == ']')
                {
                    if (depth == 2)
                    {
                        if (curNum.Length > 0 && float.TryParse(curNum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                            nums.Add(v);
                        if (nums.Count >= 3)
                            target.Add(MayaToUnity(new Vector3(nums[0], nums[1], nums[2])));
                        curNum = "";
                    }
                    depth--;
                    if (depth == 0) break;
                }
                else if (depth == 2)
                {
                    if (c == ',')
                    {
                        if (curNum.Length > 0 && float.TryParse(curNum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                            nums.Add(v);
                        curNum = "";
                    }
                    else if (!char.IsWhiteSpace(c))
                    {
                        curNum += c;
                    }
                }
            }
        }

        public Vector3 MayaToUnity(Vector3 mayaPt)
        {
            Vector3 p = new Vector3(mayaPt.x * MayaXSign, mayaPt.y, mayaPt.z);
            return SnapToGround(p, 4f);
        }

        private void SetupDefaultCampusSpawn()
        {
            if (_stage13Centerline.Count >= 2)
            {
                Vector3 p0 = _stage13Centerline[0];
                Vector3 p1 = _stage13Centerline[1];
                Vector3 dir = (p1 - p0);
                dir.y = 0f;
                CampusForward = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.back;
                Vector3 right = Vector3.Cross(Vector3.up, CampusForward).normalized;
                CampusSpawnPos = SnapToGround(p0 + right * LeftLaneOffset, 4f);
            }
            else
            {
                CampusSpawnPos = MayaToUnity(new Vector3(-435f, 4.0f, 785f));
                CampusForward = Vector3.back;
            }
        }

        private List<Vector3> SourceLine(int route)
        {
            if (route == 1 && _stage4Centerline.Count >= 4) return _stage4Centerline;
            if (route != 2) return _stage13Centerline;
            var l = new List<Vector3>();
            foreach (var q in _stage13Centerline) { if (q.z < 543f) break; l.Add(q); }
            for (int i = 0; i < TohachiCourse.Length; i += 2) l.Add(SnapToGround(new Vector3(TohachiCourse[i], 5f, TohachiCourse[i + 1]), 4f));
            return l;
        }

        private static List<Vector3> Densify(List<Vector3> src, Func<Vector3, Vector3> snap)
        {
            var raw = new RoadPath(src);
            var dense = new List<Vector3>();
            for (float s = 0f; s < raw.Length; s += 4f) dense.Add(snap(raw.Sample(s, 0f, out _)));
            dense.Add(snap(src[src.Count - 1]));
            return dense;
        }

        /// <summary>
        /// The main roads, each from edge to edge of the map: Shin-Koganei Kaido, Koganei Kaido, Tohachi-doro and, in free roam,
        /// Renjaku-dori and the street north of the station. The surveyed course lines are continued with OpenStreetMap geometry.
        /// </summary>
        public RoadPath[] BuildRoadNetwork(bool all)
        {
            var ta = Resources.Load<TextAsset>("koganei_routes_mats");
            var shin = new List<Vector3>(); var kaido = new List<Vector3>(); var tohachi = new List<Vector3>();
            ParseSplineArray(ta.text, "shin_centerline_exact", shin);
            ParseSplineArray(ta.text, "kaido_centerline_exact", kaido);
            // The exact Kaido line ends early; the stage line carries on up the hill to the station
            if (_stage4Centerline.Count > 0)
            {
                float far = new RoadPath(kaido).Project(_stage4Centerline[_stage4Centerline.Count - 1], out float off);
                if (off > 12f)
                {
                    Vector3 end = kaido[kaido.Count - 1];
                    int from = 0; float best = float.MaxValue;
                    for (int i = 0; i < _stage4Centerline.Count; i++) { float d = (_stage4Centerline[i] - end).sqrMagnitude; if (d < best) { best = d; from = i; } }
                    for (int i = from + 1; i < _stage4Centerline.Count; i++) kaido.Add(_stage4Centerline[i]);
                }
            }
            for (int i = 0; i < TohachiRoad.Length; i += 2) tohachi.Add(new Vector3(TohachiRoad[i], 4.5f, TohachiRoad[i + 1]));

            var more = new Dictionary<string, List<Vector3>>();
            foreach (string line in Resources.Load<TextAsset>("koganei_main_roads").text.Split('\n'))
            {
                if (line.Length < 3 || line[0] != 'M') continue;
                string[] w = line.Trim().Split(' ');
                if (w[2] != "1") continue;
                var l = more[w[1]] = new List<Vector3>();
                for (int i = 6; i + 1 < w.Length; i += 2) l.Add(new Vector3(float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture), 5f, float.Parse(w[i + 1], System.Globalization.CultureInfo.InvariantCulture)));
            }
            List<Vector3> Join(List<Vector3> road, string before, string after)
            {
                var r = new List<Vector3>();
                Vector3 a = road[0], b = road[road.Count - 1], fa = (road[1] - a).normalized, fb = (b - road[road.Count - 2]).normalized;
                if (before != null) foreach (var q in more[before]) if (Vector3.Dot(q - a, fa) < -7f) r.Add(q);
                r.AddRange(road);
                if (after != null) foreach (var q in more[after]) if (Vector3.Dot(q - b, fb) > 7f) r.Add(q);
                return r;
            }
            Vector3 Snap(Vector3 q) { q.y = 60f; RoadY(q, 130f, out q.y); return q; }
            var net = new List<RoadPath> { new RoadPath(Densify(Join(shin, "0S", "0N"), Snap)), new RoadPath(Densify(Join(kaido, "1S", "1N"), Snap)), new RoadPath(Densify(Join(tohachi, "2W", null), Snap)) };
            if (all) { net.Add(new RoadPath(Densify(more["3"], Snap))); net.Add(new RoadPath(Densify(more["4"], Snap))); }
            return net.ToArray();
        }

        private static readonly RaycastHit[] RoadHits = new RaycastHit[32];

        /// <summary>Height of the surface a tyre stands on below this point: the highest paved surface, else the ground. Kerbs, hedges, bridges overhead and roofs never count.</summary>
        public bool RoadY(Vector3 from, float depth, out float y)
        {
            int n = Physics.RaycastNonAlloc(from, Vector3.down, RoadHits, depth, groundLayerMask, QueryTriggerInteraction.Ignore);
            float road = float.MinValue, ground = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = RoadHits[i].collider;
                if (!_surfaceCache.TryGetValue(c, out RoadSurfaceKind k)) _surfaceCache[c] = k = Classify(c.name);
                if (k == RoadSurfaceKind.OffRoad) { if (c.name.StartsWith("Terrain")) ground = Mathf.Max(ground, RoadHits[i].point.y); }
                else if (k == RoadSurfaceKind.Sidewalk) ground = Mathf.Max(ground, RoadHits[i].point.y);
                else road = Mathf.Max(road, RoadHits[i].point.y);
            }
            y = road > -900f ? road : ground > -900f ? ground : from.y - Mathf.Min(depth * 0.5f, 3f);
            return road > -900f;
        }

        /// <summary>What lies on top here (raised pavement wins over the asphalt beneath it).</summary>
        public RoadSurfaceKind SurfaceAt(Vector3 from)
        {
            int n = Physics.RaycastNonAlloc(from, Vector3.down, RoadHits, 8f, groundLayerMask, QueryTriggerInteraction.Ignore);
            RoadSurfaceKind best = RoadSurfaceKind.OffRoad; float y = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = RoadHits[i].collider;
                if (!_surfaceCache.TryGetValue(c, out RoadSurfaceKind k)) _surfaceCache[c] = k = Classify(c.name);
                if (k == RoadSurfaceKind.OffRoad && !c.name.StartsWith("Terrain") || RoadHits[i].point.y <= y) continue;
                y = RoadHits[i].point.y; best = k;
            }
            return best;
        }

        public void BuildStageRoute(StageDef stage)
        {
            _courses.Clear();
            _courses.Add(new Course());
            Bound = 0;
            BuildCourse(stage.route, stage.targetLandmarkName);
        }

        /// <summary>All three courses at once for free roam (0 = Shin-Koganei to the burger shop, 1 = Kaido to the station, 2 = Tohachi to the 7-Eleven).</summary>
        public void BuildFreeRoam()
        {
            _courses.Clear();
            for (int r = 0; r < 3; r++)
            {
                _courses.Add(new Course());
                Bound = r;
                BuildCourse(r, "");
            }
            Bound = 0;
        }

        private void BuildCourse(int route, string landmark)
        {
            List<Vector3> source = SourceLine(route);

            // Stop smoothly right next to the destination landmark along the real road centerline!
            Vector3 landmarkPos = GetLandmarkPosition(landmark,
                source.Count > 0 ? source[source.Count - 1] : CampusSpawnPos);

            // Project the landmark onto the centreline so the goal stands exactly beside it, not at the nearest vertex
            int endSeg = source.Count - 2;
            Vector3 endPt = source[source.Count - 1];
            float bestD = float.MaxValue;
            for (int i = 1; i < source.Count - 1; i++)
            {
                Vector3 ab = source[i + 1] - source[i]; ab.y = 0f;
                Vector3 ap = landmarkPos - source[i]; ap.y = 0f;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
                float d = (ap - ab * t).sqrMagnitude;
                if (d < bestD) { bestD = d; endSeg = i; endPt = Vector3.Lerp(source[i], source[i + 1], t); }
            }
            for (int i = 0; i <= endSeg; i++) _activeCenterline.Add(SnapToGround(source[i], 4f));
            endPt = SnapToGround(endPt, 4f);
            if ((endPt - _activeCenterline[_activeCenterline.Count - 1]).magnitude > 0.5f) _activeCenterline.Add(endPt);

            // Compute cumulative arc length
            float totalLen = 0f;
            _cumLengths.Add(0f);
            for (int i = 1; i < _activeCenterline.Count; i++)
            {
                totalLen += Vector2.Distance(
                    new Vector2(_activeCenterline[i - 1].x, _activeCenterline[i - 1].z),
                    new Vector2(_activeCenterline[i].x, _activeCenterline[i].z));
                _cumLengths.Add(totalLen);
            }
            ActiveRouteLength = Mathf.Max(1f, totalLen);
            if (route == 2)
                for (int i = 0; i < _activeCenterline.Count; i++)
                    if (_activeCenterline[i].x > 396f && _activeCenterline[i].z < 530f) { C.dividedFrom = _cumLengths[i]; break; }

            // Set exact Goal position on the LEFT riding lane at the end of the route
            if (_activeCenterline.Count >= 2)
            {
                Vector3 g0 = _activeCenterline[_activeCenterline.Count - 2];
                Vector3 g1 = _activeCenterline[_activeCenterline.Count - 1];
                Vector3 gFwd = g1 - g0;
                gFwd.y = 0f;
                ActiveGoalForward = gFwd.sqrMagnitude > 0.01f ? gFwd.normalized : Vector3.back;
                Vector3 gRight = Vector3.Cross(Vector3.up, ActiveGoalForward).normalized;
                ActiveGoalPosition = SnapToGround(g1 + gRight * LeftLaneOffset, 4f);

                // Spawn on the LEFT riding lane at point 0 facing along the exact road!
                Vector3 sDir = _activeCenterline[1] - _activeCenterline[0];
                sDir.y = 0f;
                CampusForward = sDir.sqrMagnitude > 0.01f ? sDir.normalized : Vector3.back;
                Vector3 sRight = Vector3.Cross(Vector3.up, CampusForward).normalized;
                CampusSpawnPos = SnapToGround(_activeCenterline[0] + sRight * LeftLaneOffset, 4f);
            }
        }

        public Vector3 GetLandmarkPosition(string landmarkName, Vector3 fallback)
        {
            if (!string.IsNullOrEmpty(landmarkName) && _landmarkCenters.TryGetValue(landmarkName, out Vector3 pos))
                return SnapToGround(pos, 35f);
            return fallback;
        }

        /// <summary>
        /// Projects player position onto the exact road CENTERLINE.
        /// signedLateral = 0 on the white center divider line.
        /// signedLateral < 0 = LEFT half of the road (Legal Bike Lane ~ -3.4m to -6.0m).
        /// signedLateral > 0 = RIGHT half of the road (Oncoming traffic / Wrong Side!).
        /// </summary>
        public void EvaluateRoadPosition(Vector3 worldPos, out float signedLateral, out float progress01, out float distAlongRoute, out Vector3 closestCenter, out Vector3 roadForward)
        {
            signedLateral = LeftLaneOffset;
            progress01 = 0f;
            distAlongRoute = 0f;
            closestCenter = worldPos;
            roadForward = CampusForward;

            if (_activeCenterline.Count < 2) return;

            float bestDistSq = float.MaxValue;
            int bestSeg = 0;
            float bestT = 0f;

            for (int i = 0; i < _activeCenterline.Count - 1; i++)
            {
                Vector3 a = _activeCenterline[i];
                Vector3 b = _activeCenterline[i + 1];
                Vector3 ab = b - a;
                ab.y = 0f;
                float lenSq = ab.sqrMagnitude;
                if (lenSq < 0.001f) continue;

                Vector3 ap = worldPos - a;
                ap.y = 0f;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / lenSq);
                Vector3 proj = a + ab * t;
                Vector3 diff = worldPos - proj;
                diff.y = 0f;
                float dSq = diff.sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestSeg = i;
                    bestT = t;
                    closestCenter = Vector3.Lerp(a, b, t);
                    roadForward = ab.normalized;
                }
            }

            Vector3 right = Vector3.Cross(Vector3.up, roadForward).normalized;
            Vector3 offset = worldPos - closestCenter;
            offset.y = 0f;
            signedLateral = Vector3.Dot(offset, right);

            float segLen = _cumLengths[bestSeg + 1] - _cumLengths[bestSeg];
            distAlongRoute = _cumLengths[bestSeg] + segLen * bestT;
            progress01 = Mathf.Clamp01(distAlongRoute / ActiveRouteLength);
        }

        /// <summary>
        /// Samples a point along the route by distance (meters from start) with optional lateral offset from centerline.
        /// </summary>
        public Vector3 SampleRouteByDistance(float distanceMeters, float lateralOffset, out Vector3 forward)
        {
            forward = CampusForward;
            if (_activeCenterline.Count == 0) return CampusSpawnPos;
            if (_activeCenterline.Count == 1) return _activeCenterline[0];

            float d = Mathf.Clamp(distanceMeters, 0f, ActiveRouteLength);
            int idx = 0;
            for (int i = 0; i < _cumLengths.Count - 1; i++)
            {
                if (d <= _cumLengths[i + 1]) { idx = i; break; }
                idx = i;
            }

            float segLen = Mathf.Max(0.01f, _cumLengths[idx + 1] - _cumLengths[idx]);
            float t = Mathf.Clamp01((d - _cumLengths[idx]) / segLen);
            Vector3 a = _activeCenterline[idx];
            Vector3 b = _activeCenterline[idx + 1];
            Vector3 dir = b - a;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) forward = dir.normalized;

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 pt = Vector3.Lerp(a, b, t) + right * lateralOffset;
            return SnapToGround(pt, 3f);
        }

        /// <summary>Point on the road plus a rotation that follows the hill (forward = along the road, up = road normal).</summary>
        public Vector3 SampleSlope(float s, float lateral, out Quaternion rotation)
        {
            Vector3 p = SampleRouteByDistance(s, lateral, out Vector3 flat);
            Vector3 a = SampleRouteByDistance(s - 0.9f, lateral, out _), b = SampleRouteByDistance(s + 0.9f, lateral, out _);
            Vector3 f = b - a;
            if (f.sqrMagnitude < 0.5f || Mathf.Abs(f.y) > f.magnitude * 0.35f) f = flat; // kerb edge or route end
            rotation = Quaternion.LookRotation(f.normalized, Vector3.Cross(f, Vector3.Cross(Vector3.up, flat)).normalized);
            return p;
        }


        /// <summary>Distance from the centreline to where the pavement starts (5.6 m on Kaido, 6.2 m beside the blue lane).</summary>
        public float SidewalkEdge(float s, float side)
        {
            int key = Mathf.RoundToInt(s / 3f) * 2 + (side > 0f ? 1 : 0);
            if (C.edges.TryGetValue(key, out float e)) return e;
            e = 5.7f;
            for (float l = 5.0f; l < 7.2f; l += 0.1f)
            {
                Vector3 p = SampleRouteByDistance(s, l * Mathf.Sign(side), out _);
                if (!Physics.Raycast(p + Vector3.up * 0.9f, Vector3.down, out RaycastHit h, 3f, groundLayerMask) || Classify(h.collider.name) != RoadSurfaceKind.Sidewalk) continue;
                e = l;
                break;
            }
            C.edges[key] = e;
            return e;
        }

        /// <summary>
        /// Convenience: samples along the active route centerline at fraction t01 (0..1).
        /// </summary>
        public Vector3 SampleSpineAt(float t01, out Vector3 forward, float lateralOffset = 0f)
        {
            return SampleRouteByDistance(Mathf.Clamp01(t01) * ActiveRouteLength, lateralOffset, out forward);
        }

        /// <summary>
        /// Physical downward raycast against the actual imported Koganei road meshes!
        /// Guarantees 0 false sidewalk penalties when riding on asphalt or the blue bike lane.
        /// </summary>
        public RoadSurfaceKind DetectSurfaceUnderTires(Vector3 worldPos)
        {
            int count = Physics.RaycastNonAlloc(worldPos + Vector3.up * 1.2f, Vector3.down, _surfaceHits, 6f, groundLayerMask, QueryTriggerInteraction.Ignore);
            RoadSurfaceKind best = RoadSurfaceKind.OffRoad;
            // Enum order is priority: sidewalk meshes extend slightly beneath road edges
            for (int i = 0; i < count; i++)
            {
                Collider c = _surfaceHits[i].collider;
                if (!_surfaceCache.TryGetValue(c, out RoadSurfaceKind k)) _surfaceCache[c] = k = Classify(c.gameObject.name);
                if (k < best) best = k;
            }
            return best;
        }

        private readonly RaycastHit[] _surfaceHits = new RaycastHit[16];
        private readonly Dictionary<Collider, RoadSurfaceKind> _surfaceCache = new Dictionary<Collider, RoadSurfaceKind>();

        private static RoadSurfaceKind Classify(string n)
        {
            bool Has(string k) => n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("Sign") || Has("Building") || Has("Pole")) return RoadSurfaceKind.OffRoad;
            if (Has("ShopLot")) return RoadSurfaceKind.Lot;
            if (Has("BikeLane")) return RoadSurfaceKind.BikeLane;
            if (Has("Junction")) return RoadSurfaceKind.Junction;
            if (Has("Sidewalk")) return RoadSurfaceKind.Sidewalk;
            if (Has("Road") || Has("Kaido_Main") || Has("Streets")) return RoadSurfaceKind.Road;
            return RoadSurfaceKind.OffRoad;
        }

        public Vector3 SnapToGround(Vector3 pos, float rayHeight = 3f)
        {
            Vector3 origin = new Vector3(pos.x, pos.y + rayHeight, pos.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayHeight + 40f, groundLayerMask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return pos;
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform res = FindChildRecursive(parent.GetChild(i), name);
                if (res != null) return res;
            }
            return null;
        }

        private static Bounds GetCombinedBounds(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(t.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
