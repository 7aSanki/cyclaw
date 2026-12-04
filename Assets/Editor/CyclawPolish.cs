using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = System.Random;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Repeatable art / physics pass over the imported Maya scene. Nothing in the FBX files is touched:
    /// merged meshes are re-generated (trees, poles, guardrails moved off the bike lane), colliders are added,
    /// the roadside is dressed, and the bicycle is split into a working rig.
    /// </summary>
    public static partial class CyclawPolish
    {
        private const string Gen = "Assets/Art/Map/Generated";
        private const string RootName = "KoganeiPolish";
        private static KoganeiMapAnchor _anchor;
        private static Transform _root;
        private static readonly List<(RoadPath path, List<Vector3> pts)> Routes = new List<(RoadPath, List<Vector3>)>();

        [MenuItem("Cyclaw/Polish Koganei Scene")]
        public static void Run()
        {
            if (!Apply()) return;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }

        public static bool Apply()
        {
            _anchor = UnityEngine.Object.FindAnyObjectByType<KoganeiMapAnchor>();
            if (_anchor == null || _anchor.mapRoot == null) { Debug.LogError("[CyclawPolish] KoganeiMapAnchor / map not found. Open Assets/Scenes/CyclawMain.unity first."); return false; }
            if (!AssetDatabase.IsValidFolder(Gen)) AssetDatabase.CreateFolder("Assets/Art/Map", "Generated");
            var old = GameObject.Find(RootName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            _root = new GameObject(RootName).transform;

            // A newly exported FBX may bring new meshes and materials
            CyclawSceneSetup.RemapKoganeiMaterials(_anchor.mapRoot.gameObject);
            CyclawSceneSetup.AddSmartMapColliders(_anchor.mapRoot.gameObject);
            RefreshColliders();
            ProjectSetup();
            Materials();
            MapColliders();
            Physics.SyncTransforms();
            ReadRoutes();
            CutOldBuildings();
            TownGround();
            Furniture();
            Physics.SyncTransforms();
            Roadside();
            Physics.SyncTransforms();
            Tohachi();
            ShopSite();
            MainRoads();
            TownBake();
            BikeRig();
            Debug.Log("[CyclawPolish] Done.");
            return true;
        }

        private static void RefreshColliders()
        {
            foreach (var mc in _anchor.mapRoot.GetComponentsInChildren<MeshCollider>(true))
            {
                var mf = mc.GetComponent<MeshFilter>();
                if (mf != null && mc.sharedMesh != mf.sharedMesh) mc.sharedMesh = mf.sharedMesh;
            }
        }

        // ------------------------------------------------------------ project
        private static void ProjectSetup()
        {
            // Layer names
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            layers.GetArrayElementAtIndex(CyclawLayers.Actor).stringValue = "Actor";
            layers.GetArrayElementAtIndex(CyclawLayers.Ragdoll).stringValue = "Ragdoll";
            layers.GetArrayElementAtIndex(CyclawLayers.Prop).stringValue = "Prop";
            layers.GetArrayElementAtIndex(CyclawLayers.Car).stringValue = "Car";
            tags.ApplyModifiedPropertiesWithoutUndo();

            // Shaders that are only created from code must survive a player build
            var gs = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var inc = gs.FindProperty("m_AlwaysIncludedShaders");
            foreach (string n in new[] { "Cyclaw/Sky", "Cyclaw/Foliage", "Cyclaw/Character", "Universal Render Pipeline/Particles/Unlit" })
            {
                Shader s = Shader.Find(n);
                if (s == null) { Debug.LogError("[CyclawPolish] Missing shader " + n); continue; }
                bool has = false;
                for (int i = 0; i < inc.arraySize; i++) has |= inc.GetArrayElementAtIndex(i).objectReferenceValue == s;
                if (has) continue;
                inc.InsertArrayElementAtIndex(inc.arraySize);
                inc.GetArrayElementAtIndex(inc.arraySize - 1).objectReferenceValue = s;
            }
            gs.ApplyModifiedPropertiesWithoutUndo();

            // Keeps the URP/Lit variants used by runtime materials (emission, cut-out, both) in builds
            for (int i = 0; i < 4; i++)
            {
                string path = $"Assets/Resources/Cyclaw/VariantKeeper_{i}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                var m = new Material(CyclawPalette.GetUrpLitShader());
                if ((i & 1) != 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.white); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
                if ((i & 2) != 0) { m.SetFloat("_AlphaClip", 1f); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450; }
                AssetDatabase.CreateAsset(m, path);
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp)
            {
                rp.supportsHDR = true;
                rp.shadowDistance = 95f;
                rp.shadowCascadeCount = 4;
                rp.mainLightShadowmapResolution = 4096;
                rp.msaaSampleCount = 4;
                EditorUtility.SetDirty(rp);
            }
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/CyclawVolumeProfile.asset");
            if (profile != null)
            {
                if (profile.TryGet<Tonemapping>(out var t)) { t.mode.overrideState = true; t.mode.value = TonemappingMode.Neutral; EditorUtility.SetDirty(t); }
                if (profile.TryGet<ColorAdjustments>(out var ca)) { ca.postExposure.overrideState = true; EditorUtility.SetDirty(ca); }
                if (profile.TryGet<Vignette>(out var v)) { v.intensity.value = 0.18f; EditorUtility.SetDirty(v); }
                EditorUtility.SetDirty(profile);
            }
            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 900f; cam.nearClipPlane = 0.22f;
                var d = cam.GetUniversalAdditionalCameraData();
                d.renderPostProcessing = true;
                d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { l.shadows = LightShadows.Soft; l.shadowBias = 0.08f; l.shadowNormalBias = 0.25f; }
        }

        // ------------------------------------------------------------ materials
        private static Material MapMat(string n) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Map/Materials/{n}.mat");

        private static void Tint(string mat, string hex, float smooth = -1f, float boost = 1f)
        {
            Material m = MapMat(mat);
            if (m == null) return;
            Color c = CyclawPalette.Hex(hex) * boost; c.a = 1f;
            m.SetColor("_BaseColor", c);
            if (smooth >= 0f) m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
        }

        private static void Materials()
        {
            // Lift the dark Maya colours into a sunny, toy-like range (asphalt uses a softened copy of its texture)
            Tint("Mat_Tex_Asphalt_JP", "#FFFFFF", 0.12f);
            MapMat("Mat_Tex_Asphalt_JP").SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Map/Textures/tex_road_asphalt_soft.png"));
            Tint("Mat_Asphalt_Secondary", "#6E727C", 0.12f);
            Tint("Mat_Asphalt_Residential", "#7A7D86", 0.12f);
            Tint("Mat_Campus_Paving_Asphalt", "#868A92", 0.1f);
            Tint("Mat_Tex_Sidewalk_JP", "#FFF4E4", 0.12f, 1.12f);
            Tint("Mat_Sidewalk_Concrete", "#CFC8BC", 0.12f);
            Tint("Mat_BikeLane_Blue", "#2F86E8", 0.2f);
            Tint("Mat_Road_Centerline", "#F6F3EA", 0.15f);
            Tint("Mat_Tex_Bldg_Res_Beige", "#FFF3DC", 0.15f, 1.15f);
            Tint("Mat_Tex_Bldg_Res_Brown", "#FFE2CC", 0.15f, 1.2f);
            Tint("Mat_Tex_Bldg_Res_Grey", "#F3F8FF", 0.15f, 1.15f);
            Tint("Mat_Tex_Bldg_Res_Warm", "#FFEBD2", 0.15f, 1.15f);
            Tint("Mat_Tex_Bldg_MidRise", "#FFFAF0", 0.15f, 1.1f);
            Tint("Mat_Window_DarkGlass", "#3F6C92", 0.88f);
            Tint("Mat_Wall_SlateGrey", "#76808F", 0.2f);
            Tint("Mat_Lawn_Green", "#7CC255", 0.05f);
            Tint("Mat_Roof_Grey", "#7F8792", 0.2f);
            Tint("Mat_Guardrail_White", "#F4F6F6", 0.4f);
            Tint("Mat_Pole_Metal", "#A9B0B8", 0.35f);
            Tint("Mat_Campus_Fence_Blue", "#3F8FE6", 0.3f);

            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Cyclaw/noise.png");
            if (AssetImporter.GetAtPath("Assets/Resources/Cyclaw/noise.png") is TextureImporter ni && ni.sRGBTexture) { ni.sRGBTexture = false; ni.SaveAndReimport(); }
            foreach (string n in new[] { "Mat_Terrain_Stage1_Zoom19", "Mat_Terrain_GoogleMaps_Satellite", "Mat_Terrain_Kaido_North", "Mat_Terrain_Kaido_South" })
            {
                Material m = MapMat(n);
                if (m == null) continue;
                m.SetColor("_BaseColor", new Color(1.02f, 1.0f, 0.94f));
                m.SetFloat("_Smoothness", 0.02f);
                m.EnableKeyword("_DETAIL_MULX2");
                m.SetTexture("_DetailAlbedoMap", noise);
                m.SetFloat("_DetailAlbedoMapScale", 0.28f);
                m.SetTextureScale("_DetailAlbedoMap", n.Contains("Stage1") ? new Vector2(90, 290) : n.Contains("Kaido") ? new Vector2(190, 190) : new Vector2(310, 510));
                EditorUtility.SetDirty(m);
            }
            // Lit windows at night: mask textures, colour driven per renderer at runtime
            foreach (var (mat, tex) in new[] {
                ("Mat_Tex_Bldg_Commercial", "emis_bldg_commercial_curtain"), ("Mat_Tex_Bldg_MidRise", "emis_bldg_midrise_tile"),
                ("Mat_Tex_Bldg_Res_Beige", "emis_bldg_res_beige"), ("Mat_Tex_Bldg_Res_Brown", "emis_bldg_res_brown"),
                ("Mat_Tex_Bldg_Res_Grey", "emis_bldg_res_grey"), ("Mat_Tex_Bldg_Res_Warm", "emis_bldg_res_warm") })
                Emissive(MapMat(mat), AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Art/Map/Textures/{tex}.png"));
            Emissive(MapMat("Mat_Window_DarkGlass"), null);
            Emissive(MapMat("Mat_Streetlight_Glass"), null);
            foreach (string s in new[] { "7Eleven", "FamilyMart", "Marugen", "McDonalds", "KaidoShops" })
            {
                Material m = MapMat("Mat_Sign_" + s);
                if (m != null) Emissive(m, m.GetTexture("_BaseMap") as Texture2D);
            }
        }

        private static void Emissive(Material m, Texture2D map)
        {
            if (m == null) return;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetTexture("_EmissionMap", map);
            m.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(m);
        }

        // ------------------------------------------------------------ colliders
        private static Transform Find(string n) => _anchor.mapRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);

        private static void MapColliders()
        {
            foreach (var mf in Find("GRP_Background").GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name.Contains("Architectural_Details") || mf.GetComponent<Collider>() != null) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            // Painted guide ribbon from Maya is replaced by road arrows; static fake signals by working ones
            foreach (string n in new[] { "Stage1_Navigation_Guide_Line_850m", "Traffic_Signals_Overhead" })
            {
                var t = Find(n);
                if (t != null) t.gameObject.SetActive(false);
            }
            foreach (var r in _anchor.mapRoot.GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("Terrain") || r.name.Contains("River")) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ route space
        private static void ReadRoutes()
        {
            Routes.Clear();
            EdgeCache.Clear();
            _anchor.Initialize(_anchor.mapRoot);
            foreach (int st in new[] { 2, 3 })
            {
                _anchor.BuildStageRoute(CyclawDatabase.Stages[st]);
                // Dense, so heights and directions are right on the station hill too
                var pts = new List<Vector3>();
                for (float d = 0f; d < _anchor.ActiveRouteLength; d += 4f) pts.Add(_anchor.SampleRouteByDistance(d, 0f, out _));
                Routes.Add((new RoadPath(pts), pts));
            }
        }

        /// <summary>Nearest course: distance along, signed lateral, and the road's right vector.</summary>
        private static bool ProjectOn(int only, Vector3 p, float maxDist, out float s, out float lat, out Vector3 right)
        {
            var all = Routes.ToList();
            Routes.Clear(); Routes.Add(all[only]);
            bool ok = Project(p, maxDist, out _, out s, out lat, out right);
            Routes.Clear(); Routes.AddRange(all);
            return ok;
        }

        private static bool Project(Vector3 p, float maxDist, out int route, out float s, out float lat, out Vector3 right)
        {
            route = -1; s = lat = 0f; right = Vector3.right;
            float best = maxDist;
            for (int r = 0; r < Routes.Count; r++)
            {
                float acc = 0f;
                var pts = Routes[r].pts;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    Vector3 a = pts[i], ab = pts[i + 1] - a; ab.y = 0f;
                    float len = ab.magnitude;
                    if (len < 0.01f) continue;
                    Vector3 ap = p - a; ap.y = 0f;
                    float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / (len * len));
                    Vector3 d = ap - ab * t;
                    if (d.magnitude < best - 0.01f)
                    {
                        best = d.magnitude; route = r; s = acc + len * t;
                        right = Vector3.Cross(Vector3.up, ab / len);
                        lat = Vector3.Dot(d, right);
                    }
                    acc += len;
                }
            }
            return route >= 0;
        }

        // ------------------------------------------------------------ mesh helpers
        private class Island { public List<int> verts = new List<int>(); public List<int> tris = new List<int>(); public Bounds b; }

        private static List<Island> Islands(Mesh m, Matrix4x4 l2w)
        {
            Vector3[] v = m.vertices; int[] t = m.triangles;
            var key = new Dictionary<Vector3, int>(); var id = new int[v.Length]; var par = new List<int>();
            for (int i = 0; i < v.Length; i++)
            {
                if (!key.TryGetValue(v[i], out int k)) { k = par.Count; par.Add(k); key[v[i]] = k; }
                id[i] = k;
            }
            int F(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = F(id[t[i]]), b = F(id[t[i + 1]]); if (a != b) par[a] = b;
                b = F(id[t[i + 1]]); int c = F(id[t[i + 2]]); if (b != c) par[b] = c;
            }
            var map = new Dictionary<int, Island>();
            for (int i = 0; i < v.Length; i++)
            {
                int r = F(id[i]); Vector3 p = l2w.MultiplyPoint3x4(v[i]);
                if (!map.TryGetValue(r, out var isl)) map[r] = isl = new Island { b = new Bounds(p, Vector3.zero) };
                isl.verts.Add(i); isl.b.Encapsulate(p);
            }
            for (int i = 0; i < t.Length; i += 3) { var isl = map[F(id[t[i]])]; isl.tris.Add(t[i]); isl.tris.Add(t[i + 1]); isl.tris.Add(t[i + 2]); }
            return map.Values.ToList();
        }

        private static Mesh Save(Mesh m, string name)
        {
            string path = $"{Gen}/{name}.asset";
            m.name = name;
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex != null) { ex.Clear(); EditorUtility.CopySerialized(m, ex); EditorUtility.SetDirty(ex); return ex; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Material SaveMat(string name, Shader sh, Action<Material> set)
        {
            string path = $"{Gen}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            set(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material Lit(string name, string hex, float smooth = 0.15f) =>
            SaveMat(name, CyclawPalette.GetUrpLitShader(), m => { m.SetColor("_BaseColor", CyclawPalette.Hex(hex)); m.SetFloat("_Smoothness", smooth); });

        // ------------------------------------------------------------ street furniture
        private static void Furniture()
        {
            SettleMerged("Utility_Poles_Denchu", true);
            SettleMerged("Bus_Stop_Shelters", true);
            var lamps = SettleMerged("Streetlights_Luminaires", false);
            // Light the carriageway, not the tree crowns: hang the actual light 1.8 m further over the road
            for (int i = 0; i < lamps.Count; i++)
                if (Project(lamps[i], 10.5f, out _, out _, out float lat, out Vector3 right)) lamps[i] += right * (-Mathf.Sign(lat) * 1.8f) + Vector3.down * 0.9f;
            _anchor.lampPositions = lamps.ToArray();
            EditorUtility.SetDirty(_anchor);
            Zebras();
            Railings();
            CampusFence();
            Trees();
        }

        private static float GroundY(Vector3 p, float fallback, float up = 3f) =>
            Physics.Raycast(new Vector3(p.x, p.y + up, p.z), Vector3.down, out var h, up + 14f, CyclawLayers.WorldMask) ? h.point.y : fallback;

        private static readonly List<(Vector3 pos, float dy)> Settled = new List<(Vector3, float)>();

        /// <summary>
        /// Re-bakes a merged mesh object by object (a pole with its arms counts as one object): moved off the walking
        /// and riding lines, and dropped onto the real ground, because Maya placed everything at one height per road.
        /// </summary>
        private static List<Vector3> SettleMerged(string name, bool standing)
        {
            var centres = new List<Vector3>();
            var src = Find(name);
            if (src == null) return centres;
            if (name == "Utility_Poles_Denchu") Settled.Clear();
            var mesh = UnityEngine.Object.Instantiate(src.GetComponent<MeshFilter>().sharedMesh);
            Vector3[] v = mesh.vertices;
            var groups = new List<List<Island>>();
            foreach (var isl in Islands(mesh, src.localToWorldMatrix))
            {
                Vector3 c = isl.b.center; c.y = 0f;
                var g = groups.FirstOrDefault(x => { Vector3 d = x[0].b.center - c; d.y = 0f; return d.magnitude < (name.StartsWith("Bus") ? 4f : 1.3f); });
                if (g == null) groups.Add(new List<Island> { isl }); else g.Add(isl);
            }
            var keep = new List<int>();
            foreach (var g in groups)
            {
                Bounds b = g[0].b;
                foreach (var i in g) b.Encapsulate(i.b);
                Vector3 c = b.center, shift = Vector3.zero;
                if (Project(c, 10.5f, out int route, out float s, out float lat, out Vector3 right))
                {
                    float al = Mathf.Abs(lat), side = Mathf.Sign(lat);
                    if (al < 4.3f) continue;                        // static signal masts standing over the lane
                    if (InCrossStreet(c)) continue;
                    if (al < 7.0f) shift = right * (side * (TreeLine(route, s, side) - 5.8f));
                }
                if (standing)
                {
                    Vector3 foot = c + shift; foot.y = b.min.y;
                    float dy = GroundY(foot, b.min.y) - 0.05f - b.min.y;
                    if (Mathf.Abs(dy) < 6f) shift.y = dy;
                    Settled.Add((c, shift.y));
                }
                else if (Settled.Count > 0)
                {
                    var near = Settled.OrderBy(x => new Vector2(x.pos.x - c.x, x.pos.z - c.z).sqrMagnitude).First();
                    shift.y = near.dy;
                }
                Vector3 ls = src.InverseTransformVector(shift);
                foreach (var i in g) { foreach (int k in i.verts) v[k] += ls; keep.AddRange(i.tris); }
                centres.Add(c + shift);
            }
            mesh.vertices = v;
            if (mesh.subMeshCount == 1) mesh.triangles = keep.ToArray();
            mesh.RecalculateBounds();
            Rebaked(src, mesh, name + "_Shifted", standing);
            return centres;
        }

        private static void Rebaked(Transform src, Mesh mesh, string name, bool collider)
        {
            mesh = Save(mesh, name);
            var go = new GameObject(name) { isStatic = true };
            go.transform.SetParent(_root, false);
            go.transform.SetPositionAndRotation(src.position, src.rotation);
            go.transform.localScale = src.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            src.gameObject.SetActive(false);
        }

        private static Vector3 OnRoute(int route, float s, float lat, out Vector3 f)
        {
            Vector3 p = Routes[route].path.Sample(s, lat, out f);
            p.y = GroundY(p, p.y, 2.5f);
            return p;
        }

        private static readonly Dictionary<(int, int, int), float> EdgeCache = new Dictionary<(int, int, int), float>();

        /// <summary>Lateral distance where the pavement begins, or -1 where a side street interrupts it.</summary>
        private static float Edge(int route, float s, float side)
        {
            // Median of five, so one odd kerb triangle cannot bend a railing
            var l = new List<float>();
            for (int i = -2; i <= 2; i++) { float v = RawEdge(route, s + i * 1.5f, side); if (v > 0f) l.Add(v); }
            if (l.Count < 4 || RawEdge(route, s, side) < 0f) return -1f;
            l.Sort();
            return l[l.Count / 2];
        }

        private static float RawEdge(int route, float s, float side)
        {
            var key = (route, Mathf.RoundToInt(s), side > 0 ? 1 : 0);
            if (EdgeCache.TryGetValue(key, out float e)) return e;
            e = -1f;
            for (float l = 5.0f; l < 7.2f; l += 0.1f)
                if (TopSurface(Routes[route].path.Sample(s, l * side, out _)).Contains("Sidewalk")) { e = l; break; }
            return EdgeCache[key] = e;
        }

        /// <summary>Trees and poles stand along the outer side of the pavement so people can walk between them and the railing.</summary>
        private static float TreeLine(int route, float s, float side) { float e = Edge(route, s, side); return (e < 0f ? 5.7f : e) + 1.72f; }

        // ------------------------------------------------------------ crossings painted in Maya
        private static void Zebras()
        {
            var src = Find("Road_Markings_Zebra_Crosswalks");
            var mesh = UnityEngine.Object.Instantiate(src.GetComponent<MeshFilter>().sharedMesh);
            Vector3[] v = mesh.vertices;
            Matrix4x4 m = src.localToWorldMatrix;
            var keep = new List<int>();
            foreach (var isl in Islands(mesh, m))
            {
                // Crossings on our two roads were modelled at odd angles; they are repainted square to the road below
                if (Project(isl.b.center, 14.5f, out _, out float s, out float zl, out _) && (Mathf.Abs(zl) < 7.5f || s < 180f)) continue;
                keep.AddRange(isl.tris);
                foreach (int i in isl.verts)
                {
                    Vector3 w = m.MultiplyPoint3x4(v[i]);
                    w.y = GroundY(w, w.y, 1.5f) + 0.035f;            // paint, not 10 cm thick planks
                    v[i] = src.InverseTransformPoint(w);
                }
            }
            mesh.vertices = v; mesh.triangles = keep.ToArray();
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Rebaked(src, mesh, "Zebra_Flat", false);

            var b = new Batch();
            Mesh stripe = CyclawMesh.RoundedBox(new Vector3(0.48f, 0.022f, 3.2f), 0.009f);
            Material white = Lit("RoadPaintWhite", "#F3F1EA", 0.1f);
            foreach (var (route, at) in new[] { (0, 19f), (0, 303f), (0, 334.8f), (0, 599.7f), (0, 769.4f), (1, 1787.8f) })
                for (float x = -4.9f; x <= 4.95f; x += 0.98f)
                {
                    Vector3 p = OnRoute(route, at, x, out Vector3 f);
                    b.Add(white, stripe, Matrix4x4.TRS(p + Vector3.up * 0.010f, Quaternion.LookRotation(f), Vector3.one));
                }
            b.Bake(_root, "Crossings");
        }

        // ------------------------------------------------------------ railings
        private static IEnumerable<StageLayout> LayoutsAt(int route, float s)
        {
            // Courses 1-3 follow route 0, course 4 route 1; course 5 shares route 0 as far as the Tohachi junction
            for (int st = 0; st < 5; st++) if ((st == 3) == (route == 1) && (st < 4 || s < 300f) || s < 172f) yield return StageLayout.For(st);
            yield return StageLayout.Free(route);
        }

        /// <summary>Inside the lanes of a street that crosses the course (plus a margin): nothing may stand there.</summary>
        private static bool InCrossStreet(Vector3 p, float margin = 2.4f)
        {
            for (int st = 2; st < 4; st++)
            {
                int route = st - 2;
                foreach (var c in StageLayout.For(st).crossRoads)
                {
                    Vector3 l = Routes[route].path.Sample(c.leftS, -10f, out _), r = Routes[route].path.Sample(c.rightS, 10f, out _), d = r - l, q = p - l;
                    d.y = q.y = 0f; d.Normalize();
                    float along = Vector3.Dot(q, d), off = (q - d * along).magnitude;
                    if (along > -75f && along < 95f && off < c.laneOffset + margin) return true;
                }
            }
            return false;
        }

        private static bool RailGap(int route, float s)
        {
            if (s < 24f) return true;                                  // campus gate and its crossing
            foreach (var l in LayoutsAt(route, s))
            {
                foreach (var g in l.signals) if (s > g.crossS - 4.5f && s < g.crossS + 4.5f) return true;
                foreach (float x in l.crossings) if (Mathf.Abs(s - x) < 3.6f) return true;
                foreach (float x in l.stops) if (s > x - 1.5f && s < x + 10f) return true;
                foreach (float x in l.cats.Concat(l.balls)) if (Mathf.Abs(s - x) < 2.1f) return true;
                foreach (float x in l.trash) if (s > x - 6.5f && s < x - 1.5f) return true;
            }
            return false;
        }

        private static bool BayOk(int r, float side, float s, List<(int route, float side, float a, float b)> spans)
        {
            float mid = s + 1f, e0 = Edge(r, s, side), e1 = Edge(r, s + 2f, side);
            return spans.Any(x => x.route == r && x.side == side && mid > x.a && mid < x.b) && !RailGap(r, s) && !RailGap(r, s + 2f)
                   && e0 > 0f && e1 > 0f && Mathf.Abs(e0 - e1) <= 0.2f;
        }

        /// <summary>White pipe railings (横断防止柵) where Maya had solid slabs: they follow the hill and open at every crossing.</summary>
        private static void Railings()
        {
            var src = Find("Pedestrian_Guardrails_White");
            var spans = new List<(int route, float side, float a, float b)>();
            foreach (var isl in Islands(src.GetComponent<MeshFilter>().sharedMesh, src.localToWorldMatrix))
                for (int r = 0; r < Routes.Count; r++)
                    if (ProjectOn(r, isl.b.center, 7.5f, out float s, out float lat, out _) && Mathf.Abs(lat) > 4.3f)
                    {
                        float half = new Vector2(isl.b.size.x, isl.b.size.z).magnitude * 0.5f;
                        spans.Add((r, Mathf.Sign(lat), s - half, s + half));
                    }
            src.gameObject.SetActive(false);

            var parent = new GameObject("Railings").transform;
            parent.SetParent(_root, false);
            Material white = Lit("RailWhite", "#F7F7F2", 0.45f);
            Mesh post = CyclawMesh.RoundedBox(new Vector3(0.075f, 0.95f, 0.075f), 0.03f), bar = CyclawMesh.RoundedBox(new Vector3(0.055f, 0.055f, 1f), 0.026f);
            Mesh foot = CyclawMesh.RoundedBox(new Vector3(0.15f, 0.05f, 0.15f), 0.02f);
            const float bay = 2f;
            var done = new HashSet<Vector2Int>();
            var boxes = new List<(string, Vector3, Quaternion, Vector3, Vector3)>();
            for (int r = 0; r < Routes.Count; r++)
            foreach (float side in new[] { -1f, 1f })
            {
                var batch = new Batch();
                int chunk = 0;
                for (float s = 4f; s < Routes[r].path.Length - 6f; s += bay)
                {
                    if ((int)(s / 200f) != chunk) { batch.Bake(parent, $"Rail_{r}_{(side > 0 ? 1 : 0)}_{chunk}"); batch = new Batch(); chunk = (int)(s / 200f); }
                    float mid = s + bay * 0.5f;
                    if (!(BayOk(r, side, s, spans) && (BayOk(r, side, s - bay, spans) || BayOk(r, side, s + bay, spans)))) continue;
                    if (!spans.Any(x => x.route == r && x.side == side && mid > x.a && mid < x.b) || RailGap(r, s) || RailGap(r, s + bay)) continue;
                    float e0 = Edge(r, s, side), e1 = Edge(r, s + bay, side);
                    if (e0 < 0f || e1 < 0f || Mathf.Abs(e0 - e1) > 0.2f) continue;
                    Vector3 a = OnRoute(r, s, side * (e0 + 0.12f), out _), b = OnRoute(r, s + bay, side * (e1 + 0.12f), out _);
                    if (InCrossStreet(a) || InCrossStreet(b)) continue;
                    if (!done.Add(Vector2Int.RoundToInt(new Vector2(a.x, a.z) / 1.4f)) || (b - a).magnitude > bay * 1.4f) continue;
                    Quaternion q = Quaternion.LookRotation(b - a, Vector3.up);
                    Quaternion up = Quaternion.LookRotation(Vector3.ProjectOnPlane(b - a, Vector3.up), Vector3.up);
                    foreach (Vector3 p in new[] { a, b })
                    {
                        batch.Add(white, post, Matrix4x4.TRS(p + Vector3.up * 0.44f, up, Vector3.one));
                        batch.Add(white, foot, Matrix4x4.TRS(p + Vector3.up * 0.015f, up, Vector3.one));
                    }
                    foreach (float h in new[] { 0.30f, 0.58f, 0.86f })
                        batch.Add(white, bar, Matrix4x4.TRS((a + b) * 0.5f + Vector3.up * h, q, new Vector3(1, 1, (b - a).magnitude)));
                    boxes.Add(("Rail", (a + b) * 0.5f, q, new Vector3(0, 0.5f, 0), new Vector3(0.1f, 1.1f, (b - a).magnitude)));
                }
                batch.Bake(parent, $"Rail_{r}_{(side > 0 ? 1 : 0)}_{chunk}");
            }
            AddBoxes(parent, boxes);
        }

        // Colliders come after every ground ray of the pass, otherwise each bay would stand on top of the previous one
        private static void AddBoxes(Transform parent, List<(string name, Vector3 pos, Quaternion rot, Vector3 centre, Vector3 size)> boxes)
        {
            foreach (var b in boxes)
            {
                var c = new GameObject(b.name).AddComponent<BoxCollider>();
                c.transform.SetParent(parent, false);
                c.transform.SetPositionAndRotation(b.pos, b.rot);
                c.center = b.centre; c.size = b.size;
            }
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------ campus fence
        /// <summary>Rebuilds the school fence in 2 m bays and leaves out every bay that would run through a building, car or road.</summary>
        private static void CampusFence()
        {
            var src = Find("HERO_TokyoKogakuin_PerimeterFence");
            if (src == null) return;
            var segs = new List<(Vector3 a, Vector3 b)>();
            foreach (var isl in Islands(src.GetComponent<MeshFilter>().sharedMesh, src.localToWorldMatrix))
            {
                // The low concrete kerb under each panel gives one clean segment per side of the polygon
                if (isl.b.size.y > 0.6f || Mathf.Max(isl.b.size.x, isl.b.size.z) < 2f) continue;
                Vector3[] w = isl.verts.Select(i => src.TransformPoint(src.GetComponent<MeshFilter>().sharedMesh.vertices[i])).ToArray();
                Vector3 a = w[0], b = w[0]; float far = 0f;
                foreach (var p in w) foreach (var q in w) { float d = (p - q).sqrMagnitude; if (d > far) { far = d; a = p; b = q; } }
                a.y = b.y = isl.b.min.y;
                segs.Add((a, b));
            }
            src.gameObject.SetActive(false);
            Physics.SyncTransforms();

            var parent = new GameObject("CampusFence").transform;
            parent.SetParent(_root, false);
            Material blue = Lit("CampusFenceBlue", "#3F8FE6", 0.35f), kerb = Lit("BlockCap", "#B5AD9F");
            Mesh post = CyclawMesh.RoundedBox(new Vector3(0.08f, 1.5f, 0.08f), 0.02f), bar = CyclawMesh.RoundedBox(new Vector3(0.05f, 0.05f, 1f), 0.02f), baseM = CyclawMesh.RoundedBox(new Vector3(0.22f, 0.28f, 1f), 0.03f);
            // Hundreds of thin slats: a plain cube each keeps the baked mesh small
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); Mesh slat = cube.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(cube);
            var batch = new Batch();
            var boxes = new List<(string, Vector3, Quaternion, Vector3, Vector3)>();
            foreach (var (a, b) in segs)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / 2f));
                var ok = new bool[n];
                Vector3 P(float i) { Vector3 p = Vector3.Lerp(a, b, i / n); p.y = GroundY(p, p.y, 1.2f); return p; }
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = P(i), q = P(i + 1), m = (p + q) * 0.5f;
                    string top = TopSurface(m);
                    bool ground = top.StartsWith("Terrain") || top.Contains("Forecourt") || top.Contains("Lawn");
                    ok[i] = ground && Mathf.Abs(p.y - q.y) < 0.5f
                            && !Physics.CheckBox(m + Vector3.up * 1.1f, new Vector3(0.45f, 0.7f, 1.35f), Quaternion.LookRotation(Vector3.ProjectOnPlane(q - p, Vector3.up)), CyclawLayers.WorldMask)
                            && !(Project(m, 8.9f, out _, out _, out _, out _));
                }
                for (int i = 0; i < n; i++)
                {
                    if (!ok[i] || !((i > 0 && ok[i - 1]) || (i < n - 1 && ok[i + 1]))) continue;
                    Vector3 p = P(i), q = P(i + 1), m = (p + q) * 0.5f;
                    Quaternion rot = Quaternion.LookRotation(q - p), up = Quaternion.LookRotation(Vector3.ProjectOnPlane(q - p, Vector3.up));
                    float len = (q - p).magnitude;
                    batch.Add(kerb, baseM, Matrix4x4.TRS(m + Vector3.up * 0.1f, rot, new Vector3(1, 1, len)));
                    foreach (Vector3 e in new[] { p, q }) batch.Add(blue, post, Matrix4x4.TRS(e + Vector3.up * 0.85f, up, Vector3.one));
                    foreach (float h in new[] { 0.42f, 1.45f }) batch.Add(blue, bar, Matrix4x4.TRS(m + Vector3.up * h, rot, new Vector3(1, 1, len)));
                    for (int k = 1; k < 10; k++) batch.Add(blue, slat, Matrix4x4.TRS(Vector3.Lerp(p, q, k / 10f) + Vector3.up * 0.93f, up, new Vector3(0.025f, 1.1f, 0.025f)));
                    boxes.Add(("Fence", m, rot, new Vector3(0, 0.8f, 0), new Vector3(0.22f, 1.6f, len)));
                }
            }
            batch.Bake(parent, "CampusFence");
            AddBoxes(parent, boxes);
        }

        // ------------------------------------------------------------ trees
        private static Mesh FoliageMesh(int seed, (Vector3 c, float r)[] blobs)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            var rng = new Random(seed);
            float minY = blobs.Min(b => b.c.y - b.r), maxY = blobs.Max(b => b.c.y + b.r);
            Vector3 mid = new Vector3(0, (minY + maxY) * 0.45f, 0);
            const int lon = 18, lat = 12;
            foreach (var (c, r) in blobs)
            {
                float tone = (float)rng.NextDouble(), o1 = (float)rng.NextDouble() * 9f, o2 = (float)rng.NextDouble() * 9f;
                int b0 = v.Count;
                for (int i = 0; i <= lat; i++)
                for (int j = 0; j <= lon; j++)
                {
                    float th = Mathf.PI * i / lat, ph = 2f * Mathf.PI * j / lon;
                    Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    // puffy lobes
                    float bump = 0.075f * Mathf.Sin(d.x * 5.2f + o1) * Mathf.Sin(d.y * 4.7f + o2) * Mathf.Sin(d.z * 5.5f + o1) * 2.2f + 0.035f * Mathf.Sin(d.x * 11f + d.y * 9f + o2) * Mathf.Cos(d.z * 10f);
                    Vector3 p = c + Vector3.Scale(d, new Vector3(1f, 0.86f, 1f)) * (r * (1f + bump));
                    v.Add(p);
                    n.Add((d * 0.65f + (p - mid).normalized * 0.35f).normalized);
                    float h = Mathf.InverseLerp(minY, maxY, p.y);
                    col.Add(new Color(tone, h, 0, 0.35f + 0.65f * h));
                }
                for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int k = b0 + i * (lon + 1) + j;
                    t.AddRange(new[] { k, k + 1, k + lon + 1, k + 1, k + lon + 2, k + lon + 1 });
                }
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetColors(col); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh TrunkMesh(float h, float r0, float r1)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            const int seg = 9, rings = 5;
            for (int i = 0; i <= rings; i++)
            for (int j = 0; j <= seg; j++)
            {
                float k = (float)i / rings, a = j * Mathf.PI * 2f / seg;
                float r = Mathf.Lerp(r0, r1, Mathf.Pow(k, 0.5f)) * (i == 0 ? 1.35f : 1f);
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * r + new Vector3(Mathf.Sin(k * 2.2f) * 0.10f, k * h, 0)); n.Add(d);
            }
            for (int i = 0; i < rings; i++)
            for (int j = 0; j < seg; j++) { int k = i * (seg + 1) + j; t.AddRange(new[] { k, k + seg + 1, k + 1, k + 1, k + seg + 1, k + seg + 2 }); }
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }

        private static Mesh[] _leaf; private static Mesh _trunk; private static Material[] _leafMat; private static Material _bark;

        private static void TreeAssets()
        {
            _leaf = new[]
            {
                Save(FoliageMesh(1, new[] { (new Vector3(0, 3.9f, 0), 1.45f), (new Vector3(0.95f, 3.3f, 0.3f), 1.0f), (new Vector3(-0.9f, 3.35f, 0.35f), 0.98f), (new Vector3(0.1f, 3.2f, -0.95f), 0.95f), (new Vector3(0.1f, 4.9f, 0.05f), 0.95f) }), "Leaf_Round"),
                Save(FoliageMesh(2, new[] { (new Vector3(0, 3.2f, 0), 1.2f), (new Vector3(0.1f, 4.4f, 0.1f), 1.08f), (new Vector3(-0.05f, 5.4f, 0), 0.75f), (new Vector3(0.65f, 3.6f, 0.45f), 0.8f), (new Vector3(-0.6f, 3.9f, -0.4f), 0.8f) }), "Leaf_Tall"),
                Save(FoliageMesh(3, new[] { (new Vector3(0, 3.7f, 0), 1.2f), (new Vector3(1.3f, 3.7f, 0.2f), 0.95f), (new Vector3(-1.25f, 3.75f, -0.2f), 0.98f), (new Vector3(0.2f, 3.6f, 1.15f), 0.9f), (new Vector3(-0.2f, 3.65f, -1.15f), 0.9f), (new Vector3(0.3f, 4.5f, 0), 0.9f) }), "Leaf_Wide")
            };
            _trunk = Save(TrunkMesh(3.4f, 0.17f, 0.10f), "TreeTrunk");
            Shader f = Shader.Find("Cyclaw/Foliage");
            Material L(string n, string top, string bot) => SaveMat(n, f, m => { m.SetColor("_TopColor", CyclawPalette.Hex(top)); m.SetColor("_BottomColor", CyclawPalette.Hex(bot)); });
            _leafMat = new[] { L("Leaf_Green", "#8FD14F", "#2E8B4A"), L("Leaf_Fresh", "#B5DC4E", "#4C9A3F"), L("Leaf_Deep", "#62BD5B", "#1F7350"), L("Leaf_Sakura", "#FFC6DA", "#D9799E") };
            _bark = Lit("Bark", "#7A5640", 0.08f);
        }

        private static void Tree(Transform parent, Vector3 pos, Random rng, float scale, bool collider)
        {
            var g = new GameObject("Tree").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
            g.localScale = Vector3.one * (scale * (0.85f + 0.35f * (float)rng.NextDouble()));
            double m = rng.NextDouble();
            void P(string n, Mesh mesh, Material mat) { var c = new GameObject(n); c.transform.SetParent(g, false); c.AddComponent<MeshFilter>().sharedMesh = mesh; c.AddComponent<MeshRenderer>().sharedMaterial = mat; }
            P("Leaves", _leaf[rng.Next(3)], _leafMat[m < 0.42 ? 0 : m < 0.68 ? 1 : m < 0.88 ? 2 : 3]);
            P("Trunk", _trunk, _bark);
            if (!collider) return;
            var cap = g.gameObject.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0, 1.3f, 0); cap.height = 2.6f; cap.radius = 0.17f;
        }

        private static Vector3 OnGround(Vector3 p) => Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var h, 14f, CyclawLayers.WorldMask) ? h.point : p;

        private static void Trees()
        {
            TreeAssets();
            var parent = new GameObject("StreetTrees").transform;
            parent.SetParent(_root, false);
            var rng = new Random(77);
            var fol = Find("Street_Trees_Foliage"); var tr = Find("Street_Trees_Trunks");
            foreach (var isl in Islands(tr.GetComponent<MeshFilter>().sharedMesh, tr.localToWorldMatrix))
            {
                Vector3 c = isl.b.center; c.y = isl.b.min.y;
                if (Project(c, 9.5f, out int route, out float s, out float lat, out Vector3 right))
                {
                    if (Mathf.Abs(lat) < 4.3f) continue;
                    if (Mathf.Abs(lat) < 7.2f) c += right * (Mathf.Sign(lat) * (TreeLine(route, s, Mathf.Sign(lat)) - Mathf.Abs(lat)));
                    if (InCrossStreet(c) || OccludesRule(route, s) || !TopSurface(c).Contains("Sidewalk")) continue;
                }
                Vector3 g = OnGround(c);
                if (Physics.CheckCapsule(g + Vector3.up * 0.7f, g + Vector3.up * 3.6f, 0.45f, CyclawLayers.WorldMask)) continue; // a pole or wall is already here
                Tree(parent, g, rng, 0.92f, true);
            }
            // Standalone low-poly trees around the campus and station
            foreach (string grp in new[] { "Campus_Trees" })
            {
                var t = Find(grp);
                if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                    if (!r.name.ToLowerInvariant().Contains("trunk")) continue;
                    Vector3 c = r.bounds.center; c.y = r.bounds.min.y;
                    Tree(parent, OnGround(c), rng, 1.1f, true);
                }
            }
            fol.gameObject.SetActive(false); tr.gameObject.SetActive(false);
        }

        // Keep sight lines to signals, signs and crossings clear
        private static bool OccludesRule(int route, float s)
        {
            foreach (var l in LayoutsAt(route, s))
            {
                foreach (float x in l.cats) if (Mathf.Abs(s - x) < 3f) return true;
                foreach (var g in l.signals) if (s > g.stopS - 13f && s < g.crossS + 5f) return true;
                foreach (float x in l.stops.Concat(l.crossings)) if (s > x - 9f && s < x + 4f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ roadside dressing
        private class Batch
        {
            public readonly Dictionary<Material, List<CombineInstance>> parts = new Dictionary<Material, List<CombineInstance>>();
            public void Add(Material m, Mesh mesh, Matrix4x4 x)
            {
                if (!parts.TryGetValue(m, out var l)) parts[m] = l = new List<CombineInstance>();
                l.Add(new CombineInstance { mesh = mesh, transform = x });
            }
            public void Bake(Transform parent, string name)
            {
                int i = 0;
                foreach (var kv in parts)
                {
                    var m = new Mesh { indexFormat = IndexFormat.UInt32 };
                    m.CombineMeshes(kv.Value.ToArray(), true, true);
                    m = Save(m, $"{name}_{i++}");
                    var g = new GameObject(name + "_" + kv.Key.name) { isStatic = true };
                    g.transform.SetParent(parent, false);
                    g.AddComponent<MeshFilter>().sharedMesh = m;
                    g.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
                }
            }
        }

        private static bool Free(Vector3 p, Quaternion q, Vector3 half) =>
            !Physics.CheckBox(p + Vector3.up * (half.y + 0.45f), half, q, CyclawLayers.WorldMask, QueryTriggerInteraction.Ignore);

        private static string TopSurface(Vector3 p) => Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var h, 8f, CyclawLayers.WorldMask) ? h.collider.name : "";

        private static bool IsYard(Vector3 p) => TopSurface(p).StartsWith("Terrain");

        /// <summary>Pack models are placed by the town at run time, never saved into the scene.</summary>
        private static readonly List<(string id, Vector3 p, float yaw)> KitProps = new List<(string, Vector3, float)>();
        private static bool _kit;

        private static void Roadside()
        {
            KitProps.Clear(); _kit = CyclawKitImport.Load() != null;
            var parent = new GameObject("Roadside").transform;
            parent.SetParent(_root, false);
            var cols = new GameObject("RoadsideColliders").transform;
            cols.SetParent(parent, false);
            var trees = new GameObject("YardTrees").transform;
            trees.SetParent(parent, false);

            Material hedge = SaveMat("Hedge", Shader.Find("Cyclaw/Foliage"), m => { m.SetColor("_TopColor", CyclawPalette.Hex("#7CC45A")); m.SetColor("_BottomColor", CyclawPalette.Hex("#2B7F49")); m.SetFloat("_Wind", 0.015f); });
            Material block = Lit("BlockWall", "#D9D2C5"), cap = Lit("BlockCap", "#B5AD9F"), wood = Lit("WoodFence", "#B98555"), rail = Lit("FenceWhite", "#F3F1EA", 0.35f);
            Material pot = Lit("Pot", "#C96F4A"), bin = Lit("BinBlue", "#3A82D6", 0.4f);
            Material vend = SaveMat("Vending", CyclawPalette.GetUrpLitShader(), m =>
            {
                var tex = Resources.Load<Texture2D>("Cyclaw/vending");
                m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.5f);
                m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", Color.white * 0.45f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
            Material vendBody = Lit("VendingBody", "#D8343C", 0.5f), vendBlue = Lit("VendingBlue", "#2E76D0", 0.5f);

            Mesh hedgeMesh = Save(FoliageMesh(9, new[] { (new Vector3(-1.25f, 0.42f, 0), 0.62f), (new Vector3(-0.4f, 0.46f, 0.04f), 0.66f), (new Vector3(0.45f, 0.43f, -0.03f), 0.64f), (new Vector3(1.3f, 0.44f, 0.02f), 0.62f) }), "HedgeMesh");
            Mesh bush = Save(FoliageMesh(12, new[] { (new Vector3(0, 0.3f, 0), 0.42f), (new Vector3(0.28f, 0.22f, 0.1f), 0.3f), (new Vector3(-0.26f, 0.24f, -0.05f), 0.3f) }), "BushMesh");
            Mesh wallM = CyclawMesh.RoundedBox(new Vector3(3.0f, 1.15f, 0.14f), 0.02f), capM = CyclawMesh.RoundedBox(new Vector3(3.04f, 0.08f, 0.22f), 0.03f);
            Mesh plank = CyclawMesh.RoundedBox(new Vector3(0.17f, 1.0f, 0.035f), 0.012f), beam = CyclawMesh.RoundedBox(new Vector3(3.0f, 0.07f, 0.05f), 0.015f), post = CyclawMesh.RoundedBox(new Vector3(0.07f, 1.0f, 0.07f), 0.02f);
            Mesh vb = CyclawMesh.RoundedBox(new Vector3(1.0f, 1.83f, 0.72f), 0.04f), potM = CyclawMesh.RoundedBox(new Vector3(0.36f, 0.32f, 0.36f), 0.06f), binM = CyclawMesh.RoundedBox(new Vector3(0.42f, 0.7f, 0.42f), 0.08f);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); Mesh quadM = quad.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(quad);

            var placed = new HashSet<Vector2Int>();
            for (int r = 0; r < Routes.Count; r++)
            {
                var path = Routes[r].path;
                var rng = new Random(400 + r);
                foreach (int side in new[] { -1, 1 })
                {
                    var batch = new Batch();
                    int style = 0, run = 0, chunk = 0;
                    for (float s = 6f; s < path.Length - 6f; s += 3.05f)
                    {
                        if (run-- <= 0) { style = rng.Next(5); run = 3 + rng.Next(6); }
                        if ((int)(s / 220f) != chunk) { batch.Bake(parent, $"Edge_{r}_{side + 1}_{chunk}"); batch = new Batch(); chunk = (int)(s / 220f); }

                        Vector3 p = path.Sample(s, side * 8.75f, out Vector3 f);
                        var cell = Vector2Int.RoundToInt(new Vector2(p.x, p.z) / 2.6f);
                        // +Z faces the road; the piece leans with the hill so neighbours join up
                        Vector3 hill = OnGround(p + f * 1.4f) - OnGround(p - f * 1.4f);
                        if (Mathf.Abs(hill.y) > 0.6f) hill = f;
                        Vector3 toRoad = Vector3.Cross(Vector3.up, f) * -side;
                        Quaternion q = Quaternion.LookRotation(toRoad, Vector3.Cross(toRoad, hill).normalized * -side);
                        if ((q * Vector3.up).y < 0f) q = Quaternion.LookRotation(toRoad, -(q * Vector3.up));
                        if (!IsYard(p) || !IsYard(p + f * 1.5f) || !IsYard(p - f * 1.5f)) continue;
                        p = OnGround(p);
                        if (InCrossStreet(p, 3.5f) || !Free(p, q, new Vector3(1.5f, 0.5f, 0.25f)) || !placed.Add(cell)) continue;
                        Matrix4x4 M(Vector3 o, Quaternion? rot = null, float k = 1f) => Matrix4x4.TRS(p + q * o, q * (rot ?? Quaternion.identity), Vector3.one * k);

                        // Never wall in a shop front: pots only
                        bool shop = new[] { -1.6f, 0f, 1.6f }.Any(x => Physics.Raycast(p + q * new Vector3(x, 1.4f, 0), q * Vector3.back, out var sh, 8f, CyclawLayers.WorldMask) && sh.collider.name.StartsWith("Kaido_ShopFronts"));
                        // Most houses on the main roads open straight to the pavement
                        bool house = _kit && Physics.Raycast(p + Vector3.up * 1.4f, q * Vector3.back, out var hh, 5.5f, CyclawLayers.WorldMask) && hh.collider.name == "Building_Tmp";
                        if (house && new Random(Mathf.RoundToInt(s / 24f) * 7 + side + r * 100).NextDouble() < 0.72) shop = true;
                        int look = shop ? 4 : style;
                        switch (look)
                        {
                            case 0: batch.Add(hedge, hedgeMesh, M(Vector3.zero)); break;
                            case 1:
                                batch.Add(block, wallM, M(new Vector3(0, 0.55f, 0))); batch.Add(cap, capM, M(new Vector3(0, 1.16f, 0)));
                                if (rng.NextDouble() < 0.5) batch.Add(hedge, hedgeMesh, M(new Vector3(0, 0.75f, -0.55f), null, 0.9f));
                                break;
                            case 2:
                                for (int i = 0; i < 14; i++) batch.Add(wood, plank, M(new Vector3(-1.4f + i * 0.215f, 0.55f, 0)));
                                batch.Add(wood, beam, M(new Vector3(0, 0.3f, -0.04f))); batch.Add(wood, beam, M(new Vector3(0, 0.85f, -0.04f)));
                                break;
                            case 3:
                                foreach (float y in new[] { 0.35f, 0.65f, 0.95f }) batch.Add(rail, beam, M(new Vector3(0, y, 0)));
                                for (int i = 0; i < 3; i++) batch.Add(rail, post, M(new Vector3(-1.45f + i * 1.45f, 0.5f, 0)));
                                batch.Add(hedge, hedgeMesh, M(new Vector3(0, 0, -0.7f), null, 0.85f));
                                break;
                            default:
                                if (_kit)
                                {
                                    float yaw = q.eulerAngles.y; void Put(string id, float x, float z, float turn = 0f) => KitProps.Add((id, OnGround(p + q * new Vector3(x, 0, z)), yaw + turn));
                                    switch (rng.Next(house ? 9 : 16))
                                    {
                                        case 0: Put("planter", 0f, -0.1f); break;
                                        case 1: Put("pot_shelf", -0.8f, -0.2f); Put("pot_foliage", 0.1f, -0.1f); Put("pot_foliage", 0.8f, -0.15f); break;
                                        case 2: case 3: for (int i = 0; i < 2 + rng.Next(2); i++) Put(rng.Next(3) == 0 ? "bike_child" : rng.Next(2) == 0 ? "bike_black" : "bike_silver", -0.9f + i * 0.75f, -0.35f, 90f); break;
                                        case 4: Put("azalea", 0f, -0.1f); break;
                                        case 5: Put("menu_ramen", 0.6f, 0f); Put("pot_foliage", -0.6f, -0.1f); break;
                                        case 6: Put("beer_crates", -0.5f, -0.2f); Put("recycle_bin", 0.5f, -0.2f); break;
                                        case 7: foreach (float x in new[] { -1f, -0.3f, 0.5f, 1.1f }) Put("pot_foliage", x, -0.1f); break;
                                    }
                                    break;
                                }
                                for (int i = 0; i < 3; i++) if (rng.NextDouble() < 0.7)
                                {
                                    float x = -1f + i;
                                    batch.Add(pot, potM, M(new Vector3(x, 0.15f, 0.1f))); batch.Add(hedge, bush, M(new Vector3(x, 0.3f, 0.1f), null, 0.8f));
                                }
                                break;
                        }
                        if (look < 4)
                        {
                            var c = new GameObject("Edge").AddComponent<BoxCollider>();
                            c.transform.SetParent(cols, false);
                            c.transform.SetPositionAndRotation(p, q);
                            c.center = new Vector3(0, 0.6f, 0); c.size = new Vector3(3.05f, 1.3f, look == 0 ? 0.9f : 0.25f);
                        }

                        // Pavement-side objects
                        if (!shop && rng.NextDouble() < 0.055 && !OccludesRule(r, s))
                        {
                            bool red = rng.NextDouble() < 0.5;
                            int count = rng.NextDouble() < 0.4 ? 2 : 1;
                            if (_kit)
                            {
                                string[] v = { "vending_red", "vending_blue", "vending_green", "vending_white" }; int first = rng.Next(4);
                                for (int i = 0; i < count; i++) KitProps.Add((v[(first + i) % 4], OnGround(p + q * new Vector3(i * 1.06f - 0.5f, 0, 0.5f)), q.eulerAngles.y));
                                KitProps.Add(("recycle_bin", OnGround(p + q * new Vector3(count == 2 ? 1.35f : 0.35f, 0, 0.45f)), q.eulerAngles.y));
                                continue;
                            }
                            for (int i = 0; i < count; i++)
                            {
                                Vector3 o = new Vector3(i * 1.06f - 0.5f, 0.93f, 0.47f);
                                batch.Add((red ^ (i == 1)) ? vendBody : vendBlue, vb, M(o));
                                batch.Add(vend, quadM, M(o + new Vector3(0, 0, 0.372f), Quaternion.Euler(0, 180, 0)) * Matrix4x4.Scale(new Vector3(0.94f, 1.72f, 1f)));
                            }
                            batch.Add(bin, binM, M(new Vector3(count == 2 ? 1.35f : 0.35f, 0.35f, 0.45f)));
                            var c = new GameObject("Vending").AddComponent<BoxCollider>();
                            c.transform.SetParent(cols, false);
                            c.transform.SetPositionAndRotation(p, q);
                            c.center = new Vector3(0.1f, 0.95f, 0.47f); c.size = new Vector3(count * 1.1f + 0.6f, 1.9f, 0.75f);
                        }
                        // Yard trees behind the edge
                        if (!shop && rng.NextDouble() < 0.30)
                        {
                            Vector3 tp = path.Sample(s, side * (10.8f + (float)rng.NextDouble() * 6f), out _);
                            if (IsYard(tp) && !InCrossStreet(tp, 3f) && Free(OnGround(tp), q, new Vector3(1.3f, 1.5f, 1.3f))) Tree(trees, OnGround(tp), rng, 1.05f, true);
                        }
                    }
                    batch.Bake(parent, $"Edge_{r}_{side + 1}_{chunk}");
                }
            }
        }

        // ------------------------------------------------------------ bicycle
        private static void BikeRig()
        {
            var rv = UnityEngine.Object.FindAnyObjectByType<ProceduralRiderVisual>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Bicycle/Bicycle_Clean.fbx");
            if (rv == null || prefab == null) { Debug.LogError("[CyclawPolish] Bike not found"); return; }
            const float K = 1.35f;
            Transform player = rv.transform, tilt = player.Find("TiltPivot");
            for (int i = tilt.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(tilt.GetChild(i).gameObject);
            Vector3 keepPos = player.position; Quaternion keepRot = player.rotation;
            player.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            tilt.localRotation = Quaternion.identity;

            var src = (GameObject)UnityEngine.Object.Instantiate(prefab);
            src.transform.SetParent(tilt, false);
            src.transform.localPosition = new Vector3(-0.025f * K, 0.19f * K, 0f);
            src.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            src.transform.localScale = Vector3.one * (1.65f * K);

            var model = new GameObject("BicycleModel").transform;
            model.SetParent(tilt, false);
            Transform N(string n, Transform p, Vector3 pos) { var t = new GameObject(n).transform; t.SetParent(p, false); t.position = pos; return t; }

            Material paint = Lit("Bike_Paint", "#2B6CB0", 0.7f), metal = SaveMat("Bike_Metal", CyclawPalette.GetUrpLitShader(), m => { m.SetColor("_BaseColor", CyclawPalette.Hex("#C9D2DC")); m.SetFloat("_Smoothness", 0.75f); m.SetFloat("_Metallic", 0.55f); });
            Material rubber = Lit("Bike_Rubber", "#262A31", 0.2f), leather = Lit("Bike_Saddle", "#7A4A2A", 0.35f), basketMat = Lit("Bike_Basket", "#B9C2CC", 0.45f);

            var mfs = src.GetComponentsInChildren<MeshFilter>().ToDictionary(m => m.name.Substring(m.name.LastIndexOf(':') + 1), m => m);
            Vector3 C(string n) => mfs[n].GetComponent<Renderer>().bounds.center;

            Vector3 pedR = (C("polySurface5") + C("polySurface6")) * 0.5f, pedL = (C("polySurface7") + C("polySurface8")) * 0.5f;
            Vector3 crankC = (pedR + pedL) * 0.5f; crankC.x = 0f;
            rv.crankPivot = N("CrankPivot", model, crankC);
            rv.pedalL = N("PedalL", rv.crankPivot, pedL);
            rv.pedalR = N("PedalR", rv.crankPivot, pedR);
            rv.steerPivot = N("SteerPivot", model, new Vector3(0, 0.69f * K, 0.36f * K));
            Vector3 up = new Vector3(0, 0.49f, -0.13f).normalized;
            rv.steerPivot.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.right, up), up);

            GameObject Baked(string n, Transform p, Mesh mesh, Material mat)
            {
                var g = new GameObject(n); g.transform.SetParent(p, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = mat;
                return g;
            }
            // Bakes chosen islands of a source mesh into the local space of a rig node
            Mesh Extract(MeshFilter mf, IEnumerable<Island> isl, Transform space, string name)
            {
                Mesh m = mf.sharedMesh; Vector3[] v = m.vertices, nr = m.normals;
                Matrix4x4 x = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var ov = new List<Vector3>(); var on = new List<Vector3>(); var ot = new List<int>(); var map = new Dictionary<int, int>();
                foreach (var i in isl) foreach (int t in i.tris)
                {
                    if (!map.TryGetValue(t, out int k)) { k = ov.Count; map[t] = k; ov.Add(x.MultiplyPoint3x4(v[t])); on.Add((x.inverse.transpose).MultiplyVector(nr[t]).normalized); }
                    ot.Add(k);
                }
                var o = new Mesh { indexFormat = IndexFormat.UInt32 };
                o.SetVertices(ov); o.SetNormals(on); o.SetTriangles(ot, 0);
                if (x.determinant < 0) o.triangles = o.triangles.Reverse().ToArray();
                o.RecalculateBounds();
                return Save(o, name);
            }
            void Whole(string part, Transform node, Material mat)
            {
                var mf = mfs[part];
                Baked(part, node, Extract(mf, Islands(mf.sharedMesh, mf.transform.localToWorldMatrix), node, "Bike_" + part), mat);
            }

            Transform body = N("Frame", model, Vector3.zero);
            var main = mfs["polySurface9"];
            var all = Islands(main.sharedMesh, main.transform.localToWorldMatrix);
            var steer = new List<Island>(); var steerMetal = new List<Island>(); var grips = new List<Island>(); var crank = new List<Island>(); var frame = new List<Island>(); var small = new List<Island>();
            foreach (var i in all)
            {
                Vector3 c = i.b.center;
                float size = Mathf.Max(i.b.size.x, Mathf.Max(i.b.size.y, i.b.size.z));
                if (i.verts.Count > 5000 && c.y > 0.6f * K) grips.Add(i);
                else if (i.b.min.z > 0.28f * K) (size > 0.2f * K && c.y < 0.62f * K ? steer : steerMetal).Add(i);
                else if (new Vector2(c.y - crankC.y, c.z - crankC.z).magnitude < 0.035f * K && c.x > 0f && size > 0.06f) crank.Add(i);
                else (size > 0.3f * K ? frame : small).Add(i);
            }
            rv.frameRenderer = Baked("FramePaint", body, Extract(main, frame, body, "Bike_FramePaint"), paint).GetComponent<Renderer>();
            Baked("FrameMetal", body, Extract(main, small, body, "Bike_FrameMetal"), metal);
            Baked("Chainring", rv.crankPivot, Extract(main, crank, rv.crankPivot, "Bike_Chainring"), metal);
            Baked("Fork", rv.steerPivot, Extract(main, steer, rv.steerPivot, "Bike_Fork"), metal);
            Baked("Handlebar", rv.steerPivot, Extract(main, steerMetal, rv.steerPivot, "Bike_Handlebar"), metal);
            Baked("Grips", rv.steerPivot, Extract(main, grips, rv.steerPivot, "Bike_Grips"), rubber);
            Whole("Object001", body, metal); Whole("Object002", body, metal); Whole("Object003", body, leather);
            foreach (string p in new[] { "polySurface1", "polySurface3", "polySurface2", "polySurface4" }) Whole(p, rv.crankPivot, metal);
            foreach (string p in new[] { "polySurface5", "polySurface6" }) Whole(p, rv.pedalR, rubber);
            foreach (string p in new[] { "polySurface7", "polySurface8" }) Whole(p, rv.pedalL, rubber);

            // Wheels: dark tyre, bright rim and spokes
            Transform Wheel(string part, Transform parent)
            {
                var mf = mfs[part];
                Vector3 c = mf.GetComponent<Renderer>().bounds.center;
                var node = N(part, parent, c);
                node.rotation = Quaternion.identity;
                var isl = Islands(mf.sharedMesh, mf.transform.localToWorldMatrix);
                float big = isl.Max(i => i.b.size.y);
                var tyre = isl.Where(i => i.b.size.y > big * 0.96f).ToList();
                Baked("Tyre", node, Extract(mf, tyre, node, $"Bike_{part}_Tyre"), rubber);
                Baked("Rim", node, Extract(mf, isl.Except(tyre), node, $"Bike_{part}_Rim"), metal);
                rv.wheelRadius = big * 0.5f;
                return node;
            }
            rv.backWheel = Wheel("Wheel_back", model);
            rv.frontWheel = Wheel("Wheel_front", rv.steerPivot);
            rv.frontWheel.rotation = Quaternion.identity;

            rv.seatPoint = N("SeatPoint", model, new Vector3(0, C("Object003").y + 0.02f, C("Object003").z - 0.02f));
            rv.gripL = N("GripL", rv.steerPivot, new Vector3(-0.245f * K, 0.715f * K, 0.345f * K));
            rv.gripR = N("GripR", rv.steerPivot, new Vector3(0.235f * K, 0.715f * K, 0.345f * K));

            // City-bike basket, lights, reflector
            var basket = new Batch();
            Mesh wireH = CyclawMesh.RoundedBox(new Vector3(0.36f, 0.012f, 0.012f), 0.005f), wireD = CyclawMesh.RoundedBox(new Vector3(0.012f, 0.012f, 0.27f), 0.005f), wireV = CyclawMesh.RoundedBox(new Vector3(0.010f, 0.22f, 0.010f), 0.004f);
            for (int i = 0; i < 4; i++) { float y = i * 0.07f; basket.Add(basketMat, wireH, Matrix4x4.Translate(new Vector3(0, y, 0.135f))); basket.Add(basketMat, wireH, Matrix4x4.Translate(new Vector3(0, y, -0.135f))); basket.Add(basketMat, wireD, Matrix4x4.Translate(new Vector3(0.18f, y, 0))); basket.Add(basketMat, wireD, Matrix4x4.Translate(new Vector3(-0.18f, y, 0))); }
            for (int i = 0; i < 7; i++) { float x = -0.18f + i * 0.06f; basket.Add(basketMat, wireV, Matrix4x4.Translate(new Vector3(x, 0.105f, 0.135f))); basket.Add(basketMat, wireV, Matrix4x4.Translate(new Vector3(x, 0.105f, -0.135f))); basket.Add(basketMat, wireD, Matrix4x4.Translate(new Vector3(x, 0, 0))); }
            for (int i = 1; i < 5; i++) { float z = -0.135f + i * 0.054f; basket.Add(basketMat, wireV, Matrix4x4.Translate(new Vector3(0.18f, 0.105f, z))); basket.Add(basketMat, wireV, Matrix4x4.Translate(new Vector3(-0.18f, 0.105f, z))); }
            Transform bk = N("Basket", rv.steerPivot, new Vector3(0, 0.80f, 0.79f));
            bk.rotation = Quaternion.identity;
            basket.Bake(bk, "Bike_Basket");
            foreach (Transform c in bk) c.gameObject.isStatic = false;

            var lamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(lamp.GetComponent<Collider>());
            lamp.name = "HeadlightLens";
            lamp.transform.SetParent(rv.steerPivot, false);
            lamp.transform.SetPositionAndRotation(new Vector3(0, 0.70f, 0.72f), Quaternion.Euler(90, 0, 0));
            lamp.transform.localScale = new Vector3(0.10f, 0.04f, 0.10f);
            rv.headlightLensRenderer = lamp.GetComponent<Renderer>();
            rv.headlightLensRenderer.sharedMaterial = metal;
            var spot = N("HeadlightSpot", rv.steerPivot, new Vector3(0, 0.72f, 0.98f));
            spot.rotation = Quaternion.Euler(4.5f, 0, 0);
            var l = spot.gameObject.AddComponent<Light>();
            l.type = LightType.Spot; l.color = CyclawPalette.HeadlightWarm; l.intensity = 330f; l.range = 42f; l.spotAngle = 50f; l.innerSpotAngle = 16f;
            l.shadows = LightShadows.None; l.enabled = false;
            rv.headlightSpot = l;
            var refl = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(refl.GetComponent<Collider>());
            refl.name = "RearReflector";
            refl.transform.SetParent(model, false);
            refl.transform.position = new Vector3(0, 0.74f, -0.30f);
            refl.transform.localScale = new Vector3(0.07f, 0.07f, 0.03f);
            refl.GetComponent<Renderer>().sharedMaterial = SaveMat("Bike_Reflector", CyclawPalette.GetUrpLitShader(), m => { m.SetColor("_BaseColor", CyclawPalette.DangerRed); m.SetFloat("_Smoothness", 0.8f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", CyclawPalette.DangerRed * 0.8f); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; });

            rv.bikeVisualRoot = model;
            UnityEngine.Object.DestroyImmediate(src);
            player.SetPositionAndRotation(keepPos, keepRot);
            EditorUtility.SetDirty(rv);
        }
    }
}
