using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Builds a charming Human Fall Flat-style chunky stylized rider on top of the imported
    /// Bicycle_Clean.fbx model, applies crisp palette materials to the bike, and animates
    /// pedaling, steering lean, E-key head-checks, Q-key one-handed waves, and Shift dismount.
    /// </summary>
    public class ProceduralRiderVisual : MonoBehaviour
    {
        [Header("Auto-wired References")]
        public Transform bikeVisualRoot;
        public Transform frontWheel;
        public Transform backWheel;
        public Transform headlightMount;
        public Light headlightSpot;
        public Renderer headlightLensRenderer;

        [SerializeField] private Transform _riderRoot;
        [SerializeField] private Transform _torsoPivot;
        [SerializeField] private Transform _headPivot;
        [SerializeField] private Transform _leftArmPivot;
        [SerializeField] private Transform _rightArmPivot;
        [SerializeField] private Transform _leftLegPivot;
        [SerializeField] private Transform _rightLegPivot;

        [SerializeField] private Renderer _jacketRenderer;
        [SerializeField] private Renderer _helmetRenderer;
        [SerializeField] private Renderer _scarfRenderer;
        [SerializeField] private Renderer _bikeFrameRenderer;

        private float _pedalPhase;
        private float _wobbleTimer;

        private void Awake()
        {
            if (bikeVisualRoot != null && (_riderRoot == null || _torsoPivot == null))
            {
                InitializeVisuals(bikeVisualRoot);
            }
            else if (bikeVisualRoot != null)
            {
                // Ensure clean URP materials on runtime startup
                StyleImportedBicycle(bikeVisualRoot);
                if (frontWheel == null || backWheel == null) FindWheelTransforms(bikeVisualRoot);
                ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
            }
        }

        public void InitializeVisuals(Transform bikeModelRoot)
        {
            bikeVisualRoot = bikeModelRoot;
            if (bikeVisualRoot != null)
            {
                StyleImportedBicycle(bikeVisualRoot);
                FindWheelTransforms(bikeVisualRoot);
                if (headlightSpot == null) CreateHeadlightAndTailLight(bikeVisualRoot);
            }

            Transform riderParent = (bikeVisualRoot != null && bikeVisualRoot.parent != null) ? bikeVisualRoot.parent : transform;
            Transform existing = riderParent.Find("HumanFallFlatRider");
            if (existing != null) SafeDestroy(existing.gameObject);

            BuildHumanFallFlatRider();
            ApplyCharacterAppearance(CyclawSave.GetCurrentCharacter());
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void StyleImportedBicycle(Transform root)
        {
            Material matFrame = CyclawPalette.GetLitMaterial("BikeFrame", CyclawPalette.BikeFrameBlue, 0.65f, 0.35f);
            Material matTire = CyclawPalette.GetLitMaterial("BikeTire", CyclawPalette.BikeTireRubber, 0.15f, 0.0f);
            Material matChrome = CyclawPalette.GetLitMaterial("BikeChrome", CyclawPalette.BikeChrome, 0.85f, 0.8f);
            Material matSaddle = CyclawPalette.GetLitMaterial("BikeSaddle", CyclawPalette.BikeSaddleLeather, 0.3f, 0.0f);

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("headlight") || n.Contains("taillight")) continue;

                if (n.Contains("wheel"))
                {
                    r.sharedMaterial = matTire;
                }
                else if (n.Contains("object003"))
                {
                    r.sharedMaterial = matSaddle;
                }
                else if (n.Contains("object001") || n.Contains("polysurface9"))
                {
                    r.sharedMaterial = matFrame;
                    _bikeFrameRenderer = r;
                }
                else
                {
                    r.sharedMaterial = matChrome;
                }
            }
        }

        private void FindWheelTransforms(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("wheel_front")) frontWheel = t;
                else if (n.Contains("wheel_back")) backWheel = t;
            }
        }

        private void CreateHeadlightAndTailLight(Transform bikeRoot)
        {
            // Attach lights to tiltPivot (bikeRoot.parent) so they ALWAYS point straight +Z forward!
            Transform lightParent = bikeRoot.parent != null ? bikeRoot.parent : transform;

            var lampObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lampObj.name = "BikeHeadlight";
            SafeDestroy(lampObj.GetComponent<Collider>());
            lampObj.transform.SetParent(lightParent, false);
            lampObj.transform.localPosition = new Vector3(0f, 0.68f, 0.36f);
            lampObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lampObj.transform.localScale = new Vector3(0.08f, 0.05f, 0.08f);
            headlightLensRenderer = lampObj.GetComponent<Renderer>();
            headlightLensRenderer.sharedMaterial = CyclawPalette.GetLitMaterial("HeadlightLensOn", CyclawPalette.HeadlightWarm, 0.8f, 0.1f, CyclawPalette.HeadlightWarm * 2.2f);
            headlightMount = lampObj.transform;

            var spotGo = new GameObject("HeadlightSpot");
            spotGo.transform.SetParent(lightParent, false);
            spotGo.transform.localPosition = new Vector3(0f, 0.70f, 0.42f);
            spotGo.transform.localRotation = Quaternion.Euler(11f, 0f, 0f);
            headlightSpot = spotGo.AddComponent<Light>();
            headlightSpot.type = LightType.Spot;
            headlightSpot.color = CyclawPalette.HeadlightWarm;
            headlightSpot.intensity = 34f;
            headlightSpot.range = 48f;
            headlightSpot.spotAngle = 64f;
            headlightSpot.innerSpotAngle = 32f;
            headlightSpot.shadows = LightShadows.None;

            var tail = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tail.name = "BikeTailLight";
            SafeDestroy(tail.GetComponent<Collider>());
            tail.transform.SetParent(lightParent, false);
            tail.transform.localPosition = new Vector3(0f, 0.64f, -0.34f);
            tail.transform.localScale = new Vector3(0.06f, 0.07f, 0.04f);
            tail.GetComponent<Renderer>().sharedMaterial = CyclawPalette.GetLitMaterial("TailLightRed", CyclawPalette.DangerRed, 0.6f, 0f, CyclawPalette.DangerRed * 1.8f);
        }

        private void BuildHumanFallFlatRider()
        {
            Transform riderParent = (bikeVisualRoot != null && bikeVisualRoot.parent != null) ? bikeVisualRoot.parent : transform;
            _riderRoot = new GameObject("HumanFallFlatRider").transform;
            _riderRoot.SetParent(riderParent, false);
            _riderRoot.localPosition = new Vector3(0f, 0.68f, -0.16f);
            _riderRoot.localScale = Vector3.one * 0.84f;

            Material matSkin = CyclawPalette.GetLitMaterial("RiderSkin", CyclawPalette.SkinWarm, 0.25f);
            Material matPants = CyclawPalette.GetLitMaterial("RiderPants", CyclawPalette.PantsNavy, 0.2f);
            Material matShoes = CyclawPalette.GetLitMaterial("RiderShoes", CyclawPalette.ShoeDark, 0.35f);
            Material matEye = CyclawPalette.GetLitMaterial("RiderEye", CyclawPalette.InkDark, 0.6f);
            Material matJacket = CyclawPalette.GetLitMaterial("RiderJacket_0", CyclawPalette.CharTakumi, 0.22f);
            Material matHelmet = CyclawPalette.GetLitMaterial("RiderHelmet_White", CyclawPalette.HelmetWhite, 0.55f);
            Material matScarf = CyclawPalette.GetLitMaterial("RiderScarf_0", CyclawPalette.BrandCream, 0.2f);

            MakePart("Hips", PrimitiveType.Sphere, _riderRoot, Vector3.zero, new Vector3(0.32f, 0.24f, 0.28f), matPants);

            _torsoPivot = new GameObject("TorsoPivot").transform;
            _torsoPivot.SetParent(_riderRoot, false);
            _torsoPivot.localPosition = new Vector3(0f, 0.08f, 0f);
            _torsoPivot.localRotation = Quaternion.Euler(22f, 0f, 0f);

            var torso = MakePart("Torso", PrimitiveType.Capsule, _torsoPivot, new Vector3(0f, 0.24f, 0f), new Vector3(0.36f, 0.25f, 0.28f), matJacket);
            _jacketRenderer = torso.GetComponent<Renderer>();

            MakePart("Backpack", PrimitiveType.Cube, _torsoPivot, new Vector3(0f, 0.26f, -0.18f), new Vector3(0.28f, 0.32f, 0.14f), matPants);

            var scarf = MakePart("Scarf", PrimitiveType.Cylinder, _torsoPivot, new Vector3(0f, 0.44f, 0.02f), new Vector3(0.24f, 0.045f, 0.24f), matScarf);
            _scarfRenderer = scarf.GetComponent<Renderer>();

            _headPivot = new GameObject("HeadPivot").transform;
            _headPivot.SetParent(_torsoPivot, false);
            _headPivot.localPosition = new Vector3(0f, 0.50f, 0.02f);
            _headPivot.localRotation = Quaternion.Euler(-16f, 0f, 0f);

            MakePart("Head", PrimitiveType.Sphere, _headPivot, new Vector3(0f, 0.14f, 0f), new Vector3(0.31f, 0.30f, 0.31f), matSkin);
            MakePart("EyeL", PrimitiveType.Sphere, _headPivot, new Vector3(-0.065f, 0.16f, 0.135f), new Vector3(0.042f, 0.052f, 0.03f), matEye);
            MakePart("EyeR", PrimitiveType.Sphere, _headPivot, new Vector3(0.065f, 0.16f, 0.135f), new Vector3(0.042f, 0.052f, 0.03f), matEye);

            var helmet = MakePart("SafetyHelmet", PrimitiveType.Sphere, _headPivot, new Vector3(0f, 0.21f, -0.01f), new Vector3(0.35f, 0.24f, 0.37f), matHelmet);
            _helmetRenderer = helmet.GetComponent<Renderer>();
            MakePart("HelmetBrim", PrimitiveType.Cube, _headPivot, new Vector3(0f, 0.23f, 0.17f), new Vector3(0.22f, 0.035f, 0.11f), matScarf);

            _leftArmPivot = new GameObject("LeftArmPivot").transform;
            _leftArmPivot.SetParent(_torsoPivot, false);
            _leftArmPivot.localPosition = new Vector3(-0.21f, 0.38f, 0.04f);
            _leftArmPivot.localRotation = Quaternion.Euler(-68f, 10f, 8f);
            MakePart("LeftArm", PrimitiveType.Capsule, _leftArmPivot, new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.24f, 0.11f), matJacket);
            MakePart("LeftHand", PrimitiveType.Sphere, _leftArmPivot, new Vector3(0f, -0.45f, 0f), new Vector3(0.10f, 0.10f, 0.10f), matSkin);

            _rightArmPivot = new GameObject("RightArmPivot").transform;
            _rightArmPivot.SetParent(_torsoPivot, false);
            _rightArmPivot.localPosition = new Vector3(0.21f, 0.38f, 0.04f);
            _rightArmPivot.localRotation = Quaternion.Euler(-68f, -10f, -8f);
            MakePart("RightArm", PrimitiveType.Capsule, _rightArmPivot, new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.24f, 0.11f), matJacket);
            MakePart("RightHand", PrimitiveType.Sphere, _rightArmPivot, new Vector3(0f, -0.45f, 0f), new Vector3(0.10f, 0.10f, 0.10f), matSkin);

            _leftLegPivot = new GameObject("LeftLegPivot").transform;
            _leftLegPivot.SetParent(_riderRoot, false);
            _leftLegPivot.localPosition = new Vector3(-0.13f, -0.02f, 0.02f);
            MakePart("LeftLeg", PrimitiveType.Capsule, _leftLegPivot, new Vector3(0f, -0.26f, 0.06f), new Vector3(0.13f, 0.28f, 0.13f), matPants);
            MakePart("LeftShoe", PrimitiveType.Cube, _leftLegPivot, new Vector3(0f, -0.54f, 0.12f), new Vector3(0.13f, 0.09f, 0.22f), matShoes);

            _rightLegPivot = new GameObject("RightLegPivot").transform;
            _rightLegPivot.SetParent(_riderRoot, false);
            _rightLegPivot.localPosition = new Vector3(0.13f, -0.02f, 0.02f);
            MakePart("RightLeg", PrimitiveType.Capsule, _rightLegPivot, new Vector3(0f, -0.26f, 0.06f), new Vector3(0.13f, 0.28f, 0.13f), matPants);
            MakePart("RightShoe", PrimitiveType.Cube, _rightLegPivot, new Vector3(0f, -0.54f, 0.12f), new Vector3(0.13f, 0.09f, 0.22f), matShoes);
        }

        private static GameObject MakePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            SafeDestroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        public void ApplyCharacterAppearance(CharacterDef ch)
        {
            if (ch == null || _riderRoot == null) return;
            Material jMat = CyclawPalette.GetLitMaterial("RiderJacket_" + ch.id, ch.jacketColor, 0.22f);
            Material sMat = CyclawPalette.GetLitMaterial("RiderScarf_" + ch.id, ch.accentColor, 0.2f);
            Material hMat = CyclawPalette.GetLitMaterial("RiderHelmet_" + ch.id, ch.id == 3 ? CyclawPalette.AccentGold : CyclawPalette.HelmetWhite, 0.55f);
            Material fMat = CyclawPalette.GetLitMaterial("BikeFrame_" + ch.id, Color.Lerp(ch.jacketColor, CyclawPalette.BikeFrameBlue, 0.35f), 0.65f, 0.35f);

            if (_jacketRenderer != null) _jacketRenderer.sharedMaterial = jMat;
            foreach (var r in _riderRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name.Contains("Arm")) r.sharedMaterial = jMat;
            }
            if (_scarfRenderer != null) _scarfRenderer.sharedMaterial = sMat;
            if (_helmetRenderer != null) _helmetRenderer.sharedMaterial = hMat;
            if (_bikeFrameRenderer != null) _bikeFrameRenderer.sharedMaterial = fMat;
        }

        public void SetHeadlight(bool on)
        {
            if (headlightSpot != null) headlightSpot.enabled = on;
            if (headlightLensRenderer != null)
            {
                headlightLensRenderer.sharedMaterial = on
                    ? CyclawPalette.GetLitMaterial("HeadlightLensOn", CyclawPalette.HeadlightWarm, 0.8f, 0.1f, CyclawPalette.HeadlightWarm * 3.0f)
                    : CyclawPalette.GetLitMaterial("HeadlightLensOff", CyclawPalette.InkDark, 0.4f);
            }
        }

        public void TriggerViolationWobble()
        {
            _wobbleTimer = 0.75f;
        }

        public void UpdateAnimation(float speedMps, float steerNormalized, float lookYawDeg, bool isDismounted, bool isOneHanded, bool isBraking, float dt)
        {
            if (_riderRoot == null || _torsoPivot == null || _headPivot == null) return;

            float wheelAngularDeg = (speedMps / 0.24f) * Mathf.Rad2Deg * dt;
            Vector3 axleAxis = transform.right;
            if (frontWheel != null) frontWheel.Rotate(axleAxis, wheelAngularDeg, Space.World);
            if (backWheel != null) backWheel.Rotate(axleAxis, wheelAngularDeg, Space.World);

            if (_wobbleTimer > 0f) _wobbleTimer = Mathf.Max(0f, _wobbleTimer - dt);
            float wobbleZ = _wobbleTimer > 0f ? Mathf.Sin(_wobbleTimer * 28f) * 16f * _wobbleTimer : 0f;

            Vector3 targetRiderPos = isDismounted
                ? new Vector3(-0.56f, 0.62f, -0.05f)
                : new Vector3(0f, 0.68f + Mathf.Sin(Time.time * 2.2f) * 0.012f, -0.16f);
            _riderRoot.localPosition = Vector3.Lerp(_riderRoot.localPosition, targetRiderPos, dt * 10f);

            float torsoPitch = isDismounted ? 6f : (isBraking ? 8f : Mathf.Lerp(18f, 30f, Mathf.Clamp01(speedMps / 12f)));
            float torsoRoll = -steerNormalized * 12f + wobbleZ;
            _torsoPivot.localRotation = Quaternion.Slerp(_torsoPivot.localRotation, Quaternion.Euler(torsoPitch, 0f, torsoRoll), dt * 10f);

            _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, Quaternion.Euler(-14f, lookYawDeg, 0f), dt * 14f);

            _pedalPhase += Mathf.Max(0.4f, speedMps * 1.45f) * dt * (speedMps > 0.2f ? 1f : 0f);
            float legSwing = speedMps > 0.2f ? Mathf.Sin(_pedalPhase) * (isDismounted ? 24f : 34f) : 0f;
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(legSwing - 15f, 0f, 0f);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(-legSwing - 15f, 0f, 0f);

            if (_rightArmPivot != null)
            {
                if (isOneHanded && !isDismounted)
                {
                    float wave = Mathf.Sin(Time.time * 10f) * 22f;
                    _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-150f, -10f, -25f + wave), dt * 12f);
                }
                else
                {
                    _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.Euler(-68f, -10f, -8f), dt * 10f);
                }
            }
        }
    }
}
