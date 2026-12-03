using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>Garage, left card: boy / girl, seven colour rows with live preview, and the rider types on a second tab.</summary>
    public partial class CyclawUIController
    {
        private GameObject _lookTab, _typeTab;
        private Image _tabLook, _tabBike, _tabType, _btnBoy, _btnGirl;
        private Text _tabLookTxt, _tabBikeTxt, _tabTypeTxt, _boyTxt, _girlTxt;
        private readonly List<(WardrobeSlot slot, GameObject[] rings)> _swatches = new List<(WardrobeSlot, GameObject[])>();

        private (Image, Text) Segment(Transform parent, string label, Vector2 pos, Vector2 size, int font, UnityEngine.Events.UnityAction click)
        {
            var g = MakeRoundedCard("Seg_" + label, parent, new Vector2(0, 1), new Vector2(0, 1), pos, size, CardSoft, CyclawUISprites.RoundedSmall, false);
            var b = g.AddComponent<Button>();
            b.targetGraphic = g.GetComponent<Image>();
            g.AddComponent<CyclawUIButtonJuice>();
            b.onClick.AddListener(click);
            return (g.GetComponent<Image>(), MakeCenteredText("T", g.transform, label, font, InkTitle, true));
        }

        private void BuildWardrobeTabs(Transform card)
        {
            (_tabLook, _tabLookTxt) = Segment(card, "みため", new Vector2(18, -16), new Vector2(160, 54), 22, () => ShowGarageTab(0));
            (_tabBike, _tabBikeTxt) = Segment(card, "自転車", new Vector2(190, -16), new Vector2(160, 54), 22, () => ShowGarageTab(1));
            (_tabType, _tabTypeTxt) = Segment(card, "タイプ", new Vector2(362, -16), new Vector2(160, 54), 22, () => ShowGarageTab(2));
        }

        private void BuildWardrobe(Transform card)
        {
            _typeTab = _garageCharList.gameObject;
            _lookTab = MakeRect("LookTab", card, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -78));
            Transform t = _lookTab.transform;
            (_btnBoy, _boyTxt) = Segment(t, "男の子", new Vector2(18, -8), new Vector2(246, 78), 28, () => PickBody(false));
            (_btnGirl, _girlTxt) = Segment(t, "女の子", new Vector2(276, -8), new Vector2(246, 78), 28, () => PickBody(true));
            for (int i = 0; i < CyclawWardrobe.Slots.Length; i++)
            {
                var (slot, name, cols) = CyclawWardrobe.Slots[i];
                float y = -102 - i * 82;
                MakeText("N_" + slot, t, name, 20, TextAnchor.MiddleLeft, InkTitle, new Vector2(24, y), new Vector2(110, 66), true);
                var rings = new GameObject[cols.Length];
                for (int c = 0; c < cols.Length; c++)
                {
                    int pick = c;
                    var hit = MakeRect($"S_{slot}_{c}", t, new Vector2(0, 1), new Vector2(0, 1), new Vector2(132 + c * 49, y - 9), new Vector2(48, 48));
                    rings[c] = MakeRoundedCard("Ring", hit.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48, 48), RoadBlue, CyclawUISprites.CircleFill, false);
                    MakeRoundedCard("Gap", rings[c].transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40), CardWhite, CyclawUISprites.CircleFill, false);
                    var edge = MakeRoundedCard("Edge", hit.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36), CyclawPalette.Hex("#AEBBCD"), CyclawUISprites.CircleFill, false);
                    var dot = MakeRoundedCard("Dot", edge.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(33, 33), CyclawPalette.Hex(cols[c]), CyclawUISprites.CircleFill, false);
                    foreach (var im in hit.GetComponentsInChildren<Image>()) im.raycastTarget = false;
                    var area = hit.AddComponent<Image>();
                    area.color = Color.clear;
                    var b = hit.AddComponent<Button>();
                    b.targetGraphic = dot.GetComponent<Image>();
                    hit.AddComponent<CyclawUIButtonJuice>();
                    b.onClick.AddListener(() => { if (slot == WardrobeSlot.Bike) CyclawWardrobe.SetBikePaint(CyclawBikes.Selected, pick); else CyclawWardrobe.Set(slot, pick); ApplyWardrobe(); });
                }
                _swatches.Add((slot, rings));
            }
            MakeTactileButton("Shuffle", t, "おまかせコーデ", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(300, 60), GoldPop, CyclawPalette.Hex("#C78400"), InkTitle, 22, () => { CyclawWardrobe.Shuffle(); ApplyWardrobe(); });
            BuildBikeTab(card);
            ShowGarageTab(0);
        }

        private void ShowGarageTab(int tab)
        {
            var all = new[] { (_lookTab, _tabLook, _tabLookTxt), (_bikeTab, _tabBike, _tabBikeTxt), (_typeTab, _tabType, _tabTypeTxt) };
            for (int i = 0; i < 3; i++)
            {
                all[i].Item1.SetActive(i == tab);
                all[i].Item2.color = i == tab ? RoadBlue : CardSoft;
                all[i].Item3.color = i == tab ? CardWhite : InkBody;
            }
        }

        private void PickBody(bool girl)
        {
            CyclawWardrobe.Girl = girl;
            ApplyWardrobe();
        }

        private void ApplyWardrobe()
        {
            CyclawAudio.Instance?.PlayClick();
            var gm = CyclawGameManager.Instance;
            gm.RefreshPlayerCharacterVisual();
            gm.player.riderVisual.Cheer(1.4f);
            RefreshWardrobe();
        }

        private void RefreshWardrobe()
        {
            bool g = CyclawWardrobe.Girl;
            _btnBoy.color = g ? CardSoft : CyclawPalette.Hex("#2F7BE0"); _boyTxt.color = g ? InkBody : CardWhite;
            _btnGirl.color = g ? CyclawPalette.Hex("#F0577D") : CardSoft; _girlTxt.color = g ? CardWhite : InkBody;
            foreach (var (slot, rings) in _swatches)
                for (int i = 0; i < rings.Length; i++) rings[i].SetActive(i == (slot == WardrobeSlot.Bike ? CyclawWardrobe.BikePaint(CyclawBikes.Selected) : CyclawWardrobe.Get(slot)));
            RefreshBikeTab();
        }
    }
}
