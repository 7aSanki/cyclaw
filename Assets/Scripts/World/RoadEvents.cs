using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// A working road site in the left lane: mini excavator, digging crew, barriers, and a flagger who lets each direction through in turn.
    /// Cars obey the flagger; so should the rider.
    /// </summary>
    public class RoadWorksZone : RouteZone
    {
        private const float Length = 15f, StopTime = 7f, GoTime = 13f;
        private Transform _cab, _boom, _arm, _bucket;
        private ChunkyCharacter _flagger, _digger, _helper;
        private Transform _flagRed, _flagWhite;
        private float _t = GoTime;
        private bool _started, _obeyed, _passed, _cut;
        private bool Stop => _started && _t < StopTime;

        /// <summary>True while the flagger holds that direction (sameWay = the side with the closed lane).</summary>
        public bool Holds(bool sameWay) => _started && (sameWay ? _t < StopTime : _t > StopTime + 2.5f);

        private static Material M(string k, string hex, float s = 0.4f) => CyclawPalette.GetLitMaterial("Works_" + k, CyclawPalette.Hex(hex), s);

        public static CharacterLook Worker(int seed)
        {
            var l = CharacterLook.RandomCitizen(new System.Random(seed));
            l.girl = false; l.gear = HeadGear.Helmet; l.gearColor = CyclawPalette.Hex(seed % 2 == 0 ? "#FFD23F" : "#F6F7F9"); l.gearTrim = CyclawPalette.Hex("#2F9E66");
            l.top = CyclawPalette.Hex("#FF7A1F"); l.trim = CyclawPalette.Hex("#F3F26B"); l.bottom = CyclawPalette.Hex("#3C4E73"); l.shoes = CyclawPalette.Hex("#2B3038");
            l.backpack = false; l.scale = 1.0f;
            return l;
        }

        public void Setup(CyclawGameManager gm, float s)
        {
            Init(gm, s);
            for (int i = 0; i < 6; i++) Cones.SpawnCone(transform, Map.SampleRouteByDistance(s - 5f + i * 1.7f, Mathf.Lerp(-5.3f, -3.0f, i / 5f), out _));
            for (int i = 0; i < 4; i++) Cones.SpawnCone(transform, Map.SampleRouteByDistance(s + 5.5f + i * 2.6f, -2.95f, out _));

            // Big sign on a trestle, far enough ahead to react
            Vector3 foot = OnGround(-13f, -(Map.SidewalkEdge(s - 13f, -1f) + 0.35f));
            foreach (float x in new[] { -0.35f, 0.35f }) CyclawMesh.Box("SignLeg", transform, foot + new Vector3(x, 0.55f, 0), new Vector3(0.05f, 1.1f, 0.05f), 0.02f, M("Steel", "#8C96A2"));
            CyclawMesh.Quad("Sign", transform, foot + new Vector3(0, 1.35f, -0.04f), new Vector2(1.0f, 1.35f), "sign_works", false, true);

            // Trench and spoil heap
            var pit = At("Pit", 10.6f, -4.1f);
            CyclawMesh.Box("Hole", pit, new Vector3(0, 0.012f, 0), new Vector3(1.6f, 0.02f, 3.0f), 0.009f, M("Hole", "#2A211B", 0.05f));
            foreach (float x in new[] { -0.86f, 0.86f }) CyclawMesh.Box("Edge", pit, new Vector3(x, 0.03f, 0), new Vector3(0.14f, 0.07f, 3.1f), 0.03f, M("Broken", "#6B6763", 0.1f));
            var heap = At("Heap", 13.1f, -4.0f);
            CyclawMesh.Box("Soil", heap, new Vector3(0, 0.28f, 0), new Vector3(1.8f, 0.6f, 1.3f), 0.28f, M("Soil", "#8A6242", 0.05f), 0.35f, 0.4f);
            for (int i = 0; i < 6; i++) CyclawMesh.Box("Clod", heap, new Vector3(-0.9f + i * 0.35f, 0.07f, 0.62f + i % 2 * 0.15f), Vector3.one * (0.12f + i % 3 * 0.05f), 0.04f, M("Soil", "#8A6242", 0.05f), 1, 1, Quaternion.Euler(i * 31, i * 57, 0));

            Excavator(At("Excavator", 6.9f, -4.2f));

            _digger = Person(Worker(3), 12.6f, -5.0f, 150f);
            Transform hand = _digger.HandSegment(1);
            ChunkyCharacter.Part("Shaft", PrimitiveType.Cylinder, hand, new Vector3(0, -0.55f, 0.18f), new Vector3(0.045f, 0.55f, 0.045f), M("Wood", "#B98555"), Quaternion.Euler(-25, 0, 0));
            CyclawMesh.Box("Blade", hand, new Vector3(0, -1.08f, 0.42f), new Vector3(0.26f, 0.34f, 0.04f), 0.015f, M("Steel", "#8C96A2"), 1, 1, Quaternion.Euler(-25, 0, 0));
            _helper = Person(Worker(6), 9.6f, -5.35f, 100f);

            _flagger = Person(Worker(8), -5.6f, -4.9f, 180f);
            _flagRed = Flag(1, "#E2262E");
            _flagWhite = Flag(-1, "#FFFFFF");

            // Solid parts come after every ground sample above
            for (int i = 0; i < 3; i++) Barrier(s + 4.2f, -3.45f - i * 0.98f);
            Barrier(s + Length, -3.5f); Barrier(s + Length, -4.5f);
            var c = new GameObject("WorksCollider").AddComponent<BoxCollider>();
            c.transform.SetParent(transform, false);
            c.transform.localPosition = OnGround(9.2f, -4.3f) + Vector3.up * 0.9f;
            c.size = new Vector3(2.4f, 2.2f, 11.2f);
        }

        private Transform At(string n, float ahead, float lat)
        {
            var t = new GameObject(n).transform;
            t.SetParent(transform, false);
            t.SetPositionAndRotation(Map.SampleSlope(S + ahead, lat, out Quaternion q), q);
            return t;
        }

        private Transform Flag(int side, string hex)
        {
            Transform h = _flagger.HandSegment(side);
            ChunkyCharacter.Part("Stick", PrimitiveType.Cylinder, h, new Vector3(0, -0.42f, 0.16f), new Vector3(0.03f, 0.32f, 0.03f), M("Wood", "#B98555"), Quaternion.Euler(60, 0, 0));
            return CyclawMesh.Box("Flag", h, new Vector3(0, -0.40f, 0.46f), new Vector3(0.03f, 0.40f, 0.34f), 0.012f, CyclawPalette.GetLitMaterial("Flag" + hex, CyclawPalette.Hex(hex), 0.2f, 0f, CyclawPalette.Hex(hex) * 0.5f));
        }

        private ChunkyCharacter Person(CharacterLook look, float ahead, float lat, float yaw)
        {
            var g = new GameObject("Worker") { layer = CyclawLayers.Actor };
            g.transform.SetParent(transform, false);
            g.transform.localPosition = OnGround(ahead, lat);
            g.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return ChunkyCharacter.Create(g.transform, look);
        }

        private void Barrier(float s, float lat)
        {
            Vector3 p = Map.SampleRouteByDistance(s, lat, out Vector3 f);
            var b = new GameObject("Barrier").transform;
            b.SetParent(transform, true);
            b.SetPositionAndRotation(p, Quaternion.LookRotation(f));
            Material y = CyclawPalette.GetLitMaterial("BarrierYellow", CyclawPalette.Hex("#FFC629"), 0.35f), k = CyclawPalette.GetLitMaterial("BarrierBlack", CyclawPalette.Hex("#22262E"), 0.35f);
            for (int i = 0; i < 4; i++) CyclawMesh.Box("Stripe", b, new Vector3(-0.36f + i * 0.24f, 0.85f, 0), new Vector3(0.25f, 0.22f, 0.07f), 0.02f, i % 2 == 0 ? y : k);
            foreach (float x in new[] { -0.4f, 0.4f }) CyclawMesh.Box("Leg", b, new Vector3(x, 0.42f, 0), new Vector3(0.06f, 0.84f, 0.4f), 0.025f, k, 1f, 0.2f);
            CyclawMesh.Box("Lamp", b, new Vector3(0, 1.03f, 0), new Vector3(0.14f, 0.14f, 0.1f), 0.04f, CyclawPalette.GetLitMaterial("WorksLamp", CyclawPalette.DangerRed, 0.5f, 0f, CyclawPalette.DangerRed * 3f));
        }

        private void Excavator(Transform root)
        {
            Material yel = M("Yellow", "#F7B51D", 0.55f), dark = M("Track", "#2B2F36", 0.2f), glass = CyclawPalette.GetLitMaterial("CarGlass2", CyclawPalette.Hex("#34506B"), 0.92f, 0.1f), steel = M("Steel", "#8C96A2");
            foreach (float x in new[] { -0.62f, 0.62f })
            {
                CyclawMesh.Box("Track", root, new Vector3(x, 0.26f, -0.4f), new Vector3(0.36f, 0.52f, 2.1f), 0.24f, dark);
                for (int i = 0; i < 4; i++) ChunkyCharacter.Part("Roller", PrimitiveType.Cylinder, root, new Vector3(x * 1.02f, 0.26f, -1.15f + i * 0.5f), new Vector3(0.26f, 0.19f, 0.26f), steel, Quaternion.Euler(0, 0, 90));
            }
            _cab = new GameObject("Upper").transform;
            _cab.SetParent(root, false); _cab.localPosition = new Vector3(0, 0.56f, -0.4f);
            CyclawMesh.Box("Deck", _cab, new Vector3(0, 0.12f, 0), new Vector3(1.45f, 0.22f, 1.7f), 0.08f, dark);
            CyclawMesh.Box("Engine", _cab, new Vector3(0, 0.50f, -0.62f), new Vector3(1.4f, 0.62f, 0.62f), 0.16f, yel);
            CyclawMesh.Box("Cabin", _cab, new Vector3(-0.28f, 0.92f, 0.08f), new Vector3(0.82f, 1.45f, 1.0f), 0.12f, glass, 0.94f, 0.9f);
            CyclawMesh.Box("Roof", _cab, new Vector3(-0.28f, 1.68f, 0.06f), new Vector3(0.88f, 0.09f, 1.04f), 0.04f, yel);
            foreach (float x in new[] { -0.67f, 0.11f }) CyclawMesh.Box("Post", _cab, new Vector3(x, 0.92f, 0.55f), new Vector3(0.06f, 1.45f, 0.06f), 0.02f, yel);
            _boom = new GameObject("Boom").transform; _boom.SetParent(_cab, false); _boom.localPosition = new Vector3(0.36f, 0.35f, 0.6f);
            CyclawMesh.Box("B", _boom, new Vector3(0, 0, 0.75f), new Vector3(0.2f, 0.26f, 1.6f), 0.07f, yel);
            _arm = new GameObject("Arm").transform; _arm.SetParent(_boom, false); _arm.localPosition = new Vector3(0, 0, 1.5f);
            CyclawMesh.Box("A", _arm, new Vector3(0, 0, 0.5f), new Vector3(0.16f, 0.2f, 1.15f), 0.06f, yel);
            CyclawMesh.Box("Ram", _arm, new Vector3(0, 0.17f, 0.35f), new Vector3(0.07f, 0.07f, 0.7f), 0.03f, steel);
            _bucket = new GameObject("Bucket").transform; _bucket.SetParent(_arm, false); _bucket.localPosition = new Vector3(0, 0, 1.0f);
            CyclawMesh.Box("K", _bucket, new Vector3(0, -0.04f, 0.18f), new Vector3(0.5f, 0.34f, 0.4f), 0.08f, dark, 1f, 0.6f);
        }

        private void Update()
        {
            if (!Live() || !Gm.WorldLive) return;
            float d = Ahead;
            bool near = Mathf.Abs(Gm.PlayerS - S) < 110f && Gm.RouteDist < 110f;
            if (!near) { if (FarAway) { _started = _passed = _obeyed = _cut = false; _t = GoTime; } return; }

            // Digging cycle
            float c = Time.time * 0.55f, dig = Mathf.Sin(c * 2f);
            _cab.localRotation = Quaternion.Euler(0, Mathf.SmoothStep(-6f, 26f, Mathf.PingPong(c * 0.6f, 1f)), 0);
            _boom.localRotation = Quaternion.Euler(-34f + dig * 9f, 0, 0);
            _arm.localRotation = Quaternion.Euler(78f + Mathf.Cos(c * 2f) * 15f, 0, 0);
            _bucket.localRotation = Quaternion.Euler(45f + dig * 38f, 0, 0);

            float k = Mathf.Sin(Time.time * 3.2f);
            _digger.PoseIdle(Time.time);
            _digger.PoseArmLocal(1, _digger.ShoulderLocal(1) + new Vector3(-0.10f, -0.34f + k * 0.12f, 0.34f), Vector3.right);
            _digger.PoseArmLocal(-1, _digger.ShoulderLocal(-1) + new Vector3(0.16f, -0.22f + k * 0.16f, 0.42f), Vector3.left);
            _helper.PoseIdle(Time.time + 3f);
            if (Mathf.Repeat(Time.time, 6f) < 2f) _helper.PoseArmLocal(1, _helper.ShoulderLocal(1) + new Vector3(0.2f, 0.12f + k * 0.08f, 0.42f), Vector3.right);

            if (Gm.State == GameState.Playing && D > 0f && OnCourse && !_started && d < 46f && d > 0f) { _started = true; _t = 0f; }
            if (_started) _t = (_t + Time.deltaTime) % (StopTime + GoTime);

            _flagger.PoseIdle(Time.time);
            _flagRed.gameObject.SetActive(Stop); _flagWhite.gameObject.SetActive(!Stop);
            if (Stop) _flagger.PoseArmLocal(1, _flagger.ShoulderLocal(1) + new Vector3(0.50f, 0.10f, 0.12f), Vector3.down);
            else _flagger.PoseArmLocal(-1, _flagger.ShoulderLocal(-1) + new Vector3(-0.30f + Mathf.Sin(Time.time * 4f) * 0.26f, -0.05f + Mathf.Cos(Time.time * 4f) * 0.12f, 0.40f), Vector3.left);

            if (Gm.State != GameState.Playing || !OnCourse || D < 0f) return;
            float line = d - 8f; // where the flagger wants you to wait
            if (d > -Length - 4f && d < 46f) Gm.AllowCentre();
            if (line > -1f && line < 34f)
            {
                if (Stop)
                {
                    if (Player.CurrentSpeed < 0.6f && line < 12f) { _obeyed = true; Gm.RegisterAheadAlert($"誘導員「少々お待ちください」  あと {Mathf.CeilToInt(StopTime - _t)} 秒", AlertTone.Safe, line); }
                    else Gm.RegisterAheadAlert($"工事中  赤旗！ 誘導員の手前で [S] 停止（{Mathf.Max(0, Mathf.RoundToInt(line))}m）", AlertTone.Danger, line);
                }
                else Gm.RegisterAheadAlert("白旗で進行 OK  [E] 後ろを見て 右へよけよう", AlertTone.Warning, line);
            }
            if (!_cut && line < -1f && line > -4f && Stop && !_obeyed) { _cut = true; Gm.ScoldToast("誘導員「赤旗ですよー！ 止まって！」"); }
            if (!_passed && d < -Length - 1f)
            {
                _passed = true;
                if (_obeyed) Gm.AwardSafeBonus("誘導員の指示をしっかり守った！", 35);
                else if (!_cut && Time.time - Player.LastLookCheckTime < 12f) Gm.AwardSafeBonus("後方確認してから進路変更！", 20);
            }
        }
    }

    /// <summary>
    /// A refuse truck on its round: it comes with the traffic, pulls up at the bags, the crew jumps off and works until the last bag is in,
    /// then it drives on and returns later. Wait behind it, or look back and overtake.
    /// </summary>
    public class GarbageZone : RouteZone
    {
        private const int Bags = 10;
        private TrafficCar _truck;
        private readonly List<Transform> _pile = new List<Transform>();
        private readonly ChunkyCharacter[] _crew = new ChunkyCharacter[2];
        private readonly Transform[] _root = new Transform[2];
        private readonly Transform[] _carry = new Transform[2];
        private readonly float[] _rest = { 0f, 0.9f };
        private int _left = Bags;
        private bool _active, _passed;
        private float _waited, _kerb, _next = 1f, _at;
        private int _way = 1;

        public void Setup(CyclawGameManager gm, float s, TrafficDirector dir)
        {
            Init(gm, s);
            _kerb = Map.SidewalkEdge(s - 4f, -1f);
            TrafficRoad road = null;
            float at = 0f, best = 14f;
            int way = 1;
            Vector3 here = Map.SampleRouteByDistance(s, 0f, out Vector3 f);
            foreach (var r in dir.Roads)
            {
                float q = r.path.Project(here, out float off);
                r.path.Sample(q, 0f, out Vector3 rf);
                if (off >= best || Mathf.Abs(Vector3.Dot(rf, f)) < 0.8f) continue;
                best = off; road = r; at = q;
                way = Vector3.Dot(rf, f) > 0f ? 1 : -1;
            }
            if (road == null) { enabled = false; return; }
            _truck = dir.Add(road, way, at, 0, CarKind.Garbage);
            _at = at; _way = way;
            PutOut();
            for (int i = 0; i < 2; i++)
            {
                _root[i] = new GameObject("Collector") { layer = CyclawLayers.Actor }.transform;
                _root[i].SetParent(transform, false);
                var look = RoadWorksZone.Worker(10 + i * 3);
                look.top = CyclawPalette.Hex("#3F9DD8"); look.bottom = CyclawPalette.Hex("#2E5E8C"); look.gearColor = CyclawPalette.Hex("#F6F7F9");
                _crew[i] = ChunkyCharacter.Create(_root[i], look);
                var c = _root[i].gameObject.AddComponent<CapsuleCollider>(); c.center = new Vector3(0, 0.8f, 0); c.height = 1.6f; c.radius = 0.24f;
                _root[i].gameObject.AddComponent<Rigidbody>().isKinematic = true;
                _carry[i] = Bag(_crew[i].HandSegment(1), i + 3);
                _carry[i].localPosition = new Vector3(0, -0.58f, 0.05f);
                _carry[i].gameObject.SetActive(false);
                _root[i].gameObject.SetActive(false); // in the cab until the truck stops
            }
        }

        // The neighbours put their bags out
        private void PutOut()
        {
            var rng = new System.Random(Mathf.RoundToInt(S));
            for (int i = _pile.Count; i < Bags; i++)
            {
                var b = Bag(transform, i);
                b.localPosition = OnGround(-3.3f - i % 4 * 0.5f, -(_kerb + 0.65f + i / 4 * 0.45f)) + Vector3.up * 0.2f;
                b.localRotation = Quaternion.Euler(0, rng.Next(360), 0);
                _pile.Add(b);
            }
            _left = Bags;
        }

        private static Transform Bag(Transform parent, int i)
        {
            string[] cols = { "#F2E9A6", "#DDE7EE", "#CFE3F4", "#F4D9DF" };
            Material m = CyclawPalette.GetLitMaterial("Bag" + i % 4, CyclawPalette.Hex(cols[i % 4]), 0.65f);
            var t = CyclawMesh.Box("Bag", parent, Vector3.zero, new Vector3(0.46f, 0.42f, 0.42f), 0.19f, m, 0.75f, 0.75f);
            CyclawMesh.Box("Knot", t, new Vector3(0, 0.24f, 0), new Vector3(0.1f, 0.12f, 0.1f), 0.04f, m);
            return t;
        }

        private void Update()
        {
            if (!Live() || !Gm.WorldLive || _truck == null) return;
            float d = Ahead - _truck.Half, dt = Time.deltaTime; // metres to the tail of the truck
            if (!_active) Round(dt);
            for (int i = 0; i < 2; i++) Work(i, dt);
            if (Gm.State != GameState.Playing || !_active || !OnCourse || D < 0f) return;

            if (d > -10f && d < 40f) Gm.AllowCentre();
            if (d > 0f && d < 34f)
            {
                if (Player.CurrentSpeed < 0.6f && d < 16f) { _waited += dt; Gm.RegisterAheadAlert($"ごみ収集中  のこり {_left} 袋  待つのも やさしさ", AlertTone.Safe, d); }
                else Gm.RegisterAheadAlert($"清掃車が作業中（{Mathf.RoundToInt(d)}m）  止まって待つ か [E] 後方確認して追い越し", AlertTone.Warning, d);
            }
            if (!_passed && d < -8.5f)
            {
                _passed = true;
                if (Time.time - Player.LastLookCheckTime < 9f) Gm.AwardSafeBonus("後方確認して 安全に追い越し！", 25);
                else Gm.ScoldToast("追い越す前に [E] で後ろを確認しよう！");
            }
        }

        private void Round(float dt)
        {
            if (_truck.OnRoad)
            {
                if (float.IsNaN(_truck.StopAt) || !_truck.Arrived) return;
                _truck.Hold = _active = true;
                _passed = false; _waited = 0f;
                for (int i = 0; i < 2; i++)
                {
                    _root[i].localPosition = OnGround(-_truck.Half - 0.8f - i * 0.6f, -2.2f - i * 0.5f);
                    _rest[i] = i * 0.5f;
                    _carry[i].gameObject.SetActive(false);
                    _root[i].gameObject.SetActive(true);
                }
                return;
            }
            _next -= dt;
            if (_next > 0f || Gm.RouteDist > 90f || Mathf.Abs(Gm.PlayerS - S) > 185f) return;
            _next = 0.5f;
            if (_pile.Count < Bags)
            {
                if ((Player.transform.position - transform.position).magnitude < 45f) return;
                PutOut();
            }
            for (float back = 26f; back < 135f; back += 9f)
                if (_truck.EnterAt(_at - _way * back)) { _truck.StopAt = _at; return; }
        }

        // pile -> hopper -> pile, until nothing is left
        private void Work(int i, float dt)
        {
            if (_root[i] == null || !_root[i].gameObject.activeSelf) return;
            var c = _crew[i];
            if (_rest[i] > 0f) { _rest[i] -= dt; c.PoseIdle(Time.time); return; }
            bool carrying = _carry[i].gameObject.activeSelf;
            if (!carrying && _pile.Count == 0)
            {
                // Aboard; when both are in, the truck drives off with the traffic
                _root[i].gameObject.SetActive(false);
                if (!_root[0].gameObject.activeSelf && !_root[1].gameObject.activeSelf) Finish();
                return;
            }
            Transform tt = _truck.transform;
            Vector3 goal = carrying
                ? transform.InverseTransformPoint(tt.position - tt.forward * (_truck.Half + 0.7f) + tt.right * (i == 0 ? -0.45f : 0.45f))
                : OnGround(-3.6f - i * 0.8f, -(_kerb + 0.35f));
            Vector3 p = _root[i].localPosition, to = goal - p;
            to.y = 0f;
            if (to.magnitude < 0.12f)
            {
                _rest[i] = 0.35f;
                if (carrying) { _carry[i].gameObject.SetActive(false); _left--; CyclawAudio.Instance?.PlayThud(0.1f); }
                else { Destroy(_pile[_pile.Count - 1].gameObject); _pile.RemoveAt(_pile.Count - 1); _carry[i].gameObject.SetActive(true); }
                return;
            }
            Vector3 step = Vector3.MoveTowards(p, goal, 1.6f * dt);
            step.y = Mathf.Lerp(p.y, goal.y, 1f - Mathf.Exp(-8f * dt));
            _root[i].localPosition = step;
            _root[i].localRotation = Quaternion.Slerp(_root[i].localRotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-10f * dt));
            c.PoseWalk(1.6f, dt);
            if (carrying) c.PoseArmLocal(1, c.ShoulderLocal(1) + new Vector3(0.14f, -0.46f, 0.18f), Vector3.right);
        }

        private void Finish()
        {
            _active = _truck.Hold = false;
            _truck.StopAt = float.NaN;
            _next = 75f; // the next round
            if (Gm.State != GameState.Playing || _passed || D < 0f) return;
            if (_waited > 2.0f) Gm.AwardSafeBonus("作業が終わるまで 待ってあげた！", 40);
        }
    }

    /// <summary>道交法40条: a siren comes from behind. Pull over to the left, stop, let it through.</summary>
    public class SirenEvent : RouteZone
    {
        private TrafficDirector _dir;
        private TrafficCar _car;
        private bool _fire, _called, _judged;
        public void Setup(CyclawGameManager gm, float s, TrafficDirector dir, bool fire) { Init(gm, s); _dir = dir; _fire = fire; }

        private void Update()
        {
            if (!Live() || Gm.State != GameState.Playing) return;
            if (_called && _car == null && FarAway) { _called = _judged = false; _fire = !_fire; }
            if (!_called && OnCourse && Ahead < 0f && Ahead > -12f && _dir.Emergency == null)
            {
                _called = true;
                _dir.CallEmergency(_fire);
                _car = _dir.Emergency;
            }
            if (_car == null || _judged || Player.IsCrashed) return;
            string name = _fire ? "消防車" : "救急車";
            float behind = -Player.transform.InverseTransformPoint(_car.transform.position).z;
            bool left = Gm.LaneLat < -3.3f || Gm.IsSidewalkNow, still = Player.CurrentSpeed < 0.8f;
            if (_car.StandingFor > 6f) return; // held up somewhere behind: nobody has to wait for that
            if (behind > 2f && behind < 105f)
            {
                if (left && still) Gm.RegisterAheadAlert($"OK！ そのまま {name}を通そう（{Mathf.RoundToInt(behind)}m）", AlertTone.Safe, 0.15f);
                else Gm.RegisterAheadAlert($"{name}が後ろから接近！（{Mathf.RoundToInt(behind)}m）  左端に寄って [S] 停止", AlertTone.Danger, 0.15f);
            }
            else if (behind <= 2f && behind > -20f)
            {
                _judged = true;
                if ((left && still) || Player.IsDismounted) Gm.AwardSafeBonus($"{name}に道をゆずった！ ありがとう！", 45);
                else if (Gm.LaneLat > -2.6f && Player.CurrentSpeed > 2f && !Gm.IsSidewalkNow) Gm.ReportViolation(ViolationType.EmergencyBlock, Player.transform.position);
                else Gm.ScoldToast("次は左端で しっかり止まろう！");
            }
        }
    }

    /// <summary>A ball bounces into the road. Whoever has learned to drive in Japan knows what comes next.</summary>
    public class BallKidZone : RouteZone
    {
        private enum St { Wait, Ball, Run, Grab, Back, Done }
        private St _st;
        private Transform _ball, _kid;
        private ChunkyCharacter _body;
        private float _t, _ballLat, _kidLat, _home, _wait;
        private bool _ok;

        public void Setup(CyclawGameManager gm, float s)
        {
            Init(gm, s);
            _home = -(Map.SidewalkEdge(s, -1f) + 1.0f);
            _ball = ChunkyCharacter.Part("Ball", PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.34f, CyclawPalette.GetLitMaterial("KidBall", CyclawPalette.Hex("#FF5A3C"), 0.6f));
            var kid = new GameObject("Kid") { layer = CyclawLayers.Actor };
            _kid = kid.transform;
            _kid.SetParent(transform, false);
            var look = CharacterLook.SchoolKid(new System.Random(Mathf.RoundToInt(s)));
            look.randoseru = false;
            _body = ChunkyCharacter.Create(_kid, look);
            var c = kid.AddComponent<CapsuleCollider>(); c.center = new Vector3(0, 0.55f, 0); c.height = 1.1f; c.radius = 0.24f;
            kid.AddComponent<Rigidbody>().isKinematic = true;
            kid.AddComponent<BallKid>().zone = this;
            Reset();
        }

        private void Reset()
        {
            _st = St.Wait; _ok = false; _wait = 0f; _ballLat = _home + 0.55f; _kidLat = _home;
            Place(_kid, _kidLat, 0f, 90f); Place(_ball, _ballLat, 0.17f, 0f);
        }

        private void Place(Transform t, float lat, float lift, float yaw)
        {
            Vector3 p = Map.SampleRouteByDistance(S, lat, out Vector3 f);
            t.position = p + Vector3.up * lift;
            if (t == _kid) t.rotation = Quaternion.LookRotation(f) * Quaternion.Euler(0, yaw, 0);
        }

        private void Update()
        {
            if (!Live() || Gm.State != GameState.Playing) return;
            float dt = Time.deltaTime, d = Ahead;
            _t += dt;
            if (_st == St.Done && FarAway) Reset();
            switch (_st)
            {
                case St.Wait:
                    _body.PoseIdle(Time.time);
                    Place(_ball, _ballLat, 0.17f + Mathf.Abs(Mathf.Sin(Time.time * 4f)) * 0.5f, 0f);
                    if (OnCourse && d < Player.CurrentSpeed * 2.4f + 5f && d > 5f) { _st = St.Ball; _t = 0f; }
                    break;
                case St.Ball:
                case St.Run:
                    if (_ballLat < 1.6f) _ballLat += (3.2f - Mathf.Clamp(_t, 0f, 2f)) * dt;
                    Place(_ball, _ballLat, 0.17f + Mathf.Abs(Mathf.Sin(_t * 6f)) * Mathf.Max(0f, 0.55f - _t * 0.2f), 0f);
                    _ball.Rotate(transform.forward, -420f * dt, Space.World);
                    if (_st == St.Ball) { _body.PoseIdle(Time.time); if (_t > 0.9f) _st = St.Run; break; }
                    if (Physics.CheckSphere(_kid.position + Vector3.up * 0.6f + transform.right * 0.9f, 0.45f, CyclawLayers.CarMask))
                    {
                        // A car that has stopped for the child must not be waited for in turn: give up the ball and go back
                        _body.PoseIdle(Time.time);
                        _wait += dt;
                        if (_wait > 1.2f) _st = St.Back;
                        break;
                    }
                    _kidLat = Mathf.MoveTowards(_kidLat, _ballLat - 0.4f, 2.5f * dt);
                    Place(_kid, _kidLat, 0f, 90f);
                    _body.PoseWalk(2.5f, dt);
                    if (_ballLat - _kidLat < 0.45f) { _st = St.Grab; _t = 0f; }
                    break;
                case St.Grab:
                    _body.PoseIdle(Time.time);
                    if (_t > 0.6f) { _st = St.Back; _body.Happy(5f); }
                    break;
                case St.Back:
                    _kidLat = Mathf.MoveTowards(_kidLat, _home, 2.2f * dt);
                    Place(_kid, _kidLat, 0f, -90f);
                    _body.PoseWalk(2.2f, dt);
                    _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(-0.08f, -0.15f, 0.32f), Vector3.right);
                    _body.PoseArmLocal(-1, _body.ShoulderLocal(-1) + new Vector3(0.08f, -0.15f, 0.32f), Vector3.left);
                    _ball.position = _kid.position + _kid.forward * 0.36f + Vector3.up * 0.62f;
                    if (_kidLat <= _home + 0.01f) { _st = St.Done; _ballLat = _home + 0.55f; Place(_ball, _ballLat, 0.17f, 0f); }
                    break;
                default: _body.PoseIdle(Time.time); break;
            }
            if (_st == St.Wait || _st == St.Done || !OnCourse) return;
            if (!_ok && d > 0f && d < 28f) Gm.RegisterAheadAlert("ボールだ！ 子どもが飛び出すかも  [S] 停止！", AlertTone.Danger, 0.4f);
            if (!_ok && d > 0f && d < 9f && Player.CurrentSpeed < 1.0f) { _ok = true; Gm.AwardSafeBonus("「かもしれない運転」ナイス！", 40); }
        }

        public void Bumped()
        {
            _ok = true;
            _body.Shock(1.6f);
            _st = St.Back;
            CyclawAudio.Instance?.PlayYelp(1.5f);
        }
    }

    public class BallKid : MonoBehaviour, IRoadActor
    {
        public BallKidZone zone;
        public Vector3 Velocity => Vector3.zero;
        public void OnHitByPlayer(BicycleController player) => zone.Bumped();
    }
}
