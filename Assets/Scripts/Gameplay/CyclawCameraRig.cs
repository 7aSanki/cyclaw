using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Smooth third-person bicycle chase camera with speed FOV kick, E-key left/right peek,
    /// violation shake, and scenic Koganei orbit camera during Title & Garage screens.
    /// </summary>
    public class CyclawCameraRig : MonoBehaviour
    {
        public BicycleController target;
        public Camera attachedCamera;

        [Header("Follow Settings")]
        public float followDistance = 4.6f;
        public float followHeight = 2.35f;
        public float lookAheadHeight = 1.35f;
        public float posSmooth = 7.5f;
        public float rotSmooth = 9.0f;
        public float baseFov = 60f;
        public float maxFov = 70f;

        private float _shakeTimer;
        private float _shakeAmp;
        private float _orbitAngle = 28f;
        private bool _showcaseMode = true;

        public void SetShowcaseMode(bool showcase)
        {
            _showcaseMode = showcase;
        }

        public void TriggerShake(float duration = 0.28f, float amplitude = 0.22f)
        {
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeAmp = Mathf.Max(_shakeAmp, amplitude);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.unscaledDeltaTime;

            if (_showcaseMode)
            {
                _orbitAngle += dt * 16f;
                Vector3 pivot = target.transform.position + Vector3.up * 1.15f;
                Quaternion rot = Quaternion.Euler(14f, target.transform.eulerAngles.y + 150f + Mathf.Sin(_orbitAngle * Mathf.Deg2Rad) * 28f, 0f);
                Vector3 desiredPos = pivot + rot * new Vector3(0f, 0f, -3.5f);
                transform.position = Vector3.Lerp(transform.position, desiredPos, dt * 5f);
                transform.LookAt(pivot + Vector3.up * 0.1f);
                if (attachedCamera != null)
                    attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, 52f, dt * 5f);
                return;
            }

            float peekYaw = target.GetCameraLookPeekYaw();
            Quaternion yawRot = Quaternion.Euler(0f, target.transform.eulerAngles.y + peekYaw, 0f);
            Vector3 desired = target.transform.position
                              + yawRot * new Vector3(0f, 0f, -followDistance)
                              + Vector3.up * followHeight;

            transform.position = Vector3.Lerp(transform.position, desired, Time.deltaTime * posSmooth);

            Vector3 lookTarget = target.transform.position
                                 + Vector3.up * lookAheadHeight
                                 + yawRot * Vector3.forward * 4.5f;
            Quaternion targetRot = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * rotSmooth);

            if (_shakeTimer > 0f)
            {
                _shakeTimer -= dt;
                Vector3 offset = Random.insideUnitSphere * (_shakeAmp * (_shakeTimer / 0.28f));
                transform.position += offset;
            }

            if (attachedCamera != null)
            {
                float targetFov = Mathf.Lerp(baseFov, maxFov, Mathf.Clamp01(target.CurrentSpeed / 12f));
                attachedCamera.fieldOfView = Mathf.Lerp(attachedCamera.fieldOfView, targetFov, Time.deltaTime * 6f);
            }
        }
    }
}
