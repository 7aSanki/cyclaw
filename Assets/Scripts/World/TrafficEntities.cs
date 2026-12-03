using UnityEngine;

namespace Cyclaw
{
    public enum SignalColor { Green, Yellow, Red }

    /// <summary>
    /// High-visibility Japanese Traffic Signal facing DIRECTLY toward the approaching player (-Z),
    /// with oversized glowing LED bulbs on both sides, a real colored PointLight glow,
    /// an illuminated ground Stop Bar (Red = Stop / Green = Go), and HUD Ahead-Alert integration!
    /// </summary>
    public class TrafficSignalZone : MonoBehaviour
    {
        public SignalColor CurrentColor { get; private set; } = SignalColor.Green;
        public float greenDuration = 8f;
        public float yellowDuration = 2.6f;
        public float redDuration = 6.5f;
        public bool isTrollLight;

        private float _timer;
        private bool _trollTriggered;
        private bool _violatedThisCycle;
        private bool _rewardedWait;
        private float _waitAccum;

        private Renderer _redFront, _redBack;
        private Renderer _yellowFront, _yellowBack;
        private Renderer _greenFront, _greenBack;
        private Renderer _stopBarGlow;
        private Light _signalPointLight;

        private BicycleController _player;
        private CyclawGameManager _gm;

        public void Setup(BicycleController player, CyclawGameManager gm, bool troll, float phaseOffset)
        {
            _player = player;
            _gm = gm;
            isTrollLight = troll;
            _timer = phaseOffset;
            BuildVisual();
            UpdateLightState(SignalColor.Green);
        }

        private void BuildVisual()
        {
            Material matPole = CyclawPalette.GetLitMaterial("SignalPole", CyclawPalette.BikeChrome, 0.45f, 0.5f);
            Material matHousing = CyclawPalette.GetLitMaterial("SignalHousing", CyclawPalette.InkDark, 0.25f);
            Material matWhiteLine = CyclawPalette.GetLitMaterial("StopLineWhite", CyclawPalette.BrandCream, 0.1f, 0f, CyclawPalette.BrandCream * 0.35f);

            // Pole on the left curb, overhanging arm centered RIGHT OVER the blue bike lane (X = 0)!
            MakeBox("Pole", new Vector3(-2.6f, 2.5f, 0f), new Vector3(0.28f, 5.0f, 0.28f), matPole);
            MakeBox("Arm", new Vector3(-0.9f, 4.75f, 0f), new Vector3(3.8f, 0.22f, 0.22f), matPole);
            MakeBox("Box", new Vector3(0.2f, 4.65f, 0f), new Vector3(2.8f, 0.96f, 0.42f), matHousing);
            // White high-contrast backing rim around signal box so it pops against bright blue sky!
            MakeBox("BoxRim", new Vector3(0.2f, 4.65f, 0.02f), new Vector3(2.96f, 1.12f, 0.30f), matWhiteLine);

            // Oversized glowing LED bulbs on FRONT (-Z facing approaching player!) AND BACK (+Z)
            _greenFront  = MakeBulb("GreenF",  new Vector3(-0.65f, 4.65f, -0.26f));
            _yellowFront = MakeBulb("YellowF", new Vector3( 0.20f, 4.65f, -0.26f));
            _redFront    = MakeBulb("RedF",    new Vector3( 1.05f, 4.65f, -0.26f));

            _greenBack   = MakeBulb("GreenB",  new Vector3(-0.65f, 4.65f,  0.26f));
            _yellowBack  = MakeBulb("YellowB", new Vector3( 0.20f, 4.65f,  0.26f));
            _redBack     = MakeBulb("RedB",    new Vector3( 1.05f, 4.65f,  0.26f));

            // Real PointLight under signal head so the glow illuminates the signal housing & road
            var lGo = new GameObject("SignalGlowLight");
            lGo.transform.SetParent(transform, false);
            lGo.transform.localPosition = new Vector3(0.2f, 4.4f, -1.2f);
            _signalPointLight = lGo.AddComponent<Light>();
            _signalPointLight.type = LightType.Point;
            _signalPointLight.range = 14f;
            _signalPointLight.intensity = 10f;
            _signalPointLight.shadows = LightShadows.None;

            // Thick White Stop Line right across the bike lane at Z = -3.2m
            MakeBox("StopLine", new Vector3(0.2f, 0.08f, -3.2f), new Vector3(5.4f, 0.06f, 0.65f), matWhiteLine);

            // Diegetic Glowing Road Strip directly behind the white line (RED = DO NOT CROSS! GREEN = GO!)
            var barGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barGo.name = "StopBarGlow";
            Destroy(barGo.GetComponent<Collider>());
            barGo.transform.SetParent(transform, false);
            barGo.transform.localPosition = new Vector3(0.2f, 0.11f, -2.5f);
            barGo.transform.localScale = new Vector3(5.2f, 0.08f, 0.32f);
            _stopBarGlow = barGo.GetComponent<Renderer>();
            _stopBarGlow.sharedMaterial = CyclawPalette.CreateUniqueLitMaterial("StopBarGlowMat", CyclawPalette.SafeGreen, 0.4f);
        }

