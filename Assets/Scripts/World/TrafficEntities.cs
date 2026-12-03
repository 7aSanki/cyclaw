using UnityEngine;

namespace Cyclaw
{
    public enum SignalColor { Green, Yellow, Red }

    /// <summary>
    /// Interactive Japanese Traffic Light with optional "Troll Red" timing,
    /// glowing LED bulbs, white stop line, red-light violation trigger, and wait-bonus SP!
    /// </summary>
    public class TrafficSignalZone : MonoBehaviour
    {
        public SignalColor CurrentColor { get; private set; } = SignalColor.Green;
        public float greenDuration = 8f;
        public float yellowDuration = 2.2f;
        public float redDuration = 6.5f;
        public bool isTrollLight;

        private float _timer;
        private bool _trollTriggered;
        private bool _violatedThisCycle;
        private bool _rewardedWait;
        private float _waitAccum;

        private Renderer _redBulb;
        private Renderer _yellowBulb;
        private Renderer _greenBulb;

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
            Material matPole = CyclawPalette.GetLitMaterial("SignalPole", CyclawPalette.BikeChrome, 0.4f, 0.5f);
            Material matHousing = CyclawPalette.GetLitMaterial("SignalHousing", CyclawPalette.InkDark, 0.3f);
            Material matWhiteLine = CyclawPalette.GetLitMaterial("StopLineWhite", CyclawPalette.BrandCream, 0.1f);

            // Tall overhead cantilever pole on the left side
            MakeBox("Pole", new Vector3(-5.2f, 2.8f, 0f), new Vector3(0.28f, 5.6f, 0.28f), matPole);
            MakeBox("Arm", new Vector3(-2.1f, 5.4f, 0f), new Vector3(6.4f, 0.22f, 0.22f), matPole);
            MakeBox("Box", new Vector3(-1.8f, 5.3f, 0.15f), new Vector3(2.2f, 0.72f, 0.35f), matHousing);

            _greenBulb = MakeBulb("GreenBulb", new Vector3(-2.45f, 5.3f, 0.35f));
            _yellowBulb = MakeBulb("YellowBulb", new Vector3(-1.80f, 5.3f, 0.35f));
            _redBulb = MakeBulb("RedBulb", new Vector3(-1.15f, 5.3f, 0.35f));

            // Clear white stop line across the left lane
            MakeBox("StopLine", new Vector3(-2.2f, 0.06f, -3.5f), new Vector3(5.2f, 0.05f, 0.45f), matWhiteLine);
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
            go.transform.localScale = Vector3.one * 0.42f;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = CyclawPalette.CreateUniqueLitMaterial(n, CyclawPalette.InkDark, 0.7f);
            return r;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing || _player == null) return;

            _timer += Time.deltaTime;
            float cycle = greenDuration + yellowDuration + redDuration;
            float t = _timer % cycle;

