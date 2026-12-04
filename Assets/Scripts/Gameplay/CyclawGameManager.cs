using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cyclaw
{
    public enum AlertTone { Safe, Warning, Danger }

    public class RecordedViolation
    {
        public ViolationDef def;
        public int points;
        public float timestamp;
    }

    /// <summary>
    /// Master controller for Cyclaw (サイクロー): game states, the violation point & card system, stage building
    /// from StageLayout, continuous law monitoring, safe-riding combo, day/night atmosphere and rewards.
    /// </summary>
    public partial class CyclawGameManager : MonoBehaviour
    {
        public static CyclawGameManager Instance { get; private set; }

        [Header("Scene References")]
        public KoganeiMapAnchor mapAnchor;
        public BicycleController player;
        public CyclawCameraRig cameraRig;
        public CyclawUIController ui;
        public NavigationGuide3D navGuide;
        public Light directionalLight;
        public Volume globalVolume;

        public GameState State { get; private set; } = GameState.Title;
        public int CurrentStageIndex { get; private set; }
        /// <summary>Riding freely through the whole town: same rules, but no timer and no arrest.</summary>
        public bool FreeRide { get; private set; }
        public StageDef CurrentStage => FreeRide ? CyclawDatabase.FreeRoam : CyclawDatabase.Stages[Mathf.Clamp(CurrentStageIndex, 0, CyclawDatabase.Stages.Length - 1)];

        // Live run state
        public int ViolationPoints { get; private set; }
        public int MaxViolationPoints { get; private set; } = 6;
        public int RunSafePointsEarned { get; private set; }
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public float StageElapsed { get; private set; }
        public float DistanceToGoal { get; private set; }
        /// <summary>Where the glowing circle of the destination lies.</summary>
        public Vector3 GoalPoint { get; private set; }
        public float Progress01 { get; private set; }

        // Position relative to every live course. Zones bind their own course before they read it; everyone else reads the main one.
        private readonly float[] _s = new float[3], _lat = new float[3], _off = new float[3], _way = { 1f, 1f, 1f };
        private int B => mapAnchor.Bound;
        public int MainCourse { get; private set; }
        public float PlayerS { get => _s[B]; private set => _s[B] = value; }
        public float PlayerLateral { get => _lat[B]; private set => _lat[B] = value; }
        /// <summary>Straight distance to the course line; grows when the rider leaves it.</summary>
        public float RouteDist => _off[B];
        /// <summary>-1 when riding the course backwards (free roam only).</summary>
        public float Dir => _way[B];
        public void Bind(int course) => mapAnchor.Bind(course);
        public void BindMain() => mapAnchor.Bind(MainCourse);
        /// <summary>Lateral position in the rider's own carriageway: about -5.6 at the left kerb, 0 at the centre line.</summary>
        public float LaneLat => !mapAnchor.Divided(PlayerS) ? PlayerLateral * Dir : Dir > 0f ? PlayerLateral : 13.9f - PlayerLateral;
        private float _centreUntil;
        /// <summary>道交法17条5項: passing an obstacle is a reason to leave the left half.</summary>
        public void AllowCentre() => _centreUntil = Time.time + 0.5f;
        public string CurrentLaneStatusJp { get; private set; } = "左側通行 OK";
        public bool IsLaneBad { get; private set; }
        public bool IsWrongSideNow { get; private set; }
        public bool IsSidewalkNow { get; private set; }
        public float CountdownLeft { get; private set; }
        /// <summary>Traffic and people keep living behind the title and garage screens.</summary>
        public bool WorldLive => State == GameState.Playing || State == GameState.Title || State == GameState.Garage || State == GameState.Shop;
        public string ClearRank { get; private set; } = "B";
        public readonly List<RecordedViolation> RunViolations = new List<RecordedViolation>();

        // Ahead-alert double buffer: zones register during Update, the HUD reads last frame's closest one
        public string ActiveAheadAlert { get; private set; } = "";
        public AlertTone ActiveAheadTone { get; private set; } = AlertTone.Safe;
        private string _nextAlert = "";
        private AlertTone _nextTone;
        private float _nextPriority = float.MaxValue;

        private Transform _actors;
        private TrafficDirector _traffic;
        public TrafficDirector Traffic => _traffic;
        public readonly Navigator Nav = new Navigator();
        private readonly List<TrafficSignalZone> _signals = new List<TrafficSignalZone>();
        public IReadOnlyList<TrafficSignalZone> Signals => _signals;
        private float _thanked = -99f;

        /// <summary>A driver stopped because the rider put a hand out.</summary>
        public void CarYielded()
        {
            if (State != GameState.Playing || Time.time - _thanked < 40f) return;
            _thanked = Time.time;
            AwardSafeBonus("手をあげたら 車がゆずってくれた！", 10);
        }
        private Material _daySky, _nightSky;
        private VolumeProfile _profile;
        private readonly List<Light> _lampPool = new List<Light>();
        private readonly List<Renderer> _windowRenderers = new List<Renderer>();
        private float _lampTimer;

        private float _wrongSideTimer, _sidewalkTimer, _noLightTimer, _recoveryTimer;
        private readonly Dictionary<ViolationType, float> _cooldowns = new Dictionary<ViolationType, float>();
        private readonly HashSet<object> _signalled = new HashSet<object>();

        public bool PhoneAlertActive { get; private set; }
        private float _phoneCooldown, _phoneTimer;

        public void RegisterAheadAlert(string messageJp, AlertTone tone, float priorityDistance)
        {
            if (priorityDistance >= _nextPriority) return;
            _nextPriority = priorityDistance;
            _nextAlert = messageJp;
            _nextTone = tone;
        }

        private void LateUpdate()
        {
            ActiveAheadAlert = _nextAlert;
            ActiveAheadTone = _nextTone;
            _nextAlert = "";
            _nextTone = AlertTone.Safe;
            _nextPriority = float.MaxValue;
        }

        private void Awake()
        {
            Instance = this;
            if (Application.targetFrameRate < 0) QualitySettings.vSyncCount = 1;
            Physics.IgnoreLayerCollision(CyclawLayers.Actor, CyclawLayers.Actor, true);
        }

        private void Start()
        {
            if (mapAnchor != null && mapAnchor.mapRoot != null) mapAnchor.Initialize(mapAnchor.mapRoot);

            if (navGuide == null) navGuide = new GameObject("NavigationGuide3D").AddComponent<NavigationGuide3D>();
            navGuide.player = player;
            navGuide.mapAnchor = mapAnchor;

            _daySky = CyclawPalette.CreateProceduralSkyMaterial(false);
            _nightSky = CyclawPalette.CreateProceduralSkyMaterial(true);
            if (globalVolume != null)
            {
                // Clone by hand so play mode never edits the profile asset
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                foreach (var c in globalVolume.sharedProfile.components) if (c != null) _profile.components.Add(Instantiate(c));
                globalVolume.profile = _profile;
            }
            if (mapAnchor != null && mapAnchor.mapRoot != null)
                foreach (var r in FindObjectsByType<MeshRenderer>())
                    foreach (var m in r.sharedMaterials)
                        if (m != null && (m.name.StartsWith("Mat_Tex_Bldg") || m.name.Contains("Window_DarkGlass") || m.name.Contains("Streetlight_Glass") || m.name.StartsWith("Mat_Sign_") || m.name.StartsWith("Shop_Lit")))
                        { _windowRenderers.Add(r); break; }

            if (player != null)
            {
                player.OnSafetyLookPerformed += () => CyclawAudio.Instance?.PlayClick();
                player.OnBellAbused += () => ReportViolation(ViolationType.BellAbuse, player.transform.position);
                player.OnZigzagDetected += () => ReportViolation(ViolationType.Zigzag, player.transform.position);
                player.OnSignalLocked += () => ShowHintToast("手信号はガレージで解放できるよ！");
                player.OnCrashed += HandleCrash;
                player.OnRecoverRequested += HandleRecover;
            }

            ReturnToTitle();
        }

        private void Update()
        {
            if (mapAnchor != null) BindMain();
            if (HandleKeys()) return;
            UpdateLamps();
            if (State == GameState.Title) TitleRide(Time.deltaTime);
            if (State != GameState.Playing || player == null || mapAnchor == null) return;

            float dt = Time.deltaTime;
            if (CountdownLeft > 0f)
            {
                int before = Mathf.CeilToInt(CountdownLeft);
                CountdownLeft -= dt;
                int now = Mathf.CeilToInt(CountdownLeft);
                if (now != before)
                {
                    if (now > 0) { ui?.ShowBigText(now.ToString(), 0.8f); CyclawAudio.Instance?.PlayCount(false); }
                    else { ui?.ShowBigText("しゅっぱつ！", 0.9f); CyclawAudio.Instance?.PlayCount(true); player.ControlsEnabled = true; }
                }
                TrackPlayer();
                return;
            }

            if (_bustTimer > 0f)
            {
                _bustTimer -= Time.unscaledDeltaTime;
                TrackPlayer();
                if (_bustTimer <= 0f) TriggerBusted($"違反ポイントが {MaxViolationPoints}pt に到達");
                return;
            }

            StageElapsed += dt;
            TrackPlayer();
            if (player.IsCrashed) return;

            MonitorLane(dt);
            MonitorLight(dt);
            Nav.Tick(player.transform.position, player.transform.forward, player.CurrentSpeed);
            if (FreeRide) { UpdateFreeRide(dt); return; }
            if (CurrentStage.hasPhoneTemptation) UpdatePhone(dt);
            player.SignalPose = navGuide.TurnAngle < -25f ? HandSignal.Left : navGuide.TurnAngle > 25f ? HandSignal.Right : HandSignal.Stop;
            if (Mathf.Abs(navGuide.TurnAngle) > 25f) TryHandSignalBonus("turn" + Mathf.RoundToInt(PlayerS / 90f), player.SignalPose);

            if (Mathf.Abs(navGuide.TurnAngle) > 25f && player.CurrentSpeed > 7f)
                RegisterAheadAlert(navGuide.TurnAngle < 0f ? "左カーブ  [S] で減速してから曲がろう" : "右カーブ  [S] で減速してから曲がろう", AlertTone.Warning, 22f);

            // Sustained clean riding slowly cools the gauge down
            if (ViolationPoints > 0 && !IsLaneBad && player.CurrentSpeed > 1f)
            {
                _recoveryTimer += dt;
                if (_recoveryTimer >= Mathf.Max(14f, 26f - CyclawSave.GetUpgradeLevel(UpgradeType.LawShield) * 4f))
                {
                    _recoveryTimer = 0f;
                    ViolationPoints--;
                    ui?.ShowSafeBonusToast("模範走行！ 違反ゲージ −1点");
                }
            }

            if (StageElapsed >= CurrentStage.timeLimitSeconds) TriggerBusted("時間切れ！  あせらず、でもムダなく走ろう");
        }

        private bool HandleKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            bool esc = kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame;
            if (esc && ui != null && ui.HandleBack()) return true;
            if (esc && State == GameState.Garage) { ReturnToTitle(); return true; }
            if (State == GameState.Shop) { if (esc) { CloseShop(); return true; } return false; }
            if (State == GameState.Playing)
            {
                if (kb.rKey.wasPressedThisFrame) { if (FreeRide) HandleRecover(); else StartStage(CurrentStageIndex); return true; }
                if (FreeRide && FreeKeys(kb)) return true;
                if (esc) { SetState(GameState.Paused); return true; }
                if (PhoneAlertActive && kb.fKey.wasPressedThisFrame) HandlePhoneCheckPressed();
            }
            else if (State == GameState.Paused && esc) { SetState(GameState.Playing); return true; }
            else if ((State == GameState.Busted || State == GameState.StageClear || State == GameState.Paused) && kb.rKey.wasPressedThisFrame) { if (FreeRide) StartFreeRide(CurrentStage.isNightMode); else StartStage(CurrentStageIndex); return true; }
            return false;
        }

        // ---------------------------------------------------------------- rules
        private void TrackPlayer()
        {
            int best = 0;
            for (int i = 0; i < mapAnchor.CourseCount; i++)
            {
                mapAnchor.Bind(i);
                mapAnchor.EvaluateRoadPosition(player.transform.position, out float lat, out float prog, out float along, out Vector3 centre, out Vector3 road);
                _lat[i] = lat; _s[i] = along;
                Vector3 to = player.transform.position - centre; to.y = 0f;
                _off[i] = to.magnitude;
                if (FreeRide) { float d = Vector3.Dot(player.transform.forward, road); if (Mathf.Abs(d) > 0.35f) _way[i] = d > 0f ? 1f : -1f; }
                else { _way[i] = 1f; Progress01 = prog; }
                // Shared stretches belong to the lower course; change over only when clearly closer
                if (_off[i] < _off[best] - 0.6f) best = i;
            }
            MainCourse = best;
            BindMain();
            DistanceToGoal = Mathf.Max(0f, mapAnchor.ActiveRouteLength - 4f - PlayerS);
        }

        private void MonitorLane(float dt)
        {
            RoadSurfaceKind surface = mapAnchor.DetectSurfaceUnderTires(player.transform.position);
            float v = player.CurrentSpeed;
            IsSidewalkNow = surface == RoadSurfaceKind.Sidewalk;
            // White centreline = 0. Right half of the carriageway is oncoming traffic; junctions are never judged.
            bool divided = mapAnchor.Divided(PlayerS), onCourse = RouteDist < (divided ? 21f : 7.5f), judged = onCourse && surface != RoadSurfaceKind.Junction && surface != RoadSurfaceKind.Lot;
            bool wrong = !divided ? PlayerLateral * Dir > 0.9f : Dir > 0f ? PlayerLateral > 7f : PlayerLateral < 6f;
            IsWrongSideNow = judged && !IsSidewalkNow && wrong && v > 1.2f && !player.IsDismounted && Time.time > _centreUntil;
            bool sidewalkFast = IsSidewalkNow && !player.IsDismounted && v > 2.9f;
            IsLaneBad = IsWrongSideNow || sidewalkFast;

            if (player.IsDismounted) CurrentLaneStatusJp = "押し歩き＝歩行者";
            else if (IsWrongSideNow) CurrentLaneStatusJp = "右側逆走！";
            else if (sidewalkFast) CurrentLaneStatusJp = "歩道は徐行！";
            else if (IsSidewalkNow) CurrentLaneStatusJp = "歩道 徐行中";
            else if (surface == RoadSurfaceKind.Lot) CurrentLaneStatusJp = "駐車場";
            else if (!onCourse) CurrentLaneStatusJp = "生活道路";
            else if (surface == RoadSurfaceKind.Junction) CurrentLaneStatusJp = "交差点";
            else if (player.IsOneHandedActive) CurrentLaneStatusJp = "手信号";
            else if (player.IsCrawling) CurrentLaneStatusJp = "徐行中";
            else if (LaneLat > -2.4f && Time.time > _centreUntil) CurrentLaneStatusJp = "もっと左端へ";
            else CurrentLaneStatusJp = "左側通行 OK";

            if (IsWrongSideNow)
            {
                _wrongSideTimer += dt;
                RegisterAheadAlert($"右側逆走中！  左車線へ戻ろう（あと {Mathf.Max(0.1f, 3f - _wrongSideTimer):0.0} 秒）", AlertTone.Danger, 0.3f);
                if (_wrongSideTimer > 3f) { _wrongSideTimer = 0f; ReportViolation(ViolationType.WrongSide, player.transform.position); }
            }
            else _wrongSideTimer = Mathf.Max(0f, _wrongSideTimer - dt * 1.5f);

            if (sidewalkFast)
            {
                _sidewalkTimer += dt;
                RegisterAheadAlert($"歩道は歩行者優先！  [Ctrl] 徐行 か 車道へ（あと {Mathf.Max(0.1f, 2.5f - _sidewalkTimer):0.0} 秒）", AlertTone.Warning, 0.4f);
                if (_sidewalkTimer > 2.5f) { _sidewalkTimer = 0f; ReportViolation(ViolationType.SidewalkSpeed, player.transform.position); }
            }
            else _sidewalkTimer = Mathf.Max(0f, _sidewalkTimer - dt * 1.5f);
        }

        private void MonitorLight(float dt)
        {
            if (CurrentStage.isNightMode && !player.IsHeadlightOn && player.CurrentSpeed > 1.2f && !player.IsDismounted)
            {
                _noLightTimer += dt;
                RegisterAheadAlert($"無灯火！  [L] でライト点灯（あと {Mathf.Max(0.1f, 4f - _noLightTimer):0.0} 秒）", AlertTone.Danger, 0.2f);
                if (_noLightTimer > 4f) { _noLightTimer = 0f; ReportViolation(ViolationType.NoHeadlight, player.transform.position); }
            }
            else _noLightTimer = Mathf.Max(0f, _noLightTimer - dt * 2f);
        }

        private void UpdatePhone(float dt)
        {
            if (PhoneAlertActive)
            {
                _phoneTimer -= dt;
                if (_phoneTimer > 0f) return;
                PhoneAlertActive = false;
                ui?.SetPhonePopupVisible(false);
                AwardSafeBonus("スマホより前方注意！", 20);
                return;
            }
            _phoneCooldown -= dt;
            if (_phoneCooldown > 0f || player.CurrentSpeed < 3f || StageElapsed < 10f) return;
            PhoneAlertActive = true;
            _phoneTimer = 6f;
            _phoneCooldown = 30f;
            CyclawAudio.Instance?.PlayPhoneBuzz();
            ui?.SetPhonePopupVisible(true);
        }

        public void HandlePhoneCheckPressed()
        {
            if (!PhoneAlertActive) return;
            PhoneAlertActive = false;
            ui?.SetPhonePopupVisible(false);
            if (player.CurrentSpeed < 0.4f || player.IsDismounted) AwardSafeBonus("止まってからスマホ確認！", 35);
            else ReportViolation(ViolationType.PhoneDistraction, player.transform.position);
        }

        /// <summary>道交法53条: signalling a stop or turn by hand. One bonus per place.</summary>
        public void TryHandSignalBonus(object place, HandSignal kind)
        {
            if (!player.IsOneHandedActive || player.SignalPose != kind || !_signalled.Add(place)) return;
            AwardSafeBonus(kind == HandSignal.Stop ? "手信号「停止」！" : kind == HandSignal.Left ? "手信号「左折」！" : "手信号「右折」！", 15);
        }

        private void HandleCrash(float impact, IRoadActor actor)
        {
            cameraRig?.TriggerShake(0.5f, 0.35f);
            if (actor != null) ReportViolation(ViolationType.Collision, player.transform.position);
            else { BreakCombo(); ui?.ShowBigText("ガッシャーン！", 1.1f); }
        }

        private void HandleRecover()
        {
            if (State != GameState.Playing) return;
            BindMain();
            if (FreeRide && RouteDist > 12f) { RecoverInTown(); return; }
            float s = Mathf.Max(1f, PlayerS - 2f * Dir);
            for (int i = 0; i < 8; i++)
            {
                float lane = Dir > 0f ? KoganeiMapAnchor.LeftLaneOffset : mapAnchor.Divided(s) ? 18.0f : -KoganeiMapAnchor.LeftLaneOffset;
                Vector3 p = mapAnchor.SampleRouteByDistance(s, lane, out Vector3 f);
                f *= Dir;
                if (!Physics.CheckCapsule(p + Vector3.up * 0.7f, p + Vector3.up * 1.4f, 0.4f, CyclawLayers.WorldMask | CyclawLayers.ActorMask) || i == 7)
                {
                    player.RecoverAt(p, f);
                    return;
                }
                s = Mathf.Max(1f, s - 2.5f * Dir);
            }
        }

        public void ReportViolation(ViolationType type, Vector3 worldPos)
        {
            if (State != GameState.Playing || _bustTimer > 0f) return;
            if (_cooldowns.TryGetValue(type, out float last) && Time.time - last < 3.5f) return;
            _cooldowns[type] = Time.time;

            ViolationDef def = CyclawDatabase.Violations[type];
            int pts = def.points;
            var cop = _traffic != null ? _traffic.NearestPolice(player.transform.position, 45f) : null;
            if (cop != null)
            {
                pts++;
                cop.Siren = 5f;
                CyclawAudio.Instance?.PlaySiren(cop.transform.position);
                ui?.ShowSafeBonusToast("パトカーの前で現行犯 +1点");
            }
            ViolationPoints += pts;
            if (FreeRide)
            {
                int cost = Mathf.Min(CyclawSave.SafePoints, pts * 15);
                CyclawSave.SafePoints -= cost;
                if (cost > 0) ui?.ShowSafeBonusToast($"違反 −{cost} SP");
            }
            _recoveryTimer = 0f;
            BreakCombo();
            RunViolations.Add(new RecordedViolation { def = def, points = pts, timestamp = StageElapsed });
            CyclawSave.MarkLawExperienced(type);

            CyclawAudio.Instance?.PlayViolationWhistle();
            player.TriggerViolationFeedback();
            cameraRig?.TriggerShake(0.3f, 0.16f);
            LawPolicePopIn.Spawn(this);
            ui?.ShowViolationPopup(def, pts);

            if (!FreeRide && ViolationPoints >= MaxViolationPoints && _bustTimer <= 0f)
            {
                // Let the gag play out in slow motion before the result card covers it
                _bustTimer = 1.7f;
                Time.timeScale = 0.45f;
                player.ControlsEnabled = false;
                ui?.ShowBigText("アウト〜！", 1.6f);
            }
        }

        private void BreakCombo() { Combo = 0; }

        public void AwardSafeBonus(string messageJp, int spAmount)
        {
            if (State != GameState.Playing || _bustTimer > 0f) return;
            Combo++;
            BestCombo = Mathf.Max(BestCombo, Combo);
            float mult = 1f + Mathf.Min(Combo - 1, 10) * 0.05f;
            int scaled = Mathf.Max(1, Mathf.RoundToInt(spAmount * mult * CyclawSave.GetCurrentCharacter().safePointMult));
            RunSafePointsEarned += scaled;
            CyclawSave.SafePoints += scaled;
            CyclawAudio.Instance?.PlaySafeChime(Combo);
            player.riderVisual?.Cheer(1.1f);
            ui?.ShowSafeBonusToast($"+{scaled} SP  {messageJp}");
        }

        public void ShowHintToast(string msg) => ui?.ShowSafeBonusToast(msg);

        /// <summary>A friendly telling-off: no ticket, but the safe-riding combo is gone.</summary>
        public void ScoldToast(string msg) { BreakCombo(); ui?.ShowSafeBonusToast(msg); CyclawAudio.Instance?.PlayThud(0.2f); }

        // ---------------------------------------------------------------- stages
        public void PreviewStageBackdrop(int stageIndex)
        {
            FreeRide = false;
            MainCourse = 0;
            CurrentStageIndex = Mathf.Clamp(stageIndex, 0, CyclawDatabase.Stages.Length - 1);
            ClearActors();
            if (mapAnchor != null) mapAnchor.BuildStageRoute(CurrentStage);
            ApplyAtmosphere(CurrentStage.isNightMode);
            if (player == null || mapAnchor == null) return;
            player.ResetForStage(mapAnchor.CampusSpawnPos, mapAnchor.CampusForward, CurrentStage.isNightMode);
            player.ControlsEnabled = false;
            PlayerS = PlayerLateral = 0f;
            _off[0] = 0f; _way[0] = 1f;
        }

        private void ClearActors()
        {
            if (_actors != null) Destroy(_actors.gameObject);
            _actors = null; _traffic = null;
            foreach (var o in FindObjectsByType<LawPolicePopIn>()) Destroy(o.gameObject);
        }

        public void StartStage(int stageIndex)
        {
            PreviewStageBackdrop(stageIndex);
            ResetRun();
            TrackPlayer();
            SpawnActors();
            BindMain();
            Nav.FollowCourse(mapAnchor);
            navGuide?.RebuildGroundChevrons();
            CountdownLeft = 3.2f;
            SetState(GameState.Playing);
            player.ControlsEnabled = false;
            cameraRig?.SnapBehind();
            ShowHintToast(CurrentStage.isNightMode ? "夜だ！ 走る前に [L] でライト点灯" : $"目的地：{CurrentStage.destinationJp}");
        }

        public void Restart() { if (FreeRide) StartFreeRide(CurrentStage.isNightMode); else StartStage(CurrentStageIndex); }

        private void ResetRun()
        {
            ViolationPoints = 0;
            MaxViolationPoints = 6 + CyclawSave.GetCurrentCharacter().bonusMaxViolationPts + CyclawSave.GetUpgradeLevel(UpgradeType.LawShield);
            RunSafePointsEarned = Combo = BestCombo = 0;
            StageElapsed = 0f;
            RunViolations.Clear();
            _cooldowns.Clear();
            _signalled.Clear();
            _wrongSideTimer = _sidewalkTimer = _noLightTimer = _recoveryTimer = _centreUntil = 0f;
            PhoneAlertActive = false;
            _phoneCooldown = 14f;
            _bustTimer = 0f;
            IsLaneBad = IsWrongSideNow = IsSidewalkNow = false;
            ui?.ResetRunPopups();
        }

        private T Zone<T>(string n) where T : Component
        {
            var g = new GameObject(n);
            g.transform.SetParent(_actors, false);
            return g.AddComponent<T>();
        }

        private void SpawnActors(bool menu = false)
        {
            _actors = new GameObject("StageActors_" + CurrentStage.index).transform;
            if (mapAnchor.ActiveStageSpine.Count < 2) return;
            _traffic = Zone<TrafficDirector>("Traffic");
            _traffic.Begin(this);
            _traffic.BuildNetwork(mapAnchor.BuildRoadNetwork(FreeRide));
            _junctions.Clear(); _signals.Clear();
            Physics.SyncTransforms();
            foreach (var (at, name) in JunctionLights.ReadPlaces())
            {
                // Courses keep their own stop signs; a signal right beside one would contradict it
                if (!FreeRide && !JunctionNearCourse(at)) continue;
                var j = Zone<JunctionLights>("Junction_" + at.x + "_" + at.z);
                if (j.Find(this, _traffic.Roads, at, name)) _junctions.Add(j); else Destroy(j.gameObject);
            }
            for (int c = 0; c < mapAnchor.CourseCount; c++)
            {
                mapAnchor.Bind(c);
                StageLayout layout = FreeRide ? StageLayout.Free(c) : StageLayout.For(CurrentStage.index);
                if (menu) layout = StageLayout.ForMenu(layout);
                SpawnSignals(layout);
            }
            for (int i = 0; i < _junctions.Count; i++) _junctions[i].Build(i * 7.3f);
            for (int c = 0; c < mapAnchor.CourseCount; c++)
            {
                mapAnchor.Bind(c);
                StageLayout layout = FreeRide ? StageLayout.Free(c) : StageLayout.For(CurrentStage.index);
                if (menu) layout = StageLayout.ForMenu(layout);
                SpawnCourse(layout, menu, FreeRide ? (c == 0 ? 0f : c == 1 ? 175f : 330f) : 0f, c);
            }
            BindMain();
            Physics.SyncTransforms();
            var own = _traffic.RoadAtPlayer();
            StageLayout main = StageLayout.For(CurrentStage.index);
            for (int i = 0; i < _traffic.Roads.Count; i++)
            {
                var r = _traffic.Roads[i];
                bool course = !FreeRide && i < 2 && CurrentStage.route != 2; // the course's own share of cars on its two roads
                int same = course ? main.carsSameWay : i == 2 ? 5 : 3, on = course ? main.carsOncoming : i == 2 ? 6 : 4;
                if (menu && r == own) same = 0;
                _traffic.Fill(r, same, on, CurrentStage.hasPolicePatrol && i == (FreeRide ? 1 : CurrentStage.route == 2 ? 2 : CurrentStage.route == 1 ? 1 : 0));
            }
        }

        private readonly List<JunctionLights> _junctions = new List<JunctionLights>();
        public IReadOnlyList<JunctionLights> Junctions => _junctions;

        private bool JunctionNearCourse(Vector3 at)
        {
            mapAnchor.Bind(0);
            mapAnchor.EvaluateRoadPosition(at, out _, out _, out float s, out Vector3 near, out _);
            float off = new Vector2(near.x - at.x, near.z - at.z).magnitude;
            foreach (float q in StageLayout.For(CurrentStage.index).stops) if (off < 15f && Mathf.Abs(q - s) < 34f) return false;
            return off < 260f;
        }

        private void SpawnSignals(StageLayout layout)
        {
            float goal = mapAnchor.ActiveRouteLength - 4f;
            for (int i = 0; i < layout.signals.Count; i++)
            {
                // Junction lights just past the goal still run so the traffic there makes sense
                if (layout.signals[i].stopS > goal + 25f) break;
                var z = Zone<TrafficSignalZone>("Signal_" + i);
                z.Setup(this, layout.signals[i], i * 6.5f + 2f, _junctions);
                _traffic.AddSignal(z);
                _signals.Add(z);
            }
        }

        private void SpawnCourse(StageLayout layout, bool menu, float from, int course)
        {
            float goal = mapAnchor.ActiveRouteLength - 4f;
            if (!menu && !FreeRide) { var g = Zone<StageGoal>("Goal"); g.Setup(this); GoalPoint = g.Point; }
            foreach (float s in layout.stops) if (s < goal - 12f) { var z = Zone<StopSignZone>("Stop_" + s); z.Setup(this, s); _traffic.AddZone(z); }
            if (layout.driveway > 0f && !menu) Zone<StopSignZone>("Driveway").Setup(this, layout.driveway, true);
            int k = CurrentStage.index + course;
            foreach (float s in layout.crossings)
            {
                if (s > goal - 12f) continue;
                bool sign = System.Array.Exists(layout.stops, x => x < s && x > s - 8f);
                var z = Zone<CrosswalkZone>("Crosswalk_" + s);
                z.Setup(this, s, k++, sign);
                _traffic.AddZone(z);
            }
            foreach (float s in layout.works) if (s < goal - 25f) { var z = Zone<RoadWorksZone>("Works_" + s); z.Setup(this, s); _traffic.AddZone(z); }
            foreach (float s in layout.cats) if (s < goal - 12f) Zone<KoganeiCatHazard>("Cat_" + s).Setup(this, s);
            foreach (float s in layout.balls) if (s < goal - 12f) Zone<BallKidZone>("Ball_" + s).Setup(this, s);
            foreach (float s in layout.trash) if (s < goal - 20f) Zone<GarbageZone>("Garbage_" + s).Setup(this, s, _traffic);
            for (int i = 0; i < layout.sirens.Length; i++) Zone<SirenEvent>("Siren_" + i).Setup(this, layout.sirens[i], _traffic, (i + CurrentStage.index) % 2 == 0);

            var people = new GameObject("Strollers").transform;
            people.SetParent(_actors, false);
            int n = Mathf.Clamp(Mathf.RoundToInt((goal - from) / 30f), 8, FreeRide ? 30 : 40);
            for (int i = 0; i < n; i++)
            {
                float s = from + 14f + i * (goal - from - 20f) / n;
                bool split = mapAnchor.Divided(s);
                if (split && s > goal - 40f) continue; // the last metres lead through the car park
                CityPerson.SpawnStroller(people, this, s, !split && i % 3 == 0 ? 1f : -1f, CurrentStage.index * 100 + course * 40 + i);
            }
        }

        // ---------------------------------------------------------------- atmosphere
        public void ApplyAtmosphere(bool night)
        {
            if (directionalLight != null)
            {
                directionalLight.color = night ? CyclawPalette.MoonCoolNight : CyclawPalette.SunWarmDay;
                directionalLight.intensity = night ? 0.75f : 2.15f;
                directionalLight.shadowStrength = night ? 0.6f : 0.92f;
                directionalLight.transform.rotation = night ? Quaternion.Euler(38f, 152f, 0f) : Quaternion.Euler(44f, 118f, 0f);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = night ? CyclawPalette.AmbientSkyNight : CyclawPalette.AmbientSkyDay;
            RenderSettings.ambientEquatorColor = night ? CyclawPalette.AmbientEqNight : CyclawPalette.AmbientEqDay;
            RenderSettings.ambientGroundColor = night ? CyclawPalette.AmbientGroundNight : CyclawPalette.AmbientGroundDay;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = night ? CyclawPalette.FogNight : CyclawPalette.FogDay;
            RenderSettings.fogStartDistance = night ? 45f : 90f;
            RenderSettings.fogEndDistance = night ? 360f : 620f;
            Material sky = night ? _nightSky : _daySky;
            if (sky != null) RenderSettings.skybox = sky;

            KoganeiTown.Instance?.SetNight(night);
            var block = new MaterialPropertyBlock();
            foreach (var r in _windowRenderers)
            {
                if (r == null) continue;
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    var m = r.sharedMaterials[i];
                    if (m == null) continue;
                    block.Clear();
                    if (night)
                    {
                        Color e = m.name.Contains("Window_DarkGlass") ? new Color(0.50f, 0.36f, 0.18f)
                            : m.name.Contains("Streetlight_Glass") ? CyclawPalette.StreetLampAmber * 4f
                            : m.name.Contains("KaidoShops") ? Color.white * 0.75f : m.name.StartsWith("Mat_Sign_") ? Color.white * 1.1f : Color.white * 1.25f;
                        block.SetColor("_EmissionColor", e);
                    }
                    r.SetPropertyBlock(night ? block : null, i);
                }
            }

            if (_profile == null) return;
            if (_profile.TryGet<Bloom>(out var bloom)) { bloom.intensity.value = night ? 0.7f : 0.22f; bloom.threshold.value = night ? 0.9f : 1.15f; }
            if (_profile.TryGet<ColorAdjustments>(out var ca)) { ca.saturation.value = night ? 10f : 14f; ca.contrast.value = night ? 6f : 8f; ca.postExposure.value = night ? 0.25f : 0.05f; }
            CyclawAudio.Instance?.SetNight(night);
        }

        // Real streetlight positions, lit by a small pool that follows the player
        private float _bustTimer;

        private void UpdateLamps()
        {
            bool night = CurrentStage.isNightMode;
            _lampTimer -= Time.unscaledDeltaTime;
            if (_lampTimer > 0f || mapAnchor == null || player == null) return;
            _lampTimer = 0.4f;
            const int pool = 14;
            while (_lampPool.Count < pool)
            {
                var g = new GameObject("StreetLamp");
                g.transform.SetParent(transform, false);
                g.transform.rotation = Quaternion.Euler(90, 0, 0);
                var l = g.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = 128f; l.innerSpotAngle = 60f; l.range = 19f; l.intensity = 150f;
                l.color = CyclawPalette.StreetLampAmber; l.shadows = LightShadows.None;
                _lampPool.Add(l);
            }
            if (!night) { foreach (var l in _lampPool) l.enabled = false; return; }
            Vector3 p = player.transform.position + player.transform.forward * 22f;
            var near = new List<Vector3>(mapAnchor.lampPositions);
            near.Sort((a, b) => (a - p).sqrMagnitude.CompareTo((b - p).sqrMagnitude));
            for (int i = 0; i < pool; i++)
            {
                _lampPool[i].enabled = i < near.Count;
                if (i < near.Count) _lampPool[i].transform.position = near[i];
            }
        }

        // ---------------------------------------------------------------- flow
        public void CompleteCurrentStage()
        {
            if (State != GameState.Playing || _bustTimer > 0f || FreeRide) return;
            StageDef st = CurrentStage;
            int pts = 0;
            foreach (var v in RunViolations) pts += v.points;
            float left = 1f - StageElapsed / st.timeLimitSeconds;
            ClearRank = pts == 0 ? (left > 0.18f ? "S" : "A") : pts <= 2 ? "A" : pts <= 4 ? "B" : "C";
            int bonus = st.baseRewardSP + (pts == 0 ? 100 : 0) + (ClearRank == "S" ? 50 : 0);
            bonus = Mathf.RoundToInt(bonus * CyclawSave.GetCurrentCharacter().safePointMult);
            RunSafePointsEarned += bonus;
            CyclawSave.SafePoints += bonus;
            CyclawSave.RecordBestTime(st.index, StageElapsed);
            CyclawSave.RecordRank(st.index, ClearRank);
            if (pts == 0) CyclawSave.SetZeroViolationBadge(st.index);
            if (st.index + 1 < CyclawDatabase.Stages.Length && CyclawSave.HighestUnlockedStage < st.index + 1)
                CyclawSave.HighestUnlockedStage = st.index + 1;
            CyclawAudio.Instance?.PlayStageClear();
            player.riderVisual?.Cheer(60f);
            SetState(GameState.StageClear);
        }

        private void TriggerBusted(string reasonJp)
        {
            CyclawAudio.Instance?.PlayBusted();
            ui?.SetBustedReason(reasonJp);
            SetState(GameState.Busted);
        }

        public void SetState(GameState newState)
        {
            State = newState;
            bool playing = newState == GameState.Playing;
            if (player != null) player.ControlsEnabled = playing && CountdownLeft <= 0f && _bustTimer <= 0f;
            if (cameraRig != null) cameraRig.SetMode(newState);
            Time.timeScale = newState == GameState.Paused ? 0f : _bustTimer > 0f ? 0.45f : 1f;
            CyclawAudio.Instance?.SetMusic(newState);
            ui?.RefreshForState(newState);
        }

        // The menus are staged on the leafy stretch of Route 248, not at the bare campus gate
        private const int MenuStage = 1;
        private const float MenuFrom = 392f, MenuTo = 585f, GarageSpot = 420f;
        private float _menuS;

        private void BuildMenuWorld(float s)
        {
            Time.timeScale = 1f;
            PreviewStageBackdrop(MenuStage);
            PlayerS = _menuS = s;
            SpawnActors(true);
            navGuide?.RebuildGroundChevrons();
            Vector3 p = mapAnchor.SampleSlope(s, KoganeiMapAnchor.LeftLaneOffset, out Quaternion q);
            player.ResetForStage(p, q * Vector3.forward, false);
        }

        private void TitleRide(float dt)
        {
            if (player == null || dt <= 0f) return;
            _menuS += 4.6f * dt;
            if (_menuS > MenuTo) _menuS = MenuFrom;
            PlayerS = _menuS;
            PlayerLateral = KoganeiMapAnchor.LeftLaneOffset;
            player.RideCinematic(mapAnchor.SampleSlope(_menuS, PlayerLateral, out Quaternion q), q, 4.6f);
        }

        public void OpenGarage()
        {
            BuildMenuWorld(GarageSpot);
            SetState(GameState.Garage);
        }

        public void ReturnToTitle()
        {
            BuildMenuWorld(MenuFrom + 6f);
            SetState(GameState.Title);
        }

        public void RefreshPlayerCharacterVisual()
        {
            if (player != null && player.riderVisual != null) player.riderVisual.ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
        }
    }
}
