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

        // Real traffic comes in groups: a few cars close together, then a lone one, then a quiet moment - each direction for itself
        private readonly float[] _next = new float[2];
        private readonly int[] _group = new int[2];
        private readonly Queue<string> _recent = new Queue<string>();

        public bool MayEnter(int way) => Time.time >= _next[way > 0 ? 0 : 1];
        public void Entered(int way)
        {
            int k = way > 0 ? 0 : 1;
            if (_group[k] > 0) { _group[k]--; _next[k] = Time.time + Random.Range(2.0f, 4.2f); return; }
            float r = Random.value;
            if (r < 0.38f) { _group[k] = Random.Range(1, 4); _next[k] = Time.time + Random.Range(2.2f, 4.0f); }
            else _next[k] = Time.time + (r < 0.78f ? Random.Range(5f, 11f) : Random.Range(11f, 19f));
        }

        private static readonly (string id, float street, float avenue)[] Mix =
        {
            ("01_JP_Compact_Hatch", 24f, 24f), ("02_JP_Kei_TallWagon", 28f, 18f), ("04_JP_Minivan_MPV", 15f, 18f),
            ("03_JP_Kei_Truck", 12f, 8f), ("10_JP_Delivery_Van", 12f, 18f), ("09_JP_Tokyo_Taxi", 9f, 14f)
        };

        /// <summary>What drives here next: the usual mix, but never what just came by.</summary>
        public string NextModel()
        {
            float sum = 0f; foreach (var m in Mix) if (!_recent.Contains(m.id)) sum += lanes.Length > 1 ? m.avenue : m.street;
            float r = Random.value * sum; string pick = Mix[0].id;
            foreach (var m in Mix) { if (_recent.Contains(m.id)) continue; pick = m.id; r -= lanes.Length > 1 ? m.avenue : m.street; if (r <= 0f) break; }
            _recent.Enqueue(pick); if (_recent.Count > 2) _recent.Dequeue();
            return pick;
        }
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
            // A different picture every time: groups and gaps, and a few cars in reserve for the next groups
            int w = road.playerWay;
            void Row(int way, int n, float from)
            {
                float d = from + Random.Range(-12f, 25f); int pack = 0;
                for (int i = 0; i < n + 2; i++)
                {
                    Add(road, way, road.playerS + w * d, i + (way == w ? 0 : 5), police && way == w && i == 0 ? CarKind.Police : CarKind.Normal);
                    if (pack > 0) { pack--; d += Random.Range(13f, 20f); }
                    else if (Random.value < 0.35f) { pack = Random.Range(1, 3); d += Random.Range(13f, 20f); }
                    else d += Random.Range(30f, 85f);
                }
            }
            if (same > 0) Row(w, same, 45f);
            if (oncoming > 0) Row(-w, oncoming, 65f);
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

        /// <summary>Is a car of the other phase still moving through this junction?</summary>
        public bool StillCrossing(TrafficStop at)
        {
            foreach (var o in Cars)
            {
                if (!o.OnRoad || o.StandingFor > 5f) continue;
                foreach (var st in o.Road.stops)
                {
                    if (st.lights != at.lights || st.cross == at.cross) continue;
                    float line = o.Way > 0 ? st.fwd : st.back; if (float.IsNaN(line)) continue;
                    float into = (o.PathS + o.Half * o.Way - line) * o.Way;
                    if (into > 0.8f && into < st.box + o.Half * 2f) return true;
                }
            }
            return false;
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

        private VehicleRig _rig;

        public void Setup(CyclawGameManager gm, TrafficDirector dir, TrafficRoad road, int way, float s, float lane, int look, CarKind kind)
        {
            _gm = gm; _dir = dir; _road = road; _path = road.path; _way = way; _s = s; Kind = kind;
            _cruise = kind == CarKind.Police ? 8.2f : kind == CarKind.Garbage ? 7.6f : IsEmergency ? 14f : UnityEngine.Random.Range(8.2f, 11.6f);
            _space = UnityEngine.Random.Range(0.8f, 2.2f);
            _v = _cruise * 0.6f;
            if (IsEmergency) lane = road.lanes.Length > 1 ? road.lanes[1] : 0.75f; // between the cars that moved over and the oncoming side
            _lat = -lane * way; // keep left of the centreline whichever way we travel
            Build(look);
            _yf = _yb = float.NaN;
            Pose(0f);
        }

        // ---------- Visual ----------
        private void Build(int look)
        {
            gameObject.layer = CyclawLayers.Car;
            _box = gameObject.AddComponent<BoxCollider>();
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
            _engine = gameObject.AddComponent<AudioSource>();
            _engine.spatialBlend = 1f; _engine.minDistance = 3f; _engine.maxDistance = 45f; _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.dopplerLevel = 0.6f; _engine.loop = true;
            CyclawAudio.Instance?.AttachEngine(_engine);
            Dress();
            if (!IsEmergency) return;
            Siren = 999f;
            _siren = gameObject.AddComponent<AudioSource>();
            _siren.spatialBlend = 1f; _siren.minDistance = 9f; _siren.maxDistance = 150f; _siren.rolloffMode = AudioRolloffMode.Linear; _siren.dopplerLevel = 1f; _siren.loop = true;
            CyclawAudio.Instance?.AttachSiren(_siren, Kind == CarKind.FireEngine);
        }
        private BoxCollider _box;

        // Somebody else drives by: another model, colour, speed and distance each time a car enters the road
        private void Dress()
        {
            string id = Kind == CarKind.Police ? "05_JP_Police_Crown" : Kind == CarKind.Ambulance ? "06_JP_Ambulance_HiMedic" : Kind == CarKind.FireEngine ? "07_JP_Fire_Pumper" : Kind == CarKind.Garbage ? "08_JP_Garbage_Packer" : _road.NextModel();
            string paint = Kind == CarKind.Normal && (id[1] == '1' || id[1] == '2' || id[1] == '4') ? VehicleRig.Paints[UnityEngine.Random.Range(0, VehicleRig.Paints.Length)] : FixedPaint(id);
            if (_rig != null && _rig.name == id && Kind != CarKind.Normal) return;
            if (_rig != null) Destroy(_rig.gameObject);
            _rig = VehicleRig.Spawn(id, transform, paint, _gm.CurrentStage.isNightMode);
            _rig.gameObject.SetActive(_shown);
            _body = _rig.body; _wheels.Clear(); _wheels.AddRange(_rig.wheels); _tailL = _tailR = _rig.tail; _sirenL = _rig.sirenL; _sirenR = _rig.sirenR;
            _half = _rig.length * 0.5f; _wr = _rig.wheelRadius;
            _box.center = new Vector3(0, _rig.height * 0.5f + 0.12f, 0); _box.size = new Vector3(_rig.width, _rig.height - 0.24f, _rig.length);
            if (Kind != CarKind.Normal) return;
            _cruise = UnityEngine.Random.Range(8.2f, 11.6f) * (id[1] == '3' ? 0.9f : 1f);
            _space = UnityEngine.Random.Range(0.8f, 2.2f);
        }
        private float _space = 1.2f, _yield, _yielding, _flash;
        private float _wr = 0.3f;

        /// <summary>Colours that belong to the vehicle, not to its owner.</summary>
        public static string FixedPaint(string id) => id.StartsWith("07") ? "#CE2029" : id.StartsWith("09") ? "#26335E" : id.StartsWith("10") ? "#F0EDE4" : "#F3F4F2";

        private static Material Tail(bool on) => CyclawPalette.GetLitMaterial(on ? "TailOn" : "TailOff", CyclawPalette.Hex("#C8202E"), 0.6f, 0f, CyclawPalette.Hex("#FF2030") * (on ? 3.5f : 0.35f));
        private static Material SirenMat(float e) => CyclawPalette.GetLitMaterial("Siren" + Mathf.RoundToInt(e * 10), CyclawPalette.DangerRed, 0.7f, 0f, CyclawPalette.DangerRed * e);

        // ---------- Driving ----------
        private void Show(bool on)
        {
            if (_shown == on) return;
            _shown = on;
            _rig.gameObject.SetActive(on);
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

            if (_flash > 0f) { _flash -= dt; _rig.Lights(_gm.CurrentStage.isNightMode || _flash > 0f && Mathf.Repeat(_flash, 0.36f) > 0.16f); }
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
                float g = d - _half - o._half - _space;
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
                    // Green, but somebody who came late is still crossing: let them clear the middle first
                    if (!stop && d > -0.3f && d < 14f && _dir.StillCrossing(st)) stop = true;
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

            // A hand is out: let the rider go first. Following cars stay behind, the others stop and flash "after you"
            if (!IsEmergency && _gm.player.IsHandOut && lp.z > _half && lp.z < 44f && Mathf.Abs(lp.x) < 8.5f && Mathf.Abs(lp.y) < 3f && _yield < 16f)
            {
                bool sameWay = Vector3.Dot(_gm.player.transform.forward, transform.forward) > 0.5f && _gm.player.CurrentSpeed > 0.8f;
                float stop = lp.z - _half - (sameWay ? 3.5f : 5f);
                if (stop > _v * _v / 9f - 0.5f || _v < 1f)
                {
                    gap = Mathf.Min(gap, Mathf.Max(0f, stop)); playerAhead = false; _yielding = 0.4f;
                    if (_v < 0.4f) { if (_yield <= 0f && !sameWay) { _flash = 1.1f; _gm.CarYielded(); } _yield += dt; }
                }
            }
            else if (!_gm.player.IsHandOut) _yield = Mathf.Max(0f, _yield - dt * 4f);
            _yielding -= dt;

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
            _retry = Time.time + UnityEngine.Random.Range(0.4f, 1.1f);
            if (!_road.MayEnter(_way)) return;
            float w = _road.playerWay;
            // On the rider's road cars come from behind or from far ahead, on the others from either side
            float d = _road.playerOff > 45f ? UnityEngine.Random.Range(-170f, 170f) : _way == _road.playerWay ? (UnityEngine.Random.value < 0.8f ? -80f : 190f) : 195f;
            float s = _road.playerS + (d + UnityEngine.Random.Range(-12f, 12f)) * w;
            if (s < 8f || s > _path.Length - 8f) return;
            if (!Unseen(_path.Sample(s, 0f, out _), 62f) || !_dir.Free(this, s)) return;
            _road.Entered(_way);
            if (Kind == CarKind.Normal) { _lat = -_road.lanes[UnityEngine.Random.Range(0, _road.lanes.Length)] * _way; if (!_dir.Free(this, s)) return; Dress(); }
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
            _spin = (_spin + _v / _wr * Mathf.Rad2Deg * dt) % 360f;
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
