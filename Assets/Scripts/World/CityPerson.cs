using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// A resident of Koganei. Either strolls along the pavement or waits at a crossing
    /// (signalled: walks on their green; unsignalled: steps out when the rider gets close).
    /// </summary>
    public class CityPerson : MonoBehaviour, IRoadActor
    {
        private enum Mode { Stroll, Crosser }
        private float _blocked, _drift;
        // Two walking lanes between the railing (kerb side) and the trees (far side): keep left of oncoming people
        private float Lane(float dir) => _gm.mapAnchor.SidewalkEdge(_s, _side) + (dir * _side > 0f ? 1.0f : 0.55f);
        private float _side;
        private float KerbAt(float side) => _gm.mapAnchor.SidewalkEdge(_s, side) + 0.75f;

        private Mode _mode;
        private CyclawGameManager _gm;
        private TrafficSignalZone _signal;
        private CrosswalkZone _crossing;
        private ChunkyCharacter _body;
        private float _s, _lat, _speed, _dir, _from, _pause, _dodge, _delay;
        private bool _walking, _kid;
        private int _course;
        private Vector3 _vel, _dodgeDir;

        public Vector3 Velocity => _vel;
        public bool OnRoad => _mode == Mode.Crosser && _walking && Mathf.Abs(_lat) < 5.6f;
        /// <summary>True once this person is clear of the rider's line (1.6 m beyond it, walking away).</summary>
        public bool HasPassed(float playerLat) => (_lat - playerLat) * -_from > 1.6f;

        private static CityPerson New(Transform parent, CyclawGameManager gm, CharacterLook look)
        {
            var go = new GameObject("Person") { layer = CyclawLayers.Actor };
            go.transform.SetParent(parent, true);
            var p = go.AddComponent<CityPerson>();
            p._gm = gm; p._course = gm.mapAnchor.Bound;
            p._body = ChunkyCharacter.Create(go.transform, look);
            var c = go.AddComponent<CapsuleCollider>();
            c.center = new Vector3(0, 0.8f * look.scale, 0); c.height = 1.6f * look.scale; c.radius = 0.24f;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            return p;
        }

        public static CityPerson SpawnCrosser(Transform parent, CyclawGameManager gm, TrafficSignalZone signal, CrosswalkZone crossing, float s, float side, bool kid)
        {
            var rng = new System.Random(Mathf.RoundToInt(s * 37f) + (side > 0 ? 7 : 3));
            var p = New(parent, gm, kid ? CharacterLook.SchoolKid(rng) : CharacterLook.RandomCitizen(rng));
            p._mode = Mode.Crosser; p._signal = signal; p._crossing = crossing; p._kid = kid;
            p._s = s; p._from = side; p._side = side; p._lat = side * (p.KerbAt(side) + (float)rng.NextDouble() * 0.3f);
            p._speed = kid ? 1.75f : 1.35f + (float)rng.NextDouble() * 0.2f;
            p._delay = (float)rng.NextDouble() * 0.7f;
            p.Place(Vector3.zero, 0f);
            p.transform.rotation = p.CrossDir(-side);
            return p;
        }

        public static CityPerson SpawnStroller(Transform parent, CyclawGameManager gm, float s, float side, int seed)
        {
            var rng = new System.Random(seed);
            var p = New(parent, gm, rng.NextDouble() < 0.2 ? CharacterLook.SchoolKid(rng) : CharacterLook.RandomCitizen(rng));
            p._mode = Mode.Stroll; p._s = s; p._side = side;
            p._dir = rng.NextDouble() < 0.5 ? -1f : 1f;
            p._lat = side * p.Lane(p._dir);
            p._speed = 0.95f + (float)rng.NextDouble() * 0.5f;
            p._pause = (float)rng.NextDouble() * 3f;
            p.Place(Vector3.zero, 0f);
            return p;
        }

        private Quaternion CrossDir(float toward)
        {
            _gm.mapAnchor.SampleRouteByDistance(_s, 0f, out Vector3 f);
            return Quaternion.LookRotation(Vector3.Cross(Vector3.up, f) * toward, Vector3.up);
        }

        private void Place(Vector3 offset, float dt)
        {
            Vector3 p = _gm.mapAnchor.SampleRouteByDistance(_s, _lat, out _) + offset;
            if (dt > 0f)
            {
                Vector3 c = transform.position;
                float y = Mathf.Lerp(c.y, p.y, 1f - Mathf.Exp(-12f * dt));
                p = Vector3.MoveTowards(new Vector3(c.x, 0, c.z), new Vector3(p.x, 0, p.z), Mathf.Max(2.6f, _speed * 1.5f) * dt);
                p.y = y;
            }
            transform.position = p;
        }

        private void Update()
        {
            if (_gm == null || !_gm.WorldLive) return;
            _gm.Bind(_course);
            float dt = Time.deltaTime;
            bool near = Mathf.Abs(_s - _gm.PlayerS) < 95f && _gm.RouteDist < 95f;
            if (_body.gameObject.activeSelf != near) _body.gameObject.SetActive(near);
            if (!near && _mode == Mode.Stroll) return;

            if (_dodge > 0f) { Dodge(dt); return; }

            Vector3 before = transform.position;
            if (_mode == Mode.Stroll) Stroll(dt); else Cross(dt);
            if (near) PushOut();
            _vel = (transform.position - before) / Mathf.Max(dt, 0.0001f);
            _vel.y = 0f;
            if (near) LookAtPlayer();
        }

        private void Stroll(float dt)
        {
            if (_pause > 0f)
            {
                _pause -= dt;
                _body.PoseIdle(Time.time + _s);
                return;
            }
            _gm.mapAnchor.SampleRouteByDistance(_s, 0f, out Vector3 road);
            Vector3 ahead = road * _dir, chest = transform.position + Vector3.up * 0.75f;
            // Never walk into anything solid: step aside first, turn round if that does not help
            bool wall = Physics.SphereCast(chest - ahead * 0.1f, 0.2f, ahead, out _, 0.9f, CyclawLayers.WorldMask);
            bool someone = Physics.CheckSphere(chest + ahead * 0.75f, 0.2f, CyclawLayers.ActorMask)
                           || (_gm.player.transform.position + Vector3.up * 0.75f - chest - ahead * 0.8f).sqrMagnitude < 0.6f;
            if (Physics.CheckSphere(chest, 0.24f, CyclawLayers.WorldMask)) _drift = Mathf.MoveTowards(_drift, 0.6f, dt * 2f);
            if (wall || someone)
            {
                _blocked += dt;
                if (wall) _drift = Mathf.MoveTowards(_drift, _blocked < 0.8f ? 0.45f : -0.35f, dt * 1.2f);
                if (_blocked > 2.2f) { _dir = -_dir; _blocked = 0f; }
                if (someone || _blocked > 1.5f) { _lat = Mathf.MoveTowards(_lat, _side * (Lane(_dir) - _drift), dt * 0.6f); Place(Vector3.zero, dt); _body.PoseIdle(Time.time + _s); return; }
            }
            else { _blocked = Mathf.Max(0f, _blocked - dt); _drift = Mathf.MoveTowards(_drift, 0f, dt * 0.25f); }
            _s += _dir * _speed * (wall ? 0.35f : 1f) * dt;
            _lat = Mathf.MoveTowards(_lat, _side * (Lane(_dir) - _drift), dt * 0.7f);
            if (_s < 4f || _s > _gm.mapAnchor.ActiveRouteLength - 2f) { _dir = -_dir; _s = Mathf.Clamp(_s, 4f, _gm.mapAnchor.ActiveRouteLength - 2f); }
            if (Random.value < dt * 0.03f) { _pause = Random.Range(1.5f, 5f); if (Random.value < 0.3f) _dir = -_dir; }
            _gm.mapAnchor.SampleRouteByDistance(_s, 0f, out Vector3 f);
            Place(Vector3.zero, dt);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f * _dir, Vector3.up), 1f - Mathf.Exp(-6f * dt));
            _body.PoseWalk(_speed, dt);
        }

        private void Cross(float dt)
        {
            if (!_walking)
            {
                _body.PoseIdle(Time.time + _s);
                bool go = _signal != null ? _signal.CrossTrafficGo : _crossing != null && _crossing.Released;
                if (!go) { if (_signal != null) _delay = Mathf.Max(_delay, 0.1f); return; }
                _delay -= dt;
                if (_delay <= 0f) _walking = true;
                return;
            }
            // Never step into the side of a car that could not stop in time
            if (Physics.CheckSphere(transform.position + Vector3.up * 0.8f + CrossDir(-_from) * Vector3.forward * 0.95f, 0.4f, CyclawLayers.CarMask))
            {
                _body.PoseIdle(Time.time + _s);
                _blocked += dt;
                if (_blocked > 1.6f) { _lat = Mathf.MoveTowards(_lat, _from * KerbAt(_from), 0.9f * dt); Place(Vector3.zero, dt); if (_blocked > 2.6f) _blocked = 0f; } // step back so the car can go
                return;
            }
            float target = -_from * (KerbAt(-_from) + 0.2f);
            // Polite wave / hurry: kids raise a hand while crossing, as taught in Japanese schools
            _lat = Mathf.MoveTowards(_lat, target, _speed * dt);
            Place(Vector3.zero, dt);
            transform.rotation = Quaternion.Slerp(transform.rotation, CrossDir(-_from), 1f - Mathf.Exp(-8f * dt));
            _body.PoseWalk(_speed, dt);
            if (_kid && Mathf.Abs(_lat) < 5.8f) _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(0.08f, 0.58f, 0.03f), Vector3.right);
            if (Mathf.Abs(_lat - target) < 0.02f)
            {
                _from = -_from;
                _walking = false;
                _delay = Random.Range(0.2f, 0.8f);
                // One pass at unsignalled crossings, so a waiting player is always released
                if (_crossing != null) { _mode = Mode.Stroll; _side = _from; _dir = Random.value < 0.5f ? -1f : 1f; _pause = 0.3f; }
            }
        }

        private static readonly Collider[] Solids = new Collider[6];
        private CapsuleCollider _capsule;

        /// <summary>Last line of defence: if a body still overlaps something solid, slide it out sideways.</summary>
        private void PushOut()
        {
            if (_capsule == null) _capsule = GetComponent<CapsuleCollider>();
            Vector3 p = transform.position;
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.45f, p + Vector3.up * 1.0f, 0.24f, Solids, CyclawLayers.WorldMask);
            for (int i = 0; i < n; i++)
            {
                if (!Physics.ComputePenetration(_capsule, p, transform.rotation, Solids[i], Solids[i].transform.position, Solids[i].transform.rotation, out Vector3 dir, out float dist)) continue;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.01f) continue;
                p += dir.normalized * Mathf.Min(dist + 0.02f, 0.12f);
            }
            if (n == 0) return;
            transform.position = p;
            _gm.mapAnchor.EvaluateRoadPosition(p, out float lat, out _, out float along, out _, out _);
            if (Mathf.Abs(along - _s) > 3f) return;
            _lat = lat; _s = along;
        }

        private void LookAtPlayer()
        {
            Vector3 to = _gm.player.transform.position - transform.position;
            float d = to.magnitude;
            float yaw = d < 12f ? Mathf.Clamp(Vector3.SignedAngle(transform.forward, new Vector3(to.x, 0, to.z), Vector3.up), -75f, 75f) : 0f;
            if (d < 12f && Mathf.Abs(Vector3.SignedAngle(transform.forward, new Vector3(to.x, 0, to.z), Vector3.up)) > 120f) yaw = 0f;
            _body.LookYaw(yaw);
        }

        private void Dodge(float dt)
        {
            _dodge -= dt;
            float t = 1.4f - _dodge;
            if (t < 0.35f)
            {
                if (!Physics.Raycast(transform.position + Vector3.up * 0.7f, _dodgeDir, 0.55f, CyclawLayers.WorldMask)) transform.position += _dodgeDir * (3.4f * dt);
            }
            _body.transform.localPosition = new Vector3(0, t < 0.4f ? Mathf.Sin(t / 0.4f * Mathf.PI) * 0.45f : 0f, 0);
            _body.PoseIdle(Time.time);
            _body.PoseArmLocal(-1, _body.ShoulderLocal(-1) + new Vector3(-0.3f, 0.45f, 0.05f), Vector3.left);
            _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(0.3f, 0.45f, 0.05f), Vector3.right);
            _vel = Vector3.zero;
        }

        public void OnHitByPlayer(BicycleController player)
        {
            // Nobody gets hurt in Koganei: the pedestrian hops clear, only the careless rider falls over.
            _dodgeDir = transform.position - player.transform.position; _dodgeDir.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, player.transform.forward);
            _dodgeDir = (_dodgeDir.normalized * 0.4f + side * Mathf.Sign(Vector3.Dot(side, _dodgeDir) + 0.001f)).normalized;
            _dodge = 1.4f;
            transform.rotation = Quaternion.LookRotation(-player.transform.forward, Vector3.up);
            _body.Shock(1.6f);
            CyclawAudio.Instance?.PlayYelp(_kid ? 1.5f : 1f);
        }
    }
}
