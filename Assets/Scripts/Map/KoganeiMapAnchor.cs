using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    public enum RoadSurfaceKind
    {
        BikeLane,
        Junction,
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

        // Active stage centerline (white divider line down the middle of the real asphalt road)
        private readonly List<Vector3> _activeCenterline = new List<Vector3>();
        // Cumulative arc lengths along _activeCenterline for smooth distance-based lookahead
        private readonly List<float> _cumLengths = new List<float>();

        public IReadOnlyList<Vector3> ActiveStageSpine => _activeCenterline;
        public float ActiveRouteLength { get; private set; }
        /// <summary>Whole road for AI cars; path distance = route distance + TrafficPathOffset.</summary>
        public RoadPath TrafficPath { get; private set; }
        public float TrafficPathOffset { get; private set; }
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

        public void BuildStageRoute(StageDef stage)
        {
            _activeCenterline.Clear();
            _cumLengths.Clear();

            List<Vector3> source = (stage.index == 3 && _stage4Centerline.Count >= 4) ? _stage4Centerline : _stage13Centerline;

            // Stop smoothly right next to the destination landmark along the real road centerline!
            Vector3 landmarkPos = GetLandmarkPosition(stage.targetLandmarkName,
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

            // Traffic keeps driving beyond both ends of the player's course
            var full = new List<Vector3>();
            foreach (var m in new[] { new Vector3(-498.35f, 3.87f, 895.37f), new Vector3(-478.82f, 3.87f, 863.24f), new Vector3(-459.59f, 3.83f, 831.49f), new Vector3(-447.11f, 3.79f, 810.98f) })
                full.Add(MayaToUnity(m));
            float pre = 0f;
            full.Add(source[0]);
            for (int i = 1; i < full.Count; i++) pre += Vector2.Distance(new Vector2(full[i].x, full[i].z), new Vector2(full[i - 1].x, full[i - 1].z));
            for (int i = 1; i < source.Count; i++) full.Add(source[i]);
            // The Maya centreline has few vertices on the station hill; re-sample it on the real asphalt every 4 m
            var raw = new RoadPath(full);
            var dense = new List<Vector3>();
            for (float s = 0f; s < raw.Length; s += 4f) dense.Add(SnapToGround(raw.Sample(s, 0f, out _), 4f));
            dense.Add(SnapToGround(full[full.Count - 1], 4f));
            TrafficPath = new RoadPath(dense);
            _edges.Clear();
            TrafficPathOffset = pre;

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

        private readonly Dictionary<int, float> _edges = new Dictionary<int, float>();

        /// <summary>Distance from the centreline to where the pavement starts (5.6 m on Kaido, 6.2 m beside the blue lane).</summary>
        public float SidewalkEdge(float s, float side)
        {
            int key = Mathf.RoundToInt(s / 3f) * 2 + (side > 0f ? 1 : 0);
            if (_edges.TryGetValue(key, out float e)) return e;
            e = 5.7f;
            for (float l = 5.0f; l < 7.2f; l += 0.1f)
            {
                Vector3 p = SampleRouteByDistance(s, l * Mathf.Sign(side), out _);
                if (!Physics.Raycast(p + Vector3.up * 0.9f, Vector3.down, out RaycastHit h, 3f, groundLayerMask) || Classify(h.collider.name) != RoadSurfaceKind.Sidewalk) continue;
                e = l;
                break;
            }
            _edges[key] = e;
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
