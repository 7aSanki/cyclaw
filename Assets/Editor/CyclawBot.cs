using System.Text;
using UnityEditor;
using UnityEngine;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Play-test robot: rides a stage through the same input path as a player and records what happened.
    /// "Lawful" proves every stage can be cleared without a ticket; "Reckless" proves the rules bite.
    /// </summary>
    public static class CyclawBot
    {
        public static bool Lawful = true;
        public static string Report => _log.ToString();
        public static bool Running { get; private set; }
        private static readonly StringBuilder _log = new StringBuilder();
        private static int _seenViolations;
        private static GameState _last;
        private static float _stuck, _look;

        [MenuItem("Cyclaw/Play-test Robot/Ride lawfully")] private static void A() => Go(CyclawGameManager.Instance != null ? CyclawGameManager.Instance.CurrentStageIndex : 0, true);
        [MenuItem("Cyclaw/Play-test Robot/Ride recklessly")] private static void B() => Go(CyclawGameManager.Instance != null ? CyclawGameManager.Instance.CurrentStageIndex : 0, false);

        public static void Go(int stage, bool lawful)
        {
            if (!Application.isPlaying) { Debug.LogWarning("Enter Play mode first."); return; }
            Lawful = lawful;
            _clips.Clear(); _log.Clear(); _seenViolations = 0; _stuck = 0f;
            CyclawGameManager.Instance.StartStage(stage);
            _last = GameState.Playing;
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void Stop()
        {
            EditorApplication.update -= Tick;
            Running = false;
            if (Application.isPlaying && CyclawGameManager.Instance != null) CyclawGameManager.Instance.player.SetDebugInput(false);
        }

        /// <summary>Every place where a person, cat or car touched something solid: "who in what" -> first spot and frame count.</summary>
        public static string ClipReport()
        {
            var sb = new StringBuilder($"{_clips.Count} clipping spots\n");
            foreach (var kv in _clips) sb.AppendLine($"{kv.Key}: frames={kv.Value.n} at s={kv.Value.s:0} pos={kv.Value.p:0.0}");
            return sb.ToString();
        }
        private static readonly System.Collections.Generic.Dictionary<string, (int n, float s, Vector3 p)> _clips = new System.Collections.Generic.Dictionary<string, (int, float, Vector3)>();
        private static readonly Collider[] _buf = new Collider[8];

        private static void Audit(CyclawGameManager gm)
        {
            void Note(Component who, int n)
            {
                for (int i = 0; i < n; i++)
                {
                    string k = $"{who.GetType().Name}#{who.GetHashCode()} in {_buf[i].name}";
                    _clips.TryGetValue(k, out var v);
                    _clips[k] = v.n == 0 ? (1, gm.PlayerS, who.transform.position) : (v.n + 1, v.s, v.p);
                }
            }
            foreach (var c in Object.FindObjectsByType<CityPerson>())
            {
                if ((c.transform.position - gm.player.transform.position).sqrMagnitude > 70f * 70f) continue;
                Vector3 q = c.transform.position;
                Note(c, Physics.OverlapCapsuleNonAlloc(q + Vector3.up * 0.45f, q + Vector3.up * 1.0f, 0.13f, _buf, CyclawLayers.WorldMask));
            }
            foreach (var c in Object.FindObjectsByType<KoganeiCatHazard>())
                Note(c, Physics.OverlapSphereNonAlloc(c.transform.position + Vector3.up * 0.4f, 0.12f, _buf, CyclawLayers.WorldMask));
            foreach (var c in Object.FindObjectsByType<TrafficCar>())
                if (c.Kind <= CarKind.Garbage && (c.transform.position - gm.player.transform.position).sqrMagnitude < 90f * 90f)
                    Note(c, Physics.OverlapBoxNonAlloc(c.transform.position + c.transform.up * 1.0f, new Vector3(0.75f, 0.35f, 1.6f), _buf, c.transform.rotation, CyclawLayers.WorldMask));
        }

        private static void Tick()
        {
            var gm = CyclawGameManager.Instance;
            if (!Application.isPlaying || gm == null) { Stop(); return; }
            var p = gm.player;
            if (gm.State == GameState.Playing) Audit(gm);
            while (_seenViolations < gm.RunViolations.Count)
            {
                var v = gm.RunViolations[_seenViolations++];
                _log.AppendLine($"t={v.timestamp:0.0} s={gm.PlayerS:0} lat={gm.PlayerLateral:0.0} v={p.CurrentSpeed:0.0} VIOLATION {v.def.type} +{v.points}");
            }
            if (gm.State != _last)
            {
                _last = gm.State;
                _log.AppendLine($"t={gm.StageElapsed:0.0} s={gm.PlayerS:0} STATE {gm.State} rank={gm.ClearRank} pts={gm.ViolationPoints} combo={gm.BestCombo} sp={gm.RunSafePointsEarned}");
            }
            if (gm.State == GameState.Paused) return;
            if (gm.State != GameState.Playing) { Stop(); return; }
            if (p.IsCrashed || gm.CountdownLeft > 0f) { _stuck = 0f; return; }
            if (gm.CurrentStage.isNightMode && Lawful && !p.IsHeadlightOn) p.SetHeadlight(true);

            // Steering: pure pursuit on the riding line, moved right around road works
            float look = 4f + p.CurrentSpeed * 0.9f, lane = KoganeiMapAnchor.LeftLaneOffset;
            if (Lawful)
                {
                foreach (var c in Object.FindObjectsByType<RoadWorksZone>()) if (gm.PlayerS > c.S - 12f && gm.PlayerS < c.S + 17f) lane = -1.4f;
                foreach (var c in Object.FindObjectsByType<TrafficCar>()) if (c.IsEmergency) lane = -4.6f;
            }
            Vector3 target = gm.mapAnchor.SampleRouteByDistance(gm.PlayerS + look, lane, out _);
            float ang = Vector3.SignedAngle(p.transform.forward, Vector3.ProjectOnPlane(target - p.transform.position, Vector3.up), Vector3.up);
            float steer = Mathf.Clamp(ang / 16f, -1f, 1f);
            if (Mathf.Abs(ang) < 1.5f) steer = 0f;

            float throttle = 1f;
            if (Lawful)
            {
                float front = gm.PlayerS + 0.95f, gap = 999f;
                foreach (var s in Object.FindObjectsByType<TrafficSignalZone>())
                {
                    float d = s.S - front;
                    if (d > -0.2f && (s.Color == SignalColor.Red || (s.Color == SignalColor.Yellow && d > p.CurrentSpeed * p.CurrentSpeed / 10f))) gap = Mathf.Min(gap, d);
                }
                foreach (var j in gm.Junctions) { float d = j.RedAhead(p.transform.position + p.transform.forward * 0.95f, p.transform.forward); if (d > 1f || p.CurrentSpeed < 2f) gap = Mathf.Min(gap, d); }
                foreach (var z in Object.FindObjectsByType<CrosswalkZone>())
                {
                    float d = z.S - 3.2f - front;
                    if (d > -0.5f && (z.Occupied || (z.Released && d < 9f && !Passed(z)))) gap = Mathf.Min(gap, d);
                }
                foreach (var z in Object.FindObjectsByType<StopSignZone>())
                {
                    float d = z.S - front;
                    if (d > -0.4f && !_cleared.Contains(z))
                    {
                        gap = Mathf.Min(gap, d);
                        if (p.CurrentSpeed < 0.1f && d < 3.5f)
                        {
                            _look += Time.deltaTime;
                            if (_look > 0.4f && !p.IsLookingAround && Time.time - p.LastLookCheckTime > 3f) p.TriggerSafetyLook();
                            if (_look > BicycleController.LookSeconds + 1.2f) { _cleared.Add(z); _look = 0f; }
                        }
                    }
                }
                foreach (var c in Object.FindObjectsByType<KoganeiCatHazard>())
                {
                    float lat = Vector3.Dot(c.transform.position - p.transform.position, p.transform.right), d = c.S - front;
                    if (d > 0f && d < 20f && lat > -2.6f && lat < 1.4f) gap = Mathf.Min(gap, d - 2f);
                }
                foreach (var w in Object.FindObjectsByType<RoadWorksZone>()) { float d = w.S - 8f - front; if (d > -0.5f && d < 30f && w.Holds(true)) gap = Mathf.Min(gap, d); }
                foreach (var c in Object.FindObjectsByType<TrafficCar>())
                {
                    Vector3 q = p.transform.InverseTransformPoint(c.transform.position);
                    if (c.Hold && q.z > 0f && q.z < 40f && Mathf.Abs(q.x) < 4f) gap = Mathf.Min(gap, q.z - c.Half - 3.5f);
                    if (!c.Hold && q.z > 0f && q.z < 30f && Mathf.Abs(q.x) < 1.5f) gap = Mathf.Min(gap, q.z - c.Half - 1.6f + Mathf.Max(0f, Vector3.Dot(c.Velocity, p.transform.forward)) * 0.8f);
                    if (c.IsEmergency && c.StandingFor < 6f && q.z < 4f && q.z > -80f && gm.PlayerLateral < -3.9f) gap = Mathf.Min(gap, 0f);
                }
                foreach (var k in Object.FindObjectsByType<BallKid>())
                {
                    float lat = Vector3.Dot(k.transform.position - p.transform.position, p.transform.right), d = k.zone.S - front;
                    if (d > 0f && d < 22f && lat > -1.7f && lat < 2.2f) gap = Mathf.Min(gap, d - 3f);
                }
                float safe = Mathf.Sqrt(Mathf.Max(0f, 2f * 3.2f * (gap - 0.9f)));
                throttle = p.CurrentSpeed > safe + 0.3f ? -1f : p.CurrentSpeed < safe - 0.2f ? 1f : 0f;
                if (Mathf.Abs(gm.navGuide.TurnAngle) > 25f && p.CurrentSpeed > 6.5f) throttle = -0.6f;
                if (gap < 0.9f) throttle = p.CurrentSpeed > 0.05f ? -1f : 0f;
            }
            p.SetDebugInput(true, throttle, steer);

            _stuck = p.CurrentSpeed < 0.3f ? _stuck + Time.deltaTime : 0f;
            if (_stuck > 22f) { _log.AppendLine($"STUCK s={gm.PlayerS:0} lat={gm.PlayerLateral:0.0} alert={gm.ActiveAheadAlert}"); _stuck = 0f; }
        }

        private static readonly System.Collections.Generic.HashSet<StopSignZone> _cleared = new System.Collections.Generic.HashSet<StopSignZone>();
        private static bool Passed(CrosswalkZone z) => _seen.TryGetValue(z, out float t) ? Time.time - t > 1.6f : (_seen[z] = Time.time) < 0f;
        private static readonly System.Collections.Generic.Dictionary<CrosswalkZone, float> _seen = new System.Collections.Generic.Dictionary<CrosswalkZone, float>();
    }
}
