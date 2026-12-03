using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Turns the ten models from Tools/Bicycles (generate_bicycles.py writes them to Assets/Art/Bicycles) into ready-to-ride prefabs:
    /// clean pivots, shared URP materials, light, kickstand.
    /// </summary>
    public static class CyclawBikeImport
    {
        private const string Src = "Assets/Art/Bicycles", Mats = "Assets/Art/Bicycles/Materials", Dst = "Assets/Resources/Cyclaw/Bikes";

        [MenuItem("Cyclaw/Import Shop Bicycles")]
        public static void Run()
        {
            foreach (var (p, n) in new[] { (Src, "Materials"), ("Assets/Resources/Cyclaw", "Bikes") }) if (!AssetDatabase.IsValidFolder(p + "/" + n)) AssetDatabase.CreateFolder(p, n);
            string json = File.ReadAllText("Tools/Bicycles/bicycles_manifest.json");
            var table = new Dictionary<string, Match>();
            foreach (Match m in Regex.Matches(json, "\"([^\"]+)\": \\{\\s*\"color\": \\[\\s*([\\d.e-]+),\\s*([\\d.e-]+),\\s*([\\d.e-]+)\\s*\\],\\s*\"roughness\": ([\\d.]+),\\s*\"metallic\": ([\\d.]+),\\s*\"emission\": ([\\d.]+)")) table[m.Groups[1].Value] = m;
            int done = 0;
            foreach (var def in CyclawBikes.All)
            {
                if (def.id == "") continue;
                string path = $"{Src}/{def.id}.fbx";
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) { Debug.LogError("[CyclawBikeImport] Missing " + path); continue; }
                imp.importAnimation = false; imp.animationType = ModelImporterAnimationType.None; imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                imp.importNormals = ModelImporterNormals.Import; imp.meshCompression = ModelImporterMeshCompression.Off; imp.isReadable = false;
                imp.SaveAndReimport();
                Build(def, path, json, table);
                done++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[CyclawBikeImport] {done} bicycles ready.");
        }

        private static Material Mat(string name, Dictionary<string, Match> table)
        {
            string path = $"{Mats}/{name.Replace('#', '_')}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(CyclawPalette.GetUrpLitShader()); AssetDatabase.CreateAsset(m, path); }
            if (!table.TryGetValue(name, out Match t)) { Debug.LogWarning("[CyclawBikeImport] No colour for " + name); return m; }
            float F(int i) => float.Parse(t.Groups[i].Value, CultureInfo.InvariantCulture);
            Color c = new Color(F(2), F(3), F(4)).gamma;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", Mathf.Clamp01(1f - F(5)));
            m.SetFloat("_Metallic", Mathf.Min(F(6), 0.6f)); // full metal looks black under the flat game sky
            bool glow = F(7) > 0f && !name.StartsWith("Headlight");
            if (glow) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 0.9f); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void Build(BikeDef def, string path, string json, Dictionary<string, Match> table)
        {
            var src = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            src.transform.SetPositionAndRotation(Vector3.zero, src.transform.rotation);
            Transform S(string n) => src.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
            // Whatever axes the exporter chose: front wheel toward +Z, right pedal toward +X
            Vector3 fwd = S("FrontWheel").position - S("BackWheel").position; fwd.y = 0f;
            src.transform.rotation = Quaternion.FromToRotation(fwd.normalized, Vector3.forward) * src.transform.rotation;
            src.transform.position -= Vector3.up * src.GetComponentsInChildren<Renderer>().Where(r => r.name.Contains("Wheel")).Min(r => r.bounds.min.y);
            if (S("PedalR").position.x < 0f) Debug.LogError($"[CyclawBikeImport] {def.id}: mirrored import");

            string block = json.Substring(json.IndexOf($"\"id\": \"{def.id}\"", System.StringComparison.Ordinal));
            float Num(string k) => float.Parse(Regex.Match(block, $"\"{k}\": ([\\d.]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            float ha = Num("headAngleDeg") * Mathf.Deg2Rad;

            var root = new GameObject(def.id);
            var rig = root.AddComponent<BikeRig>();
            rig.root = root.transform;
            rig.wheelRadius = Num("wheelRadius");
            Transform N(string n, Transform parent, Vector3 pos, Quaternion? rot = null) { var t = new GameObject(n).transform; t.SetParent(parent, false); t.SetPositionAndRotation(pos, rot ?? Quaternion.identity); return t; }
            Vector3 up = new Vector3(0, Mathf.Sin(ha), -Mathf.Cos(ha));
            rig.steerPivot = N("SteerPivot", root.transform, S("SteerPivot").position, Quaternion.LookRotation(Vector3.Cross(Vector3.right, up), up));
            rig.frontWheel = N("FrontWheel", rig.steerPivot, S("FrontWheel").position);
            rig.backWheel = N("BackWheel", root.transform, S("BackWheel").position);
            rig.crankPivot = N("CrankPivot", root.transform, S("CrankPivot").position);
            rig.pedalL = N("PedalL", rig.crankPivot, S("PedalL").position);
            rig.pedalR = N("PedalR", rig.crankPivot, S("PedalR").position);
            rig.seatPoint = N("SeatPoint", root.transform, S("SeatPoint").position + Vector3.down * 0.045f);
            rig.gripL = N("GripL", rig.steerPivot, S("GripL").position);
            rig.gripR = N("GripR", rig.steerPivot, S("GripR").position);
            Transform frame = N("Frame", root.transform, Vector3.zero);
            if (S("Kickstand") != null) rig.kickstand = N("Kickstand", root.transform, S("Kickstand").position);

            var paints = new List<(Renderer r, int slot)>();
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name;
                Transform to = n.StartsWith("FrontWheel") ? rig.frontWheel : n.StartsWith("BackWheel") ? rig.backWheel : n.StartsWith("Crankset") ? rig.crankPivot : n.StartsWith("PedalL") ? rig.pedalL
                    : n.StartsWith("PedalR") ? rig.pedalR : n.StartsWith("Steer") || n.StartsWith("Headlight") ? rig.steerPivot : n.StartsWith("Kickstand") ? rig.kickstand : frame;
                var g = new GameObject(n);
                g.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                g.transform.localScale = mf.transform.lossyScale;
                g.transform.SetParent(to, true);
                g.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = g.AddComponent<MeshRenderer>();
                var old = mf.GetComponent<Renderer>().sharedMaterials;
                r.sharedMaterials = old.Select(m => Mat(m.name, table)).ToArray();
                for (int i = 0; i < old.Length; i++) if (old[i].name.StartsWith("Paint_")) { paints.Add((r, i)); rig.originalPaint = r.sharedMaterials[i]; }
                if (n.StartsWith("HeadlightLens")) rig.lens = r;
            }
            rig.paintRenderers = paints.Select(p => p.r).ToArray();
            rig.paintSlots = paints.Select(p => p.slot).ToArray();

            Transform spot = N("HeadlightSpot", rig.steerPivot, S("HeadlightSpot").position + Vector3.forward * 0.12f, Quaternion.Euler(4.5f, 0, 0));
            var l = spot.gameObject.AddComponent<Light>();
            l.type = LightType.Spot; l.color = CyclawPalette.HeadlightWarm; l.intensity = 330f; l.range = 42f; l.spotAngle = 50f; l.innerSpotAngle = 16f; l.shadows = LightShadows.None; l.enabled = false;
            rig.headlightSpot = l;

            PrefabUtility.SaveAsPrefabAsset(root, $"{Dst}/{def.id}.prefab");
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(src);
        }
    }
}
