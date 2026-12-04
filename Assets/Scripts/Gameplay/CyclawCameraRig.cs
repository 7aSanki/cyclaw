using UnityEngine;
using UnityEngine.InputSystem;

namespace Cyclaw
{
    /// <summary>
    /// Chase camera that stays out of walls and always level. The mouse turns it freely round the rider and it stays where it was pointed;
    /// the E-key look only turns the rider's head. [C] or the middle button goes back behind the rider. It
    /// follows the ragdoll after a fall, and frames the rider for the title, garage and result screens.
    /// </summary>
    public class CyclawCameraRig : MonoBehaviour
    {
        public BicycleController target;
        public Camera attachedCamera;

        private const float Distance = 4.5f, Height = 2.25f, BaseFov = 58f, FastFov = 69f;

        private GameState _mode = GameState.Title;
        private float _yaw, _shake, _shakeAmp, _shakeDur = 0.3f, _orbit, _dist = Distance;
        private Vector3 _focus;
        // Where the mouse points, relative to the direction of travel
        private float _turn, _tilt, _turnTo, _tiltTo;
        private bool _home, _grabbed;
        private int _skip;
        private Light _fill;

        public void SetMode(GameState s)
        {
            bool fromMenu = _mode == GameState.Title || _mode == GameState.Garage || _mode == GameState.Shop;
            _mode = s;
            if (_fill == null)
            {
                // Soft key light beside the lens so faces read in the menus, whatever the sun does
                _fill = new GameObject("PortraitLight").AddComponent<Light>();
                _fill.transform.SetParent(transform, false);
                _fill.transform.localPosition = new Vector3(-0.9f, 0.7f, 0.6f);
                _fill.type = LightType.Point; _fill.range = 7f; _fill.intensity = 5.5f; _fill.color = CyclawPalette.Hex("#FFE9D2"); _fill.shadows = LightShadows.None;
            }
            _fill.enabled = s == GameState.Title || s == GameState.Garage || s == GameState.Shop || s == GameState.StageClear;
            if (s == GameState.Playing && fromMenu) SnapBehind();
        }

        public void SnapBehind()
        {
            if (target == null) return;
            _yaw = target.transform.eulerAngles.y;
            _focus = target.transform.position;
            _dist = Distance;
            _turn = _tilt = _turnTo = _tiltTo = 0f;
            _home = false;
        }

        private void Mouse()
        {
            bool ride = _mode == GameState.Playing && Time.timeScale > 0f && Application.isFocused && !target.DebugDriven;
            if (ride != _grabbed)
            {
                _grabbed = ride;
                Cursor.lockState = ride ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !ride;
                _skip = 3; // the jump to the middle of the window is not a movement
            }
            var m = UnityEngine.InputSystem.Mouse.current;
            if (!ride || m == null) return;
            if (_skip > 0) { _skip--; return; }
            Point(m.delta.ReadValue());
            if (m.middleButton.wasPressedThisFrame || Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame) _home = true;
        }

        /// <summary>Turns the camera by this many pixels of mouse movement.</summary>
        public void Point(Vector2 pixels)
        {
            if (pixels.sqrMagnitude < 0.01f) return;
            float k = Mathf.Lerp(0.03f, 0.22f, CyclawSettings.MouseSpeed);
            _turnTo += Mathf.Clamp(pixels.x, -400f, 400f) * k;
            _tiltTo = Mathf.Clamp(_tiltTo - Mathf.Clamp(pixels.y, -300f, 300f) * k * 0.8f, -16f, 48f);
            _home = false;
        }

        private void OnDisable() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; _grabbed = false; }

        public void TriggerShake(float duration = 0.3f, float amplitude = 0.2f)
        {
            if (!CyclawSettings.CameraShake) return;
            _shake = _shakeDur = duration;
            _shakeAmp = amplitude;
        }

