using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>
    /// The riding screen. Every corner answers one question and the middle stays free:
    /// lower left  = where do I go (map, next turn, destination)
    /// lower right = how am I riding (speed, and the riding state when it matters)
    /// top centre  = what is ahead of me right now (one warning at a time)
    /// top right   = time and reward, with every gain or loss right below the number it changes
    /// top left    = violation points
    /// One dark glass card, three text sizes, and colour only where it means something.
    /// </summary>
    public partial class CyclawUIController
    {
        private static readonly Color Glass = CyclawPalette.Hex("#0F1828", 0.93f);
        private static readonly Color GlassLine = new Color(1f, 1f, 1f, 0.09f);
        private static readonly Color Muted = CyclawPalette.Hex("#A9BAD3");
        private static readonly Color RedSoft = CyclawPalette.Hex("#FF7A82");
        private static readonly Color GreenSoft = CyclawPalette.Hex("#43DC92");
        private const int Big = 30, Body = 22, Small = 18;
        private static readonly Color Slot = CyclawPalette.Hex("#4A5C7C");
        private const float Edge = 36f, RowH = 76f;

        private GameObject _violationPopup, _phonePopup, _comboPill, _prompt, _note;
        private CyclawUIPopAnim _violationPopAnim, _phonePopAnim, _comboPop, _spPop;
        private Image _violationTopBar;
        private Text _violationBadgeTxt, _violationTitleTxt, _violationFineTxt, _violationTsukkomiTxt, _promptText, _noteText, _comboText, _comboMult;
        private float _violationPopupTimer, _noteTimer, _noteFade, _shownSp, _spBump;
        private int _comboShown;

        private Text _ptsLabel, _ptsValue, _ptsState, _timeLabel, _timeValue, _spValue, _speedNum, _stateText;
        private readonly List<Image> _pips = new List<Image>();
        private Transform _pipRow;
        private RectTransform _ptsCard;
        private Image _speedRing, _stateIcon, _stateTile, _lampTile;
        private CanvasGroup _stateGroup, _alertGroup, _noteGroup;
        private string _stateShown = "";
        private float _stateSince = 9f;

        // What is ahead
        private Image _alertBg, _alertTile, _alertIcon, _alertBar;
        private Text _alertTitle, _alertSub, _alertNum, _alertUnit;
        private GameObject _alertLamps, _alertNumBox;
        private readonly Image[] _lamps = new Image[3];
        private static readonly SignalColor[] LampOrder = { SignalColor.Green, SignalColor.Yellow, SignalColor.Red };
        private float _alertHold, _alertFrom;
        private string _alertKey = "", _alertRaw = "";
        private static readonly Regex Metres = new Regex(@"（\s*(\d+)\s*m\s*）|(\d+)\s*m\s*先[のでに]?\s*");
        private static readonly Regex Seconds = new Regex(@"（?\s*あと\s*([\d.]+)\s*秒(?:で青)?\s*）?");
        private static readonly Regex Gain = new Regex(@"^(\+\d+) SP\s*(.*)$");
        private static readonly Dictionary<string, Sprite> Signs = new Dictionary<string, Sprite>();

        private class FeedRow { public RectTransform rt; public CanvasGroup g; public Image icon; public Text num, text; public float t = -1f; }
        private readonly List<FeedRow> _feed = new List<FeedRow>();

        private GameObject GlassCard(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var c = MakeRoundedCard(name, parent, anchor, anchor, pos, size, Glass, CyclawUISprites.RoundedSmall, false);
            AddRoadSignOutline(c.transform, GlassLine, 0f);
            return c;
        }

        private static Sprite Sign(string name)
        {
            if (Signs.TryGetValue(name, out Sprite s) && s != null) return s;
            var t = Resources.Load<Texture2D>("Cyclaw/" + name);
            return Signs[name] = t == null ? null : Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private Image Icon(Transform parent, string art, Vector2 centre, float size, Color c)
        {
            var i = Picture("Icon", parent, Art(art), new Vector2(0, 0.5f), Vector2.zero, new Vector2(size, size), c);
            i.rectTransform.pivot = new Vector2(0.5f, 0.5f); i.rectTransform.anchoredPosition = centre; i.preserveAspect = true;
            return i;
        }

        private Text Label(Transform parent, string text, int size, TextAnchor align, Color c, Vector2 topLeft, Vector2 box, bool bold = true)
        {
            var t = MakeText("T", parent, text, size, align, c, topLeft, box, bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>Text that has to stay inside its box gets smaller instead of spilling over.</summary>
        private static void Fit(Text t, int min)
        {
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = t.fontSize; t.resizeTextMinSize = min;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private void BuildHudScreen(Transform root)
        {
            _hudPanel = MakeFullContainer("HudPanel", root);
            var hud = _hudPanel.transform;
            Vector2 tl = new Vector2(0, 1), tr = new Vector2(1, 1), br = new Vector2(1, 0), tc = new Vector2(0.5f, 1), bc = new Vector2(0.5f, 0), left = new Vector2(0, 0.5f), mid = new Vector2(0.5f, 0.5f);

            // ---------------------------------------------------------------- top left: violation points
            var pts = GlassCard("Points", hud, tl, new Vector2(Edge, -Edge), new Vector2(292, RowH));
            _ptsCard = pts.GetComponent<RectTransform>();
            _ptsLabel = Label(pts.transform, "違反点数", Small, TextAnchor.MiddleLeft, Muted, new Vector2(18, -9), new Vector2(90, 30));
            _ptsState = Label(pts.transform, "", Small, TextAnchor.MiddleLeft, GreenSoft, new Vector2(102, -9), new Vector2(90, 30));
            _ptsValue = Label(pts.transform, "", Body, TextAnchor.MiddleRight, CardWhite, new Vector2(176, -9), new Vector2(98, 30));
            _pipRow = MakeRect("Pips", pts.transform, Vector2.zero, Vector2.zero, new Vector2(18, 16), new Vector2(256, 12)).transform;

            // ---------------------------------------------------------------- top right: time and reward
            var st = GlassCard("Status", hud, tr, new Vector2(-Edge, -Edge), new Vector2(312, RowH)).transform;
            _timeLabel = Label(st, "残り時間", Small, TextAnchor.MiddleLeft, Muted, new Vector2(20, -8), new Vector2(120, 24));
            _timeValue = Label(st, "", Big, TextAnchor.MiddleLeft, CardWhite, new Vector2(20, -31), new Vector2(130, 38));
            MakeRoundedCard("Divider", st, mid, mid, Vector2.zero, new Vector2(1.5f, 44), new Color(1, 1, 1, 0.14f), CyclawUISprites.WhiteSolid, false);
            Label(st, "SP", Small, TextAnchor.MiddleLeft, Muted, new Vector2(176, -8), new Vector2(120, 24));
            _spValue = Label(st, "", Big, TextAnchor.MiddleLeft, GoldPop, new Vector2(176, -31), new Vector2(126, 38));
            _spPop = _spValue.gameObject.AddComponent<CyclawUIPopAnim>();

            _comboPill = GlassCard("Combo", hud, tr, new Vector2(-Edge, -Edge - RowH - 8), new Vector2(312, 42));
            _comboPop = _comboPill.AddComponent<CyclawUIPopAnim>();
            _comboText = Label(_comboPill.transform, "", Body - 2, TextAnchor.MiddleLeft, GoldPop, new Vector2(20, -5), new Vector2(170, 32));
            _comboMult = Label(_comboPill.transform, "", Small, TextAnchor.MiddleRight, Muted, new Vector2(176, -5), new Vector2(118, 32));
            _comboPill.SetActive(false);

            for (int i = 0; i < 3; i++)
            {
                var r = MakeRoundedCard("Feed", hud, tr, tr, Vector2.zero, new Vector2(312, 40), CyclawPalette.Hex("#0F1828", 0.86f), CyclawUISprites.RoundedSmall, false);
                var row = new FeedRow { rt = r.GetComponent<RectTransform>(), g = r.AddComponent<CanvasGroup>() };
                row.num = Label(r.transform, "", Body, TextAnchor.MiddleLeft, GreenSoft, new Vector2(16, -4), new Vector2(60, 32));
                row.icon = Icon(r.transform, "hud_warn", new Vector2(34, 0), 24, RedSoft);
                row.text = Label(r.transform, "", Small + 1, TextAnchor.MiddleLeft, CardWhite, new Vector2(72, -4), new Vector2(232, 32)); Fit(row.text, 11);
                r.SetActive(false); _feed.Add(row);
            }

            // ---------------------------------------------------------------- lower right: how am I riding
            var dial = MakeRoundedCard("Speed", hud, br, br, new Vector2(-Edge, Edge - 8), new Vector2(176, 176), Glass, CyclawUISprites.CircleFill, false).transform;
            Image Arc(string n, Color c)
            {
                var i = MakeRoundedCard(n, dial, mid, mid, Vector2.zero, new Vector2(164, 164), c, CyclawUISprites.CircleRing, false).GetComponent<Image>();
                i.type = Image.Type.Filled; i.fillMethod = Image.FillMethod.Radial360; i.fillOrigin = (int)Image.Origin360.Bottom; i.fillClockwise = true; i.fillAmount = 0.75f;
                i.rectTransform.localRotation = Quaternion.Euler(0, 0, -45f);
                return i;
            }
            Arc("Track", HudTrack); _speedRing = Arc("Ring", RoadBlue);
            _speedNum = Label(dial, "0", 58, TextAnchor.MiddleCenter, CardWhite, new Vector2(0, -40), new Vector2(176, 70));
            Label(dial, "km/h", Small, TextAnchor.MiddleCenter, Muted, new Vector2(0, -106), new Vector2(176, 24));
            _lampTile = MakeRoundedCard("Lamp", dial, bc, bc, new Vector2(0, 2), new Vector2(40, 40), HudTrack, CyclawUISprites.CircleFill, false).GetComponent<Image>();
            Icon(_lampTile.transform, "hud_light", new Vector2(20, 0), 23, CardWhite);

            var state = GlassCard("State", hud, br, new Vector2(-Edge - 188, Edge + 2), new Vector2(236, 54));
            _stateGroup = state.AddComponent<CanvasGroup>(); _stateGroup.alpha = 0f;
            _stateTile = MakeRoundedCard("Tile", state.transform, left, left, new Vector2(7, 0), new Vector2(40, 40), GreenPop, CyclawUISprites.RoundedSmall, false).GetComponent<Image>();
            _stateIcon = Icon(_stateTile.transform, "hud_lane", new Vector2(20, 0), 26, CardWhite);
            _stateText = Label(state.transform, "", Body - 2, TextAnchor.MiddleLeft, CardWhite, new Vector2(58, -8), new Vector2(170, 38)); Fit(_stateText, 13);

            // ---------------------------------------------------------------- lower left: where do I go
            BuildMiniMap();

            // ---------------------------------------------------------------- top centre: what is ahead
            var al = GlassCard("Ahead", hud, tc, new Vector2(0, -Edge), new Vector2(600, 92));
            _alertBg = al.GetComponent<Image>(); _alertGroup = al.AddComponent<CanvasGroup>(); _alertGroup.alpha = 0f;
            _alertTile = MakeRoundedCard("Tile", al.transform, left, left, new Vector2(14, 0), new Vector2(66, 66), RedPop, CyclawUISprites.RoundedSmall, false).GetComponent<Image>();
            _alertIcon = Icon(_alertTile.transform, "hud_warn", new Vector2(33, 0), 46, CardWhite);
            // A Japanese signal lies on its side: blue-green, yellow, red
            _alertLamps = MakeRoundedCard("Signal", al.transform, left, left, new Vector2(14, 0), new Vector2(98, 40), CyclawPalette.Hex("#05080F"), CyclawUISprites.Pill, false);
            for (int i = 0; i < 3; i++) _lamps[i] = MakeRoundedCard("L" + i, _alertLamps.transform, left, left, new Vector2(8 + i * 28, 0), new Vector2(26, 26), Color.white, CyclawUISprites.CircleFill, false).GetComponent<Image>();
            _alertTitle = Label(al.transform, "", 26, TextAnchor.MiddleLeft, CardWhite, new Vector2(96, -12), new Vector2(380, 38)); Fit(_alertTitle, 16);
            _alertSub = Label(al.transform, "", Body - 2, TextAnchor.MiddleLeft, CyclawPalette.Hex("#D5DFEE"), new Vector2(96, -49), new Vector2(380, 30)); Fit(_alertSub, 13);
            _alertNumBox = MakeRect("Num", al.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-18, 0), new Vector2(104, 70));
            _alertNum = Label(_alertNumBox.transform, "", 40, TextAnchor.MiddleRight, CardWhite, new Vector2(0, -10), new Vector2(74, 50));
            _alertUnit = Label(_alertNumBox.transform, "m", Body - 2, TextAnchor.LowerLeft, CyclawPalette.Hex("#D5DFEE"), new Vector2(80, -12), new Vector2(26, 42));
            _alertBar = MakeRoundedCard("Bar", al.transform, Vector2.zero, new Vector2(1, 0), new Vector2(14, 5), new Vector2(-14, 9), CardWhite, CyclawUISprites.WhiteSolid, false).GetComponent<Image>();
            _alertBar.type = Image.Type.Filled; _alertBar.fillMethod = Image.FillMethod.Horizontal;

            // ---------------------------------------------------------------- bottom centre: what can I do here, what does somebody say
            _prompt = GlassCard("Prompt", hud, bc, new Vector2(0, 118), new Vector2(500, 62));
            var cap = MakeRoundedCard("Key", _prompt.transform, left, left, new Vector2(11, 0), new Vector2(40, 40), CardWhite, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("K", cap.transform, "F", 23, InkTitle, true);
            _promptText = Label(_prompt.transform, "", Body, TextAnchor.MiddleLeft, CardWhite, new Vector2(66, -10), new Vector2(418, 42)); Fit(_promptText, 13);
            _prompt.SetActive(false);

            _note = GlassCard("Note", hud, bc, new Vector2(0, 46), new Vector2(560, 54));
            _noteGroup = _note.AddComponent<CanvasGroup>();
            _noteText = MakeCenteredText("T", _note.transform, "", Body - 1, CardWhite, true); Fit(_noteText, 13);
            _note.SetActive(false);

            // ---------------------------------------------------------------- right: the ticket, a paper in the hand
            _violationPopup = MakeRoundedCard("TicketPopup", hud, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-Edge, 10), new Vector2(420, 206), CardWhite, CyclawUISprites.RoundedSmall, true);
            _violationPopAnim = _violationPopup.AddComponent<CyclawUIPopAnim>();
            var band = MakeRoundedCard("TopBand", _violationPopup.transform, tc, tc, new Vector2(0, -8), new Vector2(404, 44), RoadBlue, CyclawUISprites.RoundedSmall, false);
            _violationTopBar = band.GetComponent<Image>();
            _violationBadgeTxt = Label(band.transform, "", Body, TextAnchor.MiddleLeft, CardWhite, new Vector2(16, -3), new Vector2(200, 38));
            _violationFineTxt = Label(band.transform, "", Small, TextAnchor.MiddleRight, CardWhite, new Vector2(190, -3), new Vector2(198, 38));
            _violationTitleTxt = Label(_violationPopup.transform, "", Big - 2, TextAnchor.MiddleLeft, InkTitle, new Vector2(22, -60), new Vector2(376, 42)); Fit(_violationTitleTxt, 16);
            _violationTsukkomiTxt = Label(_violationPopup.transform, "", Body - 2, TextAnchor.UpperLeft, InkBody, new Vector2(22, -107), new Vector2(376, 88)); Fit(_violationTsukkomiTxt, 13);
            _violationPopup.SetActive(false);

            // ---------------------------------------------------------------- left: the phone wants attention
            _phonePopup = GlassCard("PhonePopup", hud, left, new Vector2(Edge, 40), new Vector2(352, 148));
            _phonePopAnim = _phonePopup.AddComponent<CyclawUIPopAnim>();
            var pt = MakeRoundedCard("Tile", _phonePopup.transform, tl, tl, new Vector2(14, -14), new Vector2(52, 52), AmberPop, CyclawUISprites.RoundedSmall, false);
            Icon(pt.transform, "hud_phone", new Vector2(26, 0), 36, InkTitle);
            Label(_phonePopup.transform, "新着メッセージ", Small, TextAnchor.MiddleLeft, Muted, new Vector2(80, -12), new Vector2(250, 24));
            Label(_phonePopup.transform, "「今どこ？ もう着いた？」", Body - 1, TextAnchor.MiddleLeft, CardWhite, new Vector2(74, -36), new Vector2(260, 32));
            Label(_phonePopup.transform, "止まってから [F] で見る", Body - 3, TextAnchor.MiddleLeft, GreenSoft, new Vector2(18, -78), new Vector2(320, 28));
            Label(_phonePopup.transform, "走りながら見ると 青切符 ¥12,000", Small, TextAnchor.MiddleLeft, RedSoft, new Vector2(18, -107), new Vector2(320, 28));
            _phonePopup.SetActive(false);

            // ---------------------------------------------------------------- centre: countdown and crash only
            _bigText = MakeCenteredText("BigText", hud, "", 150, CardWhite, true);
            var bo = _bigText.gameObject.AddComponent<Outline>(); bo.effectColor = RoadBlueDark; bo.effectDistance = new Vector2(6, -6);
            var bs = _bigText.gameObject.AddComponent<Shadow>(); bs.effectColor = new Color(0.04f, 0.1f, 0.22f, 0.55f); bs.effectDistance = new Vector2(0, -12);
            _bigText.rectTransform.offsetMin = new Vector2(0, 150);
            _bigText.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------------ events
        public void ResetRunPopups()
        {
            _violationPopup.SetActive(false); _phonePopup.SetActive(false); _comboPill.SetActive(false); _prompt.SetActive(false); _note.SetActive(false);
            _bigText.gameObject.SetActive(false);
            foreach (var f in _feed) { f.t = -1f; f.rt.gameObject.SetActive(false); }
            _violationPopupTimer = _noteTimer = _noteFade = _bigTimer = _alertHold = _spBump = 0f;
            _alertGroup.alpha = _stateGroup.alpha = 0f;
            _comboShown = 0; _stateShown = _alertKey = _alertRaw = ""; _stateSince = 9f; _shownSp = CyclawSave.SafePoints;
        }

        public void ShowViolationPopup(ViolationDef def, int pts)
        {
            if (_violationPopup == null) return;
            _violationPopup.SetActive(true);
            _violationPopAnim.PlayPop();
            _violationPopupTimer = 4.0f;
            _violationTopBar.color = Tier(def.tier);
            _violationBadgeTxt.color = _violationFineTxt.color = def.tier == CardTier.YellowWarning ? InkTitle : CardWhite;
            _violationBadgeTxt.text = $"{(def.tier == CardTier.RedViolation ? "赤切符級" : def.tier == CardTier.BlueTicket ? "青切符" : "注意カード")}  +{pts}点";
            _violationFineTxt.text = def.fineYen > 0 ? $"反則金 ¥{def.fineYen:N0}" : "青切符の対象";
            _violationTitleTxt.text = def.titleJp;
            _violationTsukkomiTxt.text = $"{def.tsukkomiJp}\n{def.lawArticle}";
        }

        private static Color Tier(CardTier t) => t == CardTier.RedViolation ? RedPop : t == CardTier.BlueTicket ? RoadBlue : AmberPop;

        /// <summary>One line of feedback. Gains and losses go under the SP, everything else is a short note at the bottom.</summary>
        public void ShowSafeBonusToast(string msg)
        {
            if (_hudPanel == null || string.IsNullOrEmpty(msg)) return;
            msg = NoKeys(msg).Trim();
            var m = Gain.Match(msg);
            bool loss = msg.Contains("違反 −") || msg.Contains("現行犯");
            if (m.Success || loss || msg.Contains("違反ゲージ"))
            {
                var row = _feed[2]; _feed.RemoveAt(2); _feed.Insert(0, row);
                row.t = 0f; row.g.alpha = 0f; row.rt.gameObject.SetActive(true);
                row.num.gameObject.SetActive(m.Success); row.icon.gameObject.SetActive(!m.Success);
                row.num.text = m.Groups[1].Value;
                row.icon.sprite = Art(loss ? "hud_warn" : "hud_check"); row.icon.color = loss ? RedSoft : GreenSoft;
                row.text.text = m.Success ? m.Groups[2].Value : msg;
                row.rt.anchoredPosition = new Vector2(60f - Edge, FeedY(0));
                return;
            }
            _note.SetActive(true); _noteText.text = msg; _noteTimer = Mathf.Clamp(1.4f + msg.Length * 0.09f, 2.4f, 5f);
        }

        private float FeedY(int i) => -Edge - RowH - 8f - (_comboPill.activeSelf ? 50f : 0f) - i * 46f;

        public void SetPhonePopupVisible(bool visible)
        {
            if (_phonePopup == null) return;
            _phonePopup.SetActive(visible);
            if (visible) _phonePopAnim.PlayPop();
        }

        // ------------------------------------------------------------------------ every frame
        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;
            float dt = Time.unscaledDeltaTime;

            if (_violationPopupTimer > 0f) { _violationPopupTimer -= dt; if (_violationPopupTimer <= 0f) _violationPopup.SetActive(false); }
            if (_bigTimer > 0f)
            {
                _bigTimer -= dt;
                float k = 1f - Mathf.Clamp01(_bigTimer / _bigDur);
                float sc = k < 0.18f ? Mathf.Lerp(1.9f, 0.94f, k / 0.18f) : Mathf.Lerp(0.94f, 1.02f, Mathf.Min(1f, (k - 0.18f) * 4f));
                _bigText.transform.localScale = Vector3.one * sc;
                _bigText.color = CyclawPalette.WithAlpha(CardWhite, Mathf.Clamp01((1f - k) * 4f));
                if (_bigTimer <= 0f) _bigText.gameObject.SetActive(false);
            }
            if (_note.activeSelf)
            {
                _noteTimer -= dt;
                _noteGroup.alpha = _noteFade = Mathf.MoveTowards(_noteFade, _noteTimer > 0f ? 1f : 0f, dt * 6f);
                if (_noteTimer <= 0f && _noteFade <= 0f) _note.SetActive(false);
            }
            for (int i = 0; i < _feed.Count; i++)
            {
                var f = _feed[i]; if (f.t < 0f) continue;
                f.t += dt;
                if (f.t > 3.2f) { f.t = -1f; f.rt.gameObject.SetActive(false); continue; }
                f.g.alpha = Mathf.Clamp01(f.t * 6f) * Mathf.Clamp01((3.2f - f.t) * 3f);
                f.rt.anchoredPosition = Vector2.Lerp(f.rt.anchoredPosition, new Vector2(-Edge, FeedY(i)), 1f - Mathf.Exp(-14f * dt));
            }

            if (gm.State != GameState.Playing || gm.player == null) return;
            gm.BindMain();
            UpdateMiniMap(gm);
            UpdatePoints(gm);
            UpdateStatus(gm, dt);
            UpdateRiding(gm, dt);
            UpdateAhead(gm, dt);
        }

        private void UpdatePoints(CyclawGameManager gm)
        {
            bool free = gm.FreeRide;
            int max = free ? 0 : Mathf.Max(1, gm.MaxViolationPoints), have = Mathf.Min(gm.ViolationPoints, max);
            _ptsCard.sizeDelta = new Vector2(free ? 190 : 292, free ? 48 : RowH);
            if (free)
            {
                int n = gm.RunViolations.Count;
                _ptsLabel.text = "違反"; _ptsState.text = "";
                _ptsValue.rectTransform.anchoredPosition = new Vector2(74, -9);
                _ptsValue.text = n == 0 ? "なし" : $"{n} 回"; _ptsValue.color = n == 0 ? GreenSoft : CardWhite;
            }
            else
            {
                bool close = have >= max * 0.66f;
                _ptsLabel.text = "違反点数";
                _ptsState.text = have == 0 ? "優良" : close ? "検挙寸前！" : "注意"; _ptsState.color = have == 0 ? GreenSoft : close ? RedSoft : GoldPop;
                _ptsValue.rectTransform.anchoredPosition = new Vector2(176, -9);
                _ptsValue.text = $"{have} / {max}"; _ptsValue.color = CardWhite;
            }
            if (_pips.Count != max)
            {
                foreach (var p in _pips) Destroy(p.gameObject);
                _pips.Clear();
                float w = (256f - (max - 1) * 5f) / Mathf.Max(1, max);
                for (int i = 0; i < max; i++) _pips.Add(MakeRoundedCard("Pip", _pipRow, Vector2.zero, Vector2.zero, new Vector2(i * (w + 5f), 0), new Vector2(w, 12), Slot, CyclawUISprites.WhiteSolid, false).GetComponent<Image>());
            }
            // Every point keeps the colour of the card it came with
            int at = 0;
            foreach (var v in gm.RunViolations) for (int k = 0; k < v.points && at < have; k++) _pips[at++].color = Tier(v.def.tier);
            while (at < have) _pips[at++].color = AmberPop;
            while (at < max) _pips[at++].color = Slot;
        }

        private void UpdateStatus(CyclawGameManager gm, float dt)
        {
            float rem = Mathf.Max(0f, gm.CurrentStage.timeLimitSeconds - gm.StageElapsed);
            _timeLabel.text = gm.FreeRide ? "時間帯" : "残り時間";
            _timeValue.text = gm.FreeRide ? gm.CurrentStage.isNightMode ? "夜" : "昼" : $"{Mathf.FloorToInt(rem / 60f)}:{Mathf.FloorToInt(rem % 60f):00}";
            _timeValue.color = !gm.FreeRide && rem < 20f ? Color.Lerp(RedSoft, CardWhite, Mathf.Repeat(rem, 1f) * 0.6f) : CardWhite;

            float sp = CyclawSave.SafePoints;
            if (Mathf.Abs(_shownSp - sp) > 0.5f)
            {
                if (_spBump <= 0f) { _spPop.PlayPop(); _spBump = 0.6f; }
                _shownSp = Mathf.MoveTowards(_shownSp, sp, Mathf.Max(40f, Mathf.Abs(sp - _shownSp) * 5f) * dt);
            }
            else _shownSp = sp;
            _spBump -= dt;
            _spValue.text = Mathf.RoundToInt(_shownSp).ToString("N0", CultureInfo.InvariantCulture);

            if (gm.Combo == _comboShown) return;
            _comboShown = gm.Combo;
            _comboPill.SetActive(_comboShown >= 2);
            if (_comboShown < 2) return;
            _comboText.text = $"安全コンボ ×{_comboShown}"; _comboMult.text = $"SP {1f + Mathf.Min(_comboShown, 10) * 0.05f:0.0#}倍"; _comboPop.PlayPop();
        }

        private void UpdateRiding(CyclawGameManager gm, float dt)
        {
            var p = gm.player;
            _speedNum.text = Mathf.RoundToInt(p.SpeedKmh).ToString();
            _speedRing.fillAmount = 0.75f * Mathf.Clamp01(p.CurrentSpeed / (p.MaxSpeedNow * 1.04f));
            _speedRing.color = p.IsBraking ? RedPop : CyclawPalette.Hex("#3B93FF");

            bool lampOn = p.IsHeadlightOn, dark = gm.CurrentStage.isNightMode && !lampOn;
            _lampTile.gameObject.SetActive(dark || lampOn);
            _lampTile.color = lampOn ? GreenPop : Color.Lerp(RedPop, HudTrack, Mathf.PingPong(Time.time * 2.4f, 0.75f));

            // The riding state speaks up while something is wrong or special, says OK once after a mistake, and is silent otherwise
            bool bad = gm.IsLaneBad || dark, hand = p.IsHandOut && !bad;
            string s = gm.IsLaneBad ? gm.CurrentLaneStatusJp : dark ? "ライトをつけよう" : hand ? "手をあげている" : gm.CurrentLaneStatusJp ?? "";
            bool hint = s == "もっと左端へ", keep = bad || hint || hand || p.IsCrawling || p.IsDismounted || p.IsOneHandedActive;
            if (s != _stateShown)
            {
                bool ok = s == "左側通行 OK" && _stateGroup.alpha > 0.05f;
                if (keep || ok)
                {
                    _stateText.text = s;
                    _stateTile.color = bad ? RedPop : hint ? AmberPop : ok ? GreenPop : RoadBlue;
                    _stateIcon.sprite = Art(gm.IsLaneBad && !s.StartsWith("歩道") || hint ? "hud_lane" : dark && !gm.IsLaneBad ? "hud_light" : hand || p.IsOneHandedActive ? "hud_hand" : p.IsDismounted ? "hud_push" : s.StartsWith("歩道") ? "hud_walk" : p.IsCrawling ? "hud_slow" : "hud_check");
                }
                _stateSince = ok ? 0f : 9f; _stateShown = s;
            }
            _stateSince += dt;
            _stateGroup.alpha = Mathf.MoveTowards(_stateGroup.alpha, keep || _stateSince < 1.4f ? 1f : 0f, dt * 5f);
        }

        private void UpdateAhead(CyclawGameManager gm, float dt)
        {
            string raw = gm.ActiveAheadAlert;
            bool any = !string.IsNullOrEmpty(raw), prompt = any && raw.Contains("[F]");
            if (prompt) _promptText.text = raw.Replace("[F]", " ").Trim();
            if (_prompt.activeSelf != prompt) _prompt.SetActive(prompt);

            if (any && !prompt)
            {
                _alertHold = 0.3f; // a warning that blinks for one frame would only irritate
                if (raw != _alertRaw) { _alertRaw = raw; ShowAhead(NoKeys(raw), gm.ActiveAheadTone); }
                if (gm.ActiveAheadTone == AlertTone.Danger) _alertBg.color = Color.Lerp(CyclawPalette.Hex("#5C1019", 0.94f), CyclawPalette.Hex("#8E1523", 0.95f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f));
            }
            else _alertHold -= dt;
            _alertGroup.alpha = Mathf.MoveTowards(_alertGroup.alpha, _alertHold > 0f ? 1f : 0f, dt * 7f);
            _alertBg.rectTransform.anchoredPosition = new Vector2(0, -Edge + (1f - _alertGroup.alpha) * 18f);
        }

        /// <summary>"what  what to do（12m）" becomes a sign, a title, the advice and the number on its own.</summary>
        private void ShowAhead(string msg, AlertTone tone)
        {
            string num = "", unit = "";
            var sec = Seconds.Match(msg); var met = Metres.Match(msg);
            if (sec.Success) { num = sec.Groups[1].Value; unit = "秒"; msg = Seconds.Replace(msg, msg.Contains("で青") ? "青になるまで待とう" : ""); }
            else if (met.Success) { num = met.Groups[1].Success ? met.Groups[1].Value : met.Groups[2].Value; unit = "m"; msg = Metres.Replace(msg, ""); }
            msg = msg.Trim();
            int cut = msg.IndexOf("  ");
            if (cut < 0 && msg.Length > 12) { int e = msg.IndexOf('！'); if (e > 1 && e < msg.Length - 2) { msg = msg.Insert(e + 1, "  "); cut = e + 1; } }
            string title = cut > 0 ? msg.Substring(0, cut).Trim() : msg, sub = cut > 0 ? Regex.Replace(msg.Substring(cut).Trim(), @"\s{2,}", " ").TrimStart('→', ' ') : "";
            if (title == "「止まれ」") title = "一時停止"; // the sign itself already says 止まれ
            if (title == "一時停止" && sub == "一時停止") sub = "停止線で 完全に止まろう";

            bool Has(string a) => msg.Contains(a);
            SignalColor? lamp = title.StartsWith("赤信号") ? SignalColor.Red : title.StartsWith("黄信号") ? SignalColor.Yellow : title.StartsWith("青信号") ? SignalColor.Green : (SignalColor?)null;
            string sign = lamp != null ? null : Has("ボール") ? null : Has("止まれ") || Has("一時停止") || Has("完全停止") || Has("よく見て") || Has("右・左") ? "sign_stop"
                : title.Contains("歩行者") && !title.Contains("歩道") ? "sign_crosswalk" : Has("工事") || Has("誘導員") || Has("白旗") ? "sign_works" : null;
            string art = Has("猫") ? "hud_cat" : Has("ボール") ? "hud_ball" : Has("ごみ") || Has("清掃車") ? "hud_truck" : Has("接近") || Has("を通そう") ? "hud_siren" : Has("無灯火") ? "hud_light" : Has("逆走") ? "hud_lane"
                : Has("歩道") ? "hud_walk" : title.StartsWith("左カーブ") ? "hud_left" : title.StartsWith("右カーブ") ? "hud_right" : Has("引き返そう") || Has("通りすぎた") ? "hud_uturn" : tone == AlertTone.Safe ? "hud_check" : "hud_warn";

            Color c = tone == AlertTone.Danger ? RedPop : tone == AlertTone.Warning ? AmberPop : GreenPop;
            _alertBg.color = Glass;
            _alertLamps.SetActive(lamp != null); _alertTile.gameObject.SetActive(lamp == null);
            if (lamp != null)
                for (int i = 0; i < 3; i++) _lamps[i].color = lamp == LampOrder[i] ? Live(LampOrder[i]) : CyclawPalette.Hex("#232C3B");
            else
            {
                _alertTile.color = sign != null ? Color.clear : c;
                _alertIcon.sprite = sign != null ? Sign(sign) : Art(art);
                _alertIcon.color = sign != null || tone != AlertTone.Warning ? Color.white : InkTitle;
                _alertIcon.rectTransform.sizeDelta = Vector2.one * (sign != null ? 70f : 46f);
            }
            float x = lamp != null ? 128f : 98f, w = 600f - x - (num != "" ? 130f : 24f);
            bool two = sub != "";
            _alertTitle.text = title; _alertSub.text = sub; _alertSub.gameObject.SetActive(two);
            _alertTitle.rectTransform.anchoredPosition = new Vector2(x, two ? -11f : -27f); _alertTitle.rectTransform.sizeDelta = new Vector2(w, 38f);
            _alertSub.rectTransform.anchoredPosition = new Vector2(x, -49f); _alertSub.rectTransform.sizeDelta = new Vector2(w, 30f);
            _alertNumBox.SetActive(num != ""); _alertNum.text = num; _alertUnit.text = unit;

            // The line under it empties while the thing comes closer
            bool has = float.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out float v);
            string key = title.Substring(0, Mathf.Min(2, title.Length)) + unit;
            if (key != _alertKey || v > _alertFrom) { _alertFrom = Mathf.Max(v, 0.1f); _alertKey = key; }
            _alertBar.enabled = has; _alertBar.color = tone == AlertTone.Danger ? CardWhite : c; _alertBar.fillAmount = Mathf.Clamp01(v / _alertFrom);
        }
    }
}