        private void MakeBox(string n, Vector3 lp, Vector3 ls, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = lp;
            go.transform.localScale = ls;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private Renderer MakeBulb(string n, Vector3 lp)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = n;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = lp;
            go.transform.localScale = Vector3.one * 0.62f;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = CyclawPalette.CreateUniqueLitMaterial(n, CyclawPalette.InkDark, 0.8f);
            return r;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing || _player == null) return;

            _timer += Time.deltaTime;
            float cycle = greenDuration + yellowDuration + redDuration;
            float t = _timer % cycle;

            Vector3 localPlayer = transform.InverseTransformPoint(_player.transform.position);
            float distAhead = -localPlayer.z; // Positive when player is approaching from behind (-Z)

            // Troll red light (Stage 2+ only): smoothly turns Yellow with plenty of braking room (32m)
            if (isTrollLight && !_trollTriggered && distAhead < 34f && distAhead > 22f && Mathf.Abs(localPlayer.x) < 12f)
            {
                _trollTriggered = true;
                _timer = greenDuration + 0.05f;
                t = _timer % cycle;
            }

            SignalColor next = t < greenDuration ? SignalColor.Green : (t < greenDuration + yellowDuration ? SignalColor.Yellow : SignalColor.Red);
            if (next != CurrentColor)
            {
                UpdateLightState(next);
                if (next == SignalColor.Green)
                {
                    _violatedThisCycle = false;
                    if (_rewardedWait)
                    {
                        _gm.AwardSafeBonus("赤信号をしっかり待った！完璧！", 30);
                        _rewardedWait = false;
                    }
                }
            }

            // Register live HUD Ahead-Alert when approaching within 52m!
            if (distAhead > 1.5f && distAhead < 52f && Mathf.Abs(localPlayer.x) < 14f)
            {
                int m = Mathf.Max(1, Mathf.RoundToInt(distAhead));
                if (CurrentColor == SignalColor.Red)
                {
                    if (distAhead < 10f && _player.CurrentSpeed < 1.0f)
                        _gm.RegisterAheadAlert($"● 赤信号で待機中 — 青に変わるまで待とう！", AlertTone.Safe, distAhead);
                    else
                        _gm.RegisterAheadAlert($"● 前方 赤信号（あと {m}m）— 白線の前で [S] ストップ！", AlertTone.Danger, distAhead);
                }
                else if (CurrentColor == SignalColor.Yellow)
                {
                    _gm.RegisterAheadAlert($"● 前方 黄信号（あと {m}m）— [S] ブレーキ準備！", AlertTone.Warning, distAhead);
                }
                else
                {
                    _gm.RegisterAheadAlert($"● 前方 青信号（あと {m}m）— そのまま通過 OK", AlertTone.Safe, distAhead);
                }
            }

            // Reward waiting calmly before stop line during Red
            if (CurrentColor == SignalColor.Red && localPlayer.z > -12f && localPlayer.z < -2.2f && Mathf.Abs(localPlayer.x) < 9f)
            {
                if (_player.CurrentSpeed < 0.9f)
                {
                    _waitAccum += Time.deltaTime;
                    if (_waitAccum > 1.0f) _rewardedWait = true;
                }
            }

            // Violation ONLY if crossing past the stop line while RED
            if (CurrentColor == SignalColor.Red && !_violatedThisCycle && localPlayer.z > -1.0f && localPlayer.z < 4.0f && Mathf.Abs(localPlayer.x) < 8.5f)
            {
                _violatedThisCycle = true;
                _gm.ReportViolation(ViolationType.RedLight, transform.position);
            }
        }

