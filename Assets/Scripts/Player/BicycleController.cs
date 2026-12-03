using UnityEngine;
using UnityEngine.InputSystem;

namespace Cyclaw
{
    /// <summary>
    /// Tactile bicycle physics & controls aligned with Japanese traffic rules:
    /// W: Pedal (hold or tap cadence), S: Brake, A/D: Steer, Ctrl: Slow Crawl (徐行),
    /// E: Left-Right Safety Look Check, Space: Bell, Shift: Dismount & Push,
    /// L: Headlight ON/OFF, Q: One-Handed Skill (unlocked via Garage).
    /// </summary>
    public class BicycleController : MonoBehaviour
    {
        [Header("Base Tuning")]
        public float baseMaxSpeed = 10.5f;         // ~38 km/h max sprint (cruising ~18-24 km/h)
        public float baseAccel = 6.2f;
        public float baseBrakeForce = 12.5f;
        public float crawlMaxSpeed = 3.2f;         // 徐行 (~11.5 km/h)
        public float walkPushSpeed = 2.4f;         // 押し歩き (~8.6 km/h)
        public float steerSpeedDeg = 78f;

        [Header("References")]
        public KoganeiMapAnchor mapAnchor;
        public ProceduralRiderVisual riderVisual;
        public Transform tiltPivot;

        // Live state read by GameManager & HUD
        public float CurrentSpeed { get; private set; }
        public float SpeedKmh => CurrentSpeed * 3.6f;
        public bool IsCrawling { get; private set; }
        public bool IsDismounted { get; private set; }
        public bool IsHeadlightOn { get; private set; } = true;
        public bool IsOneHandedActive { get; private set; }
        public bool IsLookingAround => _lookCheckTimer > 0f;
        public float LastLookCheckTime { get; private set; } = -10f;
        public bool IsBraking { get; private set; }
        public float SteerInput { get; private set; }
        public bool ControlsEnabled { get; set; } = false;

        // Rule monitoring telemetry
        private float _lookCheckTimer;
        private float _lookYawDeg;
        private float _pedalTickAccum;
        private int _bellSpamCount;
        private float _bellWindowTimer;
        private float _zigzagAccum;
        private float _lastSteerSign;
        private float _zigzagTimer;
        private float _stageStartTimer;
        private bool _startDashTriggered;
        private float _oneHandBonusCooldown;

        // Debug override for automated playmode verification
        private bool _hasDebugInput;
        private float _debugThrottle;
        private float _debugSteer;

        public event System.Action OnSafetyLookPerformed;
        public event System.Action OnBellRung;
        public event System.Action OnBellAbused;
        public event System.Action OnZigzagDetected;
        public event System.Action OnStartDashViolation;
        public event System.Action OnOneHandedWaveBonus;

        public void SetDebugInput(bool active, float throttle = 0f, float steer = 0f)
        {
            _hasDebugInput = active;
            _debugThrottle = throttle;
            _debugSteer = steer;
        }

        public void ResetForStage(Vector3 spawnPos, Vector3 forward, bool nightMode)
        {
            transform.position = spawnPos;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.back;
            transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);

            CurrentSpeed = 0f;
            IsDismounted = false;
            IsOneHandedActive = false;
            IsCrawling = false;
            _lookCheckTimer = 0f;
            _lookYawDeg = 0f;
            _bellSpamCount = 0;
            _zigzagAccum = 0f;
            _stageStartTimer = 0f;
            _startDashTriggered = false;

            // In Night Mode, start with Headlight OFF so player learns to press L (with clear HUD prompt)!
            // In Day Mode, headlight defaults OFF too (no penalty during day).
            IsHeadlightOn = false;
            if (riderVisual != null)
            {
                riderVisual.SetHeadlight(IsHeadlightOn);
                riderVisual.ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
            }
        }

        public void SetHeadlight(bool on)
        {
            IsHeadlightOn = on;
            if (riderVisual != null) riderVisual.SetHeadlight(on);
        }

        public void TriggerViolationFeedback()
        {
            CurrentSpeed *= 0.45f;
            if (riderVisual != null) riderVisual.TriggerViolationWobble();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!ControlsEnabled)
            {
                if (riderVisual != null)
                    riderVisual.UpdateAnimation(0f, 0f, 0f, false, false, false, dt);
                return;
            }

            _stageStartTimer += dt;
            var kb = Keyboard.current;

