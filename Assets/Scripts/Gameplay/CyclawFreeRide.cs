using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cyclaw
{
    /// <summary>Free roam: the whole town, places to find, people to talk to, the Asahi bicycle shop and the 7-Eleven.</summary>
    public partial class CyclawGameManager
    {
        public class Place { public string name; public int course; public float s; public Vector3 pos; public bool found; }
        public readonly List<Place> Places = new List<Place>();

        // Doors of the two shops on Tohachi-doro (real footprints: 国土地理院)
        public static readonly Vector3 AsahiDoor = new Vector3(560.2f, 4.7f, 543.9f), SevenDoor = new Vector3(548.6f, 4.7f, 553.4f);
        private static readonly Vector3 ShowSpot = new Vector3(551.5f, 4.7f, 540.5f);

        private int _guide = -1;
        private Vector3 _inside, _shopBack;
        private Vector3 _insideFwd = Vector3.forward, _shopBackFwd;
        private float _edgeCd, _talkCd, _snackCd;
        private TownLife _life;

        public bool HasGuide => _guide >= 0 && _guide < Places.Count;
        public string GuideName => HasGuide ? Places[_guide].name : "行き先を [M] でえらぶ";
        public float GuideDistance { get; private set; }

        public void StartFreeRide(bool night)
        {
            FreeRide = true;
            CyclawDatabase.FreeRoam.isNightMode = night;
            ClearActors();
            mapAnchor.BuildFreeRoam();
            MainCourse = 0;
            ApplyAtmosphere(night);
            player.ResetForStage(mapAnchor.CampusSpawnPos, mapAnchor.CampusForward, night);
            ResetRun();
            ListPlaces();
            TrackPlayer();
            SpawnActors();
            _life = new GameObject("TownLife").AddComponent<TownLife>();
            _life.transform.SetParent(_actors, false);
            _life.Begin(this);
            navGuide?.RebuildGroundChevrons();
            _inside = player.transform.position; _insideFwd = player.transform.forward;
            _guide = Places.FindIndex(p => p.name.Contains("あさひ"));
            CountdownLeft = 0f;
            SetState(GameState.Playing);
            cameraRig?.SnapBehind();
            ui?.ShowBigText("フリーライド", 1.3f);
            ShowHintToast("[M] 行き先   [N] 昼と夜   [F] はなす・入る");
        }

        private void ListPlaces()
        {
            Places.Clear();
            void Add(string name, int course, Vector3 pos)
            {
                mapAnchor.Bind(course);
                mapAnchor.EvaluateRoadPosition(pos, out _, out _, out float s, out _, out _);
                Places.Add(new Place { name = name, course = course, s = s, pos = pos });
            }
            Vector3 L(string n) => mapAnchor.GetLandmarkPosition(n, mapAnchor.CampusSpawnPos);
            Add("サイクルベースあさひ", 2, AsahiDoor);
            Add("セブン-イレブン 東八貫井南店", 2, SevenDoor);
            Add("丸源ラーメン", 0, L("STAGE1_Landmark_MarugenRamen_RoadSign_Pole"));
            Add("ファミリーマート", 0, L("STAGE1_Landmark_FamilyMart_Sign_Pole"));
            Add("マクドナルド", 0, L("STAGE1_GOAL_McDonalds_Building"));
            Add("武蔵小金井駅", 1, L("Station_SouthRotary"));
            Add("東京工学院", 0, mapAnchor.CampusSpawnPos);
            BindMain();
        }

        // The three courses form a tree: 0 and 1 part at 160 m, 0 and 2 at 303 m
        private static float Branch(int a, int b) => a == b ? 0f : a == 1 || b == 1 ? 160f : 303f;

        /// <summary>Next point to ride toward, about 25 m along the streets.</summary>
        public Vector3 GuideTarget()
        {
            if (!HasGuide) return player.transform.position + player.transform.forward * 10f;
            Place g = Places[_guide];
            Vector3 p = player.transform.position;
            float direct = new Vector2(g.pos.x - p.x, g.pos.z - p.z).magnitude;
            Vector3 target;
            if (direct < 40f || _off[MainCourse] > 60f) { GuideDistance = direct; target = direct < 40f ? g.pos : mapAnchor.SampleRouteByDistance(PlayerS, 0f, out _); }
            else if (_off[g.course] < 20f)
            {
                float d = g.s - _s[g.course];
                GuideDistance = Mathf.Abs(d) + 4f;
                mapAnchor.Bind(g.course);
                target = mapAnchor.SampleRouteByDistance(_s[g.course] + Mathf.Clamp(d, -26f, 26f), 0f, out _);
            }
            else
            {
                float fork = Branch(MainCourse, g.course);
                GuideDistance = Mathf.Abs(_s[MainCourse] - fork) + Mathf.Abs(g.s - fork);
                mapAnchor.Bind(MainCourse);
                target = mapAnchor.SampleRouteByDistance(_s[MainCourse] - 26f, 0f, out _);
            }
            BindMain();
            return target;
        }

        private bool FreeKeys(Keyboard kb)
        {
            if (kb.mKey.wasPressedThisFrame)
            {
                _guide = _guide + 1 >= Places.Count ? -1 : _guide + 1;
                CyclawAudio.Instance?.PlayClick();
                ShowHintToast(HasGuide ? $"行き先：{Places[_guide].name}" : "行き先なし  気ままに走ろう");
                return true;
            }
            if (kb.nKey.wasPressedThisFrame)
            {
                bool night = !CyclawDatabase.FreeRoam.isNightMode;
                CyclawDatabase.FreeRoam.isNightMode = night;
                ApplyAtmosphere(night);
                _lampTimer = 0f;
                ShowHintToast(night ? "夜になった  [L] でライト点灯" : "朝になった");
                return true;
            }
            return false;
        }

        private void UpdateFreeRide(float dt)
        {
            player.SignalPose = HandSignal.Stop;
            GuideTarget();
            Vector3 p = player.transform.position;
            var kb = Keyboard.current;
            bool use = kb != null && kb.fKey.wasPressedThisFrame;
            _talkCd -= dt; _snackCd -= dt; _edgeCd -= dt;

            // Places
            foreach (var g in Places)
            {
                if (g.found || new Vector2(g.pos.x - p.x, g.pos.z - p.z).sqrMagnitude > 18f * 18f) continue;
                g.found = true;
                AwardSafeBonus($"{g.name} に到着！", 20);
            }
            bool slow = player.CurrentSpeed < 1.2f;
            float asahi = new Vector2(AsahiDoor.x - p.x, AsahiDoor.z - p.z).magnitude, seven = new Vector2(SevenDoor.x - p.x, SevenDoor.z - p.z).magnitude;
            if (asahi < 7f && asahi < seven)
            {
                RegisterAheadAlert(slow ? "[F] サイクルベースあさひに入る" : "サイクルベースあさひ  止まって [F]", AlertTone.Safe, 0.1f);
                if (use && slow) { OpenShop(); return; }
            }
            else if (seven < 6.5f)
            {
                bool ready = _snackCd <= 0f;
                RegisterAheadAlert(!ready ? "まだ おなかいっぱい" : slow ? "[F] 肉まんを食べる（10 SP）  しばらく元気いっぱい" : "セブン-イレブン  止まって [F]", AlertTone.Safe, 0.1f);
                if (use && slow && ready)
                {
                    if (CyclawSave.SafePoints < 10) ShowHintToast("SP がたりない…");
                    else
                    {
                        CyclawSave.SafePoints -= 10;
                        _snackCd = 60f;
                        player.Snack(45f);
                        player.riderVisual?.Cheer(3f);
                        CyclawAudio.Instance?.PlayUpgrade();
                        ShowHintToast("ほかほか肉まん！  45秒 パワーアップ");
                    }
                }
            }
            else if (slow && _talkCd <= 0f && _life != null)
            {
                string line = _life.SomeoneToTalkTo(p, out System.Action talk);
                if (line != null)
                {
                    RegisterAheadAlert("[F] はなしかける", AlertTone.Safe, 20f);
                    if (use) { _talkCd = 1.2f; talk?.Invoke(); ShowHintToast($"「{line}」"); CyclawAudio.Instance?.PlayClick(); }
                }
            }

            // Edge of the world
            Rect w = KoganeiTown.Bounds;
            var q = new Vector2(p.x, p.z);
            if (w.Contains(q))
            {
                if (q.x > w.xMin + 12f && q.x < w.xMax - 12f && q.y > w.yMin + 12f && q.y < w.yMax - 12f) { _inside = p; _insideFwd = player.transform.forward; }
                else RegisterAheadAlert("この先は となりまち  引き返そう", AlertTone.Warning, 1f);
            }
            else if (_edgeCd <= 0f)
            {
                _edgeCd = 2f;
                player.RecoverAt(_inside, -_insideFwd);
                cameraRig?.SnapBehind();
                ShowHintToast("ここから先は となりまち！");
            }
        }

        // After a fall away from the main roads: the nearest free spot on the ground
        private void RecoverInTown()
        {
            Vector3 p = player.transform.position, f = player.transform.forward;
            for (int ring = 0; ring < 7; ring++)
            for (int k = 0; k < 8; k++)
            {
                Vector3 q = p - Quaternion.Euler(0, k * 45f, 0) * f * (ring * 1.6f);
                q = mapAnchor.SnapToGround(q, 2.5f);
                if (Mathf.Abs(q.y - p.y) > 2f) continue;
                if (Physics.CheckCapsule(q + Vector3.up * 0.75f, q + Vector3.up * 1.4f, 0.45f, CyclawLayers.WorldMask | CyclawLayers.ActorMask)) continue;
                player.RecoverAt(q, f);
                return;
            }
            player.RecoverAt(_inside, _insideFwd);
        }

        // ---------------------------------------------------------------- bicycle shop
        public void OpenShop()
        {
            _shopBack = player.transform.position; _shopBackFwd = player.transform.forward;
            player.ResetForStage(mapAnchor.SnapToGround(ShowSpot, 3f), new Vector3(0.25f, 0f, -0.97f), CurrentStage.isNightMode);
            player.ControlsEnabled = false;
            CyclawAudio.Instance?.PlayBell();
            SetState(GameState.Shop);
        }

        /// <summary>Puts bike i under the rider without buying it.</summary>
        public void TryBike(int i)
        {
            player.riderVisual.UseBike(i);
            RefreshBikePaint(i);
            player.riderVisual.Cheer(1.2f);
        }

        private void RefreshBikePaint(int i)
        {
            var rig = player.riderVisual.GetComponentInChildren<BikeRig>();
            if (i == 0 || rig == null) return;
            int paint = CyclawWardrobe.BikePaint(i);
            foreach (var r in player.riderVisual.GetComponentsInChildren<BikeRig>())
                if (r.paintRenderers.Length > 0) r.Paint(paint < 0 ? (Color?)null : CyclawPalette.Hex(CyclawWardrobe.Slots[(int)WardrobeSlot.Bike].colours[paint]));
        }

        public void CloseShop()
        {
            player.ResetForStage(_shopBack, _shopBackFwd, CurrentStage.isNightMode);
            BindMain();
            SetState(GameState.Playing);
            cameraRig?.SnapBehind();
            ShowHintToast($"{CyclawBikes.Current.nameJp} で出発！");
        }
    }
}
