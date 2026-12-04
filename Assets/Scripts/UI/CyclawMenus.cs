using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>Options that are not tied to a save slot.</summary>
    public static class CyclawSettings
    {
        public static bool CameraShake { get => PlayerPrefs.GetInt("Cyclaw_Opt_Shake", 1) == 1; set => PlayerPrefs.SetInt("Cyclaw_Opt_Shake", value ? 1 : 0); }
        /// <summary>0..1, how fast the mouse turns the camera.</summary>
        public static float MouseSpeed { get => PlayerPrefs.GetFloat("Cyclaw_Opt_Mouse", 0.4f); set => PlayerPrefs.SetFloat("Cyclaw_Opt_Mouse", Mathf.Clamp01(value)); }
        public static int Quality { get => PlayerPrefs.GetInt("Cyclaw_Opt_Quality", 2); set { PlayerPrefs.SetInt("Cyclaw_Opt_Quality", value); Apply(); } }
        public static bool Fullscreen
        {
            get => Screen.fullScreenMode != FullScreenMode.Windowed;
            set
            {
                if (value) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            }
        }

        public static void Apply()
        {
            // In the editor this would rewrite the project's pipeline asset
            if (Application.isEditor || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset rp) return;
            int q = Quality;
            rp.renderScale = q == 0 ? 0.7f : q == 1 ? 0.85f : 1f;
            rp.shadowDistance = q == 0 ? 45f : q == 1 ? 70f : 95f;
            rp.msaaSampleCount = q == 0 ? 1 : q == 1 ? 2 : 4;
        }

        public static void ResetProgress()
        {
            foreach (string k in new[] { "Cyclaw_SP", "Cyclaw_UnlockedStage", "Cyclaw_SelectedChar" }) PlayerPrefs.DeleteKey(k);
            for (int i = 0; i < 8; i++) foreach (string k in new[] { "Cyclaw_CharUnlocked_", "Cyclaw_ZeroBadge_", "Cyclaw_BestTime_", "Cyclaw_Rank_" }) PlayerPrefs.DeleteKey(k + i);
            foreach (UpgradeType u in Enum.GetValues(typeof(UpgradeType))) PlayerPrefs.DeleteKey("Cyclaw_Upgrade_" + u);
            foreach (ViolationType v in Enum.GetValues(typeof(ViolationType))) PlayerPrefs.DeleteKey("Cyclaw_LawSeen_" + v);
            PlayerPrefs.DeleteKey("Cyclaw_Bike");
            for (int i = 0; i < CyclawBikes.All.Length; i++) { PlayerPrefs.DeleteKey("Cyclaw_BikeOwned_" + i); PlayerPrefs.DeleteKey("Cyclaw_BikePaint_" + i); }
            PlayerPrefs.Save();
        }
    }

    /// <summary>Vertical menu driven equally by mouse, arrows / W-S and Enter. The focused row becomes a road direction sign.</summary>
    public class CyclawMenuList : MonoBehaviour
    {
        public class Row { public RectTransform rt; public Image plate, ring, icon; public Text label; public string hint; public Action act; public Color color; public float focus; }
        public readonly List<Row> rows = new List<Row>();
        public Func<bool> blocked;
        public Text hintText;
        public int Index { get; private set; }
        private float _repeat;

        private void OnEnable() { Index = 0; _repeat = 0.15f; foreach (var r in rows) r.focus = 0f; }

        public void Focus(int i, bool sound = true)
        {
            if (i == Index || blocked != null && blocked()) return;
            Index = i;
            if (sound) CyclawAudio.Instance?.PlayClick();
        }

        private void Update()
        {
            var kb = Keyboard.current;
            _repeat -= Time.unscaledDeltaTime;
            if (kb != null && rows.Count > 0 && (blocked == null || !blocked()) && _repeat <= 0f)
            {
                bool up = kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame, down = kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
                if (up) Focus((Index + rows.Count - 1) % rows.Count);
                if (down) Focus((Index + 1) % rows.Count);
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) { Fire(Index); return; }
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                r.focus = Mathf.Lerp(r.focus, i == Index ? 1f : 0f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
                r.plate.color = CyclawPalette.WithAlpha(Color.Lerp(CyclawPalette.Hex("#0B1B36"), r.color, r.focus), Mathf.Lerp(0.42f, 1f, r.focus));
                r.ring.color = CyclawPalette.WithAlpha(Color.white, r.focus);
                r.rt.anchoredPosition = new Vector2(r.focus * 26f, r.rt.anchoredPosition.y);
                r.rt.localScale = Vector3.one * (1f + 0.05f * r.focus);
                r.label.color = r.icon.color = CyclawPalette.WithAlpha(Color.white, Mathf.Lerp(0.88f, 1f, r.focus));
            }
            if (hintText != null && rows.Count > 0) hintText.text = rows[Index].hint;
        }

        public void Fire(int i)
        {
            if (blocked != null && blocked()) return;
            Index = i;
            CyclawAudio.Instance?.PlayCount(true);
            rows[i].act?.Invoke();
        }
    }

    public class CyclawMenuRowPointer : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public CyclawMenuList list;
        public int index;
        public void OnPointerEnter(PointerEventData e) => list.Focus(index);
        public void OnPointerClick(PointerEventData e) => list.Fire(index);
    }

    /// <summary>Front-end menus: title, course select, pause, settings and confirmation.</summary>
    public partial class CyclawUIController
    {
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private GameObject _settingsPanel, _confirmPanel;
        private Text _confirmText;
        private Button _confirmNo;
        private Action _confirmYes;
        private readonly List<Action> _settingsRefresh = new List<Action>();
        private Text _titleNext;

        private static Sprite Art(string name, Vector4 border = default)
        {
            if (SpriteCache.TryGetValue(name, out Sprite s) && s != null) return s;
            var t = Resources.Load<Texture2D>("Cyclaw/UI/" + name);
            if (t == null) return null;
            return SpriteCache[name] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        private static bool Open(GameObject g) => g != null && g.activeSelf;
        private bool AnyModal => Open(_settingsPanel) || Open(_confirmPanel) || Open(_rulesPanel) || Open(_helpModal);

        /// <summary>Esc closes the topmost window first. Returns true when it did.</summary>
        public bool HandleBack()
        {
            if (Open(_confirmPanel)) { _confirmPanel.SetActive(false); return true; }
            if (Open(_settingsPanel)) { _settingsPanel.SetActive(false); return true; }
            if (Open(_rulesPanel)) { SetRulesVisible(false); return true; }
            if (Open(_helpModal)) { SetHelpVisible(false); return true; }
            if (Open(_stageSelectPanel)) { CloseStageSelect(); return true; }
            return false;
        }

        private Image Picture(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var go = MakeRect(name, parent, anchor, anchor, pos, size);
            var img = go.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = false;
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            return img;
        }

        private CyclawMenuList MakeMenu(Transform parent, Vector2 topLeft, float width, (string icon, string label, string hint, Color color, Action act)[] items, Text hint)
        {
            var root = MakeRect("Menu", parent, new Vector2(0, 1), new Vector2(0, 1), topLeft, new Vector2(width, items.Length * 78f));
            var list = root.AddComponent<CyclawMenuList>();
            list.hintText = hint;
            var border = new Vector4(40, 40, 96, 40);
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                var holder = MakeRect("Row_" + i, root.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -i * 78f), new Vector2(width, 68));
                var rt = holder.GetComponent<RectTransform>();
                rt.pivot = new Vector2(0, 0.5f);
                rt.anchoredPosition = new Vector2(0, -i * 78f - 34f);
                var plate = holder.AddComponent<Image>();
                plate.sprite = Art("plate", border); plate.type = Image.Type.Sliced; plate.pixelsPerUnitMultiplier = 1.65f;
                var ring = Picture("Ring", holder.transform, Art("plate_ring", border), Vector2.zero, Vector2.zero, Vector2.zero, Color.white);
                ring.rectTransform.anchorMax = Vector2.one; ring.rectTransform.sizeDelta = Vector2.zero; ring.pixelsPerUnitMultiplier = 1.65f;
                var icon = Picture("Icon", holder.transform, Art("ic_" + it.icon), new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(42, 42), Color.white);
                var label = MakeText("Label", holder.transform, it.label, 28, TextAnchor.MiddleLeft, Color.white, new Vector2(84, -2), new Vector2(width - 140, 62), true);
                var ptr = holder.AddComponent<CyclawMenuRowPointer>();
                ptr.list = list; ptr.index = i;
                list.rows.Add(new CyclawMenuList.Row { rt = rt, plate = plate, ring = ring, icon = icon, label = label, hint = it.hint, act = it.act, color = it.color });
            }
            return list;
        }

        // ------------------------------------------------------------------ title
        private void BuildTitleScreen(Transform root)
        {
            _titlePanel = MakeFullContainer("TitlePanel", root);
            var scrim = MakeRect("LeftScrim", _titlePanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(900, 0));
            var si = scrim.AddComponent<Image>();
            si.sprite = CyclawUISprites.HorizontalFade; si.color = CyclawPalette.Hex("#071630", 0.62f); si.raycastTarget = false;

            var logo = Picture("Logo", _titlePanel.transform, Art("logo"), new Vector2(0, 1), new Vector2(64, -42), new Vector2(760, 254), Color.white);
            logo.gameObject.AddComponent<CyclawLogoFloat>();
            MakeText("Tagline", _titlePanel.transform, "まもって走る、小金井の道。", 27, TextAnchor.MiddleLeft, Color.white, new Vector2(98, -304), new Vector2(700, 40), true, shadow: true);

            // Hint line for the focused item, in the bottom bar
            var bar = MakeRect("BottomBar", _titlePanel.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 64));
            var bi = bar.AddComponent<Image>(); bi.color = CyclawPalette.Hex("#071630", 0.78f); bi.raycastTarget = false;
            var hint = MakeText("Hint", bar.transform, "", 21, TextAnchor.MiddleLeft, Color.white, new Vector2(98, -8), new Vector2(1000, 48), true);
            var keys = MakeText("Keys", bar.transform, "↑ ↓ えらぶ     Enter けってい", 19, TextAnchor.MiddleRight, CyclawPalette.Hex("#A9C4EA"), Vector2.zero, new Vector2(500, 48), false);
            keys.rectTransform.anchorMin = keys.rectTransform.anchorMax = keys.rectTransform.pivot = new Vector2(1, 0.5f);
            keys.rectTransform.anchoredPosition = new Vector2(-56, 0);

            Color grey = CyclawPalette.Hex("#51627D");
            var menu = MakeMenu(_titlePanel.transform, new Vector2(92, -384), 500, new (string, string, string, Color, Action)[]
            {
                ("ride", "コースを走る", "学校から駅やお店まで、5つのコースに挑戦", RoadBlue, OpenStageSelect),
                ("play", "フリーライド", "小金井の町を自由に走る。「あさひ」で自転車も買える", CyclawPalette.Hex("#168A52"), () => CyclawGameManager.Instance.StartFreeRide(false)),
                ("garage", "ガレージ", "ライダーをえらんで、SPで強化", CyclawPalette.Hex("#E58A00"), () => CyclawGameManager.Instance.OpenGarage()),
                ("book", "ルール図鑑", "青切符の反則金と、道路交通法の条文", CyclawPalette.Hex("#168A52"), () => SetRulesVisible(true)),
                ("keys", "あそびかた", "キー操作と、基本のルール", CyclawPalette.Hex("#168A52"), () => SetHelpVisible(true)),
                ("gear", "設定", "音量・画面・画質・セーブデータ", grey, OpenSettings),
                ("exit", "ゲームをおわる", "デスクトップにもどる", RedPop, AskQuit),
            }, hint);
            menu.blocked = () => AnyModal;

            var sp = MakeRoundedCard("SpPill", _titlePanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -40), new Vector2(200, 54), GoldPop, CyclawUISprites.Pill, true);
            _titleSpBadge = MakeCenteredText("SpTxt", sp.transform, "", 24, InkTitle, true);
            var law = MakeRoundedCard("LawPill", _titlePanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-262, -40), new Vector2(250, 54), HudDark, CyclawUISprites.Pill, true);
            _titleLawBadge = MakeCenteredText("LawTxt", law.transform, "", 20, CardWhite, true);
            var credit = MakeText("Credit", _titlePanel.transform, "地図データ：国土地理院ベクトルタイル / © OpenStreetMap contributors", 15, TextAnchor.MiddleRight, CyclawPalette.Hex("#D5E2F5"), Vector2.zero, new Vector2(760, 26), false, shadow: true);
            credit.rectTransform.anchorMin = credit.rectTransform.anchorMax = credit.rectTransform.pivot = new Vector2(1, 0);
            credit.rectTransform.anchoredPosition = new Vector2(-56, 70);
        }

        public void AskQuit() => Confirm("ゲームをおわりますか？", "おわる", () =>
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        });

        // ------------------------------------------------------------------ confirm
        private Text _confirmYesLabel;
        private void BuildConfirm(Transform root)
        {
            _confirmPanel = MakeFullContainer("ConfirmPanel", root);
            _confirmPanel.AddComponent<Image>().color = CyclawPalette.Hex("#050D1C", 0.72f);
            var card = MakeRoundedCard("Card", _confirmPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(660, 280), CardWhite, CyclawUISprites.RoundedCard, true);
            card.AddComponent<CyclawUIPopAnim>();
            _confirmText = MakeText("Msg", card.transform, "", 29, TextAnchor.MiddleCenter, InkTitle, new Vector2(30, -34), new Vector2(600, 110), true);
            _confirmNo = MakeTactileButton("No", card.transform, "やめる", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-150, 36), new Vector2(270, 72), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 24, () => _confirmPanel.SetActive(false));
            var yes = MakeTactileButton("Yes", card.transform, "はい", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(150, 36), new Vector2(270, 72), RedPop, CyclawPalette.Hex("#A81E2B"), CardWhite, 24, () => { _confirmPanel.SetActive(false); _confirmYes?.Invoke(); });
            _confirmYesLabel = yes.GetComponentInChildren<Text>();
            _confirmPanel.SetActive(false);
        }

        private void Confirm(string message, string yesLabel, Action yes)
        {
            _confirmText.text = message;
            _confirmYesLabel.text = yesLabel;
            _confirmYes = yes;
            _confirmPanel.SetActive(true);
            _confirmPanel.GetComponentInChildren<CyclawUIPopAnim>().PlayPop();
            Select(_confirmNo);
        }

        private static void Select(Selectable s) { if (EventSystem.current != null && s != null) EventSystem.current.SetSelectedGameObject(s.gameObject); }

        // ------------------------------------------------------------------ settings
        public void OpenSettings()
        {
            foreach (var r in _settingsRefresh) r();
            _settingsPanel.SetActive(true);
        }

        private void BuildSettingsScreen(Transform root)
        {
            _settingsPanel = MakeFullContainer("SettingsPanel", root);
            _settingsPanel.AddComponent<Image>().color = CyclawPalette.Hex("#050D1C", 0.72f);
            var card = MakeRoundedCard("Card", _settingsPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 900), CardWhite, CyclawUISprites.RoundedCard, true);
            var head = MakeRoundedCard("Head", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(924, 84), CyclawPalette.Hex("#51627D"), CyclawUISprites.RoundedSmall, false);
            Picture("Ic", head.transform, Art("ic_gear"), new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(46, 46), Color.white);
            MakeText("T", head.transform, "設定", 34, TextAnchor.MiddleLeft, CardWhite, new Vector2(90, -10), new Vector2(400, 62), true);

            SliderRow(card.transform, "BGM", 0, () => CyclawAudio.MusicVolume, v => CyclawAudio.MusicVolume = v);
            SliderRow(card.transform, "効果音", 1, () => CyclawAudio.SfxVolume, v => { CyclawAudio.SfxVolume = v; });
            ChoiceRow(card.transform, "画面", 2, new[] { "フルスクリーン", "ウィンドウ" }, () => CyclawSettings.Fullscreen ? 0 : 1, i => CyclawSettings.Fullscreen = i == 0);
            ChoiceRow(card.transform, "画質", 3, new[] { "軽い", "ふつう", "きれい" }, () => CyclawSettings.Quality, i => CyclawSettings.Quality = i);
            ChoiceRow(card.transform, "画面のゆれ", 4, new[] { "あり", "なし" }, () => CyclawSettings.CameraShake ? 0 : 1, i => CyclawSettings.CameraShake = i == 0);
            SliderRow(card.transform, "マウス感度", 5, () => CyclawSettings.MouseSpeed, v => CyclawSettings.MouseSpeed = v);

            MakeTactileButton("Reset", card.transform, "セーブデータを消す", new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 36), new Vector2(330, 70), CardSoft, CyclawPalette.Hex("#C3D0E3"), RedPop, 22, () =>
                Confirm("SP・強化・記録がすべて消えます。\n本当に消しますか？", "消す", () =>
                {
                    CyclawSettings.ResetProgress();
                    _settingsPanel.SetActive(false);
                    CyclawGameManager.Instance.ReturnToTitle();
                }));
            MakeTactileButton("Close", card.transform, "とじる", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 36), new Vector2(330, 70), GreenPop, CyclawPalette.Hex("#14854B"), InkTitle, 25, () => _settingsPanel.SetActive(false));
            _settingsPanel.SetActive(false);
        }

        private Transform SettingRow(Transform card, string label, int i)
        {
            var row = MakeRoundedCard("Row_" + label, card, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -124 - i * 106), new Vector2(880, 92), CardSoft, CyclawUISprites.RoundedSmall, false);
            MakeText("L", row.transform, label, 26, TextAnchor.MiddleLeft, InkTitle, new Vector2(30, -14), new Vector2(230, 64), true);
            return row.transform;
        }

        private void SliderRow(Transform card, string label, int i, Func<float> get, Action<float> set)
        {
            Transform row = SettingRow(card, label, i);
            var num = MakeText("N", row, "", 24, TextAnchor.MiddleRight, InkTitle, new Vector2(770, -14), new Vector2(84, 64), true);
            Slider s = MakeSlider(row, new Vector2(280, -33), 470, v => { set(v); num.text = Mathf.RoundToInt(v * 100).ToString(); });
            _settingsRefresh.Add(() => { s.SetValueWithoutNotify(get()); num.text = Mathf.RoundToInt(get() * 100).ToString(); });
        }

        private Slider MakeSlider(Transform parent, Vector2 topLeft, float width, UnityEngine.Events.UnityAction<float> onChange)
        {
            var go = MakeRect("Slider", parent, new Vector2(0, 1), new Vector2(0, 1), topLeft, new Vector2(width, 26));
            MakeRoundedCard("Bg", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, CyclawPalette.Hex("#C9D5E5"), CyclawUISprites.Pill, false);
            var area = MakeRect("Area", go.transform, Vector2.zero, Vector2.one, new Vector2(16, 0), new Vector2(-16, 0));
            var fill = MakeRoundedCard("Fill", area.transform, Vector2.zero, Vector2.one, new Vector2(-16, 0), new Vector2(16, 0), RoadBlue, CyclawUISprites.Pill, false);
            var handle = MakeRoundedCard("Handle", area.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(48, 22), CardWhite, CyclawUISprites.CircleFill, true);
            handle.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
            var s = go.AddComponent<Slider>();
            s.fillRect = fill.GetComponent<RectTransform>();
            s.handleRect = handle.GetComponent<RectTransform>();
            s.targetGraphic = handle.GetComponent<Image>();
            s.onValueChanged.AddListener(onChange);
            return s;
        }

        private void ChoiceRow(Transform card, string label, int i, string[] options, Func<int> get, Action<int> set)
        {
            Transform row = SettingRow(card, label, i);
            float w = 570f / options.Length;
            var imgs = new List<(Image img, Text txt)>();
            void Paint(int on) { for (int k = 0; k < imgs.Count; k++) { imgs[k].img.color = k == on ? RoadBlue : CyclawPalette.Hex("#DAE3EF"); imgs[k].txt.color = k == on ? CardWhite : InkBody; } }
            for (int k = 0; k < options.Length; k++)
            {
                int c = k;
                var go = MakeRoundedCard("O_" + k, row, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(280 + k * w, 0), new Vector2(w - 10, 60), CardSoft, CyclawUISprites.RoundedSmall, false);
                var b = go.AddComponent<Button>();
                b.targetGraphic = go.GetComponent<Image>();
                go.AddComponent<CyclawUIButtonJuice>();
                b.onClick.AddListener(() => { set(c); Paint(c); CyclawAudio.Instance?.PlayClick(); });
                imgs.Add((go.GetComponent<Image>(), MakeCenteredText("T", go.transform, options[k], 22, InkTitle, true)));
            }
            _settingsRefresh.Add(() => Paint(get()));
        }

        // ------------------------------------------------------------------ pause
        private void BuildPauseScreen(Transform root)
        {
            _pausePanel = MakeFullContainer("PausePanel", root);
            _pausePanel.AddComponent<Image>().color = CyclawPalette.Hex("#071630", 0.66f);
            MakeText("PTit", _pausePanel.transform, "ちょっと一時停止", 60, TextAnchor.MiddleLeft, CardWhite, new Vector2(96, -150), new Vector2(900, 90), true, shadow: true);
            var hint = MakeText("PHint", _pausePanel.transform, "", 23, TextAnchor.MiddleLeft, CyclawPalette.Hex("#C5DAF7"), new Vector2(100, -240), new Vector2(900, 40), true);
            var menu = MakeMenu(_pausePanel.transform, new Vector2(92, -318), 480, new (string, string, string, Color, Action)[]
            {
                ("play", "走行にもどる", "Esc でも もどれます", CyclawPalette.Hex("#168A52"), () => CyclawGameManager.Instance.SetState(GameState.Playing)),
                ("retry", "はじめからやり直す", "スタート地点から もう一度", RoadBlue, () => CyclawGameManager.Instance.Restart()),
                ("keys", "あそびかた", "キー操作と、基本のルール", RoadBlue, () => SetHelpVisible(true)),
                ("gear", "設定", "音量・画面・画質", CyclawPalette.Hex("#51627D"), OpenSettings),
                ("home", "タイトルにもどる", "ここまでに集めたSPは のこります", RedPop, () => CyclawGameManager.Instance.ReturnToTitle()),
            }, hint);
            menu.blocked = () => AnyModal;
        }

        // ------------------------------------------------------------------ course select
        private void BuildStageSelectScreen(Transform root)
        {
            _stageSelectPanel = MakeFullContainer("StageSelectPanel", root);
            _stageSelectPanel.AddComponent<Image>().color = CyclawPalette.Hex("#071630", 0.80f);
            MakeText("HdrTitle", _stageSelectPanel.transform, "どこまで走る？", 52, TextAnchor.MiddleLeft, CardWhite, new Vector2(100, -54), new Vector2(800, 80), true, shadow: true);
            var sp = MakeRoundedCard("StageSp", _stageSelectPanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-100, -66), new Vector2(200, 54), GoldPop, CyclawUISprites.Pill, true);
            _stageSpBadge = MakeCenteredText("SpVal", sp.transform, "", 24, InkTitle, true);

            var rowGo = MakeRect("StageCardsRow", _stageSelectPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -8), new Vector2(1800, 640));
            var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 20; hlg.childControlWidth = hlg.childControlHeight = true; hlg.childForceExpandWidth = hlg.childForceExpandHeight = true;
            _stageCardsRow = rowGo.transform;
            MakeTactileButton("BtnBack", _stageSelectPanel.transform, "もどる", new Vector2(0, 0), new Vector2(0, 0), new Vector2(100, 48), new Vector2(200, 62), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 22, () => CloseStageSelect());
            _stageSelectPanel.SetActive(false);
        }

        private void RebuildStageCards()
        {
            _stageSpBadge.text = $"★ {CyclawSave.SafePoints} SP";
            foreach (Transform c in _stageCardsRow) Destroy(c.gameObject);
            string[] learn = { "左側通行と「止まれ」", "車の流れとスマホの誘惑", "夜道とライト", "ぜんぶ ＋ パトカー", "大通りと お店の入り方" };
            Button first = null;
            for (int i = 0; i < CyclawDatabase.Stages.Length; i++)
            {
                StageDef st = CyclawDatabase.Stages[i];
                bool open = i <= CyclawSave.HighestUnlockedStage;
                var card = new GameObject("StageCard_" + i);
                card.transform.SetParent(_stageCardsRow, false);
                var bg = card.AddComponent<Image>();
                bg.sprite = CyclawUISprites.RoundedCard; bg.type = Image.Type.Sliced; bg.color = open ? CardWhite : CyclawPalette.Hex("#C4CEDC");

                // Laid out for a 409 x 763 card, scaled to the width five cards leave
                var inner = MakeRect("Inner", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(409, 748));
                inner.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
                inner.transform.localScale = Vector3.one * 0.84f;
                Transform body = inner.transform;
                // Real view of the course
                var mask = MakeRoundedCard("PhotoMask", body, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(384, 252), Color.white, CyclawUISprites.RoundedSmall, false);
                mask.AddComponent<Mask>().showMaskGraphic = true;
                var photo = Picture("Photo", mask.transform, Art("stage_" + i), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(448, 252), open ? Color.white : new Color(0.34f, 0.38f, 0.46f));
                photo.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                var num = MakeRoundedCard("Num", body, new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -26), new Vector2(68, 68), st.isNightMode ? CyclawPalette.Hex("#2B3F86") : RoadBlue, CyclawUISprites.CircleFill, true);
                MakeCenteredText("N", num.transform, (i + 1).ToString(), 36, CardWhite, true);
                if (!open)
                    Picture("Lock", body, Art("ic_lock"), new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(96, 96), new Color(1, 1, 1, 0.92f));

                string rank = CyclawSave.GetRank(i);
                if (rank != "")
                {
                    var stamp = MakeRoundedCard("Rank", body, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -206), new Vector2(92, 92), rank == "S" ? GoldPop : rank == "A" ? RedPop : rank == "B" ? RoadBlue : CyclawPalette.Hex("#7C8AA0"), CyclawUISprites.CircleFill, true);
                    MakeCenteredText("R", stamp.transform, rank, 52, rank == "S" ? InkTitle : CardWhite, true);
                }

                MakeText("Dest", body, st.destinationJp, 28, TextAnchor.MiddleLeft, InkTitle, new Vector2(26, -284), new Vector2(360, 44), true);
                MakeText("Dist", body, $"{st.approxDistanceMeters:0} m", 24, TextAnchor.MiddleLeft, RoadBlueDark, new Vector2(26, -332), new Vector2(150, 36), true);
                MakeText("Time", body, $"制限 {(int)st.timeLimitSeconds / 60}:{(int)st.timeLimitSeconds % 60:00}", 22, TextAnchor.MiddleLeft, InkBody, new Vector2(160, -332), new Vector2(220, 36), true);

                var les = MakeRoundedCard("Lesson", body, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -386), new Vector2(360, 58), st.isNightMode ? CyclawPalette.Hex("#DDE3FA") : CyclawPalette.Hex("#E1EEFF"), CyclawUISprites.RoundedSmall, false);
                MakeCenteredText("L", les.transform, learn[i], 21, InkTitle, true);

                float best = CyclawSave.GetBestTime(i);
                MakeText("Rec", body, !open ? $"コース{i}をクリアすると走れる" : best > 0.1f ? $"ベスト  {best:0.0} 秒" + (CyclawSave.HasZeroViolationBadge(i) ? "\n違反ゼロ達成！" : "") : "まだ走っていない", 21, TextAnchor.MiddleCenter, CyclawSave.HasZeroViolationBadge(i) ? CyclawPalette.Hex("#168A52") : InkBody, new Vector2(24, -460), new Vector2(360, 76), true);

                int idx = i;
                var b = MakeTactileButton("Go", body, open ? "走る" : "ロック中", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(360, 78),
                    open ? GreenPop : CyclawPalette.Hex("#A9B5C6"), open ? CyclawPalette.Hex("#14854B") : CyclawPalette.Hex("#93A1B5"), open ? InkTitle : CardWhite, 28, () => CyclawGameManager.Instance.StartStage(idx));
                b.interactable = open;
                if (open) first = b;   // the newest unlocked course is preselected
            }
            Select(first);
        }
    }

    public class CyclawLogoFloat : MonoBehaviour
    {
        private Vector2 _p;
        private RectTransform _rt;
        private void Awake() { _rt = (RectTransform)transform; _p = _rt.anchoredPosition; }
        private void Update() => _rt.anchoredPosition = _p + new Vector2(0, Mathf.Sin(Time.unscaledTime * 1.3f) * 5f);
    }
}