        private void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.unscaledDeltaTime;
            Mouse();
            switch (_mode)
            {
                case GameState.Title: Showcase(new Vector3(0.95f, 0.05f, 0f), 4.4f, 206f, 16f, 44f, dt); break;
                case GameState.Garage: Showcase(new Vector3(0.12f, 0f, 0f), 3.5f, 208f, 24f, 40f, dt); break;
                case GameState.Shop: Showcase(new Vector3(0.15f, 0f, 0f), 4.0f, 232f, 20f, 40f, dt); break;
                case GameState.StageClear: Showcase(new Vector3(1.75f, 0.1f, 0f), 4.6f, 205f, 14f, 46f, dt); break;
                case GameState.Paused: break;
                default: Chase(Mathf.Max(Time.deltaTime, 0.0001f)); break;
            }
        }

        // Orbits the front three-quarter view. "shift" moves the rider sideways in frame so menus have room.
        private void Showcase(Vector3 shift, float dist, float yawOffset, float swing, float fov, float dt)
        {
            _orbit += dt;
            Vector3 pivot = target.transform.position + Vector3.up * 1.02f;
            Quaternion rot = Quaternion.Euler(9f, target.transform.eulerAngles.y + yawOffset + Mathf.Sin(_orbit * 0.35f) * swing, 0f);
            Vector3 pos = pivot - rot * Vector3.forward * dist;
            if (Physics.SphereCast(pivot, 0.2f, (pos - pivot).normalized, out RaycastHit h, dist, CyclawLayers.WorldMask)) pos = pivot + (pos - pivot).normalized * h.distance;
            pos -= rot * Vector3.right * shift.x - Vector3.up * shift.y;
            // Locked to a moving rider; only the first frames after a cut are eased
            bool moving = _mode == GameState.Title;
            float k = moving || (transform.position - pos).sqrMagnitude > 100f ? 1f : 1f - Mathf.Exp(-4f * dt);
            transform.position = Vector3.Lerp(transform.position, pos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, k);
            if (attachedCamera != null) attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, fov, 1f - Mathf.Exp(-4f * dt));
        }

        private void Chase(float dt)
        {
            bool fallen = target.IsCrashed && target.CrashFocus != null;
            Vector3 want = fallen ? target.CrashFocus.position - Vector3.up * 0.5f : target.transform.position;
            _focus = (want - _focus).sqrMagnitude > 400f ? want : Vector3.Lerp(_focus, want, 1f - Mathf.Exp(-(fallen ? 7f : 22f) * dt));

            if (!fallen) _yaw = Mathf.LerpAngle(_yaw, target.transform.eulerAngles.y, 1f - Mathf.Exp(-5.5f * dt));
            if (_home)
            {
                _turnTo = Mathf.Lerp(_turnTo, Mathf.Round(_turnTo / 360f) * 360f, 1f - Mathf.Exp(-9f * dt)); _tiltTo = Mathf.Lerp(_tiltTo, 0f, 1f - Mathf.Exp(-9f * dt));
                if (Mathf.Abs(Mathf.DeltaAngle(_turnTo, 0f)) < 0.2f) { _turnTo = _turn = _tiltTo = 0f; _home = false; }
            }
            float soft = 1f - Mathf.Exp(-26f * dt);
            _turn = Mathf.Lerp(_turn, _turnTo, soft); _tilt = Mathf.Lerp(_tilt, _tiltTo, soft);
            Quaternion rot = Quaternion.Euler(0f, _yaw + _turn, 0f), pitch = Quaternion.AngleAxis(_tilt, rot * Vector3.right);
            float speed01 = Mathf.Clamp01(target.CurrentSpeed / 9f);

            Vector3 pivot = _focus + Vector3.up * 1.45f;
            float desiredDist = fallen ? 4.8f : Distance + speed01 * 0.45f;
            Vector3 offset = pitch * (rot * new Vector3(0.0f, Height - 1.45f + (fallen ? 0.9f : 0f), -desiredDist));
            float clear = offset.magnitude;
            if (Physics.SphereCast(pivot, 0.22f, offset.normalized, out RaycastHit hit, clear, CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore))
                clear = Mathf.Max(0.9f, hit.distance);
            // Pull in fast, ease back out slowly
            _dist = clear < _dist ? Mathf.Lerp(_dist, clear, 1f - Mathf.Exp(-25f * dt)) : Mathf.Lerp(_dist, clear, 1f - Mathf.Exp(-3f * dt));
            Vector3 pos = pivot + offset.normalized * _dist;

            Vector3 look = fallen ? _focus + Vector3.up * 0.5f : pivot + pitch * (Vector3.down * 0.15f + rot * Vector3.forward * 4.5f);
            Quaternion q = Quaternion.LookRotation(look - pos, Vector3.up);

            if (_shake > 0f)
            {
                _shake -= dt;
                float a = _shakeAmp * Mathf.Clamp01(_shake / _shakeDur);
                float t = Time.unscaledTime * 31f;
                pos += q * new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, 0f) * (a * 2f);
            }
            transform.SetPositionAndRotation(pos, q);
            if (attachedCamera != null)
                attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, Mathf.Lerp(BaseFov, FastFov, speed01 * speed01), 1f - Mathf.Exp(-4f * dt));
        }
    }
}
