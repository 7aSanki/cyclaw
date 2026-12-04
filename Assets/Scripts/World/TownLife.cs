using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Life on every street of the town in free roam: residents, cyclists, small cars and cats in a ring around the rider.
    /// Nobody appears or vanishes in view; everyone stays out of walls and out of each other.
    /// </summary>
    public class TownLife : MonoBehaviour
    {
        private const int Walkers = 24, Riders = 5, CarsMax = 6, Cats = 5;
        private CyclawGameManager _gm;
        private readonly List<Resident> _people = new List<Resident>();
        private readonly List<TownCar> _cars = new List<TownCar>();
        private readonly List<TownCat> _cats = new List<TownCat>();
        private int _next;

        public CyclawGameManager Gm => _gm;

        public void Begin(CyclawGameManager gm)
        {
            _gm = gm;
            if (KoganeiTown.Instance == null) return;
            KoganeiTown.Instance.Read();
            for (int i = 0; i < Walkers + Riders; i++)
            {
                var g = new GameObject(i < Walkers ? "Resident" : "Cyclist") { layer = CyclawLayers.Actor };
                g.transform.SetParent(transform, false);
                var r = g.AddComponent<Resident>();
                r.Build(this, 900 + i, i >= Walkers);
                _people.Add(r);
            }
            for (int i = 0; i < CarsMax; i++)
            {
                var g = new GameObject("LocalCar") { layer = CyclawLayers.Car };
                g.transform.SetParent(transform, false);
                var c = g.AddComponent<TownCar>();
                c.Build(this, i);
                _cars.Add(c);
            }
            for (int i = 0; i < Cats; i++)
            {
                var g = new GameObject("TownCat") { layer = CyclawLayers.Actor };
                g.transform.SetParent(transform, false);
                var c = g.AddComponent<TownCat>();
                c.Build(this, i);
                _cats.Add(c);
            }
            // Each one is solid before the next looks for a free spot
            foreach (var c in _cars) { c.Relocate(35f); Physics.SyncTransforms(); }
            foreach (var p in _people) { p.Relocate(12f); Physics.SyncTransforms(); }
            foreach (var c in _cats) { c.Relocate(12f); Physics.SyncTransforms(); }
        }

        /// <summary>A short street has room for one car only; two would block each other at its end.</summary>
        public bool Taken(KoganeiTown.Street st, TownCar me, float at)
        {
            bool small = st.to - st.from < 130f;
            // Also a place somebody is still driving to is taken
            foreach (var c in _cars) if (c != me && c.Street == st && (small || Mathf.Abs(c.Along - at) < 12f)) return true;
            return false;
        }

        /// <summary>Behind the camera or far enough away that popping in cannot be seen.</summary>
        public bool Hidden(Vector3 p)
        {
            var cam = _gm.cameraRig.transform;
            Vector3 to = p - cam.position;
            float d = to.magnitude;
            if (d > 85f) return true;
            if (Vector3.Dot(to / Mathf.Max(0.1f, d), cam.forward) < 0.25f && d > 14f) return true;
            return d > 22f && Physics.Linecast(cam.position, p + Vector3.up * 1.3f, CyclawLayers.WorldMask);
        }

        private void Update()
        {
            if (_gm == null || !_gm.WorldLive || _people.Count == 0) return;
            // One check per frame is plenty
            _next = (_next + 1) % (_people.Count + _cars.Count + _cats.Count);
            Vector3 p = _gm.player.transform.position;
            MonoBehaviour who = _next < _people.Count ? _people[_next] : _next < _people.Count + _cars.Count ? _cars[_next - _people.Count] : (MonoBehaviour)_cats[_next - _people.Count - _cars.Count];
            float far = (who.transform.position - p).magnitude;
            if (who is TownCar lost && lost.Lost) { lost.Relocate(45f); return; }
            if (far < (who is TownCar ? 125f : 95f) || !Hidden(who.transform.position)) return;
            if (who is Resident r) r.Relocate(30f); else if (who is TownCar c) c.Relocate(45f); else ((TownCat)who).Relocate(25f);
        }

        private static readonly string[] Lines =
        {
            "いい天気だねえ", "自転車は車道の左側だよ", "あさひで新しい自転車を見てきたの", "夜はライトをつけてね", "東八道路は車が多いから気をつけて",
            "この道、猫がよく飛び出すんだ", "ヘルメット似合ってるね！", "止まれでは ちゃんと止まってえらいね", "セブンの肉まん、おいしいよ", "救急車が来たら 左に寄ってね",
            "駅まで坂道だから がんばって！", "ごみ出しは朝8時までだよ", "丸源のラーメン食べた？", "歩道では歩行者が優先だよ", "スマホは止まってから見るんだよ", "小金井の空は広いでしょう"
        };

        public string SomeoneToTalkTo(Vector3 p, out System.Action talk)
        {
            talk = null;
            Resident best = null;
            float d = 3.4f;
            foreach (var r in _people) { float q = (r.transform.position - p).magnitude; if (q < d && !r.Cyclist) { d = q; best = r; } }
            if (best == null) return null;
            talk = () => best.Greet();
            return Lines[best.LineIndex % Lines.Length];
        }
    }

    /// <summary>Someone who lives here: walks or cycles along the side of the streets and turns into the next one at corners.</summary>
    public class Resident : MonoBehaviour, IRoadActor
    {
        private TownLife _life;
        private ChunkyCharacter _body;
        private KoganeiTown.Street _st;
        private BikeRig _bike;
        private float _s, _side, _dir, _speed, _pause, _aside, _hop, _blocked, _greet, _cruise, _reach;
        private Vector3 _vel, _hopDir;
        public bool Cyclist { get; private set; }
        public int LineIndex { get; private set; }
        public Vector3 Velocity => _vel;

        public void Build(TownLife life, int seed, bool cyclist)
        {
            _life = life;
            Cyclist = cyclist;
            LineIndex = seed * 7;
            var rng = new System.Random(seed);
            var look = rng.NextDouble() < 0.18 && !cyclist ? CharacterLook.SchoolKid(rng) : CharacterLook.RandomCitizen(rng);
            if (cyclist)
            {
                look.gear = HeadGear.Helmet; look.scale = 0.95f;
                var prefab = Resources.Load<GameObject>("Cyclaw/Bikes/" + CyclawBikes.All[1 + seed % (CyclawBikes.All.Length - 1)].id);
                if (prefab != null) _bike = Instantiate(prefab, transform).GetComponent<BikeRig>();
                if (_bike != null) _bike.Paint(CyclawPalette.Hex(CyclawWardrobe.Slots[(int)WardrobeSlot.Bike].colours[rng.Next(8)]));
                else Cyclist = false;
                if (_bike != null) _reach = _bike.ExtraLean;
            }
            _body = ChunkyCharacter.Create(transform, look);
            _cruise = Cyclist ? 3.4f + (float)rng.NextDouble() : 0.95f + (float)rng.NextDouble() * 0.5f;
            var c = gameObject.AddComponent<CapsuleCollider>();
            c.center = new Vector3(0, 0.8f, 0); c.height = 1.6f; c.radius = Cyclist ? 0.32f : 0.24f;
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
        }

        public void Relocate(float min)
        {
            for (int i = 0; i < 12; i++)
            {
                if (!KoganeiTown.Instance.RandomStreetSpot(_life.Gm.player.transform.position, min, 88f, 9f, out var st, out float s)) continue;
                float side = Random.value < 0.5f ? -1f : 1f;
                Vector3 p = Spot(st, s, side, 0f, out Vector3 f);
                if (Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.3f, 0.32f, CyclawLayers.WorldMask | CyclawLayers.ActorMask)) continue;
                if (min > 20f && !_life.Hidden(p)) continue;
                _st = st; _s = s; _side = side; _aside = _blocked = _hop = 0f;
                _dir = Cyclist ? -side : Random.value < 0.5f ? -1f : 1f; // cyclists keep left
                transform.SetPositionAndRotation(p, Quaternion.LookRotation(f * _dir));
                gameObject.SetActive(true);
                return;
            }
            if (_st == null) gameObject.SetActive(false);
        }

        private Vector3 Spot(KoganeiTown.Street st, float s, float side, float extra, out Vector3 f)
        {
            float lat = Mathf.Max(0.7f, st.width * 0.5f - (Cyclist ? 1.0f : 0.55f)) + extra;
            return _life.Gm.mapAnchor.SnapToGround(st.path.Sample(s, side * lat, out f), 2.2f);
        }

        public void Greet() { _greet = 2.6f; _pause = Mathf.Max(_pause, 2.6f); _body.Happy(2.6f); LineIndex++; }

        private void Update()
        {
            var gm = _life.Gm;
            if (gm == null || !gm.WorldLive || _st == null) return;
            float dt = Time.deltaTime;
            Vector3 before = transform.position, pl = gm.player.transform.position, to = pl - before;
            to.y = 0f;
            float d = to.magnitude;
            bool near = d < 90f;
            if (_body.gameObject.activeSelf != near) { _body.gameObject.SetActive(near); if (_bike != null) _bike.gameObject.SetActive(near); }
            if (!near) return;

            if (_hop > 0f) { Hop(dt); return; }
            _greet -= dt;

            // A rider coming close: step to the edge and look
            bool coming = d < 8f && gm.player.CurrentSpeed > 1.5f && Vector3.Dot(gm.player.transform.forward, -to.normalized) > 0.55f;
            _aside = Mathf.MoveTowards(_aside, coming ? 0.35f : 0f, dt * 1.6f);
            Vector3 at = Spot(_st, _s, _side, _aside, out Vector3 f), ahead = f * _dir;

            bool wall = Physics.SphereCast(before + Vector3.up * 0.8f - ahead * 0.15f, 0.24f, ahead, out _, Cyclist ? 1.8f : 0.9f, CyclawLayers.WorldMask);
            bool someone = Physics.CheckSphere(before + Vector3.up * 0.8f + ahead * (Cyclist ? 1.5f : 0.8f), 0.26f, CyclawLayers.ActorMask) || (d < 2.2f && Vector3.Dot(ahead, to.normalized) > 0.4f);
            if (_pause > 0f) _pause -= dt;
            else if (!Cyclist && Random.value < dt * 0.03f) _pause = Random.Range(1.5f, 5f);
            float want = _pause > 0f || wall || someone ? 0f : _cruise;
            _speed = Mathf.MoveTowards(_speed, want, dt * (want < _speed ? 6f : 2f));
            _blocked = wall || someone ? _blocked + dt : 0f;
            if (_blocked > 2.4f) { _dir = -_dir; if (Cyclist) _side = -_side; _blocked = 0f; }

            _s += _dir * _speed * dt;
            if (_s < _st.from + 1.5f || _s > _st.to - 1.5f) Corner();
            float k = Mathf.Max(2.6f, _speed * 1.6f) * dt;
            Vector3 p = Vector3.MoveTowards(new Vector3(before.x, 0, before.z), new Vector3(at.x, 0, at.z), k);
            p.y = Mathf.Lerp(before.y, at.y, 1f - Mathf.Exp(-12f * dt));
            transform.position = PushOut(p);
            Vector3 face = _greet > 0f && d > 0.3f ? to.normalized : ahead;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), 1f - Mathf.Exp(-6f * dt));
            _vel = (p - before) / Mathf.Max(dt, 0.0001f);
            _vel.y = 0f;
            Pose(dt);

            float yaw = d < 11f ? Vector3.SignedAngle(transform.forward, to, Vector3.up) : 0f;
            _body.LookYaw(Mathf.Abs(yaw) > 115f ? 0f : Mathf.Clamp(yaw, -75f, 75f));
            if (_greet > 0f) _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(0.22f + Mathf.Sin(Time.time * 10f) * 0.1f, 0.40f, 0.16f), Vector3.right);
        }

        private static readonly Collider[] Solids = new Collider[6];
        private CapsuleCollider _capsule;

        private Vector3 PushOut(Vector3 p)
        {
            if (_capsule == null) _capsule = GetComponent<CapsuleCollider>();
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.45f, p + Vector3.up * 1.2f, 0.26f, Solids, CyclawLayers.WorldMask | CyclawLayers.CarMask);
            for (int i = 0; i < n; i++)
            {
                // Open house meshes cannot be separated; those are avoided by the look-ahead instead
                if (Solids[i] is MeshCollider m && !m.convex) continue;
                if (!Physics.ComputePenetration(_capsule, p, transform.rotation, Solids[i], Solids[i].transform.position, Solids[i].transform.rotation, out Vector3 dir, out float dist)) continue;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) p += dir.normalized * Mathf.Min(dist + 0.03f, 0.25f);
            }
            return p;
        }

        private void Pose(float dt)
        {
            if (_bike == null) { if (_speed > 0.08f) _body.PoseWalk(_speed, dt); else _body.PoseIdle(Time.time + LineIndex); return; }
            _bike.Roll(_speed, dt, _speed > 0.3f);
            _body.PoseRide(_bike.seatPoint.position, _bike.pedalL.position, _bike.pedalR.position, _bike.gripL.position, _bike.gripR.position, 14f + _reach, 0f, 0f, 0f, _speed < 0.2f);
        }

        // End of the street: carry on into any street that meets it, otherwise turn round
        private void Corner()
        {
            _s = Mathf.Clamp(_s, _st.from + 1.6f, Mathf.Max(_st.from + 1.7f, _st.to - 1.6f));
            Vector3 end = _st.path.Sample(_s, 0f, out _);
            KoganeiTown.Street pick = null;
            float at = 0f;
            int seen = 0;
            foreach (var o in KoganeiTown.Instance.Streets)
            {
                if (o == _st || o.width > 9f || o.to - o.from < 8f || (o.pts[0] - end).sqrMagnitude > 90000f) continue;
                float q = o.path.Project(end, out float off);
                if (off > 5.5f) continue;
                if (Random.Range(0, ++seen) == 0) { pick = o; at = q; }
            }
            if (pick != null)
            {
                _st = pick;
                _s = Mathf.Clamp(at, pick.from + 2f, pick.to - 2f);
                _dir = _s < pick.from + 12f ? 1f : _s > pick.to - 12f ? -1f : Random.value < 0.5f ? 1f : -1f;
                if (Cyclist) _side = -_dir;
            }
            else { _dir = -_dir; if (Cyclist) _side = -_side; }
        }

        private void Hop(float dt)
        {
            _hop -= dt;
            float t = 1.3f - _hop;
            if (t < 0.35f && !Physics.Raycast(transform.position + Vector3.up * 0.7f, _hopDir, 0.6f, CyclawLayers.WorldMask)) transform.position += _hopDir * (3.2f * dt);
            if (_bike == null) _body.transform.localPosition = new Vector3(0, t < 0.4f ? Mathf.Sin(t / 0.4f * Mathf.PI) * 0.42f : 0f, 0);
            if (_bike == null) { _body.PoseIdle(Time.time); _body.PoseArmLocal(-1, _body.ShoulderLocal(-1) + new Vector3(-0.3f, 0.45f, 0.05f), Vector3.left); _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(0.3f, 0.45f, 0.05f), Vector3.right); }
            else { _speed = 0f; Pose(dt); }
            _vel = Vector3.zero;
        }

        public void OnHitByPlayer(BicycleController player)
        {
            _hopDir = transform.position - player.transform.position; _hopDir.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, player.transform.forward);
            _hopDir = (_hopDir.normalized * 0.4f + side * Mathf.Sign(Vector3.Dot(side, _hopDir) + 0.001f)).normalized;
            _hop = 1.3f;
            _body.Shock(1.6f);
            CyclawAudio.Instance?.PlayYelp(1f);
        }
    }

    /// <summary>A small car that lives on the back streets: slow and polite. At a main road it waits for a gap, turns left and drives off with the traffic.</summary>
    public class TownCar : MonoBehaviour, IRoadActor
    {
        private TownLife _life;
        private KoganeiTown.Street _st;
        private float _s, _dir = 1f, _v, _wait, _honk;
        private readonly List<Transform> _wheels = new List<Transform>();
        private static readonly RaycastHit[] Hits = new RaycastHit[6];
        private static readonly Collider[] Near = new Collider[6];
        private BoxCollider _box;
        private float _wr = 0.28f;
        public KoganeiTown.Street Street => _st;
        public float Along => _s;
        private TrafficRoad _road; // set while it drives on a main road
        private float _joined, _way, _shift; // road distance = _shift + _way * _s
        private string _why = "";
        private float _polite;
        /// <summary>For the traffic audit.</summary>
        public string State => $"s{_s:0.0}/{(_st != null ? _st.path.Length : 0):0} w{(_st != null ? _st.width : 0):0.0} st{(_st != null ? _st.GetHashCode() % 1000 : 0)} dir{_dir} v{_v:0.0} wait{_wait:0.0} {(_road != null ? "main" : _why)}";
        public Vector3 Velocity => transform.forward * _v;

        public void Build(TownLife life, int look)
        {
            _life = life;
            string id = look % 3 == 2 ? "03_JP_Kei_Truck" : "02_JP_Kei_TallWagon";
            var rig = VehicleRig.Spawn(id, transform, look % 3 == 2 ? "#F1F2EF" : VehicleRig.Paints[(look * 4 + 1) % VehicleRig.Paints.Length], life.Gm.CurrentStage.isNightMode);
            _wheels.AddRange(rig.wheels); _wr = rig.wheelRadius;
            var c = gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3(0, 0.95f, 0); c.size = new Vector3(1.48f, 1.5f, 3.4f);
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
        }

        public void Relocate(float min)
        {
            Physics.SyncTransforms(); // see cars where they are now, not where they were at the last physics step
            for (int i = 0; i < 10; i++)
            {
                if (!KoganeiTown.Instance.RandomStreetSpot(_life.Gm.player.transform.position, min, 115f, 8.5f, out var st, out float s) || st.main || st.closed || st.width < 4.4f || st.to - st.from < 40f || s < st.from + 4f || s > st.to - 4f || _life.Taken(st, this, s)) continue;
                float dir = Random.value < 0.5f ? -1f : 1f;
                Vector3 p = Pos(st, s, dir, out Vector3 f);
                Quaternion q = Quaternion.LookRotation(f * dir);
                if (Physics.CheckBox(p + Vector3.up * 1.1f, new Vector3(0.85f, 0.6f, 1.9f), q, CyclawLayers.WorldMask | CyclawLayers.ActorMask) || !_life.Hidden(p)) continue;
                _st = st; _s = s; _dir = dir; _v = 2f; _wait = 0f; _road = null;
                transform.SetPositionAndRotation(p, q);
                gameObject.SetActive(true);
                Physics.SyncTransforms();
                return;
            }
            if (_st == null) gameObject.SetActive(false);
        }
        public bool Lost => _st == null;

        private Vector3 Pos(KoganeiTown.Street st, float s, float dir, out Vector3 f)
        {
            Vector3 p = st.path.Sample(s, -dir * st.width * 0.22f, out f);
            _life.Gm.mapAnchor.RoadY(p + Vector3.up * 2.6f, 9f, out p.y);
            return p;
        }

        private void Update()
        {
            var gm = _life.Gm;
            if (gm == null || !gm.WorldLive || _st == null) return;
            float dt = Time.deltaTime, left = _dir > 0f ? _st.to - _s : _s - _st.from, gap = left - 3.5f;
            int n = Physics.BoxCastNonAlloc(transform.position + Vector3.up * 0.9f + transform.forward * 1.3f, new Vector3(0.74f, 0.45f, 0.1f), transform.forward, Hits, transform.rotation, 9f, CyclawLayers.ActorMask | CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Hits[i].collider.gameObject != gameObject && Hits[i].normal.y < 0.6f) gap = Mathf.Min(gap, Hits[i].distance - 0.8f);
            Vector3 lp = transform.InverseTransformPoint(gm.player.transform.position);
            if (lp.z > 0f && lp.z < 12f && Mathf.Abs(lp.x) < 1.25f) gap = Mathf.Min(gap, lp.z - 3.1f);
            else if (lp.z > -1f && lp.z < 7f && Mathf.Abs(lp.x) < 2.2f) gap = Mathf.Min(gap, 1.6f); // crawls past a rider
            if (gm.player.IsHandOut && lp.z > 1.8f && lp.z < 24f && Mathf.Abs(lp.x) < 7f && _polite < 14f) { gap = Mathf.Min(gap, Mathf.Max(0f, lp.z - 6f)); if (_v < 0.3f) { if (_polite <= 0f) gm.CarYielded(); _polite += dt; } }
            else if (!gm.player.IsHandOut) _polite = Mathf.Max(0f, _polite - dt * 4f);
            if (_road != null) { MainRoad(ref gap); if (_road == null) return; }
            _v = Mathf.MoveTowards(_v, Mathf.Min(_road != null && _s > _joined ? 8.2f : 4.4f, Mathf.Sqrt(Mathf.Max(0f, 5f * gap))), dt * 5f);
            _wait = _v < 0.1f ? _wait + dt : 0f;
            _honk -= dt;
            if (_wait > 2.5f && lp.z > 0f && lp.z < 6f && Mathf.Abs(lp.x) < 1.2f && _honk <= 0f) { _honk = 7f; CyclawAudio.Instance?.PlayHorn(transform.position); }
            if (_road == null && _wait > 0.8f && left < 6f) Turn();
            else if (_wait > 9f && _life.Hidden(transform.position)) { Relocate(45f); return; }

            _s += _dir * _v * dt;
            Vector3 at = Pos(_st, _s, _dir, out Vector3 f), p = transform.position;
            Vector3 q = Vector3.MoveTowards(new Vector3(p.x, 0, p.z), new Vector3(at.x, 0, at.z), Mathf.Max(0.5f, _v * 1.5f) * dt);
            q.y = Mathf.Lerp(p.y, at.y, 1f - Mathf.Exp(-12f * dt));
            if (_v > 0.05f && Physics.CheckBox(q + Vector3.up * 1.2f, new Vector3(0.66f, 0.4f, 1.5f), transform.rotation, CyclawLayers.WorldMask)) { _v = 0f; if (_life.Hidden(p)) Relocate(45f); return; }
            // Never turn or roll into another car, and ease apart if one got too close
            if (_box == null) _box = GetComponent<BoxCollider>();
            Vector3 nf = transform.forward; nf.y = 0f;
            Quaternion now = transform.rotation, next = _v > 0.05f ? Quaternion.LookRotation(Vector3.Slerp(nf.normalized, f * _dir, 1f - Mathf.Exp(-3.5f * dt))) : now;
            int k = Physics.OverlapBoxNonAlloc(q + Vector3.up * 1.0f, new Vector3(1.0f, 0.4f, 2.0f), Near, next, CyclawLayers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < k; i++)
            {
                if (Near[i].gameObject == gameObject) continue;
                Transform o = Near[i].transform;
                if (!Physics.ComputePenetration(_box, q, next, Near[i], o.position, o.rotation, out _, out float after)) continue;
                float before = Physics.ComputePenetration(_box, p, now, Near[i], o.position, o.rotation, out Vector3 away, out float d0) ? d0 : 0f;
                if (before > 0.02f) { away.y = 0f; transform.position = p + away.normalized * Mathf.Min(before, 0.7f * dt); }
                if (after <= before - 0.0005f) continue;
                _s -= _dir * _v * dt; _v = 0f; return;
            }
            transform.position = q;
            if (_v > 0.05f)
            {
                // Nose and tail both stand on the street
                Vector3 nose = next * Vector3.forward;
                gm.mapAnchor.RoadY(q + nose * 1.15f + Vector3.up * 2.2f, 8f, out float y0); gm.mapAnchor.RoadY(q - nose * 1.15f + Vector3.up * 2.2f, 8f, out float y1);
                float mid = (y0 + y1) * 0.5f;
                if (Mathf.Abs(mid - q.y) < 0.6f) { q.y = mid; transform.position = q; }
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(nose * 2.3f + Vector3.up * Mathf.Clamp(y0 - y1, -0.7f, 0.7f)), 1f - Mathf.Exp(-12f * dt));
            }
            foreach (var w in _wheels) w.Rotate(_v / _wr * Mathf.Rad2Deg * dt, 0, 0, Space.Self);
        }

        // Signals, crossings and stop lines count here too; once out of sight the car starts again somewhere else
        private void MainRoad(ref float gap)
        {
            foreach (var st in _road.stops)
            {
                float line = _way > 0f ? st.fwd : st.back; if (float.IsNaN(line)) continue;
                float d = (line - _shift - _way * _s) * _way - 1.7f; if (d < -0.8f || d > 45f) continue;
                bool stop = st.lights != null ? st.lights.Of(st.cross) == SignalColor.Red || st.lights.Of(st.cross) == SignalColor.Yellow && d > _v * _v / 7f
                    : st.signal != null ? st.signal.Color == SignalColor.Red || st.signal.Color == SignalColor.Yellow && d > _v * _v / 7f
                    : st.crossing != null ? st.crossing.Occupied : st.works != null && st.works.Holds(_way > 0f == st.dir > 0);
                if (stop) gap = Mathf.Min(gap, d + 0.2f);
            }
            bool ends = _s > _st.to - 12f;
            if (ends || _s > _joined + 35f && _life.Hidden(transform.position)) Relocate(45f);
            if (ends && _road != null) { _road = null; gameObject.SetActive(false); _st = null; }
        }

        private bool Join(Vector3 end)
        {
            var dirn = _life.Gm.Traffic; if (dirn == null) return false;
            foreach (var r in dirn.Roads)
            {
                float s = r.path.Project(end, out float off); if (off > r.halfHint + 7f) continue;
                Vector3 c = r.path.Sample(s, 0f, out Vector3 f), side = end - c; side.y = 0f;
                float sd = Mathf.Sign(Vector3.Dot(side, Vector3.Cross(Vector3.up, f))), way = -sd, lane = r.lanes[0], to = s + way * 9f; // left turn into the near lane
                if (to < 20f || to > r.path.Length - 20f) continue;
                foreach (var o in dirn.Cars) { if (!o.OnRoad || o.Road != r || o.Way != (int)way || Mathf.Abs(o.Lateral - sd * lane) > 2.4f) continue; float d = (o.PathS - s) * way; float ov = o.Velocity.magnitude; if (d > (ov < 0.6f ? -3f : -8f - ov * 2.2f) && d < 12.5f) { _why = $"car at {d:0} v{ov:0}"; return true; } }
                // Straight out of the street, then a left turn in a curve, then along the lane
                Vector3 here = transform.position, ahead = transform.forward; ahead.y = 0f; ahead.Normalize();
                Vector3 L(float at) { Vector3 w = r.path.Sample(at, sd * lane, out _); _life.Gm.mapAnchor.RoadY(w + Vector3.up * 2.6f, 9f, out w.y); return w; }
                Vector3 lp = L(s), ln = f * way, between = lp - here; float den = ahead.x * ln.z - ahead.z * ln.x;
                if (Mathf.Abs(den) < 0.35f) continue;
                float run = (between.x * ln.z - between.z * ln.x) / den; if (run < 2f || run > 24f) continue;
                Vector3 corner = here + ahead * run; float at0 = r.path.Project(corner, out _) + way * 7f;
                if (at0 < 30f || at0 > r.path.Length - 30f) continue;
                Vector3 e0 = here + ahead * Mathf.Max(0.5f, run - 6.5f), e1 = L(at0);
                var pts = new List<Vector3> { here, e0 };
                for (int i = 1; i <= 6; i++) { float t = i / 6f; pts.Add(Vector3.Lerp(Vector3.Lerp(e0, corner, t), Vector3.Lerp(corner, e1, t), t)); }
                float curve = 0f; for (int i = 1; i < pts.Count; i++) curve += Vector3.Distance(new Vector3(pts[i].x, 0, pts[i].z), new Vector3(pts[i - 1].x, 0, pts[i - 1].z));
                for (float q = at0 + way * 5f; q > 10f && q < r.path.Length - 10f && Mathf.Abs(q - at0) < 420f; q += way * 5f) pts.Add(L(q));
                var drive = new RoadPath(pts);
                for (float d = 1f; d < curve + 2f; d += 1.2f)
                {
                    Vector3 w = drive.Sample(d, 0f, out Vector3 g); _life.Gm.mapAnchor.RoadY(w + Vector3.up * 2.6f, 9f, out w.y);
                    foreach (var hit in Physics.OverlapBox(w + Vector3.up * 1.25f, new Vector3(0.74f, 0.4f, 1.6f), Quaternion.LookRotation(g), CyclawLayers.CarMask | CyclawLayers.WorldMask)) // for people it stops on the way, as always
                    {
                        if (hit.gameObject == gameObject) continue;
                        _why = $"{hit.name} on the curve";
                        if ((1 << hit.gameObject.layer & CyclawLayers.ActorMask) != 0) return true;
                        _st.closed = true; return false;
                    }
                }
                if ((_life.Gm.player.transform.position - e1).sqrMagnitude < 81f) { _why = "the rider"; return true; } // a rider comes first
                _road = r; _way = way; _shift = at0 - way * curve; _joined = curve;
                _st = new KoganeiTown.Street { width = 0.01f, from = 0f, to = drive.Length, path = drive, main = true };
                _s = 0f; _dir = 1f; _wait = 0f;
                return true;
            }
            return false;
        }

        private void Turn()
        {
            Physics.SyncTransforms();
            Vector3 end = _st.path.Sample(_dir > 0f ? _st.to : _st.from, 0f, out _);
            foreach (var o in KoganeiTown.Instance.Streets)
            {
                if (o == _st || o.main || o.closed || o.width > 8.5f || o.width < 4.4f || o.to - o.from < 30f || (o.pts[0] - end).sqrMagnitude > 90000f) continue;
                float s = o.path.Project(end, out float off);
                if (off > 4f || Random.value < 0.3f || _life.Taken(o, this, s)) continue;
                float dir = s < o.from + 15f ? 1f : s > o.to - 15f ? -1f : Random.value < 0.5f ? 1f : -1f;
                // The new lane has to be free
                Vector3 p = Pos(o, s + dir * 5f, dir, out Vector3 f);
                int solid = CyclawLayers.ActorMask | CyclawLayers.WorldMask;
                Quaternion q = Quaternion.LookRotation(f * dir);
                if (Physics.CheckBox(p + Vector3.up * 1.2f, new Vector3(0.85f, 0.5f, 1.8f), q, solid)) continue;
                // ... and so has the sweep round the corner
                Vector3 mid = (p + transform.position) * 0.5f;
                bool clear = true;
                foreach (var hit in Physics.OverlapBox(mid + Vector3.up * 1.2f, new Vector3(0.85f, 0.5f, 1.8f), Quaternion.Slerp(transform.rotation, q, 0.5f), solid)) if (hit.gameObject != gameObject) clear = false;
                if (!clear) continue;
                _st = o; _s = s + dir * 4.5f; _dir = dir; _wait = 0f;
                return;
            }
            if (_life.Hidden(transform.position)) { Relocate(45f); return; }
            if (Join(end) || _wait < 5f) return; // joined, or waiting for a gap
            if (_life.Taken(_st, this, _s - _dir * 8f)) return;
            // Nowhere to go and somebody is watching: turn round in the street
            Vector3 u = Pos(_st, _s - _dir * 4f, -_dir, out _);
            foreach (var hit in Physics.OverlapBox(u + Vector3.up * 1.2f, new Vector3(1.0f, 0.5f, 2.2f), transform.rotation, CyclawLayers.ActorMask | CyclawLayers.WorldMask)) if (hit.gameObject != gameObject) return;
            _dir = -_dir; _s += _dir * 3f; _wait = 0f;
        }

        public void OnHitByPlayer(BicycleController player) { _v = 0f; CyclawAudio.Instance?.PlayHorn(transform.position); }
    }

    /// <summary>Sits by a wall, watches you, and trots off when you get too close.</summary>
    public class TownCat : MonoBehaviour, IRoadActor
    {
        private TownLife _life;
        private Transform _cat, _tail;
        private Transform[] _legs;
        private float _run, _t;
        private Vector3 _dir = Vector3.forward;
        public Vector3 Velocity => _run > 0f ? _dir * 3.6f : Vector3.zero;

        public void Build(TownLife life, int i)
        {
            _life = life;
            string[] fur = { "#F0943A", "#3A3B42", "#F4EFE6", "#9A8F86", "#C98A55" };
            _cat = KoganeiCatHazard.BuildCat(transform, fur[i % fur.Length], out _legs, out _tail);
            var c = gameObject.AddComponent<SphereCollider>(); c.center = new Vector3(0, 0.45f, 0); c.radius = 0.28f;
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
        }

        public void Relocate(float min)
        {
            for (int i = 0; i < 10; i++)
            {
                if (!KoganeiTown.Instance.RandomStreetSpot(_life.Gm.player.transform.position, min, 80f, 7f, out var st, out float s)) continue;
                Vector3 p = _life.Gm.mapAnchor.SnapToGround(st.path.Sample(s, (Random.value < 0.5f ? -1f : 1f) * (st.width * 0.5f + 0.1f), out Vector3 f), 2.2f);
                if (Physics.CheckSphere(p + Vector3.up * 0.55f, 0.3f, CyclawLayers.WorldMask | CyclawLayers.ActorMask) || (min > 20f && !_life.Hidden(p))) continue;
                transform.SetPositionAndRotation(p, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                _run = 0f;
                return;
            }
        }

        private void Update()
        {
            if (_life.Gm == null || !_life.Gm.WorldLive) return;
            float dt = Time.deltaTime;
            _t += dt;
            Vector3 to = _life.Gm.player.transform.position - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > 90f) return;
            if (_run <= 0f && d < 4.5f && _life.Gm.player.CurrentSpeed > 0.8f)
            {
                _run = 1.7f;
                CyclawAudio.Instance?.PlayMeow();
                // Away from the rider, into whatever gap is free
                for (int k = 0; k < 8; k++)
                {
                    _dir = Quaternion.Euler(0, (k % 2 == 0 ? 1 : -1) * (k + 1) / 2 * 35f, 0) * -to.normalized;
                    if (!Physics.SphereCast(transform.position + Vector3.up * 0.5f, 0.22f, _dir, out _, 3f, CyclawLayers.WorldMask | CyclawLayers.ActorMask)) break;
                }
            }
            if (_run > 0f)
            {
                _run -= dt;
                if (!Physics.SphereCast(transform.position + Vector3.up * 0.5f, 0.2f, _dir, out _, 0.5f, CyclawLayers.WorldMask | CyclawLayers.ActorMask))
                    transform.position = _life.Gm.mapAnchor.SnapToGround(transform.position + _dir * (3.6f * dt), 0.8f);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_dir), 1f - Mathf.Exp(-12f * dt));
            }
            for (int i = 0; i < 4; i++) _legs[i].localRotation = Quaternion.Euler(_run > 0f ? Mathf.Sin(_t * 22f + (i < 2 ? 0f : 2.4f)) * 48f : 0f, 0, 0);
            _tail.localRotation = Quaternion.Euler(_run > 0f ? -70f : -20f, 0, Mathf.Sin(Time.time * 3f) * 18f);
        }

        public void OnHitByPlayer(BicycleController player) { _run = 1.7f; CyclawAudio.Instance?.PlayMeow(); }
    }
}
