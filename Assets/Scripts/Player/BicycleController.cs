using UnityEngine;
using UnityEngine.InputSystem;

namespace Cyclaw
{
    /// <summary>Anything on the road the player can bump into (cars, people, cats).</summary>
    public interface IRoadActor
    {
        Vector3 Velocity { get; }
        /// <summary>Called once when the player hits this actor hard enough to fall off.</summary>
        void OnHitByPlayer(BicycleController player);
    }

    public enum HandSignal { Stop, Left, Right, Raise }

    /// <summary>
    /// Bicycle simulation tuned for "real bike, forgiving game":
    /// - speed builds with diminishing acceleration and coasts on release, hills matter a little
    /// - turning is limited by grip, so fast = wide arcs, and the bike leans by the true angle for the turn
    /// - both wheels sample the ground (slopes, kerbs, drops); walls slide at low speed and throw you off at high speed
    /// Controls: W pedal, S brake / paddle back, A/D steer, Ctrl crawl (徐行), Shift dismount, E look, Space bell, L light, Q hand signal.
    /// </summary>
    public class BicycleController : MonoBehaviour
    {
        private const float BaseMaxSpeed = 7.8f;     // 28 km/h flat out
        private const float BaseAccel = 3.1f;
        private const float BaseBrake = 6.6f;        // 0.67 g, strong city-bike brakes
        private const float CrawlMaxSpeed = 2.2f;    // 徐行 = 8 km/h
        private const float WalkPushSpeed = 1.7f;    // 押し歩き = 6 km/h
        /// <summary>One slow right-left-right check.</summary>
        public const float LookSeconds = 2.6f;
        private static float Wheelbase => CyclawBikes.Current.wheelbase;
        private const float MinTurnRadius = 2.1f;
        private const float MaxLateralAccel = 5.8f;
        private const float Gravity = 9.81f;
        private const float MaxLean = 5f;
        private const float BodyRadius = 0.30f;
        private const float CrashSpeed = 3.9f;

        [Header("References")]
        public KoganeiMapAnchor mapAnchor;
        public ProceduralRiderVisual riderVisual;
        public Transform tiltPivot;

        public float CurrentSpeed { get; private set; }
        public float SpeedKmh => CurrentSpeed * 3.6f;
        public float MaxSpeedNow { get; private set; } = BaseMaxSpeed;
        public Vector3 Velocity => transform.forward * CurrentSpeed;
        public Vector3 FrontWheelPos => transform.position + transform.forward * 0.95f;
        public bool IsCrawling { get; private set; }
        public bool IsDismounted { get; private set; }
        public bool IsHeadlightOn { get; private set; }
        public bool IsOneHandedActive { get; private set; }
        /// <summary>A hand is out: a signal while riding, or raised while standing or pushing the bicycle. Drivers react to it.</summary>
        public bool IsHandOut { get; private set; }
        public bool DebugHand { get; set; }
        private bool Standing => IsDismounted || CurrentSpeed <= 0.8f;
        public HandSignal SignalPose { get; set; } = HandSignal.Stop;
        public bool IsLookingAround => _lookTimer > 0f;
        public float LastLookCheckTime { get; private set; } = -10f;
        public bool IsBraking { get; private set; }
        public bool IsCrashed { get; private set; }
        public float SteerInput { get; private set; }
        public float LeanDeg { get; private set; }
        public bool ControlsEnabled { get; set; }
        public Transform CrashFocus { get; private set; }

        private float _lookTimer, _lookYaw, _yawRate, _leanVel, _pitch, _pitchVel, _vy, _brakeRamp;
        private float _groundPitch, _invuln, _crashTimer, _skidTimer, _bumpCooldown;
        private int _bellCount, _zigzagCount;
        private float _bellWindow, _zigzagTimer, _lastSteerSign;
        private Rigidbody _ragdoll;
        private readonly Collider[] _hits = new Collider[12];

        // Scripted input for automated play tests
        private bool _dbg, _dbgCrawl;
        private float _dbgThrottle, _dbgSteer;

        public event System.Action OnSafetyLookPerformed;
        public event System.Action OnBellRung;
        public event System.Action OnBellAbused;
        public event System.Action OnZigzagDetected;
        public event System.Action OnSignalLocked;
        /// <summary>Impact speed and the actor that was hit (null = scenery).</summary>
        public event System.Action<float, IRoadActor> OnCrashed;
        public event System.Action OnRecoverRequested;