        private void UpdateLightState(SignalColor c)
        {
            CurrentColor = c;
            SetBulb(_greenFront,  c == SignalColor.Green,  CyclawPalette.SafeGreen);
            SetBulb(_greenBack,   c == SignalColor.Green,  CyclawPalette.SafeGreen);
            SetBulb(_yellowFront, c == SignalColor.Yellow, CyclawPalette.CautionYellow);
            SetBulb(_yellowBack,  c == SignalColor.Yellow, CyclawPalette.CautionYellow);
            SetBulb(_redFront,    c == SignalColor.Red,    CyclawPalette.DangerRed);
            SetBulb(_redBack,     c == SignalColor.Red,    CyclawPalette.DangerRed);

            Color activeCol = c == SignalColor.Red ? CyclawPalette.DangerRed :
                              (c == SignalColor.Yellow ? CyclawPalette.CautionYellow : CyclawPalette.SafeGreen);

            if (_signalPointLight != null)
            {
                _signalPointLight.color = activeCol;
                _signalPointLight.intensity = c == SignalColor.Red ? 16f : 11f;
            }

            if (_stopBarGlow != null)
            {
                _stopBarGlow.material.SetColor("_BaseColor", activeCol);
                _stopBarGlow.material.EnableKeyword("_EMISSION");
                _stopBarGlow.material.SetColor("_EmissionColor", activeCol * (c == SignalColor.Red ? 3.2f : 1.4f));
            }
        }

