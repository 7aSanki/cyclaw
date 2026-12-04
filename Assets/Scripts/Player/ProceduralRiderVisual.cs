using UnityEngine;

namespace Cyclaw
{
    public struct RideAnimState
    {
        public float speed, steer, steerAngleDeg, leanDeg, lookYaw;
        public bool dismounted, oneHanded, braking, pedaling, blink;
        public HandSignal signal;
    }

    /// <summary>
    /// The bike rig (steering assembly, crank, wheels, lights – wired by the "Cyclaw/Polish Koganei Scene" editor step)
    /// plus the rider body, glued to saddle, pedals and grips with IK.
    /// </summary>
    public class ProceduralRiderVisual : MonoBehaviour
    {
        [Header("Bike rig")]
        public Transform bikeVisualRoot;
        public Transform frontWheel;
        public Transform backWheel;
        public Transform steerPivot;
        public Transform crankPivot;
        public Transform pedalL;
        public Transform pedalR;
        public Transform seatPoint;
        public Transform gripL;
        public Transform gripR;
        public Renderer frameRenderer;
        public float wheelRadius = 0.28f;

        [Header("Lights")]
        public Light headlightSpot;
        public Renderer headlightLensRenderer;

        private ChunkyCharacter _rider;
        private Quaternion _steerRest = Quaternion.identity;
        private float _crankAngle, _wobble, _mount, _bob, _stand, _reach;
        private bool _bodyVisible = true, _wasBlinking;

        // The bike from the scene (the first one) and whichever shop bike is being ridden
        private BikeRig _home, _rig;
        private int _bike = -1;

        private void Awake()
        {
            _home = gameObject.AddComponent<BikeRig>();
            _home.root = bikeVisualRoot; _home.frontWheel = frontWheel; _home.backWheel = backWheel; _home.steerPivot = steerPivot; _home.crankPivot = crankPivot;
            _home.pedalL = pedalL; _home.pedalR = pedalR; _home.seatPoint = seatPoint; _home.gripL = gripL; _home.gripR = gripR; _home.wheelRadius = wheelRadius;
            _home.headlightSpot = headlightSpot; _home.lens = headlightLensRenderer;
            if (steerPivot != null) _steerRest = steerPivot.localRotation;
            ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
        }

        /// <summary>Body, clothes and bike paint from the wardrobe. The rider type only changes the stats.</summary>
        public void ApplyCharacterAppearance(CharacterDef ch)
        {
            if (!Application.isPlaying) return;
            UseBike(CyclawBikes.Selected);
            CharacterLook look = CyclawWardrobe.Look();
            if (_rider == null) _rider = ChunkyCharacter.Create(bikeVisualRoot != null ? bikeVisualRoot.parent : transform, look, "Rider");
            else _rider.Recolour(look);
            int paint = CyclawWardrobe.BikePaint(_bike);
            if (_bike > 0) _rig.Paint(paint < 0 ? (Color?)null : CyclawPalette.Hex(CyclawWardrobe.Slots[(int)WardrobeSlot.Bike].colours[paint]));
            else if (frameRenderer != null)
            {
                Color c = CyclawWardrobe.Colour(WardrobeSlot.Bike);
                frameRenderer.sharedMaterial = CyclawPalette.GetLitMaterial("BikeFrame_" + ColorUtility.ToHtmlStringRGB(c), c, 0.72f, 0.1f);
            }
            Animate(default, 0.0001f);
        }

        /// <summary>Try or ride bike i; the rider sits on it at once.</summary>
        public void UseBike(int i)
        {
            if (i == _bike) return;
            bool lit = headlightSpot != null && headlightSpot.enabled;
            _bike = i;
            if (_rig != null && _rig != _home) { _rig.gameObject.SetActive(false); Destroy(_rig.gameObject); }
            _rig = _home;
            if (i > 0)
            {
                var prefab = Resources.Load<GameObject>("Cyclaw/Bikes/" + CyclawBikes.All[i].id);
                if (prefab != null) _rig = Instantiate(prefab, _home.root.parent).GetComponent<BikeRig>();
            }
            _home.root.gameObject.SetActive(_rig == _home);
            bikeVisualRoot = _rig.root; frontWheel = _rig.frontWheel; backWheel = _rig.backWheel; steerPivot = _rig.steerPivot; crankPivot = _rig.crankPivot;
            pedalL = _rig.pedalL; pedalR = _rig.pedalR; seatPoint = _rig.seatPoint; gripL = _rig.gripL; gripR = _rig.gripR; wheelRadius = _rig.wheelRadius;
            headlightSpot = _rig.headlightSpot; headlightLensRenderer = _rig.lens;
            _steerRest = steerPivot.localRotation;
            _stand = 0f;
            _reach = _rig == _home ? 0f : _rig.ExtraLean;
            SetHeadlight(lit);
        }

        public void Cheer(float seconds) { if (_rider != null) _rider.Happy(seconds); }

        public void SetHeadlight(bool on)
        {
            if (headlightSpot != null) headlightSpot.enabled = on;
            if (headlightLensRenderer != null)
                headlightLensRenderer.sharedMaterial = on
                    ? CyclawPalette.GetLitMaterial("HeadlightLensOn", CyclawPalette.HeadlightWarm, 0.8f, 0.1f, CyclawPalette.HeadlightWarm * 4f)
                    : CyclawPalette.GetLitMaterial("HeadlightLensOff", CyclawPalette.BikeChrome, 0.7f);
        }

        public void SetBodyVisible(bool v)
        {
            if (_bodyVisible == v) return;
            _bodyVisible = v;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = v;
            if (headlightSpot != null && !v) headlightSpot.enabled = false;
        }

        public void TriggerViolationWobble()
        {
            _wobble = 0.8f;
            if (_rider != null) _rider.Shock(1.2f);
        }

