using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Chase camera that stays out of walls, banks a little with the bike, peeks with the E-key look,
    /// follows the ragdoll after a fall, and frames the rider for the title, garage and result screens.
    /// </summary>
    public class CyclawCameraRig : MonoBehaviour
    {
        public BicycleController target;
        public Camera attachedCamera;

        private const float Distance = 4.5f, Height = 2.25f, BaseFov = 58f, FastFov = 69f;

        private GameState _mode = GameState.Title;
        private float _yaw, _roll, _shake, _shakeAmp, _shakeDur = 0.3f, _orbit, _dist = Distance;
        private Vector3 _focus;
        private Light _fill;

        public void SetMode(GameState s)
        {
            bool fromMenu = _mode == GameState.Title || _mode == GameState.Garage;
            _mode = s;
            if (_fill == null)
            {
                // Soft key light beside the lens so faces read in the menus, whatever the sun does
                _fill = new GameObject("PortraitLight").AddComponent<Light>();
                _fill.transform.SetParent(transform, false);
                _fill.transform.localPosition = new Vector3(-0.9f, 0.7f, 0.6f);
                _fill.type = LightType.Point; _fill.range = 7f; _fill.intensity = 5.5f; _fill.color = CyclawPalette.Hex("#FFE9D2"); _fill.shadows = LightShadows.None;
            }
            _fill.enabled = s == GameState.Title || s == GameState.Garage || s == GameState.StageClear;
            if (s == GameState.Playing && fromMenu) SnapBehind();
        }

        public void SnapBehind()
        {
            if (target == null) return;
            _yaw = target.transform.eulerAngles.y;
            _focus = target.transform.position;
            _dist = Distance;
            _roll = 0f;
        }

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
            switch (_mode)
            {
                case GameState.Title: Showcase(new Vector3(0.95f, 0.05f, 0f), 4.4f, 206f, 16f, 44f, dt); break;
                case GameState.Garage: Showcase(new Vector3(0.12f, 0f, 0f), 3.5f, 208f, 24f, 40f, dt); break;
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
            float peek = target.GetCameraLookPeekYaw();
            Quaternion rot = Quaternion.Euler(0f, _yaw + peek, 0f);
            float speed01 = Mathf.Clamp01(target.CurrentSpeed / 9f);

            Vector3 pivot = _focus + Vector3.up * 1.45f;
            float desiredDist = fallen ? 4.8f : Distance + speed01 * 0.45f;
            Vector3 offset = rot * new Vector3(0.0f, Height - 1.45f + (fallen ? 0.9f : 0f), -desiredDist);
            float clear = offset.magnitude;
            if (Physics.SphereCast(pivot, 0.22f, offset.normalized, out RaycastHit hit, clear, CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore))
                clear = Mathf.Max(0.9f, hit.distance);
            // Pull in fast, ease back out slowly
            _dist = clear < _dist ? Mathf.Lerp(_dist, clear, 1f - Mathf.Exp(-25f * dt)) : Mathf.Lerp(_dist, clear, 1f - Mathf.Exp(-3f * dt));
            Vector3 pos = pivot + offset.normalized * _dist;

            Vector3 look = fallen ? _focus + Vector3.up * 0.5f : _focus + Vector3.up * 1.30f + rot * Vector3.forward * 4.5f;
            _roll = Mathf.Lerp(_roll, fallen ? 0f : target.LeanDeg * 0.14f, 1f - Mathf.Exp(-6f * dt));
            Quaternion q = Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(0, 0, _roll);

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