            // Gag: Troll red light turns Yellow -> Red right as you get ~26m away!
            Vector3 localPlayer = transform.InverseTransformPoint(_player.transform.position);
            if (isTrollLight && !_trollTriggered && localPlayer.z < -18f && localPlayer.z > -32f && Mathf.Abs(localPlayer.x) < 12f)
            {
                _trollTriggered = true;
                _timer = greenDuration + 0.1f; // Snap to yellow right before arrival!
                t = _timer % cycle;
                _gm.ShowHintToast("あっ！目の前で信号が黄色に！？ブレーキ準備！");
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
                        _gm.AwardSafeBonus("信号を守って一時待機！", 25);
                        _rewardedWait = false;
                    }
                }
            }

            // Check waiting calmly before stop line during Red
            if (CurrentColor == SignalColor.Red && localPlayer.z > -11f && localPlayer.z < -2.2f && Mathf.Abs(localPlayer.x) < 8f)
            {
                if (_player.CurrentSpeed < 0.8f)
                {
                    _waitAccum += Time.deltaTime;
                    if (_waitAccum > 1.5f) _rewardedWait = true;
                }
            }

            // Check crossing stop line while Red!
            if (CurrentColor == SignalColor.Red && !_violatedThisCycle && localPlayer.z > -1.2f && localPlayer.z < 3.5f && Mathf.Abs(localPlayer.x) < 7.5f)
            {
                _violatedThisCycle = true;
                _gm.ReportViolation(ViolationType.RedLight, transform.position);
            }
        }

        private void UpdateLightState(SignalColor c)
        {
            CurrentColor = c;
            SetBulb(_greenBulb, c == SignalColor.Green, CyclawPalette.SafeGreen);
            SetBulb(_yellowBulb, c == SignalColor.Yellow, CyclawPalette.CautionYellow);
            SetBulb(_redBulb, c == SignalColor.Red, CyclawPalette.DangerRed);
        }

        private static void SetBulb(Renderer r, bool on, Color c)
        {
            if (r == null) return;
            r.material.SetColor("_BaseColor", on ? c : CyclawPalette.InkDark);
            if (on)
            {
                r.material.EnableKeyword("_EMISSION");
                r.material.SetColor("_EmissionColor", c * 3.2f);
            }
            else
            {
                r.material.SetColor("_EmissionColor", Color.black);
            }
        }
    }

    /// <summary>
    /// Japanese 「止まれ」 (Stop Sign) zone: requires slowing down below 1.2 m/s AND pressing E (左右確認)!
    /// </summary>
    public class StopSignZone : MonoBehaviour
    {
        private BicycleController _player;
        private CyclawGameManager _gm;
        private bool _stoppedHere;
        private bool _checkedHere;
        private bool _resolved;

        public void Setup(BicycleController player, CyclawGameManager gm)
        {
            _player = player;
            _gm = gm;
            BuildVisual();
        }

        private void BuildVisual()
        {
            Material matPole = CyclawPalette.GetLitMaterial("StopPole", CyclawPalette.BikeChrome, 0.5f, 0.4f);
            Material matRed = CyclawPalette.GetLitMaterial("StopSignRed", CyclawPalette.StopRed, 0.3f, 0f, CyclawPalette.StopRed * 0.4f);
            Material matLine = CyclawPalette.GetLitMaterial("StopLineWhite", CyclawPalette.BrandCream, 0.1f);

            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pole.GetComponent<Collider>());
            pole.transform.SetParent(transform, false);
            pole.transform.localPosition = new Vector3(-4.6f, 1.4f, 0f);
            pole.transform.localScale = new Vector3(0.12f, 1.4f, 0.12f);
            pole.GetComponent<Renderer>().sharedMaterial = matPole;

            // Diamond/inverted-triangle inspired red stop plate
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(plate.GetComponent<Collider>());
            plate.transform.SetParent(transform, false);
            plate.transform.localPosition = new Vector3(-4.6f, 2.7f, 0f);
            plate.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            plate.transform.localScale = new Vector3(0.95f, 0.95f, 0.10f);
            plate.GetComponent<Renderer>().sharedMaterial = matRed;

            // White stop line
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(line.GetComponent<Collider>());
            line.transform.SetParent(transform, false);
            line.transform.localPosition = new Vector3(-2.1f, 0.06f, -1.5f);
            line.transform.localScale = new Vector3(4.8f, 0.05f, 0.45f);
            line.GetComponent<Renderer>().sharedMaterial = matLine;
        }

        private void Update()
        {
            if (_resolved || _gm == null || _gm.State != GameState.Playing || _player == null) return;

            Vector3 lp = transform.InverseTransformPoint(_player.transform.position);
            if (Mathf.Abs(lp.x) > 8.5f) return;

            int visionLv = CyclawSave.GetUpgradeLevel(UpgradeType.SafetyVision);
            float checkZoneBack = -8.5f - visionLv * 1.5f;

            if (lp.z > checkZoneBack && lp.z < 0.8f)
            {
                if (_player.CurrentSpeed < 1.3f) _stoppedHere = true;
                if (Time.time - _player.LastLookCheckTime < 2.2f) _checkedHere = true;

                if (_stoppedHere && _checkedHere)
                {
                    _resolved = true;
                    _gm.AwardSafeBonus("一時停止＋左右確認 完璧！", 35 + visionLv * 8);
                }
            }
            else if (lp.z >= 1.2f && lp.z < 5.0f)
            {
                _resolved = true;
                _gm.ReportViolation(ViolationType.StopSign, transform.position);
            }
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
            _walkSpeed = schoolKid ? 2.5f : 1.45f;
            _player = player;
            _gm = gm;
            transform.position = start;
            BuildVisual();
        }

        private void BuildVisual()
        {
            _bodyPivot = new GameObject("PedBody").transform;
            _bodyPivot.SetParent(transform, false);

            float s = _isSchoolKid ? 0.72f : 1.0f;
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
                // Yellow safety school cap + red Randoseru backpack!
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

            float playerDist = Vector3.Distance(transform.position, _player.transform.position);
            if (!_interacted)
            {
                if (playerDist < 1.35f)
                {
                    _interacted = true;
                    _gm.ReportViolation(ViolationType.Collision, transform.position);
                }
                else if (playerDist < 3.4f)
                {
                    if (_player.CurrentSpeed > 4.2f && !_player.IsDismounted && !_player.IsCrawling)
                    {
                        _interacted = true;
                        _gm.ReportViolation(ViolationType.PedestrianObstruction, transform.position);
                    }
                    else if (_player.CurrentSpeed < 1.8f || _player.IsDismounted)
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
            _origin = roadCenter - rightDir * 5.2f;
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
            if (Vector3.Distance(transform.position, _player.transform.position) < 16f)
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
            body.transform.localPosition = new Vector3(0f, 0.26f, 0f);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body.transform.localScale = new Vector3(0.24f, 0.34f, 0.24f);
            body.GetComponent<Renderer>().sharedMaterial = matCat;

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(transform, false);
            head.transform.localPosition = new Vector3(0.32f, 0.36f, 0f);
            head.transform.localScale = Vector3.one * 0.26f;
            head.GetComponent<Renderer>().sharedMaterial = matCat;

            var earL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(earL.GetComponent<Collider>());
            earL.transform.SetParent(transform, false);
            earL.transform.localPosition = new Vector3(0.33f, 0.50f, -0.07f);
            earL.transform.localScale = new Vector3(0.06f, 0.11f, 0.06f);
            earL.GetComponent<Renderer>().sharedMaterial = matCream;

            var earR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(earR.GetComponent<Collider>());
            earR.transform.SetParent(transform, false);
            earR.transform.localPosition = new Vector3(0.33f, 0.50f, 0.07f);
            earR.transform.localScale = new Vector3(0.06f, 0.11f, 0.06f);
            earR.GetComponent<Renderer>().sharedMaterial = matCream;

            var tail = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(tail.GetComponent<Collider>());
            tail.transform.SetParent(transform, false);
            tail.transform.localPosition = new Vector3(-0.34f, 0.42f, 0f);
            tail.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            tail.transform.localScale = new Vector3(0.07f, 0.22f, 0.07f);
            tail.GetComponent<Renderer>().sharedMaterial = matCat;
        }

        private void Update()
        {
            if (_gm == null || _gm.State != GameState.Playing || _player == null) return;

            float d = Vector3.Distance(transform.position, _player.transform.position);
            if (!_triggered && d < 24f)
            {
                _triggered = true;
                _gm.ShowHintToast("にゃっ！小金井の地域猫が飛び出した！ブレーキかSpaceベル！");
            }

            if (_triggered && !_pausedByBell)
            {
                _dartProgress += Time.deltaTime * 3.8f;
                transform.position = _origin + _crossDir * Mathf.Clamp(_dartProgress, 0f, 10f);
                transform.rotation = Quaternion.LookRotation(_crossDir, Vector3.up) * Quaternion.Euler(0f, -90f, 0f);
            }

            if (!_resolved && d < 1.25f)
            {
                _resolved = true;
                _gm.ReportViolation(ViolationType.Collision, transform.position);
            }
            else if (!_resolved && _triggered && d < 4.5f && _player.CurrentSpeed < 1.5f)
            {
                _resolved = true;
                _gm.AwardSafeBonus("猫ちゃん回避！ナイスブレーキ！", 30);
            }
        }
    }

    /// <summary>
    /// Stylized Japanese car or Koganei Police Patrol Car driving along the road corridor.
    /// </summary>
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

    /// <summary>
    /// Law-themed comedy pop-in (replaces off-theme explosions!):
    /// A charming Human Fall Flat traffic officer pops up beside the player waving a baton
    /// while a safety cone pops comically into the air!
    /// </summary>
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
            // Raised glowing traffic wand
            MakePrim(PrimitiveType.Cylinder, _officer, new Vector3(0.36f, 1.55f, 0.1f), new Vector3(0.07f, 0.35f, 0.07f),
                CyclawPalette.GetLitMaterial("RedWand", CyclawPalette.DangerRed, 0.5f, 0f, CyclawPalette.DangerRed * 2.5f));

            // Comical popping traffic cone!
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
            if (_life <= 0f)
            {
                Destroy(gameObject);
                return;
            }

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

    /// <summary>
    /// Glowing Goal Arch & Sky Beacon anchored at the active stage's Koganei landmark!
    /// </summary>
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

            // Tall glowing sky beacon so player can spot the destination down the Koganei street!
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
            if (_beacon != null)
            {
                _beacon.Rotate(0f, 45f * Time.deltaTime, 0f);
            }
            if (_cleared || _gm == null || _gm.State != GameState.Playing || _player == null) return;

            float d = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z),
                                       new Vector3(_player.transform.position.x, 0, _player.transform.position.z));
            if (d < 8.5f)
            {
                _cleared = true;
                _gm.CompleteCurrentStage();
            }
        }
    }
}