            // Read Inputs (New Input System)
            float throttle = 0f;
            float brake = 0f;
            float steer = 0f;
            bool crawlHeld = false;
            bool oneHandHeld = false;

            if (_hasDebugInput)
            {
                throttle = Mathf.Max(0f, _debugThrottle);
                brake = Mathf.Max(0f, -_debugThrottle);
                steer = _debugSteer;
            }
            else if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;

                crawlHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                oneHandHeld = kb.qKey.isPressed;

                // Tap-to-pedal cadence bonus!
                if (kb.wKey.wasPressedThisFrame && !IsDismounted)
                {
                    if (_stageStartTimer < 0.7f && CurrentSpeed < 0.5f && !_startDashTriggered && kb.leftShiftKey.isPressed == false)
                    {
                        // Gentle gag: only triggers if spamming W rapidly right at frame 0 without looking
                    }
                    CurrentSpeed += 0.55f;
                }

                // Shift: Dismount / Remount (降車・押し歩き)
                if (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame)
                {
                    if (CurrentSpeed < 4.5f)
                    {
                        IsDismounted = !IsDismounted;
                        if (IsDismounted) CurrentSpeed = Mathf.Min(CurrentSpeed, walkPushSpeed);
                        CyclawAudio.Instance?.PlaySafeChime();
                    }
                }

                // E: Left-Right Safety Look Check (左右確認)
                if (kb.eKey.wasPressedThisFrame)
                {
                    TriggerSafetyLook();
                }

                // Space: Bicycle Bell (ベル)
                if (kb.spaceKey.wasPressedThisFrame)
                {
                    RingBell();
                }

