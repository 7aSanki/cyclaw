using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Cyclaw.EditorTools
{
    /// <summary>Free-roam half of the play-test robot: rides from back street to back street and audits everything that moves nearby.</summary>
    public static class CyclawRoamBot
    {
        private static KoganeiTown.Street _st;
        private static float _along, _dir = 1f, _ride, _stuck;
        private static int _falls, _streets, _seen, _frames;
        private static readonly StringBuilder _log = new StringBuilder();
        private static readonly HashSet<KoganeiTown.Street> _been = new HashSet<KoganeiTown.Street>();
        private static readonly Dictionary<string, (int n, Vector3 p)> _clips = new Dictionary<string, (int, Vector3)>();
        private static readonly Collider[] _buf = new Collider[8];

        [MenuItem("Cyclaw/Play-test Robot/Roam the town")] private static void Menu() => Go(false);

        public static void Go(bool night)
        {
            if (!Application.isPlaying) return;
            _log.Clear(); _been.Clear(); _clips.Clear();
            _stuck = _ride = 0f; _falls = _streets = _seen = _frames = 0; _st = null;
            CyclawBot.Stop();
            CyclawGameManager.Instance.StartFreeRide(night);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static string Report
        {
            get
            {
                var sb = new StringBuilder($"streets={_streets} falls={_falls} violations={_seen} clips={_clips.Count} frames={_frames}\n{_log}");
                foreach (var kv in _clips) sb.AppendLine($"{kv.Key}: frames={kv.Value.n} pos={kv.Value.p:0.0}");
                return sb.ToString();
            }
        }

        private static void Note(Component who, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (_buf[i].transform.IsChildOf(who.transform)) continue;
                string k = $"{who.GetType().Name}#{who.GetHashCode()} in {_buf[i].name}";
                _clips.TryGetValue(k, out var v);
                _clips[k] = v.n == 0 ? (1, who.transform.position) : (v.n + 1, v.p);
            }
        }

        private static void Audit()
        {
            const int Solid = CyclawLayers.WorldMask | CyclawLayers.CarMask;
            foreach (var c in Object.FindObjectsByType<Resident>()) Note(c, Physics.OverlapCapsuleNonAlloc(c.transform.position + Vector3.up * 0.45f, c.transform.position + Vector3.up, 0.13f, _buf, Solid));
            foreach (var c in Object.FindObjectsByType<TownCar>()) Note(c, Physics.OverlapBoxNonAlloc(c.transform.position + Vector3.up, new Vector3(0.66f, 0.35f, 1.5f), _buf, c.transform.rotation, Solid));
            foreach (var c in Object.FindObjectsByType<TownCat>()) Note(c, Physics.OverlapSphereNonAlloc(c.transform.position + Vector3.up * 0.45f, 0.1f, _buf, Solid));
        }

        private static void NextStreet(Vector3 at)
        {
            KoganeiTown.Street best = null;
            float score = float.MaxValue, s0 = 0f;
            foreach (var o in KoganeiTown.Instance.Streets)
            {
                if (o == _st || o.width > 9f || o.width < 4f || o.path.Length < 25f) continue;
                Vector3 q = o.path.Sample(o.path.Length * 0.5f, 0f, out _);
                if (!KoganeiTown.Bounds.Contains(new Vector2(q.x, q.z))) continue;
                float s = o.path.Project(at, out float off), k = off + (_been.Contains(o) ? 45f : 0f) + Random.value * 6f;
                if (k < score) { score = k; best = o; s0 = s; }
            }
            _st = best; _been.Add(best); _streets++;
            _along = s0; _dir = s0 < best.path.Length * 0.5f ? 1f : -1f;
            if (score > 12f) { Vector3 q = best.path.Sample(s0, 0f, out Vector3 f); Put(q, f * _dir); }
        }

        private static void Put(Vector3 q, Vector3 f)
        {
            var gm = CyclawGameManager.Instance;
            gm.player.RecoverAt(gm.mapAnchor.SnapToGround(q, 2f), f);
            gm.cameraRig.SnapBehind();
        }

        private static void Tick()
        {
            var gm = CyclawGameManager.Instance;
            if (!Application.isPlaying || gm == null || !gm.FreeRide) { EditorApplication.update -= Tick; return; }
            if (gm.State != GameState.Playing) return;
            var p = gm.player;
            if (++_frames % 3 == 0) Audit();
            while (_seen < gm.RunViolations.Count) _log.AppendLine($"{gm.RunViolations[_seen++].def.type} at {p.transform.position:0}");
            if (p.IsCrashed) { if (_ride > 1f) { _falls++; _log.AppendLine($"fall at {p.transform.position:0}"); } _ride = 0f; return; }
            _ride += Time.deltaTime;
            if (gm.CurrentStage.isNightMode && !p.IsHeadlightOn) p.SetHeadlight(true);
            if (_st == null) NextStreet(p.transform.position);
            float at = _st.path.Project(p.transform.position, out float off);
            if (off < 6f) _along = at;
            if ((_dir > 0f ? _st.path.Length - _along : _along) < 5f) NextStreet(p.transform.position);
            float look = 3.5f + p.CurrentSpeed * 0.7f;
            Vector3 target = off > 9f ? _st.path.Sample(_along, 0f, out _) : _st.path.Sample(_along + _dir * look, -_dir * _st.width * 0.24f, out _);
            float ang = Vector3.SignedAngle(p.transform.forward, Vector3.ProjectOnPlane(target - p.transform.position, Vector3.up), Vector3.up);
            bool busy = Physics.SphereCast(p.transform.position + Vector3.up * 0.9f, 0.4f, p.transform.forward, out _, 2.5f + p.CurrentSpeed * 0.9f, CyclawLayers.ActorMask | CyclawLayers.WorldMask);
            float red = 999f;
            foreach (var j in gm.Junctions) red = Mathf.Min(red, j.RedAhead(p.transform.position + p.transform.forward * 0.95f, p.transform.forward));
            float want = red < 1.2f ? 0f : red < 14f ? Mathf.Min(4f, red * 0.5f) : busy ? 1.2f : Mathf.Abs(ang) > 30f ? 2.2f : 5.5f;
            p.SetDebugInput(true, p.CurrentSpeed > want + 0.4f ? -1f : 1f, Mathf.Clamp(ang / 16f, -1f, 1f));
            _stuck = red > 3f && p.CurrentSpeed < 0.35f ? _stuck + Time.deltaTime : 0f;
            if (_stuck > 7f)
            {
                _log.AppendLine($"stuck at {p.transform.position:0}");
                _stuck = 0f;
                NextStreet(p.transform.position);
                Vector3 q = _st.path.Sample(_along, 0f, out Vector3 f);
                Put(q, f * _dir);
            }
        }
    }
}
