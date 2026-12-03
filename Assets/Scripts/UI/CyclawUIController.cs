using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Cyclaw
{
    /// <summary>
    /// Complete stylized Japanese UI & HUD for Cyclaw (サイクロー) built on CyclawPalette + NotoSansJP.
    /// Uses ScreenSpaceCamera canvas when assigned so screenshots & gameplay always render crisp UI.
    /// </summary>
    public class CyclawUIController : MonoBehaviour
    {
        public Font fontBold;
        public Font fontRegular;
        public Camera uiCamera;

        private Canvas _canvas;
        private GameObject _titlePanel;
        private GameObject _garagePanel;
        private GameObject _hudPanel;
        private GameObject _pausePanel;
        private GameObject _clearPanel;
        private GameObject _bustedPanel;

        // HUD dynamic fields
        private Text _hudStageName;
        private Text _hudDistText;
        private Image _hudProgressFill;
        private Text _hudSpText;
        private Text _hudTimerText;
        private Text _hudLightText;
        private Image _hudLightBadge;
        private Text _hudSpeedText;
        private Text _hudLaneText;
        private Image _hudLaneBadge;
        private Text _hudViolationCountText;
        private Image _hudViolationBarFill;
        private Transform _hudCardSlotRoot;

        // Popups
        private GameObject _violationPopup;
        private Image _violationCardBg;
        private Text _violationTitle;
        private Text _violationLaw;
        private Text _violationTsukkomi;
        private float _violationPopupTimer;

        private GameObject _safeToast;
        private Text _safeToastText;
        private float _safeToastTimer;

        private GameObject _phonePopup;

        // Dynamic container parents to rebuild cleanly on refresh
        private Transform _titleStageList;
        private Text _titleSpSummary;
        private Transform _garageCharList;
        private Transform _garageUpgradeList;
        private Text _garageSpText;
        private Text _clearDetailsText;
        private Text _clearUnlockBanner;
        private Text _bustedReasonText;
        private Text _bustedLogText;
        private string _pendingBustedReason = "";

        private Sprite _whiteSprite;

        private void Awake()
        {
            _whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));
            ResolveFonts();
            EnsureEventSystem();
            BuildCanvasAndPanels();
        }

        private void ResolveFonts()
        {
            if (fontBold == null)
                fontBold = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans JP", "Yu Gothic UI", "Meiryo UI", "Meiryo" }, 24);
            if (fontRegular == null)
                fontRegular = fontBold;
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
        }

        private void BuildCanvasAndPanels()
        {
            var canvasGo = new GameObject("CyclawCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();

            if (uiCamera != null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = uiCamera;
                _canvas.planeDistance = 0.6f;
            }
            else
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
            _canvas.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            BuildTitlePanel(canvasGo.transform);
            BuildGaragePanel(canvasGo.transform);
            BuildHudPanel(canvasGo.transform);
            BuildPausePanel(canvasGo.transform);
            BuildClearPanel(canvasGo.transform);
            BuildBustedPanel(canvasGo.transform);
        }

        private void BuildTitlePanel(Transform root)
        {
            _titlePanel = MakeFullPanel("TitlePanel", root, CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.72f));

            // Left Brand Header Card
            var hero = MakeBox("HeroCard", _titlePanel.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(64, -56), new Vector2(760, 260), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.92f));
            MakeBox("BrandStripe", hero.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(14, 0), CyclawPalette.BrandBlue);
            MakeText("LogoMain", hero.transform, "サイクロー  CYCLAW", 66, TextAnchor.MiddleLeft, CyclawPalette.TextLight, new Vector2(44, -22), new Vector2(680, 96), true);
            MakeText("LogoSub", hero.transform, "法律厳守自転車シミュレーター  ×  小金井シティ", 26, TextAnchor.MiddleLeft, CyclawPalette.AccentGold, new Vector2(46, -112), new Vector2(680, 44), true);
            MakeText("LogoDesc", hero.transform, "2026年4月「自転車青切符」対応！ルールを守って安全ポイント(SP)を稼ぎ、\n能力強化＆キャラクター解放で小金井の難コースを完全走破しよう！", 20, TextAnchor.UpperLeft, CyclawPalette.TextMuted, new Vector2(46, -162), new Vector2(690, 80), false);

            // Top-Right SP & Law Completion Badge
            var topRight = MakeBox("TopSummary", _titlePanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-64, -56), new Vector2(460, 108), CyclawPalette.WithAlpha(CyclawPalette.PanelCard, 0.95f));
            _titleSpSummary = MakeText("SpSummary", topRight.transform, "安全ポイント: 0 SP\n体験した交通ルール: 0/11", 22, TextAnchor.MiddleLeft, CyclawPalette.TextLight, new Vector2(24, -12), new Vector2(410, 84), true);

            // Stage Selection Row (4 progressive stages!)
            var stageBg = MakeBox("StagePanel", _titlePanel.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(64, 150), new Vector2(-128, 430), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.88f));
            MakeText("StageHeader", stageBg.transform, "コース選択（学校の近くから段階的にレベルアップ！）", 26, TextAnchor.MiddleLeft, CyclawPalette.BrandCream, new Vector2(28, -18), new Vector2(900, 46), true);

            var listGo = new GameObject("StageList");
            listGo.transform.SetParent(stageBg.transform, false);
            var rt = listGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(24, 24);
            rt.offsetMax = new Vector2(-24, -74);
            var hlg = listGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 20;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            _titleStageList = listGo.transform;

            // Bottom Action Bar (Garage / Start)
            var bottomBar = MakeBox("BottomBar", _titlePanel.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(64, 42), new Vector2(-128, 86), CyclawPalette.WithAlpha(CyclawPalette.PanelCard, 0.94f));
            MakeButton("BtnGarage", bottomBar.transform, "キャラ選択 & 能力強化ガレージ", new Vector2(24, -14), new Vector2(440, 58), CyclawPalette.AccentGold, CyclawPalette.InkDark, () => CyclawGameManager.Instance.OpenGarage());
            MakeButton("BtnQuickPlay", bottomBar.transform, "STAGE 1 をすぐ走る ▶", new Vector2(488, -14), new Vector2(360, 58), CyclawPalette.BrandBlue, CyclawPalette.TextLight, () => CyclawGameManager.Instance.StartStage(0));
            MakeText("ControlsQuick", bottomBar.transform, "操作: W漕ぐ / Sブレーキ / A・D曲がる / E左右確認 / Ctrl徐行 / Spaceベル / Shift降車 / Lライト", 18, TextAnchor.MiddleRight, CyclawPalette.TextMuted, new Vector2(860, -14), new Vector2(900, 58), false);
        }

        private void BuildGaragePanel(Transform root)
        {
            _garagePanel = MakeFullPanel("GaragePanel", root, CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.78f));

            var header = MakeBox("GarageHeader", _garagePanel.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(56, -40), new Vector2(-112, 86), CyclawPalette.PanelCard);
            MakeText("Title", header.transform, "サイクルガレージ：キャラ選択 ＆ インクリメンタル能力強化", 30, TextAnchor.MiddleLeft, CyclawPalette.TextLight, new Vector2(28, -16), new Vector2(980, 54), true);
            _garageSpText = MakeText("SpVal", header.transform, "所持 SP: 80", 28, TextAnchor.MiddleRight, CyclawPalette.AccentGold, new Vector2(1020, -16), new Vector2(360, 54), true);
            MakeButton("BtnBack", header.transform, "タイトルへ戻る", new Vector2(1420, -14), new Vector2(260, 58), CyclawPalette.BrandBlue, CyclawPalette.TextLight, () => CyclawGameManager.Instance.ReturnToTitle());

            // Left Column: Characters
            var leftCol = MakeAnchoredRect("CharCol", _garagePanel.transform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(56, 44), new Vector2(776, -152), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.92f));
            MakeText("CharHdr", leftCol.transform, "ライダー選択（3Dプレビュー反映）", 24, TextAnchor.MiddleLeft, CyclawPalette.BrandCream, new Vector2(24, -16), new Vector2(640, 42), true);
            var charList = new GameObject("CharList");
            charList.transform.SetParent(leftCol.transform, false);
            var crt = charList.AddComponent<RectTransform>();
            crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one;
            crt.offsetMin = new Vector2(20, 20); crt.offsetMax = new Vector2(-20, -68);
            var cvlg = charList.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 14; cvlg.childControlWidth = true; cvlg.childControlHeight = true; cvlg.childForceExpandHeight = true;
            _garageCharList = charList.transform;

            // Right Column: Incremental Upgrades
            var rightCol = MakeAnchoredRect("UpgradeCol", _garagePanel.transform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-836, 44), new Vector2(-56, -152), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.92f));
            MakeText("UpgHdr", rightCol.transform, "能力レベルアップ（脚力・ブレーキ・視野・片手運転・法令免許）", 24, TextAnchor.MiddleLeft, CyclawPalette.AccentGold, new Vector2(24, -16), new Vector2(730, 42), true);
            var upgList = new GameObject("UpgList");
            upgList.transform.SetParent(rightCol.transform, false);
            var urt = upgList.AddComponent<RectTransform>();
            urt.anchorMin = Vector2.zero; urt.anchorMax = Vector2.one;
            urt.offsetMin = new Vector2(20, 20); urt.offsetMax = new Vector2(-20, -68);
            var uvlg = upgList.AddComponent<VerticalLayoutGroup>();
            uvlg.spacing = 12; uvlg.childControlWidth = true; uvlg.childControlHeight = true; uvlg.childForceExpandHeight = true;
            _garageUpgradeList = upgList.transform;
        }

        private void BuildHudPanel(Transform root)
        {
            _hudPanel = MakeFullPanel("HudPanel", root, new Color(0, 0, 0, 0));

            // 1) Top-Left: GTA-Style Violation Card & Gauge Box
            var vBox = MakeBox("ViolationBox", _hudPanel.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -28), new Vector2(420, 148), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.88f));
            MakeText("VLbl", vBox.transform, "違反カード＆罰則ゲージ（青切符システム）", 17, TextAnchor.MiddleLeft, CyclawPalette.TextMuted, new Vector2(18, -10), new Vector2(380, 26), true);
            _hudViolationCountText = MakeText("VCnt", vBox.transform, "違反ポイント: 0 / 6 pt（模範ライダー）", 22, TextAnchor.MiddleLeft, CyclawPalette.SafeGreen, new Vector2(18, -38), new Vector2(385, 32), true);

            var barBg = MakeBox("VBarBg", vBox.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -76), new Vector2(384, 18), CyclawPalette.InkDark);
            var barFillGo = MakeBox("VBarFill", barBg.transform, new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero, CyclawPalette.BrandBlue);
            _hudViolationBarFill = barFillGo.GetComponent<Image>();
            _hudViolationBarFill.sprite = _whiteSprite;
            _hudViolationBarFill.type = Image.Type.Filled;
            _hudViolationBarFill.fillMethod = Image.FillMethod.Horizontal;
            _hudViolationBarFill.fillAmount = 0f;

            var cardRow = new GameObject("CardSlots");
            cardRow.transform.SetParent(vBox.transform, false);
            var crRt = cardRow.AddComponent<RectTransform>();
            crRt.anchorMin = new Vector2(0, 1); crRt.anchorMax = new Vector2(0, 1);
            crRt.pivot = new Vector2(0, 1);
            crRt.anchoredPosition = new Vector2(18, -102);
            crRt.sizeDelta = new Vector2(384, 34);
            var crHlg = cardRow.AddComponent<HorizontalLayoutGroup>();
            crHlg.spacing = 8; crHlg.childControlWidth = false; crHlg.childControlHeight = true;
            _hudCardSlotRoot = cardRow.transform;

            // 2) Top-Center: Destination Navigator
            var navBox = MakeBox("NavBox", _hudPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(560, 102), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.88f));
            _hudStageName = MakeText("NavStage", navBox.transform, "STAGE 1：ご近所デビュー", 21, TextAnchor.MiddleCenter, CyclawPalette.BrandCream, new Vector2(10, -8), new Vector2(540, 32), true);
            _hudDistText = MakeText("NavDist", navBox.transform, "目的地：丸源ラーメン小金井店   残り 320m", 22, TextAnchor.MiddleCenter, CyclawPalette.AccentGold, new Vector2(10, -40), new Vector2(540, 32), true);
            var pBg = MakeBox("ProgBg", navBox.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -76), new Vector2(512, 14), CyclawPalette.InkDark);
            var pFill = MakeBox("ProgFill", pBg.transform, new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero, CyclawPalette.SafeGreen);
            _hudProgressFill = pFill.GetComponent<Image>();
            _hudProgressFill.sprite = _whiteSprite;
            _hudProgressFill.type = Image.Type.Filled;
            _hudProgressFill.fillMethod = Image.FillMethod.Horizontal;
            _hudProgressFill.fillAmount = 0f;

            // 3) Top-Right: SP, Timer & Headlight Status
            var infoBox = MakeBox("InfoBox", _hudPanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-32, -28), new Vector2(360, 134), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.88f));
            _hudSpText = MakeText("HudSp", infoBox.transform, "安全ポイント: 80 SP", 22, TextAnchor.MiddleRight, CyclawPalette.AccentGold, new Vector2(16, -10), new Vector2(328, 34), true);
            _hudTimerText = MakeText("HudTime", infoBox.transform, "残り時間: 110秒", 20, TextAnchor.MiddleRight, CyclawPalette.TextLight, new Vector2(16, -46), new Vector2(328, 30), true);
            var lightPill = MakeBox("LightPill", infoBox.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -84), new Vector2(328, 38), CyclawPalette.PanelCard);
            _hudLightBadge = lightPill.GetComponent<Image>();
            _hudLightText = MakeText("LightTxt", lightPill.transform, "[L] ライト: OFF", 19, TextAnchor.MiddleCenter, CyclawPalette.TextLight, Vector2.zero, new Vector2(328, 38), true);

            // 4) Bottom-Left: Keybind Guide
            var keysBox = MakeBox("KeysBox", _hudPanel.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(32, 26), new Vector2(880, 62), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.84f));
            MakeText("KeysTxt", keysBox.transform, "[W]漕ぐ  [S]ブレーキ  [A/D]ハンドル  [E]左右確認  [Ctrl]徐行  [Space]ベル  [Shift]降車  [L]ライト  [Q]片手  [R]リトライ", 17, TextAnchor.MiddleLeft, CyclawPalette.TextLight, new Vector2(18, -6), new Vector2(850, 50), true);

            // 5) Bottom-Right: Speedometer + Lane Status Badge
            var speedBox = MakeBox("SpeedBox", _hudPanel.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-32, 26), new Vector2(350, 136), CyclawPalette.WithAlpha(CyclawPalette.PanelBg, 0.90f));
            _hudSpeedText = MakeText("SpeedVal", speedBox.transform, "0 km/h", 46, TextAnchor.MiddleRight, CyclawPalette.TextLight, new Vector2(18, -10), new Vector2(314, 66), true);
            var lanePill = MakeBox("LanePill", speedBox.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 14), new Vector2(-32, 42), CyclawPalette.SafeGreen);
            _hudLaneBadge = lanePill.GetComponent<Image>();
            _hudLaneText = MakeText("LaneTxt", lanePill.transform, "左側通行 OK", 20, TextAnchor.MiddleCenter, CyclawPalette.InkDark, Vector2.zero, new Vector2(318, 42), true);

            // 6) Center-Right: Law Comedy Violation Ticket Pop-In!
            _violationPopup = MakeBox("ViolationPopup", _hudPanel.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-36, 40), new Vector2(600, 224), CyclawPalette.BlueTicket);
            _violationCardBg = _violationPopup.GetComponent<Image>();
            var inner = MakeBox("TicketInner", _violationPopup.transform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-16, -16), CyclawPalette.PanelBg);
            _violationTitle = MakeText("VTitle", inner.transform, "【青切符】信号無視  +3pt", 23, TextAnchor.MiddleLeft, CyclawPalette.DangerRed, new Vector2(20, -14), new Vector2(544, 42), true);
            _violationLaw = MakeText("VLaw", inner.transform, "道路交通法 第7条（反則金目安：6,000円）", 18, TextAnchor.MiddleLeft, CyclawPalette.AccentGold, new Vector2(20, -64), new Vector2(544, 30), true);
            _violationTsukkomi = MakeText("VTsukkomi", inner.transform, "赤は止まれって幼稚園から習ったでしょ！", 20, TextAnchor.UpperLeft, CyclawPalette.TextLight, new Vector2(20, -104), new Vector2(544, 92), false);
            _violationPopup.SetActive(false);

            // 7) Safe Bonus / Hint Toast (Top Center Below Nav)
            _safeToast = MakeBox("SafeToast", _hudPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -142), new Vector2(680, 56), CyclawPalette.WithAlpha(CyclawPalette.SafeGreen, 0.94f));
            _safeToastText = MakeText("ToastTxt", _safeToast.transform, "+30 SP 安全確認 OK!", 22, TextAnchor.MiddleCenter, CyclawPalette.InkDark, Vector2.zero, new Vector2(660, 56), true);
            _safeToast.SetActive(false);

            // 8) Phone Distraction Temptation Popup (Stages 2–4)
            _phonePopup = MakeBox("PhonePopup", _hudPanel.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(36, -30), new Vector2(360, 175), CyclawPalette.PanelCard);
            MakeBox("PhoneTop", _phonePopup.transform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 36), CyclawPalette.CautionYellow);
            MakeText("PhoneHdr", _phonePopup.transform, "📱 ゼミLINEから新着通知！", 20, TextAnchor.MiddleCenter, CyclawPalette.InkDark, Vector2.zero, new Vector2(360, 36), true);
            MakeText("PhoneBody", _phonePopup.transform, "「今どこ？マック着いた？」\n※走行中に[F]で開くと『ながらスマホ』青切符！\n止まってから[F]か、無視して走ろう！", 17, TextAnchor.UpperLeft, CyclawPalette.TextLight, new Vector2(16, -46), new Vector2(328, 114), false);
            _phonePopup.SetActive(false);
        }

        private void BuildPausePanel(Transform root)
        {
            _pausePanel = MakeFullPanel("PausePanel", root, CyclawPalette.WithAlpha(CyclawPalette.InkDark, 0.78f));
            var card = MakeBox("PauseCard", _pausePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 360), CyclawPalette.PanelBg);
            MakeText("PTit", card.transform, "一時停止（PAUSE）", 38, TextAnchor.MiddleCenter, CyclawPalette.TextLight, new Vector2(0, -28), new Vector2(520, 56), true);
            MakeButton("PResume", card.transform, "走行を再開する (ESC)", new Vector2(80, -110), new Vector2(360, 58), CyclawPalette.SafeGreen, CyclawPalette.InkDark, () => CyclawGameManager.Instance.SetState(GameState.Playing));
            MakeButton("PRetry", card.transform, "コースをやり直す (R)", new Vector2(80, -184), new Vector2(360, 58), CyclawPalette.BrandBlue, CyclawPalette.TextLight, () => CyclawGameManager.Instance.StartStage(CyclawGameManager.Instance.CurrentStageIndex));
            MakeButton("PTitle", card.transform, "タイトルへ戻る", new Vector2(80, -258), new Vector2(360, 58), CyclawPalette.PanelCard, CyclawPalette.TextLight, () => CyclawGameManager.Instance.ReturnToTitle());
        }

        private void BuildClearPanel(Transform root)
        {
            _clearPanel = MakeFullPanel("ClearPanel", root, CyclawPalette.WithAlpha(CyclawPalette.InkDark, 0.78f));
            var card = MakeBox("ClearCard", _clearPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 520), CyclawPalette.PanelBg);
            MakeBox("TopAccent", card.transform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 12), CyclawPalette.SafeGreen);
            MakeText("CTit", card.transform, "コースクリア！安全運転お疲れさま！", 38, TextAnchor.MiddleCenter, CyclawPalette.SafeGreen, new Vector2(20, -28), new Vector2(740, 56), true);
            _clearDetailsText = MakeText("CDetails", card.transform, "", 24, TextAnchor.UpperCenter, CyclawPalette.TextLight, new Vector2(40, -104), new Vector2(700, 170), false);
            var unlockBox = MakeBox("UnlockBox", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -285), new Vector2(680, 74), CyclawPalette.PanelCard);
            _clearUnlockBanner = MakeText("CUnlock", unlockBox.transform, "", 22, TextAnchor.MiddleCenter, CyclawPalette.AccentGold, new Vector2(16, -6), new Vector2(648, 62), true);

            MakeButton("BtnGarage", card.transform, "ガレージで能力強化", new Vector2(48, -396), new Vector2(216, 66), CyclawPalette.AccentGold, CyclawPalette.InkDark, () => CyclawGameManager.Instance.OpenGarage());
            MakeButton("BtnNext", card.transform, "次のコースへ ▶", new Vector2(282, -396), new Vector2(216, 66), CyclawPalette.SafeGreen, CyclawPalette.InkDark, () =>
            {
                int next = Mathf.Min(CyclawGameManager.Instance.CurrentStageIndex + 1, CyclawDatabase.Stages.Length - 1);
                CyclawGameManager.Instance.StartStage(next);
            });
            MakeButton("BtnTitle", card.transform, "コース選択へ", new Vector2(516, -396), new Vector2(216, 66), CyclawPalette.BrandBlue, CyclawPalette.TextLight, () => CyclawGameManager.Instance.ReturnToTitle());
        }

        private void BuildBustedPanel(Transform root)
        {
            _bustedPanel = MakeFullPanel("BustedPanel", root, CyclawPalette.WithAlpha(CyclawPalette.InkDark, 0.84f));
            var card = MakeBox("BustedCard", _bustedPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 560), CyclawPalette.PanelBg);
            MakeBox("TopRed", card.transform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 14), CyclawPalette.DangerRed);
            MakeText("BTit", card.transform, "【検挙】青切符上限突破！交通安全講習行き！", 34, TextAnchor.MiddleCenter, CyclawPalette.DangerRed, new Vector2(20, -30), new Vector2(780, 54), true);
            _bustedReasonText = MakeText("BReason", card.transform, "", 22, TextAnchor.MiddleCenter, CyclawPalette.AccentGold, new Vector2(36, -90), new Vector2(748, 44), true);
            _bustedLogText = MakeText("BLog", card.transform, "", 20, TextAnchor.UpperLeft, CyclawPalette.TextLight, new Vector2(52, -150), new Vector2(716, 260), false);

            MakeButton("BRetry", card.transform, "すぐ再挑戦する (R)", new Vector2(60, -448), new Vector2(226, 66), CyclawPalette.BrandBlue, CyclawPalette.TextLight, () => CyclawGameManager.Instance.StartStage(CyclawGameManager.Instance.CurrentStageIndex));
            MakeButton("BGarage", card.transform, "ガレージで強化", new Vector2(302, -448), new Vector2(216, 66), CyclawPalette.AccentGold, CyclawPalette.InkDark, () => CyclawGameManager.Instance.OpenGarage());
            MakeButton("BTitle", card.transform, "タイトルへ", new Vector2(534, -448), new Vector2(226, 66), CyclawPalette.PanelCard, CyclawPalette.TextLight, () => CyclawGameManager.Instance.ReturnToTitle());
        }

        public void RefreshForState(GameState state)
        {
            _titlePanel.SetActive(state == GameState.Title);
            _garagePanel.SetActive(state == GameState.Garage);
            _hudPanel.SetActive(state == GameState.Playing || state == GameState.Paused);
            _pausePanel.SetActive(state == GameState.Paused);
            _clearPanel.SetActive(state == GameState.StageClear);
            _bustedPanel.SetActive(state == GameState.Busted);

            if (state == GameState.Title) RebuildTitleStageCards();
            else if (state == GameState.Garage) RebuildGarageLists();
            else if (state == GameState.StageClear) PopulateClearPanel();
            else if (state == GameState.Busted) PopulateBustedPanel();
        }

        private void RebuildTitleStageCards()
        {
            if (_titleSpSummary != null)
            {
                int seen = CyclawSave.GetLawsExperiencedCount();
                int total = System.Enum.GetValues(typeof(ViolationType)).Length;
                _titleSpSummary.text = $"所持安全ポイント: {CyclawSave.SafePoints} SP\n体験済み交通ルール: {seen} / {total}（{Mathf.RoundToInt(seen * 100f / total)}%）";
            }

            foreach (Transform c in _titleStageList) Destroy(c.gameObject);

            int maxUnlocked = CyclawSave.HighestUnlockedStage;
            for (int i = 0; i < CyclawDatabase.Stages.Length; i++)
            {
                StageDef st = CyclawDatabase.Stages[i];
                bool unlocked = (i <= maxUnlocked);
                bool zeroBadge = CyclawSave.HasZeroViolationBadge(i);
                float best = CyclawSave.GetBestTime(i);

                var card = new GameObject("StageCard_" + i);
                card.transform.SetParent(_titleStageList, false);
                var img = card.AddComponent<Image>();
                img.color = unlocked ? CyclawPalette.PanelCard : CyclawPalette.WithAlpha(CyclawPalette.InkDark, 0.85f);

                // Top color strip
                Color stripCol = st.isNightMode ? CyclawPalette.BrandBlue : (st.hasPolicePatrol ? CyclawPalette.DangerRed : CyclawPalette.SafeGreen);
                MakeBox("Strip", card.transform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 8), unlocked ? stripCol : CyclawPalette.TextMuted);

                MakeText("SName", card.transform, st.nameJp, 21, TextAnchor.UpperLeft, unlocked ? CyclawPalette.TextLight : CyclawPalette.TextMuted, new Vector2(18, -18), new Vector2(390, 34), true);
                MakeText("SSub", card.transform, st.subtitleJp, 16, TextAnchor.UpperLeft, CyclawPalette.AccentGold, new Vector2(18, -54), new Vector2(390, 28), true);
                MakeText("SDesc", card.transform, st.descriptionJp, 15, TextAnchor.UpperLeft, CyclawPalette.TextMuted, new Vector2(18, -88), new Vector2(390, 120), false);

                string meta = $"距離: 約{Mathf.RoundToInt(st.approxDistanceMeters)}m   報酬: {st.baseRewardSP}SP";
                if (best > 0.1f) meta += $"\nベスト: {best:0.0}秒" + (zeroBadge ? "  ★違反ゼロ達成" : "");
                else meta += st.isNightMode ? "\n【夜モード・無灯火注意】" : (st.hasPolicePatrol ? "\n【パトカー巡回あり】" : "\n初回クリアで新要素解放！");

                MakeText("SMeta", card.transform, meta, 16, TextAnchor.UpperLeft, zeroBadge ? CyclawPalette.SafeGreen : CyclawPalette.BrandCream, new Vector2(18, -214), new Vector2(390, 52), true);

                int capturedIdx = i;
                string btnLabel = unlocked ? "このコースを走る ▶" : "🔒 前ステージクリアで解放";
                Color btnBg = unlocked ? CyclawPalette.BrandBlue : CyclawPalette.InkDark;
                var btn = MakeButton("PlayBtn", card.transform, btnLabel, new Vector2(18, -278), new Vector2(360, 52), btnBg, CyclawPalette.TextLight, () =>
                {
                    if (unlocked) CyclawGameManager.Instance.StartStage(capturedIdx);
                });
                btn.interactable = unlocked;
            }
        }

        private void RebuildGarageLists()
        {
            if (_garageSpText != null) _garageSpText.text = $"所持安全ポイント: {CyclawSave.SafePoints} SP";

            foreach (Transform c in _garageCharList) Destroy(c.gameObject);
            foreach (var ch in CyclawDatabase.Characters)
            {
                bool unlocked = CyclawSave.IsCharacterUnlocked(ch.id);
                bool selected = CyclawSave.SelectedCharacterId == ch.id;

                var row = new GameObject("CharRow_" + ch.id);
                row.transform.SetParent(_garageCharList, false);
                var img = row.AddComponent<Image>();
                img.color = selected ? CyclawPalette.BrandBlueDark : CyclawPalette.PanelCard;

                MakeBox("Swatch", row.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(22, 92), ch.jacketColor);
                MakeText("CName", row.transform, $"{ch.nameJp}（{ch.roleJp}）", 22, TextAnchor.UpperLeft, CyclawPalette.TextLight, new Vector2(54, -14), new Vector2(400, 34), true);
                MakeText("CPerk", row.transform, ch.perkJp, 16, TextAnchor.UpperLeft, CyclawPalette.TextMuted, new Vector2(54, -52), new Vector2(420, 62), false);

                int cid = ch.id;
                string label = selected ? "選択中 ✓" : (unlocked ? "選択する" : $"解放 ({ch.unlockCostSP} SP)");
                Color bCol = selected ? CyclawPalette.SafeGreen : (unlocked ? CyclawPalette.BrandBlue : CyclawPalette.AccentGold);
                Color tCol = (selected || !unlocked) ? CyclawPalette.InkDark : CyclawPalette.TextLight;

                MakeButton("CBtn", row.transform, label, new Vector2(486, -34), new Vector2(176, 56), bCol, tCol, () =>
                {
                    if (unlocked)
                    {
                        CyclawSave.SelectedCharacterId = cid;
                        CyclawAudio.Instance?.PlaySafeChime();
                        CyclawGameManager.Instance.RefreshPlayerCharacterVisual();
                        RebuildGarageLists();
                    }
                    else if (CyclawSave.SafePoints >= ch.unlockCostSP)
                    {
                        CyclawSave.SafePoints -= ch.unlockCostSP;
                        CyclawSave.UnlockCharacter(cid);
                        CyclawSave.SelectedCharacterId = cid;
                        CyclawAudio.Instance?.PlayUpgrade();
                        CyclawGameManager.Instance.RefreshPlayerCharacterVisual();
                        RebuildGarageLists();
                    }
                });
            }

            foreach (Transform c in _garageUpgradeList) Destroy(c.gameObject);
            foreach (var upg in CyclawDatabase.Upgrades)
            {
                int lvl = CyclawSave.GetUpgradeLevel(upg.type);
                bool maxed = lvl >= upg.maxLevel;
                int cost = CyclawSave.GetUpgradeCost(upg);

                var row = new GameObject("UpgRow_" + upg.type);
                row.transform.SetParent(_garageUpgradeList, false);
                row.AddComponent<Image>().color = CyclawPalette.PanelCard;

                string pips = "";
                for (int p = 0; p < upg.maxLevel; p++) pips += (p < lvl ? "★" : "☆");

                MakeText("UName", row.transform, $"{upg.nameJp}   Lv.{lvl}/{upg.maxLevel}  {pips}", 21, TextAnchor.UpperLeft, CyclawPalette.TextLight, new Vector2(20, -12), new Vector2(510, 32), true);
                MakeText("UDesc", row.transform, upg.descJp, 16, TextAnchor.UpperLeft, CyclawPalette.TextMuted, new Vector2(20, -48), new Vector2(510, 54), false);

                UpgradeDef captured = upg;
                string btnLbl = maxed ? "MAX!" : $"強化 ({cost} SP)";
                bool canAfford = !maxed && CyclawSave.SafePoints >= cost;
                var btn = MakeButton("UBtn", row.transform, btnLbl, new Vector2(546, -24), new Vector2(176, 54),
                    maxed ? CyclawPalette.SafeGreen : (canAfford ? CyclawPalette.AccentGold : CyclawPalette.InkDark),
                    (maxed || canAfford) ? CyclawPalette.InkDark : CyclawPalette.TextMuted, () =>
                {
                    if (!maxed && CyclawSave.SafePoints >= cost)
                    {
                        CyclawSave.SafePoints -= cost;
                        CyclawSave.SetUpgradeLevel(captured.type, lvl + 1);
                        CyclawAudio.Instance?.PlayUpgrade();
                        RebuildGarageLists();
                    }
                });
                btn.interactable = canAfford;
            }
        }

        private void PopulateClearPanel()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;
            bool zero = gm.RunViolations.Count == 0;
            _clearDetailsText.text =
                $"コース：{gm.CurrentStage.nameJp}\n" +
                $"走破タイム：{gm.StageElapsed:0.0} 秒   ｜   違反回数：{gm.RunViolations.Count} 回\n" +
                (zero ? "★ 違反ゼロバッジ獲得！（ボーナス +100 SP）\n" : "") +
                $"今回獲得した安全ポイント：+{gm.RunSafePointsEarned} SP（累計 {CyclawSave.SafePoints} SP）";
            _clearUnlockBanner.text = gm.CurrentStage.unlockBannerJp;
        }

        public void SetBustedReason(string reason) => _pendingBustedReason = reason;

        private void PopulateBustedPanel()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;
            _bustedReasonText.text = _pendingBustedReason;
            string log = "【今回の違反ふりかえり（道交法チェック）】\n";
            int shown = 0;
            foreach (var rv in gm.RunViolations)
            {
                if (shown >= 5) break;
                log += $"・{rv.def.titleJp}（+{rv.def.points}pt / {rv.def.lawArticle}）— {rv.def.tsukkomiJp}\n";
                shown++;
            }
            log += $"\n※走行中に稼いだ安全ポイント（累計 {CyclawSave.SafePoints} SP）はそのまま残ります！ガレージで強化して再挑戦しよう！";
            _bustedLogText.text = log;
        }

        public void ShowViolationPopup(ViolationDef def)
        {
            if (_violationPopup == null) return;
            _violationPopup.SetActive(true);
            _violationPopupTimer = 4.2f;

            string tierTag = def.tier == CardTier.RedViolation ? "【赤切符級】" : (def.tier == CardTier.BlueTicket ? "【青切符】" : "【注意カード】");
            Color tierCol = def.tier == CardTier.RedViolation ? CyclawPalette.DangerRed : (def.tier == CardTier.BlueTicket ? CyclawPalette.BlueTicket : CyclawPalette.CautionYellow);

            _violationCardBg.color = tierCol;
            _violationTitle.color = tierCol;
            _violationTitle.text = $"{tierTag}{def.titleJp}  +{def.points}pt";
            _violationLaw.text = $"{def.lawArticle}（反則金目安：{def.fineYen:N0}円）";
            _violationTsukkomi.text = def.tsukkomiJp;

            RebuildViolationCardsHud();
        }

        public void ShowSafeBonusToast(string msg)
        {
            if (_safeToast == null) return;
            _safeToast.SetActive(true);
            _safeToastText.text = msg;
            _safeToastTimer = 2.6f;
        }

        public void SetPhonePopupVisible(bool visible)
        {
            if (_phonePopup != null) _phonePopup.SetActive(visible);
        }

        private void RebuildViolationCardsHud()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null || _hudCardSlotRoot == null) return;
            foreach (Transform c in _hudCardSlotRoot) Destroy(c.gameObject);

            int maxCards = Mathf.Min(gm.RunViolations.Count, 6);
            for (int i = Mathf.Max(0, gm.RunViolations.Count - maxCards); i < gm.RunViolations.Count; i++)
            {
                var rv = gm.RunViolations[i];
                var chip = new GameObject("Card_" + i);
                chip.transform.SetParent(_hudCardSlotRoot, false);
                var rt = chip.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(56, 32);
                var img = chip.AddComponent<Image>();
                img.color = rv.def.tier == CardTier.RedViolation ? CyclawPalette.DangerRed :
                           (rv.def.tier == CardTier.BlueTicket ? CyclawPalette.BlueTicket : CyclawPalette.CautionYellow);
                MakeText("CTxt", chip.transform, $"+{rv.def.points}", 18, TextAnchor.MiddleCenter, CyclawPalette.InkDark, Vector2.zero, new Vector2(56, 32), true);
            }
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;

            if (_violationPopupTimer > 0f)
            {
                _violationPopupTimer -= Time.unscaledDeltaTime;
                if (_violationPopupTimer <= 0f && _violationPopup != null)
                    _violationPopup.SetActive(false);
            }

            if (_safeToastTimer > 0f)
            {
                _safeToastTimer -= Time.unscaledDeltaTime;
                if (_safeToastTimer <= 0f && _safeToast != null)
                    _safeToast.SetActive(false);
            }

            if (gm.State == GameState.Playing && gm.player != null)
            {
                _hudStageName.text = gm.CurrentStage.nameJp;
                _hudDistText.text = $"目的地：{gm.CurrentStage.destinationJp}   残り {Mathf.RoundToInt(gm.DistanceToGoal)}m";
                _hudProgressFill.fillAmount = gm.Progress01;

                _hudSpText.text = $"安全ポイント: {CyclawSave.SafePoints} SP";
                float remTime = Mathf.Max(0f, gm.CurrentStage.timeLimitSeconds - gm.StageElapsed);
                _hudTimerText.text = $"残り時間: {Mathf.CeilToInt(remTime)} 秒";

                bool lightOn = gm.player.IsHeadlightOn;
                bool needsLight = gm.CurrentStage.isNightMode && !lightOn;
                _hudLightText.text = needsLight ? "⚠ [L] ライト OFF！すぐ点灯！" : (lightOn ? "💡 [L] ライト: ON" : "[L] ライト: OFF（昼間OK）");
                _hudLightBadge.color = needsLight ? CyclawPalette.DangerRed : (lightOn ? CyclawPalette.SafeGreen : CyclawPalette.PanelCard);

                _hudSpeedText.text = $"{Mathf.RoundToInt(gm.player.SpeedKmh)} km/h";
                _hudLaneText.text = gm.CurrentLaneStatusJp;
                _hudLaneBadge.color = (gm.IsWrongSideNow || (gm.IsSidewalkNow && gm.player.CurrentSpeed > 4.2f))
                    ? CyclawPalette.DangerRed
                    : (gm.player.IsCrawling || gm.player.IsDismounted ? CyclawPalette.CautionYellow : CyclawPalette.SafeGreen);

                float ratio = Mathf.Clamp01(gm.ViolationPoints / (float)Mathf.Max(1, gm.MaxViolationPoints));
                _hudViolationBarFill.fillAmount = ratio;
                _hudViolationBarFill.color = ratio >= 0.66f ? CyclawPalette.DangerRed : (ratio >= 0.33f ? CyclawPalette.BlueTicket : CyclawPalette.CautionYellow);
                string rankJp = gm.ViolationPoints == 0 ? "模範ライダー" : (ratio >= 0.66f ? "検挙寸前！" : "要注意");
                _hudViolationCountText.text = $"違反ポイント: {gm.ViolationPoints} / {gm.MaxViolationPoints} pt（{rankJp}）";
                _hudViolationCountText.color = gm.ViolationPoints == 0 ? CyclawPalette.SafeGreen : (ratio >= 0.66f ? CyclawPalette.DangerRed : CyclawPalette.CautionYellow);
            }
        }

        // --- UI Factory Helpers ---
        private GameObject MakeFullPanel(string name, Transform parent, Color bg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            if (bg.a > 0.001f) go.AddComponent<Image>().color = bg;
            return go;
        }

        private GameObject MakeBox(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x == anchorMax.x ? anchorMin.x : 0.5f, anchorMin.y == anchorMax.y ? anchorMin.y : 0.5f);

            if (anchorMin == anchorMax)
            {
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }
            else
            {
                rt.offsetMin = pos;
                rt.offsetMax = new Vector2(pos.x + size.x, pos.y + size.y);
                // Handle stretch anchors neatly when size <= 0
                if (anchorMin.x != anchorMax.x && anchorMin.y == anchorMax.y)
                {
                    rt.pivot = new Vector2(0.5f, anchorMin.y);
                    rt.offsetMin = new Vector2(pos.x, pos.y);
                    rt.offsetMax = new Vector2(pos.x + size.x, pos.y + size.y);
                    if (anchorMin.y > 0.5f)
                    {
                        rt.anchoredPosition = new Vector2(0, pos.y);
                        rt.sizeDelta = new Vector2(size.x, size.y);
                    }
                    else
                    {
                        rt.anchoredPosition = new Vector2(0, pos.y);
                        rt.sizeDelta = new Vector2(size.x, size.y);
                    }
                }
                else if (anchorMin.x == anchorMax.x && anchorMin.y != anchorMax.y)
                {
                    rt.pivot = new Vector2(anchorMin.x, 0.5f);
                    rt.anchoredPosition = new Vector2(pos.x, 0);
                    rt.sizeDelta = new Vector2(size.x, size.y);
                }
                else if (anchorMin.x != anchorMax.x && anchorMin.y != anchorMax.y)
                {
                    rt.offsetMin = pos;
                    rt.offsetMax = new Vector2(-pos.x, -pos.y);
                }
            }

            go.AddComponent<Image>().color = col;
            return go;
        }

        private GameObject MakeAnchoredRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            go.AddComponent<Image>().color = col;
            return go;
        }

        private Text MakeText(string name, Transform parent, string text, int fontSize, TextAnchor align, Color color, Vector2 topLeftPos, Vector2 size, bool bold)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;

            var t = go.AddComponent<Text>();
            t.font = bold ? fontBold : fontRegular;
            t.text = text;
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private Button MakeButton(string name, Transform parent, string label, Vector2 topLeftPos, Vector2 size, Color bgColor, Color textColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var lbl = MakeText("Label", go.transform, label, 20, TextAnchor.MiddleCenter, textColor, Vector2.zero, size, true);
            lbl.raycastTarget = false;
            return btn;
        }
    }
}