        private static void SetBulb(Renderer r, bool on, Color c)
        {
            if (r == null) return;
            r.material.SetColor("_BaseColor", on ? c : CyclawPalette.Hex("#1A202C"));
            if (on)
            {
                r.material.EnableKeyword("_EMISSION");
                r.material.SetColor("_EmissionColor", c * 4.2f);
            }
            else
            {
                r.material.SetColor("_EmissionColor", Color.black);
            }
        }
    }

    /// <summary>
    /// High-visibility Japanese 「止まれ」 (Stop Sign) centered on the bike lane:
    /// bright red sign + white border + glowing ground stop zone that turns GREEN once satisfied!
    /// </summary>
    public class StopSignZone : MonoBehaviour
    {
        private BicycleController _player;
        private CyclawGameManager _gm;
        private bool _stoppedHere;
        private bool _checkedHere;
        private bool _resolved;
        private Renderer _zoneGlow;

        public void Setup(BicycleController player, CyclawGameManager gm)
        {
            _player = player;
            _gm = gm;
            BuildVisual();
        }

        private void BuildVisual()
        {
            Material matPole = CyclawPalette.GetLitMaterial("StopPole", CyclawPalette.BikeChrome, 0.5f, 0.4f);
            Material matRed = CyclawPalette.GetLitMaterial("StopSignRed", CyclawPalette.StopRed, 0.3f, 0f, CyclawPalette.StopRed * 0.8f);
            Material matWhite = CyclawPalette.GetLitMaterial("StopLineWhite", CyclawPalette.BrandCream, 0.1f, 0f, CyclawPalette.BrandCream * 0.35f);

            // Pole on the immediate left edge of the bike lane (X = -2.3m)
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pole.GetComponent<Collider>());
            pole.transform.SetParent(transform, false);
            pole.transform.localPosition = new Vector3(-2.3f, 1.55f, 0f);
            pole.transform.localScale = new Vector3(0.14f, 1.55f, 0.14f);
            pole.GetComponent<Renderer>().sharedMaterial = matPole;

            // High-contrast red plate + white inner outline facing -Z (player)
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(plate.GetComponent<Collider>());
            plate.transform.SetParent(transform, false);
            plate.transform.localPosition = new Vector3(-2.3f, 2.95f, 0f);
            plate.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            plate.transform.localScale = new Vector3(1.15f, 1.15f, 0.12f);
            plate.GetComponent<Renderer>().sharedMaterial = matRed;

            var innerBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(innerBar.GetComponent<Collider>());
            innerBar.transform.SetParent(transform, false);
            innerBar.transform.localPosition = new Vector3(-2.3f, 2.95f, -0.07f);
            innerBar.transform.localScale = new Vector3(0.75f, 0.18f, 0.04f);
            innerBar.GetComponent<Renderer>().sharedMaterial = matWhite;

            // Thick white stop line centered right on the bike lane (X = 0)
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(line.GetComponent<Collider>());
            line.transform.SetParent(transform, false);
            line.transform.localPosition = new Vector3(0.1f, 0.08f, -1.6f);
            line.transform.localScale = new Vector3(4.8f, 0.06f, 0.6f);
            line.GetComponent<Renderer>().sharedMaterial = matWhite;

            // Glowing ground indicator pad right before the line (Red -> Amber when stopped -> Green when E-checked!)
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(pad.GetComponent<Collider>());
            pad.transform.SetParent(transform, false);
            pad.transform.localPosition = new Vector3(0.1f, 0.06f, -4.2f);
            pad.transform.localScale = new Vector3(4.4f, 0.04f, 4.2f);
            _zoneGlow = pad.GetComponent<Renderer>();
            _zoneGlow.sharedMaterial = CyclawPalette.CreateUniqueLitMaterial("StopZoneGlow", CyclawPalette.CautionYellow, 0.2f, 0f, CyclawPalette.CautionYellow * 0.7f);
        }

        private void Update()
        {
            if (_resolved || _gm == null || _gm.State != GameState.Playing || _player == null) return;

            Vector3 lp = transform.InverseTransformPoint(_player.transform.position);
            if (Mathf.Abs(lp.x) > 10f) return;

            float distAhead = -lp.z;
            int visionLv = CyclawSave.GetUpgradeLevel(UpgradeType.SafetyVision);
            float checkZoneBack = -9.5f - visionLv * 1.5f;

            // Live Ahead-Alert so player NEVER gets surprised by a Stop Sign!
            if (distAhead > -0.5f && distAhead < 42f)
            {
                int m = Mathf.Max(0, Mathf.RoundToInt(distAhead));
                if (_stoppedHere)
                    _gm.RegisterAheadAlert("✓ 停止 OK！あとは [E] 左右確認でクリア！", AlertTone.Safe, distAhead);
                else if (m <= 6)
                    _gm.RegisterAheadAlert("▼ 今ここで [S] 停止 ＋ [E] 左右確認！", AlertTone.Warning, distAhead);
                else
                    _gm.RegisterAheadAlert($"▼ 前方「止まれ」（あと {m}m）— 停止 ＋ [E] 左右確認！", AlertTone.Warning, distAhead);
            }

            if (lp.z > checkZoneBack && lp.z < 1.0f)
            {
                if (_player.CurrentSpeed < 1.5f)
                {
                    _stoppedHere = true;
                    SetPadColor(CyclawPalette.BrandBlue);
                }
                if (Time.time - _player.LastLookCheckTime < 2.8f) _checkedHere = true;

                if (_stoppedHere && _checkedHere)
                {
                    _resolved = true;
                    SetPadColor(CyclawPalette.SafeGreen);
                    _gm.AwardSafeBonus("一時停止＋左右確認 完璧！", 35 + visionLv * 8);
                }
            }
            else if (lp.z >= 1.5f && lp.z < 6.0f)
            {
                _resolved = true;
                SetPadColor(CyclawPalette.DangerRed);
                _gm.ReportViolation(ViolationType.StopSign, transform.position);
            }
        }

        private void SetPadColor(Color c)
        {
            if (_zoneGlow == null) return;
            _zoneGlow.material.SetColor("_BaseColor", c);
            _zoneGlow.material.EnableKeyword("_EMISSION");
            _zoneGlow.material.SetColor("_EmissionColor", c * 0.9f);
        }
    }

    /// <summary>
    /// Stylized Human Fall Flat pedestrian crossing the street on a crosswalk.
    /// Yielding awards Safe Points; rushing past triggers Pedestrian Obstruction; hitting = Collision!
    /// </summary>
    public class CrosswalkPedestrian : MonoBehaviour
    {
        private Vector3 _startPos;
        private Vector3 _endPos;
        private float _walkSpeed = 1.6f;
        private float _t;
        private bool _forward = true;
        private bool _isSchoolKid;

        private BicycleController _player;
        private CyclawGameManager _gm;
        private bool _interacted;
        private Transform _bodyPivot;

        public void Setup(Vector3 start, Vector3 end, bool schoolKid, BicycleController player, CyclawGameManager gm)
        {
            _startPos = start;
            _endPos = end;
            _isSchoolKid = schoolKid;
            _walkSpeed = schoolKid ? 2.3f : 1.4f;
            _player = player;
            _gm = gm;
            transform.position = start;
            BuildVisual();
        }

        private void BuildVisual()
        {
            _bodyPivot = new GameObject("PedBody").transform;
            _bodyPivot.SetParent(transform, false);

            float s = _isSchoolKid ? 0.76f : 1.0f;
            Color shirt = _isSchoolKid ? CyclawPalette.CautionYellow : CyclawPalette.CharMisaki;
            Material matShirt = CyclawPalette.GetLitMaterial(_isSchoolKid ? "KidShirt" : "PedShirt", shirt, 0.25f);
            Material matSkin = CyclawPalette.GetLitMaterial("PedSkin", CyclawPalette.SkinWarm, 0.25f);
            Material matPants = CyclawPalette.GetLitMaterial("PedPants", CyclawPalette.PantsNavy, 0.2f);
            Material matHat = CyclawPalette.GetLitMaterial("KidCap", CyclawPalette.CautionYellow, 0.3f);

            MakePrim(PrimitiveType.Capsule, _bodyPivot, new Vector3(0, 0.85f * s, 0), new Vector3(0.42f * s, 0.42f * s, 0.34f * s), matShirt);
            MakePrim(PrimitiveType.Sphere, _bodyPivot, new Vector3(0, 1.45f * s, 0), Vector3.one * (0.34f * s), matSkin);
            MakePrim(PrimitiveType.Capsule, _bodyPivot, new Vector3(0, 0.35f * s, 0), new Vector3(0.32f * s, 0.35f * s, 0.28f * s), matPants);
            if (_isSchoolKid)
            {
                MakePrim(PrimitiveType.Sphere, _bodyPivot, new Vector3(0, 1.6f * s, 0), new Vector3(0.37f * s, 0.18f * s, 0.37f * s), matHat);
                MakePrim(PrimitiveType.Cube, _bodyPivot, new Vector3(0, 0.9f * s, -0.22f * s), new Vector3(0.3f * s, 0.34f * s, 0.16f * s), CyclawPalette.GetLitMaterial("Randoseru", CyclawPalette.DangerRed, 0.3f));
            }
        }

        private static void MakePrim(PrimitiveType t, Transform p, Vector3 lp, Vector3 ls, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(p, false);
            g.transform.localPosition = lp;
            g.transform.localScale = ls;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing || _player == null) return;

            float distAB = Mathf.Max(1f, Vector3.Distance(_startPos, _endPos));
            _t += (_walkSpeed / distAB) * Time.deltaTime * (_forward ? 1f : -1f);
            if (_t >= 1f) { _t = 1f; _forward = false; }
            else if (_t <= 0f) { _t = 0f; _forward = true; }

            Vector3 target = Vector3.Lerp(_startPos, _endPos, _t);
            Vector3 moveDir = (_forward ? (_endPos - _startPos) : (_startPos - _endPos));
            moveDir.y = 0f;
            if (moveDir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(moveDir.normalized, Vector3.up);
            transform.position = target;

            if (_bodyPivot != null)
                _bodyPivot.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(Time.time * 7f)) * 0.08f, 0f);

            Vector3 toPed = transform.position - _player.transform.position;
            float playerDist = toPed.magnitude;
            if (!_interacted && playerDist < 24f && Vector3.Dot(toPed.normalized, _player.transform.forward) > 0.35f)
            {
                string who = _isSchoolKid ? "小学生が横断中" : "歩行者が横断中";
                _gm.RegisterAheadAlert($"● {who}（あと {Mathf.RoundToInt(playerDist)}m）— [Ctrl]徐行か停止で譲ろう！", AlertTone.Warning, playerDist);
            }

            if (!_interacted)
            {
                if (playerDist < 1.35f)
                {
                    _interacted = true;
                    _gm.ReportViolation(ViolationType.Collision, transform.position);
                }
                else if (playerDist < 3.6f)
                {
                    if (_player.CurrentSpeed > 4.4f && !_player.IsDismounted && !_player.IsCrawling)
                    {
                        _interacted = true;
                        _gm.ReportViolation(ViolationType.PedestrianObstruction, transform.position);
                    }
                    else if (_player.CurrentSpeed < 2.2f || _player.IsDismounted || _player.IsCrawling)
                    {
                        _interacted = true;
                        _gm.AwardSafeBonus("歩行者に優しく道を譲った！", 30);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Cute Koganei stray cat gag event: darts across the street; ring Space bell or brake safely for +SP!
    /// </summary>
    public class KoganeiCatHazard : MonoBehaviour
    {
        private Vector3 _origin;
        private Vector3 _crossDir;
        private BicycleController _player;
        private CyclawGameManager _gm;
        private bool _triggered;
        private bool _resolved;
        private bool _pausedByBell;
        private float _dartProgress;

        public void Setup(Vector3 roadCenter, Vector3 rightDir, BicycleController player, CyclawGameManager gm)
        {
            _origin = roadCenter - rightDir * 4.5f;
            _crossDir = rightDir;
            _player = player;
            _gm = gm;
            transform.position = _origin;
            BuildCatVisual();

            if (_player != null) _player.OnBellRung += HandleBell;
        }

        private void OnDestroy()
        {
            if (_player != null) _player.OnBellRung -= HandleBell;
        }

        private void HandleBell()
        {
            if (_resolved || _player == null) return;
            if (Vector3.Distance(transform.position, _player.transform.position) < 22f)
            {
                _pausedByBell = true;
                _resolved = true;
                _gm?.AwardSafeBonus("猫にベルで優しく注意喚起！ニャー！", 25);
            }
        }

        private void BuildCatVisual()
        {
            Material matCat = CyclawPalette.GetLitMaterial("CatOrange", CyclawPalette.CatOrange, 0.25f);
            Material matCream = CyclawPalette.GetLitMaterial("CatBelly", CyclawPalette.BrandCream, 0.2f);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            body.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body.transform.localScale = new Vector3(0.28f, 0.38f, 0.28f);
            body.GetComponent<Renderer>().sharedMaterial = matCat;

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(transform, false);
            head.transform.localPosition = new Vector3(0.36f, 0.42f, 0f);
            head.transform.localScale = Vector3.one * 0.30f;
            head.GetComponent<Renderer>().sharedMaterial = matCat;

            var earL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(earL.GetComponent<Collider>());
            earL.transform.SetParent(transform, false);
            earL.transform.localPosition = new Vector3(0.38f, 0.58f, -0.08f);
            earL.transform.localScale = new Vector3(0.07f, 0.13f, 0.07f);
            earL.GetComponent<Renderer>().sharedMaterial = matCream;

            var earR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(earR.GetComponent<Collider>());
            earR.transform.SetParent(transform, false);
            earR.transform.localPosition = new Vector3(0.38f, 0.58f, 0.08f);
            earR.transform.localScale = new Vector3(0.07f, 0.13f, 0.07f);
            earR.GetComponent<Renderer>().sharedMaterial = matCream;

            var tail = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(tail.GetComponent<Collider>());
            tail.transform.SetParent(transform, false);
            tail.transform.localPosition = new Vector3(-0.38f, 0.48f, 0f);
            tail.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            tail.transform.localScale = new Vector3(0.08f, 0.25f, 0.08f);
            tail.GetComponent<Renderer>().sharedMaterial = matCat;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing || _player == null) return;

            float d = Vector3.Distance(transform.position, _player.transform.position);
            if (!_triggered && d < 28f)
            {
                _triggered = true;
            }

            if (_triggered && !_resolved && d < 28f)
            {
                _gm.RegisterAheadAlert($"！ 地域猫が飛び出した！ [Space]ベル または [S]ブレーキ！", AlertTone.Warning, d);
            }

            if (_triggered && !_pausedByBell)
            {
                _dartProgress += Time.deltaTime * 3.4f;
                transform.position = _origin + _crossDir * Mathf.Clamp(_dartProgress, 0f, 10f);
                transform.rotation = Quaternion.LookRotation(_crossDir, Vector3.up) * Quaternion.Euler(0f, -90f, 0f);
            }

            if (!_resolved && d < 1.25f)
            {
                _resolved = true;
                _gm.ReportViolation(ViolationType.Collision, transform.position);
            }
            else if (!_resolved && _triggered && d < 5.0f && _player.CurrentSpeed < 1.8f)
            {
                _resolved = true;
                _gm.AwardSafeBonus("猫ちゃん回避！ナイスブレーキ！", 30);
            }
        }
    }

    public class TrafficVehicle : MonoBehaviour
    {
        private Vector3 _ptA;
        private Vector3 _ptB;
        private float _speed = 7.5f;
        private float _t;
        private bool _isPolice;
        private BicycleController _player;
        private CyclawGameManager _gm;
        private Renderer _sirenBulb;
        private float _hitCooldown;

        public void Setup(Vector3 a, Vector3 b, bool police, float startT, BicycleController player, CyclawGameManager gm)
        {
            _ptA = a;
            _ptB = b;
            _isPolice = police;
            _t = startT;
            _speed = police ? 8.5f : 6.5f;
            _player = player;
            _gm = gm;
            BuildCarVisual();
        }

        private void BuildCarVisual()
        {
            Color bodyCol = _isPolice ? CyclawPalette.PoliceWhite : CyclawPalette.CarSedanA;
            Material matBody = CyclawPalette.GetLitMaterial(_isPolice ? "PoliceCarWhite" : "SedanBody", bodyCol, 0.6f, 0.2f);
            Material matLower = CyclawPalette.GetLitMaterial("PoliceCarLower", _isPolice ? CyclawPalette.InkDark : CyclawPalette.CarSedanC, 0.5f, 0.2f);
            Material matGlass = CyclawPalette.GetLitMaterial("CarGlass", CyclawPalette.PanelBorder, 0.85f, 0.2f);
            Material matWheel = CyclawPalette.GetLitMaterial("CarWheel", CyclawPalette.BikeTireRubber, 0.15f);

            MakePart(PrimitiveType.Cube, new Vector3(0, 0.65f, 0), new Vector3(1.85f, 0.72f, 4.1f), matLower);
            MakePart(PrimitiveType.Cube, new Vector3(0, 1.05f, 0), new Vector3(1.82f, 0.35f, 4.0f), matBody);
            MakePart(PrimitiveType.Cube, new Vector3(0, 1.52f, -0.15f), new Vector3(1.56f, 0.65f, 2.15f), matGlass);

            Vector3[] wPos = { new(-0.92f, 0.35f, 1.3f), new(0.92f, 0.35f, 1.3f), new(-0.92f, 0.35f, -1.3f), new(0.92f, 0.35f, -1.3f) };
            foreach (var wp in wPos)
                MakePart(PrimitiveType.Cylinder, wp, new Vector3(0.68f, 0.16f, 0.68f), matWheel, Quaternion.Euler(0, 0, 90));

            if (_isPolice)
            {
                var siren = MakePart(PrimitiveType.Cube, new Vector3(0, 1.96f, 0f), new Vector3(0.85f, 0.22f, 0.26f),
                    CyclawPalette.CreateUniqueLitMaterial("PoliceSiren", CyclawPalette.DangerRed, 0.8f, 0f, CyclawPalette.DangerRed * 3f));
                _sirenBulb = siren.GetComponent<Renderer>();
            }
        }

        private GameObject MakePart(PrimitiveType t, Vector3 lp, Vector3 ls, Material mat, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(t);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.localPosition = lp;
            g.transform.localRotation = rot ?? Quaternion.identity;
            g.transform.localScale = ls;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing) return;
            float dist = Mathf.Max(2f, Vector3.Distance(_ptA, _ptB));
            _t = (_t + (_speed / dist) * Time.deltaTime) % 1f;
            transform.position = Vector3.Lerp(_ptA, _ptB, _t);
            Vector3 dir = (_ptB - _ptA);
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

            if (_sirenBulb != null)
            {
                float pulse = 1.5f + 2.5f * Mathf.Abs(Mathf.Sin(Time.time * 9f));
                _sirenBulb.material.SetColor("_EmissionColor", CyclawPalette.DangerRed * pulse);
            }

            if (_hitCooldown > 0f) _hitCooldown -= Time.deltaTime;
            if (_player != null && _hitCooldown <= 0f)
            {
                float pd = Vector3.Distance(transform.position, _player.transform.position);
                if (pd < 2.2f)
                {
                    _hitCooldown = 3.5f;
                    _gm.ReportViolation(ViolationType.Collision, transform.position);
                }
            }
        }
    }

    public class LawPolicePopIn : MonoBehaviour
    {
        private float _life;
        private Transform _officer;
        private Transform _cone;
        private Vector3 _coneVel;

        public static void SpawnAt(Vector3 nearPlayer, Vector3 playerRight, Vector3 playerForward)
        {
            var go = new GameObject("LawPolicePopIn");
            go.transform.position = nearPlayer + playerRight * 2.1f + playerForward * 2.8f;
            go.transform.rotation = Quaternion.LookRotation(-playerForward, Vector3.up);
            go.AddComponent<LawPolicePopIn>().Init();
        }

        private void Init()
        {
            _life = 2.1f;
            _officer = new GameObject("Officer").transform;
            _officer.SetParent(transform, false);

            Material matNavy = CyclawPalette.GetLitMaterial("OfficerNavy", CyclawPalette.PoliceNavy, 0.25f);
            Material matSkin = CyclawPalette.GetLitMaterial("OfficerSkin", CyclawPalette.SkinWarm, 0.25f);
            Material matGold = CyclawPalette.GetLitMaterial("OfficerBadge", CyclawPalette.AccentGold, 0.7f, 0.5f);
            Material matCone = CyclawPalette.GetLitMaterial("SafetyCone", CyclawPalette.ConeOrange, 0.35f, 0f, CyclawPalette.ConeOrange * 0.4f);

            MakePrim(PrimitiveType.Capsule, _officer, new Vector3(0, 0.9f, 0), new Vector3(0.45f, 0.55f, 0.35f), matNavy);
            MakePrim(PrimitiveType.Sphere, _officer, new Vector3(0, 1.62f, 0), Vector3.one * 0.35f, matSkin);
            MakePrim(PrimitiveType.Cylinder, _officer, new Vector3(0, 1.82f, 0), new Vector3(0.38f, 0.08f, 0.38f), matNavy);
            MakePrim(PrimitiveType.Cube, _officer, new Vector3(0, 1.84f, 0.16f), new Vector3(0.12f, 0.08f, 0.06f), matGold);
            MakePrim(PrimitiveType.Cylinder, _officer, new Vector3(0.36f, 1.55f, 0.1f), new Vector3(0.07f, 0.35f, 0.07f),
                CyclawPalette.GetLitMaterial("RedWand", CyclawPalette.DangerRed, 0.5f, 0f, CyclawPalette.DangerRed * 2.5f));

            var coneGo = MakePrim(PrimitiveType.Cylinder, transform, new Vector3(-0.6f, 0.4f, 0f), new Vector3(0.38f, 0.45f, 0.38f), matCone);
            _cone = coneGo.transform;
            _coneVel = new Vector3(-1.4f, 5.8f, 0.8f);
        }

        private static GameObject MakePrim(PrimitiveType t, Transform p, Vector3 lp, Vector3 ls, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(p, false);
            g.transform.localPosition = lp;
            g.transform.localScale = ls;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        private void Update()
        {
            _life -= Time.deltaTime;
            if (_life <= 0f) { Destroy(gameObject); return; }

            float popScale = _life > 1.85f ? Mathf.Lerp(0.05f, 1.12f, (2.1f - _life) / 0.25f) : (_life < 0.35f ? _life / 0.35f : 1f);
            _officer.localScale = Vector3.one * popScale;
            _officer.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 0.18f, 0f);

            if (_cone != null)
            {
                _coneVel.y -= 14f * Time.deltaTime;
                _cone.localPosition += _coneVel * Time.deltaTime;
                if (_cone.localPosition.y < 0.35f)
                {
                    _cone.localPosition = new Vector3(_cone.localPosition.x, 0.35f, _cone.localPosition.z);
                    _coneVel.y = Mathf.Abs(_coneVel.y) * 0.45f;
                }
                _cone.Rotate(240f * Time.deltaTime, 180f * Time.deltaTime, 0f);
            }
        }
    }

    public class StageGoalArch : MonoBehaviour
    {
        private BicycleController _player;
        private CyclawGameManager _gm;
        private Transform _beacon;
        private bool _cleared;

        public void Setup(Vector3 pos, Vector3 roadForward, BicycleController player, CyclawGameManager gm)
        {
            transform.position = pos;
            roadForward.y = 0f;
            if (roadForward.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(roadForward.normalized, Vector3.up);
            _player = player;
            _gm = gm;
            BuildVisual();
        }

        private void BuildVisual()
        {
            Material matPillar = CyclawPalette.GetLitMaterial("GoalPillar", CyclawPalette.BrandBlue, 0.5f, 0.1f, CyclawPalette.BrandBlue * 0.6f);
            Material matBanner = CyclawPalette.GetLitMaterial("GoalBanner", CyclawPalette.SafeGreen, 0.4f, 0f, CyclawPalette.SafeGreen * 1.4f);
            Material matBeacon = CyclawPalette.GetLitMaterial("GoalBeacon", CyclawPalette.AccentGold, 0.2f, 0f, CyclawPalette.AccentGold * 2.2f);

            MakeBox("PillarL", new Vector3(-4.2f, 2.7f, 0f), new Vector3(0.45f, 5.4f, 0.45f), matPillar);
            MakeBox("PillarR", new Vector3(4.2f, 2.7f, 0f), new Vector3(0.45f, 5.4f, 0.45f), matPillar);
            MakeBox("TopBanner", new Vector3(0f, 5.3f, 0f), new Vector3(9.2f, 1.0f, 0.5f), matBanner);
            MakeBox("GoalPad", new Vector3(0f, 0.08f, 0f), new Vector3(8.0f, 0.06f, 2.4f), matBanner);

            var beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(beacon.GetComponent<Collider>());
            beacon.transform.SetParent(transform, false);
            beacon.transform.localPosition = new Vector3(0f, 22f, 0f);
            beacon.transform.localScale = new Vector3(0.55f, 18f, 0.55f);
            beacon.GetComponent<Renderer>().sharedMaterial = matBeacon;
            _beacon = beacon.transform;
        }

        private void MakeBox(string n, Vector3 lp, Vector3 ls, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = n;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.localPosition = lp;
            g.transform.localScale = ls;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        private void Update()
        {
            if (_beacon != null) _beacon.Rotate(0f, 45f * Time.deltaTime, 0f);
            if (_cleared || _gm == null || _gm.State != GameState.Playing || _player == null) return;

            float d = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z),
                                       new Vector3(_player.transform.position.x, 0, _player.transform.position.z));
            if (d < 9.5f)
            {
                _cleared = true;
                _gm.CompleteCurrentStage();
            }
        }
    }
}
