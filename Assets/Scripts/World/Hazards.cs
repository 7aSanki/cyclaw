using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>Koganei stray cat: waits by the kerb, dashes across the lane. Brake or ring the bell (allowed: 危険防止).</summary>
    public class KoganeiCatHazard : RouteZone, IRoadActor
    {
        private enum St { Sit, Run, Stare, Freeze, Gone }
        private St _st;
        private float _lat, _homeL, _homeR, _speed, _t;
        private bool _resolved, _stared;
        private Transform _cat, _tail;
        private readonly Transform[] _legs = new Transform[4];
        public Vector3 Velocity => _st == St.Run ? transform.right * _speed : Vector3.zero;

        public void Setup(CyclawGameManager gm, float s)
        {
            Init(gm, s);
            gameObject.layer = CyclawLayers.Actor;
            // Sits on the pavement in a gap of the railing and ends up in the matching gap across the road
            _homeL = -(Map.SidewalkEdge(s, -1f) + 0.7f); _homeR = Map.SidewalkEdge(s, 1f) + 0.8f;
            _lat = _homeL;
            Material fur = CyclawPalette.GetLitMaterial("CatOrange", CyclawPalette.Hex("#F0943A"), 0.2f);
            Material cream = CyclawPalette.GetLitMaterial("CatCream", CyclawPalette.Hex("#FFF1DC"), 0.2f);
            Material ink = CyclawPalette.GetLitMaterial("CatInk", CyclawPalette.Hex("#1B1F2A"), 0.8f);
            _cat = new GameObject("Cat").transform;
            _cat.SetParent(transform, false);
            _cat.localScale = Vector3.one * 1.25f;
            ChunkyCharacter.Part("Body", PrimitiveType.Capsule, _cat, new Vector3(0, 0.25f, 0), new Vector3(0.23f, 0.27f, 0.23f), fur, Quaternion.Euler(90, 0, 0));
            ChunkyCharacter.Part("Belly", PrimitiveType.Capsule, _cat, new Vector3(0, 0.22f, 0.02f), new Vector3(0.19f, 0.23f, 0.21f), cream, Quaternion.Euler(90, 0, 0));
            Transform head = ChunkyCharacter.Part("Head", PrimitiveType.Sphere, _cat, new Vector3(0, 0.41f, 0.27f), new Vector3(0.30f, 0.27f, 0.27f), fur);
            foreach (float x in new[] { -1f, 1f })
            {
                CyclawMesh.Box("Ear", head, new Vector3(x * 0.30f, 0.50f, -0.02f), new Vector3(0.30f, 0.36f, 0.12f), 0.05f, fur, 0.12f, 0.6f, Quaternion.Euler(0, 0, -x * 14f));
                ChunkyCharacter.Part("Eye", PrimitiveType.Sphere, head, new Vector3(x * 0.2f, 0.06f, 0.43f), new Vector3(0.14f, 0.22f, 0.1f), ink);
            }
            ChunkyCharacter.Part("Muzzle", PrimitiveType.Sphere, head, new Vector3(0, -0.14f, 0.42f), new Vector3(0.40f, 0.28f, 0.24f), cream);
            ChunkyCharacter.Part("Nose", PrimitiveType.Sphere, head, new Vector3(0, -0.05f, 0.54f), new Vector3(0.09f, 0.07f, 0.06f), CyclawPalette.GetLitMaterial("CatNose", CyclawPalette.Hex("#E77B8B"), 0.5f));
            for (int i = 0; i < 4; i++)
            {
                _legs[i] = new GameObject("Leg").transform;
                _legs[i].SetParent(_cat, false);
                _legs[i].localPosition = new Vector3(i % 2 == 0 ? -0.075f : 0.075f, 0.2f, i < 2 ? 0.16f : -0.16f);
                ChunkyCharacter.Part("L", PrimitiveType.Capsule, _legs[i], new Vector3(0, -0.1f, 0), new Vector3(0.075f, 0.1f, 0.075f), i < 2 ? cream : fur);
            }
            _tail = new GameObject("Tail").transform;
            _tail.SetParent(_cat, false);
            _tail.localPosition = new Vector3(0, 0.32f, -0.25f);
            ChunkyCharacter.Part("T", PrimitiveType.Capsule, _tail, new Vector3(0, 0.17f, 0), new Vector3(0.065f, 0.19f, 0.065f), fur);

            var c = gameObject.AddComponent<SphereCollider>();
            c.center = new Vector3(0, 0.45f, 0); c.radius = 0.32f;
            gameObject.AddComponent<Rigidbody>().isKinematic = true;
            Player.OnBellRung += HandleBell;
            Place(0f);
        }

        private void OnDestroy() { if (Player != null) Player.OnBellRung -= HandleBell; }

        private void HandleBell()
        {
            if (_resolved || (_st != St.Run && _st != St.Stare) || Mathf.Abs(Gm.PlayerS - S) > 30f) return;
            _resolved = true;
            // Before our line it freezes; already past it, it speeds up
            if (_lat < Gm.PlayerLateral - 0.9f) { _st = St.Freeze; _t = 0f; } else { _st = St.Run; _speed = 7f; }
            CyclawAudio.Instance?.PlayMeow();
            Gm.AwardSafeBonus("危険回避のベル！正しい使い方 ニャー！", 25);
        }

        private void Place(float dt)
        {
            float wall = _st == St.Run ? Mathf.Abs(Mathf.Sin(_t * 11f)) * 0.14f : 0f;
            Vector3 p = Map.SampleRouteByDistance(S, _lat, out Vector3 f);
            transform.position = p + Vector3.up * wall;
            transform.rotation = Quaternion.LookRotation(f, Vector3.up);
        }

        private void Update()
        {
            if (Gm == null || Gm.State != GameState.Playing) return;
            float dt = Time.deltaTime;
            _t += dt;
            float dist = S - Gm.PlayerS;

            if (_st == St.Sit && dist < Player.CurrentSpeed * 1.9f + 3.5f && dist > 4f && OnCourse)
            {
                _st = St.Run; _t = 0f; _speed = 2.7f;
                CyclawAudio.Instance?.PlayMeow();
            }
            // Classic cat: stops dead in the middle of your line to stare at you
            if (_st == St.Stare && _t > 1.25f) { _st = St.Run; _speed = 4f; _t = 0f; }
            if (_st == St.Run || _st == St.Stare)
            {
                if (_st == St.Run) _lat += _speed * dt;
                if (!_stared && !_resolved && _lat > Gm.PlayerLateral - 0.1f) { _stared = true; _st = St.Stare; _t = 0f; }
                if (!_resolved && dist > 0f && dist < 25f) Gm.RegisterAheadAlert("猫が飛び出した！  [S] ブレーキ or [Space] ベル！", AlertTone.Danger, 0.5f);
                if (_lat > _homeR) { _lat = _homeR; _st = St.Gone; }
                if (!_resolved && dist < 7f && dist > 0f && Player.CurrentSpeed < 1.2f) { _resolved = true; Gm.AwardSafeBonus("ナイスブレーキ！猫ちゃんセーフ！", 30); }
            }
            Place(dt);

            float yaw = _st == St.Run || _st == St.Gone ? 90f : 165f;
            _cat.localRotation = Quaternion.Slerp(_cat.localRotation, Quaternion.Euler(_st == St.Run ? Mathf.Cos(_t * 11f) * 10f : 0f, yaw, 0), 0.25f);
            for (int i = 0; i < 4; i++)
                _legs[i].localRotation = Quaternion.Euler(_st == St.Run ? Mathf.Sin(_t * 22f + (i < 2 ? 0f : 2.4f)) * 48f : 0f, 0, 0);
            _tail.localRotation = Quaternion.Euler(_st == St.Run ? -70f : -20f, 0, Mathf.Sin(Time.time * 3f) * 18f);
        }

        public void OnHitByPlayer(BicycleController player)
        {
            _resolved = true;
            _st = St.Run; _speed = 8.5f; // it is always faster than you
            CyclawAudio.Instance?.PlayMeow();
        }
    }

    /// <summary>Road works: a tapered row of physics cones that pushes riders out of the gutter for a moment.</summary>
    public class ConeZone : RouteZone
    {
        private bool _warned;
        public void Setup(CyclawGameManager gm, float s)
        {
            Init(gm, s);
            for (int i = 0; i < 6; i++)
            {
                float d = s + i * 2.0f;
                float lat = Mathf.Lerp(-5.3f, -3.9f, Mathf.Min(i, 3) / 3f);
                SpawnCone(transform, Map.SampleRouteByDistance(d, lat, out _));
            }
            Vector3 bar = Map.SampleRouteByDistance(s + 12.5f, -4.8f, out Vector3 f);
            var b = new GameObject("Barrier").transform;
            b.SetParent(transform, true);
            b.SetPositionAndRotation(bar, Quaternion.LookRotation(f));
            Material y = CyclawPalette.GetLitMaterial("BarrierYellow", CyclawPalette.Hex("#FFC629"), 0.35f), k = CyclawPalette.GetLitMaterial("BarrierBlack", CyclawPalette.Hex("#22262E"), 0.35f);
            for (int i = 0; i < 6; i++)
                CyclawMesh.Box("Stripe", b, new Vector3(-0.55f + i * 0.22f, 0.85f, 0), new Vector3(0.23f, 0.22f, 0.07f), 0.02f, i % 2 == 0 ? y : k);
            foreach (float x in new[] { -0.5f, 0.5f }) CyclawMesh.Box("Leg", b, new Vector3(x, 0.42f, 0), new Vector3(0.06f, 0.84f, 0.4f), 0.025f, k, 1f, 0.2f);
            var c = b.gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3(0, 0.6f, 0); c.size = new Vector3(1.4f, 1.2f, 0.3f);
        }

        public static void SpawnCone(Transform parent, Vector3 pos)
        {
            var g = new GameObject("Cone") { layer = CyclawLayers.Prop };
            g.transform.SetParent(parent, true);
            g.transform.position = pos + Vector3.up * 0.02f;
            BuildConeVisual(g.transform);
            var c = g.AddComponent<CapsuleCollider>(); c.center = new Vector3(0, 0.36f, 0); c.radius = 0.13f; c.height = 0.68f;
            var b = g.AddComponent<BoxCollider>(); b.center = new Vector3(0, 0.025f, 0); b.size = new Vector3(0.4f, 0.05f, 0.4f);
            var rb = g.AddComponent<Rigidbody>(); rb.mass = 2.5f; rb.centerOfMass = new Vector3(0, 0.12f, 0); rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.Sleep();
        }

        public static void BuildConeVisual(Transform g)
        {
            Material o = CyclawPalette.GetLitMaterial("ConeOrange", CyclawPalette.Hex("#FF6A1F"), 0.4f, 0f, CyclawPalette.Hex("#FF6A1F") * 0.12f);
            Material w = CyclawPalette.GetLitMaterial("ConeWhite", Color.white, 0.5f);
            CyclawMesh.Box("Base", g, new Vector3(0, 0.025f, 0), new Vector3(0.4f, 0.05f, 0.4f), 0.02f, o);
            CyclawMesh.Box("Cone", g, new Vector3(0, 0.37f, 0), new Vector3(0.30f, 0.66f, 0.30f), 0.14f, o, 0.28f, 0.28f);
            CyclawMesh.Box("Band", g, new Vector3(0, 0.40f, 0), new Vector3(0.222f, 0.13f, 0.222f), 0.06f, w, 0.8f, 0.8f);
        }

        private void Update()
        {
            if (Gm == null || Gm.State != GameState.Playing || !OnCourse) return;
            float d = S - Gm.PlayerS;
            if (d > -4f && d < 24f) Gm.RegisterAheadAlert("工事中  後ろを [E] 確認して右へよけよう", AlertTone.Warning, Mathf.Max(6f, d));
            if (!_warned && d < -12f)
            {
                _warned = true;
                if (Time.time - Player.LastLookCheckTime < 9f) Gm.AwardSafeBonus("後方確認してから進路変更！", 20);
            }
        }
    }

    /// <summary>The comic relief: an officer hops in, blows the whistle and waves the red baton.</summary>
    public class LawPolicePopIn : MonoBehaviour
    {
        private float _t;
        private ChunkyCharacter _body;
        private Transform _player;

        public static void Spawn(CyclawGameManager gm)
        {
            foreach (var old in FindObjectsByType<LawPolicePopIn>()) Destroy(old.gameObject);
            var go = new GameObject("LawPolicePopIn");
            var p = go.AddComponent<LawPolicePopIn>();
            p._player = gm.player.transform;
            float ahead = gm.player.IsCrashed ? 2.0f : 5.5f;
            go.transform.position = gm.mapAnchor.SampleRouteByDistance(gm.PlayerS + ahead, -(gm.mapAnchor.SidewalkEdge(gm.PlayerS + ahead, -1f) + 0.85f), out _);
            p._body = ChunkyCharacter.Create(go.transform, CharacterLook.Officer);
            Transform hand = p._body.HandSegment(1);
            Material red = CyclawPalette.GetLitMaterial("RedWand", CyclawPalette.DangerRed, 0.5f, 0f, CyclawPalette.DangerRed * 2.5f);
            ChunkyCharacter.Part("Wand", PrimitiveType.Capsule, hand, new Vector3(0, -0.34f, 0.22f), new Vector3(0.07f, 0.25f, 0.07f), red, Quaternion.Euler(80, 0, 0));
            var cone = new GameObject("FlyingCone") { layer = CyclawLayers.Ragdoll };
            cone.transform.position = go.transform.position + Vector3.up * 1.1f + go.transform.right * 0.5f;
            ConeZone.BuildConeVisual(cone.transform);
            cone.AddComponent<CapsuleCollider>().radius = 0.15f;
            var rb = cone.AddComponent<Rigidbody>();
            rb.linearVelocity = new Vector3(Random.Range(-1.5f, 1.5f), 5.5f, Random.Range(-1.5f, 1.5f));
            rb.angularVelocity = Random.insideUnitSphere * 9f;
            Destroy(cone, 4f);
            p.Update();
        }

        private void Update()
        {
            _t += Time.deltaTime;
            if (_t > 2.6f) { Destroy(gameObject); return; }
            Vector3 to = _player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to, Vector3.up);
            float pop = _t < 0.22f ? Mathf.Lerp(0.05f, 1.18f, _t / 0.22f) : _t < 0.34f ? Mathf.Lerp(1.18f, 1f, (_t - 0.22f) / 0.12f) : _t > 2.35f ? Mathf.Max(0.02f, (2.6f - _t) / 0.25f) : 1f;
            transform.localScale = new Vector3(2f - Mathf.Clamp(pop, 0.2f, 1.2f), 1f, 2f - Mathf.Clamp(pop, 0.2f, 1.2f)) * pop;
            _body.transform.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(_t * 8f)) * 0.16f, 0);
            _body.PoseIdle(_t * 2f);
            float w = Mathf.Sin(_t * 13f);
            _body.PoseArmLocal(1, _body.ShoulderLocal(1) + new Vector3(0.18f + w * 0.25f, 0.42f, 0.22f), Vector3.right);
            _body.PoseArmLocal(-1, _body.ShoulderLocal(-1) + new Vector3(0.06f, 0.16f, 0.30f), Vector3.left);
        }
    }

    public class StageGoalArch : RouteZone
    {
        private bool _cleared;
        private Transform _ring;
        private readonly List<Transform> _flags = new List<Transform>();

        public void Setup(CyclawGameManager gm)
        {
            Init(gm, gm.mapAnchor.ActiveRouteLength - 4f);
            Material blue = CyclawPalette.GetLitMaterial("GoalBlue", CyclawPalette.BrandBlue, 0.5f);
            Material white = CyclawPalette.GetLitMaterial("ConeWhite", Color.white, 0.5f);
            Material gold = CyclawPalette.GetLitMaterial("GoalGold", CyclawPalette.AccentGold, 0.4f, 0f, CyclawPalette.AccentGold * 1.1f);
            foreach (float x in new[] { -6.6f, 6.6f })
            {
                for (int i = 0; i < 6; i++) CyclawMesh.Box("Pillar", transform, new Vector3(x, 0.45f + i * 0.9f, 0), new Vector3(0.6f, 0.92f, 0.6f), 0.16f, i % 2 == 0 ? blue : white);
                ChunkyCharacter.Part("Ball", PrimitiveType.Sphere, transform, new Vector3(x, 5.75f, 0), Vector3.one * 0.8f, gold);
                var c = new GameObject("PillarCol").AddComponent<BoxCollider>();
                c.transform.SetParent(transform, false); c.transform.localPosition = new Vector3(x, 2.5f, 0); c.size = new Vector3(0.6f, 5f, 0.6f);
            }
            CyclawMesh.Box("Beam", transform, new Vector3(0, 5.2f, 0), new Vector3(13f, 1.9f, 0.35f), 0.15f, blue);
            CyclawMesh.Quad("Banner", transform, new Vector3(0, 5.2f, -0.19f), new Vector2(9.4f, 1.76f), "goal", false, true);
            for (int i = 0; i < 12; i++)
            {
                Transform f = CyclawMesh.Box("Flag", transform, new Vector3(-5.5f + i, 4.05f, 0), new Vector3(0.5f, 0.55f, 0.03f), 0.012f, i % 3 == 0 ? gold : i % 3 == 1 ? white : CyclawPalette.GetLitMaterial("FlagRed", CyclawPalette.DangerRed, 0.3f), 1f, 1f, Quaternion.Euler(0, 0, 180));
                _flags.Add(f);
            }
            // Floating pin, visible from far away
            _ring = new GameObject("Pin").transform;
            _ring.SetParent(transform, false);
            _ring.localPosition = new Vector3(0, 9.4f, 0);
            CyclawMesh.Box("PinBody", _ring, Vector3.zero, new Vector3(1.7f, 2.0f, 0.5f), 0.24f, gold, 1f, 1f);
            CyclawMesh.Box("PinTip", _ring, new Vector3(0, -1.55f, 0), new Vector3(1.6f, 1.3f, 0.5f), 0.1f, gold, 0.1f, 0.5f, Quaternion.Euler(0, 0, 180));
            CyclawMesh.Box("PinDot", _ring, new Vector3(0, 0.1f, 0), new Vector3(0.75f, 0.75f, 0.62f), 0.2f, white);
        }

        private void Update()
        {
            _ring.localRotation = Quaternion.Euler(0, Time.time * 70f, 0);
            _ring.localPosition = new Vector3(0, 9.4f + Mathf.Sin(Time.time * 2.4f) * 0.3f, 0);
            for (int i = 0; i < _flags.Count; i++) _flags[i].localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 3f + i * 0.7f) * 16f, 0, 180);
            if (_cleared || Gm == null || Gm.State != GameState.Playing || Player.IsCrashed) return;
            if (FrontS > S && Mathf.Abs(Gm.PlayerLateral) < 8f)
            {
                _cleared = true;
                Confetti.Burst(transform.position + Vector3.up * 5f, transform.right);
                Gm.CompleteCurrentStage();
            }
        }
    }

    public static class Confetti
    {
        public static void Burst(Vector3 pos, Vector3 right)
        {
            string[] cols = { "#FFCA3A", "#E63946", "#1D6FE2", "#2FB573", "#F28CA6" };
            for (int k = 0; k < 2; k++)
            {
                var g = new GameObject("Confetti");
                g.transform.position = pos + right * (k == 0 ? -4.5f : 4.5f);
                g.transform.rotation = Quaternion.LookRotation(Vector3.up + right * (k == 0 ? 0.4f : -0.4f));
                var ps = g.AddComponent<ParticleSystem>();
                ps.Stop();
                var m = ps.main;
                m.duration = 0.4f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f); m.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
                m.gravityModifier = 0.55f; m.startRotation3D = true; m.maxParticles = 260; m.useUnscaledTime = true;
                m.startRotationX = m.startRotationY = m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                var grad = new Gradient { mode = GradientMode.Fixed };
                var keys = new GradientColorKey[cols.Length];
                for (int i = 0; i < cols.Length; i++) keys[i] = new GradientColorKey(CyclawPalette.Hex(cols[i]), (i + 1f) / cols.Length);
                grad.SetKeys(keys, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
                m.startColor = new ParticleSystem.MinMaxGradient(grad) { mode = ParticleSystemGradientMode.RandomColor };
                var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 130) });
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 32f; sh.radius = 0.4f;
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
                rot.x = rot.y = rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 3f; lim.dampen = 0.08f;
                var r = g.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = CyclawMesh.RoundedBox(new Vector3(1f, 0.6f, 0.06f), 0.02f);
                r.sharedMaterial = CyclawPalette.ParticleMaterial;
                ps.Play();
                Object.Destroy(g, 5f);
            }
        }
    }
}
