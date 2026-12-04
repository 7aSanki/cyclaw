using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Second half of "Cyclaw/Polish Koganei Scene": the real town around the courses (from Tools/Town/koganei_town.txt),
    /// the dressed Tohachi-doro, and the two shops there with their shared car park, on their surveyed footprints.
    /// </summary>
    public static partial class CyclawPolish
    {
        private const string Shops = "Assets/Art/Map/Shops", TownFile = "Tools/Town/koganei_town.txt";
        private static Vector2 V(float x, float z) => new Vector2(x, z);
        private static readonly Vector2[] AsahiPlan = { V(571.0f, 545.3f), V(556.7f, 548.6f), V(561.2f, 568.9f), V(575.5f, 565.6f) };
        private static readonly Vector2[] SevenPlan = { V(553.4f, 555.7f), V(538.5f, 559.4f), V(541.4f, 571.9f), V(556.3f, 568.3f) };
        private static readonly Vector2[] LotPlan = { V(536.9f, 520.6f), V(569.3f, 524.8f), V(571.4f, 545.0f), V(556.8f, 548.4f), V(558.2f, 555.0f), V(553.6f, 555.6f), V(538.4f, 559.3f), V(537.4f, 545.0f) };

        private static bool In(Vector2 p, IList<Vector2> r)
        {
            bool c = false;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                if (r[i].y > p.y != r[j].y > p.y && p.x < (r[j].x - r[i].x) * (p.y - r[i].y) / (r[j].y - r[i].y) + r[i].x) c = !c;
            return c;
        }

        private static float Edge2(Vector2 p, IList<Vector2> r)
        {
            float best = 1e9f;
            for (int i = 0; i < r.Count; i++)
            {
                Vector2 a = r[i], ab = r[(i + 1) % r.Count] - a, ap = p - a;
                best = Mathf.Min(best, (ap - ab * Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude))).magnitude);
            }
            return best;
        }

        private static Vector2 Mid(IEnumerable<Vector2> r) { Vector2 c = Vector2.zero; int n = 0; foreach (var p in r) { c += p; n++; } return c / Mathf.Max(1, n); }

        private static readonly RaycastHit[] Down = new RaycastHit[24];

        private static float TerrainY(float x, float z, float fallback = 4.5f)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(x, 90f, z), Vector3.down, Down, 140f, CyclawLayers.WorldMask);
            float y = float.MinValue;
            for (int i = 0; i < n; i++) if (Down[i].collider.name.StartsWith("Terrain")) y = Mathf.Max(y, Down[i].point.y);
            return y > -100f ? y : fallback;
        }

        /// <summary>Highest paved surface or terrain, ignoring everything that stands on it.</summary>
        private static float GroundAt(float x, float z, out bool street)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(x, 90f, z), Vector3.down, Down, 140f, CyclawLayers.WorldMask);
            float y = float.MinValue; street = false;
            for (int i = 0; i < n; i++)
            {
                string s = Down[i].collider.name;
                bool st = s.Contains("Street") && !s.Contains("light") || s.Contains("_Road") || s.Contains("Kaido_Main") || s.Contains("Junction") || s.Contains("BikeLane") || s.Contains("Sidewalk");
                if (!st && !s.StartsWith("Terrain") && !s.Contains("ShopLot")) continue;
                y = Mathf.Max(y, Down[i].point.y);
                street |= st;
            }
            return y > -100f ? y : 4.5f;
        }

        // ------------------------------------------------------------ what the simple map had and the real town replaces
        private static readonly List<List<Vector2>> Kept = new List<List<Vector2>>();

        private static void CutOldBuildings()
        {
            Kept.Clear();
            foreach (string n in new[] { "STAGE1_Landmark_CycleBaseAsahi_Sign", "STAGE1_Landmark_CycleBaseAsahi_Glass" }) { var t = Find(n); if (t != null) t.gameObject.SetActive(false); }
            var cut = new List<Bounds>();
            bool Gone(Bounds b)
            {
                var c = V(b.center.x, b.center.z);
                if (In(c, LotPlan) || In(c, AsahiPlan) || In(c, SevenPlan) || Edge2(c, AsahiPlan) < 4f || Edge2(c, SevenPlan) < 3f) return true;
                if (CyclawKitImport.Load() != null) return true; // surveyed houses with real fronts stand here instead
                // Away from the courses the survey data is better than the old blocks
                return !Project(b.center, 46f, out _, out _, out _, out _);
            }
            foreach (var mf in Find("GRP_Background").GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("GSI_Buildings")) continue;
                var isl = Islands(Original(mf), mf.transform.localToWorldMatrix);
                var drop = new HashSet<int>();
                foreach (var i in isl)
                {
                    if (Gone(i.b)) { foreach (int v in i.verts) drop.Add(v); cut.Add(i.b); }
                }
                Filter(mf, drop);
            }
            var details = Find("Corridor_Buildings_Architectural_Details");
            if (details != null)
            {
                var mf = details.GetComponent<MeshFilter>();
                var grid = cut.GroupBy(b => Vector2Int.FloorToInt(V(b.center.x, b.center.z) / 60f)).ToDictionary(g => g.Key, g => g.ToList());
                var drop = new HashSet<int>();
                foreach (var i in Islands(Original(mf), mf.transform.localToWorldMatrix))
                {
                    var k = Vector2Int.FloorToInt(V(i.b.center.x, i.b.center.z) / 60f);
                    bool hit = false;
                    for (int dx = -1; dx <= 1 && !hit; dx++) for (int dz = -1; dz <= 1 && !hit; dz++)
                        if (grid.TryGetValue(k + new Vector2Int(dx, dz), out var l))
                            foreach (var b in l) { var e = b; e.Expand(1.2f); if (e.Contains(i.b.center)) { hit = true; break; } }
                    if (hit) foreach (int v in i.verts) drop.Add(v);
                }
                Filter(mf, drop);
            }
            // The flat shop fronts and window trims belonged to those blocks
            if (CyclawKitImport.Load() != null)
                foreach (string n in new[] { "Kaido_ShopFronts_Glass", "Kaido_ShopFronts_Signs", "Corridor_Buildings_Architectural_Details" }) { var t = Find(n); if (t != null) t.gameObject.SetActive(false); }
            Physics.SyncTransforms();

            // Outlines of everything that stays, so the town is not built into it
            foreach (var mf in _anchor.mapRoot.GetComponentsInChildren<MeshFilter>())
            {
                string n = mf.name;
                if (!mf.GetComponent<Renderer>().enabled || new[] { "Terrain", "Road", "Sidewalk", "Street", "Lane", "Junction", "Centerline", "Cross", "River", "Fence", "Tree", "Pole", "Parking", "Details", "Guardrail", "Line", "Sign" }.Any(n.Contains)) continue;
                foreach (var i in Islands(mf.sharedMesh, mf.transform.localToWorldMatrix))
                {
                    if (i.b.size.y < 2.0f || Mathf.Max(i.b.size.x, i.b.size.z) < 2.5f || i.b.size.x * i.b.size.z > 30000f) continue;
                    var v = mf.sharedMesh.vertices; Matrix4x4 m = mf.transform.localToWorldMatrix;
                    Kept.Add(Hull(i.verts.Select(q => { Vector3 w = m.MultiplyPoint3x4(v[q]); return V(w.x, w.z); })));
                }
            }
            Debug.Log($"[CyclawPolish] old blocks removed: {cut.Count}, kept: {Kept.Count}");
            if (CyclawKitImport.Load() != null) Placeholders();
        }

        // While hedges, rails and trees look for room, the surveyed houses beside the courses stand there as plain boxes
        private static void Placeholders()
        {
            var root = new GameObject("TmpHouses").transform; root.SetParent(_root, false);
            int n = 0;
            foreach (string line in File.ReadAllLines(TownFile))
            {
                if (line[0] != 'B') continue;
                string[] w = line.Split(' ');
                var p = new List<Vector2>(); for (int i = 4; i + 1 < w.Length; i += 2) p.Add(V(float.Parse(w[i], CultureInfo.InvariantCulture), float.Parse(w[i + 1], CultureInfo.InvariantCulture)));
                Vector2 c = Mid(p);
                if (!Project(new Vector3(c.x, 5f, c.y), 75f, out _, out _, out _, out _) || Kept.Any(r => r.Count > 2 && (In(c, r) || In(Mid(r), p)))) continue;
                Vector2 u = Vector2.right; float best = float.MaxValue, a = 0, b = 0; Vector2 mid = c;
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 d = p[(i + 1) % p.Count] - p[i]; if (d.sqrMagnitude < 1f) continue; d.Normalize(); Vector2 e = V(-d.y, d.x);
                    float x0 = p.Min(q => Vector2.Dot(q, d)), x1 = p.Max(q => Vector2.Dot(q, d)), y0 = p.Min(q => Vector2.Dot(q, e)), y1 = p.Max(q => Vector2.Dot(q, e));
                    if ((x1 - x0) * (y1 - y0) < best) { best = (x1 - x0) * (y1 - y0); u = d; a = x1 - x0; b = y1 - y0; mid = d * ((x0 + x1) * 0.5f) + e * ((y0 + y1) * 0.5f); }
                }
                var g = new GameObject("Building_Tmp"); g.transform.SetParent(root, false);
                g.transform.SetPositionAndRotation(new Vector3(mid.x, TerrainY(mid.x, mid.y), mid.y), Quaternion.LookRotation(new Vector3(-u.y, 0, u.x)));
                var box = g.AddComponent<BoxCollider>(); box.center = new Vector3(0, 3f, 0); box.size = new Vector3(a, 6.4f, b);
                n++;
            }
            Physics.SyncTransforms();
            Debug.Log($"[CyclawPolish] houses beside the courses: {n}");
        }

        private static Mesh Original(MeshFilter mf)
        {
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(mf);
            return src != null ? src.sharedMesh : mf.sharedMesh;
        }

        private static void Filter(MeshFilter mf, HashSet<int> drop)
        {
            Mesh src = Original(mf);
            if (drop.Count == 0) { mf.sharedMesh = src; return; }
            Vector3[] v = src.vertices, n = src.normals; Vector2[] uv = src.uv;
            var map = new int[v.Length]; var ov = new List<Vector3>(); var on = new List<Vector3>(); var ou = new List<Vector2>();
            for (int i = 0; i < v.Length; i++) { map[i] = -1; if (drop.Contains(i)) continue; map[i] = ov.Count; ov.Add(v[i]); on.Add(n[i]); if (uv.Length > 0) ou.Add(uv[i]); }
            mf.gameObject.SetActive(ov.Count > 0);
            if (ov.Count == 0) return;
            var m = new Mesh { indexFormat = src.indexFormat, subMeshCount = src.subMeshCount };
            m.SetVertices(ov); m.SetNormals(on); if (ou.Count > 0) m.SetUVs(0, ou);
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s); var o = new List<int>(t.Length);
                for (int i = 0; i < t.Length; i += 3) if (map[t[i]] >= 0 && map[t[i + 1]] >= 0 && map[t[i + 2]] >= 0) { o.Add(map[t[i]]); o.Add(map[t[i + 1]]); o.Add(map[t[i + 2]]); }
                m.SetTriangles(o, s);
            }
            m.RecalculateBounds(); m.RecalculateTangents();
            mf.sharedMesh = Save(m, "Cut_" + mf.name);
            var c = mf.GetComponent<MeshCollider>();
            if (c != null) { c.sharedMesh = null; c.sharedMesh = mf.sharedMesh; }
        }

        private static List<Vector2> Hull(IEnumerable<Vector2> pts)
        {
            var p = pts.Distinct().OrderBy(q => q.x).ThenBy(q => q.y).ToList();
            if (p.Count < 3) return p;
            float X(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            var h = new List<Vector2>();
            foreach (var q in p) { while (h.Count > 1 && X(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
            int lo = h.Count + 1;
            for (int i = p.Count - 2; i >= 0; i--) { while (h.Count >= lo && X(h[h.Count - 2], h[h.Count - 1], p[i]) <= 0) h.RemoveAt(h.Count - 1); h.Add(p[i]); }
            h.RemoveAt(h.Count - 1);
            return h;
        }

        // ------------------------------------------------------------ ground
        private static void TownGround()
        {
            Texture2D ground = Tex("town_ground", true);
            var dem = Find("Terrain_Koganei_GoogleMaps_DEM");
            if (dem != null)
            {
                Material m = dem.GetComponent<Renderer>().sharedMaterial;
                Vector3 s = dem.GetComponent<Renderer>().bounds.size;
                m.SetTexture("_BaseMap", ground); m.SetColor("_BaseColor", Color.white);
                m.SetTextureScale("_BaseMap", new Vector2(Mathf.Round(s.x / 34f), Mathf.Round(s.z / 34f)));
                m.DisableKeyword("_DETAIL_MULX2"); m.SetTexture("_DetailAlbedoMap", null);
                EditorUtility.SetDirty(m);
            }
            // The survey grid ends at x = 633; Tohachi-doro and its houses carry on
            const float step = 15f;
            int nx = 26, nz = 137; float x0 = 629f, z0 = -995f;
            var y = new float[nx, nz];
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                float x = x0 + i * step, z = z0 + j * step;
                if (i == 0) { y[i, j] = TerrainY(x, z, 5f) - 0.02f; continue; }
                float sum = 0f; int c = 0;
                for (int k = 0; k < 25; k++)
                {
                    float a = k * 2.4f, r = k * 1.7f;
                    float g = GroundAt(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r, out bool st);
                    if (st) { sum += g; c++; }
                }
                y[i, j] = c > 0 ? sum / c - 0.20f : float.NaN;
            }
            for (int pass = 0; pass < 40; pass++)
                for (int i = 1; i < nx; i++) for (int j = 0; j < nz; j++)
                    if (float.IsNaN(y[i, j])) { float a = y[i - 1, j], b = j > 0 ? y[i, j - 1] : a; y[i, j] = float.IsNaN(a) ? b : float.IsNaN(b) ? a : (a + b) * 0.5f; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) { v.Add(new Vector3(x0 + i * step, float.IsNaN(y[i, j]) ? 5f : y[i, j], z0 + j * step)); uv.Add(new Vector2(i, j) * (step / 34f)); }
            for (int i = 0; i < nx - 1; i++) for (int j = 0; j < nz - 1; j++) { int k = i * nz + j; t.AddRange(new[] { k, k + 1, k + nz + 1, k, k + nz + 1, k + nz }); }
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = Solid("Terrain_TownWest", Save(mesh, "Terrain_TownWest"), SaveMat("TownGround", CyclawPalette.GetUrpLitShader(), m => { m.SetTexture("_BaseMap", ground); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.05f); }), _root);
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Physics.SyncTransforms();
        }

        private static Texture2D Tex(string name, bool tile = false)
        {
            string path = $"{Shops}/{name}.png";
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            var wrap = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (imp != null && (imp.wrapMode != wrap || imp.anisoLevel != 8)) { imp.wrapMode = wrap; imp.anisoLevel = 8; imp.maxTextureSize = 2048; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static GameObject Solid(string name, Mesh mesh, Material mat, Transform parent, bool collider = true)
        {
            var g = new GameObject(name) { isStatic = true };
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) g.AddComponent<MeshCollider>().sharedMesh = mesh;
            return g;
        }

        // ------------------------------------------------------------ Tohachi-doro
        // x, north kerb, median north, median south, south kerb (measured on the road mesh)
        private static readonly float[,] Cross =
        {
            { 390, 487.9f, 499.4f, 502.1f, 513.6f }, { 405, 487.5f, 499.0f, 501.6f, 513.1f }, { 420, 487.3f, 498.8f, 501.2f, 512.7f }, { 435, 487.1f, 498.6f, 500.9f, 512.4f }, { 450, 486.9f, 498.4f, 500.6f, 512.1f },
            { 465, 486.7f, 498.2f, 500.5f, 512.0f }, { 480, 487.0f, 498.5f, 501.1f, 512.6f }, { 495, 487.7f, 499.2f, 502.1f, 513.7f }, { 510, 488.5f, 500.0f, 503.2f, 514.7f }, { 525, 489.9f, 501.4f, 504.6f, 516.2f },
            { 540, 491.9f, 503.5f, 506.3f, 517.9f }, { 555, 494.5f, 506.4f, 508.1f, 519.7f }, { 570, 498.2f, 509.9f, 510.0f, 521.7f }, { 585, 502.0f, 512.9f, 513.0f, 523.9f }, { 600, 505.7f, 516.5f, 516.6f, 527.4f },
            { 615, 510.2f, 520.7f, 520.8f, 531.4f }, { 630, 514.7f, 525.2f, 525.3f, 535.9f }, { 645, 519.5f, 530f, 530.1f, 540.8f }, { 660, 524.8f, 535.6f, 535.7f, 546.6f }
        };
        private static float K(int col, float x)
        {
            for (int i = 0; i < Cross.GetLength(0) - 1; i++)
                if (x <= Cross[i + 1, 0]) return Mathf.Lerp(Cross[i, col], Cross[i + 1, col], (x - Cross[i, 0]) / (Cross[i + 1, 0] - Cross[i, 0]));
            return Cross[Cross.GetLength(0) - 1, col];
        }

        private static bool Driveway(float x) => x > 549.2f && x < 562.2f;

        private static void Tohachi()
        {
            var parent = new GameObject("Tohachi").transform;
            parent.SetParent(_root, false);
            Material walk = MapMat("Mat_Tex_Sidewalk_JP"), kerb = Lit("KerbStone", "#BDB7AB", 0.15f);
            var rng = new Random(18);

            foreach (int side in new[] { 1, -1 }) // 1 = south (shops), -1 = north
            {
                int col = side > 0 ? 4 : 1;
                var run = new List<(Vector3 i, Vector3 o)>(); int part = 0;
                void Flush()
                {
                    if (run.Count > 2)
                    {
                        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); float along = 0f;
                        for (int k = 0; k < run.Count; k++)
                        {
                            if (k > 0) along += (run[k].i - run[k - 1].i).magnitude;
                            v.Add(run[k].i + Vector3.down * 0.45f); v.Add(run[k].i); v.Add(run[k].o); v.Add(run[k].o + Vector3.down * 0.45f);
                            foreach (float u in new[] { -0.2f, 0f, 2.7f, 2.9f }) uv.Add(new Vector2(u, along) * 0.5f);
                        }
                        for (int k = 0; k < run.Count - 1; k++)
                            for (int c = 0; c < 3; c++)
                            {
                                int a = k * 4 + c;
                                if (side > 0) t.AddRange(new[] { a, a + 1, a + 5, a, a + 5, a + 4 }); else t.AddRange(new[] { a, a + 5, a + 1, a, a + 4, a + 5 });
                            }
                        var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
                        if (m.normals[1].y < 0f) { m.SetTriangles(m.triangles.Reverse().ToArray(), 0); m.RecalculateNormals(); }
                        Solid($"Tohachi_Sidewalk_{(side > 0 ? "S" : "N")}{part}", Save(m, $"Tohachi_Sidewalk_{(side > 0 ? "S" : "N")}{part}"), walk, parent);
                    }
                    run.Clear(); part++;
                }
                var rows = new List<(float x, bool ok, Vector3 i, Vector3 o)>();
                for (float x = 390f; x <= 658f; x += 1.5f)
                {
                    float z = K(col, x), dz = (K(col, x + 2f) - K(col, x - 2f)) / 4f;
                    Vector3 n = new Vector3(-dz, 0, 1).normalized * side;
                    Vector3 i = new Vector3(x, 0, z) + n * 0.06f, o = i + n * 2.7f, mid = i + n * 1.5f;
                    float y = GroundAt(i.x - n.x * 0.7f, i.z - n.z * 0.7f, out _) + (side > 0 && Driveway(x) ? 0.035f : 0.13f);
                    i.y = o.y = y;
                    GroundAt(mid.x, mid.z, out bool st);
                    GroundAt(o.x, o.z, out bool st2);
                    rows.Add((x, !st && !st2, i, o));
                }
                foreach (var r in rows) { if (r.ok) run.Add((r.i, r.o)); else Flush(); }
                Flush();
            }
            Physics.SyncTransforms();

            // Median: raised kerb, clipped hedge, trees; open at the junction beside the shop
            TreeAssets();
            Material hedge = SaveMat("Hedge", Shader.Find("Cyclaw/Foliage"), m => { });
            Mesh hedgeMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Gen}/HedgeMesh.asset"), cube = Cube();
            var batch = new Batch();
            var boxes = new List<(string, Vector3, Quaternion, Vector3, Vector3)>();
            for (float x = 404f; x < 559f; x += 2.6f)
            {
                if (x > 520f && x < 537f || x > 423f && x < 430f) continue;
                float a = K(2, x), b = K(3, x), w = b - a - 0.5f;
                if (w < 1.0f) continue;
                Vector3 p = new Vector3(x, GroundAt(x, a - 0.7f, out _), (a + b) * 0.5f), q = new Vector3(x + 2.6f, 0, (K(2, x + 2.6f) + K(3, x + 2.6f)) * 0.5f);
                Quaternion r = Quaternion.LookRotation(Vector3.Cross(new Vector3(q.x - p.x, 0, q.z - p.z), Vector3.up));
                batch.Add(kerb, cube, Matrix4x4.TRS(p + Vector3.up * 0.05f, r, new Vector3(2.72f, 0.22f, w)));
                batch.Add(hedge, hedgeMesh, Matrix4x4.TRS(p + Vector3.up * 0.12f, r, new Vector3(0.80f, 0.85f, w * 0.75f)));
                boxes.Add(("MedianHedge", p, r, new Vector3(0, 0.5f, 0), new Vector3(2.6f, 1.2f, w)));
            }
            batch.Bake(parent, "Tohachi_Median");

            var trees = new GameObject("TohachiTrees").transform; trees.SetParent(parent, false);
            void T(float x, float z, float s) { Vector3 p = new Vector3(x, 0, z); p.y = GroundAt(x, z, out _); if (!Physics.CheckCapsule(p + Vector3.up * 0.8f, p + Vector3.up * 3f, 0.4f, CyclawLayers.WorldMask)) Tree(trees, p, rng, s, true); }
            for (float x = 410f; x < 557f; x += 15f) if (!(x > 512f && x < 540f)) T(x, (K(2, x) + K(3, x)) * 0.5f, 1.15f);
            for (float x = 400f; x < 655f; x += 13f)
            {
                T(x, K(1, x) - 2.35f, 1.1f);
                if (!(x > 438f && x < 480f && x > 466f) && !(x > 505f && x < 541f) && !(x > 534f && x < 566f) && !(x > 418f && x < 432f)) T(x + 4f, K(4, x + 4f) + 2.35f, 1.1f);
            }

            // Street lamps, one arm over each carriageway
            Material pole = Lit("TohachiPole", "#A9B4BE", 0.45f), glass = MapMat("Mat_Streetlight_Glass");
            var lamps = _anchor.lampPositions.ToList();
            var lb = new Batch();
            for (float x = 402f; x < 655f; x += 29f)
                foreach (int side in new[] { 1, -1 })
                {
                    float lx = x + (side > 0 ? 0f : 14f);
                    if (side > 0 && (Driveway(lx) || lx > 526f && lx < 537f)) lx += 14f;
                    float z = K(side > 0 ? 4 : 1, lx) + side * 0.45f;
                    Vector3 p = new Vector3(lx, GroundAt(lx, z, out bool st), z);
                    if (TopSurface(p).Contains("Street")) continue;
                    lb.Add(pole, cube, Matrix4x4.TRS(p + Vector3.up * 3.7f, Quaternion.identity, new Vector3(0.13f, 7.4f, 0.13f)));
                    lb.Add(pole, cube, Matrix4x4.TRS(p + new Vector3(0, 7.3f, -side * 0.9f), Quaternion.identity, new Vector3(0.09f, 0.09f, 1.9f)));
                    lb.Add(glass, cube, Matrix4x4.TRS(p + new Vector3(0, 7.2f, -side * 1.8f), Quaternion.identity, new Vector3(0.28f, 0.10f, 0.62f)));
                    boxes.Add(("LampPole", p, Quaternion.identity, new Vector3(0, 2f, 0), new Vector3(0.16f, 4f, 0.16f)));
                    lamps.Add(p + new Vector3(0, 7.0f, -side * 1.8f));
                }
            lb.Bake(parent, "Tohachi_Lamps");
            _anchor.lampPositions = lamps.ToArray();

            // Dashes between the two lanes of each side
            var paint = Lit("RoadPaintWhite2", "#F3F1EA", 0.1f);
            var pb = new Batch();
            foreach (int c in new[] { 0, 1 })
                for (float x = 402f; x < 655f; x += 9f)
                {
                    if (x > 515f && x < 541f || x > 420f && x < 434f) continue;
                    float Z(float q) => c == 0 ? (K(3, q) + K(4, q)) * 0.5f : (K(1, q) + K(2, q)) * 0.5f;
                    Vector3 a = new Vector3(x, 0, Z(x)), b = new Vector3(x + 5f, 0, Z(x + 5f));
                    a.y = GroundAt(a.x, a.z, out _); b.y = GroundAt(b.x, b.z, out _);
                    pb.Add(paint, cube, Matrix4x4.TRS((a + b) * 0.5f + Vector3.up * 0.004f, Quaternion.LookRotation(b - a), new Vector3(0.14f, 0.02f, 5f)));
                }
            pb.Bake(parent, "Tohachi_Dashes");
            AddBoxes(parent, boxes);
        }

        private static Mesh Cube() { var c = GameObject.CreatePrimitive(PrimitiveType.Cube); Mesh m = c.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(c); return m; }

        // ------------------------------------------------------------ the two shops
        private static Material ShopMat(string name, string tex, bool lit, float smooth = 0.25f, bool tile = false) => SaveMat(name, CyclawPalette.GetUrpLitShader(), m =>
        {
            var t = Tex(tex, tile);
            m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", smooth);
            if (lit) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", t); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        });

        /// <summary>Local space of a shop: x along the front (right as seen by a customer), y up, z into the building.</summary>
        private class Site
        {
            public Vector3 o; public Quaternion q; public float w, d; public Transform parent; public readonly Batch b = new Batch(); public readonly Mesh cube = Cube();
            private int _n; private readonly string _id;
            public Site(string id, Vector2 left, Vector2 right, Vector2 back, float y, Transform p)
            {
                _id = id; parent = p;
                Vector2 m = (left + right) * 0.5f; o = new Vector3(m.x, y, m.y);
                w = (right - left).magnitude; d = (back - right).magnitude;
                Vector2 r = (right - left).normalized; Vector3 rr = new Vector3(r.x, 0, r.y);
                q = Quaternion.LookRotation(Vector3.Cross(rr, Vector3.up));
            }
            public Vector3 P(float x, float y, float z) => o + q * new Vector3(x, y, z);
            public void Box(Material m, Vector3 c, Vector3 s, float yaw = 0f) => b.Add(m, cube, Matrix4x4.TRS(P(c.x, c.y, c.z), q * Quaternion.Euler(0, yaw, 0), s));
            /// <summary>Upright picture facing the customer (yaw 0) or turned about its centre. tile = metres per repeat, 0 = stretch once.</summary>
            public void Panel(Material m, Vector3 c, float pw, float ph, float yaw = 0f, float tile = 0f)
            {
                float u = tile > 0f ? pw / tile : 1f, v = tile > 0f ? ph / tile : 1f;
                var mesh = new Mesh { vertices = new[] { new Vector3(-pw / 2, -ph / 2, 0), new Vector3(-pw / 2, ph / 2, 0), new Vector3(pw / 2, ph / 2, 0), new Vector3(pw / 2, -ph / 2, 0) }, uv = new[] { new Vector2(0, 0), new Vector2(0, v), new Vector2(u, v), new Vector2(u, 0) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
                mesh.RecalculateNormals(); mesh.RecalculateTangents();
                b.Add(m, mesh, Matrix4x4.TRS(P(c.x, c.y, c.z), q * Quaternion.Euler(0, yaw, 0), Vector3.one));
            }
            public void Collider(Vector3 c, Vector3 s)
            {
                var g = new GameObject(_id + "_Solid" + _n++).AddComponent<BoxCollider>();
                g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(P(c.x, c.y, c.z), q); g.size = s;
            }
            public void Bake() => b.Bake(parent, _id);
        }

        private static float LotY(float x) => 4.66f + (x - 537f) * 0.0055f;

        private static void ShopSite()
        {
            var parent = new GameObject("TohachiShops").transform;
            parent.SetParent(_root, false);
            Material asphalt = MapMat("Mat_Asphalt_Residential"), white = Lit("ShopWhite", "#F6F6F3", 0.3f), concrete = Lit("ShopConcrete", "#CFCBC2", 0.15f), dark = Lit("ShopDark", "#3B4148", 0.4f), steel = Lit("ShopSteel", "#B9C1C8", 0.55f), yellow = Lit("ShopYellow", "#F7C61C", 0.4f), black = Lit("ShopBlack", "#24272C", 0.3f);
            Mesh cube = Cube();

            // Car park
            {
                Vector2 c = V(552f, 538f);
                var v = new List<Vector3> { new Vector3(c.x, LotY(c.x), c.y) }; var t = new List<int>();
                foreach (var p in LotPlan) v.Add(new Vector3(p.x, LotY(p.x), p.y));
                int n = LotPlan.Length;
                for (int i = 0; i < n; i++) { int a = 1 + i, b = 1 + (i + 1) % n; t.AddRange(new[] { 0, a, b }); }
                for (int i = 0; i < n; i++) v.Add(v[1 + i] + Vector3.down * 0.6f);
                for (int i = 0; i < n; i++) { int a = 1 + i, b = 1 + (i + 1) % n; t.AddRange(new[] { a, a + n, b + n, a, b + n, b }); }
                var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, v.Select(p => new Vector2(p.x, p.z) * 0.12f).ToList()); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
                if (m.normals[0].y < 0f) { m.SetTriangles(m.triangles.Reverse().ToArray(), 0); m.RecalculateNormals(); }
                Solid("ShopLot_Asphalt", Save(m, "ShopLot_Asphalt"), asphalt, parent);
            }
            Physics.SyncTransforms();
            var lot = new Site("ShopLot", V(537f, 540f), V(571f, 540f), V(571f, 560f), LotY(554f), parent);
            void Ground(Material m, float x, float z, Vector3 s, float yaw) => lot.b.Add(m, cube, Matrix4x4.TRS(new Vector3(x, LotY(x) + s.y * 0.5f - 0.004f, z), Quaternion.Euler(0, yaw, 0), s));
            // Stalls: along the street side, along the west edge, and in front of the 7-Eleven
            for (int i = 0; i < 7; i++) Ground(white, 540.2f + i * 0.02f, 525.5f + i * 2.75f, new Vector3(4.9f, 0.016f, 0.11f), -2f);
            for (int i = 0; i < 5; i++) Ground(white, 566.6f + i * 0.4f, 528.5f + i * 2.75f, new Vector3(4.6f, 0.016f, 0.11f), -12f);
            for (int i = 0; i < 4; i++) Ground(white, 539.7f + i * 2.65f, 554.0f - i * 0.65f, new Vector3(0.11f, 0.016f, 4.4f), 14f);
            for (int i = 0; i < 6; i++) if (i != 2) Ground(concrete, 538.4f, 526.9f + i * 2.75f, new Vector3(0.18f, 0.13f, 1.7f), 0f);
            Ground(white, 555.6f, 526.5f, new Vector3(0.16f, 0.016f, 3.2f), 0f);
            foreach (float s in new[] { -1f, 1f }) Ground(white, 555.6f + s * 0.36f, 527.6f, new Vector3(0.16f, 0.016f, 1.2f), s * -35f);

            // Hedges and posts along the pavement, open at the driveway
            Material hedge = SaveMat("Hedge", Shader.Find("Cyclaw/Foliage"), m => { });
            Mesh hm = AssetDatabase.LoadAssetAtPath<Mesh>($"{Gen}/HedgeMesh.asset");
            for (float x = 538.5f; x < 569f; x += 2.6f)
            {
                if (x > 547.5f && x < 564f) continue;
                Vector3 p = new Vector3(x, LotY(x), K(4, x) + 3.25f);
                Quaternion r = Quaternion.Euler(0, -7f, 0);
                lot.b.Add(hedge, hm, Matrix4x4.TRS(p, r, new Vector3(0.82f, 0.95f, 0.8f)));
                var c = new GameObject("LotHedge").AddComponent<BoxCollider>(); c.transform.SetParent(parent, false); c.transform.SetPositionAndRotation(p, r); c.center = new Vector3(0, 0.5f, 0); c.size = new Vector3(2.6f, 1.2f, 0.8f);
            }

            // ---------------- 7-Eleven
            var s7 = new Site("ShopSeven", SevenPlan[1], SevenPlan[0], SevenPlan[3], LotY(546f), parent);
            Material brick = ShopMat("Shop_Brick", "shop_brick", false, 0.2f, true), glass = ShopMat("Shop_LitSevenGlass", "shop_seven_glass", true, 0.75f), fascia = ShopMat("Shop_LitSevenFascia", "shop_seven_fascia", true, 0.4f), logo = ShopMat("Shop_LitSevenPole", "shop_seven_pole", true, 0.4f);
            float W = s7.w, D = s7.d;
            const float H = 3.85f;
            s7.Box(dark, new Vector3(0, H * 0.5f, D * 0.5f), new Vector3(W - 0.1f, H - 0.1f, D - 0.1f));
            s7.Panel(brick, new Vector3(-W / 2, H / 2, D / 2), D, H, 90f, 1.8f); s7.Panel(brick, new Vector3(W / 2, H / 2, D / 2), D, H, -90f, 1.8f); s7.Panel(brick, new Vector3(0, H / 2, D), W, H, 180f, 1.8f);
            s7.Box(white, new Vector3(0, H + 0.08f, D * 0.5f), new Vector3(W + 0.3f, 0.2f, D + 0.3f));
            s7.Panel(brick, new Vector3(0, 0.2f, -0.01f), W, 0.5f, 0f, 1.8f);
            foreach (float x in new[] { -1f, 1f }) { s7.Panel(brick, new Vector3(x * (W / 2 - 0.45f), 1.55f, -0.16f), 0.9f, 3.1f, 0f, 1.8f); s7.Box(dark, new Vector3(x * (W / 2 - 0.45f), 1.5f, -0.07f), new Vector3(0.88f, 3.0f, 0.16f)); s7.Panel(brick, new Vector3(x * W / 2, 1.55f, -0.08f), 0.17f, 3.1f, x < 0 ? 90f : -90f, 1.8f); s7.Panel(brick, new Vector3(x * (W / 2 - 0.9f), 1.55f, -0.08f), 0.17f, 3.1f, x < 0 ? -90f : 90f, 1.8f); }
            s7.Panel(glass, new Vector3(0, 1.72f, -0.03f), W - 1.8f, 2.55f);
            // Fascia board all round the front, lit at night
            s7.Box(white, new Vector3(0, 3.48f, -0.30f), new Vector3(W + 0.2f, 0.98f, 0.62f));
            s7.Panel(fascia, new Vector3(0, 3.48f, -0.62f), W + 0.2f, 0.98f);
            s7.Panel(fascia, new Vector3(-W / 2 - 0.11f, 3.48f, 1.4f), 4.0f, 0.98f, 90f); s7.Box(white, new Vector3(-W / 2 - 0.02f, 3.48f, 1.4f), new Vector3(0.16f, 0.98f, 4.0f));
            // Sliding door and mat
            s7.Box(dark, new Vector3(2.6f, 1.3f, -0.07f), new Vector3(2.5f, 2.6f, 0.10f));
            Material door = SaveMat("Shop_LitDoor", CyclawPalette.GetUrpLitShader(), m => { m.SetColor("_BaseColor", CyclawPalette.Hex("#CFE6EE")); m.SetFloat("_Smoothness", 0.85f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; });
            foreach (float x in new[] { 2.02f, 3.18f }) s7.Box(door, new Vector3(x, 1.28f, -0.125f), new Vector3(1.06f, 2.4f, 0.03f));
            s7.Box(dark, new Vector3(2.6f, 0.145f, -0.75f), new Vector3(2.2f, 0.02f, 0.9f));
            // Step, bins, posts, bench
            s7.Box(concrete, new Vector3(0, 0.02f, -0.85f), new Vector3(W, 0.22f, 1.7f));
            string[] bins = { "#E8463C", "#2F7BE0", "#2FA866", "#8C96A2" };
            for (int i = 0; i < 4; i++) { s7.Box(Lit("ShopBin" + i, bins[i], 0.4f), new Vector3(5.0f + i * 0.5f, 0.62f, -0.45f), new Vector3(0.44f, 1.0f, 0.5f)); s7.Box(black, new Vector3(5.0f + i * 0.5f, 0.92f, -0.71f), new Vector3(0.26f, 0.12f, 0.03f)); }
            for (int i = 0; i < 5; i++) { float x = -6.6f + i * 1.75f; for (int k = 0; k < 4; k++) s7.Box(k % 2 == 0 ? yellow : black, new Vector3(x, 0.23f + k * 0.2f, -1.6f), new Vector3(0.12f, 0.2f, 0.12f)); }
            s7.Box(Lit("ShopBench", "#B98555", 0.3f), new Vector3(-5.4f, 0.55f, -0.5f), new Vector3(1.7f, 0.08f, 0.42f)); foreach (float x in new[] { -6.05f, -4.75f }) s7.Box(steel, new Vector3(x, 0.33f, -0.5f), new Vector3(0.07f, 0.42f, 0.36f));
            for (int i = 0; i < 3; i++) s7.Box(white, new Vector3(-4f + i * 4f, H + 0.6f, 7f), new Vector3(1.5f, 0.9f, 0.9f));
            Flag(s7, "shop_flag_b", -7.2f, -2.1f, steel);
            s7.Collider(new Vector3(0, 2f, D * 0.5f - 0.1f), new Vector3(W, 4.2f, D + 0.2f));
            s7.Collider(new Vector3(0, 0.02f, -0.85f), new Vector3(W, 0.22f, 1.7f));
            s7.Collider(new Vector3(5.75f, 0.6f, -0.45f), new Vector3(2.1f, 1.1f, 0.55f));
            s7.Collider(new Vector3(-3.1f, 0.6f, -1.6f), new Vector3(7.3f, 1.0f, 0.2f));
            // Pole sign beside the road
            Vector3 ps = new Vector3(546.2f, LotY(546.2f), 523.2f);
            lot.b.Add(steel, cube, Matrix4x4.TRS(ps + Vector3.up * 3.0f, Quaternion.identity, new Vector3(0.26f, 6.0f, 0.26f)));
            Quaternion pq = Quaternion.Euler(0, 82f, 0);
            lot.b.Add(white, cube, Matrix4x4.TRS(ps + Vector3.up * 7.0f, pq, new Vector3(2.3f, 2.3f, 0.42f)));
            foreach (float a in new[] { 0f, 180f })
            {
                Quaternion r = pq * Quaternion.Euler(0, a, 0);
                var m = new Mesh { vertices = new[] { new Vector3(-1.1f, -1.1f, 0), new Vector3(-1.1f, 1.1f, 0), new Vector3(1.1f, 1.1f, 0), new Vector3(1.1f, -1.1f, 0) }, uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, triangles = new[] { 0, 1, 2, 0, 2, 3 } }; m.RecalculateNormals();
                lot.b.Add(logo, m, Matrix4x4.TRS(ps + Vector3.up * 7.0f - r * Vector3.forward * 0.22f, r, Vector3.one));
            }
            lot.Collider(Quaternion.Inverse(lot.q) * (ps - lot.o) + Vector3.up * 2f, new Vector3(0.3f, 4f, 0.3f));

            // ---------------- Cycle Base Asahi
            var sa = new Site("ShopAsahi", AsahiPlan[1], AsahiPlan[0], AsahiPlan[3], LotY(564f), parent);
            Material clad = ShopMat("Shop_Cladding", "shop_cladding", false, 0.4f, true), ag = ShopMat("Shop_LitAsahiGlass", "shop_asahi_glass", true, 0.75f), sign = ShopMat("Shop_LitAsahiSign", "shop_asahi_sign", true, 0.35f), panel = ShopMat("Shop_LitAsahiPanel", "shop_asahi_panel", true, 0.35f);
            Material blue = Lit("ShopAsahiBlue", "#0E5CAD", 0.4f), win = MapMat("Mat_Window_DarkGlass");
            W = sa.w; D = sa.d;
            const float HA = 7.7f;
            sa.Box(dark, new Vector3(0, HA * 0.5f, D * 0.5f), new Vector3(W - 0.1f, HA - 0.1f, D - 0.1f));
            sa.Panel(clad, new Vector3(-W / 2, HA / 2, D / 2), D, HA, 90f, 1.6f); sa.Panel(clad, new Vector3(W / 2, HA / 2, D / 2), D, HA, -90f, 1.6f); sa.Panel(clad, new Vector3(0, HA / 2, D), W, HA, 180f, 1.6f);
            sa.Box(white, new Vector3(0, HA + 0.1f, D * 0.5f), new Vector3(W + 0.24f, 0.24f, D + 0.24f));
            sa.Box(white, new Vector3(0, 5.3f, -0.08f), new Vector3(W, HA - 2.95f, 0.2f));                    // white front above the windows
            sa.Panel(ag, new Vector3(1.75f, 1.62f, -0.03f), W - 3.9f, 2.75f);
            sa.Box(white, new Vector3(0, 0.14f, -0.04f), new Vector3(W, 0.3f, 0.12f));
            sa.Panel(sign, new Vector3(1.95f, 5.75f, -0.2f), 10.4f, 1.3f);
            for (int i = 0; i < 5; i++) { sa.Box(steel, new Vector3(-2.2f + i * 2.05f, 3.98f, -0.19f), new Vector3(1.76f, 0.96f, 0.05f)); sa.Box(win, new Vector3(-2.2f + i * 2.05f, 3.98f, -0.22f), new Vector3(1.6f, 0.8f, 0.03f)); }
            // Corner tower with the mark, readable from the road and from the car park
            sa.Box(white, new Vector3(-W / 2 + 1.75f, HA / 2 + 0.25f, 1.60f), new Vector3(3.62f, HA + 0.5f, 3.62f));
            sa.Panel(panel, new Vector3(-W / 2 + 1.75f, HA / 2 + 0.75f, -0.225f), 3.5f, 5.85f); sa.Panel(panel, new Vector3(-W / 2 - 0.08f, HA / 2 + 0.75f, 1.60f), 3.5f, 5.85f, 90f);
            sa.Box(blue, new Vector3(-W / 2 + 1.75f, 0.8f, 1.60f), new Vector3(3.66f, 1.6f, 3.66f));
            // Canopy and door
            sa.Box(blue, new Vector3(1.75f, 3.08f, -0.95f), new Vector3(W - 3.7f, 0.12f, 1.9f));
            sa.Box(white, new Vector3(-2.35f, 1.35f, -0.07f), new Vector3(2.4f, 2.7f, 0.1f)); foreach (float x in new[] { -2.92f, -1.78f }) sa.Box(door, new Vector3(x, 1.32f, -0.13f), new Vector3(1.04f, 2.5f, 0.03f));
            sa.Box(concrete, new Vector3(0, 0.01f, -1.0f), new Vector3(W, 0.12f, 2.0f));
            for (int i = 0; i < 4; i++) sa.Box(win, new Vector3(-W / 2 - 0.02f, 5.6f, 7f + i * 3.2f), new Vector3(0.05f, 0.8f, 0.9f));
            Flag(sa, "shop_flag_a", 7.3f, -2.6f, steel); Flag(sa, "shop_flag_a", -4.3f, -2.5f, steel);
            sa.Collider(new Vector3(0, 4f, D * 0.5f - 0.1f), new Vector3(W + 0.1f, 8f, D + 0.3f));
            sa.Collider(new Vector3(0, 0.01f, -1.0f), new Vector3(W, 0.12f, 2.0f));
            // Bicycles on sale in front of the window, real models with price boards
            var sale = new GameObject("BikesOnSale").transform; sale.SetParent(parent, false);
            for (int i = 0; i < 9; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/Cyclaw/Bikes/{CyclawBikes.All[1 + i % 10].id}.prefab");
                if (prefab == null) continue;
                var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, sale);
                float x = -0.2f + i * 0.80f;
                g.transform.SetPositionAndRotation(sa.P(x, 0.07f, -1.25f), sa.q * Quaternion.Euler(0, 180f - 16f, 0));
                foreach (var l in g.GetComponentsInChildren<Light>()) l.gameObject.SetActive(false);
                sa.Box(Lit("ShopTag" + i % 3, i % 3 == 0 ? "#FFD23F" : i % 3 == 1 ? "#FFFFFF" : "#FF6F91", 0.3f), new Vector3(x - 0.30f, 0.98f, -2.12f), new Vector3(0.26f, 0.2f, 0.02f), 12f);
            }
            sa.Collider(new Vector3(3.0f, 0.6f, -1.3f), new Vector3(7.6f, 1.2f, 1.9f));

            s7.Bake(); sa.Bake(); lot.Bake();
            foreach (var r in sale.GetComponentsInChildren<Renderer>()) r.gameObject.isStatic = false;
            // Evening light in front of both shops
            var lamps = _anchor.lampPositions.ToList();
            lamps.Add(s7.P(-3f, 4.6f, -2.5f)); lamps.Add(s7.P(3.5f, 4.6f, -2.5f)); lamps.Add(sa.P(2f, 4.8f, -3f)); lamps.Add(new Vector3(545f, 10f, 535f)); lamps.Add(new Vector3(562f, 10f, 533f));
            _anchor.lampPositions = lamps.ToArray();
            Physics.SyncTransforms();
        }

        private static void Flag(Site s, string tex, float x, float z, Material pole)
        {
            Material m = ShopMat("Shop_" + tex, tex, false, 0.1f);
            s.Box(pole, new Vector3(x, 1.25f, z), new Vector3(0.04f, 2.5f, 0.04f)); s.Box(pole, new Vector3(x, 0.06f, z), new Vector3(0.42f, 0.12f, 0.42f));
            s.Panel(m, new Vector3(x + 0.32f, 1.5f, z), 0.58f, 1.85f); s.Panel(m, new Vector3(x + 0.32f, 1.5f, z + 0.01f), 0.58f, 1.85f, 180f);
        }

        // ------------------------------------------------------------ town file
        private static readonly List<Vector2> Stones = new List<Vector2>();
        private static readonly List<(Vector2 c, float r)> Reserved = new List<(Vector2, float)>();

        // A summer evening in the park: tower, drum, stalls in a ring, lanterns between them
        private static void Festival(float x, float z, System.Action<string, Vector3, float> thing, StringBuilder sb, System.Func<float, string> N)
        {
            if (!_kit) return;
            Vector3 c = new Vector3(x, TerrainY(x, z), z);
            Vector3 At(float a, float r) { Vector3 p = c + Quaternion.Euler(0, a, 0) * Vector3.forward * r; p.y = TerrainY(p.x, p.z); return p; }
            Reserved.Add((V(x, z), 19f)); sb.Append($"X {N(x)} {N(z)} 18\n");
            thing("yagura", c, 30f); thing("taiko", At(120f, 3.4f), 120f);
            string[] stalls = { "stall_takoyaki", "stall_yakisoba", "stall_kakigori", "stall_kingyo", "stall_shateki", "stall_takoyaki", "stall_kakigori" };
            for (int i = 0; i < stalls.Length; i++) { float a = -110f + i * 37f; thing(stalls[i], At(a, 11.5f), a + 180f); if (i < stalls.Length - 1) { Vector3 l = At(a + 18.5f, 11.2f); l.y += 2.35f; thing("lantern_string", l, a + 18.5f); } }
            thing("koori_nobori", At(-52f, 10f), 130f); thing("koori_nobori", At(95f, 10.2f), 280f);
            for (int i = 0; i < 3; i++) { float a = 160f + i * 22f; Vector3 t = At(a, 8.5f); thing("long_table", t, a); foreach (float s in new[] { -0.55f, 0.55f }) { Vector3 q = t + Quaternion.Euler(0, a, 0) * new Vector3(s, 0, 0.6f); thing("crate_stool", q, a); } }
            thing("vending_blue", At(205f, 13f), 25f); thing("vending_red", At(200f, 13f), 20f);
            sb.Append($"O f {N(x)} {N(c.y)} {N(z)} 0 11\n");
        }

        // A small shrine under the trees: gate, stone lanterns along the path, the old house behind
        private static void Shrine(float x, float z, System.Action<string, Vector3, float> thing, StringBuilder sb, System.Func<float, string> N)
        {
            if (!_kit) return;
            float yaw = 118f; Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 P(float rx, float fz) { Vector3 p = new Vector3(x, 0, z) + q * new Vector3(rx, 0, fz); p.y = TerrainY(p.x, p.z); return p; }
            Reserved.Add((V(x, z), 15f)); sb.Append($"X {N(x)} {N(z)} 13\n");
            thing("machiya", P(0, -8f), yaw); thing("torii", P(0, 8f), yaw);
            foreach (float f in new[] { 5f, 1.5f, -2f }) { thing("stone_lantern", P(-2.6f, f), yaw); thing("stone_lantern", P(2.6f, f), yaw); }
            thing("azalea", P(-4.4f, 8f), yaw); thing("azalea", P(4.4f, 8f), yaw);
        }

        private static void TownBake()
        {
            Reserved.Clear(); Stones.Clear();
            var tmp = _root.Find("TmpHouses"); if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp.gameObject);
            Physics.SyncTransforms();
            var rng = new Random(1234);
            var blds = new List<(int kind, int floors, int seed, List<Vector2> p)>();
            var streets = new List<(float w, List<Vector2> p)>(); var patches = new List<(char k, List<Vector2> p)>(); var points = new List<(char k, Vector2 p)>();
            foreach (string line in File.ReadAllLines(TownFile))
            {
                string[] w = line.Split(' ');
                float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                List<Vector2> L(int from) { var l = new List<Vector2>(); for (int i = from; i + 1 < w.Length; i += 2) l.Add(V(F(i), F(i + 1))); return l; }
                if (w[0] == "B") blds.Add((int.Parse(w[1]), int.Parse(w[2]), int.Parse(w[3]), L(4)));
                else if (w[0] == "R") streets.Add((F(2), L(3)));
                else if ("PFCGS".Contains(w[0])) patches.Add((w[0][0], L(1)));
                else points.Add((w[0][0], V(F(1), F(2))));
            }
            string N(float f) => f.ToString("0.0#", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            var grid = new Dictionary<Vector2Int, List<List<Vector2>>>();
            Vector2Int G(Vector2 p) => Vector2Int.FloorToInt(p / 25f);
            void Put(Dictionary<Vector2Int, List<List<Vector2>>> d, List<Vector2> r) { foreach (var k in r.Select(G).Concat(new[] { G(Mid(r)) }).Distinct()) { if (!d.TryGetValue(k, out var l)) d[k] = l = new List<List<Vector2>>(); l.Add(r); } }
            var kept = new Dictionary<Vector2Int, List<List<Vector2>>>();
            foreach (var r in Kept) if (r.Count > 2) Put(kept, r);
            IEnumerable<List<Vector2>> Near(Dictionary<Vector2Int, List<List<Vector2>>> d, Vector2 p) { var k = G(p); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (d.TryGetValue(k + new Vector2Int(x, z), out var l)) foreach (var r in l) yield return r; }
            var main = streets.Where(s => s.w >= 10f).SelectMany(s => s.p.Zip(s.p.Skip(1), (a, b) => (a, b))).ToList();

            int placed = 0, skipped = 0;
            foreach (var b in blds)
            {
                Vector2 c = Mid(b.p);
                if (In(c, AsahiPlan) || In(c, SevenPlan) || Edge2(c, SevenPlan) < 1f || Edge2(c, AsahiPlan) < 1f) continue;
                if (Near(kept, c).Any(r => In(c, r) || In(Mid(r), b.p) || b.p.Any(q => In(q, r)) || r.Any(q => In(q, b.p)))) { skipped++; continue; }
                var p = b.p;
                bool ok = false;
                for (int t = 0; t < 6 && !ok; t++)
                {
                    ok = true;
                    for (int i = 0; i < p.Count && ok; i++) { Vector2 m = (p[i] + p[(i + 1) % p.Count]) * 0.5f; GroundAt(p[i].x, p[i].y, out bool s1); GroundAt(m.x, m.y, out bool s2); ok = !s1 && !s2; }
                    if (!ok) p = p.Select(q => q + (c - q) * 0.08f).ToList();
                }
                if (!ok) { skipped++; continue; }
                var ys = p.Select(q => TerrainY(q.x, q.y)).ToList();
                float y = Mathf.Max(ys.Average(), ys.Max() - 0.6f) + 0.04f;
                float md = 99f; foreach (var (a, e) in main) { Vector2 ab = e - a, ap = c - a; md = Mathf.Min(md, (ap - ab * Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(0.01f, ab.sqrMagnitude))).magnitude); }
                bool shop = b.kind < 2 && md < 24f && (b.kind == 1 || b.seed % 3 == 0);
                sb.Append($"B {b.kind} {b.floors} {b.seed} {N(y)} {(shop ? 1 : 0)}");
                foreach (var q in p) sb.Append(' ').Append(N(q.x)).Append(' ').Append(N(q.y));
                sb.Append('\n');
                Put(grid, p);
                placed++;
            }

            bool Clear(Vector2 q, float m) => Near(grid, q).All(r => !In(q, r) && Edge2(q, r) > m) && Near(kept, q).All(r => !In(q, r) && Edge2(q, r) > m);
            var lots = patches.Where(p => p.k == 'P').Select(p => p.p).ToList();
            bool Shopsite(Vector2 q) => q.x > 530f && q.x < 580f && q.y > 512f && q.y < 575f;
            var lamps = _anchor.lampPositions.ToList();
            int poles = 0, walls = 0;
            foreach (var (w, pl) in streets)
            {
                var pts = new List<Vector3>();
                for (int i = 0; i < pl.Count - 1; i++)
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((pl[i + 1] - pl[i]).magnitude / 8f));
                    for (int k = 0; k < n; k++) { Vector2 q = Vector2.Lerp(pl[i], pl[i + 1], k / (float)n); pts.Add(new Vector3(q.x, GroundAt(q.x, q.y, out _), q.y)); }
                }
                Vector2 e = pl[pl.Count - 1]; pts.Add(new Vector3(e.x, GroundAt(e.x, e.y, out _), e.y));
                // Only streets that exist as a surface in the map may carry people and cars
                int on = pts.Count(q => { GroundAt(q.x, q.z, out bool st); return st; });
                if (on < pts.Count * 0.7f) continue;
                sb.Append("R ").Append(N(w)); foreach (var q in pts) sb.Append($" {N(q.x)} {N(q.y)} {N(q.z)}"); sb.Append('\n');
                if (w < 3.8f || w > 9f) continue;
                var path = new RoadPath(pts);
                if (!path.Valid || path.Length < 22f) continue;

                // Utility poles with sagging wires down one side
                float side = rng.Next(2) == 0 ? 1f : -1f; var line = new List<(Vector3 p, Vector3 f)>();
                for (float s = 7f; s < path.Length - 5f; s += 29f)
                {
                    Vector3 p = path.Sample(s, side * (w * 0.5f + 0.32f), out Vector3 f); var q = V(p.x, p.z);
                    GroundAt(p.x, p.z, out bool st);
                    if (st || !Clear(q, 0.3f) || Shopsite(q) || Project(p, 10.5f, out _, out _, out _, out _) || Near2(q)) { line.Add((Vector3.positiveInfinity, f)); continue; }
                    p.y = TerrainY(p.x, p.z) - 0.05f; line.Add((p, f)); Stones.Add(q);
                }
                for (int i = 0; i < line.Count; i++)
                {
                    if (float.IsInfinity(line[i].p.x)) continue;
                    Vector3 p = line[i].p, f = line[i].f; int len = 0;
                    if (i + 1 < line.Count && !float.IsInfinity(line[i + 1].p.x)) { Vector3 d = line[i + 1].p - p; d.y = 0f; if (d.magnitude < 36f) { f = d.normalized; len = Mathf.RoundToInt(d.magnitude * 10f); } }
                    sb.Append($"O U {N(p.x)} {N(p.y)} {N(p.z)} {N(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg)} {len}\n"); poles++;
                    if (i % 2 == 0) lamps.Add(p + Vector3.up * 5.6f - Vector3.Cross(Vector3.up, line[i].f) * side * 1.2f);
                }
                // Garden walls and hedges in runs, in front of houses only
                foreach (int sd in new[] { -1, 1 })
                {
                    int run = 0, style = 0;
                    for (float s = 8f; s < path.Length - 8f; s += 3.05f)
                    {
                        if (run-- <= 0) { style = rng.Next(5); run = 1 + rng.Next(4); }
                        if (style > 1) continue;
                        Vector3 p = path.Sample(s, sd * (w * 0.5f + 0.75f), out Vector3 f); var q = V(p.x, p.z);
                        GroundAt(p.x, p.z, out bool st); GroundAt(p.x + f.x * 1.6f, p.z + f.z * 1.6f, out bool s1); GroundAt(p.x - f.x * 1.6f, p.z - f.z * 1.6f, out bool s2);
                        if (st || s1 || s2 || !Clear(q, 0.55f) || !Clear(q + V(f.x, f.z) * 1.5f, 0.3f) || !Clear(q - V(f.x, f.z) * 1.5f, 0.3f) || Shopsite(q) || Project(p, 13f, out _, out _, out _, out _)) continue;
                        Vector3 back = path.Sample(s, sd * (w * 0.5f + 4.5f), out _);
                        if (Clear(V(back.x, back.z), 3.2f) || lots.Any(l => In(q, l) || In(V(back.x, back.z), l))) continue;
                        Stones.Add(q); sb.Append($"O {(style == 0 ? 'W' : 'H')} {N(p.x)} {N(TerrainY(p.x, p.z))} {N(p.z)} {N(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg + 90f)} 0\n"); walls++;
                    }
                }
            }
            bool Near2(Vector2 q) => q.x > 388f && q.x < 660f && q.y > K(1, q.x) - 4f && q.y < K(4, q.x) + 4f;

            foreach (var (k, p) in patches)
            {
                Vector2 c = Mid(p);
                if (Shopsite(c) || p.Count < 3 || (k == 'P' && Project(new Vector3(c.x, 5f, c.y), 42f, out _, out _, out _, out _)) || c.x < -540f || c.x > 820f) continue;
                sb.Append("A ").Append(k);
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 a = p[i], b = p[(i + 1) % p.Count]; int n = k == 'C' ? 1 : Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 14f));
                    for (int j = 0; j < n; j++) { Vector2 q = Vector2.Lerp(a, b, j / (float)n); sb.Append($" {N(q.x)} {N(TerrainY(q.x, q.y))} {N(q.y)}"); }
                }
                sb.Append('\n');
            }
            foreach (var (k, p) in points) if ((k == 'T' || k == 'V') && Clear(p, 0.6f) && !Reserved.Any(t => (t.c - p).magnitude < t.r)) { GroundAt(p.x, p.y, out bool st); if (!st && !Project(new Vector3(p.x, 5f, p.y), 10f, out _, out _, out _, out _)) sb.Append($"O {k} {N(p.x)} {N(TerrainY(p.x, p.y))} {N(p.y)} {rng.Next(360)} {rng.Next(90)}\n"); }
            int things = 0;
            void Thing(string id, Vector3 p, float yaw) { sb.Append($"O k {N(p.x)} {N(p.y)} {N(p.z)} {N(Mathf.Repeat(yaw, 360f))} {TownKit.Index(id)}\n"); things++; }
            foreach (var (id, p, yaw) in KitProps) if (Clear(V(p.x, p.z), 0.25f)) Thing(id, p, yaw);

            // Back streets: machines, bicycles, flower pots, mirrors at the corners
            var taken = new List<Vector2>();
            if (_kit)
                foreach (var (w, pl) in streets)
                {
                    if (w < 3.8f || w > 9f) continue;
                    var path = new RoadPath(pl.Select(q => new Vector3(q.x, 0, q.y))); if (!path.Valid || path.Length < 20f) continue;
                    bool Spot(float s, float sd, float outward, float r, out Vector3 p, out float yaw)
                    {
                        p = path.Sample(s, sd * (w * 0.5f + outward), out Vector3 f); yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - 90f * sd;
                        var q = V(p.x, p.z); bool st = false;
                        foreach (var o in new[] { Vector3.zero, f * r, -f * r }) { GroundAt(p.x + o.x, p.z + o.z, out bool on); st |= on; }
                        if (st || p.x < -545f || p.x > 840f || p.z < -950f || p.z > 1010f || !Clear(q, r * 0.75f) || Shopsite(q) || Near2(q) || Project(new Vector3(p.x, 5f, p.z), 13f, out _, out _, out _, out _) || taken.Any(t => (t - q).sqrMagnitude < (r + 1.1f) * (r + 1.1f)) || Stones.Any(t => (t - q).sqrMagnitude < (r + 1.5f) * (r + 1.5f))) return false;
                        p.y = TerrainY(p.x, p.z, -50f); if (p.y < -40f || Physics.CheckSphere(p + Vector3.up * (r + 0.4f), r * 0.7f, CyclawLayers.WorldMask)) return false;
                        taken.Add(q); return true;
                    }
                    for (float s = 9f; s < path.Length - 9f; s += 13f + (float)rng.NextDouble() * 12f)
                    {
                        float sd = rng.Next(2) == 0 ? 1f : -1f; int k = rng.Next(100);
                        if (k < 8) { if (Spot(s, sd, 0.75f, 0.9f, out var p, out float y)) Thing(new[] { "vending_red", "vending_blue", "vending_green", "vending_white" }[rng.Next(4)], p, y); }
                        else if (k < 12) { if (Spot(s, sd, 0.85f, 1.2f, out var p, out float y)) Thing("garbage_station", p, y); }
                        else if (k < 30) { if (Spot(s, sd, 0.55f, 1.0f, out var p, out float y)) Thing(rng.Next(3) == 0 ? "bike_child" : rng.Next(2) == 0 ? "bike_black" : "bike_silver", p, y); }
                        else if (k < 42) { if (Spot(s, sd, 0.5f, 0.6f, out var p, out float y)) Thing("pot_shelf", p, y); }
                        else if (k < 60) { if (Spot(s, sd, 0.5f, 0.45f, out var p, out float y)) Thing("pot_foliage", p, y); }
                        else if (k < 68) { if (Spot(s, sd, 0.5f, 1.1f, out var p, out float y)) Thing(rng.Next(2) == 0 ? "planter" : "azalea", p, y); }
                        else if (k < 70) { if (Spot(s, sd, 0.9f, 0.9f, out var p, out float y)) Thing("phone", p, y); }
                        else if (k < 73) { if (Spot(s, sd, 0.5f, 0.5f, out var p, out float y)) Thing("sign_dental", p, y + 90f); }
                    }
                    if (w > 6f) continue;
                    if (rng.Next(3) == 0 && Spot(4.5f, 1f, 0.4f, 0.4f, out var m, out float my)) Thing("mirror_round", m, my + 45f);
                }
            // The freest spot near the given point of a park
            Vector2 Glade(float x, float z, float reach, float r)
            {
                Vector2 best = V(x, z); float score = -1f;
                for (float dx = -reach; dx <= reach; dx += 4f) for (float dz = -reach; dz <= reach; dz += 4f)
                {
                    Vector2 q = V(x + dx, z + dz); if (!patches.Any(p => p.k == 'G' && In(q, p.p))) continue;
                    float free = 0f; foreach (float t in new[] { 5f, 7f, 9f, 11f, 13f, 15f, 18f }) { if (!Clear(q, t)) break; free = t; }
                    for (int k = 0; k < 12; k++) { float a = k * 0.524f; GroundAt(q.x + Mathf.Cos(a) * r, q.y + Mathf.Sin(a) * r, out bool st); if (st) free -= 4f; }
                    free -= new Vector2(dx, dz).magnitude * 0.03f;
                    if (free > score) { score = free; best = q; }
                }
                return best;
            }
            Vector2 fest = Glade(147f, 422f, 24f, 14f), jinja = Glade(-258f, -358f, 36f, 11f);
            if (jinja == V(-258f, -358f) || !Clear(jinja, 10f)) jinja = Glade(-361f, -256f, 36f, 11f);
            if (!Clear(jinja, 10f)) jinja = Glade(305f, 140f, 60f, 11f);
            Debug.Log($"[CyclawPolish] festival at {fest}, shrine at {jinja}");
            Festival(fest.x, fest.y, Thing, sb, N);
            Shrine(jinja.x, jinja.y, Thing, sb, N);

            // Gardens and bare plots: a tree or a hedge where nothing else stands
            int green = 0;
            for (float gx = -555f; gx < 850f; gx += 15f)
                for (float gz = -955f; gz < 1015f; gz += 15f)
                {
                    var q = V(gx + (float)rng.NextDouble() * 11f, gz + (float)rng.NextDouble() * 11f);
                    if (rng.NextDouble() < 0.3 || Stones.Any(t => (t - q).sqrMagnitude < 16f) || taken.Any(t => (t - q).sqrMagnitude < 5f) || Reserved.Any(t => (t.c - q).magnitude < t.r) || !Clear(q, 2.6f) || Shopsite(q) || Near2(q) || patches.Any(a => (a.k != 'G') && In(q, a.p)) || Project(new Vector3(q.x, 5f, q.y), 13f, out _, out _, out _, out _)) continue;
                    bool onStreet = false;
                    for (int k = 0; k < 9 && !onStreet; k++) { float an = k * 0.785f, ra = k == 8 ? 0f : 2.9f; GroundAt(q.x + Mathf.Cos(an) * ra, q.y + Mathf.Sin(an) * ra, out onStreet); }
                    float ty = TerrainY(q.x, q.y, -50f);
                    if (onStreet || ty < -40f || !TopSurface(new Vector3(q.x, ty, q.y)).StartsWith("Terrain") || Physics.CheckCapsule(new Vector3(q.x, ty + 2f, q.y), new Vector3(q.x, ty + 4f, q.y), 1.3f, CyclawLayers.WorldMask)) continue;
                    if (rng.NextDouble() < 0.72) sb.Append($"O T {N(q.x)} {N(ty)} {N(q.y)} {rng.Next(360)} {rng.Next(60)}\n"); else sb.Append($"O H {N(q.x)} {N(ty)} {N(q.y)} {rng.Next(360)} 0\n");
                    green++;
                }
            // The campus car park: real models instead of the blocks of the simple map
            var lot = Find("Campus_Cars");
            if (lot != null)
            {
                int k = 3;
                foreach (var mf in lot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name.Contains("Windows")) continue;
                    var v = mf.sharedMesh.vertices.Select(q => mf.transform.TransformPoint(q)).ToArray(); var t = mf.sharedMesh.triangles;
                    Vector3 mid = v.Aggregate(Vector3.zero, (a, b) => a + b) / v.Length, dir = Vector3.forward; float best = 0f;
                    for (int i = 0; i < t.Length; i++) { Vector3 e = v[t[i / 3 * 3 + (i + 1) % 3]] - v[t[i]]; if (Mathf.Abs(e.y) > 0.2f) continue; e.y = 0f; foreach (var o in new[] { e }) if (o.magnitude > best && o.magnitude < 4.7f) { best = o.magnitude; dir = o; } }
                    float floor = GroundAt(mid.x, mid.z, out _);
                    foreach (var h in Physics.RaycastAll(mid + Vector3.up * 2f, Vector3.down, 6f, CyclawLayers.WorldMask)) if (!h.collider.name.Contains("Campus_Car") && h.point.y < mid.y) floor = Mathf.Max(floor, h.point.y);
                    sb.Append($"O C {N(mid.x)} {N(floor)} {N(mid.z)} {N(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + (k % 3 == 0 ? 180f : 0f))} {k}\n"); k += 11;
                }
                lot.gameObject.SetActive(false);
            }
            // Customers' cars at the two shops
            foreach (var (x, z, yaw, seed) in new[] { (540.2f, 529.6f, 88f, 2), (540.2f, 535.1f, -92f, 5), (540.2f, 540.6f, 88f, 7), (541.0f, 553.7f, 194f, 4), (567.0f, 532.6f, 78f, 9), (567.8f, 538.0f, 258f, 0) })
                sb.Append($"O C {N(x)} {N(LotY(x))} {N(z)} {N(yaw)} {seed}\n");

            string path2 = $"{Gen}/koganei_town_baked.txt";
            File.WriteAllText(path2, sb.ToString());
            AssetDatabase.ImportAsset(path2);
            _anchor.lampPositions = lamps.ToArray();
            EditorUtility.SetDirty(_anchor);

            var town = new GameObject("KoganeiTown").AddComponent<KoganeiTown>();
            town.transform.SetParent(_root, false);
            town.data = AssetDatabase.LoadAssetAtPath<TextAsset>(path2);
            town.kit = CyclawKitImport.Load();
            Texture2D A(string n) { string q = $"Assets/Art/Map/Textures/{n}.png"; var imp = (TextureImporter)AssetImporter.GetAtPath(q); if (imp.anisoLevel != 8 || imp.wrapMode != TextureWrapMode.Clamp) { imp.anisoLevel = 8; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = 2048; imp.SaveAndReimport(); } return AssetDatabase.LoadAssetAtPath<Texture2D>(q); }
            town.townMat = SaveMat("TownAtlas", CyclawPalette.GetUrpLitShader(), m =>
            {
                m.SetTexture("_BaseMap", A("town_atlas")); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.12f);
                m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", A("town_atlas_lit")); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
            town.leafMat = _leafMat[0]; town.leafMat2 = _leafMat[1]; town.barkMat = _bark; town.leafMesh = _leaf[0]; town.trunkMesh = _trunk;
            Debug.Log($"[CyclawPolish] town: {placed} buildings, {skipped} already there or on a road, {poles} poles, {walls} walls, {things} pack models, {green} trees and hedges on bare plots, {sb.Length / 1024} KB");
        }
    }
}
