using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>
    /// Round navigator map in the lower left corner: real streets, the way to go, signals in their live colour and the destination,
    /// with one card beside it: the next turn, then the destination. Turns with the camera, so "up" is always where the rider looks.
    /// </summary>
    public partial class CyclawUIController
    {
        // Same numbers as Tools/Town/minimap.py
        private const float MapX0 = -600f, MapX1 = 860f, MapZ0 = -980f, MapZ1 = 1050f, MapK = 2f, MapR = 157f;

        private RectTransform _map, _mapIcons, _mapYou, _mapNorth, _mapGoal;
        private RawImage _mapPic;
        private RouteLine _mapLine;
        private Image _mapRing;
        private Text _mapDest, _mapDist, _navMain, _navSub, _mapRoad;
        private Image _navTile, _navIcon;
        private float _mapZoom = 0.9f;
        private int _mapVersion = -1;
        private readonly List<(RectTransform rt, Image dot)> _mapDots = new List<(RectTransform, Image)>();
        private readonly List<(RectTransform rt, Text t)> _mapPlaces = new List<(RectTransform, Text)>();
        private int _dotsUsed;

        private static readonly string[] RoadNames = { "新小金井街道", "小金井街道", "東八道路", "連雀通り", "駅北通り" };
        private static readonly Regex Keys = new Regex(@"\[(?!F\])[^\]]{1,6}\]\s*で?\s*");
        /// <summary>Key names belong on the あそびかた page; only [F] (talk, enter) is shown where it can be used.</summary>
        public static string NoKeys(string s) => string.IsNullOrEmpty(s) ? s : Keys.Replace(s, "");

        private void BuildMiniMap()
        {
            var frame = MakeRoundedCard("MiniMap", _hudPanel.transform, Vector2.zero, Vector2.zero, new Vector2(34, 34), new Vector2(344, 344), Glass, CyclawUISprites.CircleFill, false);
            MakeRoundedCard("RingTrack", frame.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(342, 342), HudTrack, CyclawUISprites.CircleRing, false);
            _mapRing = MakeRoundedCard("RingDone", frame.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(342, 342), GoldPop, CyclawUISprites.CircleRing, false).GetComponent<Image>();
            _mapRing.type = Image.Type.Filled; _mapRing.fillMethod = Image.FillMethod.Radial360; _mapRing.fillOrigin = (int)Image.Origin360.Top; _mapRing.fillClockwise = true; _mapRing.fillAmount = 0f;

            var mask = MakeRoundedCard("Mask", frame.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MapR * 2f, MapR * 2f), CyclawPalette.Hex("#F3EDDF"), CyclawUISprites.CircleFill, false);
            mask.AddComponent<Mask>().showMaskGraphic = true;
            var pic = new GameObject("Map"); pic.transform.SetParent(mask.transform, false);
            _map = pic.AddComponent<RectTransform>();
            _map.anchorMin = _map.anchorMax = new Vector2(0.5f, 0.5f);
            _map.sizeDelta = new Vector2((MapX1 - MapX0) * MapK, (MapZ1 - MapZ0) * MapK);
            _mapPic = pic.AddComponent<RawImage>();
            _mapPic.texture = Resources.Load<Texture2D>("Cyclaw/UI/minimap"); _mapPic.raycastTarget = false;
            var line = new GameObject("Route"); line.transform.SetParent(_map, false);
            var lr = line.AddComponent<RectTransform>(); lr.anchorMin = lr.anchorMax = lr.pivot = Vector2.zero; lr.anchoredPosition = Vector2.zero; lr.sizeDelta = Vector2.zero;
            _mapLine = line.AddComponent<RouteLine>(); _mapLine.raycastTarget = false;

            _mapIcons = MakeRect("Icons", mask.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            var you = new GameObject("You"); you.transform.SetParent(mask.transform, false);
            _mapYou = you.AddComponent<RectTransform>(); _mapYou.anchorMin = _mapYou.anchorMax = new Vector2(0.5f, 0.5f); _mapYou.sizeDelta = new Vector2(34, 40);
            var tri = you.AddComponent<ArrowShape>(); tri.color = CyclawPalette.Hex("#1F6FE5"); tri.raycastTarget = false;
            var o = you.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(2.5f, 2.5f);

            _mapGoal = Badge(frame.transform, "", GoldPop, InkTitle, 36, 20);
            Icon(_mapGoal, "hud_flag", new Vector2(19, 0), 22, InkTitle);
            _mapNorth = Badge(frame.transform, "N", CardWhite, RedPop, 28, 17);

            // The road under the map, and one card beside it: what to do next, then where to
            var road = MakeRoundedCard("NavRoad", _hudPanel.transform, Vector2.zero, Vector2.zero, new Vector2(108, 20), new Vector2(196, 36), CyclawPalette.Hex("#0F1828", 0.95f), CyclawUISprites.Pill, false);
            _mapRoad = MakeCenteredText("RoadName", road.transform, "", Small + 1, CardWhite, true); Fit(_mapRoad, 11);
            var card = GlassCard("Nav", _hudPanel.transform, Vector2.zero, new Vector2(390, 36), new Vector2(320, 150)).transform;
            _navTile = MakeRoundedCard("Tile", card, new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -12), new Vector2(64, 64), RoadBlue, CyclawUISprites.RoundedSmall, false).GetComponent<Image>();
            _navIcon = Icon(_navTile.transform, "hud_straight", new Vector2(32, 0), 46, CardWhite);
            _navMain = Label(card, "", Big, TextAnchor.MiddleLeft, CardWhite, new Vector2(90, -11), new Vector2(220, 38));
            _navSub = Label(card, "", Small + 1, TextAnchor.MiddleLeft, Muted, new Vector2(90, -49), new Vector2(220, 26));
            MakeRoundedCard("Line", card, Vector2.zero, new Vector2(1, 0), new Vector2(14, 60), new Vector2(-14, 61.5f), new Color(1, 1, 1, 0.14f), CyclawUISprites.WhiteSolid, false);
            var dest = MakeRect("Dest", card, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(320, 60)).transform;
            Icon(dest, "hud_flag", new Vector2(32, 0), 26, GoldPop);
            _mapDest = Label(dest, "", Body - 2, TextAnchor.MiddleLeft, CardWhite, new Vector2(54, -11), new Vector2(164, 38)); Fit(_mapDest, 12);
            _mapDist = Label(dest, "", Body, TextAnchor.MiddleRight, GoldPop, new Vector2(216, -11), new Vector2(88, 38));
        }

        private RectTransform Badge(Transform parent, string text, Color bg, Color ink, float size, int font)
        {
            var b = MakeRoundedCard("Badge_" + text, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), bg, CyclawUISprites.CircleFill, true);
            var t = MakeCenteredText("T", b.transform, text, font, ink, true);
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            return b.GetComponent<RectTransform>();
        }

        private void Dot(Vector2 at, Color c, float size)
        {
            if (at.sqrMagnitude > (MapR + 10f) * (MapR + 10f)) return;
            if (_dotsUsed == _mapDots.Count)
            {
                var rim = MakeRoundedCard("Dot", _mapIcons, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one, CyclawPalette.Hex("#26303D"), CyclawUISprites.CircleFill, false);
                var inner = MakeRoundedCard("C", rim.transform, Vector2.zero, Vector2.one, new Vector2(2.5f, 2.5f), new Vector2(-2.5f, -2.5f), Color.white, CyclawUISprites.CircleFill, false);
                _mapDots.Add((rim.GetComponent<RectTransform>(), inner.GetComponent<Image>()));
            }
            var d = _mapDots[_dotsUsed++];
            d.rt.gameObject.SetActive(true); d.rt.anchoredPosition = at; d.rt.sizeDelta = Vector2.one * size; d.dot.color = c;
        }

        private void UpdateMiniMap(CyclawGameManager gm)
        {
            var nav = gm.Nav; var p = gm.player.transform.position;
            float yaw = gm.cameraRig != null ? gm.cameraRig.transform.eulerAngles.y : gm.player.transform.eulerAngles.y;
            _mapZoom = Mathf.Lerp(_mapZoom, Mathf.Lerp(0.98f, 0.70f, Mathf.Clamp01(gm.player.CurrentSpeed / 9f)), 1f - Mathf.Exp(-1.5f * Time.deltaTime));
            float px = MapK * _mapZoom; // screen units per metre
            _map.pivot = new Vector2((p.x - MapX0) / (MapX1 - MapX0), (p.z - MapZ0) / (MapZ1 - MapZ0));
            _map.anchoredPosition = Vector2.zero;
            _map.localScale = Vector3.one * _mapZoom;
            _map.localRotation = Quaternion.Euler(0, 0, yaw);
            _mapPic.color = gm.CurrentStage.isNightMode ? CyclawPalette.Hex("#7C8CB4") : Color.white;
            _mapYou.localRotation = Quaternion.Euler(0, 0, yaw - gm.player.transform.eulerAngles.y);

            float a = yaw * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector2 On(Vector3 w) { float x = (w.x - p.x) * px, z = (w.z - p.z) * px; return new Vector2(x * c - z * s, x * s + z * c); }
            Vector2 Rim(Vector2 v, float r) => v.magnitude > r ? v.normalized * r : v;

            if (_mapVersion != nav.Version) { _mapVersion = nav.Version; _mapLine.Set(nav.Route, new Vector2(MapX0, MapZ0), MapK); }

            _dotsUsed = 0;
            foreach (var j in gm.Junctions) Dot(On(j.Centre), Live(j.Toward(p, gm.player.transform.forward)), 17f);
            foreach (var z in gm.Signals) if (z.Junction == null) Dot(On(z.transform.position), Live(z.Color), 17f);
            if (gm.Traffic != null)
                foreach (var t in gm.Traffic.Cars)
                {
                    if (!t.OnRoad) continue;
                    if (t.IsEmergency) Dot(On(t.transform.position), Mathf.Repeat(Time.time, 0.4f) < 0.2f ? RedPop : CardWhite, 20f);
                    else if (t.Kind == CarKind.Police) Dot(On(t.transform.position), CyclawPalette.Hex("#2F6BFF"), 14f);
                    else if (t.Kind == CarKind.Garbage && t.Hold) Dot(On(t.transform.position), AmberPop, 15f);
                }
            for (int i = _dotsUsed; i < _mapDots.Count; i++) if (_mapDots[i].rt.gameObject.activeSelf) _mapDots[i].rt.gameObject.SetActive(false);

            // Places of the free ride
            int shown = 0;
            if (gm.FreeRide)
                foreach (var pl in gm.Places)
                {
                    Vector2 at = On(pl.pos); if (at.magnitude > MapR - 8f) continue;
                    if (shown == _mapPlaces.Count) { var b = Badge(_mapIcons, "", CardWhite, RoadBlue, 28, 16); _mapPlaces.Add((b, b.GetComponentInChildren<Text>())); }
                    _mapPlaces[shown].rt.gameObject.SetActive(true); _mapPlaces[shown].rt.anchoredPosition = at;
                    _mapPlaces[shown].t.text = pl.name.StartsWith("セブン") ? "7" : pl.name.StartsWith("武蔵") ? "駅" : pl.name.StartsWith("東京") ? "校" : pl.name.Substring(0, 1);
                    shown++;
                }
            for (int i = shown; i < _mapPlaces.Count; i++) _mapPlaces[i].rt.gameObject.SetActive(false);

            bool guided = nav.Active;
            _mapGoal.gameObject.SetActive(guided);
            if (guided) _mapGoal.anchoredPosition = Rim(On(gm.GoalPoint), MapR);
            _mapNorth.anchoredPosition = new Vector2(-s, c) * (MapR + 10f);
            _mapRing.fillAmount = gm.FreeRide ? guided ? nav.Done01 : 0f : gm.Progress01;

            float left = gm.FreeRide ? nav.Remaining : gm.DistanceToGoal;
            _mapDest.text = gm.FreeRide ? NoKeys(gm.GuideName) : gm.CurrentStage.destinationJp;
            _mapDist.text = !guided ? "" : left >= 1000f ? $"{left / 1000f:0.0} km" : $"{Mathf.RoundToInt(left)} m";
            bool soon = guided && left < 40f, turn = guided && Mathf.Abs(nav.TurnAngle) > 30f;
            bool toLeft = nav.TurnAngle < 0f;
            if (!guided)
            {
                _navIcon.sprite = Art("ic_ride"); _navTile.color = HudTrack;
                _navMain.text = "気ままに走行"; _navSub.text = "行き先なし";
            }
            else
            {
                _navIcon.sprite = Art(nav.Wrong ? "hud_uturn" : soon ? "hud_flag" : !turn ? "hud_straight" : toLeft ? "hud_left" : "hud_right");
                _navTile.color = nav.Wrong ? RedPop : soon ? GreenPop : turn && nav.TurnDistance < 45f ? Color.Lerp(RoadBlue, CyclawPalette.Hex("#58A6FF"), Mathf.PingPong(Time.time * 2f, 1f)) : RoadBlue;
                _navMain.text = nav.Wrong ? "逆方向" : soon ? "もうすぐ" : !turn ? "直進" : nav.TurnDistance < 14f ? toLeft ? "ここを左" : "ここを右" : $"{Mathf.RoundToInt(nav.TurnDistance / 5f) * 5} m";
                _navSub.text = nav.Wrong ? "向きを変えよう" : soon ? "光る円に入れば到着" : !turn ? "道なりに進む" : toLeft ? "左に曲がる" : "右に曲がる";
            }

            var road = gm.Traffic != null ? gm.Traffic.RoadAtPlayer() : null;
            int ri = road != null && road.playerOff < road.halfHint + 3f ? gm.Traffic.Roads.IndexOf(road) : -1;
            _mapRoad.text = ri >= 0 && ri < RoadNames.Length ? RoadNames[ri] : "小金井の生活道路";
        }

        private static Color Live(SignalColor c) => c == SignalColor.Red ? CyclawPalette.Hex("#FF3B3B") : c == SignalColor.Yellow ? CyclawPalette.Hex("#FFC21A") : CyclawPalette.Hex("#19D3A2");
    }

    /// <summary>The way to go as a thick line on the map.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class RouteLine : MaskableGraphic
    {
        private readonly List<Vector2> _p = new List<Vector2>();
        public void Set(List<Vector3> route, Vector2 origin, float k)
        {
            _p.Clear();
            foreach (var r in route) _p.Add(new Vector2((r.x - origin.x) * k, (r.z - origin.y) * k));
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Draw(vh, 10.5f, Color.white); Draw(vh, 7f, CyclawPalette.Hex("#2E7BFF"));
        }

        private void Draw(VertexHelper vh, float half, Color32 c)
        {
            void V(Vector2 p) => vh.AddVert(p, c, Vector2.zero);
            for (int i = 0; i < _p.Count - 1; i++)
            {
                Vector2 a = _p[i], b = _p[i + 1], d = (b - a).normalized, n = new Vector2(-d.y, d.x) * half; int k = vh.currentVertCount;
                V(a + n); V(b + n); V(b - n); V(a - n); vh.AddTriangle(k, k + 1, k + 2); vh.AddTriangle(k, k + 2, k + 3);
                // round joint
                k = vh.currentVertCount; V(b);
                for (int j = 0; j <= 8; j++) { float t = j * Mathf.PI / 4f; V(b + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * half); if (j > 0) vh.AddTriangle(k, k + j, k + j + 1); }
            }
        }
    }

    /// <summary>The rider on the map.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class ArrowShape : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            foreach (var p in new[] { new Vector2(0.5f, 1f), new Vector2(1f, 0f), new Vector2(0.5f, 0.24f), new Vector2(0f, 0f) }) vh.AddVert(new Vector2(Mathf.Lerp(r.xMin, r.xMax, p.x), Mathf.Lerp(r.yMin, r.yMax, p.y)), color, Vector2.zero);
            vh.AddTriangle(0, 1, 2); vh.AddTriangle(0, 2, 3);
        }
    }
}
