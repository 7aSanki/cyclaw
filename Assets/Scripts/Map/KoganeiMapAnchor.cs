using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    [Serializable]
    public class KoganeiRouteJson
    {
        public float[][] guide_spine;
        public float[][] kaido_spine;
    }

    /// <summary>
    /// Anchors gameplay routes, spawn points, landmarks, and Keep-Left / Sidewalk lane detection
    /// directly onto the real imported KoganeiMap Maya geometry.
    /// </summary>
    public class KoganeiMapAnchor : MonoBehaviour
    {
        public Transform mapRoot;
        public LayerMask groundLayerMask = ~0;

        // Discovered world positions on the imported map
        public Vector3 CampusSpawnPos { get; private set; }
        public Vector3 CampusForward { get; private set; } = Vector3.back;
        public float MayaXSign { get; private set; } = -1f;

        private readonly Dictionary<string, Vector3> _landmarkCenters = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Vector3> _stage1To3Spine = new List<Vector3>();
        private readonly List<Vector3> _stationSpine = new List<Vector3>();

        private readonly List<Vector3> _activeStageSpine = new List<Vector3>();
        public IReadOnlyList<Vector3> ActiveStageSpine => _activeStageSpine;
        public Vector3 ActiveGoalPosition { get; private set; }

        public void Initialize(Transform root)
        {
            mapRoot = root;
            _landmarkCenters.Clear();
            _stage1To3Spine.Clear();
            _stationSpine.Clear();

            if (mapRoot != null)
            {
                CacheLandmarks(mapRoot);
                DetectMayaXSign();
            }

            LoadSpinesFromResources();
            SetupCampusSpawn();
        }

        private void CacheLandmarks(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                string n = r.gameObject.name;
                if (n.StartsWith("STAGE1_") || n.StartsWith("Campus_") || n.StartsWith("Station_") ||
                    n.StartsWith("Junction_") || n.Contains("Marugen") || n.Contains("FamilyMart") ||
                    n.Contains("McDonalds") || n.Contains("7Eleven") || n.Contains("Anytime") ||
                    n.Contains("Stage1_Navigation") || n.Contains("RedPillarCanopy"))
                {
                    if (!_landmarkCenters.ContainsKey(n))
                        _landmarkCenters[n] = r.bounds.center;
                }
            }

            // Also record top-level transform groups using combined bounds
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
            // In koganei.mb (Maya), Campus_MainBuilding center X is -381.0.
            // In Unity FBX import, X is typically mirrored to +381.0 (MayaXSign = -1).
            if (_landmarkCenters.TryGetValue("Campus_MainBuilding", out Vector3 campus))
            {
                MayaXSign = campus.x >= 0f ? -1f : 1f;
            }
            else
            {
                MayaXSign = -1f;
            }
        }

        private void LoadSpinesFromResources()
        {
            TextAsset ta = Resources.Load<TextAsset>("koganei_routes_mats");
            if (ta != null)
            {
                ParseSpineArray(ta.text, "guide_spine", _stage1To3Spine);
                ParseSpineArray(ta.text, "kaido_spine", _stationSpine);
            }

            // Fallback hardcoded Koganei Route 248 spine (in Maya coords converted via MayaXSign)
            if (_stage1To3Spine.Count < 4)
            {
                Vector3[] fallbackMaya =
                {
                    new Vector3(-420f, 4.2f, 750f),
                    new Vector3(-375f, 4.2f, 650f),
                    new Vector3(-385f, 4.3f, 500f),
                    new Vector3(-395f, 4.4f, 450f),
                    new Vector3(-406f, 4.6f, 320f),
                    new Vector3(-402f, 4.8f, 200f),
                    new Vector3(-408f, 4.9f, 70f),
                    new Vector3(-412f, 5.0f, -55f)
                };
                foreach (var p in fallbackMaya)
                    _stage1To3Spine.Add(MayaToUnity(p));
            }
        }

        private void ParseSpineArray(string json, string key, List<Vector3> target)
        {
            int keyIdx = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (keyIdx < 0) return;
            int arrStart = json.IndexOf('[', keyIdx);
            if (arrStart < 0) return;

            int depth = 0;
            int i = arrStart;
            List<float> nums = new List<float>(3);
            string curNum = "";

            for (; i < json.Length; i++)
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
            return SnapToGround(p, 25f);
        }

        private void SetupCampusSpawn()
        {
            // Spawn right on the Stage 1 road outside Tokyo Kogakuin Campus gate!
            if (_stage1To3Spine.Count >= 2)
            {
                Vector3 p0 = _stage1To3Spine[0];
                Vector3 p1 = _stage1To3Spine[1];
                Vector3 dir = (p1 - p0);
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) dir.Normalize();
                else dir = Vector3.back;

                // Stage1_Navigation_Guide_Line_850m already runs right along the blue bike lane!
                CampusForward = dir;
                CampusSpawnPos = SnapToGround(p0, 25f);
            }
            else
            {
                CampusSpawnPos = MayaToUnity(new Vector3(-415f, 4.5f, 745f));
                CampusForward = Vector3.back;
            }
        }

        public void BuildStageRoute(StageDef stage)
        {
            _activeStageSpine.Clear();
            Vector3 goalPos = GetLandmarkPosition(stage.targetLandmarkName,
                stage.index == 3 ? MayaToUnity(new Vector3(368f, 22f, -737f)) : MayaToUnity(new Vector3(-412f, 5f, -55f)));

            if (stage.index <= 2)
            {
                // Stage 1 (Marugen Z~473), Stage 2 (FamilyMart Z~200), Stage 3 (McDonald's Z~-55)
                float stopZ = goalPos.z;
                for (int i = 0; i < _stage1To3Spine.Count; i++)
                {
                    Vector3 pt = SnapToGround(_stage1To3Spine[i], 25f);
                    _activeStageSpine.Add(pt);
                    if (pt.z <= stopZ + 12f)
                        break;
                }
                // Snap goal onto the road edge right in front of the landmark!
                Vector3 last = _activeStageSpine.Count > 0 ? _activeStageSpine[_activeStageSpine.Count - 1] : goalPos;
                Vector3 roadGoal = SnapToGround(new Vector3(last.x, last.y + 5f, stopZ), 25f);
                if (Vector3.Distance(last, roadGoal) > 8f)
                    _activeStageSpine.Add(roadGoal);
                ActiveGoalPosition = roadGoal;
            }
            else
            {
                // Stage 4: Campus -> Koganei Kaido -> Musashi-Koganei Station South Rotary!
                // Start along Stage 1 first two points, then merge smoothly onto Koganei Kaido spine up to Station!
                if (_stage1To3Spine.Count > 0)
                    _activeStageSpine.Add(SnapToGround(_stage1To3Spine[0], 25f));

                if (_stationSpine.Count >= 4)
                {
                    // Find closest starting point near campus Z~760
                    for (int i = 0; i < _stationSpine.Count; i++)
                    {
                        Vector3 pt = _stationSpine[i];
                        if (pt.z <= 780f && pt.z >= goalPos.z - 5f)
                        {
                            _activeStageSpine.Add(SnapToGround(pt, 35f));
                        }
                    }
                }
                Vector3 stationGoal = SnapToGround(goalPos, 35f);
                _activeStageSpine.Add(stationGoal);
                ActiveGoalPosition = stationGoal;
            }

            // Update spawn direction based on the actual first segment of this stage
            if (_activeStageSpine.Count >= 2)
            {
                Vector3 dir = _activeStageSpine[1] - _activeStageSpine[0];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    CampusForward = dir.normalized;
                    // For Stage 1-3, guide_spine already lies on the blue left bike lane!
                    // For Stage 4 (kaido_spine centerline), offset slightly left into the left lane.
                    Vector3 right = Vector3.Cross(Vector3.up, CampusForward).normalized;
                    float lateralOffset = (stage.index == 3) ? -2.4f : 0.4f;
                    CampusSpawnPos = SnapToGround(_activeStageSpine[0] + right * lateralOffset, 25f);
                }
            }
        }

        public Vector3 GetLandmarkPosition(string landmarkName, Vector3 fallback)
        {
            if (!string.IsNullOrEmpty(landmarkName) && _landmarkCenters.TryGetValue(landmarkName, out Vector3 pos))
                return SnapToGround(pos, 35f);
            return fallback;
        }

        /// <summary>
        /// Projects player world position onto the active road spine.
        /// signedLateral > 0 means RIGHT side of travel direction (Wrong-Side in Japan!).
        /// signedLateral < 0 means LEFT side (Legal bike lane; too far left < -5.8m = Sidewalk!).
        /// </summary>
        public void EvaluateRoadPosition(Vector3 worldPos, out float signedLateral, out float progress01, out Vector3 closestPoint, out Vector3 roadForward)
        {
            signedLateral = 0f;
            progress01 = 0f;
            closestPoint = worldPos;
            roadForward = CampusForward;

            if (_activeStageSpine.Count < 2) return;

            float bestDistSq = float.MaxValue;
            int bestSeg = 0;
            float bestT = 0f;

            for (int i = 0; i < _activeStageSpine.Count - 1; i++)
            {
                Vector3 a = _activeStageSpine[i];
                Vector3 b = _activeStageSpine[i + 1];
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
                    closestPoint = Vector3.Lerp(a, b, t);
                    roadForward = ab.normalized;
                }
            }

            Vector3 right = Vector3.Cross(Vector3.up, roadForward).normalized;
            Vector3 offset = worldPos - closestPoint;
            offset.y = 0f;
            signedLateral = Vector3.Dot(offset, right);
            progress01 = Mathf.Clamp01((bestSeg + bestT) / Mathf.Max(1, _activeStageSpine.Count - 1));
        }

        public Vector3 SampleSpineAt(float t01, out Vector3 forward)
        {
            forward = CampusForward;
            if (_activeStageSpine.Count == 0) return CampusSpawnPos;
            if (_activeStageSpine.Count == 1) return _activeStageSpine[0];

            float f = Mathf.Clamp01(t01) * (_activeStageSpine.Count - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(f), _activeStageSpine.Count - 2);
            float frac = f - idx;
            Vector3 a = _activeStageSpine[idx];
            Vector3 b = _activeStageSpine[idx + 1];
            Vector3 dir = b - a;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) forward = dir.normalized;
            return SnapToGround(Vector3.Lerp(a, b, frac), 25f);
        }

        public Vector3 SnapToGround(Vector3 pos, float rayHeight = 15f)
        {
            Vector3 origin = new Vector3(pos.x, pos.y + rayHeight, pos.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayHeight + 40f, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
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
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