        /// <summary>A play-test robot is riding.</summary>
        public bool DebugDriven => _dbg;

        public void SetDebugInput(bool active, float throttle = 0f, float steer = 0f, bool crawl = false)
        {
            _dbg = active; _dbgThrottle = throttle; _dbgSteer = steer; _dbgCrawl = crawl;
        }

        public void ResetForStage(Vector3 spawnPos, Vector3 forward, bool nightMode)
        {
            Place(spawnPos, forward);
            IsHandOut = IsDismounted = IsOneHandedActive = IsCrawling = IsBraking = false;
            LastLookCheckTime = -10f;
            _lookTimer = _lookYaw = 0f;
            _bellCount = _zigzagCount = 0;
            _invuln = 0f;
            // Night starts with the light OFF on purpose: the player has to learn the L key.
            SetHeadlight(false);
            if (riderVisual != null) riderVisual.ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
        }

        private void Place(Vector3 pos, Vector3 forward)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.back;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward.normalized, Vector3.up));
            CurrentSpeed = _yawRate = _vy = _pitch = _pitchVel = LeanDeg = _leanVel = SteerInput = _brakeRamp = 0f;
            IsCrashed = _cinematic = false;
            CrashFocus = null;
            if (_ragdoll != null) { Destroy(_ragdoll.transform.parent.gameObject); _ragdoll = null; }
            if (riderVisual != null) riderVisual.SetBodyVisible(true);
            if (tiltPivot != null) tiltPivot.localRotation = Quaternion.identity;
        }

        /// <summary>Back on the bike after a fall, with a short grace period.</summary>
        public void RecoverAt(Vector3 pos, Vector3 forward)
        {
            Place(pos, forward);
            SetHeadlight(IsHeadlightOn);
            _invuln = 2.0f;
        }

        private bool _cinematic;
        /// <summary>Posed by the title screen: full pedalling animation, no simulation.</summary>
        public void RideCinematic(Vector3 pos, Quaternion rot, float speed)
        {
            _cinematic = true;
            Vector3 f = rot * Vector3.forward;
            float pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            f.y = 0f;
            Quaternion yaw = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f), 1f - Mathf.Exp(-5f * Time.deltaTime));
            float turn = Mathf.DeltaAngle(transform.eulerAngles.y, yaw.eulerAngles.y);
            transform.SetPositionAndRotation(pos, yaw);
            LeanDeg = Mathf.Lerp(LeanDeg, Mathf.Clamp(-turn / Mathf.Max(0.001f, Time.deltaTime) * 0.15f, -4f, 4f), 0.1f);
            if (tiltPivot != null) tiltPivot.localRotation = Quaternion.Euler(pitch, 0f, LeanDeg);
            if (riderVisual != null)
                riderVisual.UpdateAnimation(new RideAnimState { speed = speed, pedaling = true, leanDeg = LeanDeg, lookYaw = Mathf.Sin(Time.time * 0.5f) * 14f }, Time.deltaTime);
        }

        public void SetHeadlight(bool on)
        {
            IsHeadlightOn = on;
            if (riderVisual != null) riderVisual.SetHeadlight(on);
        }

        public void TriggerViolationFeedback()
        {
            if (IsCrashed) return;
            CurrentSpeed *= 0.55f;
            _leanVel += Random.value < 0.5f ? 45f : -45f;
            if (riderVisual != null) riderVisual.TriggerViolationWobble();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (_cinematic) { CyclawAudio.Instance?.SetRideLoop(0f, true, true); return; }

            if (IsCrashed)
            {
                CyclawAudio.Instance?.SetRideLoop(0f, false, true);
                _crashTimer -= dt;
                if (_crashTimer <= 0f) { _crashTimer = 1f; OnRecoverRequested?.Invoke(); }
                return;
            }

            float throttle = 0f, brake = 0f, steer = 0f;
            bool crawl = false, oneHand = false;

            if (ControlsEnabled)
            {
                var kb = Keyboard.current;
                if (_dbg)
                {
                    throttle = Mathf.Max(0f, _dbgThrottle);
                    brake = Mathf.Max(0f, -_dbgThrottle);
                    steer = _dbgSteer; crawl = _dbgCrawl;
                }
                else if (kb != null)
                {
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1f;
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
                    crawl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                    oneHand = kb.qKey.isPressed;
                    if (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame) ToggleDismount();
                    if (kb.eKey.wasPressedThisFrame) TriggerSafetyLook();
                    if (kb.spaceKey.wasPressedThisFrame) RingBell();
                    if (kb.lKey.wasPressedThisFrame) { SetHeadlight(!IsHeadlightOn); CyclawAudio.Instance?.PlayClick(); }
                    if (kb.qKey.wasPressedThisFrame && OneHandLevel <= 0 && !Standing) OnSignalLocked?.Invoke();
                }
            }
            else brake = 1f;

            IsCrawling = crawl && !IsDismounted;
            if (DebugHand) oneHand = true;
            IsOneHandedActive = oneHand && !IsDismounted && OneHandLevel > 0 && CurrentSpeed > 0.8f;
            IsHandOut = IsOneHandedActive || oneHand && Standing;

            // Sub-step so the handling is identical at 30 and 200 fps
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.0125f), 1, 8);
            float h = Mathf.Min(dt, 0.1f) / steps;
            for (int i = 0; i < steps && !IsCrashed; i++) Simulate(h, throttle, brake, steer);
            if (!IsCrashed) CheckActors();
            if (IsCrashed) return;

            DetectZigzag(steer, dt);
            TickTimers(dt, throttle);

            if (tiltPivot != null) tiltPivot.localRotation = Quaternion.Euler(_groundPitch + _pitch, 0f, IsDismounted ? 0f : LeanDeg);

            if (riderVisual != null)
            {
                riderVisual.UpdateAnimation(new RideAnimState
                {
                    speed = CurrentSpeed, steer = SteerInput, steerAngleDeg = SteerAngleDeg(), leanDeg = LeanDeg, lookYaw = _lookYaw,
                    dismounted = IsDismounted, oneHanded = IsHandOut, signal = Standing ? HandSignal.Raise : SignalPose, braking = IsBraking,
                    pedaling = throttle > 0.1f, blink = _invuln > 0f
                }, dt);
            }
        }

        private static int OneHandLevel => CyclawSave.GetUpgradeLevel(UpgradeType.OneHandedSkill)
                                           + (CyclawSave.GetCurrentCharacter().startsWithOneHandBonus ? 1 : 0);

        private float SteerAngleDeg()
        {
            if (CurrentSpeed < 0.6f) return SteerInput * 28f;
            return Mathf.Clamp(Mathf.Atan(Wheelbase * _yawRate / CurrentSpeed) * Mathf.Rad2Deg, -32f, 32f);
        }

        private void Simulate(float dt, float throttle, float brake, float steer)
        {
            CharacterDef ch = CyclawSave.GetCurrentCharacter();
            float leg = 1f + CyclawSave.GetUpgradeLevel(UpgradeType.LegStrength) * 0.06f;
            BikeDef bike = CyclawBikes.Current;
            float pep = _boost > 0f ? 1.12f : 1f;
            float maxSpd = Mathf.Min(BaseMaxSpeed * ch.speedMult * leg * bike.speed * pep, 12.2f);
            float accel = BaseAccel * ch.speedMult * leg * bike.accel * pep;
            float brakeForce = BaseBrake * ch.brakeMult * bike.brake * (1f + CyclawSave.GetUpgradeLevel(UpgradeType.BrakeMastery) * 0.12f);
            MaxSpeedNow = maxSpd;
            float cap = IsDismounted ? WalkPushSpeed : (IsCrawling ? CrawlMaxSpeed : maxSpd);

            // --- Longitudinal ---
            float a = 0f;
            if (throttle > 0.01f && CurrentSpeed < cap)
            {
                float r = Mathf.Clamp01(CurrentSpeed / cap);
                a += (IsDismounted ? 4f : accel) * throttle * Mathf.Max(0.06f, 1f - r * r * r);
            }
            else a -= IsDismounted ? 6f : 0.28f + 0.018f * CurrentSpeed * CurrentSpeed;

            if (!IsDismounted && CurrentSpeed > 0.3f) a += Gravity * Mathf.Sin(_groundPitch * Mathf.Deg2Rad) * 0.55f;
            if (CurrentSpeed > cap + 0.05f) a -= IsCrawling || IsDismounted ? 4f : 1.2f;

            _brakeRamp = Mathf.MoveTowards(_brakeRamp, brake, dt * (brake > _brakeRamp ? 7f : 14f));
            IsBraking = brake > 0.1f && CurrentSpeed > 0.4f;
            CurrentSpeed = Mathf.Max(0f, CurrentSpeed + (a - _brakeRamp * brakeForce) * dt);
            if (IsBraking) _pitchVel += _brakeRamp * 260f * Mathf.Clamp01(CurrentSpeed / 4f) * dt;
            if (IsBraking && CurrentSpeed > 5.2f)
            {
                _skidTimer -= dt;
                if (_skidTimer <= 0f) { _skidTimer = 0.4f; CyclawAudio.Instance?.PlayBrakeSqueal(); }
            }

            // --- Steering: limited by turning circle when slow and by tyre grip when fast ---
            float wobble = IsOneHandedActive ? Mathf.Sin(Time.time * 5.3f) * 0.22f / Mathf.Max(1, OneHandLevel) : 0f;
            SteerInput = Mathf.MoveTowards(SteerInput, Mathf.Clamp(steer + wobble, -1f, 1f), dt * (Mathf.Abs(steer) > 0.1f ? 5.5f : 8f));
            float yawMax = IsDismounted
                ? 1.9f * Mathf.Clamp01(CurrentSpeed / 0.5f)
                : Mathf.Min(CurrentSpeed * bike.turn / MinTurnRadius, MaxLateralAccel * Mathf.Sqrt(bike.turn) / Mathf.Max(0.5f, CurrentSpeed));
            float yawTarget = SteerInput * yawMax;

            // Gentle lane-keeping with the keys released: a real rider follows the road without thinking.
            if (Mathf.Abs(steer) < 0.1f && CurrentSpeed > 2f && !IsDismounted && mapAnchor != null && mapAnchor.ActiveRouteLength > 5f)
            {
                var gm = CyclawGameManager.Instance;
                if (gm != null) gm.BindMain();
                mapAnchor.EvaluateRoadPosition(transform.position, out _, out _, out _, out Vector3 mid, out Vector3 roadFwd);
                if (gm != null && gm.FreeRide && Vector3.Dot(roadFwd, transform.forward) < 0f) roadFwd = -roadFwd;
                float off = Vector3.SignedAngle(transform.forward, roadFwd, Vector3.up);
                mid -= transform.position; mid.y = 0f;
                if (Mathf.Abs(off) < 32f && mid.sqrMagnitude < 100f) yawTarget += Mathf.Clamp(off * Mathf.Deg2Rad * 1.5f, -0.28f, 0.28f);
            }
            _yawRate = Mathf.Lerp(_yawRate, yawTarget, 1f - Mathf.Exp(-9f * dt));
            transform.Rotate(0f, _yawRate * Mathf.Rad2Deg * dt, 0f, Space.World);

            // A city rider barely leans: a hint of the real angle, reached through a soft spring
            float leanTarget = -Mathf.Atan(CurrentSpeed * _yawRate / Gravity) * Mathf.Rad2Deg * 0.17f;
            _leanVel += ((leanTarget - LeanDeg) * 95f - _leanVel * 13f) * dt;
            LeanDeg = Mathf.Clamp(LeanDeg + _leanVel * dt, -MaxLean, MaxLean);

            // --- Movement ---
            Vector3 dir = transform.forward;
            float dist = CurrentSpeed * dt;
            if (ControlsEnabled && CurrentSpeed <= 0.001f && _brakeRamp > 0.95f) { dir = -dir; dist = 0.9f * dt; } // paddle backwards
            Move(dir, dist, dt);
            if (!IsCrashed) FollowGround(dt);
        }

        private void Move(Vector3 dir, float dist, float dt)
        {
            if (dist <= 0f) return;
            Vector3 p = transform.position;
            if (Physics.CapsuleCast(p + Vector3.up * 0.58f, p + Vector3.up * 1.35f, BodyRadius, dir, out RaycastHit hit, dist + 0.30f,
                    CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore)
                && hit.normal.y < 0.5f && Vector3.Dot(hit.normal, dir) < 0f)
            {
                Vector3 n = hit.normal; n.y = 0f; n.Normalize();
                float into = -Vector3.Dot(dir, n) * CurrentSpeed;
                if (into > CrashSpeed && _invuln <= 0f && !IsDismounted) { Crash(into, null, n); return; }
                if (into > 1.2f && _bumpCooldown <= 0f)
                {
                    _bumpCooldown = 0.35f;
                    CyclawAudio.Instance?.PlayThud(into / CrashSpeed);
                    _leanVel += 25f * Mathf.Sign(LeanDeg + 0.01f);
                }
                Vector3 slide = Vector3.ProjectOnPlane(dir, n); slide.y = 0f;
                float along = slide.magnitude;
                CurrentSpeed = Mathf.Min(CurrentSpeed, CurrentSpeed * along + 0.2f);
                if (along > 0.25f)
                {
                    float turn = Vector3.SignedAngle(dir, slide, Vector3.up);
                    transform.Rotate(0f, Mathf.Clamp(turn, -140f * dt, 140f * dt), 0f, Space.World);
                }
                float free = Mathf.Clamp(hit.distance - 0.28f, 0f, dist);
                transform.position = p + dir * free + slide * ((dist - free) * 0.9f) + n * 0.004f;
                return;
            }
            transform.position = p + dir * dist;
        }

        private static bool Ground(Vector3 p, out float y)
        {
            if (Physics.Raycast(p + Vector3.up * 1.1f, Vector3.down, out RaycastHit hit, 9f, CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                y = hit.point.y;
                return true;
            }
            y = p.y;
            return false;
        }

        private void FollowGround(float dt)
        {
            Vector3 p = transform.position, f = transform.forward * (Wheelbase * 0.5f);
            bool front = Ground(p + f, out float yf), rear = Ground(p - f, out float yr);
            if (!front) yf = yr;
            if (!rear) yr = yf;
            float ground = (yf + yr) * 0.5f;
            if (Mathf.Abs(yf - yr) < 0.6f)
                _groundPitch = Mathf.Lerp(_groundPitch, -Mathf.Atan2(yf - yr, Wheelbase) * Mathf.Rad2Deg, 1f - Mathf.Exp(-16f * dt));

            float gap = p.y - ground;
            if (gap > 0.03f && (front || rear))
            {
                _vy -= Gravity * 1.3f * dt;
                p.y += _vy * dt;
                if (p.y <= ground) { p.y = ground; Bump(-_vy); _vy = 0f; }
            }
            else
            {
                if (gap < -0.04f) Bump(-gap * 14f);
                _vy = 0f;
                p.y = Mathf.Lerp(p.y, ground, 1f - Mathf.Exp(-24f * dt));
            }
            transform.position = p;

            _pitchVel += (-_pitch * 160f - _pitchVel * 14f) * dt;
            _pitch = Mathf.Clamp(_pitch + _pitchVel * dt, -9f, 9f);
        }

        private void Bump(float strength)
        {
            if (strength < 0.5f || CurrentSpeed < 1f || _bumpCooldown > 0f) return;
            _bumpCooldown = 0.25f;
            _pitchVel -= Mathf.Min(strength, 3f) * 28f;
            CyclawAudio.Instance?.PlayThud(0.25f);
        }

        private void CheckActors()
        {
            Vector3 p = transform.position + transform.forward * 0.15f;
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.4f, p + Vector3.up * 1.4f, 0.36f, _hits,
                CyclawLayers.ActorMask | (1 << CyclawLayers.Prop), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = _hits[i];
                if (c.gameObject.layer == CyclawLayers.Prop) { KickProp(c.attachedRigidbody); continue; }

                var actor = c.GetComponentInParent<IRoadActor>();
                if (actor == null || _invuln > 0f) continue;
                Vector3 to = c.ClosestPoint(transform.position + Vector3.up * 0.6f) - transform.position; to.y = 0f;
                Vector3 dir = to.sqrMagnitude > 0.0004f ? to.normalized : transform.forward;
                float closing = Vector3.Dot(Velocity - actor.Velocity, dir);
                if (closing > 1.9f)
                {
                    actor.OnHitByPlayer(this);
                    Crash(closing, actor, -dir);
                    return;
                }
                if (Vector3.Dot(dir, transform.forward) > 0f) CurrentSpeed = Mathf.Min(CurrentSpeed, 0.4f);
                transform.position -= dir * (0.6f * Time.deltaTime);
            }
        }

        private void KickProp(Rigidbody rb)
        {
            if (rb == null || CurrentSpeed < 0.5f) return;
            Vector3 away = rb.worldCenterOfMass - transform.position; away.y = 0f;
            Vector3 want = transform.forward * (CurrentSpeed * 1.1f) + away.normalized * 1.2f + Vector3.up * (CurrentSpeed * 0.35f);
            if (Vector3.Dot(rb.linearVelocity, want.normalized) >= want.magnitude * 0.5f) return;
            rb.linearVelocity = want;
            rb.angularVelocity = Random.insideUnitSphere * (CurrentSpeed * 1.4f);
            CyclawAudio.Instance?.PlayThud(0.5f);
            CurrentSpeed *= 0.86f;
            _leanVel += Random.Range(-30f, 30f);
        }

        private void Crash(float impact, IRoadActor actor, Vector3 normal)
        {
            Vector3 push = actor != null ? actor.Velocity * 0.6f : Vector3.zero;
            Vector3 vel = Vector3.Reflect(Velocity, normal) * 0.25f + Velocity * 0.45f + push + Vector3.up * Mathf.Clamp(impact * 0.55f, 2.2f, 5f);
            Vector3 bikeVel = Velocity * 0.4f + push * 0.5f;
            IsCrashed = true;
            _crashTimer = 2.7f;
            CurrentSpeed = 0f;
            IsOneHandedActive = IsHandOut = IsBraking = false;
            if (riderVisual != null)
            {
                _ragdoll = riderVisual.SpawnCrash(vel, bikeVel, 6f);
                CrashFocus = _ragdoll != null ? _ragdoll.transform : null;
                riderVisual.SetBodyVisible(false);
            }
            CyclawAudio.Instance?.PlayCrash();
            OnCrashed?.Invoke(impact, actor);
        }

        private void DetectZigzag(float steer, float dt)
        {
            if (CurrentSpeed > 4.5f && Mathf.Abs(steer) > 0.5f)
            {
                float s = Mathf.Sign(steer);
                if (_lastSteerSign != 0f && s != _lastSteerSign)
                {
                    _zigzagCount++;
                    _zigzagTimer = 1.1f;
                    if (_zigzagCount >= 5) { _zigzagCount = 0; OnZigzagDetected?.Invoke(); }
                }
                _lastSteerSign = s;
            }
            if (_zigzagTimer > 0f && (_zigzagTimer -= dt) <= 0f) { _zigzagCount = 0; _lastSteerSign = 0f; }
        }

        private void TickTimers(float dt, float throttle)
        {
            if (_invuln > 0f) _invuln -= dt;
            if (_bumpCooldown > 0f) _bumpCooldown -= dt;
            if (_bellWindow > 0f && (_bellWindow -= dt) <= 0f) _bellCount = 0;

            if (_lookTimer > 0f)
            {
                _lookTimer -= dt;
                float n = 1f - Mathf.Clamp01(_lookTimer / LookSeconds);
                // Japanese school drill: right, left, then right again - slow enough to really see what is there
                _lookYaw = Mathf.SmoothDamp(_lookYaw, n < 0.34f ? 112f : n < 0.74f ? -112f : 80f, ref _lookVel, 0.24f, 420f, dt);
            }
            else _lookYaw = Mathf.SmoothDamp(_lookYaw, 0f, ref _lookVel, 0.22f, 420f, dt);
            if (_boost > 0f) _boost -= dt;

            CyclawAudio.Instance?.SetRideLoop(ControlsEnabled ? CurrentSpeed : 0f, throttle > 0.1f, IsDismounted);
        }

        public void ToggleDismount()
        {
            if (CurrentSpeed > 3.2f) return;
            IsDismounted = !IsDismounted;
            if (IsDismounted) CurrentSpeed = Mathf.Min(CurrentSpeed, WalkPushSpeed);
            CyclawAudio.Instance?.PlayClick();
        }

        public void TriggerSafetyLook()
        {
            if (_lookTimer > 0f) return;
            _lookTimer = LookSeconds;
            LastLookCheckTime = Time.time;
            OnSafetyLookPerformed?.Invoke();
        }

        public void RingBell()
        {
            CyclawAudio.Instance?.PlayBell();
            OnBellRung?.Invoke();
            _bellWindow = 2.4f;
            if (++_bellCount >= 4) { _bellCount = 0; OnBellAbused?.Invoke(); }
        }

        private float _lookVel, _boost;
        /// <summary>A snack from the convenience store: a little more power for a while.</summary>
        public void Snack(float seconds) => _boost = seconds;
        public float SnackLeft => Mathf.Max(0f, _boost);
    }
}