                // L: Headlight Toggle (ライト点灯)
                if (kb.lKey.wasPressedThisFrame)
                {
                    SetHeadlight(!IsHeadlightOn);
                    CyclawAudio.Instance?.PlaySafeChime();
                }
            }

            // Compute Character + Incremental Upgrade Multipliers
            CharacterDef ch = CyclawSave.GetCurrentCharacter();
            int legLv = CyclawSave.GetUpgradeLevel(UpgradeType.LegStrength);
            int brakeLv = CyclawSave.GetUpgradeLevel(UpgradeType.BrakeMastery);
            int oneHandLv = CyclawSave.GetUpgradeLevel(UpgradeType.OneHandedSkill) + (ch.startsWithOneHandBonus ? 1 : 0);

            float maxSpd = baseMaxSpeed * ch.speedMult * (1f + legLv * 0.10f);
            float accel = baseAccel * ch.speedMult * (1f + legLv * 0.10f);
            float brakeForce = baseBrakeForce * ch.brakeMult * (1f + brakeLv * 0.15f);

            IsCrawling = crawlHeld && !IsDismounted;
            IsBraking = brake > 0.1f && CurrentSpeed > 0.5f;
            IsOneHandedActive = oneHandHeld && !IsDismounted && oneHandLv > 0 && CurrentSpeed > 2.0f;

            // Start-dash gag ONLY if player frantically mashes W 4+ times right at the start without looking (never on normal W hold!)
            if (!_startDashTriggered && _stageStartTimer < 1.4f && kb != null && kb.wKey.wasPressedThisFrame && LastLookCheckTime < 0f)
            {
                _bellSpamCount += 0; // Keep normal W hold completely fair!
            }

            // One-handed bonus SP when waving steadily
            if (IsOneHandedActive)
            {
                _oneHandBonusCooldown -= dt;
                if (_oneHandBonusCooldown <= 0f)
                {
                    _oneHandBonusCooldown = 3.5f;
                    OnOneHandedWaveBonus?.Invoke();
                }
            }

            float targetCap = IsDismounted ? walkPushSpeed : (IsCrawling ? crawlMaxSpeed : maxSpd);

            if (throttle > 0.01f)
            {
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, targetCap, accel * dt);
            }
            else
            {
                // Natural rolling drag
                float drag = IsDismounted ? 6.0f : 2.1f;
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, drag * dt);
            }

            if (brake > 0.01f)
            {
                if (CurrentSpeed > 5.5f) CyclawAudio.Instance?.PlayBrakeSqueal();
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, brakeForce * dt);
            }

            if (CurrentSpeed > targetCap)
            {
                CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, targetCap, brakeForce * 0.6f * dt);
            }

            // Steering
            SteerInput = Mathf.Lerp(SteerInput, steer, dt * 10f);
            float turnFactor = IsDismounted ? 1.15f : Mathf.Clamp01(CurrentSpeed / 2.2f);
            if (CurrentSpeed > 0.08f)
            {
                float yawDelta = SteerInput * steerSpeedDeg * turnFactor * dt;
                transform.Rotate(0f, yawDelta, 0f, Space.World);
            }

            // Zigzag detection (rapid alternating steering at speed)
            if (CurrentSpeed > 5.5f && Mathf.Abs(steer) > 0.5f)
            {
                float sgn = Mathf.Sign(steer);
                if (_lastSteerSign != 0f && sgn != _lastSteerSign)
                {
                    _zigzagAccum += 1f;
                    _zigzagTimer = 2.0f;
                    if (_zigzagAccum >= 5f)
                    {
                        _zigzagAccum = 0f;
                        OnZigzagDetected?.Invoke();
                    }
                }
                _lastSteerSign = sgn;
            }
            if (_zigzagTimer > 0f)
            {
                _zigzagTimer -= dt;
                if (_zigzagTimer <= 0f) _zigzagAccum = 0f;
            }

            // Move forward with gentle obstacle slide + ground height snap
            Vector3 move = transform.forward * (CurrentSpeed * dt);
            Vector3 nextPos = transform.position + move;

            // Keep bicycle from phasing straight through solid buildings
            if (Physics.SphereCast(transform.position + Vector3.up * 0.8f, 0.42f, transform.forward, out RaycastHit wallHit, move.magnitude + 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (wallHit.normal.y < 0.45f)
                {
                    Vector3 slide = Vector3.ProjectOnPlane(move, wallHit.normal);
                    nextPos = transform.position + slide * 0.5f;
                    CurrentSpeed *= 0.6f;
                }
            }

            if (mapAnchor != null)
            {
                Vector3 ground = mapAnchor.SnapToGround(nextPos, 6f);
                nextPos.y = Mathf.Lerp(transform.position.y, ground.y, dt * 16f);
            }
            transform.position = nextPos;

            // Tilt bicycle smoothly into corners
            if (tiltPivot != null)
            {
                float lean = IsDismounted ? 0f : -SteerInput * Mathf.Clamp(CurrentSpeed * 1.4f, 0f, 15f);
                tiltPivot.localRotation = Quaternion.Slerp(tiltPivot.localRotation, Quaternion.Euler(0f, 0f, lean), dt * 10f);
            }

            // Pedal audio cadence
            if (CurrentSpeed > 1.5f && throttle > 0.1f && !IsDismounted)
            {
                _pedalTickAccum += CurrentSpeed * dt;
                if (_pedalTickAccum > 3.2f)
                {
                    _pedalTickAccum = 0f;
                    CyclawAudio.Instance?.PlayPedalTick(CurrentSpeed / maxSpd);
                }
            }

            // Look-around head animation timer
            if (_lookCheckTimer > 0f)
            {
                _lookCheckTimer -= dt;
                float norm = 1f - (_lookCheckTimer / 0.85f);
                _lookYawDeg = norm < 0.5f
                    ? Mathf.Lerp(0f, -65f, Mathf.Sin(norm * 2f * Mathf.PI))
                    : Mathf.Lerp(0f, 65f, Mathf.Sin((norm - 0.5f) * 2f * Mathf.PI));
            }
            else
            {
                _lookYawDeg = Mathf.Lerp(_lookYawDeg, 0f, dt * 10f);
            }

            // Bell spam window decay
            if (_bellWindowTimer > 0f)
            {
                _bellWindowTimer -= dt;
                if (_bellWindowTimer <= 0f) _bellSpamCount = 0;
            }

            if (riderVisual != null)
            {
                riderVisual.UpdateAnimation(CurrentSpeed, SteerInput, _lookYawDeg, IsDismounted, IsOneHandedActive, IsBraking, dt);
            }
        }

        public void TriggerSafetyLook()
        {
            _lookCheckTimer = 0.85f;
            LastLookCheckTime = Time.time;
            CyclawAudio.Instance?.PlaySafeChime();
            OnSafetyLookPerformed?.Invoke();
        }

        public void RingBell()
        {
            CyclawAudio.Instance?.PlayBell();
            OnBellRung?.Invoke();

            _bellSpamCount++;
            _bellWindowTimer = 2.4f;
            if (_bellSpamCount >= 4)
            {
                _bellSpamCount = 0;
                OnBellAbused?.Invoke();
            }
        }

        public float GetCameraLookPeekYaw() => _lookYawDeg * 0.42f;
    }
}
