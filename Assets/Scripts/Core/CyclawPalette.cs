using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Single source of truth for Cyclaw's art bible palette and URP material creation.
    /// Style: Bright stylized Japanese suburban cycling sim (Human Fall Flat inspired)
    /// set in sunlit Koganei with twilight/night sodium-lit mode.
    /// </summary>
    public static class CyclawPalette
    {
        // Sky & Atmosphere
        public static readonly Color SkyDayTop = Hex("#3A7BD5");
        public static readonly Color SkyDayHorizon = Hex("#D6ECFA");
        public static readonly Color SkyDayGround = Hex("#6B645A");
        public static readonly Color FogDay = Hex("#D3E9F8");

        public static readonly Color SkyNightTop = Hex("#0B1326");
        public static readonly Color SkyNightHorizon = Hex("#1C2D4F");
        public static readonly Color SkyNightGround = Hex("#121722");
        public static readonly Color FogNight = Hex("#34457F");

        // Lighting
        public static readonly Color SunWarmDay = Hex("#FFEBC8");
        public static readonly Color AmbientSkyDay = Hex("#7596C6");
        public static readonly Color AmbientEqDay = Hex("#9DA2AB");
        public static readonly Color AmbientGroundDay = Hex("#6B6055");

        public static readonly Color MoonCoolNight = Hex("#9DB7FF");
        public static readonly Color AmbientSkyNight = Hex("#4C62A8");
        public static readonly Color AmbientEqNight = Hex("#3D4C84");
        public static readonly Color AmbientGroundNight = Hex("#262E52");

        // Law & UI Brand Colors
        public static readonly Color BrandBlue = Hex("#1D6FE2");       // 青切符・メイン
        public static readonly Color BrandBlueDark = Hex("#103D82");
        public static readonly Color BrandCream = Hex("#F7F4EC");
        public static readonly Color InkDark = Hex("#141B29");
        public static readonly Color PanelBg = Hex("#131C2E");
        public static readonly Color PanelCard = Hex("#1C2942");
        public static readonly Color PanelBorder = Hex("#3B69B5");

        public static readonly Color SafeGreen = Hex("#2EC47A");
        public static readonly Color CautionYellow = Hex("#F5B82E");
        public static readonly Color BlueTicket = Hex("#228BE6");
        public static readonly Color DangerRed = Hex("#E63946");
        public static readonly Color AccentGold = Hex("#FFCA3A");
        public static readonly Color TextMuted = Hex("#A9BCD9");
        public static readonly Color TextLight = Hex("#F4F7FC");

        // Characters & World Props
        public static readonly Color SkinWarm = Hex("#F6D6B8");
        public static readonly Color PantsNavy = Hex("#26354D");
        public static readonly Color ShoeDark = Hex("#1F242D");
        public static readonly Color HelmetWhite = Hex("#F1F4F8");

        public static readonly Color CharTakumi = Hex("#2B6CB0");
        public static readonly Color CharMisaki = Hex("#E05A7A");
        public static readonly Color CharKenji = Hex("#2F9E66");
        public static readonly Color CharMaster = Hex("#D98218");

        public static readonly Color BikeFrameBlue = Hex("#1E75D8");
        public static readonly Color BikeTireRubber = Hex("#1E2228");
        public static readonly Color BikeChrome = Hex("#D4DCE6");
        public static readonly Color BikeSaddleLeather = Hex("#5C3A21");

        public static readonly Color PoliceNavy = Hex("#1B2D52");
        public static readonly Color PoliceWhite = Hex("#F2F4F8");
        public static readonly Color ConeOrange = Hex("#F9691E");
        public static readonly Color StopRed = Hex("#D92B3A");
        public static readonly Color CatOrange = Hex("#E58C3A");
        public static readonly Color CrowDark = Hex("#222630");
        public static readonly Color CarSedanA = Hex("#D9E2EC");
        public static readonly Color CarSedanB = Hex("#C84B4B");
        public static readonly Color CarSedanC = Hex("#3B6C9E");
        public static readonly Color HeadlightWarm = Hex("#FFF4C2");
        public static readonly Color StreetLampAmber = Hex("#FFC777");

        private static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>();
        private static Shader _urpLit;
        private static Shader _urpUnlit;

        public static Color Hex(string hex, float alpha = 1f)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                c.a = alpha;
                return c;
            }
            return new Color(0.2f, 0.4f, 0.8f, alpha);
        }

        public static Color WithAlpha(Color c, float a)
        {
            return new Color(c.r, c.g, c.b, a);
        }

        public static Shader GetUrpLitShader()
        {
            if (_urpLit == null)
            {
                _urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (_urpLit == null) _urpLit = Shader.Find("Standard");
            }
            return _urpLit;
        }

        public static Shader GetUrpUnlitShader()
        {
            if (_urpUnlit == null)
            {
                _urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
                if (_urpUnlit == null) _urpUnlit = GetUrpLitShader();
            }
            return _urpUnlit;
        }

        public static Material GetLitMaterial(string key, Color color, float smoothness = 0.25f, float metallic = 0f, Color? emission = null)
        {
            if (MatCache.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            var mat = new Material(GetUrpLitShader()) { name = "Mat_" + key };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);

            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }

            MatCache[key] = mat;
            return mat;
        }

        public static Material CreateUniqueLitMaterial(string name, Color color, float smoothness = 0.25f, float metallic = 0f, Color? emission = null)
        {
            var mat = new Material(GetUrpLitShader()) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        private static Material _particle;
        public static Material ParticleMaterial
        {
            get
            {
                if (_particle == null)
                {
                    _particle = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "ConfettiMat" };
                    _particle.SetFloat("_Cull", 0f);
                }
                return _particle;
            }
        }

        /// <summary>Alpha-cut lit material for the sign / road-paint textures in Resources/Cyclaw.</summary>
        public static Material GetTexturedMaterial(string texture, bool emissive = false)
        {
            string key = "Tex_" + texture + (emissive ? "_E" : "");
            if (MatCache.TryGetValue(key, out Material cached) && cached != null) return cached;
            var tex = Resources.Load<Texture2D>("Cyclaw/" + texture);
            var mat = new Material(GetUrpLitShader()) { name = key };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.1f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = 2450;
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", tex);
                mat.SetColor("_EmissionColor", Color.white * 0.35f);
            }
            MatCache[key] = mat;
            return mat;
        }

        public static Material CreateProceduralSkyMaterial(bool night)
        {
            Shader sky = Shader.Find("Cyclaw/Sky");
            if (sky == null) return null;
            var mat = new Material(sky) { name = night ? "CyclawSkyNight" : "CyclawSkyDay" };
            if (!night) return mat; // shader defaults are the day look
            mat.SetColor("_TopColor", Hex("#0C1B45"));
            mat.SetColor("_MidColor", Hex("#233F86"));
            mat.SetColor("_HorizonColor", Hex("#5F6FB4"));
            mat.SetColor("_GroundColor", Hex("#1B2544"));
            mat.SetColor("_CloudColor", Hex("#4A5C9C"));
            mat.SetColor("_CloudShade", Hex("#2A3A72"));
            mat.SetFloat("_CloudCover", 0.3f);
            mat.SetColor("_SunColor", Hex("#FFF6D8"));
            mat.SetFloat("_SunSize", 0.0011f);
            mat.SetFloat("_Stars", 1f);
            return mat;
        }
    }
}
