using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    public enum SignalColor { Green, Yellow, Red }

    /// <summary>Shared geometry helpers for anything placed along the course by distance.</summary>
    public abstract class RouteZone : MonoBehaviour
    {
        protected BicycleController Player;
        protected CyclawGameManager Gm;
        protected KoganeiMapAnchor Map;
        public float S { get; protected set; }

        private int _course;
        /// <summary>+1 when the rider travels along the course, -1 when riding it the other way (free roam only).</summary>
        protected float D => Gm.Dir;
        protected float FrontS => Gm.PlayerS + 0.95f * D;
        /// <summary>Metres the rider still has to the zone, whichever way they come from.</summary>
        protected float Ahead => (S - FrontS) * D;
        protected bool OnCourse => Gm.RouteDist < (Map.Divided(S) ? 21f : 9f);
        protected bool FarAway => Gm.FreeRide && (Mathf.Abs(Gm.PlayerS - S) > 75f || Gm.RouteDist > 75f);

        /// <summary>Every zone works in the space of its own course; call this first in Update.</summary>
        protected bool Live()
        {
            if (Gm == null) return false;
            Gm.Bind(_course);
            return true;
        }

        protected void Init(CyclawGameManager gm, float s)
        {
            Gm = gm; Player = gm.player; Map = gm.mapAnchor; S = s; _course = Map.Bound;
            transform.position = Map.SampleRouteByDistance(s, 0f, out Vector3 f);
            transform.rotation = Quaternion.LookRotation(f, Vector3.up);
        }

        private static Material RoadPaint => CyclawPalette.GetLitMaterial("RoadPaint", CyclawPalette.Hex("#F3F1EA"), 0.1f);

        /// <summary>Zone-local offset that puts an upright prop on the ground at (metres ahead, lateral), also on a hill.</summary>
        protected Vector3 OnGround(float ahead, float lateral) =>
            transform.InverseTransformPoint(Map.SampleRouteByDistance(S + ahead, lateral, out _));

        protected Vector3 AtKerb(float ahead, float side, float outward) =>
            OnGround(ahead, side * (Map.SidewalkEdge(S + ahead, side) + outward));

        /// <summary>Road paint lies on the asphalt and follows its slope.</summary>
        protected Transform Paint(string name, float ahead, float lateral, Vector3 size, Material mat = null)
        {
            Transform t = CyclawMesh.Box(name, transform, Vector3.zero, size, Mathf.Min(0.01f, size.y * 0.45f), mat != null ? mat : RoadPaint);
            Vector3 p = Map.SampleSlope(S + ahead, lateral, out Quaternion q);
            t.SetPositionAndRotation(p + q * Vector3.up * 0.008f, q);
            return t;
        }

        protected void PaintStopLine(float z, float xFrom, float xTo, float width = 0.45f) =>
            Paint("StopLine", z, (xFrom + xTo) * 0.5f, new Vector3(Mathf.Abs(xTo - xFrom), 0.024f, width));

        protected void PaintZebra(float z, float depth = 3.2f)
        {
            for (float x = -4.9f; x <= 4.95f; x += 0.98f) Paint("Zebra", z, x, new Vector3(0.48f, 0.022f, depth));
        }

        protected Transform Pole(Vector3 pos, float height, float radius = 0.055f)
        {
            Material m = CyclawPalette.GetLitMaterial("PoleGrey", CyclawPalette.Hex("#C9D2DA"), 0.45f, 0.25f);
            Transform p = ChunkyCharacter.Part("Pole", PrimitiveType.Cylinder, transform, pos + Vector3.up * height * 0.5f, new Vector3(radius * 2, height * 0.5f, radius * 2), m);
            var c = p.gameObject.AddComponent<CapsuleCollider>();
            c.height = 2f; c.radius = 0.5f;
            return p;
        }
    }

    /// <summary>
    /// Working Japanese traffic light at a real junction or crossing. Cars, pedestrians and the player all read the same state.
    /// Crossing the stop line on red is the only violation; waiting properly is rewarded when it turns green.
    /// </summary>
    public class TrafficSignalZone : RouteZone
    {
        private const float Green = 11f, Yellow = 3f;
        /// <summary>Long enough for the crossing road, which has its own lights.</summary>
        private float Red => Gm.FreeRide ? 15f : 10.5f;
        public SignalColor Color { get; private set; } = SignalColor.Green;
        public float RedElapsed { get; private set; }
        public float CrossS { get; private set; }
        /// <summary>Where oncoming traffic stops.</summary>
        public float BackS { get; private set; }
        /// <summary>Cross traffic and pedestrians may go only after a short all-red gap and stop before the main road gets green.</summary>
        public bool CrossTrafficGo => Color == SignalColor.Red && RedElapsed > 1.3f && RedElapsed < Red - 3.2f;

        /// <summary>What the crossing road sees.</summary>
        public SignalColor CrossColor => Color != SignalColor.Red || RedElapsed < 1.6f || RedElapsed > Red - 1.4f ? SignalColor.Red : RedElapsed < Red - 4.2f ? SignalColor.Green : SignalColor.Yellow;
        /// <summary>Stands before a junction whose other approaches have their own lights.</summary>
        public JunctionLights Junction { get; private set; }

        private float _t, _prevFront;
        private bool _approachTrigger, _waited, _ticketed, _junction;
        private float _prevDir = 1f;
        private readonly List<Renderer[]> _lamps = new List<Renderer[]>();
        private readonly List<Renderer> _walk = new List<Renderer>(), _dont = new List<Renderer>();
        private Light _glow;
        private static Material _off;

        public void Setup(CyclawGameManager gm, SignalSpec spec, float phase, List<JunctionLights> junctions)
        {
            Init(gm, spec.stopS);
            CrossS = spec.crossS;
            bool junction = _junction = spec.backS > 0f;
            BackS = junction ? spec.backS : CrossS * 2f - S;
            float crossB = junction ? BackS - 3.1f : CrossS;   // crossing on the far arm
            Vector3 cp = Map.SampleRouteByDistance(CrossS, 0f, out Vector3 cf);
            foreach (var j in junctions) if (j.Master == null && j.Guards(junction ? transform.position : cp, cf)) { Junction = j; break; }
            if (Junction != null) Junction.SetMaster(this, transform.position, transform.forward, Map.SampleRouteByDistance(BackS, 0f, out _), junction);
            _approachTrigger = spec.plan == SignalPlan.TurnsRedOnApproach && !gm.FreeRide;
            _t = _approachTrigger ? 0f : phase;
            _prevFront = float.MaxValue;

            if (!junction)
            {
                PaintStopLine(0f, -5.2f, -0.25f);
                if (Junction == null) PaintStopLine(BackS - S, 0.25f, 5.2f); // at a junction the other side stops beyond it
            }
            if (spec.paintZebra) PaintZebra(CrossS - S);

            float far = CrossS - S + 2.6f;
            BuildHead(AtKerb(far, -1f, 0.28f), 1f, 0f);
            if (junction || Junction == null) BuildHead(AtKerb(crossB - S - 2.6f, 1f, 0.28f), -1f, 180f);
            if (spec.plate >= 0)
            {
                Vector3 mast = AtKerb(far, -1f, 0.28f);
                CyclawMesh.Quad("NamePlate", transform, mast + new Vector3(1.35f, 4.95f, -0.07f), new Vector2(1.75f, 0.55f), "sign_junction_" + spec.plate, false, true);
            }
            BuildPedSignal(AtKerb(CrossS - S - 2.1f, -1f, 0.25f), 90f);
            BuildPedSignal(AtKerb(CrossS - S + 2.1f, 1f, 0.25f), -90f);

            for (int i = 0; i < 3; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                CityPerson.SpawnCrosser(transform, Gm, this, null, CrossS + (i - 1) * 0.85f, side, i == 2);
            }
            Apply();
        }

        private void BuildHead(Vector3 basePos, float armDir, float yaw)
        {
            Material pole = CyclawPalette.GetLitMaterial("PoleGrey", CyclawPalette.Hex("#C9D2DA"), 0.45f, 0.25f);
            Material box = CyclawPalette.GetLitMaterial("SignalBox", CyclawPalette.Hex("#3C4654"), 0.4f);
            Material visor = CyclawPalette.GetLitMaterial("SignalVisor", CyclawPalette.Hex("#232A34"), 0.3f);
            Pole(basePos, 5.9f, 0.10f);
            CyclawMesh.Box("Arm", transform, basePos + new Vector3(armDir * 1.9f, 5.55f, 0), new Vector3(3.9f, 0.11f, 0.11f), 0.05f, pole);
            var head = new GameObject("SignalHead").transform;
            head.SetParent(transform, false);
            head.localPosition = basePos + new Vector3(armDir * 3.15f, 5.45f, 0);
            head.localRotation = Quaternion.Euler(0, yaw, 0);
            CyclawMesh.Box("Housing", head, Vector3.zero, new Vector3(1.72f, 0.60f, 0.26f), 0.12f, box);
            var l = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                Vector3 c = new Vector3(-0.53f + i * 0.53f, 0, -0.14f);
                ChunkyCharacter.Part("Ring", PrimitiveType.Cylinder, head, c, new Vector3(0.49f, 0.03f, 0.49f), visor, Quaternion.Euler(90, 0, 0));
                l[i] = ChunkyCharacter.Part("Lamp", PrimitiveType.Sphere, head, c + new Vector3(0, 0, -0.02f), new Vector3(0.42f, 0.42f, 0.12f), visor).GetComponent<Renderer>();
                CyclawMesh.Box("Hood", head, c + new Vector3(0, 0.225f, -0.12f), new Vector3(0.44f, 0.03f, 0.26f), 0.014f, visor, 1f, 1f, Quaternion.Euler(6, 0, 0));
            }
            _lamps.Add(l);
            if (yaw == 0f)
            {
                _glow = new GameObject("Glow").AddComponent<Light>();
                _glow.transform.SetParent(head, false);
                _glow.transform.localPosition = new Vector3(0, -0.2f, -0.9f);
                _glow.type = LightType.Point; _glow.range = 7f; _glow.shadows = LightShadows.None;
            }
        }

        private void BuildPedSignal(Vector3 basePos, float yaw)
        {
            Pole(basePos, 2.9f, 0.05f);
            var h = new GameObject("PedSignal").transform;
            h.SetParent(transform, false);
            h.localPosition = basePos + Vector3.up * 2.55f;
            h.localRotation = Quaternion.Euler(0, yaw + 180f, 0);
            CyclawMesh.Box("Box", h, Vector3.zero, new Vector3(0.36f, 0.68f, 0.2f), 0.06f, CyclawPalette.GetLitMaterial("SignalBox", CyclawPalette.Hex("#3C4654"), 0.4f));
            _dont.Add(CyclawMesh.Box("Dont", h, new Vector3(0, 0.16f, -0.1f), new Vector3(0.25f, 0.25f, 0.03f), 0.012f, Off).GetComponent<Renderer>());
            _walk.Add(CyclawMesh.Box("Walk", h, new Vector3(0, -0.16f, -0.1f), new Vector3(0.25f, 0.25f, 0.03f), 0.012f, Off).GetComponent<Renderer>());
        }

        public static Material Off => _off != null ? _off : _off = CyclawPalette.GetLitMaterial("LampOff", CyclawPalette.Hex("#2A313C"), 0.7f);
        private static Material Lamp(string key, Color c) => CyclawPalette.GetLitMaterial("Lamp_" + key, c, 0.6f, 0f, c * 3.2f);
        public static Material LampGreen => Lamp("G", CyclawPalette.Hex("#12C9A0"));   // Japanese "blue" signals are blue-green
        public static Material LampYellow => Lamp("Y", CyclawPalette.Hex("#FFB300"));
        public static Material LampRed => Lamp("R", CyclawPalette.Hex("#FF2B2B"));

        private void Apply()
        {
            foreach (var l in _lamps)
            {
                l[0].sharedMaterial = Color == SignalColor.Green ? LampGreen : Off;
                l[1].sharedMaterial = Color == SignalColor.Yellow ? LampYellow : Off;
                l[2].sharedMaterial = Color == SignalColor.Red ? LampRed : Off;
            }
            if (_glow != null)
            {
                _glow.color = Color == SignalColor.Red ? UnityEngine.Color.red : Color == SignalColor.Yellow ? CyclawPalette.CautionYellow : CyclawPalette.Hex("#12C9A0");
                _glow.intensity = 2.2f;
            }
        }

        private void Update()
        {
            if (!Live() || !Gm.WorldLive) return;
            float line = D > 0f ? S : BackS, dist = (line - FrontS) * D;

            // "It always turns red when I'm in a hurry": stays green until the rider has fair braking room
            if (_approachTrigger)
            {
                if (dist < 40f && dist > 0f) { _approachTrigger = false; _t = Green; }
                else _t = Mathf.Min(_t, Green - 0.1f);
            }
            _t = (_t + Time.deltaTime) % (Green + Yellow + Red);

            SignalColor next = _t < Green ? SignalColor.Green : _t < Green + Yellow ? SignalColor.Yellow : SignalColor.Red;
            RedElapsed = next == SignalColor.Red ? _t - Green - Yellow : 0f;
            if (next != Color)
            {
                Color = next;
                Apply();
                if (next == SignalColor.Green)
                {
                    if (_waited && Gm.State == GameState.Playing) Gm.AwardSafeBonus("赤信号をしっかり待った！", 30);
                    _waited = _ticketed = false;
                }
            }
            bool walk = CrossTrafficGo, flash = Color == SignalColor.Red && RedElapsed >= Red - 3.2f && Mathf.Repeat(Time.time, 0.5f) < 0.25f;
            foreach (var r in _walk) r.sharedMaterial = walk || flash ? LampGreen : Off;
            foreach (var r in _dont) r.sharedMaterial = !walk && !flash && !(Color == SignalColor.Red && RedElapsed >= Red - 3.2f) ? LampRed : Off;

            if (D != _prevDir) { _prevDir = D; _prevFront = float.MaxValue; }
            if (Gm.State == GameState.Playing && OnCourse && !Player.IsCrashed && (D > 0f || _junction || Junction == null))
            {
                if (dist > -0.3f && dist < 46f) Announce(dist);
                if (Color == SignalColor.Red && dist > -0.3f && dist < 8f && Player.CurrentSpeed < 0.35f) _waited = true;
                if (Color == SignalColor.Red && !_ticketed && _prevFront < 4f && _prevFront >= -0.35f && dist < -0.35f)
                {
                    _ticketed = true; _waited = false;
                    Gm.ReportViolation(ViolationType.RedLight, transform.position);
                }
            }
            _prevFront = dist;
        }

        private void Announce(float dist)
        {
            int m = Mathf.Max(0, Mathf.RoundToInt(dist));
            if (Color == SignalColor.Red)
            {
                if (Player.CurrentSpeed < 0.5f && dist < 10f) Gm.RegisterAheadAlert($"赤信号  あと {Mathf.CeilToInt(Red - RedElapsed)} 秒で青", AlertTone.Safe, dist);
                else Gm.RegisterAheadAlert($"赤信号  {m}m 先の停止線で [S] 停止！", AlertTone.Danger, dist);
                if (dist < 30f) Gm.TryHandSignalBonus(this, HandSignal.Stop);
            }
            else if (Color == SignalColor.Yellow) Gm.RegisterAheadAlert($"黄信号  止まれるなら停止線で停止（{m}m）", AlertTone.Warning, dist);
            else Gm.RegisterAheadAlert($"青信号  左右を見て進もう（{m}m）", AlertTone.Safe, dist + 12f);
        }
    }

    /// <summary>
    /// 「止まれ」, only where the law needs it: at a junction or crossing without a signal (道交法43条), or before a driveway
    /// that crosses the pavement (道交法17条2項). Cars obey the junction signs exactly like the rider.
    /// </summary>
    public class StopSignZone : RouteZone
    {
        private bool _stopped, _done, _driveway;
        private float _still;
        private Renderer _pad;
        public bool ForCars => !_driveway;

        public void Setup(CyclawGameManager gm, float s, bool driveway = false)
        {
            Init(gm, s);
            _driveway = driveway;
            if (!driveway)
            {
                PaintStopLine(0f, -5.2f, -0.25f);
                Transform word = CyclawMesh.Quad("Tomare", transform, Vector3.zero, new Vector2(2.0f, 5.4f), "road_tomare", true);
                Vector3 wp = Map.SampleSlope(S - 4.6f, -3.1f, out Quaternion wq);
                word.SetPositionAndRotation(wp + wq * Vector3.up * 0.025f, wq * Quaternion.Euler(90, 0, 0));
                Vector3 foot = AtKerb(0.3f, -1f, 0.25f);
                Pole(foot, 2.8f);
                CyclawMesh.Quad("Sign", transform, foot + new Vector3(0, 2.6f, -0.08f), new Vector2(1.15f, 1.03f), "sign_stop", false, true);
            }
            _pad = Paint("ZonePad", -1.5f, -4.2f, new Vector3(1.7f, 0.016f, 2.4f), Pad("Wait", CyclawPalette.CautionYellow)).GetComponent<Renderer>();
        }

        private static Material Pad(string k, Color c) => CyclawPalette.GetLitMaterial("StopPad_" + k, c, 0.1f, 0f, c * 0.35f);

        private void Update()
        {
            if (!Live() || Gm.State != GameState.Playing) return;
            if (_done && FarAway) { _done = _stopped = false; _still = 0f; _pad.sharedMaterial = Pad("Wait", CyclawPalette.CautionYellow); }
            if (_done || Player.IsCrashed || !OnCourse || D < 0f) return;
            float dist = Ahead;
            int vision = CyclawSave.GetUpgradeLevel(UpgradeType.SafetyVision);

            if (dist > -0.6f && dist < 38f)
            {
                int m = Mathf.Max(0, Mathf.RoundToInt(dist));
                if (_stopped) Gm.RegisterAheadAlert(Player.IsLookingAround ? "右… 左… 右…  よく見て" : "停止 OK！  [E] で右・左・右を確認！", AlertTone.Safe, 0.1f);
                else if (m <= 7) Gm.RegisterAheadAlert(_driveway ? "歩道の手前で [S] 一時停止！  → [E] 左右確認" : "ここで [S] 完全停止！  → [E] 左右確認", AlertTone.Danger, dist);
                else Gm.RegisterAheadAlert(_driveway ? $"お店に入る前に 歩道の手前で一時停止（{m}m）" : $"「止まれ」  {m}m 先で一時停止", AlertTone.Warning, dist);
                if (dist > 1f && dist < 26f) Gm.TryHandSignalBonus(this, HandSignal.Stop);
            }

            if (dist < 4.5f + vision * 0.8f && dist > -0.6f)
            {
                _still = Player.CurrentSpeed < 0.2f ? _still + Time.deltaTime : 0f;
                if (!_stopped && _still > 0.25f)
                {
                    _stopped = true;
                    _pad.sharedMaterial = Pad("Stop", CyclawPalette.BrandBlue);
                    CyclawAudio.Instance?.PlayClick();
                }
                if (_stopped && Time.time - Player.LastLookCheckTime < BicycleController.LookSeconds + 2.5f && !Player.IsLookingAround)
                {
                    _done = true;
                    _pad.sharedMaterial = Pad("Ok", CyclawPalette.SafeGreen);
                    Gm.AwardSafeBonus("一時停止＋左右確認 完璧！", 35 + vision * 8);
                }
            }
            else if (dist <= -0.6f && dist > -8f)
            {
                _done = true;
                if (_stopped)
                {
                    _pad.sharedMaterial = Pad("Ok", CyclawPalette.SafeGreen);
                    Gm.AwardSafeBonus("一時停止 OK！次は [E] 確認もしよう", 12);
                }
                else if (!Player.IsDismounted)
                {
                    _pad.sharedMaterial = Pad("Bad", CyclawPalette.DangerRed);
                    Gm.ReportViolation(ViolationType.StopSign, transform.position);
                }
            }
        }
    }

    /// <summary>
    /// Zebra crossing without a signal. Someone waits at the kerb and steps out as the player approaches;
    /// 道交法38条: the rider must stop and let them finish.
    /// </summary>
    public class CrosswalkZone : RouteZone
    {
        private readonly List<CityPerson> _people = new List<CityPerson>();
        private float _prevDist = float.MaxValue;
        private bool _judged, _yielded;
        private int _seed;
        public bool Released { get; private set; }
        public bool Occupied { get { foreach (var p in _people) if (p != null && p.OnRoad) return true; return false; } }

        public void Setup(CyclawGameManager gm, float s, int seed, bool stopSignHere = false)
        {
            Init(gm, s);
            _seed = seed;
            PaintZebra(0f);
            if (!stopSignHere) PaintStopLine(-3.0f, -5.2f, -0.25f, 0.3f);
            if (!Map.Divided(s)) PaintStopLine(3.0f, 0.25f, 5.2f, 0.3f);
            Vector3 foot = AtKerb(2.4f, -1f, 0.25f);
            Pole(foot, 2.9f);
            CyclawMesh.Quad("Sign", transform, foot + new Vector3(0, 2.7f, -0.08f), new Vector2(0.95f, 0.95f), "sign_crosswalk", false, true);
            Gather();
        }

        private void Gather()
        {
            bool kids = _seed % 2 == 0;
            int n = kids ? 3 : 2;
            for (int i = 0; i < n; i++)
                _people.Add(CityPerson.SpawnCrosser(transform, Gm, null, this, S + (i - (n - 1) * 0.5f) * 0.8f, _seed % 3 == 1 ? 1f : -1f, kids));
        }

        private void Update()
        {
            if (!Live() || Gm.State != GameState.Playing) return;
            float dist = Ahead - 3.0f;
            if (Released && FarAway)
            {
                // New people gather at the crossing while nobody is looking
                foreach (var p in _people) if (p != null) Destroy(p.gameObject);
                _people.Clear();
                Released = _judged = _yielded = false;
                _seed++;
                Gather();
            }
            if (!Released && dist < 24f && dist > -2f && OnCourse) Released = true;

            if (OnCourse && !_judged && !Player.IsCrashed)
            {
                bool busy = Occupied;
                if (busy && dist < 34f && dist > -2f)
                {
                    if (Player.CurrentSpeed < 0.6f && dist < 9f) { _yielded = true; Gm.RegisterAheadAlert("歩行者優先  渡り終わるまで待とう", AlertTone.Safe, dist); }
                    else Gm.RegisterAheadAlert($"歩行者が横断中！  [S] 停止して譲ろう（{Mathf.Max(0, Mathf.RoundToInt(dist))}m）", AlertTone.Danger, dist);
                }
                if (_prevDist > -1.4f && _prevDist < 6f && dist <= -1.4f)
                {
                    _judged = true;
                    bool blocking = false;
                    foreach (var p in _people)
                        if (p != null && p.OnRoad && !p.HasPassed(Gm.PlayerLateral)) blocking = true;
                    if (blocking && !Player.IsDismounted) Gm.ReportViolation(ViolationType.PedestrianObstruction, transform.position);
                    else if (_yielded) Gm.AwardSafeBonus("横断歩道で歩行者に譲った！", 35);
                }
            }
            _prevDist = dist;
        }
    }
}
