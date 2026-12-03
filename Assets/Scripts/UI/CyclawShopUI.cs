using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>サイクルベースあさひ: try every bicycle under the rider, compare, buy with SP. The garage has the same list for the ones you own.</summary>
    public partial class CyclawUIController
    {
        private GameObject _shopPanel, _bikeTab;
        private Transform _shopGrid;
        private Text _shopSp, _shopName, _shopKind, _shopDesc, _shopPrice, _shopBtnTxt;
        private Button _shopBtn;
        private Image _shopBtnImg;
        private readonly Image[] _bars = new Image[4], _barsNow = new Image[4];
        private readonly List<(Image bg, GameObject ring, Text tag)> _shopCards = new List<(Image, GameObject, Text)>();
        private int _pick;

        private static Sprite BikeArt(int i) => i == 0 ? Art("bike_00") : Art("bike_" + CyclawBikes.All[i].id.Substring(0, 2));
        private static float Stat(BikeDef b, int k) => k == 0 ? b.speed : k == 1 ? b.accel : k == 2 ? b.brake : b.turn;
        private static float Bar(float v) => Mathf.InverseLerp(0.85f, 1.34f, v);

        private void BuildShopScreen(Transform root)
        {
            _shopPanel = MakeFullContainer("ShopPanel", root);
            var header = MakeRoundedCard("Hdr", _shopPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -32), new Vector2(1792, 84), CardWhite, CyclawUISprites.RoundedCard, true);
            MakeTactileButton("Back", header.transform, "店を出る", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(168, 54), CardSoft, CyclawPalette.Hex("#C3D0E3"), InkTitle, 20, () => CyclawGameManager.Instance.CloseShop());
            MakeText("T", header.transform, "サイクルベース", 34, TextAnchor.MiddleLeft, CyclawPalette.Hex("#0E5CAD"), new Vector2(214, -12), new Vector2(300, 60), true);
            MakeText("T2", header.transform, "あさひ", 40, TextAnchor.MiddleLeft, CyclawPalette.Hex("#E2231A"), new Vector2(462, -10), new Vector2(200, 62), true);
            MakeText("S", header.transform, "いらっしゃいませ！ クリックすると試乗できます", 21, TextAnchor.MiddleLeft, InkBody, new Vector2(640, -12), new Vector2(700, 60), true);
            var sp = MakeRoundedCard("Sp", header.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(220, 54), GoldPop, CyclawUISprites.Pill, false);
            _shopSp = MakeCenteredText("V", sp.transform, "", 25, InkTitle, true);

            var left = MakeRoundedCard("List", _shopPanel.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(64, -46), new Vector2(520, 890), CardWhite, CyclawUISprites.RoundedCard, true);
            var g = MakeRect("Grid", left.transform, Vector2.zero, Vector2.one, new Vector2(18, 16), new Vector2(-18, -18));
            var gl = g.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(236, 134); gl.spacing = new Vector2(10, 9);
            _shopGrid = g.transform;
            for (int i = 0; i < CyclawBikes.All.Length; i++) _shopCards.Add(BikeCard(_shopGrid, i, 236, 134, PickInShop));

            var right = MakeRoundedCard("Info", _shopPanel.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-64, -46), new Vector2(500, 760), CardWhite, CyclawUISprites.RoundedCard, true);
            var kind = MakeRoundedCard("Kind", right.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -26), new Vector2(200, 42), RoadBlue, CyclawUISprites.Pill, false);
            _shopKind = MakeCenteredText("K", kind.transform, "", 20, CardWhite, true);
            _shopName = MakeText("N", right.transform, "", 33, TextAnchor.MiddleLeft, InkTitle, new Vector2(26, -80), new Vector2(450, 52), true);
            _shopDesc = MakeText("D", right.transform, "", 22, TextAnchor.UpperLeft, InkBody, new Vector2(26, -144), new Vector2(448, 96), true);
            string[] names = { "最高速", "加速", "ブレーキ", "小回り" };
            for (int k = 0; k < 4; k++)
            {
                float y = -262 - k * 66;
                MakeText("L" + k, right.transform, names[k], 22, TextAnchor.MiddleLeft, InkTitle, new Vector2(26, y), new Vector2(130, 40), true);
                var track = MakeRoundedCard("Tr" + k, right.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(156, y - 8), new Vector2(316, 24), CyclawPalette.Hex("#DDE5EF"), CyclawUISprites.Pill, false);
                track.AddComponent<Mask>().showMaskGraphic = true;
                Image Fill(string n, Color c)
                {
                    var f = MakeRoundedCard(n, track.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, c, CyclawUISprites.WhiteSolid, false).GetComponent<Image>();
                    f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal;
                    return f;
                }
                _bars[k] = Fill("New", GreenPop);
                _barsNow[k] = Fill("Now", RoadBlue);
            }
            MakeText("Legend", right.transform, "青：いまの自転車   緑：のびる分", 18, TextAnchor.MiddleLeft, InkBody, new Vector2(26, -524), new Vector2(448, 32), true);
            _shopPrice = MakeText("P", right.transform, "", 40, TextAnchor.MiddleCenter, InkTitle, new Vector2(26, -564), new Vector2(448, 58), true);
            _shopBtn = MakeTactileButton("Buy", right.transform, "", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(440, 86), GoldPop, CyclawPalette.Hex("#C78400"), InkTitle, 30, BuyPicked);
            _shopBtnTxt = _shopBtn.GetComponentInChildren<Text>();
            _shopBtnImg = _shopBtn.GetComponent<Image>();
            _shopPanel.SetActive(false);
        }

        private (Image, GameObject, Text) BikeCard(Transform parent, int i, float w, float h, System.Action<int> click)
        {
            var card = MakeRoundedCard("Bike_" + i, parent, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(w, h), CardSoft, CyclawUISprites.RoundedSmall, false);
            var mask = MakeRoundedCard("Mask", card.transform, Vector2.zero, Vector2.one, new Vector2(5, 5), new Vector2(-5, -5), CyclawPalette.Hex("#C9D4E0"), CyclawUISprites.RoundedSmall, false);
            mask.AddComponent<Mask>().showMaskGraphic = true;
            var pic = Picture("Pic", mask.transform, BikeArt(i), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(h * 1.36f, h * 1.02f), Color.white);
            pic.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var tagBg = MakeRoundedCard("Tag", card.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-9, 9), new Vector2(108, 34), HudDark, CyclawUISprites.Pill, false);
            var tag = MakeCenteredText("T", tagBg.transform, "", 18, CardWhite, true);
            var ring = MakeRoundedCard("Ring", card.transform, Vector2.zero, Vector2.one, new Vector2(-3, -3), new Vector2(3, 3), RoadBlue, CyclawUISprites.RoundedBorder, false);
            ring.GetComponent<Image>().raycastTarget = false;
            var b = card.AddComponent<Button>();
            b.targetGraphic = card.GetComponent<Image>();
            card.AddComponent<CyclawUIButtonJuice>();
            b.onClick.AddListener(() => click(i));
            return (card.GetComponent<Image>(), ring, tag);
        }

        private static string Tag(int i) => CyclawBikes.Selected == i ? "乗っている" : CyclawBikes.Owned(i) ? "もっている" : $"{CyclawBikes.All[i].price} SP";

        private void OpenShopScreen()
        {
            _pick = CyclawBikes.Selected;
            RefreshShop();
        }

        private void PickInShop(int i)
        {
            _pick = i;
            CyclawAudio.Instance?.PlayClick();
            CyclawGameManager.Instance.TryBike(i);
            RefreshShop();
        }

        private void BuyPicked()
        {
            if (CyclawBikes.Owned(_pick))
            {
                CyclawBikes.Selected = _pick;
                CyclawAudio.Instance?.PlaySafeChime();
            }
            else if (CyclawBikes.Buy(_pick))
            {
                CyclawAudio.Instance?.PlayUpgrade();
                var p = CyclawGameManager.Instance.player;
                Confetti.Burst(p.transform.position + Vector3.up * 3.5f, p.transform.right);
                p.riderVisual.Cheer(4f);
            }
            else { CyclawAudio.Instance?.PlayThud(0.4f); return; }
            CyclawGameManager.Instance.RefreshPlayerCharacterVisual();
            RefreshShop();
        }

        private void RefreshShop()
        {
            _shopSp.text = $"★ {CyclawSave.SafePoints} SP";
            for (int i = 0; i < _shopCards.Count; i++)
            {
                var (bg, ring, tag) = _shopCards[i];
                ring.SetActive(i == _pick);
                bg.color = CyclawBikes.Owned(i) ? CyclawPalette.Hex("#BFE8CF") : CardSoft;
                tag.text = Tag(i);
            }
            BikeDef b = CyclawBikes.All[_pick], now = CyclawBikes.Current;
            _shopKind.text = b.kindJp; _shopName.text = b.nameJp; _shopDesc.text = b.descJp;
            for (int k = 0; k < 4; k++)
            {
                float n = Bar(Stat(b, k)), c = Bar(Stat(now, k));
                // Blue up to what both have, green for the gain, grey-red where the new one is weaker
                _bars[k].fillAmount = Mathf.Max(n, c);
                _bars[k].color = n >= c ? GreenPop : CyclawPalette.Hex("#F2B8B5");
                _barsNow[k].fillAmount = Mathf.Min(n, c);
            }
            bool own = CyclawBikes.Owned(_pick), riding = CyclawBikes.Selected == _pick, can = CyclawSave.SafePoints >= b.price;
            _shopPrice.text = own ? "あなたの自転車" : $"{b.price} SP";
            _shopBtnTxt.text = riding ? "この自転車に乗っている" : own ? "これに乗る" : can ? "買う！" : $"あと {b.price - CyclawSave.SafePoints} SP";
            _shopBtnImg.color = riding ? GreenPop : own ? RoadBlue : can ? GoldPop : CyclawPalette.Hex("#CBD5E3");
            _shopBtnTxt.color = own && !riding ? CardWhite : InkTitle;
            _shopBtn.interactable = !riding && (own || can);
        }

        // ---------------------------------------------------------------- garage tab
        private readonly List<(Image bg, GameObject ring, Text tag)> _garageBikes = new List<(Image, GameObject, Text)>();

        private void BuildBikeTab(Transform card)
        {
            _bikeTab = MakeRect("BikeTab", card, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -78));
            var g = MakeRect("Grid", _bikeTab.transform, Vector2.zero, Vector2.one, new Vector2(20, 14), new Vector2(-20, -8));
            var gl = g.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(244, 114); gl.spacing = new Vector2(12, 8);
            for (int i = 0; i < CyclawBikes.All.Length; i++) _garageBikes.Add(BikeCard(g.transform, i, 244, 114, PickInGarage));
            var note = MakeRoundedCard("Note", g.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(244, 114), CyclawPalette.Hex("#E1EEFF"), CyclawUISprites.RoundedSmall, false);
            MakeCenteredText("T", note.transform, "新しい自転車は\nフリーライドで\n「あさひ」へ！", 20, RoadBlueDark, true);
        }

        private void PickInGarage(int i)
        {
            if (!CyclawBikes.Owned(i)) { CyclawAudio.Instance?.PlayThud(0.3f); return; }
            CyclawBikes.Selected = i;
            ApplyWardrobe();
        }

        private void RefreshBikeTab()
        {
            for (int i = 0; i < _garageBikes.Count; i++)
            {
                var (bg, ring, tag) = _garageBikes[i];
                bool own = CyclawBikes.Owned(i);
                ring.SetActive(CyclawBikes.Selected == i);
                bg.color = own ? CyclawPalette.Hex("#BFE8CF") : CardSoft;
                tag.text = Tag(i);
                foreach (var im in bg.GetComponentsInChildren<Image>()) if (im.name == "Pic") im.color = own ? Color.white : new Color(0.55f, 0.6f, 0.68f);
            }
        }
    }
}