        /// <summary>Throws the rider as a ragdoll and the bike as a tumbling body. Returns the rider's chest.</summary>
        public Rigidbody SpawnCrash(Vector3 riderVel, Vector3 bikeVel, float life)
        {
            if (_rider == null) return null;
            Rigidbody chest = _rider.SpawnRagdoll(riderVel, null, life);

            Transform t = transform;
            var body = new GameObject("CrashedBike") { layer = CyclawLayers.Ragdoll };
            body.transform.SetPositionAndRotation(t.position, t.rotation);
            var model = Instantiate(bikeVisualRoot.gameObject, bikeVisualRoot.position, bikeVisualRoot.rotation, body.transform);
            model.transform.localScale = bikeVisualRoot.localScale;
            var box = body.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.5f, 0.05f);
            box.size = new Vector3(0.28f, 0.95f, 1.6f);
            var rb = body.AddComponent<Rigidbody>();
            rb.mass = 18f;
            rb.linearVelocity = bikeVel + Vector3.up * 1.6f;
            rb.angularVelocity = t.forward * 4f + t.up * Random.Range(-3f, 3f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Destroy(body, 2.75f);
            return chest;
        }

        public void UpdateAnimation(RideAnimState s, float dt)
        {
            if (_rider == null) return;
            if (s.blink || _wasBlinking)
            {
                bool vis = !s.blink || Mathf.Sin(Time.time * 26f) > -0.35f;
                foreach (var r in _rider.GetComponentsInChildren<Renderer>()) r.enabled = vis;
            }
            _wasBlinking = s.blink;
            Animate(s, dt);
        }

        private void Animate(RideAnimState s, float dt)
        {
            if (_rider == null || seatPoint == null) return;
            float spin = s.speed / Mathf.Max(0.1f, wheelRadius) * Mathf.Rad2Deg * dt;
            if (steerPivot != null) steerPivot.localRotation = _steerRest * Quaternion.Euler(0, s.steerAngleDeg, 0);
            if (frontWheel != null) frontWheel.Rotate(steerPivot.right, spin, Space.World);
            if (backWheel != null) backWheel.Rotate(bikeVisualRoot.parent.right, spin, Space.World);

            if (_wobble > 0f) _wobble = Mathf.Max(0f, _wobble - dt);
            if (s.pedaling && s.speed > 0.15f) _crankAngle += Mathf.Max(90f * dt, spin / 2.6f);
            crankPivot.localRotation = Quaternion.Euler(_crankAngle, 0, 0);
            pedalL.rotation = crankPivot.parent.rotation;
            pedalR.rotation = crankPivot.parent.rotation;

            // The kickstand folds away while riding
            if (_rig != null && _rig.kickstand != null)
            {
                _stand = Mathf.MoveTowards(_stand, 1f, dt * 3f);
                _rig.kickstand.localRotation = Quaternion.Euler(Mathf.SmoothStep(0f, _rig.standFold, _stand), 0, 0);
            }
            _mount = Mathf.MoveTowards(_mount, s.dismounted ? 1f : 0f, dt * 4f);
            Transform rt = _rider.transform;
            if (_mount > 0.5f)
            {
                rt.localPosition = new Vector3(-Mathf.Lerp(0.1f, 0.52f, (_mount - 0.5f) * 2f), 0f, -0.02f);
                _rider.PoseWalk(s.speed, dt, true, gripL.position, gripR.position - transform.right * 0.28f);
                _rider.LookYaw(Mathf.Clamp(s.lookYaw, -78f, 78f));
                if (s.oneHanded) _rider.PoseArmLocal(1, _rider.ShoulderLocal(1) + new Vector3(0.10f, 0.62f, 0.06f), Vector3.right);
                return;
            }
            rt.localPosition = new Vector3(0, _mount * 0.5f, 0);

            bool stopped = s.speed < 0.25f && !s.pedaling;
            _bob = Mathf.Lerp(_bob, s.pedaling ? Mathf.Sin(_crankAngle * 2f * Mathf.Deg2Rad) * 0.012f : 0f, 0.3f);
            float effort = s.pedaling ? Mathf.Clamp01(1f - s.speed / 6f) : 0f;
            float lean = (s.braking ? 12f : Mathf.Lerp(17f, 27f, Mathf.Clamp01(s.speed / 8f))) + effort * 7f;
            if (_rig != null && _rig != _home) lean = Mathf.Max(lean, 14f) + _reach;
            float roll = -s.leanDeg * 0.35f + Mathf.Sin(_wobble * 26f) * 15f * _wobble
                         + (s.pedaling ? Mathf.Sin(_crankAngle * Mathf.Deg2Rad) * 3.5f * (0.4f + effort) : 0f);
            _rider.PoseRide(seatPoint.position, pedalL.position, pedalR.position, gripL.position, gripR.position, lean, roll, Mathf.Clamp(s.lookYaw, -78f, 78f), _bob, stopped);

            if (!s.oneHanded) return;
            Vector3 sh = _rider.ShoulderLocal(s.signal == HandSignal.Left ? -1 : 1);
            if (s.signal == HandSignal.Left) _rider.PoseArmLocal(-1, sh + new Vector3(-0.6f, 0.02f, 0.02f), Vector3.down);
            else if (s.signal == HandSignal.Right) _rider.PoseArmLocal(1, sh + new Vector3(0.6f, 0.02f, 0.02f), Vector3.down);
            else if (s.signal == HandSignal.Raise) _rider.PoseArmLocal(1, sh + new Vector3(0.10f, 0.62f, 0.06f), Vector3.right);
            else _rider.PoseArmLocal(1, sh + new Vector3(0.42f, -0.42f, 0.02f), Vector3.back);
        }
    }
}
