using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    public enum HeadGear { None, Helmet, YellowCap, PoliceCap, Beanie }
    public enum FaceMood { Normal, Blink, Shock, Happy }

    /// <summary>Body, clothes and colours of one person.</summary>
    public struct CharacterLook
    {
        public bool girl, detailed;
        public Color skin, hair, top, trim, bottom, shoes, sole, socks, bag, bagTrim, gearColor, gearTrim;
        public HeadGear gear;
        public bool backpack, randoseru;
        public float scale;

        public static CharacterLook Default => new CharacterLook
        {
            skin = CyclawPalette.Hex("#F7CDA8"), hair = CyclawPalette.Hex("#4A2E22"), top = CyclawPalette.Hex("#2F7BE0"), trim = CyclawPalette.Hex("#FFC531"),
            bottom = CyclawPalette.Hex("#2A3654"), shoes = CyclawPalette.Hex("#E8463C"), sole = CyclawPalette.Hex("#F8F6F0"), socks = CyclawPalette.Hex("#F4F2EC"),
            bag = CyclawPalette.Hex("#F2A11F"), bagTrim = CyclawPalette.Hex("#5A3A22"), gearColor = CyclawPalette.Hex("#F6F7F9"), gearTrim = CyclawPalette.Hex("#2F7BE0"), scale = 0.93f
        };

        private static string Pick(System.Random r, params string[] c) => c[r.Next(c.Length)];

        public static CharacterLook RandomCitizen(System.Random rng)
        {
            var l = Default;
            l.girl = rng.NextDouble() < 0.5;
            l.skin = CyclawPalette.Hex(Pick(rng, "#F7CDA8", "#F2C19A", "#FADAB9", "#E3AC82"));
            l.top = CyclawPalette.Hex(Pick(rng, "#E4572E", "#2E9CCA", "#F2B134", "#5FAD56", "#B86BD1", "#F28CA6", "#F3F0E6", "#3D5A80", "#E98A4B", "#6FC5B5"));
            l.trim = CyclawPalette.Hex(Pick(rng, "#F8F6F0", "#2B3038", "#FFC531", "#D7263D", "#2A3654"));
            l.bottom = CyclawPalette.Hex(Pick(rng, "#2B3A55", "#4A4E57", "#7A6248", "#394D3E", "#8C93A3", "#C9B48F"));
            l.hair = CyclawPalette.Hex(Pick(rng, "#2A211E", "#4A3024", "#1E1E24", "#7B5233", "#B9B4AE", "#8A4B2C"));
            l.shoes = CyclawPalette.Hex(Pick(rng, "#F4F2EC", "#2B3038", "#E8463C", "#2F7BE0", "#8A6A48"));
            l.socks = l.girl ? CyclawPalette.Hex(Pick(rng, "#2B3038", "#F4F2EC", "#5A4A5E", "#39465F")) : CyclawPalette.Hex("#F4F2EC");
            l.gear = rng.NextDouble() < 0.16 ? HeadGear.Beanie : HeadGear.None;
            l.gearColor = l.trim; l.gearTrim = CyclawPalette.Hex("#F8F6F0");
            l.backpack = rng.NextDouble() < 0.25;
            l.bag = CyclawPalette.Hex(Pick(rng, "#2B3038", "#7A4A2A", "#39704F", "#B23A48"));
            l.scale = 0.92f + (float)rng.NextDouble() * 0.12f;
            return l;
        }

        public static CharacterLook SchoolKid(System.Random rng)
        {
            var l = RandomCitizen(rng);
            l.gear = HeadGear.YellowCap; l.gearColor = CyclawPalette.Hex("#FFD23F"); l.gearTrim = CyclawPalette.Hex("#F0B418");
            l.backpack = false; l.randoseru = true;
            l.bag = CyclawPalette.Hex(Pick(rng, "#D7263D", "#2E3A59", "#E58AA8", "#4E9BCB")); l.bagTrim = CyclawPalette.Hex("#F4E9D0");
            l.scale = 0.70f;
            return l;
        }

        public static CharacterLook Officer
        {
            get
            {
                var l = Default;
                l.detailed = true;
                l.top = CyclawPalette.Hex("#2C4A86"); l.trim = CyclawPalette.Hex("#F3C53D"); l.bottom = CyclawPalette.Hex("#1B2745"); l.shoes = CyclawPalette.Hex("#22262E"); l.sole = CyclawPalette.Hex("#3A404B");
                l.socks = CyclawPalette.Hex("#1B2745"); l.hair = CyclawPalette.Hex("#1E1E24"); l.gear = HeadGear.PoliceCap; l.gearColor = CyclawPalette.Hex("#1F376B"); l.gearTrim = CyclawPalette.Hex("#F3C53D"); l.scale = 1.03f;
                return l;
            }
        }
    }

    /// <summary>
    /// One sculpted, skinned person. Two-bone IK poses the same body for riding, walking, signalling and ragdoll falls.
    /// Origin is at the feet, facing +Z. Meshes come from CyclawCharacterSet.
    /// </summary>
    public class ChunkyCharacter : MonoBehaviour
    {
        private const float Thigh = 0.41f, Shin = 0.41f, UpperArm = 0.30f, ForeArm = 0.30f;
        private const float HipY = 0.86f, HeadUp = 0.44f, RestHipY = 0.91f, ArmRestDeg = 38f;
        private static readonly Vector3 ShoulderAt = new Vector3(0.168f, 0.335f, 0f), HipAt = new Vector3(0.10f, -0.04f, 0f);
        private static readonly Vector3 Tail0 = new Vector3(0, 0.20f, -0.235f), Tail1 = new Vector3(0, -0.13f, -0.075f);

        private Transform _hips, _chest, _head, _tail1, _tail2;
        private readonly Transform[] _seg = new Transform[8]; // LArm(u,l) RArm(u,l) LLeg(u,l) RLeg(u,l)
        private Transform _footL, _footR;
        private readonly List<SkinnedMeshRenderer> _skins = new List<SkinnedMeshRenderer>();
        private CharacterLook _look;
        private float _phase, _blink = 2f, _shock, _happy;
        private FaceMood _mood = (FaceMood)(-1);
        private Vector3 _tip, _tipVel;
        private Quaternion _tailRot = Quaternion.identity;
        private MaterialPropertyBlock _block;
        private static Material _boyMat, _girlMat;
        private static Mesh _capsule, _sphere, _cube, _cyl;

        public Transform Head => _head;
        public Transform Chest => _chest;
        public CharacterLook Look => _look;

        public static ChunkyCharacter Create(Transform parent, CharacterLook look, string name = "ChunkyCharacter")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<ChunkyCharacter>();
            c.Build(look);
            return c;
        }

        // ---------------------------------------------------------------- simple parts for props
        private static Mesh Prim(PrimitiveType t, ref Mesh cache)
        {
            if (cache == null)
            {
                var g = GameObject.CreatePrimitive(t);
                cache = g.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(g);
            }
            return cache;
        }

        public static Transform Part(string n, PrimitiveType type, Transform p, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            Mesh mesh = type switch
            {
                PrimitiveType.Capsule => Prim(type, ref _capsule),
                PrimitiveType.Sphere => Prim(type, ref _sphere),
                PrimitiveType.Cylinder => Prim(type, ref _cyl),
                _ => Prim(PrimitiveType.Cube, ref _cube)
            };
            var g = new GameObject(n);
            g.transform.SetParent(p, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.transform.localRotation = rot ?? Quaternion.identity;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            return g.transform;
        }

        private static Transform Node(string n, Transform p, Vector3 pos)
        {
            var t = new GameObject(n).transform;
            t.SetParent(p, false);
            t.localPosition = pos;
            return t;
        }

        // ---------------------------------------------------------------- build
        private static Quaternion SegRot(Vector3 a, Vector3 b, Vector3 fwd)
        {
            Vector3 up = a - b, f = Vector3.ProjectOnPlane(fwd, up);
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            return Quaternion.LookRotation(f, up);
        }

        /// <summary>Inverse rest transforms in the bone order of sculpt.py (BONES).</summary>
        public static Matrix4x4[] RestBindPoses()
        {
            var m = new List<Matrix4x4>();
            void Add(Vector3 p, Quaternion q) => m.Add(Matrix4x4.TRS(p, q, Vector3.one).inverse);
            Vector3 hips = new Vector3(0, RestHipY, 0), chest = hips + Vector3.up * 0.05f, head = chest + new Vector3(0, HeadUp, 0.005f);
            Add(hips, Quaternion.identity); Add(chest, Quaternion.identity); Add(head, Quaternion.identity);
            float s = Mathf.Sin(ArmRestDeg * Mathf.Deg2Rad), c = Mathf.Cos(ArmRestDeg * Mathf.Deg2Rad);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 a = chest + new Vector3(ShoulderAt.x * side, ShoulderAt.y, 0), d = new Vector3(s * side, -c, 0);
                Quaternion q = SegRot(a, a + d, Vector3.back);
                Add(a, q); Add(a + d * UpperArm, q);
            }
            var ankles = new List<Vector3>();
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 a = hips + new Vector3(HipAt.x * side, HipAt.y, 0);
                Quaternion q = SegRot(a, a + Vector3.down, Vector3.forward);
                Add(a, q); Add(a + Vector3.down * Thigh, q);
                ankles.Add(a + Vector3.down * (Thigh + Shin));
            }
            foreach (var a in ankles) Add(a, Quaternion.identity);
            Add(head + Tail0, Quaternion.identity); Add(head + Tail0 + Tail1, Quaternion.identity);
            return m.ToArray();
        }

        public void Build(CharacterLook k)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var ch = transform.GetChild(i).gameObject;
                if (Application.isPlaying) { ch.transform.SetParent(null); Destroy(ch); } else DestroyImmediate(ch);
            }
            _look = k;
            _skins.Clear();
            transform.localScale = Vector3.one * (k.scale <= 0f ? 1f : k.scale);

            _hips = Node("Hips", transform, new Vector3(0, HipY, 0));
            _chest = Node("Chest", _hips, new Vector3(0, 0.05f, 0));
            _head = Node("Head", _chest, new Vector3(0, HeadUp, 0.005f));
            _tail1 = Node("Tail1", _head, Tail0);
            _tail2 = Node("Tail2", _tail1, Tail1);
            string[] names = { "LUpperArm", "LForeArm", "RUpperArm", "RForeArm", "LThigh", "LShin", "RThigh", "RShin" };
            for (int i = 0; i < 8; i++) _seg[i] = Node(names[i], transform, Vector3.zero);
            _footL = Node("LFoot", _seg[5], new Vector3(0, -Shin, 0));
            _footR = Node("RFoot", _seg[7], new Vector3(0, -Shin, 0));

            var bones = new[] { _hips, _chest, _head, _seg[0], _seg[1], _seg[2], _seg[3], _seg[4], _seg[5], _seg[6], _seg[7], _footL, _footR, _tail1, _tail2 };
            string g = k.girl ? "girl" : "boy", lod = k.detailed ? "" : "_lo";
            Skin(g + "_body" + lod, bones);
            Skin(g + (k.gear == HeadGear.None ? "_hair" : "_hairhelmet") + lod, bones);
            switch (k.gear)
            {
                case HeadGear.Helmet: Skin("helmet", bones); break;
                case HeadGear.YellowCap: Skin("cap_yellow", bones); break;
                case HeadGear.PoliceCap: Skin("cap_police", bones); break;
                case HeadGear.Beanie: Skin("beanie", bones); break;
            }
            if (k.backpack) Skin("bag_" + g, bones);
            if (k.randoseru) Skin("randoseru", bones);

            _mood = (FaceMood)(-1);
            SetMood(FaceMood.Normal);
            PoseIdle(0f);
        }

        private void Skin(string mesh, Transform[] bones)
        {
            Mesh m = CyclawCharacterSet.Instance != null ? CyclawCharacterSet.Instance.Get(mesh) : null;
            if (m == null) { Debug.LogWarning("[Character] Missing mesh " + mesh); return; }
            var go = new GameObject(mesh);
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = m;
            r.bones = bones;
            r.rootBone = _hips;
            r.localBounds = new Bounds(new Vector3(0, 0, 0), new Vector3(2.0f, 2.2f, 2.0f));
            r.quality = SkinQuality.Bone4;
            r.sharedMaterial = SharedMaterial(_look.girl);
            _skins.Add(r);
        }

        private static Material SharedMaterial(bool girl)
        {
            Material m = girl ? _girlMat : _boyMat;
            if (m != null) return m;
            m = new Material(Shader.Find("Cyclaw/Character")) { name = girl ? "Character_Girl" : "Character_Boy" };
            m.SetTexture("_FaceTex", Resources.Load<Texture2D>("Cyclaw/Character/face_" + (girl ? "girl" : "boy")));
            if (girl) _girlMat = m; else _boyMat = m;
            return m;
        }

        private static Vector4 Slot(Color c, float gloss) { Color l = c.linear; return new Vector4(l.r, l.g, l.b, gloss); }

        private void SetMood(FaceMood mood)
        {
            if (mood == _mood) return;
            _mood = mood;
            PushColours();
        }

        private void PushColours()
        {
            CharacterLook k = _look;
            var s = new Vector4[16];
            s[0] = Slot(k.skin, 0.25f); s[1] = Slot(k.hair, 0.22f); s[2] = Slot(k.top, 0.05f); s[3] = Slot(k.trim, 0.08f); s[4] = Slot(k.bottom, 0.05f);
            s[5] = Slot(k.shoes, 0.35f); s[6] = Slot(k.sole, 0.25f); s[7] = Slot(k.socks, 0.02f); s[8] = Slot(CyclawPalette.Hex("#262A33"), 0.4f);
            s[9] = Slot(k.bag, 0.2f); s[10] = Slot(k.bagTrim, 0.25f); s[11] = Slot(k.gearColor, k.gear == HeadGear.Helmet ? 0.95f : 0.08f); s[12] = Slot(k.gearTrim, k.gear == HeadGear.Helmet ? 0.8f : 0.2f); s[13] = s[1];
            _block ??= new MaterialPropertyBlock();
            _block.SetVectorArray("_Slots", s);
            _block.SetVector("_Face", new Vector4((int)_mood % 2, (int)_mood / 2, 1f, 0f));
            foreach (var r in _skins) if (r != null) r.SetPropertyBlock(_block);
        }

        /// <summary>Changes colours without rebuilding the body.</summary>
        public void Recolour(CharacterLook k)
        {
            if (k.girl != _look.girl || k.gear != _look.gear || k.backpack != _look.backpack) { Build(k); return; }
            _look = k;
            PushColours();
        }

        // ---------------------------------------------------------------- IK
        private void SolveLimb(int upper, Vector3 root, Vector3 target, Vector3 pole, float l1, float l2)
        {
            Vector3 d = target - root;
            float dist = Mathf.Clamp(d.magnitude, 0.08f, l1 + l2 - 0.002f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down;
            float cos = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            Vector3 side = Vector3.ProjectOnPlane(pole, dir).normalized;
            Vector3 joint = root + dir * (l1 * cos) + side * (l1 * Mathf.Sqrt(1f - cos * cos));
            Vector3 end = root + dir * dist;
            _seg[upper].localPosition = root; _seg[upper].localRotation = SegRot(root, joint, side);
            _seg[upper + 1].localPosition = joint; _seg[upper + 1].localRotation = SegRot(joint, end, side);
        }

        private Vector3 ToLocal(Transform t, Vector3 p) => transform.InverseTransformPoint(t.TransformPoint(p));
        private Vector3 Shoulder(float s) => ToLocal(_chest, new Vector3(ShoulderAt.x * s, ShoulderAt.y, 0));
        private Vector3 Hip(float s) => ToLocal(_hips, new Vector3(HipAt.x * s, HipAt.y, 0));
        private void LevelFoot(Transform foot, float pitch) => foot.rotation = transform.rotation * Quaternion.Euler(pitch, 0, 0);

        // ---------------------------------------------------------------- poses
        public void PoseIdle(float t)
        {
            float br = Mathf.Sin(t * 2.2f);
            _hips.localPosition = new Vector3(Mathf.Sin(t * 0.7f) * 0.012f, HipY + 0.036f + br * 0.005f, 0);
            _hips.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 0.7f) * 1.5f);
            _chest.localRotation = Quaternion.Euler(1f + br, Mathf.Sin(t * 0.5f) * 3f, 0);
            SolveLimb(4, Hip(-1), new Vector3(-0.115f, 0.05f, 0.01f), new Vector3(-0.15f, 0, 1), Thigh, Shin);
            SolveLimb(6, Hip(1), new Vector3(0.115f, 0.05f, -0.01f), new Vector3(0.15f, 0, 1), Thigh, Shin);
            LevelFoot(_footL, 0); LevelFoot(_footR, 0);
            SolveLimb(0, Shoulder(-1), new Vector3(-0.245f, 0.69f + br * 0.008f, 0.085f), new Vector3(-0.5f, 0, -1), UpperArm, ForeArm);
            SolveLimb(2, Shoulder(1), new Vector3(0.245f, 0.69f + br * 0.008f, 0.085f), new Vector3(0.5f, 0, -1), UpperArm, ForeArm);
        }

        /// <summary>Walk cycle with planted feet. speed in m/s of real movement.</summary>
        public void PoseWalk(float speed, float dt, bool pushingBike = false, Vector3 gripL = default, Vector3 gripR = default)
        {
            float s = speed / Mathf.Max(0.3f, transform.lossyScale.x);
            float stride = Mathf.Lerp(0.28f, 0.48f, Mathf.Clamp01(s / 2.5f));
            _phase += s * dt / (stride * 2f) * Mathf.PI * 2f;
            float amp = Mathf.Clamp01(s / 0.4f);
            float bob = Mathf.Abs(Mathf.Cos(_phase)) * 0.035f * amp;
            _hips.localPosition = new Vector3(Mathf.Sin(_phase) * 0.018f * amp, HipY - 0.005f + bob, 0);
            _hips.localRotation = Quaternion.Euler(0, Mathf.Sin(_phase) * 8f * amp, Mathf.Sin(_phase) * 3f * amp);
            _chest.localRotation = Quaternion.Euler(4f + s * 2f, -Mathf.Sin(_phase) * 12f * amp, 0);
            WalkFoot(-1, _phase, stride, amp, 4, _footL);
            WalkFoot(1, _phase + Mathf.PI, stride, amp, 6, _footR);
            if (pushingBike)
            {
                SolveLimb(0, Shoulder(-1), HandTo(gripL, -1), new Vector3(-0.6f, -1, -0.4f), UpperArm, ForeArm);
                SolveLimb(2, Shoulder(1), HandTo(gripR, 1), new Vector3(0.6f, -1, -0.4f), UpperArm, ForeArm);
                return;
            }
            float sw = Mathf.Cos(_phase) * 0.22f * amp;
            SolveLimb(0, Shoulder(-1), new Vector3(-0.27f, 0.76f + Mathf.Abs(sw) * 0.25f, 0.07f - sw), new Vector3(-0.4f, 0, -1), UpperArm, ForeArm);
            SolveLimb(2, Shoulder(1), new Vector3(0.27f, 0.76f + Mathf.Abs(sw) * 0.25f, 0.07f + sw), new Vector3(0.4f, 0, -1), UpperArm, ForeArm);
        }

        private void WalkFoot(float side, float ph, float stride, float amp, int seg, Transform foot)
        {
            float z = Mathf.Cos(ph) * stride * 0.5f * amp;
            float lift = Mathf.Max(0f, -Mathf.Sin(ph)) * 0.13f * amp;
            SolveLimb(seg, Hip(side), new Vector3(0.095f * side, 0.05f + lift, z), new Vector3(0.12f * side, 0, 1), Thigh, Shin);
            LevelFoot(foot, lift > 0.02f ? 18f * Mathf.Cos(ph + 0.6f) : 0f);
        }

        // The wrist stops short of the grip so the fingers close around it
        private Vector3 HandTo(Vector3 worldGrip, float side)
        {
            Vector3 g = transform.InverseTransformPoint(worldGrip) + new Vector3(side * 0.012f, -0.022f, 0), s = Shoulder(side);
            return g + (s - g).normalized * 0.045f;
        }

        /// <summary>Seated riding pose. All points are world-space.</summary>
        public void PoseRide(Vector3 seat, Vector3 pedalL, Vector3 pedalR, Vector3 gripL, Vector3 gripR, float lean, float roll, float lookYaw, float bob, bool footDown)
        {
            Vector3 seatL = transform.InverseTransformPoint(seat);
            _hips.localPosition = seatL + new Vector3(roll * 0.0012f, 0.105f + bob, 0);
            _hips.localRotation = Quaternion.Euler(lean * 0.45f, 0, 0);
            _chest.localRotation = Quaternion.Euler(lean * 0.85f + 5f, 0, roll);
            Vector3 pl = transform.InverseTransformPoint(pedalL) + new Vector3(0, 0.062f, -0.075f);
            Vector3 pr = transform.InverseTransformPoint(pedalR) + new Vector3(0, 0.062f, -0.075f);
            if (footDown) pr = new Vector3(0.34f, 0.05f, seatL.z + 0.24f);
            SolveLimb(4, Hip(-1), pl, new Vector3(-0.16f, 0.2f, 1), Thigh, Shin);
            SolveLimb(6, Hip(1), pr, new Vector3(0.16f, 0.2f, 1), Thigh, Shin);
            LevelFoot(_footL, 6f); LevelFoot(_footR, footDown ? 0f : 6f);
            SolveLimb(0, Shoulder(-1), HandTo(gripL, -1), new Vector3(-0.75f, -1, -0.2f), UpperArm, ForeArm);
            SolveLimb(2, Shoulder(1), HandTo(gripR, 1), new Vector3(0.75f, -1, -0.2f), UpperArm, ForeArm);
            _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(-lean * 1.2f - 3f, lookYaw, -roll * 0.6f), 0.35f);
        }

        /// <summary>Overrides one arm after a pose (hand signal, baton, waving). side: +1 right, -1 left.</summary>
        public void PoseArmLocal(float side, Vector3 localTarget, Vector3 pole)
            => SolveLimb(side < 0 ? 0 : 2, Shoulder(side), localTarget, pole, UpperArm, ForeArm);

        public Vector3 ShoulderLocal(float side) => Shoulder(side);
        public Transform HandSegment(float side) => _seg[side < 0 ? 1 : 3];
        public void LookYaw(float yaw, float pitch = 0f) => _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(pitch, yaw, 0), 0.2f);
        public void Shock(float seconds) => _shock = Mathf.Max(_shock, seconds);
        public void Happy(float seconds) => _happy = Mathf.Max(_happy, seconds);

        private void LateUpdate()
        {
            if (_head == null) return;
            float dt = Time.deltaTime;
            _blink -= dt;
            if (_blink <= 0f) _blink = Random.Range(1.8f, 4.5f);
            if (_shock > 0f) _shock -= dt;
            if (_happy > 0f) _happy -= dt;
            SetMood(_shock > 0f ? FaceMood.Shock : _happy > 0f ? FaceMood.Happy : _blink < 0.11f ? FaceMood.Blink : FaceMood.Normal);
            if (_look.girl) SwingTail(Mathf.Min(dt, 0.05f));
        }

        // Ponytail: a damped pendulum that trails behind the head
        private void SwingTail(float dt)
        {
            if (dt <= 0f) return;
            Vector3 root = _tail1.position, rest = _head.TransformPoint(Tail0 + Tail1 * 2.2f);
            float len = (rest - root).magnitude;
            if ((_tip - rest).sqrMagnitude > 1f) { _tip = rest; _tipVel = Vector3.zero; }
            _tipVel += ((rest - _tip) * 70f + Vector3.down * 3.5f) * dt;
            _tipVel *= Mathf.Exp(-5.5f * dt);
            _tip += _tipVel * dt;
            _tip = root + (_tip - root).normalized * len;
            Vector3 a = _head.InverseTransformDirection(rest - root), b = _head.InverseTransformDirection(_tip - root);
            b.z = Mathf.Min(b.z, -0.02f);
            _tailRot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, b), 0.95f);
            _tail1.localRotation = _tailRot;
            _tail2.localRotation = Quaternion.Slerp(Quaternion.identity, _tailRot, 0.6f);
        }

        // ---------------------------------------------------------------- ragdoll
        /// <summary>Spawns a floppy physics copy in the current pose and returns its chest body.</summary>
        public Rigidbody SpawnRagdoll(Vector3 velocity, Transform parent, float life)
        {
            var root = new GameObject("Ragdoll").transform;
            root.SetParent(parent, true);
            ChunkyCharacter c = Create(root, _look, "Body");
            c.transform.SetPositionAndRotation(transform.position, transform.rotation);
            c.transform.localScale = transform.lossyScale;
            Transform[] from = { _hips, _chest, _head, _seg[0], _seg[1], _seg[2], _seg[3], _seg[4], _seg[5], _seg[6], _seg[7], _footL, _footR };
            Transform[] to = { c._hips, c._chest, c._head, c._seg[0], c._seg[1], c._seg[2], c._seg[3], c._seg[4], c._seg[5], c._seg[6], c._seg[7], c._footL, c._footR };
            for (int i = 0; i < to.Length; i++) to[i].SetPositionAndRotation(from[i].position, from[i].rotation);
            for (int i = 0; i < 11; i++) to[i].SetParent(root, true);
            foreach (var r in c._skins) r.updateWhenOffscreen = true;
            c.SetMood(FaceMood.Shock);
            c._shock = 99f;

            Rigidbody hips = Body(c._hips, 8f, new Vector3(0, 0.02f, 0), 0.14f, 0.28f, velocity);
            Rigidbody chest = Body(c._chest, 9f, new Vector3(0, 0.2f, 0), 0.15f, 0.42f, velocity);
            Rigidbody head = Body(c._head, 4f, new Vector3(0, 0.22f, 0), 0.21f, 0.44f, velocity + Vector3.up);
            Link(chest, hips, 25f); Link(head, chest, 35f);
            for (int i = 0; i < 8; i += 2)
            {
                bool arm = i < 4;
                float l1 = arm ? UpperArm : Thigh, l2 = arm ? ForeArm : Shin;
                Vector3 jitter = Random.insideUnitSphere * 1.2f;
                Rigidbody u = Body(c._seg[i], arm ? 1.4f : 2.6f, new Vector3(0, -l1 * 0.5f, 0), arm ? 0.06f : 0.08f, l1, velocity + jitter);
                Rigidbody l = Body(c._seg[i + 1], arm ? 1.2f : 2.2f, new Vector3(0, -l2 * 0.5f, 0), arm ? 0.05f : 0.06f, l2 + 0.08f, velocity + jitter);
                Link(u, arm ? chest : hips, 75f); Link(l, u, 60f);
            }
            chest.angularVelocity = Vector3.Cross(Vector3.up, velocity) * 0.9f;
            Destroy(root.gameObject, life);
            return chest;
        }

        private static Rigidbody Body(Transform bone, float mass, Vector3 center, float radius, float height, Vector3 vel)
        {
            bone.gameObject.layer = CyclawLayers.Ragdoll;
            var col = bone.gameObject.AddComponent<CapsuleCollider>();
            col.center = center; col.radius = radius; col.height = Mathf.Max(height, radius * 2f);
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass; rb.linearVelocity = vel; rb.angularDamping = 0.6f; rb.linearDamping = 0.15f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 3f;
            return rb;
        }

        private static void Link(Rigidbody a, Rigidbody b, float swing)
        {
            var j = a.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = b;
            j.enablePreprocessing = false; j.enableProjection = true;
            j.lowTwistLimit = new SoftJointLimit { limit = -25f };
            j.highTwistLimit = new SoftJointLimit { limit = 25f };
            j.swing1Limit = new SoftJointLimit { limit = swing };
            j.swing2Limit = new SoftJointLimit { limit = swing };
        }
    }

    public static class CyclawLayers
    {
        public const int World = 0;    // static map + street furniture
        public const int Actor = 8;    // cars, pedestrians, cats
        public const int Ragdoll = 9;  // thrown rider / bike
        public const int Prop = 10;    // knock-over street props
        public const int Car = 11;     // moving vehicles
        public const int WorldMask = 1 << World;
        public const int CarMask = 1 << Car;
        public const int ActorMask = 1 << Actor | CarMask;
    }
}
