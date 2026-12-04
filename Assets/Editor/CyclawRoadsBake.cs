using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Third part of "Cyclaw/Polish Koganei Scene": the main roads beyond the courses (asphalt, pavement, paint, lamps), the streets the
    /// simple map had left out, and the river where the ground covered it. Lines come from Tools/Town/koganei_main_roads.txt (OpenStreetMap).
    /// </summary>
    public static partial class CyclawPolish
    {
        private const string RoadsFile = "Tools/Town/koganei_main_roads.txt";

        private class Ribbon
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();

            /// <summary>Strip between rows of points (left to right, seen along the road).</summary>
            public void Rows(List<Vector3[]> rows, float[] u, float tile)
            {
                int b = v.Count, w = u.Length; float along = 0f;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (i > 0) along += (rows[i][0] - rows[i - 1][0]).magnitude;
                    for (int k = 0; k < w; k++) { v.Add(rows[i][k]); uv.Add(new Vector2(u[k], along) * tile); }
                }
                for (int i = 0; i < rows.Count - 1; i++)
                    for (int k = 0; k < w - 1; k++) { int a = b + i * w + k; t.AddRange(new[] { a, a + w, a + w + 1, a, a + w + 1, a + 1 }); }
            }

            public GameObject Build(string name, Material m, Transform parent, bool collider)
            {
                if (t.Count == 0) return null;
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                var g = Solid(name, Save(mesh, name), m, parent, collider);
                if (!name.Contains("Sidewalk")) g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                return g;
            }
        }

        private static bool CourseRoad(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, 90f, p.z), Vector3.down, Down, 140f, CyclawLayers.WorldMask);
            for (int i = 0; i < n; i++) { string s = Down[i].collider.name; if (s.Contains("Kaido_Main") || s.Contains("ShinKoganei") || s.Contains("Kaido_Sidewalk")) return true; }
            return false;
        }

        private static float Dist(Vector2 p, List<Vector2> l)
        {
            float best = float.MaxValue;
            for (int i = 0; i < l.Count - 1; i++) { Vector2 ab = l[i + 1] - l[i], ap = p - l[i]; best = Mathf.Min(best, (ap - ab * Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(0.01f, ab.sqrMagnitude))).magnitude); }
            return best;
        }

        // Longitudinal profile: never under the ground it covers, no bumps
        private static void Smooth(float[] y, int passes)
        {
            var raw = (float[])y.Clone();
            for (int p = 0; p < passes; p++)
            {
                var o = (float[])y.Clone();
                for (int i = 1; i < y.Length - 1; i++) y[i] = Mathf.Max(raw[i], (o[i - 1] + o[i] * 2f + o[i + 1]) * 0.25f);
            }
        }

        private static void MainRoads()
        {
            var parent = new GameObject("TownRoads").transform; parent.SetParent(_root, false);
            var lines = new List<(string id, float h, float w, List<Vector2> p)>(); var junctions = new List<Vector2>();
            foreach (string l in File.ReadAllLines(RoadsFile))
            {
                string[] w = l.Split(' '); float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                if (w[0] == "J") { junctions.Add(V(F(1), F(2))); continue; }
                var p = new List<Vector2>(); for (int i = 6; i + 1 < w.Length; i += 2) p.Add(V(F(i), F(i + 1)));
                lines.Add((w[1], F(3), F(4), p));
            }
            File.Copy(RoadsFile, "Assets/Resources/koganei_main_roads.txt", true);
            AssetDatabase.ImportAsset("Assets/Resources/koganei_main_roads.txt");
            River();

            Material asphalt = MapMat("Mat_Tex_Asphalt_JP"), walk = MapMat("Mat_Tex_Sidewalk_JP"), white = Lit("RoadPaintWhite2", "#F3F1EA", 0.1f), yellow = Lit("TactileYellow", "#F2C230", 0.15f);
            Material pole = Lit("TohachiPole", "#A9B4BE", 0.45f), glass = MapMat("Mat_Streetlight_Glass"), rail = Lit("BridgeRail", "#5F8F7A", 0.35f);
            Mesh cube = Cube(); var lamps = _anchor.lampPositions.ToList(); var boxes = new List<(string, Vector3, Quaternion, Vector3, Vector3)>(); var batch = new Batch();

            foreach (var r in lines)
            {
                if (r.w <= 0f) continue; // Tohachi-doro is complete in the map
                var path = new RoadPath(r.p.Select(q => new Vector3(q.x, 0, q.y)));
                int n = Mathf.CeilToInt(path.Length / 3f) + 1;
                var c = new Vector3[n]; var f = new Vector3[n]; var y = new float[n]; var use = new bool[n]; var river = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    c[i] = path.Sample(i * 3f, 0f, out f[i]);
                    use[i] = !CourseRoad(c[i]);
                    Vector3 rt = Vector3.Cross(Vector3.up, f[i]);
                    y[i] = float.MinValue;
                    foreach (float k in new[] { -1f, -0.66f, -0.33f, 0f, 0.33f, 0.66f, 1f }) { Vector3 q = c[i] + rt * (k * (r.h + r.w * 0.8f)); y[i] = Mathf.Max(y[i], GroundAt(q.x, q.z, out _)); }
                    y[i] += 0.03f;
                    int hits = Physics.RaycastNonAlloc(new Vector3(c[i].x, 90f, c[i].z), Vector3.down, Down, 140f, CyclawLayers.WorldMask);
                    for (int k = 0; k < hits; k++) if (Down[k].collider.name.Contains("River_Water")) { river[i] = true; y[i] = Mathf.Max(y[i], Down[k].point.y + 0.75f); }
                }
                Smooth(y, 14);
                bool Cross(Vector3 q, float m) => lines.Any(o => o.id != r.id && !(o.id[0] == r.id[0]) && Dist(V(q.x, q.z), o.p) < o.h + m);
                bool NearJ(Vector3 q, float m) => junctions.Any(j => (j - V(q.x, q.z)).sqrMagnitude < m * m);

                Ribbon road = new Ribbon(), side = new Ribbon(), paint = new Ribbon(), tact = new Ribbon();
                for (int a = 0; a < n;)
                {
                    if (!use[a]) { a++; continue; }
                    int b = a; while (b + 1 < n && use[b + 1]) b++;
                    if (b - a < 2) { a = b + 1; continue; }
                    int a0 = Mathf.Max(0, a - 1), b0 = Mathf.Min(n - 1, b + 1); // slips a little under the finished road
                    Vector3 P(int i, float lat, float up) { Vector3 q = c[i] + Vector3.Cross(Vector3.up, f[i]) * lat; q.y = y[i] + up; return q; }
                    float E(int i) => i < a || i > b ? -0.06f : 0f;
                    var rows = new List<Vector3[]>();
                    for (int i = a0; i <= b0; i++) rows.Add(new[] { P(i, -r.h - 0.25f, -0.5f), P(i, -r.h - 0.2f, E(i)), P(i, 0, E(i)), P(i, r.h + 0.2f, E(i)), P(i, r.h + 0.25f, -0.5f) });
                    road.Rows(rows, new[] { 0f, 0f, 4f, 8f, 8f }, 0.125f); // the asphalt picture spans the road once; its edge lines are in it

                    foreach (float s in new[] { -1f, 1f })
                    {
                        var run = new List<int>();
                        void Flush()
                        {
                            if (run.Count > 2)
                            {
                                float[] u = { -0.2f, 0f, r.w, r.w + 0.25f };
                                var rs = run.Select(i => new[] { P(i, s * r.h, -0.2f), P(i, s * r.h, 0.13f), P(i, s * (r.h + r.w), 0.13f), P(i, s * (r.h + r.w + 0.03f), -0.9f) }).ToList();
                                if (s < 0f) { foreach (var q in rs) System.Array.Reverse(q); u = u.Reverse().ToArray(); }
                                side.Rows(rs, u, 0.5f);
                                if (r.w > 1.5f) tact.Rows(run.Select(i => new[] { P(i, s * (r.h + r.w * 0.5f) - 0.15f, 0.142f), P(i, s * (r.h + r.w * 0.5f) + 0.15f, 0.142f) }).ToList(), new[] { 0f, 0.3f }, 1f);
                            }
                            run.Clear();
                        }
                        for (int i = a; i <= b; i++)
                        {
                            Vector3 o = P(i, s * (r.h + r.w + 2.1f), 0f);
                            GroundAt(o.x, o.z, out bool st);
                            if (st || Cross(P(i, s * (r.h + r.w * 0.5f), 0f), 1.2f)) Flush(); else run.Add(i);
                        }
                        Flush();
                    }
                    for (int i = a; i + 2 <= b; i += 3) // centre line, 6 m on 3 m off
                        if (!NearJ(c[i], 15f) && !NearJ(c[i + 2], 15f) && !Cross(c[i], 3f) && !Cross(c[i + 2], 3f))
                            paint.Rows(new[] { i, i + 1, i + 2 }.Select(k => new[] { P(k, -0.08f, 0.012f), P(k, 0.08f, 0.012f) }).ToList(), new[] { 0f, 0.16f }, 1f);

                    int step = 0;
                    for (int i = a + 3; i <= b - 3; i++)
                    {
                        if (river[i] || river[i - 1] || river[i + 1])
                            foreach (float s in new[] { -1f, 1f })
                            {
                                Vector3 q = P(i, s * (r.h + r.w - 0.12f), 0.13f); Quaternion ro = Quaternion.LookRotation(f[i]);
                                batch.Add(rail, cube, Matrix4x4.TRS(q + Vector3.up * 1.0f, ro, new Vector3(0.10f, 0.10f, 3.05f)));
                                batch.Add(rail, cube, Matrix4x4.TRS(q + Vector3.up * 0.55f, ro, new Vector3(0.05f, 0.06f, 3.05f)));
                                batch.Add(rail, cube, Matrix4x4.TRS(q + Vector3.up * 0.5f, ro, new Vector3(0.10f, 1.0f, 0.10f)));
                                boxes.Add(("BridgeRail", q, ro, new Vector3(0, 0.55f, 0), new Vector3(0.14f, 1.1f, 3.05f)));
                            }
                        if (++step % 9 != 0) continue;
                        float sd = step / 9 % 2 == 0 ? 1f : -1f; Vector3 l = P(i, sd * (r.h + r.w - 0.22f), 0.1f), o = P(i, sd * (r.h + r.w + 1.4f), 0f);
                        GroundAt(o.x, o.z, out bool mouth);
                        if (mouth || Cross(l, 2f) || NearJ(l, 16f) || Physics.CheckCapsule(l + Vector3.up * 0.8f, l + Vector3.up * 5f, 0.3f, CyclawLayers.WorldMask)) continue;
                        Quaternion lr = Quaternion.LookRotation(f[i]); Vector3 inn = -Vector3.Cross(Vector3.up, f[i]) * sd;
                        batch.Add(pole, cube, Matrix4x4.TRS(l + Vector3.up * 3.2f, lr, new Vector3(0.12f, 6.4f, 0.12f)));
                        batch.Add(pole, cube, Matrix4x4.TRS(l + Vector3.up * 6.35f + inn * 0.7f, lr, new Vector3(1.5f, 0.08f, 0.08f)));
                        batch.Add(glass, cube, Matrix4x4.TRS(l + Vector3.up * 6.27f + inn * 1.4f, lr, new Vector3(0.6f, 0.10f, 0.26f)));
                        boxes.Add(("LampPole", l, lr, new Vector3(0, 2f, 0), new Vector3(0.16f, 4f, 0.16f)));
                        lamps.Add(l + Vector3.up * 6.1f + inn * 1.4f);
                    }
                    a = b + 1;
                }
                road.Build("TownMain_Road_" + r.id, asphalt, parent, true);
                side.Build("TownMain_Sidewalk_" + r.id, walk, parent, true);
                paint.Build("TownMain_Paint_" + r.id, white, parent, false);
                tact.Build("TownMain_Tactile_" + r.id, yellow, parent, false);
                Physics.SyncTransforms();
            }
            MissingStreets(parent, MapMat("Mat_Asphalt_Residential"));
            batch.Bake(parent, "TownMain_Furniture");
            AddBoxes(parent, boxes);
            _anchor.lampPositions = lamps.ToArray();
            Physics.SyncTransforms();
        }

        // Streets the survey has but the simple map never drew: people and small cars need them, and dead ends look broken
        private static void MissingStreets(Transform parent, Material asphalt)
        {
            var cells = new Dictionary<Vector2Int, Ribbon>(); int count = 0; float metres = 0f;
            foreach (string line in File.ReadAllLines(TownFile))
            {
                if (line[0] != 'R') continue;
                string[] w = line.Split(' '); float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                float wide = F(2); if (wide < 4f || wide > 9f) continue;
                var pl = new List<Vector3>(); for (int i = 3; i + 1 < w.Length; i += 2) pl.Add(new Vector3(F(i), 0, F(i + 1)));
                var path = new RoadPath(pl); if (!path.Valid || path.Length < 6f) continue;
                int n = Mathf.CeilToInt(path.Length / 3f) + 1; var miss = new bool[n]; var c = new Vector3[n]; var f = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    c[i] = path.Sample(Mathf.Min(i * 3f, path.Length), 0f, out f[i]);
                    float gy = TerrainY(c[i].x, c[i].z), top = float.MinValue;
                    int hits = Physics.RaycastNonAlloc(new Vector3(c[i].x, 90f, c[i].z), Vector3.down, Down, 140f, CyclawLayers.WorldMask);
                    for (int k = 0; k < hits; k++) { string s = Down[k].collider.name; if (s.Contains("Street") && !s.Contains("light") || s.Contains("_Road") || s.Contains("Kaido_Main") || s.Contains("Junction") || s.Contains("BikeLane") || s.Contains("Sidewalk")) top = Mathf.Max(top, Down[k].point.y); }
                    bool st = top > gy + 0.015f; // a street under the soil is as good as none
                    miss[i] = !st && c[i].x > -570f && c[i].x < 850f && c[i].z > -965f && c[i].z < 1020f
                              && !Physics.CheckCapsule(new Vector3(c[i].x, gy + wide * 0.34f + 0.7f, c[i].z), new Vector3(c[i].x, gy + 3.2f, c[i].z), wide * 0.34f, CyclawLayers.WorldMask);
                }
                for (int a = 0; a < n; a++)
                {
                    if (!miss[a]) continue;
                    int b = a; while (b + 1 < n && miss[b + 1]) b++;
                    if (b - a >= 2)
                    {
                        int a0 = Mathf.Max(0, a - 1), b0 = Mathf.Min(n - 1, b + 1); float h = Mathf.Min(wide, 6.4f) * 0.5f;
                        var y = new float[b0 - a0 + 1];
                        for (int i = a0; i <= b0; i++)
                        {
                            Vector3 rt = Vector3.Cross(Vector3.up, f[i]); float m = float.MinValue;
                            foreach (float k in new[] { -1f, -0.5f, 0f, 0.5f, 1f }) { Vector3 q = c[i] + rt * (k * h); m = Mathf.Max(m, GroundAt(q.x, q.z, out _)); }
                            y[i - a0] = m + 0.045f;
                        }
                        Smooth(y, 8);
                        var rows = new List<Vector3[]>();
                        for (int i = a0; i <= b0; i++) { Vector3 rt = Vector3.Cross(Vector3.up, f[i]); Vector3 P(float l, float up) { Vector3 q = c[i] + rt * l; q.y = y[i - a0] + up; return q; } rows.Add(new[] { P(-h - 0.05f, -0.4f), P(-h, 0), P(0, 0), P(h, 0), P(h + 0.05f, -0.4f) }); }
                        var key = Vector2Int.FloorToInt(V(c[a].x, c[a].z) / 300f);
                        if (!cells.TryGetValue(key, out var rb)) cells[key] = rb = new Ribbon();
                        rb.Rows(rows, new[] { -h - 0.4f, -h, 0f, h, h + 0.4f }, 0.25f);
                        count++; metres += (b - a) * 3f;
                    }
                    a = b;
                }
            }
            foreach (var kv in cells) kv.Value.Build($"Town_Streets_{kv.Key.x}_{kv.Key.y}", asphalt, parent, true);
            Physics.SyncTransforms();
            Debug.Log($"[CyclawPolish] missing streets drawn: {count} pieces, {metres:0} m");
        }

        // The ground mesh is coarse and covered the Nogawa in places
        private static void River()
        {
            foreach (var (name, up) in new[] { ("Nogawa_River_Banks", 0.03f), ("Nogawa_River_Water", 0.12f) })
            {
                var t = Find(name); if (t == null) continue;
                var mf = t.GetComponent<MeshFilter>(); Mesh src = Original(mf), m = Object.Instantiate(src);
                var v = src.vertices; int raised = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = mf.transform.TransformPoint(v[i]);
                    if (p.x < -620f || p.x > 900f || p.z < -990f || p.z > 1050f) continue;
                    float g = float.MinValue;
                    for (int k = 0; k < 9; k++) { float a = k * 0.785f, r = k == 8 ? 0f : 3.5f; g = Mathf.Max(g, TerrainY(p.x + Mathf.Cos(a) * r, p.z + Mathf.Sin(a) * r, -50f)); }
                    if (g + up <= p.y) continue;
                    p.y = g + up; v[i] = mf.transform.InverseTransformPoint(p); raised++;
                }
                m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds();
                mf.sharedMesh = Save(m, "Fit_" + name);
                var c = t.GetComponent<MeshCollider>(); if (c != null) { c.sharedMesh = null; c.sharedMesh = mf.sharedMesh; }
                Debug.Log($"[CyclawPolish] {name}: {raised} of {v.Length} points raised to the ground");
            }
            Physics.SyncTransforms();
        }
    }
}
