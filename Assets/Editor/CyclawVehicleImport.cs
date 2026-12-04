using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cyclaw.EditorTools
{
    /// <summary>Turns Assets/Art/Vehicles/*.fbx (Tools/Vehicles/build_natural_vehicles.py) into traffic prefabs with clean pivots and a far version.</summary>
    public static class CyclawVehicleImport
    {
        private const string Src = "Assets/Art/Vehicles", Dst = "Assets/Resources/Cyclaw/Vehicles";
        private static readonly Dictionary<string, (string hex, float smooth, float metal)> Look = new Dictionary<string, (string, float, float)>
        {
            { "Paint", ("#E8EAEB", .74f, .08f) }, { "Glass", ("#22323F", .92f, .1f) }, { "Black", ("#1D1F23", .4f, 0f) }, { "Trim", ("#33373D", .35f, 0f) }, { "Chrome", ("#CDD2D7", .8f, .55f) }, { "Silver", ("#B4BBC2", .6f, .4f) },
            { "Tyre", ("#1A1B1D", .12f, 0f) }, { "Head", ("#F4F8FF", .9f, 0f) }, { "Tail", ("#C3131E", .7f, 0f) }, { "Amber", ("#F08A1D", .6f, 0f) }, { "Reverse", ("#E9EDF0", .7f, 0f) }, { "White", ("#F3F4F2", .6f, 0f) }, { "Red", ("#D2202A", .65f, 0f) },
            { "PlateW", ("#F2F2EC", .4f, 0f) }, { "PlateY", ("#F3C730", .4f, 0f) }, { "PlateG", ("#2E7A4B", .4f, 0f) }, { "Ink", ("#25352C", .3f, 0f) }, { "SirenL", ("#E3202C", .7f, 0f) }, { "SirenR", ("#E3202C", .7f, 0f) }, { "PoliceBlack", ("#1A1C20", .74f, 0f) },
            { "Green", ("#2F8F62", .6f, 0f) }, { "PaleGreen", ("#CFE6D6", .5f, 0f) }, { "Gold", ("#C9A54A", .6f, .4f) }, { "Card", ("#C79D68", .15f, 0f) }, { "BlueTarp", ("#3B79C4", .3f, 0f) }, { "Navy", ("#24305A", .6f, 0f) }
        };

        [MenuItem("Cyclaw/Import Vehicles")]
        public static void Run()
        {
            foreach (var (p, n) in new[] { (Src, "Materials"), (Src, "Meshes"), ("Assets/Resources/Cyclaw", "Vehicles") }) if (!AssetDatabase.IsValidFolder(p + "/" + n)) AssetDatabase.CreateFolder(p, n);
            AssetDatabase.Refresh();
            int done = 0;
            foreach (Match m in Regex.Matches(File.ReadAllText(Src + "/vehicles.json"), "\"id\": \"([^\"]+)\",\\s*\"paint\": \"([^\"]+)\",\\s*\"length\": ([\\d.]+),\\s*\"width\": ([\\d.]+),\\s*\"height\": ([\\d.]+),\\s*\"wheelRadius\": ([\\d.]+)"))
            {
                float F(int i) => float.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
                string id = m.Groups[1].Value, path = $"{Src}/{id}.fbx";
                var imp = (ModelImporter)AssetImporter.GetAtPath(path);
                imp.importAnimation = false; imp.animationType = ModelImporterAnimationType.None; imp.importNormals = ModelImporterNormals.Import; imp.isReadable = true;
                imp.SaveAndReimport();
                Build(id, path, F(3), F(4), F(5), F(6));
                done++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[CyclawVehicleImport] {done} vehicles ready");
        }

        private static Material Mat(string name)
        {
            name = Regex.Replace(name, @"\.\d+$", "");
            string path = $"{Src}/Materials/Veh_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(CyclawPalette.GetUrpLitShader()); AssetDatabase.CreateAsset(m, path); }
            var l = Look[name];
            m.SetColor("_BaseColor", CyclawPalette.Hex(l.hex)); m.SetFloat("_Smoothness", l.smooth); m.SetFloat("_Metallic", l.metal); m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Mesh Bake(MeshFilter f, Matrix4x4 to, string name)
        {
            var m = Object.Instantiate(f.sharedMesh);
            Matrix4x4 x = to * f.transform.localToWorldMatrix;
            m.vertices = m.vertices.Select(v => x.MultiplyPoint3x4(v)).ToArray();
            m.normals = m.normals.Select(n => x.inverse.transpose.MultiplyVector(n).normalized).ToArray();
            if (x.determinant < 0f) for (int s = 0; s < m.subMeshCount; s++) m.SetTriangles(m.GetTriangles(s).Reverse().ToArray(), s);
            m.tangents = null; m.uv = null; m.RecalculateBounds(); m.name = name;
            string path = $"{Src}/Meshes/{name}.asset";
            var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (ex != null) { ex.Clear(); EditorUtility.CopySerialized(m, ex); EditorUtility.SetDirty(ex); return ex; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static void Build(string id, string path, float length, float width, float height, float radius)
        {
            var src = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            src.transform.position = Vector3.zero; // its rotation converts the axes
            // The nose must point to +Z, whatever the exporter and importer agreed on
            var lamp = src.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("HeadLamp"));
            if (lamp.bounds.center.z < 0f) src.transform.rotation = Quaternion.Euler(0, 180f, 0) * src.transform.rotation;
            if (lamp.bounds.center.z < length * 0.3f) Debug.LogError("[CyclawVehicleImport] " + id + " does not face +Z");
            MeshRenderer Copy(MeshFilter f, Transform parent, string name, Matrix4x4 to)
            {
                var g = new GameObject(name); g.transform.SetParent(parent, false);
                g.AddComponent<MeshFilter>().sharedMesh = Bake(f, to, id + "_" + name);
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterials = f.GetComponent<MeshRenderer>().sharedMaterials.Select(m => Mat(m.name)).ToArray();
                return r;
            }

            var root = new GameObject(id); var rig = root.AddComponent<VehicleRig>();
            rig.length = length; rig.width = width; rig.height = height; rig.wheelRadius = radius;
            rig.body = new GameObject("Body").transform; rig.body.SetParent(root.transform, false);
            var near = new List<Renderer>(); var wheels = new List<Transform>(); MeshRenderer far = null;
            foreach (var f in src.GetComponentsInChildren<MeshFilter>())
            {
                string n = f.name;
                if (n.StartsWith("Wheel"))
                {
                    var w = new GameObject(n.Replace("_Mesh", "")).transform; w.SetParent(root.transform, false);
                    w.localPosition = f.GetComponent<MeshRenderer>().bounds.center; w.localPosition = new Vector3(w.localPosition.x, radius, w.localPosition.z);
                    near.Add(Copy(f, w, n.Replace("_Mesh", "") + "Mesh", Matrix4x4.Translate(-w.localPosition))); wheels.Add(w);
                }
                else if (n.StartsWith("Far")) far = Copy(f, root.transform, "Far", Matrix4x4.identity);
                else
                {
                    var r = Copy(f, rig.body, n, Matrix4x4.identity); near.Add(r);
                    if (n == "HeadLamp") rig.head = r; else if (n == "TailLamp") rig.tail = r; else if (n == "SirenL") rig.sirenL = r; else if (n == "SirenR") rig.sirenR = r;
                }
            }
            rig.wheels = wheels.ToArray();
            far.shadowCastingMode = ShadowCastingMode.Off;
            var lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.07f, near.ToArray()), new LOD(0.006f, new Renderer[] { far }) });
            lod.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, $"{Dst}/{id}.prefab");

            var park = new GameObject("parked_" + id);
            park.AddComponent<MeshFilter>().sharedMesh = far.GetComponent<MeshFilter>().sharedMesh;
            var pr = park.AddComponent<MeshRenderer>(); pr.sharedMaterials = far.sharedMaterials;
            var pl = park.AddComponent<LODGroup>(); pl.SetLODs(new[] { new LOD(0.012f, new Renderer[] { pr }) }); pl.RecalculateBounds();
            var box = park.AddComponent<BoxCollider>(); box.center = new Vector3(0, height * 0.5f, 0); box.size = new Vector3(width, height, length);
            PrefabUtility.SaveAsPrefabAsset(park, $"{Dst}/parked_{id}.prefab");
            Object.DestroyImmediate(park); Object.DestroyImmediate(root); Object.DestroyImmediate(src);
        }
    }
}
