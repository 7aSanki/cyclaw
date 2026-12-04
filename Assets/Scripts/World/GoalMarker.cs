using UnityEngine;

namespace Cyclaw
{
    /// <summary>The destination: a small glowing circle on the ground. Ride into it and you are there.</summary>
    public class GoalMarker : MonoBehaviour
    {
        public const float Radius = 1.4f;
        private const float Height = 1.5f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static Mesh _wall, _disc;
        private Material _wallMat, _discMat;
        private Transform _wallT;

        /// <summary>Lies on the ground at this point, also on a slope.</summary>
        public static GoalMarker Create(Transform parent, Vector3 at, KoganeiMapAnchor map)
        {
            float Y(Vector3 q) { q.y += 8f; return map.RoadY(q, 24f, out float y) ? y : at.y; }
            at.y = Y(at);
            Vector3 n = Vector3.Cross(new Vector3(0, Y(at + Vector3.forward) - Y(at - Vector3.forward), 2f), new Vector3(2f, Y(at + Vector3.right) - Y(at - Vector3.right), 0)).normalized;
            if (n.y < 0.85f) n = Vector3.up;
            var m = new GameObject("GoalMarker").AddComponent<GoalMarker>();
            m.transform.SetParent(parent, false);
            m.transform.SetPositionAndRotation(at + n * 0.05f, Quaternion.FromToRotation(Vector3.up, n));
            m.Build();
            return m;
        }

        public bool Contains(Vector3 p)
        {
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 3f && d.x * d.x + d.z * d.z < (Radius + 0.45f) * (Radius + 0.45f);
        }

        private void Build()
        {
            if (_wall == null) Meshes();
            var sh = Resources.Load<Shader>("Cyclaw/CyclawMarker");
            _wallMat = new Material(sh); _discMat = new Material(sh); _discMat.SetFloat("_Flat", 1f);
            _wallT = Part("Glow", _wall, _wallMat); Part("Disc", _disc, _discMat);
        }

        private Transform Part(string name, Mesh mesh, Material mat)
        {
            var g = new GameObject(name); g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return g.transform;
        }

        private static void Meshes()
        {
            const int N = 48;
            var v = new Vector3[(N + 1) * 2]; var uv = new Vector2[v.Length]; var t = new int[N * 6];
            for (int i = 0; i <= N; i++)
            {
                float a = i * Mathf.PI * 2f / N; var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Radius;
                v[i * 2] = p; v[i * 2 + 1] = p + Vector3.up * Height; uv[i * 2] = new Vector2((float)i / N, 0); uv[i * 2 + 1] = new Vector2((float)i / N, 1);
                if (i == N) break;
                int k = i * 2, j = i * 6; t[j] = k; t[j + 1] = k + 1; t[j + 2] = k + 2; t[j + 3] = k + 2; t[j + 4] = k + 1; t[j + 5] = k + 3;
            }
            _wall = new Mesh { name = "MarkerWall", vertices = v, uv = uv, triangles = t }; _wall.RecalculateBounds();
            float r = Radius;
            _disc = new Mesh { name = "MarkerDisc", vertices = new[] { new Vector3(-r, 0, -r), new Vector3(-r, 0, r), new Vector3(r, 0, r), new Vector3(r, 0, -r) }, uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            _disc.RecalculateBounds();
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance; var cam = Camera.main;
            if (gm == null || cam == null) return;
            _wallT.localScale = new Vector3(1f, 0.92f + 0.08f * Mathf.Sin(Time.time * 2.6f), 1f);
            // Not in the way when the camera is nearly inside it
            float near = Mathf.Clamp01((Vector3.Distance(cam.transform.position, transform.position) - Radius) / 2.5f);
            Color c = CyclawPalette.Hex("#FFA400") * (gm.CurrentStage != null && gm.CurrentStage.isNightMode ? 1.0f : 1.25f);
            c.a = 1f; _discMat.SetColor(ColorId, c); c.a = near; _wallMat.SetColor(ColorId, c);
        }

        private void OnDestroy() { Destroy(_wallMat); Destroy(_discMat); }
    }
}
