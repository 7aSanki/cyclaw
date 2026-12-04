using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// "Cyclaw/Import Town Kit": turns the packs in Assets/ThirdParty into light prefabs (one mesh per material, centred on the plot,
    /// front to +Z, a far version, one box collider) and lists them in Assets/ThirdParty/Kit/TownKit.asset.
    /// </summary>
    public static class CyclawKitImport
    {
        private const string Root = "Assets/ThirdParty", Out = Root + "/Kit", Street = Root + "/JapanStreetModularPack/Prefabs/";
        private static readonly Dictionary<string, Material> Shared = new Dictionary<string, Material>();
        private static readonly List<Material> Glow = new List<Material>();

        public static TownKit Load() => AssetDatabase.LoadAssetAtPath<TownKit>(Out + "/TownKit.asset");

        [MenuItem("Cyclaw/Import Town Kit")]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(Root)) { Debug.LogWarning("Assets/ThirdParty is missing: the town keeps its built-in look."); return; }
            foreach (string f in new[] { Out, Out + "/Meshes", Out + "/Prefabs", Out + "/Materials" }) if (!AssetDatabase.IsValidFolder(f)) AssetDatabase.CreateFolder(Path.GetDirectoryName(f).Replace('\\', '/'), Path.GetFileName(f));
            Shared.Clear(); Glow.Clear();
            var kit = Load();
            if (kit == null) { kit = ScriptableObject.CreateInstance<TownKit>(); AssetDatabase.CreateAsset(kit, Out + "/TownKit.asset"); }

            var b = new List<TownKit.Building>();
            void Kobo(string id, int floors, bool shop, bool home, params string[] variants)
            {
                foreach (string v in variants)
                {
                    string p = $"{Root}/Kobo/LODs/tb_{id}_01{v}_LODs.fbx";
                    if (!File.Exists(p)) p = $"{Root}/Kobo/models/tb_{id}_01{v}.fbx";
                    b.Add(Building(p, "kobo_" + id + v, floors, shop, home));
                }
            }
            string[] abc = { "", "_b", "_c" };
            Kobo("house_tile_2f", 2, false, true, abc); Kobo("house_modern_2f", 2, false, true, abc); Kobo("wooden_apartment_2f", 2, false, true, abc);
            Kobo("kanban_shop_2f", 2, true, false, abc); Kobo("shop_house_3f", 3, true, false, abc);
            Kobo("mansion_5f", 5, false, false, abc); Kobo("mansion_10f", 10, false, false, abc); Kobo("danchi_4f", 4, false, false, ""); Kobo("danchi_5f", 5, false, false, abc);
            Kobo("pencil_building_6f", 6, true, false, abc); Kobo("tenant_building_7f", 7, true, false, abc); Kobo("office_building_8f", 8, false, false, abc);
            Kobo("warehouse_workshop", 2, false, false, ""); Kobo("parking_garage_3f", 3, false, false, "");
            foreach (string p in Directory.GetFiles(Street + "Assembled/Narrow", "*.prefab")) b.Add(Building(p.Replace('\\', '/'), Path.GetFileNameWithoutExtension(p), 3, false, true));
            foreach (string p in Directory.GetFiles(Street + "Assembled/Shop", "*.prefab")) b.Add(Building(p.Replace('\\', '/'), Path.GetFileNameWithoutExtension(p), 3, true, false));
            b.Add(Building(Root + "/JapaneseTown/Machiya.fbx", "machiya", 2, true, false));
            kit.buildings = b.Where(x => x != null).ToArray();

            string S(string n) => $"{Street}Street/SM_Street_{n}_01.prefab";
            string K(string n) => $"{Root}/Kobo/models/tb_{n}_01.fbx";
            string F(string n) => $"{Root}/KoboFestival/models/matsuri_{n}_01.fbx";
            var src = new Dictionary<string, string>
            {
                { "vending_red", Root + "/Vending/SM_Vending_Machine_Red.fbx" }, { "vending_blue", Root + "/Vending/SM_Vending_Machine_Blue.fbx" }, { "vending_green", Root + "/Vending/SM_Vending_Machine_Green.fbx" }, { "vending_white", S("Vending_HD_White_103") },
                { "phone", Root + "/Phone/japanese_public_phone.fbx" }, { "garbage_station", K("garbage_station") }, { "bicycle_shelter", K("bicycle_shelter") }, { "mirror_round", S("CurveMirror_Round_Single") }, { "security_light", S("SecurityLightPole_Galv") },
                { "pot_flower_red", S("Pot_Round_No3_FlowerRed") }, { "pot_flower_yellow", S("Pot_Round_No3_FlowerYellow") }, { "pot_flower_purple", S("Pot_RoundWhite_No3_FlowerPurple") }, { "pot_foliage", S("Pot_Round_M_Foliage") }, { "pot_shelf", S("PotShelf_Tier3_Wood_60") },
                { "planter", S("PlanterBed_Brick_200") }, { "azalea", S("Hedge_AzaleaBloom_200") }, { "cone", S("Cone") }, { "bike_black", S("Bicycle_Plain_Black") }, { "bike_silver", S("Bicycle_Plain_Silver") }, { "bike_child", S("Bicycle_Child_Navy") },
                { "kei_truck", S("KeiCar_Truck_White") }, { "kei_wagon_beige", S("KeiCar_Wagon_Beige") }, { "kei_wagon_silver", S("KeiCar_Wagon_Silver") }, { "kei_wagon_white", S("KeiCar_Wagon_White") },
                { "sign_dental", S("PoleSign_Dental") }, { "sign_parking", S("ParkingSign_Monthly_Post") }, { "menu_ramen", S("MenuStand_Black_Ramen") }, { "recycle_bin", S("RecycleBin_Plastic") }, { "beer_crates", S("BeerCrate_Yellow_3") },
                { "torii", Root + "/JapaneseTown/Torii.fbx" }, { "stone_lantern", Root + "/JapaneseTown/StoneLantern.fbx" }, { "machiya", Root + "/JapaneseTown/Machiya.fbx" },
                { "stall_takoyaki", F("stall_takoyaki") }, { "stall_yakisoba", F("stall_yakisoba") }, { "stall_kakigori", F("stall_kakigori") }, { "stall_kingyo", F("stall_kingyo") }, { "stall_shateki", F("stall_shateki") },
                { "yagura", F("yagura") }, { "taiko", F("taiko") }, { "lantern_string", F("lantern_string") }, { "koori_nobori", F("koori_nobori") }, { "long_table", F("long_table") }, { "crate_stool", F("crate_stool") },
                { "billboard", K("rooftop_billboard") }, { "water_tank", K("rooftop_water_tank") }, { "ac_rack", Root + "/Kobo/LODs/tb_rooftop_ac_rack_01_LODs.fbx" }, { "water_tower", Root + "/Kobo/LODs/tb_danchi_water_tower_01_LODs.fbx" },
                { "tree_ginkgo", S("Tree_Ginkgo_S") }, { "tree_keyaki", S("Tree_Keyaki_S") }, { "tree_sakura", S("Tree_Sakura_S") }
            };
            var props = new List<TownKit.Prop>();
            foreach (string id in TownKit.PropIds)
            {
                if (!src.TryGetValue(id, out string p) || !File.Exists(p)) { Debug.LogWarning("[TownKit] no model for " + id); continue; }
                var go = Make(p, "prop_" + id, false, out Vector3 size);
                if (go != null) props.Add(new TownKit.Prop { id = id, prefab = go, size = size });
            }
            kit.props = props.ToArray();
            kit.glow = Glow.Distinct().ToArray();
            kit.SetNight(false);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TownKit] {kit.buildings.Length} buildings, {kit.props.Length} props, {Shared.Count} materials");
        }

        private static TownKit.Building Building(string path, string id, int floors, bool shop, bool home)
        {
            if (!File.Exists(path)) { Debug.LogWarning("[TownKit] missing " + path); return null; }
            var go = Make(path, id, true, out Vector3 size);
            return go == null ? null : new TownKit.Building { name = id, prefab = go, w = size.x, d = size.z, h = size.y, floors = floors, shop = shop, home = home };
        }

        // One material per look, shared by every model of a pack
        private static Material Mat(Material m, string path)
        {
            string pack = path.Contains("KoboFestival") ? "Festival" : path.Contains("/Kobo/") ? "Kobo" : path.Contains("JapanStreet") ? "" : path.Contains("JapaneseTown/") ? "JTown" : Path.GetFileNameWithoutExtension(path);
            if (m == null) return null;
            if (pack == "")
            {
                if (!Glow.Contains(m)) Glow.Add(m);
                if (!m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
                return m;
            }
            string n = System.Text.RegularExpressions.Regex.Replace(m.name, @"\.\d{3}$", ""), key = pack + "_" + n;
            if (Shared.TryGetValue(key, out var s)) return s;
            string file = $"{Out}/Materials/{key}.mat";
            s = AssetDatabase.LoadAssetAtPath<Material>(file);
            if (s == null) { s = new Material(CyclawPalette.GetUrpLitShader()); AssetDatabase.CreateAsset(s, file); }
            if (m.HasProperty("_BaseMap")) s.CopyPropertiesFromMaterial(m);
            s.shader = CyclawPalette.GetUrpLitShader();
            s.enableInstancing = true;
            Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
            Texture2D T(string f) => AssetDatabase.LoadAssetAtPath<Texture2D>(f);
            if (pack == "Kobo" || pack == "Festival") tex = n == "Poster_Paper" ? T(Root + "/Kobo/palette/poster_paper_blank.png") : T($"{Root}/{(pack == "Kobo" ? "Kobo" : "KoboFestival")}/palette/palette32_tone.png");
            else if (pack == "JTown") tex = T($"{Root}/JapaneseTown/T_JapaneseTown_{(n.Contains("Sign") ? "Signs" : "Palette")}.png");
            else if (n.StartsWith("M_Vending_Machine")) tex = T($"{Root}/Vending/T_Vending_Machine_{n.Substring(18)}_BaseColor.png");
            s.SetTexture("_BaseMap", tex);
            if (tex != null) s.SetColor("_BaseColor", Color.white);
            s.SetFloat("_Metallic", 0f); s.SetFloat("_Smoothness", n.Contains("Glass") ? 0.8f : 0.15f);
            bool lit = n.EndsWith("_WindowGlow") || n.EndsWith("_Glow") || n == "Kobo_Emissive" || n.StartsWith("M_Vending_Machine");
            if (lit)
            {
                s.EnableKeyword("_EMISSION"); s.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                s.SetTexture("_EmissionMap", n.StartsWith("M_Vending_Machine") ? T($"{Root}/Vending/T_Vending_Machine_{n.Substring(18)}_Emissive.png") : tex); s.SetColor("_EmissionColor", Color.black);
                Glow.Add(s);
            }
            if (path.Contains("Phone")) s.SetColor("_BaseColor", new Color(0.86f, 0.93f, 0.92f));
            EditorUtility.SetDirty(s);
            Shared[key] = s;
            return s;
        }

        private static GameObject Make(string path, string id, bool building, out Vector3 size)
        {
            size = Vector3.one;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) return null;
            var inst = (GameObject)UnityEngine.Object.Instantiate(asset);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var parts = inst.GetComponentsInChildren<MeshFilter>(false).Where(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() != null && f.GetComponent<MeshRenderer>().enabled && !f.name.StartsWith("UCX") && !f.name.EndsWith("_shadow") && !f.name.Contains("_shadow")).ToList();
            bool lods = parts.Any(p => p.name.EndsWith("_LOD1"));
            var l0 = lods ? parts.Where(p => !p.name.Contains("_LOD") || p.name.EndsWith("_LOD0")).ToList() : parts;
            var l1 = lods ? parts.Where(p => p.name.EndsWith("_LOD1")).ToList() : building ? parts.Where(p => !p.name.Contains("_Fixture_") && !p.name.Contains("_Lot_")).ToList() : null;

            // The plot: walls just above the ground, so eaves and awnings may hang over
            Vector3 lo = Vector3.one * 1e9f, hi = -lo; float top = 0f;
            foreach (var f in l0)
                foreach (var v in f.sharedMesh.vertices)
                {
                    Vector3 w = f.transform.TransformPoint(v); top = Mathf.Max(top, w.y);
                    if (building && (w.y < 0.05f || w.y > 2.9f)) continue;
                    lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w);
                }
            Vector3 mid = new Vector3((lo.x + hi.x) * 0.5f, 0f, (lo.z + hi.z) * 0.5f);
            size = new Vector3(hi.x - lo.x, top, hi.z - lo.z);

            var root = new GameObject(id);
            var sets = new List<(Renderer r, float h)>();
            void Level(List<MeshFilter> fs, int k)
            {
                if (fs == null || fs.Count == 0) return;
                var by = new Dictionary<Material, List<CombineInstance>>();
                foreach (var f in fs)
                {
                    var ms = f.GetComponent<MeshRenderer>().sharedMaterials;
                    for (int i = 0; i < f.sharedMesh.subMeshCount; i++)
                    {
                        var m = Mat(ms[Mathf.Min(i, ms.Length - 1)], path); if (m == null || m.name.Contains("Kobo_Shadow")) continue;
                        if (!by.TryGetValue(m, out var l)) by[m] = l = new List<CombineInstance>();
                        l.Add(new CombineInstance { mesh = f.sharedMesh, subMeshIndex = i, transform = Matrix4x4.Translate(-mid) * f.transform.localToWorldMatrix });
                    }
                }
                var subs = by.Values.Select(l => { var m = new Mesh { indexFormat = IndexFormat.UInt32 }; m.CombineMeshes(l.ToArray(), true, true); return m; }).ToList();
                var mesh = new Mesh { indexFormat = subs.Sum(m => m.vertexCount) < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32, name = id + "_" + k };
                mesh.CombineMeshes(subs.Select(m => new CombineInstance { mesh = m, transform = Matrix4x4.identity }).ToArray(), false, false);
                mesh.RecalculateBounds(); mesh.UploadMeshData(false);
                string file = $"{Out}/Meshes/{id}_{k}.asset";
                var ex = AssetDatabase.LoadAssetAtPath<Mesh>(file);
                if (ex != null) { ex.Clear(); EditorUtility.CopySerialized(mesh, ex); EditorUtility.SetDirty(ex); mesh = ex; } else AssetDatabase.CreateAsset(mesh, file);
                var g = k == 0 ? root : new GameObject("Far");
                if (k > 0) g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterials = by.Keys.ToArray();
                if (k > 0) r.shadowCastingMode = ShadowCastingMode.Off;
                sets.Add((r, k == 0 ? (building ? 0.16f : 0.02f) : 0.008f));
            }
            Level(l0, 0); Level(l1, 1);
            if (building || sets.Count > 1)
            {
                var g = root.AddComponent<LODGroup>();
                g.SetLODs(sets.Select((s, i) => new LOD(i == sets.Count - 1 ? (building ? 0.006f : 0.012f) : s.h, new[] { s.r })).ToArray());
                g.RecalculateBounds();
            }
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0, top * 0.5f, 0); box.size = new Vector3(Mathf.Max(0.1f, size.x), top, Mathf.Max(0.1f, size.z));
            var pf = PrefabUtility.SaveAsPrefabAsset(root, $"{Out}/Prefabs/{id}.prefab");
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(inst);
            return pf;
        }
    }
}
