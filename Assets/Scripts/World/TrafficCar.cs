using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>A place on one road where cars may have to stop, with one line per travel direction (NaN = does not concern that side).</summary>
    public class TrafficStop
    {
        public TrafficSignalZone signal;
        public JunctionLights lights;
        /// <summary>Crossing phase of the junction, and the metres from this line to the far side of it.</summary>
        public bool cross;
        public float box;
        public CrosswalkZone crossing;
        public StopSignZone sign;
        public RoadWorksZone works;
        public float fwd = float.NaN, back = float.NaN;
        public int dir = 1;
    }

    public class TrafficRoad
    {
        public RoadPath path;
        public readonly List<TrafficStop> stops = new List<TrafficStop>();
        public float[] lanes = { 1.95f };
        /// <summary>Roughly half the carriageway, for telling main roads and their parallels apart.</summary>
        public float halfHint = 5f;
        public float playerS, playerOff;
        public int playerWay = 1;
        public bool Near => playerOff < 150f;
    }

    /// <summary>
    /// Keeps a small pool of cars alive around the player. Cars follow the real roads, keep left, hold their distance,
    /// obey signals, stop signs and flaggers, yield to people and cats, make room for emergency vehicles and never teleport in view.
    /// </summary>
    public class TrafficDirector : MonoBehaviour
    {
        private CyclawGameManager _gm;
        public readonly List<TrafficCar> Cars = new List<TrafficCar>();
        public readonly List<TrafficRoad> Roads = new List<TrafficRoad>();
        public TrafficCar Emergency { get; private set; }

        public void Begin(CyclawGameManager gm) => _gm = gm;

        /// <summary>The real main roads from edge to edge of the map.</summary>
        public void BuildNetwork(RoadPath[] net)
        {
            for (int i = 0; i < net.Length; i++) Roads.Add(new TrafficRoad { path = net[i], lanes = i == 2 ? new[] { 8.6f, 4.4f } : new[] { i == 4 ? 1.6f : 1.9f }, halfHint = i == 2 ? 11f : i < 2 ? 5.6f : 4f });
            Refresh();
        }

        /// <summary>A crossing with a signal but no junction: both directions of the one road stop for it.</summary>
        public void AddSignal(TrafficSignalZone sig)
        {
            if (sig.Junction != null) return; // the junction has told every road already
            var map = _gm.mapAnchor;
            Vector3 here = map.SampleRouteByDistance(sig.S, 0f, out Vector3 f), back = map.SampleRouteByDistance(sig.BackS, 0f, out _), centre = (here + back) * 0.5f;
            foreach (var road in Roads)
            {
                float s = road.path.Project(centre, out float off);
                if (off > 12f) continue;
                road.path.Sample(s, 0f, out Vector3 rf);
                float dot = Vector3.Dot(rf, f);
                if (Mathf.Abs(dot) < 0.75f) continue;
                float a = road.path.Project(here, out _), b = road.path.Project(back, out _);
                road.stops.Add(new TrafficStop { signal = sig, fwd = dot > 0f ? a : b, back = dot > 0f ? b : a });
            }
        }

        /// <summary>Crossings, stop signs and road works concern every road that runs through them.</summary>
        public void AddZone(RouteZone z)
        {
            Vector3 here = _gm.mapAnchor.SampleRouteByDistance(z.S, 0f, out Vector3 f);
            foreach (var road in Roads)
            {
                float s = road.path.Project(here, out float off);
                if (off > 11f) continue;
                road.path.Sample(s, 0f, out Vector3 rf);
                float dot = Vector3.Dot(rf, f);
                if (Mathf.Abs(dot) < 0.8f) continue;
                int dir = dot > 0f ? 1 : -1;
                var st = new TrafficStop { dir = dir };
                if (z is CrosswalkZone c)
                {
                    st.crossing = c; st.fwd = s - 3.2f; st.back = s + 3.2f;
                    // On the dual carriageway the crossing is in two parts; only our side waits for these people
                    if (off > 4f) { if (dir > 0) st.back = float.NaN; else st.fwd = float.NaN; }
                }
                else if (z is StopSignZone g && g.ForCars) { st.sign = g; if (dir > 0) st.fwd = s; else st.back = s; }
                else if (z is RoadWorksZone w)
                {
                    st.works = w;
                    if (dir > 0) st.fwd = s - 9f; else st.back = s + 9f;
                    if (off < 4f) { if (dir > 0) st.back = s + 19f; else st.fwd = s - 19f; } // single road: oncoming cars wait their turn too
                }
                else continue;
                road.stops.Add(st);
            }
        }

        public void Fill(TrafficRoad road, int same, int oncoming, bool police)
        {
            int w = road.playerWay;
            for (int i = 0; i < same; i++) Add(road, w, road.playerS + w * (45f + i * 48f), i, police && i == 0 ? CarKind.Police : CarKind.Normal);
            for (int i = 0; i < oncoming; i++) Add(road, -w, road.playerS + w * (70f + i * 46f), i + 5, CarKind.Normal);
        }

        /// <summary>Ordinary cars that find no free place simply wait out of sight until there is one.</summary>
        public TrafficCar Add(TrafficRoad road, int way, float s, int look, CarKind kind)
        {
            float lane = road.lanes[look % road.lanes.Length];
            s = Mathf.Clamp(s, 8f, road.path.Length - 8f);
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<TrafficCar>();
            c.Setup(_gm, this, road, way, s, lane, look, kind);
            if (kind == CarKind.Garbage) c.Park();
            else if (kind > CarKind.Police) { foreach (var o in Cars) if (o.Kind <= CarKind.Police && o.OnRoad && Clash(o, c.transform.position, c.transform.rotation, c.Half)) o.Park(); }
            else if (!Free(c, s)) c.Park();
            Cars.Add(c);
            return c;
        }

        private static bool Clash(TrafficCar o, Vector3 p, Quaternion q, float half)
        {
            Vector3 l = Quaternion.Inverse(q) * (o.transform.position - p);
            float along = Mathf.Abs(Vector3.Dot(o.transform.forward, q * Vector3.forward));
            return Mathf.Abs(l.y) < 4f && Mathf.Abs(l.x) < 2.4f + o.Half * (1f - along) && Mathf.Abs(l.z) < half + o.Half + 5f;
        }

        /// <summary>Room for a car here: nobody near on any road, and not inside a junction.</summary>
        public bool Free(TrafficCar c, float s)
        {
            foreach (var st in c.Road.stops)
            {
                if (st.lights == null) continue;
                float line = c.Way > 0 ? st.fwd : st.back;
                if (!float.IsNaN(line) && (s - line) * c.Way > -4f && (s - line) * c.Way < st.box + 6f) return false;
            }
            Vector3 p = c.Road.path.Sample(s, c.Lateral, out Vector3 f);
            Quaternion q = Quaternion.LookRotation(f * c.Way);
            foreach (var o in Cars) if (o != c && o.OnRoad && Clash(o, p, q, c.Half)) return false;
            return !Physics.CheckBox(p + Vector3.up * 1.2f, new Vector3(0.9f, 0.5f, c.Half + 1f), q, CyclawLayers.ActorMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>The road the rider is on.</summary>
        public TrafficRoad RoadAtPlayer()
        {
            TrafficRoad best = null;
            foreach (var r in Roads) if (best == null || r.playerOff < best.playerOff) best = r;
            return best;
        }

        public void CallEmergency(bool fire)
        {
            if (Emergency != null) return;
            var r = RoadAtPlayer();
            if (r == null) return;
            float s = r.playerS - 100f * r.playerWay;
            if (s < 10f || s > r.path.Length - 10f) return;
            Emergency = Add(r, r.playerWay, s, 0, fire ? CarKind.FireEngine : CarKind.Ambulance);
        }

        public void Remove(TrafficCar c)
        {
            if (c == Emergency) Emergency = null;
            Cars.Remove(c);
            Destroy(c.gameObject);
        }

        public TrafficCar NearestPolice(Vector3 p, float range)
        {
            foreach (var c in Cars) if (c.Kind == CarKind.Police && (c.transform.position - p).sqrMagnitude < range * range) return c;
            return null;
        }

        private void Update() => Refresh();

        private void Refresh()
        {
            Transform p = _gm.player.transform;
            foreach (var r in Roads)
            {
                r.playerS = r.path.Project(p.position, out r.playerOff);
                r.path.Sample(r.playerS, 0f, out Vector3 f);
                float d = Vector3.Dot(p.forward, f);
                if (Mathf.Abs(d) > 0.35f) r.playerWay = d > 0f ? 1 : -1;
            }
        }
    }

    public enum CarKind { Normal, Police, Ambulance, FireEngine, Garbage }

    public class TrafficCar : MonoBehaviour, IRoadActor
    {
        private CyclawGameManager _gm;
        private TrafficDirector _dir;
        private TrafficRoad _road;
        private RoadPath _path;
        private int _way;
        private float _s, _v, _cruise, _half, _hornCd, _blocked, _brakeLight, _spin, _lat, _pull, _swing, _stopT, _hazard, _still;
        private TrafficStop _obeyed;
        private readonly List<Transform> _wheels = new List<Transform>();
        private Renderer _tailL, _tailR, _sirenL, _sirenR;
        private Transform _body;
        private float _pitch;
        private AudioSource _engine, _siren;
        private bool _shown = true;
        public CarKind Kind { get; private set; }
        public bool IsEmergency => Kind == CarKind.Ambulance || Kind == CarKind.FireEngine;
        /// <summary>Standing in the lane while its crew works.</summary>
        public bool Hold { get; set; }
        /// <summary>Where a refuse truck pulls up next (metres along its road).</summary>
        public float StopAt { get; set; } = float.NaN;
        public bool Arrived => OnRoad && _v < 0.1f && Mathf.Abs(StopAt - _s) < 1.6f;
        public float StandingFor => _still;
        public float Siren { get; set; }
        public float PathS => _s;
        public float Lateral => _lat;
        /// <summary>0..1 while going round something on the right.</summary>
        public float Swing => _swing;
        /// <summary>False while the car waits out of sight for a free place.</summary>
        public bool OnRoad { get; private set; } = true;
        public int Way => _way;
        public float Half => _half;
        public TrafficRoad Road => _road;
        public Vector3 Velocity => transform.forward * _v;

        private static readonly string[] Paints = { "#F4F2EC", "#E6533C", "#4FA3D9", "#F2C14E", "#7BBF8E", "#B7C0CA", "#F3A0B5", "#39506E", "#FFFFFF", "#8AD0C6" };

        public void Setup(CyclawGameManager gm, TrafficDirector dir, TrafficRoad road, int way, float s, float lane, int look, CarKind kind)
        {
            _gm = gm; _dir = dir; _road = road; _path = road.path; _way = way; _s = s; Kind = kind;
            _cruise = kind == CarKind.Police ? 8.2f : kind == CarKind.Garbage ? 7.6f : IsEmergency ? 14f : 9f + look % 4 * 0.7f;
            _v = _cruise * 0.6f;
            if (IsEmergency) lane = road.lanes.Length > 1 ? road.lanes[1] : 0.75f; // between the cars that moved over and the oncoming side
            _lat = -lane * way; // keep left of the centreline whichever way we travel
            if (kind == CarKind.Normal || kind == CarKind.Police) Build(look, kind == CarKind.Police); else BuildTruck();
            _yf = _yb = float.NaN;
            Pose(0f);
        }

        private static Material Mat(string key, string hex, float smooth = 0.5f) => CyclawPalette.GetLitMaterial("Truck_" + key, CyclawPalette.Hex(hex), smooth, 0.05f);

        // Ambulance, pump engine and refuse truck share the chassis code
        private void BuildTruck()
        {
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            Material dark = CyclawPalette.GetLitMaterial("CarDark", CyclawPalette.Hex("#23272F"), 0.35f), glass = CyclawPalette.GetLitMaterial("CarGlass2", CyclawPalette.Hex("#34506B"), 0.92f, 0.1f);
            Material lamp = CyclawPalette.GetLitMaterial("CarHeadlamp", CyclawPalette.Hex("#FFF8E0"), 0.8f, 0f, CyclawPalette.HeadlightWarm * (_gm.CurrentStage.isNightMode ? 4f : 0.7f));
            Transform B(string n, Vector3 p, Vector3 sz, float r, Material m, float tx = 1f, float tz = 1f) => CyclawMesh.Box(n, _body, p, sz, r, m, tx, tz);
            float w = 1.9f, len = Kind == CarKind.Ambulance ? 5.2f : Kind == CarKind.FireEngine ? 6.2f : 5.8f, barY, barZ;
            if (Kind == CarKind.Ambulance)
            {
                Material white = Mat("AmbWhite", "#F7F8FA", 0.7f), red = Mat("AmbRed", "#E2262E", 0.6f);
                B("Box", new Vector3(0, 1.42f, -0.45f), new Vector3(w, 1.95f, 4.2f), 0.16f, white, 0.96f, 0.98f);
                B("Nose", new Vector3(0, 0.95f, 1.95f), new Vector3(w * 0.97f, 1.05f, 1.2f), 0.2f, white, 0.96f, 0.75f);
                B("Screen", new Vector3(0, 1.75f, 1.52f), new Vector3(w * 0.92f, 0.8f, 0.6f), 0.12f, glass, 0.94f, 0.5f);
                B("Stripe", new Vector3(0, 1.12f, -0.05f), new Vector3(w * 1.012f, 0.26f, 4.9f), 0.05f, red);
                foreach (float x in new[] { -1f, 1f })
                {
                    B("SideGlass", new Vector3(x * w * 0.487f, 1.82f, 0.3f), new Vector3(0.05f, 0.5f, 1.1f), 0.02f, glass);
                    B("CrossV", new Vector3(x * w * 0.494f, 1.75f, -1.5f), new Vector3(0.03f, 0.62f, 0.2f), 0.01f, red);
                    B("CrossH", new Vector3(x * w * 0.494f, 1.75f, -1.5f), new Vector3(0.03f, 0.2f, 0.62f), 0.01f, red);
                }
                barY = 2.5f; barZ = 1.2f;
            }
            else if (Kind == CarKind.FireEngine)
            {
                Material red = Mat("FireRed", "#D81F26", 0.75f), silver = Mat("FireSilver", "#C9D0D7", 0.7f), white = Mat("FireWhite", "#F4F5F7", 0.6f);
                B("Cab", new Vector3(0, 1.45f, 2.0f), new Vector3(w, 1.9f, 2.1f), 0.16f, red, 0.96f, 0.94f);
                B("Screen", new Vector3(0, 1.85f, 2.06f), new Vector3(w * 0.95f, 0.75f, 2.06f), 0.1f, glass, 0.98f, 0.96f);
                B("Tank", new Vector3(0, 1.3f, -1.1f), new Vector3(w, 1.6f, 3.9f), 0.08f, red);
                foreach (float x in new[] { -1f, 1f }) for (int i = 0; i < 3; i++) B("Shutter", new Vector3(x * w * 0.497f, 1.35f, 0.25f - i * 1.25f), new Vector3(0.04f, 1.15f, 1.1f), 0.015f, silver);
                B("Band", new Vector3(0, 0.66f, 0f), new Vector3(w * 1.01f, 0.16f, len * 0.98f), 0.04f, white);
                foreach (float x in new[] { -0.35f, 0.35f }) B("Rail", new Vector3(x, 2.32f, -0.9f), new Vector3(0.07f, 0.07f, 4.2f), 0.02f, silver);
                for (int i = 0; i < 9; i++) B("Rung", new Vector3(0, 2.32f, 0.9f - i * 0.45f), new Vector3(0.7f, 0.05f, 0.05f), 0.02f, silver);
                barY = 2.52f; barZ = 2.1f;
            }
            else
            {
                Material cab = Mat("GarbCab", "#F5F6F2", 0.6f), green = Mat("GarbGreen", "#37A36B", 0.5f), pale = Mat("GarbPale", "#CFEBD8", 0.5f);
                B("Cab", new Vector3(0, 1.28f, 2.1f), new Vector3(w * 0.95f, 1.6f, 1.6f), 0.16f, cab, 0.95f, 0.88f);
                B("Screen", new Vector3(0, 1.62f, 2.16f), new Vector3(w * 0.9f, 0.62f, 1.56f), 0.1f, glass, 0.96f, 0.9f);
                B("Hopper", new Vector3(0, 1.5f, -0.55f), new Vector3(w, 1.75f, 3.5f), 0.22f, green, 0.94f, 0.97f);
                B("Band", new Vector3(0, 1.25f, -0.55f), new Vector3(w * 1.01f, 0.3f, 3.52f), 0.06f, pale);
                B("Back", new Vector3(0, 1.35f, -2.5f), new Vector3(w * 0.98f, 1.7f, 0.75f), 0.16f, green, 0.96f, 0.5f);
                B("Mouth", new Vector3(0, 1.05f, -2.84f), new Vector3(w * 0.8f, 0.85f, 0.12f), 0.04f, dark);
                B("Step", new Vector3(0, 0.42f, -2.95f), new Vector3(w * 0.9f, 0.08f, 0.35f), 0.02f, dark);
                barY = 2.2f; barZ = 2.1f;
            }
            _half = len * 0.5f;
            B("Chassis", new Vector3(0, 0.5f, 0), new Vector3(w * 0.8f, 0.3f, len * 0.95f), 0.06f, dark);
            B("BumperF", new Vector3(0, 0.45f, _half - 0.04f), new Vector3(w * 0.97f, 0.28f, 0.16f), 0.06f, dark);
            foreach (float x in new[] { -1f, 1f })
            {
                ChunkyCharacter.Part("HeadLamp", PrimitiveType.Sphere, _body, new Vector3(x * w * 0.36f, 0.78f, _half - 0.06f), new Vector3(0.3f, 0.22f, 0.14f), lamp);
                var tail = B("TailLamp", new Vector3(x * w * 0.42f, 0.72f, -_half + 0.02f), new Vector3(0.2f, 0.26f, 0.08f), 0.035f, Tail(false)).GetComponent<Renderer>();
                if (x < 0) _tailL = tail; else _tailR = tail;
            }
            B("BarBase", new Vector3(0, barY, barZ), new Vector3(1.3f, 0.08f, 0.3f), 0.03f, dark);
            _sirenL = B("SirenL", new Vector3(-0.36f, barY + 0.12f, barZ), new Vector3(0.56f, 0.18f, 0.26f), 0.07f, SirenMat(0.4f)).GetComponent<Renderer>();
            _sirenR = B("SirenR", new Vector3(0.36f, barY + 0.12f, barZ), new Vector3(0.56f, 0.18f, 0.26f), 0.07f, SirenMat(0.4f)).GetComponent<Renderer>();
            Finish(w, len, 0.38f, 2.0f);
            if (!IsEmergency) return;
            Siren = 999f;
            _siren = gameObject.AddComponent<AudioSource>();
            _siren.spatialBlend = 1f; _siren.minDistance = 9f; _siren.maxDistance = 150f; _siren.rolloffMode = AudioRolloffMode.Linear; _siren.dopplerLevel = 1f; _siren.loop = true;
            CyclawAudio.Instance?.AttachSiren(_siren, Kind == CarKind.FireEngine);
        }

        // Wheels, collider and engine sound, the same for every vehicle
        private void Finish(float w, float len, float wr, float height)
        {
            Material dark = CyclawPalette.GetLitMaterial("CarDark", CyclawPalette.Hex("#23272F"), 0.35f), chrome = CyclawPalette.GetLitMaterial("CarHub", CyclawPalette.Hex("#D5DBE2"), 0.75f, 0.5f);
            float wz = len * 0.5f - 0.66f - (wr - 0.3f) * 3f;
            foreach (var p in new[] { new Vector3(-w * 0.46f, wr, wz), new Vector3(w * 0.46f, wr, wz), new Vector3(-w * 0.46f, wr, -wz), new Vector3(w * 0.46f, wr, -wz) })
            {
                var wheel = new GameObject("Wheel").transform;
                wheel.SetParent(transform, false); wheel.localPosition = p;
                ChunkyCharacter.Part("Tyre", PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(wr * 2, 0.105f, wr * 2), dark, Quaternion.Euler(0, 0, 90));
                ChunkyCharacter.Part("Hub", PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(wr * 1.15f, 0.11f, wr * 1.15f), chrome, Quaternion.Euler(0, 0, 90));
                CyclawMesh.Box("Spoke", wheel, Vector3.zero, new Vector3(0.235f, wr * 1.05f, 0.07f), 0.02f, dark);
                _wheels.Add(wheel);
            }
            gameObject.layer = CyclawLayers.Car;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0, height * 0.5f + 0.2f, 0); box.size = new Vector3(w, height, len);
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
            _engine = gameObject.AddComponent<AudioSource>();
            _engine.spatialBlend = 1f; _engine.minDistance = 3f; _engine.maxDistance = 45f; _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.dopplerLevel = 0.6f; _engine.loop = true;
            CyclawAudio.Instance?.AttachEngine(_engine);
        }

        // ---------- Visual ----------
        private void Build(int look, bool police)
        {
            int kind = police ? 0 : look % 4; // 0 compact, 1 kei box van, 2 kei truck, 3 compact (tall)
            Color paint = police ? CyclawPalette.PoliceWhite : CyclawPalette.Hex(Paints[look % Paints.Length]);
            Material body = CyclawPalette.GetLitMaterial("CarPaint_" + ColorUtility.ToHtmlStringRGB(paint), paint, 0.72f, 0.05f);
            Material dark = CyclawPalette.GetLitMaterial("CarDark", CyclawPalette.Hex("#23272F"), 0.35f);
            Material glass = CyclawPalette.GetLitMaterial("CarGlass2", CyclawPalette.Hex("#34506B"), 0.92f, 0.1f);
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

            Finish(w, len, 0.30f, 1.3f);
        }

        private static Material Tail(bool on) => CyclawPalette.GetLitMaterial(on ? "TailOn" : "TailOff", CyclawPalette.Hex("#C8202E"), 0.6f, 0f, CyclawPalette.Hex("#FF2030") * (on ? 3.5f : 0.35f));
        private static Material SirenMat(float e) => CyclawPalette.GetLitMaterial("Siren" + Mathf.RoundToInt(e * 10), CyclawPalette.DangerRed, 0.7f, 0f, CyclawPalette.DangerRed * e);

        // ---------- Driving ----------
        private void Show(bool on)
        {
            if (_shown == on) return;
            _shown = on;
            _body.gameObject.SetActive(on);
            foreach (var w in _wheels) w.gameObject.SetActive(on);
            GetComponent<BoxCollider>().enabled = on;
            if (_engine != null) _engine.mute = !on;
        }

        private void Update()
        {
            if (_gm == null || !_gm.WorldLive) { if (_engine != null) _engine.volume = 0f; if (_siren != null) _siren.volume = 0f; return; }
            if (!OnRoad) { if (Kind != CarKind.Garbage) Enter(); return; } // refuse trucks come on their round, see GarbageZone
            if (Kind <= CarKind.Police && !_road.Near) { Park(); return; }
            Show(_road.Near || IsEmergency);
            if (!_shown) return;
            float dt = Time.deltaTime;
            float gap = FreeDistance(dt, out bool playerAhead);

            // Comfortable-stop model: never faster than what can be braked within the gap
            float safe = Mathf.Sqrt(Mathf.Max(0f, 2f * 3.4f * Mathf.Max(0f, gap - 1.2f)));
            float target = Hold ? 0f : Mathf.Min(_cruise, safe);
            MakeRoom(dt, ref target);
            float a = target > _v ? 2.0f : gap < 2f ? 11f : 6.5f;
            float prev = _v;
            _v = Mathf.MoveTowards(_v, target, a * dt);
            float acc = (_v - prev) / Mathf.Max(dt, 0.0001f);
            _brakeLight = acc < -0.6f || _v < 0.2f ? 0.25f : _brakeLight - dt;
            _hazard += dt;
            bool flash = (Hold || _pull > 0.3f || _pass != null) && Mathf.Repeat(_hazard, 0.8f) < 0.4f;
            _tailL.sharedMaterial = _tailR.sharedMaterial = flash ? Amber : Tail(_brakeLight > 0f && !Hold);
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(-acc * 0.5f, -2.5f, 2.5f), 1f - Mathf.Exp(-7f * dt));

            _hornCd -= dt;
            _blocked = playerAhead && _v < 1.5f && !Hold ? _blocked + dt : 0f;
            if (_blocked > (IsEmergency ? 0.6f : 1.6f) && _hornCd <= 0f) { _hornCd = 6f; _blocked = 0f; CyclawAudio.Instance?.PlayHorn(transform.position); }

            _still = _v < 0.2f ? _still + dt : 0f;
            _s += _v * _way * dt;
            if (!Hold && Recycle()) return;
            Pose(dt);

            if (_engine != null) { _engine.volume = 0.30f * CyclawAudio.SfxVolume; _engine.pitch = (Kind > CarKind.Police ? 0.6f : 0.75f) + _v * 0.06f; }
            if (_siren != null) _siren.volume = 0.75f * CyclawAudio.SfxVolume;
            if (_sirenL == null) return;
            if (Siren > 0f && !IsEmergency) Siren -= dt;
            bool f = Mathf.Repeat(Time.time, 0.36f) < 0.18f, on = Siren > 0f;
            _sirenL.sharedMaterial = Kind == CarKind.Garbage ? Amber : SirenMat(on ? (f ? 6f : 0.3f) : 0.6f);
            _sirenR.sharedMaterial = Kind == CarKind.Garbage ? Amber : SirenMat(on ? (f ? 0.3f : 6f) : 0.6f);
        }

        private static Material Amber => CyclawPalette.GetLitMaterial("HazardAmber", CyclawPalette.Hex("#FF9F1C"), 0.6f, 0f, CyclawPalette.Hex("#FF9F1C") * 3f);

        // 道交法40条: everyone on the road moves over to the left and stops while an emergency vehicle passes
        private void MakeRoom(float dt, ref float target)
        {
            var e = _dir.Emergency;
            float want = 0f;
            if (e != null && e != this && !Hold && e.Road == _road)
            {
                float d = (_s - e.PathS) * e.Way; // > 0: still in front of it
                if (d > -9f && d < 62f)
                {
                    Vector3 p = transform.InverseTransformPoint(_gm.player.transform.position);
                    bool riderBeside = p.x < 0f && p.x > -3.4f && Mathf.Abs(p.z) < _half + 3f;
                    want = riderBeside ? 0f : 1f;
                    target = Mathf.Min(target, d < 38f ? 0f : 4f);
                }
            }
            _pull = Mathf.MoveTowards(_pull, want, dt * 0.8f);
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        private float FreeDistance(float dt, out bool playerAhead)
        {
            playerAhead = false;
            bool swing = false;
            float gap = 200f, leadV = 99f, nose = _s + _half * _way;
            foreach (var o in _dir.Cars)
            {
                if (o == this || !o.OnRoad || !o._shown || o._road != _road || o._way != _way || Mathf.Abs(o._lat - _lat) > 2.5f) continue;
                float d = (o._s - _s) * _way;
                if (_pass == o) { if (d < -_half - o._half - 3f) _pass = null; else if (_swing < 0.75f && d > 0f) gap = Mathf.Min(gap, d - _half - o._half - 0.5f); continue; }
                if (d <= 0f) continue;
                // A refuse truck at work: after a moment, and only when nothing comes the other way, go round it
                if (o.Hold && _pass == null && Kind <= CarKind.Police && _road.lanes.Length == 1 && _still > 1.5f && d < _half + o._half + 4f && RoomToPass(o, d)) { _pass = o; continue; }
                if (IsEmergency)
                {
                    // Whoever cannot move over (a refuse truck at work, a car with a cyclist beside it) is overtaken on the right
                    if (o._pull < 0.85f && d < 34f) swing = true;
                    if (o._pull > 0.85f || _swing > 0.85f) continue;
                    if (d > 30f) continue;
                }
                float g = d - _half - o._half - 1.2f;
                if (g < gap) { gap = g; leadV = o._v; }
            }
            float lead = gap;
            if (!IsEmergency)
            {
                _swing = Mathf.MoveTowards(_swing, _pass != null ? 1f : 0f, dt * Mathf.Clamp(_v * 0.35f, 0.25f, 0.8f));
                // Somebody is coming round an obstacle on our side: let them finish
                foreach (var o in _dir.Cars)
                {
                    if (o == this || !o.OnRoad || o._road != _road || o._way == _way || o.IsEmergency || o._pass == null && o._swing < 0.05f) continue;
                    if ((o._s - _s) * _way < -2f) continue;
                    // ... and stay clear of the place where they come back to their own side
                    float back = o._pass != null ? o._pass._s + o._way * (o._pass._half + o._half + 20f) : o._s + o._way * 14f, d = (back - _s) * _way;
                    if (d > -12f && d < 100f) gap = Mathf.Min(gap, d - _half);
                }
            }

            if (IsEmergency)
            {
                foreach (var o in _dir.Cars) if (o != this && o._road == _road && o._way == _way && o._pull < 0.85f && Mathf.Abs(o._s - _s) < _half + o._half + 1.5f) swing = true;
                _swing = Mathf.MoveTowards(_swing, swing ? 1f : 0f, dt * 0.9f);
            }

            if (!float.IsNaN(StopAt)) gap = Mathf.Min(gap, Mathf.Max(0f, (StopAt - _s) * _way) + 0.9f);
            foreach (var st in _road.stops)
            {
                float line = _way > 0 ? st.fwd : st.back;
                if (float.IsNaN(line)) continue;
                float d = (line - nose) * _way;
                if (d < -0.8f || d > 70f) { if (_obeyed == st && d < -6f) _obeyed = null; continue; }
                if (st.lights != null)
                {
                    var col = st.lights.Of(st.cross);
                    bool stop = col == SignalColor.Red || (col == SignalColor.Yellow && d > _v * _v / 7f);
                    // Never drive into a junction that cannot be left again
                    if (!stop && d > -0.3f && leadV < 2f && lead < d + st.box + _half * 2f + 1f) stop = true;
                    if (!stop || d < -0.5f) continue;
                    if (IsEmergency) { if (d < 25f) gap = Mathf.Min(gap, 8f); continue; } // slows down, then goes through
                    gap = Mathf.Min(gap, d + 0.9f);
                }
                else if (st.signal != null)
                {
                    bool stop = st.signal.Color == SignalColor.Red || (st.signal.Color == SignalColor.Yellow && d > _v * _v / 7f);
                    if (!stop) continue;
                    if (IsEmergency) { if (d < 25f) gap = Mathf.Min(gap, 8f); continue; } // slows down, then goes through
                    gap = Mathf.Min(gap, d + 0.9f);
                }
                else if (st.crossing != null) { if (st.crossing.Occupied) gap = Mathf.Min(gap, d + 0.9f); }
                else if (st.works != null) { if (!IsEmergency && st.works.Holds(_way == st.dir)) gap = Mathf.Min(gap, d + 0.9f); }
                else if (st.sign != null && _obeyed != st && !IsEmergency)
                {
                    gap = Mathf.Min(gap, d + 1.0f);
                    _stopT = _v < 0.15f && d < 2.2f ? _stopT + dt : 0f;
                    if (_stopT > 0.9f) { _obeyed = st; _stopT = 0f; }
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

            // Anything else that is really there: people, cats, workers, cars from another road
            float look = Mathf.Clamp(_v * _v / 7f + 3.5f, 4.5f, 17f);
            int n = Physics.BoxCastNonAlloc(transform.position + Vector3.up * 0.85f + transform.forward * (_half - 0.3f), new Vector3(0.82f, 0.5f, 0.15f), transform.forward, Hits, transform.rotation, look, CyclawLayers.ActorMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (Hits[i].collider.gameObject == gameObject) continue;
                var car = Hits[i].collider.GetComponent<TrafficCar>();
                if (car != null && car._road == _road) continue;      // handled by distance along the road
                // Two cars from different roads never wait for each other forever
                if (car != null && car._v < 0.3f && _v < 0.3f && Hits[i].distance > 1.5f && car.transform.GetSiblingIndex() > transform.GetSiblingIndex()) continue;
                gap = Mathf.Min(gap, Hits[i].distance - 0.5f);
            }
            return gap;
        }

        private TrafficCar _pass;

        private bool RoomToPass(TrafficCar truck, float d)
        {
            foreach (var o in _dir.Cars)
            {
                if (o == this || o == truck || !o.OnRoad || o._road != _road) continue;
                float q = (o._s - _s) * _way;
                if (o._way != _way ? q > -8f && q < 45f + o._v * 5f : q > 0f && q < d + 26f) return false;
            }
            foreach (var st in _road.stops)
            {
                float line = _way > 0 ? st.fwd : st.back;
                if (st.lights != null && !float.IsNaN(line) && (line - _s) * _way > 0f && (line - _s) * _way < d + 16f) return false;
                if (st.crossing != null && st.crossing.Occupied && !float.IsNaN(line) && (line - _s) * _way > -4f && (line - _s) * _way < d + 20f) return false;
            }
            Vector3 p = transform.InverseTransformPoint(_gm.player.transform.position);
            return !(p.z > -2f && p.z < d + 30f && p.x > -1.3f && p.x < 6f);
        }

        /// <summary>Returns true when the car left the road.</summary>
        private bool Recycle()
        {
            float rel = (_s - _road.playerS) * _road.playerWay; // metres in front of the rider
            bool ended = _s > _path.Length - 6f || _s < 6f, sameWay = _way == _road.playerWay;
            if (IsEmergency)
            {
                if (rel < 210f && rel > -160f && !ended) return false;
                _dir.Remove(this);
                return true;
            }
            bool far = sameWay ? rel > 200f || rel < -130f : rel < -75f || rel > 245f;
            if (!ended && !(far && Unseen(transform.position, 60f))) return false;
            Park();
            return true;
        }

        private bool Unseen(Vector3 p, float near)
        {
            var cam = _gm.cameraRig.transform;
            Vector3 to = p - cam.position;
            return to.magnitude > 125f || to.magnitude > near && Vector3.Dot(to.normalized, cam.forward) < 0.3f;
        }

        /// <summary>Off the road and out of sight until there is room somewhere near the rider.</summary>
        public void Park()
        {
            if (!OnRoad) return;
            OnRoad = false;
            _v = _pull = _swing = 0f;
            _obeyed = null; _pass = null;
            _retry = Time.time + 0.5f + transform.GetSiblingIndex() % 7 * 0.21f;
            Show(false);
            transform.position += Vector3.down * 60f;
        }
        private float _retry;

        /// <summary>A vehicle on its round joins the traffic here, if nobody can see it happen and there is room.</summary>
        public bool EnterAt(float s)
        {
            if (OnRoad || s < 8f || s > _path.Length - 8f || !Unseen(_path.Sample(s, 0f, out _), 45f) || !_dir.Free(this, s)) return false;
            _s = s; _v = _cruise * 0.6f; _yf = _yb = float.NaN;
            OnRoad = true;
            Show(true);
            Pose(0f);
            return true;
        }

        private void Enter()
        {
            if (Time.time < _retry || !_road.Near) return;
            _retry = Time.time + 0.7f;
            float w = _road.playerWay;
            // On the rider's road cars come from behind or from far ahead, on the others from either side
            float d = _road.playerOff > 45f ? UnityEngine.Random.Range(-170f, 170f) : _way == _road.playerWay ? (UnityEngine.Random.value < 0.8f ? -80f : 190f) : 195f;
            float s = _road.playerS + (d + UnityEngine.Random.Range(-12f, 12f)) * w;
            if (s < 8f || s > _path.Length - 8f) return;
            if (!Unseen(_path.Sample(s, 0f, out _), 62f) || !_dir.Free(this, s)) return;
            _s = s; _v = _cruise * 0.7f; _yf = _yb = float.NaN;
            OnRoad = true;
            Show(true);
            Pose(0f);
        }

        private float _yf, _yb;

        // Each axle stands on the asphalt beneath it, whatever the road does beside it
        private void Pose(float dt)
        {
            float lat = _lat - _way * (_pull * 1.15f - _swing * (IsEmergency ? 2.0f : 2.8f)), axle = _half * 0.68f;
            Vector3 p = _path.Sample(_s, lat, out Vector3 f);
            if (_way < 0) f = -f;
            Vector3 a = p + f * axle, b = p - f * axle;
            float Y(Vector3 q, float was)
            {
                q.y = (float.IsNaN(was) ? q.y : was) + 2.6f;
                _gm.mapAnchor.RoadY(q, 9f, out float y);
                return float.IsNaN(was) || Mathf.Abs(was - y) > 0.8f ? y : Mathf.Lerp(was, y, 1f - Mathf.Exp(-22f * dt));
            }
            _yf = Y(a, _yf); _yb = Y(b, _yb);
            a.y = _yf; b.y = _yb; p.y = (_yf + _yb) * 0.5f;
            transform.SetPositionAndRotation(p, Quaternion.LookRotation(a - b, Vector3.up));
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
