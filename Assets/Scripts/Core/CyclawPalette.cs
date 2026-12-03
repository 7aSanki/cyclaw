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
        public static readonly Color FogDay = Hex("#CFE5F7");

        public static readonly Color SkyNightTop = Hex("#0B1326");
        public static readonly Color SkyNightHorizon = Hex("#1C2D4F");
        public static readonly Color SkyNightGround = Hex("#121722");
        public static readonly Color FogNight = Hex("#142038");

        // Lighting
        public static readonly Color SunWarmDay = Hex("#FFF0D4");
        public static readonly Color AmbientSkyDay = Hex("#8BBCE8");
        public static readonly Color AmbientEqDay = Hex("#D6D2C9");
        public static readonly Color AmbientGroundDay = Hex("#52483E");

        public static readonly Color MoonCoolNight = Hex("#7EA3E0");
        public static readonly Color AmbientSkyNight = Hex("#243963");
        public static readonly Color AmbientEqNight = Hex("#1A2640");
        public static readonly Color AmbientGroundNight = Hex("#0D121F");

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
        public static readonly Color StreetLampAmber = Hex("#FFB84D");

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

        public static Material CreateProceduralSkyMaterial(bool night)
        {
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader == null) return null;
            var mat = new Material(skyShader) { name = night ? "CyclawSkyNight" : "CyclawSkyDay" };
            if (night)
            {
                mat.SetFloat("_SunSize", 0.02f);
                mat.SetFloat("_SunSizeConvergence", 8f);
                mat.SetFloat("_AtmosphereThickness", 0.35f);
                mat.SetColor("_SkyTint", SkyNightTop);
                mat.SetColor("_GroundColor", SkyNightGround);
                mat.SetFloat("_Exposure", 0.32f);
            }
            else
            {
                mat.SetFloat("_SunSize", 0.045f);
                mat.SetFloat("_SunSizeConvergence", 5f);
                mat.SetFloat("_AtmosphereThickness", 0.85f);
                mat.SetColor("_SkyTint", SkyDayTop);
                mat.SetColor("_GroundColor", SkyDayGround);
                mat.SetFloat("_Exposure", 1.15f);
            }
            return mat;
        }
    }
}
