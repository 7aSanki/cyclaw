using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Keeps a small pool of cars alive around the player. Cars follow the real road, keep left, hold their distance,
    /// obey the same signals as the player, yield at zebra crossings and never teleport in view.
    /// </summary>
    public class TrafficDirector : MonoBehaviour
    {
        private CyclawGameManager _gm;
        public readonly List<TrafficCar> Cars = new List<TrafficCar>();
        public readonly List<TrafficSignalZone> Signals = new List<TrafficSignalZone>();
        public readonly List<CrosswalkZone> Crossings = new List<CrosswalkZone>();

        public void Setup(CyclawGameManager gm, StageLayout layout, bool police)
        {
            _gm = gm;
            float p0 = gm.mapAnchor.TrafficPathOffset;
            for (int i = 0; i < layout.carsSameWay; i++)
                Add(gm.mapAnchor.TrafficPath, 1, p0 + 45f + i * 48f, 1.95f, i, police && i == 0, false, null);
            for (int i = 0; i < layout.carsOncoming; i++)
                Add(gm.mapAnchor.TrafficPath, -1, p0 + 70f + i * 46f, 1.95f, i + 5, false, false, null);

            foreach (var c in layout.crossRoads)
            {
                if (c.signalIndex >= Signals.Count) continue;
                var map = gm.mapAnchor;
                Vector3 l = map.SampleRouteByDistance(c.leftS, -10f, out _), r = map.SampleRouteByDistance(c.rightS, 10f, out _);
                Vector3 d = (r - l).normalized;
                var pts = new List<Vector3>();
                for (float k = -70f; k <= 90f; k += 8f) pts.Add(map.SnapToGround(l + d * k, 2.5f));
                var path = new RoadPath(pts);
                for (int i = 0; i < 4; i++)
                    Add(path, i % 2 == 0 ? 1 : -1, 12f + i * 34f, c.laneOffset, i + 11, false, true, Signals[c.signalIndex]);
            }
        }

        private void Add(RoadPath path, int dir, float s, float lane, int look, bool police, bool cross, TrafficSignalZone sig)
        {
            var go = new GameObject(police ? "PolicePatrol" : "Car");
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<TrafficCar>();
            c.Setup(_gm, this, path, dir, Mathf.Clamp(s, 4f, path.Length - 4f), lane, look, police, cross, sig);
            Cars.Add(c);
        }

        public TrafficCar NearestPolice(Vector3 p, float range)
        {
            foreach (var c in Cars) if (c.IsPolice && (c.transform.position - p).sqrMagnitude < range * range) return c;
            return null;
        }
    }

    public class TrafficCar : MonoBehaviour, IRoadActor
    {
        private CyclawGameManager _gm;
        private TrafficDirector _dir;
        private RoadPath _path;
        private int _way;
        private float _s, _v, _lane, _cruise, _half, _hornCd, _blocked, _brakeLight, _spin, _lat;
        private bool _cross;
        private TrafficSignalZone _crossSignal;
        private readonly List<Transform> _wheels = new List<Transform>();
        private Renderer _tailL, _tailR, _sirenL, _sirenR;
        private Transform _body;
        private float _pitch;
        private AudioSource _engine;
        public bool IsPolice { get; private set; }
        public float Siren { get; set; }
        public Vector3 Velocity => transform.forward * _v;

        private static readonly string[] Paints = { "#F4F2EC", "#E6533C", "#4FA3D9", "#F2C14E", "#7BBF8E", "#B7C0CA", "#F3A0B5", "#39506E", "#FFFFFF", "#8AD0C6" };

        public void Setup(CyclawGameManager gm, TrafficDirector dir, RoadPath path, int way, float s, float lane, int look, bool police, bool cross, TrafficSignalZone sig)
        {
            _gm = gm; _dir = dir; _path = path; _way = way; _s = s; _lane = lane; IsPolice = police; _cross = cross; _crossSignal = sig;
            _cruise = police ? 8.2f : 9f + look % 4 * 0.7f;
            _v = _cruise * 0.6f;
            _lat = -lane * way; // keep left of the centreline whichever way we travel
            Build(look, police);
            Pose(0f);
        }

        // ---------- Visual ----------
        private void Build(int look, bool police)
        {
            int kind = police ? 0 : look % 4; // 0 compact, 1 kei box van, 2 kei truck, 3 compact (tall)
            Color paint = police ? CyclawPalette.PoliceWhite : CyclawPalette.Hex(Paints[look % Paints.Length]);
            Material body = CyclawPalette.GetLitMaterial("CarPaint_" + ColorUtility.ToHtmlStringRGB(paint), paint, 0.72f, 0.05f);
            Material dark = CyclawPalette.GetLitMaterial("CarDark", CyclawPalette.Hex("#23272F"), 0.35f);
            Material glass = CyclawPalette.GetLitMaterial("CarGlass2", CyclawPalette.Hex("#34506B"), 0.92f, 0.1f);
            Material chrome = CyclawPalette.GetLitMaterial("CarHub", CyclawPalette.Hex("#D5DBE2"), 0.75f, 0.5f);
            Material lamp = CyclawPalette.GetLitMaterial("CarHeadlamp", CyclawPalette.Hex("#FFF8E0"), 0.8f, 0f, CyclawPalette.HeadlightWarm * (_gm.CurrentStage.isNightMode ? 4f : 0.7f));
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);

            float len = kind == 0 ? 3.9f : kind == 3 ? 3.5f : 3.35f, w = 1.58f;
            _half = len * 0.5f;
            if (kind == 2)
            {
                CyclawMesh.Box("Cab", _body, new Vector3(0, 1.08f, len * 0.5f - 0.62f), new Vector3(w, 1.45f, 1.2f), 0.2f, body, 0.92f, 0.82f);
                CyclawMesh.Box("Screen", _body, new Vector3(0, 1.36f, len * 0.5f - 0.60f), new Vector3(w * 0.95f, 0.55f, 1.14f), 0.1f, glass, 0.95f, 0.85f);
                CyclawMesh.Box("Bed", _body, new Vector3(0, 0.72f, -0.62f), new Vector3(w, 0.14f, 2.1f), 0.05f, body);
                foreach (float x in new[] { -1f, 1f }) CyclawMesh.Box("Side", _body, new Vector3(x * (w * 0.5f - 0.03f), 0.92f, -0.62f), new Vector3(0.06f, 0.32f, 2.1f), 0.025f, body);
                CyclawMesh.Box("Gate", _body, new Vector3(0, 0.92f, -len * 0.5f + 0.03f), new Vector3(w, 0.32f, 0.06f), 0.025f, body);
                CyclawMesh.Box("Cargo1", _body, new Vector3(-0.3f, 1.05f, -0.4f), new Vector3(0.7f, 0.5f, 0.7f), 0.04f, CyclawPalette.GetLitMaterial("Cardboard", CyclawPalette.Hex("#C99B62"), 0.1f));
                CyclawMesh.Box("Cargo2", _body, new Vector3(0.38f, 0.98f, -1.0f), new Vector3(0.55f, 0.38f, 0.6f), 0.04f, CyclawPalette.GetLitMaterial("CargoGreen", CyclawPalette.Hex("#5C9E62"), 0.1f));
            }
            else
            {
                float h = kind == 0 ? 0.74f : 0.86f, top = kind == 1 ? 0.95f : 0.72f;
                CyclawMesh.Box("Lower", _body, new Vector3(0, 0.26f + h * 0.5f, 0), new Vector3(w, h, len), 0.2f, body, 0.96f, 0.97f);
                float cz = kind == 1 ? -0.12f : -0.18f, cl = kind == 1 ? len * 0.88f : len * 0.64f;
                float cy = 0.26f + h + top * 0.5f - 0.10f;
                CyclawMesh.Box("Glass", _body, new Vector3(0, cy - 0.03f, cz), new Vector3(w * 0.955f, top, cl), 0.16f, glass, 0.88f, kind == 1 ? 0.9f : 0.74f);
                CyclawMesh.Box("Roof", _body, new Vector3(0, cy + top * 0.5f - 0.06f, cz), new Vector3(w * 0.87f, 0.13f, cl * (kind == 1 ? 0.92f : 0.78f)), 0.06f, body);
                foreach (float x in new[] { -1f, 1f })
                {
                    CyclawMesh.Box("Pillar", _body, new Vector3(x * w * 0.452f, cy - 0.02f, cz - 0.05f), new Vector3(0.05f, top * 0.95f, 0.10f), 0.02f, body, 1f, 1f, Quaternion.Euler(0, 0, x * 7f));
                    CyclawMesh.Box("Mirror", _body, new Vector3(x * (w * 0.5f + 0.09f), 1.05f, cz + cl * 0.42f), new Vector3(0.16f, 0.13f, 0.1f), 0.045f, body);
                }
                if (police)
                {
                    CyclawMesh.Box("Black", _body, new Vector3(0, 0.49f, 0), new Vector3(w * 1.008f, 0.44f, len * 1.004f), 0.19f, dark);
                    CyclawMesh.Box("BarBase", _body, new Vector3(0, cy + top * 0.5f + 0.06f, cz), new Vector3(1.0f, 0.08f, 0.24f), 0.03f, dark);
                    _sirenL = CyclawMesh.Box("SirenL", _body, new Vector3(-0.27f, cy + top * 0.5f + 0.17f, cz), new Vector3(0.44f, 0.16f, 0.22f), 0.06f, SirenMat(0.4f)).GetComponent<Renderer>();
                    _sirenR = CyclawMesh.Box("SirenR", _body, new Vector3(0.27f, cy + top * 0.5f + 0.17f, cz), new Vector3(0.44f, 0.16f, 0.22f), 0.06f, SirenMat(0.4f)).GetComponent<Renderer>();
                }
            }
            CyclawMesh.Box("BumperF", _body, new Vector3(0, 0.42f, len * 0.5f - 0.02f), new Vector3(w * 0.96f, 0.22f, 0.14f), 0.06f, dark);
            CyclawMesh.Box("BumperR", _body, new Vector3(0, 0.42f, -len * 0.5f + 0.02f), new Vector3(w * 0.96f, 0.22f, 0.14f), 0.06f, dark);
            foreach (float x in new[] { -1f, 1f })
            {
                ChunkyCharacter.Part("HeadLamp", PrimitiveType.Sphere, _body, new Vector3(x * w * 0.35f, 0.74f, len * 0.5f - 0.03f), new Vector3(0.28f, 0.22f, 0.14f), lamp);
                var tail = CyclawMesh.Box("TailLamp", _body, new Vector3(x * w * 0.41f, 0.80f, -len * 0.5f + 0.01f), new Vector3(0.2f, 0.28f, 0.08f), 0.035f, Tail(false)).GetComponent<Renderer>();
                if (x < 0) _tailL = tail; else _tailR = tail;
            }
            CyclawMesh.Quad("PlateR", _body, new Vector3(0, 0.62f, -len * 0.5f - 0.025f), new Vector2(0.36f, 0.18f), "plate", false);

            float wr = 0.30f, wz = len * 0.5f - 0.66f;
            foreach (var p in new[] { new Vector3(-w * 0.46f, wr, wz), new Vector3(w * 0.46f, wr, wz), new Vector3(-w * 0.46f, wr, -wz), new Vector3(w * 0.46f, wr, -wz) })
            {
                var wheel = new GameObject("Wheel").transform;
                wheel.SetParent(transform, false); wheel.localPosition = p;
                ChunkyCharacter.Part("Tyre", PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(wr * 2, 0.105f, wr * 2), dark, Quaternion.Euler(0, 0, 90));
                ChunkyCharacter.Part("Hub", PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(wr * 1.15f, 0.11f, wr * 1.15f), chrome, Quaternion.Euler(0, 0, 90));
                CyclawMesh.Box("Spoke", wheel, Vector3.zero, new Vector3(0.235f, wr * 1.05f, 0.07f), 0.02f, dark);
                _wheels.Add(wheel);
            }

            gameObject.layer = CyclawLayers.Actor;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.85f, 0); box.size = new Vector3(w, 1.3f, len);
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;

            _engine = gameObject.AddComponent<AudioSource>();
            _engine.spatialBlend = 1f; _engine.minDistance = 3f; _engine.maxDistance = 45f; _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.dopplerLevel = 0.6f; _engine.loop = true;
            CyclawAudio.Instance?.AttachEngine(_engine);
        }

        private static Material Tail(bool on) => CyclawPalette.GetLitMaterial(on ? "TailOn" : "TailOff", CyclawPalette.Hex("#C8202E"), 0.6f, 0f, CyclawPalette.Hex("#FF2030") * (on ? 3.5f : 0.35f));
        private static Material SirenMat(float e) => CyclawPalette.GetLitMaterial("Siren" + Mathf.RoundToInt(e * 10), CyclawPalette.DangerRed, 0.7f, 0f, CyclawPalette.DangerRed * e);

        // ---------- Driving ----------
        private void Update()
        {
            if (_gm == null || !_gm.WorldLive) { if (_engine != null) _engine.volume = 0f; return; }
            float dt = Time.deltaTime;
            float gap = FreeDistance(out bool playerAhead);

            // Comfortable-stop model: never faster than what can be braked within the gap
            float safe = Mathf.Sqrt(Mathf.Max(0f, 2f * 3.4f * Mathf.Max(0f, gap - 1.2f)));
            float target = Mathf.Min(_cruise, safe);
            float a = target > _v ? 2.0f : 6.5f;
            float prev = _v;
            _v = Mathf.MoveTowards(_v, target, a * dt);
            float acc = (_v - prev) / Mathf.Max(dt, 0.0001f);
            _brakeLight = acc < -0.6f || _v < 0.2f ? 0.25f : _brakeLight - dt;
            _tailL.sharedMaterial = _tailR.sharedMaterial = Tail(_brakeLight > 0f);
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(-acc * 0.5f, -2.5f, 2.5f), 1f - Mathf.Exp(-7f * dt));

            _hornCd -= dt;
            _blocked = playerAhead && _v < 1.5f ? _blocked + dt : 0f;
            if (_blocked > 1.6f && _hornCd <= 0f) { _hornCd = 6f; _blocked = 0f; CyclawAudio.Instance?.PlayHorn(transform.position); }

            _s += _v * _way * dt;
            Recycle();
            Pose(dt);

            if (_engine != null) { _engine.volume = 0.30f * CyclawAudio.SfxVolume; _engine.pitch = 0.75f + _v * 0.06f; }
            if (_sirenL != null)
            {
                if (Siren > 0f) Siren -= dt;
                bool f = Mathf.Repeat(Time.time, 0.36f) < 0.18f;
                _sirenL.sharedMaterial = SirenMat(Siren > 0f ? (f ? 6f : 0.3f) : 0.6f);
                _sirenR.sharedMaterial = SirenMat(Siren > 0f ? (f ? 0.3f : 6f) : 0.6f);
            }
        }

        private float FreeDistance(out bool playerAhead)
        {
            playerAhead = false;
            float gap = 200f, nose = _s + _half * _way;
            foreach (var o in _dir.Cars)
            {
                if (o == this || o._path != _path || o._way != _way) continue;
                float d = (o._s - _s) * _way;
                if (d > 0f) gap = Mathf.Min(gap, d - _half - o._half - 1.2f);
            }

            if (_cross)
            {
                // Stop line of the side road: 9 m before the main road centreline
                float mid = _path.Length * 0.5f;
                float d = (mid - 11.5f * _way - nose) * _way;
                if (!_crossSignal.CrossTrafficGo && d > -0.5f) gap = Mathf.Min(gap, Mathf.Max(0f, d + 1.2f));
            }
            else
            {
                float off = _gm.mapAnchor.TrafficPathOffset;
                foreach (var sig in _dir.Signals)
                {
                    float line = (_way > 0 ? sig.S : sig.BackS) + off;
                    float d = (line - nose) * _way;
                    if (d < -0.8f || d > 70f) continue;
                    bool stop = sig.Color == SignalColor.Red || (sig.Color == SignalColor.Yellow && d > _v * _v / 7f);
                    if (stop) gap = Mathf.Min(gap, d + 0.9f);
                }
                foreach (var z in _dir.Crossings)
                {
                    if (!z.Occupied) continue;
                    float d = (z.S + off - 3.2f * _way - nose) * _way;
                    if (d > -0.8f && d < 60f) gap = Mathf.Min(gap, d + 0.9f);
                }
            }

            // The player (and a fallen rider) counts as an obstacle when inside our lane
            Vector3 pp = _gm.player.CrashFocus != null ? _gm.player.CrashFocus.position : _gm.player.transform.position;
            Vector3 lp = transform.InverseTransformPoint(pp);
            if (lp.z > 0f && lp.z < 45f && Mathf.Abs(lp.y) < 3f)
            {
                if (Mathf.Abs(lp.x) < 1.35f)
                {
                    float d = lp.z - _half - 0.9f;
                    float closing = Vector3.Dot(_gm.player.Velocity, transform.forward);
                    if (closing > 1f) d += closing * 0.8f;
                    if (d < gap) { gap = d; playerAhead = true; }
                    if (closing < -2f && lp.z < 28f && _hornCd <= 0f) { _hornCd = 4f; CyclawAudio.Instance?.PlayHorn(transform.position); }
                }
                else if (Mathf.Abs(lp.x) < 2.2f && lp.z < 12f) gap = Mathf.Min(gap, Mathf.Max(6f, gap * 0.5f)); // ease past a bicycle
            }
            return gap;
        }

        private void Recycle()
        {
            if (_cross)
            {
                if (_s > _path.Length - 4f || _s < 4f) TryJump(_way > 0 ? 5f : _path.Length - 5f);
                return;
            }
            float ps = _gm.PlayerS + _gm.mapAnchor.TrafficPathOffset;
            float rel = _s - ps;
            bool ended = _s > _path.Length - 5f || _s < 5f;
            if (_way > 0 && (rel > 190f || ended)) TryJump(Mathf.Max(6f, ps - 75f));
            else if (_way < 0 && (rel < -70f || ended)) TryJump(Mathf.Min(_path.Length - 6f, ps + 200f));
            else if (rel < -130f) TryJump(Mathf.Max(6f, ps - 75f));
        }

        private void TryJump(float s)
        {
            foreach (var o in _dir.Cars)
                if (o != this && o._path == _path && o._way == _way && Mathf.Abs(o._s - s) < 11f) { _v = 0f; _s = Mathf.Clamp(_s, 4f, _path.Length - 4f); return; }
            _s = s;
            _v = _cruise * 0.7f;
        }

        private void Pose(float dt)
        {
            Vector3 p = _path.Sample(_s, _lat, out Vector3 f);
            Vector3 slope = _path.Sample(_s + 1.3f, _lat, out _) - _path.Sample(_s - 1.3f, _lat, out _);
            if (slope.sqrMagnitude > 0.5f) f = slope.normalized;
            if (_way < 0) f = -f;
            transform.SetPositionAndRotation(p, Quaternion.LookRotation(f, Vector3.up));
            _spin = (_spin + _v / 0.30f * Mathf.Rad2Deg * dt) % 360f;
            foreach (var w in _wheels) w.localRotation = Quaternion.Euler(_spin, 0, 0);
            _body.localRotation = Quaternion.Euler(-_pitch * -1f, 0, 0);
            _body.localPosition = new Vector3(0, Mathf.Sin(Time.time * 11f + _cruise) * 0.004f, 0);
        }

        public void OnHitByPlayer(BicycleController player)
        {
            _v = 0f;
            _hornCd = 3f;
            CyclawAudio.Instance?.PlayHorn(transform.position);
        }
    }
}
