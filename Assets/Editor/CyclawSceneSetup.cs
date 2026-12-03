using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Cyclaw.EditorTools
{
    public static class CyclawSceneSetup
    {
        private const string ScenePath = "Assets/Scenes/CyclawMain.unity";
        private const string MapFbxPath = "Assets/Art/Map/KoganeiMap.fbx";
        private const string BikeFbxPath = "Assets/Art/Bicycle/Bicycle_Clean.fbx";
        private const string TexFolder = "Assets/Art/Map/Textures";
        private const string MatFolder = "Assets/Art/Map/Materials";
        private const string VolumeProfilePath = "Assets/Settings/CyclawVolumeProfile.asset";

        [MenuItem("Cyclaw/Build Koganei Main Scene")]
        public static void BuildMainScene()
        {
            EnsureFolders();

            // Create clean new scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1) Instantiate real Koganei Maya Map
            GameObject mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapFbxPath);
            GameObject mapInstance = null;
            if (mapPrefab != null)
            {
                mapInstance = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab);
                mapInstance.name = "KoganeiMap";
                mapInstance.transform.position = Vector3.zero;
                mapInstance.transform.rotation = Quaternion.identity;
                mapInstance.transform.localScale = Vector3.one;

                RemapKoganeiMaterials(mapInstance);
                AddSmartMapColliders(mapInstance);
            }
            else
            {
                Debug.LogError("[CyclawSetup] Could not load KoganeiMap.fbx at " + MapFbxPath);
            }

            // 2) Lighting + Skybox + URP Global Post-Processing Volume
            var lightGo = new GameObject("Directional Light");
            var dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = CyclawPalette.SunWarmDay;
            dirLight.intensity = 1.25f;
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 0.72f;
            lightGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = CyclawPalette.AmbientSkyDay;
            RenderSettings.ambientEquatorColor = CyclawPalette.AmbientEqDay;
            RenderSettings.ambientGroundColor = CyclawPalette.AmbientGroundDay;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = CyclawPalette.FogDay;
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 520f;

            Material skyMat = CyclawPalette.CreateProceduralSkyMaterial(false);
            if (skyMat != null)
            {
                AssetDatabase.CreateAsset(skyMat, "Assets/Settings/CyclawSkyDay.mat");
                RenderSettings.skybox = skyMat;
            }

            Volume globalVol = CreateGlobalVolume();

            // 3) Map Anchor
            var anchorGo = new GameObject("KoganeiMapAnchor");
            var mapAnchor = anchorGo.AddComponent<KoganeiMapAnchor>();
            mapAnchor.mapRoot = mapInstance != null ? mapInstance.transform : null;
            mapAnchor.Initialize(mapAnchor.mapRoot);

            // 4) Player Bicycle + Human Fall Flat Rider
            var playerGo = new GameObject("PlayerBicycle");
            playerGo.transform.position = mapAnchor.CampusSpawnPos;
            playerGo.transform.rotation = Quaternion.LookRotation(mapAnchor.CampusForward, Vector3.up);

            var tiltPivot = new GameObject("TiltPivot").transform;
            tiltPivot.SetParent(playerGo.transform, false);

            GameObject bikePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BikeFbxPath);
            Transform bikeModelRoot = null;
            if (bikePrefab != null)
            {
                var bikeInst = (GameObject)PrefabUtility.InstantiatePrefab(bikePrefab);
                bikeInst.name = "BicycleModel";
                bikeInst.transform.SetParent(tiltPivot, false);
                // Orient imported bike so front wheel (-X in raw prefab) points straight +Z forward and tires sit on asphalt!
                bikeInst.transform.localPosition = new Vector3(0f, 0.19f, 0f);
                bikeInst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bikeInst.transform.localScale = Vector3.one * 1.65f;
                bikeModelRoot = bikeInst.transform;
            }
            else
            {
                Debug.LogWarning("[CyclawSetup] Bicycle_Clean.fbx not found; creating fallback bike root.");
                bikeModelRoot = new GameObject("BicycleModel").transform;
                bikeModelRoot.SetParent(tiltPivot, false);
            }

            var riderVisual = playerGo.AddComponent<ProceduralRiderVisual>();
            riderVisual.InitializeVisuals(bikeModelRoot);

            var bikeCtrl = playerGo.AddComponent<BicycleController>();
            bikeCtrl.mapAnchor = mapAnchor;
            bikeCtrl.riderVisual = riderVisual;
            bikeCtrl.tiltPivot = tiltPivot;

            // 5) Main Camera + Rig (with URP Post-Processing explicitly enabled!)
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.15f;
            cam.farClipPlane = 1600f;
            camGo.AddComponent<AudioListener>();

            var urpCamData = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCamData.renderPostProcessing = true;
            urpCamData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            var camRig = camGo.AddComponent<CyclawCameraRig>();
            camRig.target = bikeCtrl;
            camRig.attachedCamera = cam;
            camGo.transform.position = playerGo.transform.position - playerGo.transform.forward * 4.5f + Vector3.up * 2.4f;
            camGo.transform.LookAt(playerGo.transform.position + Vector3.up * 1.3f);

            // 6) Audio
            var audioGo = new GameObject("CyclawAudio");
            audioGo.AddComponent<CyclawAudio>();

            // 7) UI Controller (with bundled NotoSansJP fonts!)
            var uiGo = new GameObject("CyclawUI");
            var uiCtrl = uiGo.AddComponent<CyclawUIController>();
            uiCtrl.fontBold = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansJP-Bold.otf");
            uiCtrl.fontRegular = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansJP-Regular.otf");
            uiCtrl.uiCamera = cam;

            // 8) Game Manager
            var gmGo = new GameObject("CyclawGameManager");
            var gm = gmGo.AddComponent<CyclawGameManager>();
            gm.mapAnchor = mapAnchor;
            gm.player = bikeCtrl;
            gm.cameraRig = camRig;
            gm.ui = uiCtrl;
            gm.directionalLight = dirLight;
            gm.globalVolume = globalVol;

            // Configure URP Shadow Distance & HDR on active URP asset for crisp city visuals
            ConfigureUrpAsset();

            // Save Scene & Register in Build Settings
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CyclawSetup] Successfully built {ScenePath}! CampusSpawn={mapAnchor.CampusSpawnPos}, MayaXSign={mapAnchor.MayaXSign}");
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
            if (!AssetDatabase.IsValidFolder("Assets/Art/Map")) AssetDatabase.CreateFolder("Assets/Art", "Map");
            if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Art/Map", "Materials");
            if (!AssetDatabase.IsValidFolder("Assets/Settings")) AssetDatabase.CreateFolder("Assets", "Settings");
        }

        private static Volume CreateGlobalVolume()
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) != null)
                AssetDatabase.DeleteAsset(VolumeProfilePath);

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            var tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;
            AssetDatabase.AddObjectToAsset(tone, profile);

            var bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.28f;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.1f;
            AssetDatabase.AddObjectToAsset(bloom, profile);

            var vig = profile.Add<Vignette>(true);
            vig.active = true;
            vig.intensity.overrideState = true;
            vig.intensity.value = 0.22f;
            AssetDatabase.AddObjectToAsset(vig, profile);

            var ca = profile.Add<ColorAdjustments>(true);
            ca.active = true;
            ca.saturation.overrideState = true;
            ca.saturation.value = 10f;
            ca.contrast.overrideState = true;
            ca.contrast.value = 6f;
            AssetDatabase.AddObjectToAsset(ca, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGo = new GameObject("GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;
            return vol;
        }

        private static void ConfigureUrpAsset()
        {
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (rp == null) return;
            rp.supportsHDR = true;
            rp.shadowDistance = 140f;
            EditorUtility.SetDirty(rp);
        }

        private class MayaMatEntry
        {
            public string texture;
            public Color color = new Color(0.75f, 0.75f, 0.72f, 1f);
            public float alpha = 1f;
        }

        private static void RemapKoganeiMaterials(GameObject mapRoot)
        {
            var matSpecs = ParseMayaMaterialsJson();
            var texLookup = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

            if (Directory.Exists(TexFolder))
            {
                foreach (string f in Directory.GetFiles(TexFolder))
                {
                    if (f.EndsWith(".meta")) continue;
                    string assetPath = f.Replace("\\", "/");
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                    if (tex != null) texLookup[Path.GetFileName(assetPath)] = tex;
                }
            }

            Shader urpLit = CyclawPalette.GetUrpLitShader();
            var builtMats = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            var renderers = mapRoot.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                var origMats = r.sharedMaterials;
                var newMats = new Material[origMats.Length];
                for (int i = 0; i < origMats.Length; i++)
                {
                    string rawName = origMats[i] != null ? origMats[i].name : "FallbackMapMat";
                    string cleanName = Regex.Replace(rawName, @"[^a-zA-Z0-9_\-]", "_");
                    if (string.IsNullOrEmpty(cleanName)) cleanName = "MapMat_" + i;

                    if (!builtMats.TryGetValue(cleanName, out Material urpMat))
                    {
                        string matPath = $"{MatFolder}/{cleanName}.mat";
                        urpMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                        if (urpMat == null)
                        {
                            urpMat = new Material(urpLit) { name = cleanName };
                            AssetDatabase.CreateAsset(urpMat, matPath);
                        }
                        else
                        {
                            urpMat.shader = urpLit;
                        }

                        if (matSpecs.TryGetValue(rawName, out MayaMatEntry spec))
                        {
                            if (!string.IsNullOrEmpty(spec.texture) && texLookup.TryGetValue(spec.texture, out Texture2D tex))
                            {
                                urpMat.SetTexture("_BaseMap", tex);
                                urpMat.SetColor("_BaseColor", Color.white);
                            }
                            else
                            {
                                urpMat.SetColor("_BaseColor", spec.color);
                            }

                            if (spec.alpha < 0.95f)
                            {
                                urpMat.SetFloat("_Surface", 1f); // Transparent
                                urpMat.SetColor("_BaseColor", new Color(spec.color.r, spec.color.g, spec.color.b, spec.alpha));
                                urpMat.renderQueue = 3000;
                            }
                        }
                        else if (origMats[i] != null && origMats[i].HasProperty("_Color"))
                        {
                            urpMat.SetColor("_BaseColor", origMats[i].color);
                        }
                        else
                        {
                            urpMat.SetColor("_BaseColor", CyclawPalette.BrandCream);
                        }

                        // Subtle smoothness based on material name
                        string lower = cleanName.ToLowerInvariant();
                        float smooth = lower.Contains("glass") || lower.Contains("window") || lower.Contains("water") ? 0.8f :
                                       lower.Contains("road") || lower.Contains("asphalt") ? 0.12f : 0.22f;
                        urpMat.SetFloat("_Smoothness", smooth);
                        // Maya uses two-sided lighting by default, so enable RenderFace.Both (_Cull = 0)
                        // so zero buildings or walls with inverted Maya normals ever look hollow in Unity!
                        urpMat.SetFloat("_Cull", 0f);
                        urpMat.doubleSidedGI = true;
                        EditorUtility.SetDirty(urpMat);
                        builtMats[cleanName] = urpMat;
                    }
                    newMats[i] = urpMat;
                }
                r.sharedMaterials = newMats;
            }
            Debug.Log($"[CyclawSetup] Remapped {builtMats.Count} Koganei URP materials using {texLookup.Count} textures.");
        }

        private static Dictionary<string, MayaMatEntry> ParseMayaMaterialsJson()
        {
            var dict = new Dictionary<string, MayaMatEntry>(StringComparer.OrdinalIgnoreCase);
            TextAsset ta = Resources.Load<TextAsset>("koganei_routes_mats");
            if (ta == null) return dict;

            string txt = ta.text;
            int matIdx = txt.IndexOf("\"materials\"", StringComparison.Ordinal);
            if (matIdx < 0) return dict;
            string sub = txt.Substring(matIdx);

            // Match each material block: "MatName": { ... }
            var blockRx = new Regex("\"([^\"]+)\"\\s*:\\s*\\{([^\\}]*)\\}", RegexOptions.Multiline);
            var texRx = new Regex("\"texture\"\\s*:\\s*\"([^\"]+)\"");
            var colRx = new Regex("\"color\"\\s*:\\s*\\[\\s*([0-9\\.eE\\-]+)\\s*,\\s*([0-9\\.eE\\-]+)\\s*,\\s*([0-9\\.eE\\-]+)\\s*\\]");
            var alphaRx = new Regex("\"alpha\"\\s*:\\s*([0-9\\.eE\\-]+)");

            foreach (Match m in blockRx.Matches(sub))
            {
                string name = m.Groups[1].Value;
                string body = m.Groups[2].Value;
                if (name == "materials") continue;

                var entry = new MayaMatEntry();
                var tm = texRx.Match(body);
                if (tm.Success) entry.texture = tm.Groups[1].Value;

                var cm = colRx.Match(body);
                if (cm.Success)
                {
                    float r = float.Parse(cm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    float g = float.Parse(cm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                    float b = float.Parse(cm.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                    entry.color = new Color(r, g, b, 1f);
                }

                var am = alphaRx.Match(body);
                if (am.Success)
                {
                    entry.alpha = float.Parse(am.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                }
                dict[name] = entry;
            }
            return dict;
        }

        private static void AddSmartMapColliders(GameObject mapRoot)
        {
            int count = 0;
            foreach (var mf in mapRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string path = GetHierarchyPath(mf.transform);

                // Add MeshColliders to roads, terrain, campus, station, and stage1 landmarks/roads
                bool isDrivableOrSolid =
                    path.Contains("GRP_Terrain") ||
                    path.Contains("Roads_Surfaces") ||
                    path.Contains("Stage1_Road") ||
                    path.Contains("Stage1_Landmarks") ||
                    path.Contains("GRP_Campus") ||
                    path.Contains("GRP_Station");

                // Skip decorative non-solid items
                if (path.Contains("Navigation_Guide") || path.Contains("Trees") || path.Contains("Passengers") || path.Contains("Centerline") || path.Contains("Markings"))
                    isDrivableOrSolid = false;

                if (isDrivableOrSolid && mf.GetComponent<Collider>() == null)
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    count++;
                }
            }
            Debug.Log($"[CyclawSetup] Added {count} MeshColliders to Koganei roads, terrain, and buildings.");
        }

        private static string GetHierarchyPath(Transform t)
        {
            string p = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }
    }
}
