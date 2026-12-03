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
        public float timestamp;
    }

    /// <summary>
    /// Master controller for Cyclaw (サイクロー):
    /// - Manages GameState (Title, Garage, Playing, Paused, StageClear, Busted)
    /// - Runs GTA-style Violation Point & Card system (Yellow / Blue Ticket / Red Violation)
    /// - Builds progressive Koganei stages (Campus -> Marugen -> FamilyMart -> McDonald's Night -> Musashi-Koganei Station)
    /// - Handles Day/Night lighting, continuous law monitoring, phone distraction events, and incremental rewards.
    /// </summary>
    public class CyclawGameManager : MonoBehaviour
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
        public int CurrentStageIndex { get; private set; } = 0;
        public StageDef CurrentStage => CyclawDatabase.Stages[Mathf.Clamp(CurrentStageIndex, 0, CyclawDatabase.Stages.Length - 1)];

        // Live Run State
        public int ViolationPoints { get; private set; }
        public int MaxViolationPoints { get; private set; } = 6;
        public int RunSafePointsEarned { get; private set; }
        public float StageElapsed { get; private set; }
        public float DistanceToGoal { get; private set; }
        public float Progress01 { get; private set; }
        public string CurrentLaneStatusJp { get; private set; } = "左側通行 OK";
        public bool IsWrongSideNow { get; private set; }
        public bool IsSidewalkNow { get; private set; }

        // Live Ahead-Alert double buffer (read by HUD so player ALWAYS knows what's coming!)
        public string ActiveAheadAlert { get; private set; } = "";
        public AlertTone ActiveAheadTone { get; private set; } = AlertTone.Safe;
        private string _nextAlertText = "";
        private AlertTone _nextAlertTone = AlertTone.Safe;
        private float _nextAlertPriorityDist = float.MaxValue;

        public void RegisterAheadAlert(string messageJp, AlertTone tone, float priorityDistance)
        {
            if (priorityDistance < _nextAlertPriorityDist)
            {
                _nextAlertPriorityDist = priorityDistance;
                _nextAlertText = messageJp;
                _nextAlertTone = tone;
            }
        }

        private void LateUpdate()
        {
            ActiveAheadAlert = _nextAlertText;
            ActiveAheadTone = _nextAlertTone;
            _nextAlertText = "";
            _nextAlertTone = AlertTone.Safe;
            _nextAlertPriorityDist = float.MaxValue;
        }

        public readonly List<RecordedViolation> RunViolations = new List<RecordedViolation>();

        private Transform _stageActorsRoot;
        private Material _daySkyMat;
        private Material _nightSkyMat;

        // Continuous rule timers
        private float _wrongSideTimer;
        private float _sidewalkFastTimer;
        private float _noLightTimer;
        private float _cleanRidingRecoveryTimer;
        private readonly Dictionary<ViolationType, float> _violationCooldowns = new Dictionary<ViolationType, float>();

        // Phone distraction temptation
        public bool PhoneAlertActive { get; private set; }
        private float _phoneTriggerCooldown;
        private float _phoneActiveTimer;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (mapAnchor != null && mapAnchor.mapRoot != null)
                mapAnchor.Initialize(mapAnchor.mapRoot);

            if (navGuide == null)
            {
                var navGo = new GameObject("NavigationGuide3D");
                navGuide = navGo.AddComponent<NavigationGuide3D>();
            }
            navGuide.player = player;
            navGuide.mapAnchor = mapAnchor;

            _daySkyMat = CyclawPalette.CreateProceduralSkyMaterial(false);
            _nightSkyMat = CyclawPalette.CreateProceduralSkyMaterial(true);

            if (player != null)
            {
                player.OnSafetyLookPerformed += HandleSafetyLook;
                player.OnBellAbused += () => ReportViolation(ViolationType.BellAbuse, player.transform.position);
                player.OnZigzagDetected += () => ReportViolation(ViolationType.Zigzag, player.transform.position);
                player.OnStartDashViolation += () => ReportViolation(ViolationType.StartDash, player.transform.position);
                player.OnOneHandedWaveBonus += () => AwardSafeBonus("片手運転スキル！地域の人に挨拶", 15);
            }

            // Prepare Stage 1 backdrop for the Title screen
            PreviewStageBackdrop(0);
            SetState(GameState.Title);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (State == GameState.Playing)
                {
                    if (kb.rKey.wasPressedThisFrame)
                    {
                        StartStage(CurrentStageIndex);
                        return;
                    }
                    if (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)
                    {
                        SetState(GameState.Paused);
                        return;
                    }
                    if (PhoneAlertActive && kb.fKey.wasPressedThisFrame)
                    {
                        HandlePhoneCheckPressed();
                    }
                }
                else if (State == GameState.Paused && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame))
                {
                    SetState(GameState.Playing);
                    return;
                }
                else if ((State == GameState.Busted || State == GameState.StageClear) && kb.rKey.wasPressedThisFrame)
                {
                    StartStage(CurrentStageIndex);
                    return;
                }
            }

            if (State != GameState.Playing || player == null || mapAnchor == null) return;

            float dt = Time.deltaTime;
            StageElapsed += dt;

            // Update distance, true road-centerline lateral offset, and physical mesh surface under tires!
            mapAnchor.EvaluateRoadPosition(player.transform.position, out float signedLateral, out float prog, out float distAlong, out _, out _);
            RoadSurfaceKind surface = mapAnchor.DetectSurfaceUnderTires(player.transform.position);
            Progress01 = prog;
            DistanceToGoal = Mathf.Max(0f, mapAnchor.ActiveRouteLength - distAlong);

            // Physically-grounded Japan Left-Side Rule (measured from real WHITE CENTERLINE = 0.0m):
            // - Legal Left Lane + Blue Bike Lane: signedLateral in [-6.2m .. +1.2m] (or physically on BikeLane/Junction)
            // - Wrong Side (Oncoming Right Lane): ONLY when > +1.2m past the white centerline on the road (never at Junctions!)
            // - Sidewalk: ONLY when tires are physically on an actual Sidewalk mesh!
            IsWrongSideNow = (surface != RoadSurfaceKind.Junction && surface != RoadSurfaceKind.BikeLane)
                             && signedLateral > 1.25f && signedLateral < 7.0f
                             && player.CurrentSpeed > 1.8f && !player.IsDismounted;
            IsSidewalkNow = (surface == RoadSurfaceKind.Sidewalk);

            if (player.IsDismounted)
                CurrentLaneStatusJp = "押し歩き OK";
            else if (surface == RoadSurfaceKind.Junction)
                CurrentLaneStatusJp = "交差点通過中";
            else if (IsWrongSideNow)
                CurrentLaneStatusJp = "！ 右側逆走注意";
            else if (IsSidewalkNow)
                CurrentLaneStatusJp = player.CurrentSpeed > 4.6f ? "！ 歩道徐行！" : "歩道徐行 OK";
            else if (player.IsOneHandedActive)
                CurrentLaneStatusJp = "片手スキル中";
            else if (player.IsCrawling)
                CurrentLaneStatusJp = "徐行 OK";
            else
                CurrentLaneStatusJp = "左側通行 OK";

            // 1) Wrong-side continuous check WITH clear pre-ticket countdown alert!
            if (IsWrongSideNow)
            {
                _wrongSideTimer += dt;
                float rem = Mathf.Max(0.1f, 3.2f - _wrongSideTimer);
                RegisterAheadAlert($"！ 右側逆走中（あと {rem:0.0}秒 で違反）— 左車線へ戻ろう！", AlertTone.Danger, 0.3f);
                if (_wrongSideTimer > 3.2f)
                {
                    _wrongSideTimer = 0f;
                    ReportViolation(ViolationType.WrongSide, player.transform.position);
                }
            }
            else
            {
                _wrongSideTimer = Mathf.Max(0f, _wrongSideTimer - dt * 1.5f);
            }

            // 2) Sidewalk fast speed check WITH clear warning! (ONLY when physically on a sidewalk mesh!)
            if (IsSidewalkNow && !player.IsDismounted && !player.IsCrawling && player.CurrentSpeed > 4.8f)
            {
                _sidewalkFastTimer += dt;
                float rem = Mathf.Max(0.1f, 2.8f - _sidewalkFastTimer);
                RegisterAheadAlert($"！ 歩道でスピード出しすぎ（あと {rem:0.0}秒）— [Ctrl]徐行か車道へ！", AlertTone.Warning, 0.4f);
                if (_sidewalkFastTimer > 2.8f)
                {
                    _sidewalkFastTimer = 0f;
                    ReportViolation(ViolationType.SidewalkSpeed, player.transform.position);
                }
            }
            else
            {
                _sidewalkFastTimer = Mathf.Max(0f, _sidewalkFastTimer - dt * 1.5f);
            }

            // 3) Night Mode No-Headlight check WITH clear warning!
            if (CurrentStage.isNightMode && !player.IsHeadlightOn && player.CurrentSpeed > 1.8f)
            {
                _noLightTimer += dt;
                float rem = Mathf.Max(0.1f, 3.8f - _noLightTimer);
                RegisterAheadAlert($"！ 無灯火警告（あと {rem:0.0}秒 で青切符）— 今すぐ [L] ライトON！", AlertTone.Danger, 0.2f);
                if (_noLightTimer > 3.8f)
                {
                    _noLightTimer = 0f;
                    ReportViolation(ViolationType.NoHeadlight, player.transform.position);
                }
            }
            else
            {
                _noLightTimer = Mathf.Max(0f, _noLightTimer - dt * 2f);
            }

            // 4) Phone Distraction Temptation (Stages 2–4)
            if (CurrentStage.hasPhoneTemptation)
            {
                UpdatePhoneTemptation(dt);
            }

            // 5) GTA-style safe riding cooldown (gradually cools down 1 caution point after long spotless riding!)
            if (ViolationPoints > 0 && !IsWrongSideNow && (!CurrentStage.isNightMode || player.IsHeadlightOn))
            {
                int shieldLv = CyclawSave.GetUpgradeLevel(UpgradeType.LawShield);
                float recoverThreshold = Mathf.Max(14f, 26f - shieldLv * 4f);
                _cleanRidingRecoveryTimer += dt;
                if (_cleanRidingRecoveryTimer >= recoverThreshold)
                {
                    _cleanRidingRecoveryTimer = 0f;
                    ViolationPoints = Mathf.Max(0, ViolationPoints - 1);
                    ui?.ShowSafeBonusToast("模範走行ボーナス！違反ゲージ -1pt 回復");
                }
            }

            // 6) Time limit check
            if (StageElapsed >= CurrentStage.timeLimitSeconds)
            {
                TriggerBusted("制限時間オーバー！焦らず次こそ間に合わせよう！");
            }
        }

        private void UpdatePhoneTemptation(float dt)
        {
            if (PhoneAlertActive)
            {
                _phoneActiveTimer -= dt;
                if (_phoneActiveTimer <= 0f)
                {
                    PhoneAlertActive = false;
                    ui?.SetPhonePopupVisible(false);
                    AwardSafeBonus("スマホ通知を無視して運転集中！", 20);
                }
            }
            else
            {
                _phoneTriggerCooldown -= dt;
                if (_phoneTriggerCooldown <= 0f && player.CurrentSpeed > 3.0f && StageElapsed > 10f)
                {
                    PhoneAlertActive = true;
                    _phoneActiveTimer = 5.5f;
                    _phoneTriggerCooldown = 26f;
                    CyclawAudio.Instance?.PlayPhoneBuzz();
                    ui?.SetPhonePopupVisible(true);
                }
            }
        }

        public void HandlePhoneCheckPressed()
        {
            if (!PhoneAlertActive) return;
            PhoneAlertActive = false;
            ui?.SetPhonePopupVisible(false);

            if (player.CurrentSpeed < 0.7f || player.IsDismounted)
            {
                AwardSafeBonus("しっかり停止してスマホ確認！素晴らしい！", 35);
            }
            else
            {
                ReportViolation(ViolationType.PhoneDistraction, player.transform.position);
            }
        }

        private void HandleSafetyLook()
        {
            if (State != GameState.Playing) return;
            int visionLv = CyclawSave.GetUpgradeLevel(UpgradeType.SafetyVision);
            int sp = Mathf.RoundToInt((8 + visionLv * 3) * CyclawSave.GetCurrentCharacter().safePointMult);
            AwardSafeBonus("左右確認 OK！", sp, quiet: true);
        }

        public void PreviewStageBackdrop(int stageIndex)
        {
            CurrentStageIndex = Mathf.Clamp(stageIndex, 0, CyclawDatabase.Stages.Length - 1);
            StageDef stage = CurrentStage;
            if (mapAnchor != null)
                mapAnchor.BuildStageRoute(stage);

            ApplyAtmosphere(stage.isNightMode);

            if (player != null && mapAnchor != null)
            {
                player.ResetForStage(mapAnchor.CampusSpawnPos, mapAnchor.CampusForward, stage.isNightMode);
                player.ControlsEnabled = false;
            }
        }

        public void StartStage(int stageIndex)
        {
            CurrentStageIndex = Mathf.Clamp(stageIndex, 0, CyclawDatabase.Stages.Length - 1);
            StageDef stage = CurrentStage;

            // Reset run state
            ViolationPoints = 0;
            CharacterDef ch = CyclawSave.GetCurrentCharacter();
            MaxViolationPoints = 6 + ch.bonusMaxViolationPts + CyclawSave.GetUpgradeLevel(UpgradeType.LawShield);
            RunSafePointsEarned = 0;
            StageElapsed = 0f;
            RunViolations.Clear();
            _violationCooldowns.Clear();
            _wrongSideTimer = 0f;
            _sidewalkFastTimer = 0f;
            _noLightTimer = 0f;
            _cleanRidingRecoveryTimer = 0f;
            PhoneAlertActive = false;
            _phoneTriggerCooldown = 14f;
            ui?.SetPhonePopupVisible(false);

            if (mapAnchor != null)
                mapAnchor.BuildStageRoute(stage);

            ApplyAtmosphere(stage.isNightMode);
            SpawnStageActors(stage);
            navGuide?.RebuildGroundChevrons();

            if (player != null && mapAnchor != null)
            {
                player.ResetForStage(mapAnchor.CampusSpawnPos, mapAnchor.CampusForward, stage.isNightMode);
                player.ControlsEnabled = true;
            }

            SetState(GameState.Playing);

            if (stage.isNightMode)
                ShowHintToast("【夜モード解放】暗いぞ！今すぐ Lキー でライトを点灯しよう！");
            else
                ShowHintToast($"目的地：{stage.destinationJp}！左側通行＆一時停止はEで左右確認！");
        }

        private void SpawnStageActors(StageDef stage)
        {
            if (_stageActorsRoot != null) Destroy(_stageActorsRoot.gameObject);
            _stageActorsRoot = new GameObject("StageActors_" + stage.index).transform;

            if (mapAnchor == null || mapAnchor.ActiveStageSpine.Count < 2) return;

            // 1) Goal Arch at the exact stage landmark (right on the real road left lane!)
            var goalGo = new GameObject("StageGoalArch");
            goalGo.transform.SetParent(_stageActorsRoot, false);
            goalGo.AddComponent<StageGoalArch>().Setup(mapAnchor.ActiveGoalPosition, mapAnchor.ActiveGoalForward, player, this);

            // 2) Stop Signs (一時停止) — placed dead-center on the legal LEFT riding lane!
            float[] stopFracs = stage.index == 0 ? new[] { 0.48f, 0.80f } : new[] { 0.24f, 0.58f, 0.82f };
            foreach (float f in stopFracs)
            {
                Vector3 pos = mapAnchor.SampleSpineAt(f, out Vector3 fwd, KoganeiMapAnchor.LeftLaneOffset);
                var go = new GameObject("StopSign_" + f.ToString("0.00"));
                go.transform.SetParent(_stageActorsRoot, false);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                go.AddComponent<StopSignZone>().Setup(player, this);
            }

            // 3) Traffic Signals — centered RIGHT OVER the legal LEFT riding lane!
            float[] sigFracs = stage.hasComplexIntersections
                ? new[] { 0.32f, 0.64f, 0.88f }
                : new[] { 0.22f, 0.64f };
            for (int i = 0; i < sigFracs.Length; i++)
            {
                Vector3 pos = mapAnchor.SampleSpineAt(sigFracs[i], out Vector3 fwd, KoganeiMapAnchor.LeftLaneOffset);
                var go = new GameObject("TrafficSignal_" + i);
                go.transform.SetParent(_stageActorsRoot, false);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                bool troll = stage.hasComplexIntersections && i == 1;
                float offset = (i == 0) ? 7.2f : (i * 5.0f);
                go.AddComponent<TrafficSignalZone>().Setup(player, this, troll, offset);
            }

            // 4) Crosswalk Pedestrians & School Kids (crossing across the true road centerline!)
            float[] pedFracs = stage.index == 0 ? new[] { 0.36f, 0.72f } : new[] { 0.28f, 0.48f, 0.72f, 0.90f };
            for (int i = 0; i < pedFracs.Length; i++)
            {
                Vector3 pos = mapAnchor.SampleSpineAt(pedFracs[i], out Vector3 fwd, 0f);
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                var go = new GameObject("Pedestrian_" + i);
                go.transform.SetParent(_stageActorsRoot, false);
                go.AddComponent<CrosswalkPedestrian>().Setup(
                    pos - right * 6.2f,
                    pos + right * 5.4f,
                    i % 2 == 1,
                    player, this);
            }

            // 5) Koganei Stray Cat Gag Hazard (darting out from left curb across the left lane!)
            if (stage.hasGagHazards)
            {
                float[] catFracs = stage.index >= 2 ? new[] { 0.26f, 0.68f } : new[] { 0.56f };
                foreach (float cf in catFracs)
                {
                    Vector3 pos = mapAnchor.SampleSpineAt(cf, out Vector3 fwd, KoganeiMapAnchor.LeftLaneOffset);
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    var go = new GameObject("KoganeiCat_" + cf.ToString("0.00"));
                    go.transform.SetParent(_stageActorsRoot, false);
                    go.AddComponent<KoganeiCatHazard>().Setup(pos, right, player, this);
                }
            }

            // 6) Traffic Cars & Koganei Police Patrol (on the oncoming RIGHT lane +2.8m from centerline!)
            if (stage.hasComplexIntersections || stage.hasPolicePatrol)
            {
                Vector3 a = mapAnchor.SampleSpineAt(0.14f, out _, 2.8f);
                Vector3 b = mapAnchor.SampleSpineAt(0.86f, out _, 2.8f);

                var car1 = new GameObject("TrafficCar_Oncoming");
                car1.transform.SetParent(_stageActorsRoot, false);
                car1.AddComponent<TrafficVehicle>().Setup(b, a, stage.hasPolicePatrol, 0.2f, player, this);

                if (stage.hasPolicePatrol)
                {
                    var cop = new GameObject("KoganeiPolicePatrol");
                    cop.transform.SetParent(_stageActorsRoot, false);
                    cop.AddComponent<TrafficVehicle>().Setup(a, b, true, 0.65f, player, this);
                }
            }

            // 7) Night Streetlight Glow Pools along the left curb (-6.2m from centerline)!
            if (stage.isNightMode)
            {
                for (int i = 1; i <= 10; i++)
                {
                    float f = i / 11f;
                    Vector3 pos = mapAnchor.SampleSpineAt(f, out _, -6.2f);
                    var lampGo = new GameObject("NightStreetLamp_" + i);
                    lampGo.transform.SetParent(_stageActorsRoot, false);
                    lampGo.transform.position = pos + Vector3.up * 5.8f;

                    var ptLight = lampGo.AddComponent<Light>();
                    ptLight.type = LightType.Point;
                    ptLight.color = CyclawPalette.StreetLampAmber;
                    ptLight.intensity = 18f;
                    ptLight.range = 24f;
                    ptLight.shadows = LightShadows.None;

                    var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(bulb.GetComponent<Collider>());
                    bulb.transform.SetParent(lampGo.transform, false);
                    bulb.transform.localScale = Vector3.one * 0.45f;
                    bulb.GetComponent<Renderer>().sharedMaterial = CyclawPalette.GetLitMaterial("LampGlow", CyclawPalette.StreetLampAmber, 0.4f, 0f, CyclawPalette.StreetLampAmber * 3.5f);
                }
            }
        }

        public void ApplyAtmosphere(bool nightMode)
        {
            if (directionalLight != null)
            {
                directionalLight.color = nightMode ? CyclawPalette.MoonCoolNight : CyclawPalette.SunWarmDay;
                directionalLight.intensity = nightMode ? 0.32f : 1.25f;
                directionalLight.transform.rotation = nightMode
                    ? Quaternion.Euler(32f, -35f, 0f)
                    : Quaternion.Euler(42f, -32f, 0f);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = nightMode ? CyclawPalette.AmbientSkyNight : CyclawPalette.AmbientSkyDay;
            RenderSettings.ambientEquatorColor = nightMode ? CyclawPalette.AmbientEqNight : CyclawPalette.AmbientEqDay;
            RenderSettings.ambientGroundColor = nightMode ? CyclawPalette.AmbientGroundNight : CyclawPalette.AmbientGroundDay;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = nightMode ? CyclawPalette.FogNight : CyclawPalette.FogDay;
            RenderSettings.fogStartDistance = nightMode ? 28f : 120f;
            RenderSettings.fogEndDistance = nightMode ? 175f : 520f;

            Material sky = nightMode ? _nightSkyMat : _daySkyMat;
            if (sky != null) RenderSettings.skybox = sky;
            DynamicGI.UpdateEnvironment();

            // Adjust URP Volume slightly for Night vs Day mood (safely using sharedProfile)
            if (globalVolume != null && globalVolume.sharedProfile != null)
            {
                var prof = globalVolume.sharedProfile;
                if (prof.TryGet<Bloom>(out var bloom) && bloom != null)
                {
                    bloom.intensity.value = nightMode ? 0.55f : 0.28f;
                    bloom.threshold.value = nightMode ? 0.95f : 1.1f;
                }
                if (prof.TryGet<ColorAdjustments>(out var ca) && ca != null)
                {
                    ca.saturation.value = nightMode ? 4f : 10f;
                    ca.contrast.value = nightMode ? 10f : 6f;
                }
            }
        }

        public void ReportViolation(ViolationType type, Vector3 worldPos)
        {
            if (State != GameState.Playing) return;

            if (_violationCooldowns.TryGetValue(type, out float lastT) && Time.time - lastT < 3.5f)
                return;
            _violationCooldowns[type] = Time.time;

            ViolationDef def = CyclawDatabase.Violations[type];
            ViolationPoints += def.points;
            _cleanRidingRecoveryTimer = 0f;
            RunViolations.Add(new RecordedViolation { def = def, timestamp = StageElapsed });
            CyclawSave.MarkLawExperienced(type);

            // Law-themed comedy feedback (whistle, blue-ticket stamp, officer pop-in, bike wobble, camera shake!)
            CyclawAudio.Instance?.PlayViolationWhistle();
            player?.TriggerViolationFeedback();
            cameraRig?.TriggerShake(0.32f, 0.25f);
            if (player != null)
                LawPolicePopIn.SpawnAt(player.transform.position, player.transform.right, player.transform.forward);

            ui?.ShowViolationPopup(def);

            if (ViolationPoints >= MaxViolationPoints)
            {
                TriggerBusted($"違反ポイントが上限（{MaxViolationPoints}pt）を超えました！交通安全講習へGO！");
            }
        }

        public void AwardSafeBonus(string messageJp, int spAmount, bool quiet = false)
        {
            if (State != GameState.Playing) return;
            int scaled = Mathf.Max(1, Mathf.RoundToInt(spAmount * CyclawSave.GetCurrentCharacter().safePointMult));
            RunSafePointsEarned += scaled;
            CyclawSave.SafePoints += scaled;
            if (!quiet) CyclawAudio.Instance?.PlaySafeChime();
            ui?.ShowSafeBonusToast($"+{scaled} SP  {messageJp}");
        }

        public void ShowHintToast(string msg)
        {
            ui?.ShowSafeBonusToast(msg);
        }

        public void CompleteCurrentStage()
        {
            if (State != GameState.Playing) return;

            StageDef st = CurrentStage;
            bool zeroViolations = RunViolations.Count == 0;
            int clearBonus = st.baseRewardSP + (zeroViolations ? 100 : 0);
            clearBonus = Mathf.RoundToInt(clearBonus * CyclawSave.GetCurrentCharacter().safePointMult);

            RunSafePointsEarned += clearBonus;
            CyclawSave.SafePoints += clearBonus;
            CyclawSave.RecordBestTime(st.index, StageElapsed);
            if (zeroViolations) CyclawSave.SetZeroViolationBadge(st.index);

            // Unlock next progressive stage!
            if (st.index + 1 < CyclawDatabase.Stages.Length && CyclawSave.HighestUnlockedStage < st.index + 1)
            {
                CyclawSave.HighestUnlockedStage = st.index + 1;
            }

            CyclawAudio.Instance?.PlayStageClear();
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
            bool playing = (newState == GameState.Playing);
            if (player != null) player.ControlsEnabled = playing;
            if (cameraRig != null) cameraRig.SetShowcaseMode(newState == GameState.Title || newState == GameState.Garage);
            Time.timeScale = (newState == GameState.Paused) ? 0f : 1f;
            ui?.RefreshForState(newState);
        }

        public void OpenGarage()
        {
            SetState(GameState.Garage);
        }

        public void ReturnToTitle()
        {
            PreviewStageBackdrop(CurrentStageIndex);
            SetState(GameState.Title);
        }

        public void RefreshPlayerCharacterVisual()
        {
            if (player != null && player.riderVisual != null)
                player.riderVisual.ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
        }
    }
}
