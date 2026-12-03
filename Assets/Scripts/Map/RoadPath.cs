using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>Distance-parameterised polyline with rounded tangents, used by cars and pedestrians.</summary>
    public class RoadPath
    {
        private readonly List<Vector3> _p = new List<Vector3>();
        private readonly List<float> _len = new List<float>();
        public float Length { get; private set; }
        public bool Valid => _p.Count >= 2;

        public RoadPath(IEnumerable<Vector3> points)
        {
            foreach (var q in points)
            {
                if (_p.Count > 0)
                {
                    float d = Flat(q - _p[_p.Count - 1]).magnitude;
                    if (d < 0.05f) continue;
                    Length += d;
                }
                _p.Add(q);
                _len.Add(Length);
            }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private Vector3 Raw(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int lo = 0, hi = _len.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (_len[m] <= s) lo = m; else hi = m; }
            return Vector3.Lerp(_p[lo], _p[hi], (s - _len[lo]) / Mathf.Max(0.001f, _len[hi] - _len[lo]));
        }

        /// <summary>Point at distance s, shifted sideways (+ = right of travel direction).</summary>
        public Vector3 Sample(float s, float lateral, out Vector3 forward)
        {
            float w = 3.5f;
            Vector3 a = Raw(s - w), b = Raw(s + w), c = Raw(s);
            forward = Flat(b - a).normalized;
            // Average the corner so cars do not snap at polyline vertices
            Vector3 smooth = s > w && s < Length - w ? (a + b + c * 2f) * 0.25f : c;
            return smooth + Vector3.Cross(Vector3.up, forward) * lateral;
        }

        /// <summary>Distance along the path closest to a world point.</summary>
        public float Project(Vector3 p, out float off)
        {
            float best = float.MaxValue, at = 0f;
            for (int i = 0; i < _p.Count - 1; i++)
            {
                Vector3 ab = Flat(_p[i + 1] - _p[i]), ap = Flat(p - _p[i]);
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude)), d = (ap - ab * t).sqrMagnitude;
                if (d < best) { best = d; at = Mathf.Lerp(_len[i], _len[i + 1], t); }
            }
            off = Mathf.Sqrt(best);
            return at;
        }
    }

    /// <summary>Small procedural meshes that keep the world soft-edged instead of boxy.</summary>
    public static class CyclawMesh
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        /// <summary>Box with rounded edges. The top can be narrowed to make car cabins, cones, etc.</summary>
        public static Mesh RoundedBox(Vector3 size, float radius, float topScaleX = 1f, float topScaleZ = 1f)
        {
            string key = $"{size}|{radius:F3}|{topScaleX:F2}|{topScaleZ:F2}";
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null) return cached;

            const int seg = 8;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 half = size * 0.5f;
            radius = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.98f);
            Vector3 inner = half - Vector3.one * radius;
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 d in dirs)
            {
                Vector3 u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(d, u);
                int b = v.Count;
                for (int i = 0; i <= seg; i++)
                for (int j = 0; j <= seg; j++)
                {
                    float a = Edge(i, seg, Axis(half, u), radius), c = Edge(j, seg, Axis(half, w), radius);
                    Vector3 p = d * Axis(half, d) + u * a + w * c;
                    Vector3 core = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 nn = (p - core).normalized;
                    Vector3 q = core + nn * radius;
                    float h = Mathf.InverseLerp(-half.y, half.y, q.y);
                    q.x *= Mathf.Lerp(1f, topScaleX, h);
                    q.z *= Mathf.Lerp(1f, topScaleZ, h);
                    v.Add(q); n.Add(nn); uv.Add(new Vector2((float)j / seg, (float)i / seg));
                }
                for (int i = 0; i < seg; i++)
                for (int j = 0; j < seg; j++)
                {
                    int k = b + i * (seg + 1) + j;
                    t.Add(k); t.Add(k + seg + 1); t.Add(k + 1);
                    t.Add(k + 1); t.Add(k + seg + 1); t.Add(k + seg + 2);
                }
            }
            var m = new Mesh { name = "RoundedBox" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            // Winding check once against the stored normals
            Vector3 fn = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);
            if (Vector3.Dot(fn, n[t[0]]) < 0f) { for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.SetTriangles(t, 0); }
            m.RecalculateBounds();
            Cache[key] = m;
            return m;
        }

        private static float Axis(Vector3 half, Vector3 d) => Mathf.Abs(Vector3.Dot(half, d));

        // Puts three of the eight grid steps into each rounded edge
        private static float Edge(int i, int seg, float half, float r)
        {
            float[] e = { -1f, -0.72f, -0.36f, 0f };
            if (i <= 3) return -half + r * (1f + e[i]);
            if (i >= seg - 3) return half - r * (1f + e[seg - i]);
            return 0f;
        }

        public static Transform Box(string name, Transform parent, Vector3 pos, Vector3 size, float radius, Material mat, float topX = 1f, float topZ = 1f, Quaternion? rot = null)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot ?? Quaternion.identity;
            g.AddComponent<MeshFilter>().sharedMesh = RoundedBox(size, radius, topX, topZ);
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return g.transform;
        }

        /// <summary>Flat textured decal / sign. Faces +Y when onGround, otherwise -Z (toward an approaching rider).</summary>
        public static Transform Quad(string name, Transform parent, Vector3 pos, Vector2 size, string texture, bool onGround, bool emissive = false)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
            g.name = name;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = onGround ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            g.transform.localScale = new Vector3(size.x, size.y, 1);
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = CyclawPalette.GetTexturedMaterial(texture, emissive);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (texture.StartsWith("sign_") && !texture.EndsWith("_back"))
                Quad(name + "Back", parent, pos + new Vector3(0, 0, 0.012f), size, texture + "_back", false); // bare metal from behind
            return g.transform;
        }
    }
}
