using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>
    /// Redesigned Cyclaw UI/UX ("Nintendo x Japanese Road-Sign Pop"):
    /// - Clean, breathing Title screen with live 3D Koganei showcase & 3 tactile buttons
    /// - Dedicated scannable Stage Select (crisp white cards, icon pills, zero walls of text)
    /// - Open-center Garage (live 3D rider preview framed between compact white cards)
    /// - Minimalist In-Game HUD (75%+ open center viewport, Japanese highway nav sign,
    ///   circular speedometer dial, GTA traffic cards, live-lighting keycaps, bouncy ticket pop-in)
    /// - Visual How-to-Play keycap guide modal
    /// </summary>
    public class CyclawUIController : MonoBehaviour
    {
        public Font fontBold;
        public Font fontRegular;
        public Camera uiCamera;

        // UI Theme Tokens (high-contrast Japanese road-sign palette)
        private static readonly Color CardWhite = CyclawPalette.Hex("#FAF8F3");
        private static readonly Color CardSoft = CyclawPalette.Hex("#EEF3FA");
        private static readonly Color InkTitle = CyclawPalette.Hex("#132038");
        private static readonly Color InkBody = CyclawPalette.Hex("#475873");
        private static readonly Color RoadBlue = CyclawPalette.Hex("#1677E8");
        private static readonly Color RoadBlueDark = CyclawPalette.Hex("#0E54AB");
        private static readonly Color HudDark = CyclawPalette.Hex("#111B2E", 0.86f);
        private static readonly Color HudTrack = CyclawPalette.Hex("#26354F");
        private static readonly Color GoldPop = CyclawPalette.Hex("#FFB71B");
        private static readonly Color GreenPop = CyclawPalette.Hex("#1FB86A");
        private static readonly Color RedPop = CyclawPalette.Hex("#E63946");
        private static readonly Color AmberPop = CyclawPalette.Hex("#F5A623");
        private static readonly Color KeyIdle = CyclawPalette.Hex("#1A2740", 0.88f);
        private static readonly Color KeyActive = CyclawPalette.Hex("#1677E8");

        private Canvas _canvas;

        // Root screens
        private GameObject _titlePanel;
        private GameObject _stageSelectPanel;
        private GameObject _helpModal;
        private GameObject _garagePanel;
        private GameObject _hudPanel;
        private GameObject _pausePanel;
        private GameObject _clearPanel;
        private GameObject _bustedPanel;

        // Dynamic Title / Stage Select / Garage refs
        private Text _titleSpBadge;
        private Text _titleLawBadge;
        private Text _stageSpBadge;
        private Transform _stageCardsRow;
        private Text _garageSpText;
        private Transform _garageCharList;
        private Transform _garageUpgradeList;

        // HUD refs
        private Text _hudNavDest;
        private Text _hudNavDist;
        private Image _hudNavFill;
        private RectTransform _hudNavBikeDot;

        private Text _hudViolationPts;
        private Text _hudViolationRank;
        private Image _hudViolationFill;
        private Transform _hudCardSlotRoot;

        private Text _hudTimerText;
        private Text _hudSpText;
        private GameObject _hudLightPill;
        private Image _hudLightBg;
        private Text _hudLightText;

        private Image _hudSpeedRing;
        private Text _hudSpeedNum;
        private Image _hudLanePill;
        private Text _hudLaneText;

        // Live-highlighting keycaps on HUD
        private Image _keyCapE;
        private Image _keyCapCtrl;
        private Image _keyCapSpace;
        private Image _keyCapShift;
        private Image _keyCapL;

        // Bouncy Popups
        private GameObject _violationPopup;
        private CyclawUIPopAnim _violationPopAnim;
        private Image _violationTopBar;
        private Text _violationBadgeTxt;
        private Text _violationTitleTxt;
        private Text _violationFineTxt;
        private Text _violationTsukkomiTxt;
        private float _violationPopupTimer;

        private GameObject _aheadAlertPill;
        private Image _aheadAlertBg;
        private Text _aheadAlertText;

        private GameObject _safeToast;
        private CyclawUIPopAnim _safeToastPop;
        private Text _safeToastText;
        private float _safeToastTimer;

        private GameObject _phonePopup;
        private CyclawUIPopAnim _phonePopAnim;

        // End screens
        private Text _clearStatsText;
        private Text _clearUnlockText;
        private Text _bustedReasonText;
        private Text _bustedLogText;
        private string _pendingBustedReason = "";

        private void Awake()
        {
            CyclawUISprites.EnsureInitialized();
            ResolveFonts();
            EnsureEventSystem();
            BuildCanvasAndAllScreens();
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
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
        }

        private void BuildCanvasAndAllScreens()
        {
            var canvasGo = new GameObject("CyclawCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();

            if (uiCamera != null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = uiCamera;
                _canvas.planeDistance = 0.38f;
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

            BuildTitleScreen(canvasGo.transform);
            BuildStageSelectScreen(canvasGo.transform);
            BuildGarageScreen(canvasGo.transform);
            BuildHudScreen(canvasGo.transform);
            BuildPauseScreen(canvasGo.transform);
            BuildClearScreen(canvasGo.transform);
            BuildBustedScreen(canvasGo.transform);
            BuildHelpModal(canvasGo.transform);
        }

        // =========================================================================
        // 1. CLEAN, BREATHING TITLE SCREEN (Nintendo × Road-Sign Pop!)
        // =========================================================================
        private void BuildTitleScreen(Transform root)
        {
            _titlePanel = MakeFullContainer("TitlePanel", root);

            // Subtle smooth gradient left-side scrim (no hard seam — keeps 3D Koganei bright & open!)
            var leftGlow = MakeRect("LeftScrim", _titlePanel.transform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(880, 0));
            var lgImg = leftGlow.AddComponent<Image>();
            lgImg.sprite = CyclawUISprites.HorizontalFade;
            lgImg.color = CyclawPalette.Hex("#0D182B", 0.52f);

            // Top-Right floating compact status pills (SP + Law %)
            var spPill = MakeRoundedCard("SpPill", _titlePanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -42), new Vector2(210, 56), CardWhite, CyclawUISprites.Pill, true);
            _titleSpBadge = MakeCenteredText("SpTxt", spPill.transform, "★ 80 SP", 24, InkTitle, true);

            var lawPill = MakeRoundedCard("LawPill", _titlePanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-276, -42), new Vector2(240, 56), HudDark, CyclawUISprites.Pill, true);
            _titleLawBadge = MakeCenteredText("LawTxt", lawPill.transform, "ルール図鑑 0/11", 20, CardWhite, true);

            // Left Road-Sign Emblem Card
            var sign = MakeRoundedCard("RoadSignLogo", _titlePanel.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(88, -110), new Vector2(560, 236), RoadBlue, CyclawUISprites.RoundedCard, true);
            AddRoadSignOutline(sign.transform, CardWhite, 10f);

            var tagPill = MakeRoundedCard("TagPill", sign.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -32), new Vector2(180, 38), CardWhite, CyclawUISprites.Pill, false);
            MakeCenteredText("TagTxt", tagPill.transform, "CYCLAW", 20, RoadBlue, true);

            MakeText("MainJp", sign.transform, "サイクロー", 78, TextAnchor.MiddleLeft, CardWhite, new Vector2(36, -74), new Vector2(490, 96), true, shadow: true);
            MakeText("SubJp", sign.transform, "小金井・自転車ルール体験シミュレーター", 21, TextAnchor.MiddleLeft, CyclawPalette.Hex("#DCEBFF"), new Vector2(38, -172), new Vector2(490, 36), true);

            // 3 Large Tactile Menu Buttons (Zero friction!)
            MakeTactileButton("BtnPlay", _titlePanel.transform, "▶   コースを選んで走る", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(88, -410), new Vector2(460, 86), RoadBlue, RoadBlueDark, CardWhite, 28, () => OpenStageSelect());

            MakeTactileButton("BtnGarage", _titlePanel.transform, "★   ガレージ（キャラ＆強化）", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(88, -518), new Vector2(460, 76), GoldPop, CyclawPalette.Hex("#C78400"), InkTitle, 24, () => CyclawGameManager.Instance.OpenGarage());

            MakeTactileButton("BtnHelp", _titlePanel.transform, "？   操作・ルールガイド", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(88, -616), new Vector2(460, 68), CardWhite, CyclawPalette.Hex("#C7D2E0"), InkTitle, 22, () => SetHelpVisible(true));

            // Clean minimal footer pill
            var foot = MakeRoundedCard("FooterHint", _titlePanel.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(88, 52), new Vector2(460, 48), HudDark, CyclawUISprites.Pill, false);
            MakeCenteredText("FootTxt", foot.transform, "2026年 自転車青切符ルール対応", 18, CyclawPalette.Hex("#DCEBFF"), true);
        }

        // =========================================================================
        // 2. DEDICATED SCANNABLE STAGE SELECT SCREEN (Zero Walls of Text!)
        // =========================================================================
        private void BuildStageSelectScreen(Transform root)
        {
            _stageSelectPanel = MakeFullContainer("StageSelectPanel", root);
            _stageSelectPanel.AddComponent<Image>().color = CyclawPalette.Hex("#0E1A2E", 0.72f);

            // Top Header Bar
            var header = MakeRoundedCard("StageHeader", _stageSelectPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(1720, 88), CardWhite, CyclawUISprites.RoundedCard, true);
            MakeTactileButton("BtnBack", header.transform, "← 戻る", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(148, 56), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 20, () => CloseStageSelect());
            MakeText("HdrTitle", header.transform, "コース選択", 34, TextAnchor.MiddleLeft, InkTitle, new Vector2(194, -14), new Vector2(400, 60), true);
            MakeText("HdrSub", header.transform, "学校周辺からスタートし、クリアで新ギミック解放！", 20, TextAnchor.MiddleLeft, InkBody, new Vector2(400, -14), new Vector2(720, 60), false);

            var spBadge = MakeRoundedCard("StageSp", header.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(200, 52), GoldPop, CyclawUISprites.Pill, false);
            _stageSpBadge = MakeCenteredText("SpVal", spBadge.transform, "★ 80 SP", 22, InkTitle, true);

            // 4 Crisp Rounded White Stage Cards
            var rowGo = MakeRect("StageCardsRow", _stageSelectPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -28), new Vector2(1720, 660));
            var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 28;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            _stageCardsRow = rowGo.transform;

            _stageSelectPanel.SetActive(false);
        }

        // =========================================================================
        // 3. OPEN-CENTER GARAGE (Live 3D Bike & Rider Framed Clearly in the Middle!)
        // =========================================================================
        private void BuildGarageScreen(Transform root)
        {
            _garagePanel = MakeFullContainer("GaragePanel", root);

            // Top floating white pill header
            var header = MakeRoundedCard("GarageHdr", _garagePanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -36), new Vector2(1760, 82), CardWhite, CyclawUISprites.RoundedCard, true);
            MakeTactileButton("BtnBack", header.transform, "← タイトル", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(168, 52), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 20, () => CyclawGameManager.Instance.ReturnToTitle());
            MakeText("GTit", header.transform, "サイクルガレージ", 32, TextAnchor.MiddleLeft, InkTitle, new Vector2(210, -12), new Vector2(460, 58), true);
            MakeText("GHint", header.transform, "中央で3Dプレビュー確認", 19, TextAnchor.MiddleLeft, InkBody, new Vector2(540, -12), new Vector2(360, 58), false);

            var spChip = MakeRoundedCard("GSpChip", header.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(220, 52), GoldPop, CyclawUISprites.Pill, false);
            _garageSpText = MakeCenteredText("GSpTxt", spChip.transform, "★ 80 SP", 24, InkTitle, true);

            // Left Card: Character Select (Width 540px -> leaves huge open center for 3D bike!)
            var leftCard = MakeRoundedCard("CharCard", _garagePanel.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(56, -42), new Vector2(540, 840), CardWhite, CyclawUISprites.RoundedCard, true);
            var lTop = MakeRoundedCard("LTop", leftCard.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(504, 52), RoadBlue, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("LTxt", lTop.transform, "ライダー選択", 22, CardWhite, true);

            var cList = MakeRect("CharList", leftCard.transform, Vector2.zero, Vector2.one, new Vector2(20, 20), new Vector2(-20, -82));
            var cvlg = cList.AddComponent<VerticalLayoutGroup>();
            cvlg.spacing = 14; cvlg.childControlWidth = true; cvlg.childControlHeight = true; cvlg.childForceExpandHeight = true;
            _garageCharList = cList.transform;

            // Right Card: Incremental Upgrades (Width 580px)
            var rightCard = MakeRoundedCard("UpgCard", _garagePanel.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-56, -42), new Vector2(580, 840), CardWhite, CyclawUISprites.RoundedCard, true);
            var rTop = MakeRoundedCard("RTop", rightCard.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(544, 52), GoldPop, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("RTxt", rTop.transform, "能力レベルアップ", 22, InkTitle, true);

            var uList = MakeRect("UpgList", rightCard.transform, Vector2.zero, Vector2.one, new Vector2(20, 20), new Vector2(-20, -82));
            var uvlg = uList.AddComponent<VerticalLayoutGroup>();
            uvlg.spacing = 12; uvlg.childControlWidth = true; uvlg.childControlHeight = true; uvlg.childForceExpandHeight = true;
            _garageUpgradeList = uList.transform;
        }

        // =========================================================================
        // 4. MINIMALIST HIGH-CLARITY IN-GAME HUD (75%+ Open Center Viewport!)
        // =========================================================================
        private void BuildHudScreen(Transform root)
        {
            _hudPanel = MakeFullContainer("HudPanel", root);

            // --- TOP-LEFT: Compact GTA Traffic Card Gauge ---
            var vCard = MakeRoundedCard("ViolationHud", _hudPanel.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -32), new Vector2(340, 122), HudDark, CyclawUISprites.RoundedCard, true);
            _hudViolationPts = MakeText("VPts", vCard.transform, "違反 0 / 6", 24, TextAnchor.MiddleLeft, CardWhite, new Vector2(20, -12), new Vector2(170, 34), true);
            _hudViolationRank = MakeText("VRank", vCard.transform, "優良", 20, TextAnchor.MiddleRight, GreenPop, new Vector2(190, -12), new Vector2(130, 34), true);

            var vBarBg = MakeRoundedCard("VBarBg", vCard.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -52), new Vector2(300, 14), HudTrack, CyclawUISprites.Pill, false);
            vBarBg.AddComponent<Mask>().showMaskGraphic = true;
            var vBarFill = MakeRoundedCard("VBarFill", vBarBg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, GreenPop, CyclawUISprites.WhiteSolid, false);
            _hudViolationFill = vBarFill.GetComponent<Image>();
            _hudViolationFill.type = Image.Type.Filled;
            _hudViolationFill.fillMethod = Image.FillMethod.Horizontal;
            _hudViolationFill.fillAmount = 0f;

            var slotsGo = MakeRect("CardSlots", vCard.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -76), new Vector2(300, 32));
            var sRt = slotsGo.GetComponent<RectTransform>();
            sRt.pivot = new Vector2(0, 1);
            var sHlg = slotsGo.AddComponent<HorizontalLayoutGroup>();
            sHlg.spacing = 8; sHlg.childControlWidth = false; sHlg.childControlHeight = true; sHlg.childForceExpandWidth = false;
            _hudCardSlotRoot = slotsGo.transform;

            // --- TOP-CENTER: Authentic Japanese Blue Highway Sign Nav Pill ---
            var navSign = MakeRoundedCard("NavRoadSign", _hudPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -32), new Vector2(560, 92), RoadBlue, CyclawUISprites.RoundedCard, true);
            AddRoadSignOutline(navSign.transform, CardWhite, 5f);
            _hudNavDest = MakeText("NavDest", navSign.transform, "↑ まっすぐ  丸源ラーメン小金井店", 21, TextAnchor.MiddleLeft, CardWhite, new Vector2(22, -12), new Vector2(396, 34), true);
            _hudNavDist = MakeText("NavDist", navSign.transform, "320 m", 26, TextAnchor.MiddleRight, GoldPop, new Vector2(416, -10), new Vector2(122, 38), true);

            var nTrack = MakeRoundedCard("NavTrack", navSign.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(512, 12), RoadBlueDark, CyclawUISprites.Pill, false);
            var nMask = MakeRoundedCard("NavMask", nTrack.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, RoadBlueDark, CyclawUISprites.Pill, false);
            nMask.AddComponent<Mask>().showMaskGraphic = false;
            var nFill = MakeRoundedCard("NavFill", nMask.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, GoldPop, CyclawUISprites.WhiteSolid, false);
            _hudNavFill = nFill.GetComponent<Image>();
            _hudNavFill.type = Image.Type.Filled;
            _hudNavFill.fillMethod = Image.FillMethod.Horizontal;
            _hudNavFill.fillAmount = 0f;

            var bikeDot = MakeRoundedCard("BikeDot", nTrack.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(20, 20), CardWhite, CyclawUISprites.CircleFill, false);
            _hudNavBikeDot = bikeDot.GetComponent<RectTransform>();

            // --- TOP-RIGHT: Sleek Time & SP Pills + Smart Light Pill ---
            var timePill = MakeRoundedCard("TimePill", _hudPanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -32), new Vector2(174, 52), HudDark, CyclawUISprites.Pill, true);
            _hudTimerText = MakeCenteredText("TimeTxt", timePill.transform, "残り 1:50", 21, CardWhite, true);

            var spPill = MakeRoundedCard("SpHudPill", _hudPanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-222, -32), new Vector2(168, 52), GoldPop, CyclawUISprites.Pill, true);
            _hudSpText = MakeCenteredText("SpHudTxt", spPill.transform, "★ 80 SP", 22, InkTitle, true);

            _hudLightPill = MakeRoundedCard("LightHudPill", _hudPanel.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -96), new Vector2(236, 44), HudDark, CyclawUISprites.Pill, true);
            _hudLightBg = _hudLightPill.GetComponent<Image>();
            _hudLightText = MakeCenteredText("LightHudTxt", _hudLightPill.transform, "[L] ライト OFF", 18, CardWhite, true);

            // --- BOTTOM-RIGHT: Crisp Circular Speedometer Dial + Lane Sign Pill ---
            var dialBg = MakeRoundedCard("SpeedDial", _hudPanel.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-42, 86), new Vector2(154, 154), HudDark, CyclawUISprites.CircleFill, true);
            var ringTrack = MakeRoundedCard("RingTrack", dialBg.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(142, 142), HudTrack, CyclawUISprites.CircleRing, false);
            var ringFill = MakeRoundedCard("RingFill", dialBg.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(142, 142), RoadBlue, CyclawUISprites.CircleRing, false);
            _hudSpeedRing = ringFill.GetComponent<Image>();
            _hudSpeedRing.type = Image.Type.Filled;
            _hudSpeedRing.fillMethod = Image.FillMethod.Radial360;
            _hudSpeedRing.fillOrigin = (int)Image.Origin360.Bottom;
            _hudSpeedRing.fillClockwise = true;
            _hudSpeedRing.fillAmount = 0f;

            _hudSpeedNum = MakeText("SpdNum", dialBg.transform, "0", 52, TextAnchor.MiddleCenter, CardWhite, new Vector2(0, -28), new Vector2(154, 68), true);
            MakeText("SpdUnit", dialBg.transform, "km/h", 17, TextAnchor.MiddleCenter, CyclawPalette.Hex("#A8BEDB"), new Vector2(0, -94), new Vector2(154, 28), true);

            var laneChip = MakeRoundedCard("LaneChip", _hudPanel.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-36, 30), new Vector2(210, 44), GreenPop, CyclawUISprites.Pill, true);
            _hudLanePill = laneChip.GetComponent<Image>();
            _hudLaneText = MakeCenteredText("LaneTxt", laneChip.transform, "左側 OK", 19, InkTitle, true);

            // --- BOTTOM-LEFT: Compact Live-Highlighting Physical Keycap Strip ---
            var keyRow = MakeRect("KeyCapStrip", _hudPanel.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(36, 30), new Vector2(680, 48));
            keyRow.GetComponent<RectTransform>().pivot = new Vector2(0, 0);
            var kHlg = keyRow.AddComponent<HorizontalLayoutGroup>();
            kHlg.spacing = 10; kHlg.childControlWidth = false; kHlg.childControlHeight = true;

            _keyCapE = MakeHudKeyCap(keyRow.transform, "E", "左右確認", 124);
            _keyCapCtrl = MakeHudKeyCap(keyRow.transform, "Ctrl", "徐行", 108);
            _keyCapSpace = MakeHudKeyCap(keyRow.transform, "Space", "ベル", 122);
            _keyCapShift = MakeHudKeyCap(keyRow.transform, "Shift", "降車", 112);
            _keyCapL = MakeHudKeyCap(keyRow.transform, "L", "ライト", 104);

            // --- CENTER-RIGHT: Bouncy Japanese Blue/Red Ticket Pop-In! ---
            _violationPopup = MakeRoundedCard("TicketPopup", _hudPanel.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-36, 36), new Vector2(460, 210), CardWhite, CyclawUISprites.RoundedCard, true);
            _violationPopAnim = _violationPopup.AddComponent<CyclawUIPopAnim>();

            var topBand = MakeRoundedCard("TopBand", _violationPopup.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(440, 46), RoadBlue, CyclawUISprites.RoundedSmall, false);
            _violationTopBar = topBand.GetComponent<Image>();
            _violationBadgeTxt = MakeText("BadgeTxt", topBand.transform, "青切符  +2pt", 20, TextAnchor.MiddleLeft, CardWhite, new Vector2(16, -4), new Vector2(220, 38), true);
            _violationFineTxt = MakeText("FineTxt", topBand.transform, "反則金目安 ¥5,000", 16, TextAnchor.MiddleRight, CardWhite, new Vector2(210, -4), new Vector2(214, 38), true);

            _violationTitleTxt = MakeText("VTitle", _violationPopup.transform, "信号無視", 28, TextAnchor.MiddleLeft, InkTitle, new Vector2(22, -66), new Vector2(416, 42), true);
            _violationTsukkomiTxt = MakeText("VTsukkomi", _violationPopup.transform, "赤は止まれ！青まで待とう！", 19, TextAnchor.UpperLeft, InkBody, new Vector2(22, -114), new Vector2(416, 82), false);
            _violationPopup.SetActive(false);

            // --- LIVE AHEAD-ALERT BANNER (Shows upcoming Red Lights, Stop Signs, Pedestrians, & Warnings!) ---
            _aheadAlertPill = MakeRoundedCard("AheadAlertPill", _hudPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -138), new Vector2(680, 54), RedPop, CyclawUISprites.Pill, true);
            _aheadAlertBg = _aheadAlertPill.GetComponent<Image>();
            _aheadAlertText = MakeCenteredText("AheadTxt", _aheadAlertPill.transform, "● 前方 赤信号（あと 28m）— [S] ストップ！", 21, CardWhite, true);
            _aheadAlertPill.SetActive(false);

            // --- SAFE ACTION BOUNCY PILL TOAST ---
            _safeToast = MakeRoundedCard("SafeToast", _hudPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -204), new Vector2(540, 48), GreenPop, CyclawUISprites.Pill, true);
            _safeToastPop = _safeToast.AddComponent<CyclawUIPopAnim>();
            _safeToastText = MakeCenteredText("SafeTxt", _safeToast.transform, "+30 SP  安全確認 OK!", 20, InkTitle, true);
            _safeToast.SetActive(false);

            // --- PHONE TEMPTATION POPUP (Stages 2–4) ---
            _phonePopup = MakeRoundedCard("PhonePopup", _hudPanel.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(36, -10), new Vector2(340, 162), CardWhite, CyclawUISprites.RoundedCard, true);
            _phonePopAnim = _phonePopup.AddComponent<CyclawUIPopAnim>();
            var pBar = MakeRoundedCard("PBar", _phonePopup.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(320, 38), AmberPop, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("PHdr", pBar.transform, "スマホ新着通知！", 18, InkTitle, true);
            MakeText("PBody", _phonePopup.transform, "「今どこ？マック着いた？」\n止まって [F] で安全確認\n走行中に開くと『ながらスマホ』！", 17, TextAnchor.UpperLeft, InkBody, new Vector2(20, -56), new Vector2(300, 96), false);
            _phonePopup.SetActive(false);
        }

        // =========================================================================
        // 5. PAUSE / STAGE CLEAR / BUSTED / HOW-TO-PLAY MODALS
        // =========================================================================
        private void BuildPauseScreen(Transform root)
        {
            _pausePanel = MakeFullContainer("PausePanel", root);
            _pausePanel.AddComponent<Image>().color = CyclawPalette.Hex("#0D182B", 0.68f);

            var card = MakeRoundedCard("PauseCard", _pausePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480, 400), CardWhite, CyclawUISprites.RoundedCard, true);
            MakeText("PTit", card.transform, "一時停止", 36, TextAnchor.MiddleCenter, InkTitle, new Vector2(0, -28), new Vector2(480, 52), true);

            MakeTactileButton("PResume", card.transform, "▶  走行を再開 (ESC)", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -108), new Vector2(360, 66), GreenPop, CyclawPalette.Hex("#14854B"), InkTitle, 22, () => CyclawGameManager.Instance.SetState(GameState.Playing));
            MakeTactileButton("PRetry", card.transform, "↻  やり直す (R)", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(360, 62), RoadBlue, RoadBlueDark, CardWhite, 21, () => CyclawGameManager.Instance.StartStage(CyclawGameManager.Instance.CurrentStageIndex));
            MakeTactileButton("PHelp", card.transform, "？  操作ガイド", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -264), new Vector2(174, 54), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 18, () => SetHelpVisible(true));
            MakeTactileButton("PTitle", card.transform, "タイトルへ", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(94, -264), new Vector2(174, 54), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 18, () => CyclawGameManager.Instance.ReturnToTitle());

            // Align PHelp left next to PTitle
            card.transform.Find("PHelp").GetComponent<RectTransform>().anchoredPosition = new Vector2(-94, -264);
        }

        private void BuildClearScreen(Transform root)
        {
            _clearPanel = MakeFullContainer("ClearPanel", root);
            _clearPanel.AddComponent<Image>().color = CyclawPalette.Hex("#0D182B", 0.72f);

            var card = MakeRoundedCard("ClearCard", _clearPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740, 500), CardWhite, CyclawUISprites.RoundedCard, true);
            var banner = MakeRoundedCard("ClearTop", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(704, 72), GreenPop, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("CTit", banner.transform, "コースクリア！安全運転ナイス！", 32, InkTitle, true);

            _clearStatsText = MakeText("CStats", card.transform, "", 24, TextAnchor.UpperCenter, InkTitle, new Vector2(36, -116), new Vector2(668, 160), true);

            var unl = MakeRoundedCard("UnlockPill", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -286), new Vector2(660, 74), CardSoft, CyclawUISprites.RoundedSmall, false);
            _clearUnlockText = MakeCenteredText("CUnlock", unl.transform, "", 20, RoadBlue, true);

            MakeTactileButton("BtnNext", card.transform, "次のコースへ ▶", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(226, 36), new Vector2(216, 68), RoadBlue, RoadBlueDark, CardWhite, 21, () =>
            {
                int next = Mathf.Min(CyclawGameManager.Instance.CurrentStageIndex + 1, CyclawDatabase.Stages.Length - 1);
                CyclawGameManager.Instance.StartStage(next);
            });
            MakeTactileButton("BtnGarage", card.transform, "★ ガレージで強化", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(216, 68), GoldPop, CyclawPalette.Hex("#C78400"), InkTitle, 20, () => CyclawGameManager.Instance.OpenGarage());
            MakeTactileButton("BtnBack", card.transform, "コース一覧", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-226, 36), new Vector2(216, 68), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 20, () =>
            {
                CyclawGameManager.Instance.ReturnToTitle();
                OpenStageSelect();
            });
        }

        private void BuildBustedScreen(Transform root)
        {
            _bustedPanel = MakeFullContainer("BustedPanel", root);
            _bustedPanel.AddComponent<Image>().color = CyclawPalette.Hex("#1A0B12", 0.78f);

            var card = MakeRoundedCard("BustedCard", _bustedPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 540), CardWhite, CyclawUISprites.RoundedCard, true);
            var top = MakeRoundedCard("BTop", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(744, 72), RedPop, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("BTit", top.transform, "検挙！交通安全講習行き！", 32, CardWhite, true);

            _bustedReasonText = MakeText("BReason", card.transform, "", 21, TextAnchor.MiddleCenter, RedPop, new Vector2(36, -104), new Vector2(708, 38), true);
            _bustedLogText = MakeText("BLog", card.transform, "", 19, TextAnchor.UpperLeft, InkBody, new Vector2(44, -156), new Vector2(692, 240), false);

            MakeTactileButton("BRetry", card.transform, "↻ すぐ再挑戦 (R)", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-232, 34), new Vector2(220, 68), RoadBlue, RoadBlueDark, CardWhite, 21, () => CyclawGameManager.Instance.StartStage(CyclawGameManager.Instance.CurrentStageIndex));
            MakeTactileButton("BGarage", card.transform, "★ ガレージで強化", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(220, 68), GoldPop, CyclawPalette.Hex("#C78400"), InkTitle, 20, () => CyclawGameManager.Instance.OpenGarage());
            MakeTactileButton("BTitle", card.transform, "タイトルへ", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(232, 34), new Vector2(220, 68), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 20, () => CyclawGameManager.Instance.ReturnToTitle());
        }

        private void BuildHelpModal(Transform root)
        {
            _helpModal = MakeFullContainer("HelpModal", root);
            _helpModal.AddComponent<Image>().color = CyclawPalette.Hex("#0D182B", 0.76f);

            var card = MakeRoundedCard("HelpCard", _helpModal.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 620), CardWhite, CyclawUISprites.RoundedCard, true);
            var hdr = MakeRoundedCard("HelpHdr", card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(844, 64), RoadBlue, CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("HTit", hdr.transform, "操作 ＆ 交通ルールガイド", 28, CardWhite, true);

            string[,] rows =
            {
                { "W / S / A / D", "こぐ・ブレーキ・曲がる（基本は車道の『左側』を走行！）" },
                { "E", "左右確認 — 『止まれ』標識では停止＋Eキーで安全ボーナス！" },
                { "Ctrl", "徐行運転 — 歩道や歩行者のそばはスピードを落とそう" },
                { "Space", "ベル — 飛び出し猫に有効（※連打しすぎると違反！）" },
                { "Shift", "降車・押し歩き — 横断歩道や人混みは降りて歩けば安全" },
                { "L", "ライト点灯 — 夜ステージ(STAGE 3)は点灯必須！" },
                { "Q / F", "Q: 片手運転スキル（ガレージ解放） ／ F: 停止中のスマホ確認" }
            };

            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float y = -104f - i * 60f;
                var rowBg = MakeRoundedCard("Row_" + i, card.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(820, 50), CardSoft, CyclawUISprites.RoundedSmall, false);
                var keyPill = MakeRoundedCard("K_" + i, rowBg.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(180, 36), RoadBlue, CyclawUISprites.Pill, false);
                MakeCenteredText("KT_" + i, keyPill.transform, rows[i, 0], 18, CardWhite, true);
                MakeText("Desc_" + i, rowBg.transform, rows[i, 1], 19, TextAnchor.MiddleLeft, InkTitle, new Vector2(206, -4), new Vector2(600, 42), false);
            }

            MakeTactileButton("BtnCloseHelp", card.transform, "わかった！とじる", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(280, 60), GreenPop, CyclawPalette.Hex("#14854B"), InkTitle, 22, () => SetHelpVisible(false));
            _helpModal.SetActive(false);
        }

        // =========================================================================
        // STATE & SCREEN FLOW
        // =========================================================================
        public void OpenStageSelect()
        {
            if (_titlePanel != null) _titlePanel.SetActive(false);
            if (_stageSelectPanel != null)
            {
                RebuildStageCards();
                _stageSelectPanel.SetActive(true);
            }
        }

        public void CloseStageSelect()
        {
            if (_stageSelectPanel != null) _stageSelectPanel.SetActive(false);
            if (_titlePanel != null)
            {
                RefreshTitleBadges();
                _titlePanel.SetActive(true);
            }
        }

        public void SetHelpVisible(bool visible)
        {
            if (_helpModal != null) _helpModal.SetActive(visible);
        }

        public void RefreshForState(GameState state)
        {
            _titlePanel.SetActive(state == GameState.Title);
            _stageSelectPanel.SetActive(false);
            _helpModal.SetActive(false);
            _garagePanel.SetActive(state == GameState.Garage);
            _hudPanel.SetActive(state == GameState.Playing || state == GameState.Paused);
            _pausePanel.SetActive(state == GameState.Paused);
            _clearPanel.SetActive(state == GameState.StageClear);
            _bustedPanel.SetActive(state == GameState.Busted);

            if (state == GameState.Title) RefreshTitleBadges();
            else if (state == GameState.Garage) RebuildGarageLists();
            else if (state == GameState.StageClear) PopulateClearPanel();
            else if (state == GameState.Busted) PopulateBustedPanel();
            else if (state == GameState.Playing) RebuildViolationCardsHud();
        }

        private void RefreshTitleBadges()
        {
            if (_titleSpBadge != null) _titleSpBadge.text = $"★ {CyclawSave.SafePoints} SP";
            if (_titleLawBadge != null)
            {
                int seen = CyclawSave.GetLawsExperiencedCount();
                int total = System.Enum.GetValues(typeof(ViolationType)).Length;
                _titleLawBadge.text = $"ルール図鑑 {seen}/{total}";
            }
        }

        private void RebuildStageCards()
        {
            if (_stageSpBadge != null) _stageSpBadge.text = $"★ {CyclawSave.SafePoints} SP";
            foreach (Transform c in _stageCardsRow) Destroy(c.gameObject);

            int maxUnlocked = CyclawSave.HighestUnlockedStage;
            for (int i = 0; i < CyclawDatabase.Stages.Length; i++)
            {
                StageDef st = CyclawDatabase.Stages[i];
                bool unlocked = (i <= maxUnlocked);
                bool zeroBadge = CyclawSave.HasZeroViolationBadge(i);
                float best = CyclawSave.GetBestTime(i);

                var cardGo = new GameObject("StageCard_" + i);
                cardGo.transform.SetParent(_stageCardsRow, false);
                var img = cardGo.AddComponent<Image>();
                img.sprite = CyclawUISprites.RoundedCard;
                img.type = Image.Type.Sliced;
                img.color = unlocked ? CardWhite : CyclawPalette.Hex("#DCE2EC", 0.88f);

                // Bold Road-Sign Header Strip
                Color headerCol = !unlocked ? CyclawPalette.Hex("#8897AD") :
                    (st.isNightMode ? CyclawPalette.Hex("#20345E") : (st.hasPolicePatrol ? RedPop : RoadBlue));
                var topBand = MakeRoundedCard("TopBand", cardGo.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(380, 96), headerCol, CyclawUISprites.RoundedSmall, false);
                MakeText("Num", topBand.transform, $"STAGE {i + 1}", 18, TextAnchor.MiddleLeft, CyclawPalette.Hex("#DCEBFF"), new Vector2(18, -10), new Vector2(180, 26), true);
                string modeTag = st.isNightMode ? "★ 夜モード" : (st.hasPolicePatrol ? "● 巡回あり" : "☀ 昼間");
                MakeText("Mode", topBand.transform, modeTag, 17, TextAnchor.MiddleRight, GoldPop, new Vector2(190, -10), new Vector2(172, 26), true);
                MakeText("Dest", topBand.transform, st.destinationJp, 26, TextAnchor.MiddleLeft, CardWhite, new Vector2(18, -42), new Vector2(344, 42), true);

                // Clean Visual Icon Chips (instead of long paragraphs!)
                MakeInfoChip(cardGo.transform, $"距離   約 {Mathf.RoundToInt(st.approxDistanceMeters)} m", new Vector2(20, -134), CardSoft, InkTitle);
                MakeInfoChip(cardGo.transform, $"報酬   +{st.baseRewardSP} SP", new Vector2(20, -196), CyclawPalette.Hex("#FFF4D4"), InkTitle);

                string gimmick = i == 0 ? "基本：一時停止 ＆ 飛び出し猫" :
                                 i == 1 ? "新要素：複雑交差点 ＆ スマホ通知" :
                                 i == 2 ? "新要素：夜間走行（ライト必須！）" :
                                          "最終試験：全ルール ＆ パトカー";
                MakeInfoChip(cardGo.transform, gimmick, new Vector2(20, -258), CyclawPalette.Hex("#E4F0FF"), RoadBlueDark);

                // Record / Badge area
                string recordTxt = best > 0.1f
                    ? $"ベスト {best:0.0}秒" + (zeroBadge ? "   ★違反ゼロ" : "")
                    : (unlocked ? "まだ未走破！挑戦しよう" : $"STAGE {i} クリアで解放");
                MakeText("Rec", cardGo.transform, recordTxt, 19, TextAnchor.MiddleCenter, zeroBadge ? GreenPop : InkBody, new Vector2(20, -340), new Vector2(368, 44), true);

                int idx = i;
                var btn = MakeTactileButton("GoBtn", cardGo.transform, unlocked ? "▶  このコースを走る" : "未解放",
                    new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(350, 70),
                    unlocked ? GreenPop : CyclawPalette.Hex("#B8C3D4"),
                    unlocked ? CyclawPalette.Hex("#14854B") : CyclawPalette.Hex("#97A4B8"),
                    unlocked ? InkTitle : CardWhite, 22, () =>
                {
                    if (unlocked) CyclawGameManager.Instance.StartStage(idx);
                });
                btn.interactable = unlocked;
            }
        }

        private void MakeInfoChip(Transform parent, string text, Vector2 topLeft, Color bg, Color fg)
        {
            var chip = MakeRoundedCard("Chip", parent, new Vector2(0, 1), new Vector2(0, 1), topLeft, new Vector2(368, 48), bg, CyclawUISprites.RoundedSmall, false);
            MakeText("Txt", chip.transform, text, 19, TextAnchor.MiddleLeft, fg, new Vector2(18, -4), new Vector2(334, 40), true);
        }

        private void RebuildGarageLists()
        {
            if (_garageSpText != null) _garageSpText.text = $"★ {CyclawSave.SafePoints} SP";

            foreach (Transform c in _garageCharList) Destroy(c.gameObject);
            foreach (var ch in CyclawDatabase.Characters)
            {
                bool unlocked = CyclawSave.IsCharacterUnlocked(ch.id);
                bool selected = CyclawSave.SelectedCharacterId == ch.id;

                var row = new GameObject("CharRow_" + ch.id);
                row.transform.SetParent(_garageCharList, false);
                var img = row.AddComponent<Image>();
                img.sprite = CyclawUISprites.RoundedSmall;
                img.type = Image.Type.Sliced;
                img.color = selected ? CyclawPalette.Hex("#DCEBFF") : CardSoft;

                // Circular Avatar Badge
                var av = MakeRoundedCard("Avatar", row.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(66, 66), ch.jacketColor, CyclawUISprites.CircleFill, false);
                MakeCenteredText("AvInitial", av.transform, ch.nameJp.Substring(0, 1), 28, CardWhite, true);

                MakeText("CName", row.transform, ch.nameJp, 23, TextAnchor.MiddleLeft, InkTitle, new Vector2(96, -18), new Vector2(220, 34), true);
                string shortPerk = ch.id == 0 ? "バランス型" : (ch.id == 1 ? "違反耐性+1・ブレーキ強化" : (ch.id == 2 ? "最高速 +18%！" : "SP+35%・片手運転達人"));
                MakeText("CPerk", row.transform, shortPerk, 17, TextAnchor.MiddleLeft, InkBody, new Vector2(96, -54), new Vector2(240, 30), false);

                int cid = ch.id;
                string lbl = selected ? "選択中 ✓" : (unlocked ? "選ぶ" : $"{ch.unlockCostSP} SP");
                Color bg = selected ? GreenPop : (unlocked ? RoadBlue : GoldPop);
                Color lip = selected ? CyclawPalette.Hex("#14854B") : (unlocked ? RoadBlueDark : CyclawPalette.Hex("#C78400"));
                Color fg = (selected || !unlocked) ? InkTitle : CardWhite;

                MakeTactileButton("CBtn", row.transform, lbl, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(128, 52), bg, lip, fg, 19, () =>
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
                bool canAfford = !maxed && CyclawSave.SafePoints >= cost;

                var row = new GameObject("UpgRow_" + upg.type);
                row.transform.SetParent(_garageUpgradeList, false);
                var img = row.AddComponent<Image>();
                img.sprite = CyclawUISprites.RoundedSmall;
                img.type = Image.Type.Sliced;
                img.color = CardSoft;

                string stars = "";
                for (int s = 0; s < upg.maxLevel; s++) stars += (s < lvl ? "★" : "☆");

                MakeText("UName", row.transform, upg.nameJp, 21, TextAnchor.MiddleLeft, InkTitle, new Vector2(18, -12), new Vector2(360, 32), true);
                MakeText("UStars", row.transform, $"Lv.{lvl}/{upg.maxLevel}   {stars}", 19, TextAnchor.MiddleLeft, CyclawPalette.Hex("#B87400"), new Vector2(18, -46), new Vector2(320, 28), true);
                string shortDesc = upg.type == UpgradeType.LegStrength ? "速度＆加速 UP" :
                                   upg.type == UpgradeType.BrakeMastery ? "急停止パワー UP" :
                                   upg.type == UpgradeType.SafetyVision ? "左右確認SP＆範囲 UP" :
                                   upg.type == UpgradeType.OneHandedSkill ? "Q片手運転 解放" : "違反上限 +1";
                MakeText("UDesc", row.transform, shortDesc, 17, TextAnchor.MiddleLeft, InkBody, new Vector2(18, -76), new Vector2(350, 28), false);

                UpgradeDef captured = upg;
                string bLbl = maxed ? "MAX ✓" : $"強化 {cost}SP";
                Color bg = maxed ? GreenPop : (canAfford ? GoldPop : CyclawPalette.Hex("#CBD5E3"));
                Color lip = maxed ? CyclawPalette.Hex("#14854B") : (canAfford ? CyclawPalette.Hex("#C78400") : CyclawPalette.Hex("#ABB7C9"));
                Color fg = (maxed || canAfford) ? InkTitle : InkBody;

                var btn = MakeTactileButton("UBtn", row.transform, bLbl, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(148, 54), bg, lip, fg, 18, () =>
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
            _clearStatsText.text =
                $"{gm.CurrentStage.destinationJp} 到着！\n\n" +
                $"タイム  {gm.StageElapsed:0.0}秒   ｜   違反  {gm.RunViolations.Count}回\n" +
                $"獲得  +{gm.RunSafePointsEarned} SP" + (zero ? "  （★違反ゼロボーナス込！）" : "");
            _clearUnlockText.text = gm.CurrentStage.unlockBannerJp;
        }

        public void SetBustedReason(string reason) => _pendingBustedReason = reason;

        private void PopulateBustedPanel()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;
            _bustedReasonText.text = _pendingBustedReason;
            string log = "【今回の違反メモ】\n";
            int shown = 0;
            foreach (var rv in gm.RunViolations)
            {
                if (shown >= 4) break;
                log += $"・{rv.def.titleJp}（+{rv.def.points}pt）— {rv.def.tsukkomiJp}\n";
                shown++;
            }
            log += $"\n★ 貯まった {CyclawSave.SafePoints} SP はそのまま！ガレージで強化して再挑戦しよう！";
            _bustedLogText.text = log;
        }

        public void ShowViolationPopup(ViolationDef def)
        {
            if (_violationPopup == null) return;
            _violationPopup.SetActive(true);
            _violationPopAnim?.PlayPop();
            _violationPopupTimer = 4.0f;

            string tierTag = def.tier == CardTier.RedViolation ? "赤切符級" : (def.tier == CardTier.BlueTicket ? "青切符" : "注意カード");
            Color tierCol = def.tier == CardTier.RedViolation ? RedPop : (def.tier == CardTier.BlueTicket ? RoadBlue : AmberPop);
            Color hdrTxtCol = def.tier == CardTier.YellowWarning ? InkTitle : CardWhite;

            _violationTopBar.color = tierCol;
            _violationBadgeTxt.color = hdrTxtCol;
            _violationFineTxt.color = hdrTxtCol;
            _violationBadgeTxt.text = $"{tierTag}  +{def.points}pt";
            _violationFineTxt.text = $"目安 ¥{def.fineYen:N0}";
            _violationTitleTxt.text = def.titleJp;
            _violationTsukkomiTxt.text = $"{def.tsukkomiJp}\n({def.lawArticle})";

            RebuildViolationCardsHud();
        }

        public void ShowSafeBonusToast(string msg)
        {
            if (_safeToast == null) return;
            _safeToast.SetActive(true);
            _safeToastPop?.PlayPop();
            _safeToastText.text = msg;
            _safeToastTimer = 2.5f;
        }

        public void SetPhonePopupVisible(bool visible)
        {
            if (_phonePopup == null) return;
            _phonePopup.SetActive(visible);
            if (visible) _phonePopAnim?.PlayPop();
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
                Color col = rv.def.tier == CardTier.RedViolation ? RedPop : (rv.def.tier == CardTier.BlueTicket ? RoadBlue : AmberPop);
                var chip = MakeRoundedCard("C_" + i, _hudCardSlotRoot, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(44, 28), col, CyclawUISprites.Pill, false);
                MakeCenteredText("T", chip.transform, $"+{rv.def.points}", 16, rv.def.tier == CardTier.YellowWarning ? InkTitle : CardWhite, true);
            }
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null) return;

            if (_violationPopupTimer > 0f)
            {
                _violationPopupTimer -= Time.unscaledDeltaTime;
                if (_violationPopupTimer <= 0f && _violationPopup != null) _violationPopup.SetActive(false);
            }

            if (_safeToastTimer > 0f)
            {
                _safeToastTimer -= Time.unscaledDeltaTime;
                if (_safeToastTimer <= 0f && _safeToast != null) _safeToast.SetActive(false);
            }

            if (gm.State != GameState.Playing || gm.player == null) return;

            // 1. Navigation Sign (Destination + Turn Direction + Distance)
            string turn = gm.navGuide != null ? gm.navGuide.CurrentTurnHintJp : "↑ まっすぐ";
            _hudNavDest.text = $"{turn}  {gm.CurrentStage.destinationJp}";
            _hudNavDist.text = $"{Mathf.RoundToInt(gm.DistanceToGoal)} m";
            _hudNavFill.fillAmount = gm.Progress01;
            if (_hudNavBikeDot != null)
                _hudNavBikeDot.anchoredPosition = new Vector2(gm.Progress01 * 512f, 0f);

            // 2. Top-Right Time, SP, Light
            float rem = Mathf.Max(0f, gm.CurrentStage.timeLimitSeconds - gm.StageElapsed);
            int mins = Mathf.FloorToInt(rem / 60f);
            int secs = Mathf.FloorToInt(rem % 60f);
            _hudTimerText.text = $"残り {mins}:{secs:00}";
            _hudSpText.text = $"★ {CyclawSave.SafePoints} SP";

            bool lightOn = gm.player.IsHeadlightOn;
            bool needLight = gm.CurrentStage.isNightMode && !lightOn;
            _hudLightPill.SetActive(gm.CurrentStage.isNightMode || lightOn);
            if (needLight)
            {
                float pulse = 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Time.time * 7f));
                _hudLightBg.color = Color.Lerp(RedPop, AmberPop, pulse * 0.35f);
                _hudLightText.text = "！ [L] ライト点灯";
                _hudLightText.color = CardWhite;
            }
            else
            {
                _hudLightBg.color = lightOn ? GreenPop : HudDark;
                _hudLightText.text = lightOn ? "● ライト ON" : "[L] ライト OFF";
                _hudLightText.color = lightOn ? InkTitle : CardWhite;
            }

            // 3. Circular Speedometer + Lane Sign
            float kmh = gm.player.SpeedKmh;
            _hudSpeedNum.text = $"{Mathf.RoundToInt(kmh)}";
            _hudSpeedRing.fillAmount = Mathf.Clamp01(kmh / 45f);
            _hudSpeedRing.color = kmh > 30f ? AmberPop : RoadBlue;

            bool badLane = gm.IsWrongSideNow || (gm.IsSidewalkNow && gm.player.CurrentSpeed > 4.2f);
            _hudLanePill.color = badLane ? RedPop : (gm.player.IsCrawling || gm.player.IsDismounted ? AmberPop : GreenPop);
            _hudLaneText.color = badLane ? CardWhite : InkTitle;
            _hudLaneText.text = gm.IsWrongSideNow ? "⚠ 右側逆走！" :
                                (gm.player.IsDismounted ? "押し歩き OK" :
                                (gm.player.IsCrawling ? "徐行 OK" :
                                (gm.IsSidewalkNow && gm.player.CurrentSpeed > 4.2f ? "⚠ 歩道徐行！" : "左側通行 OK")));

            // 4. GTA Violation Gauge
            float ratio = Mathf.Clamp01(gm.ViolationPoints / (float)Mathf.Max(1, gm.MaxViolationPoints));
            _hudViolationFill.fillAmount = ratio;
            _hudViolationFill.color = ratio >= 0.66f ? RedPop : (ratio >= 0.33f ? RoadBlue : (ratio > 0f ? AmberPop : GreenPop));
            _hudViolationPts.text = $"違反 {gm.ViolationPoints} / {gm.MaxViolationPoints}";
            _hudViolationRank.text = gm.ViolationPoints == 0 ? "優良" : (ratio >= 0.66f ? "検挙寸前！" : "注意");
            _hudViolationRank.color = gm.ViolationPoints == 0 ? GreenPop : (ratio >= 0.66f ? RedPop : AmberPop);

            // 5. Live Ahead-Alert Pill (Traffic Light, Stop Sign, Pedestrian, Cat, or Pre-Ticket Warning!)
            if (_aheadAlertPill != null)
            {
                bool hasAlert = !string.IsNullOrEmpty(gm.ActiveAheadAlert);
                _aheadAlertPill.SetActive(hasAlert);
                if (hasAlert)
                {
                    _aheadAlertText.text = gm.ActiveAheadAlert;
                    if (gm.ActiveAheadTone == AlertTone.Danger)
                    {
                        float pulse = 0.78f + 0.22f * Mathf.Abs(Mathf.Sin(Time.time * 8f));
                        _aheadAlertBg.color = Color.Lerp(RedPop, CyclawPalette.Hex("#B81D2A"), 1f - pulse);
                        _aheadAlertText.color = CardWhite;
                    }
                    else if (gm.ActiveAheadTone == AlertTone.Warning)
                    {
                        _aheadAlertBg.color = AmberPop;
                        _aheadAlertText.color = InkTitle;
                    }
                    else
                    {
                        _aheadAlertBg.color = GreenPop;
                        _aheadAlertText.color = InkTitle;
                    }
                }
            }

            // 6. Live-Highlighting Physical Keycaps!
            var kb = Keyboard.current;
            if (kb != null)
            {
                _keyCapE.color = (kb.eKey.isPressed || gm.player.IsLookingAround) ? KeyActive : KeyIdle;
                _keyCapCtrl.color = (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) ? KeyActive : KeyIdle;
                _keyCapSpace.color = kb.spaceKey.isPressed ? KeyActive : KeyIdle;
                _keyCapShift.color = gm.player.IsDismounted ? GreenPop : (kb.leftShiftKey.isPressed ? KeyActive : KeyIdle);
                _keyCapL.color = gm.player.IsHeadlightOn ? GoldPop : KeyIdle;
            }
        }

        // =========================================================================
        // UI PRIMITIVE FACTORIES (Rounded Cards, Road-Sign Outlines, Tactile Buttons)
        // =========================================================================
        private GameObject MakeFullContainer(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return go;
        }

        private GameObject MakeRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 posOrMin, Vector2 sizeOrMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            if (aMin == aMax)
            {
                rt.pivot = aMin;
                rt.anchoredPosition = posOrMin;
                rt.sizeDelta = sizeOrMax;
            }
            else
            {
                rt.offsetMin = posOrMin;
                rt.offsetMax = sizeOrMax;
            }
            return go;
        }

        private GameObject MakeRoundedCard(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color color, Sprite sprite, bool dropShadow)
        {
            var go = MakeRect(name, parent, aMin, aMax, pos, size);

            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = (sprite == CyclawUISprites.CircleFill || sprite == CyclawUISprites.CircleRing) ? Image.Type.Simple : Image.Type.Sliced;
            img.color = color;

            if (dropShadow)
            {
                var sh = go.AddComponent<Shadow>();
                sh.effectColor = new Color(0.04f, 0.09f, 0.18f, 0.34f);
                sh.effectDistance = new Vector2(0f, -7f);
            }
            return go;
        }

        private void AddRoadSignOutline(Transform parent, Color color, float inset)
        {
            var border = MakeRect("SignOutline", parent, Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));
            var img = border.AddComponent<Image>();
            img.sprite = CyclawUISprites.RoundedBorder;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
        }

        private Image MakeHudKeyCap(Transform parent, string key, string label, float width)
        {
            var cap = MakeRoundedCard("Key_" + key, parent, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(width, 44), KeyIdle, CyclawUISprites.Pill, false);
            MakeCenteredText("Txt", cap.transform, $"[{key}] {label}", 16, CardWhite, true);
            return cap.GetComponent<Image>();
        }

        private Button MakeTactileButton(string name, Transform parent, string label, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color faceColor, Color lipColor, Color textColor, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var go = MakeRect(name, parent, aMin, aMax, pos, size);

            var faceImg = go.AddComponent<Image>();
            faceImg.sprite = CyclawUISprites.RoundedSmall;
            faceImg.type = Image.Type.Sliced;
            faceImg.color = faceColor;

            // 3D tactile bottom lip (renders cleanly BEHIND the rounded button face!)
            var lip = go.AddComponent<Shadow>();
            lip.effectColor = lipColor;
            lip.effectDistance = new Vector2(0f, -6f);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = faceImg;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            colors.disabledColor = new Color(0.85f, 0.85f, 0.85f, 0.7f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            btn.onClick.AddListener(onClick);

            go.AddComponent<CyclawUIButtonJuice>();

            MakeCenteredText("Label", go.transform, label, fontSize, textColor, true);
            return btn;
        }

        private Text MakeCenteredText(string name, Transform parent, string text, int fontSize, Color color, bool bold)
        {
            var go = MakeRect(name, parent, Vector2.zero, Vector2.one, new Vector2(8, 2), new Vector2(-8, -2));
            var t = go.AddComponent<Text>();
            t.font = bold ? fontBold : fontRegular;
            t.text = text;
            t.fontSize = fontSize;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private Text MakeText(string name, Transform parent, string text, int fontSize, TextAnchor align, Color color, Vector2 topLeftPos, Vector2 size, bool bold, bool shadow = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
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

            if (shadow)
            {
                var sh = go.AddComponent<Shadow>();
                sh.effectColor = new Color(0.04f, 0.1f, 0.22f, 0.5f);
                sh.effectDistance = new Vector2(0f, -4f);
            }
            return t;
        }
    }
}
