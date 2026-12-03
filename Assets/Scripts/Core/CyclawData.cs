using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    public enum GameState
    {
        Title,
        Garage,
        Playing,
        Paused,
        StageClear,
        Busted,
        Shop
    }

    public enum ViolationType
    {
        RedLight,
        StopSign,
        WrongSide,
        SidewalkSpeed,
        NoHeadlight,
        PedestrianObstruction,
        PhoneDistraction,
        BellAbuse,
        Collision,
        Zigzag,
        EmergencyBlock
    }

    public enum CardTier
    {
        YellowWarning,  // 1 pt - 注意カード
        BlueTicket,     // 2 pts - 青切符
        RedViolation    // 3 pts - 赤切符級
    }

    [Serializable]
    public class ViolationDef
    {
        public ViolationType type;
        public string titleJp;
        public int points;
        public CardTier tier;
        public int fineYen;
        public string lawArticle;
        public string tsukkomiJp;
    }

    [Serializable]
    public class StageDef
    {
        public int index;
        public string nameJp;
        public string subtitleJp;
        public string destinationJp;
        public string targetLandmarkName;
        /// <summary>0 = Shin-Koganei Kaido, 1 = Koganei Kaido, 2 = Tohachi-doro.</summary>
        public int route;
        public float approxDistanceMeters;
        public float timeLimitSeconds;
        public bool isNightMode;
        public bool hasComplexIntersections;
        public bool hasPolicePatrol;
        public bool hasPhoneTemptation;
        public bool hasGagHazards;
        public int baseRewardSP;
        public string unlockBannerJp;
        public string descriptionJp;
    }

    [Serializable]
    public class CharacterDef
    {
        public int id;
        public string nameJp;
        public string roleJp;
        public string perkJp;
        public int unlockCostSP;
        public Color jacketColor;
        public Color accentColor;
        public float speedMult;
        public float brakeMult;
        public int bonusMaxViolationPts;
        public float safePointMult;
        public bool startsWithOneHandBonus;
    }

    public enum UpgradeType
    {
        LegStrength,     // 脚力アップ（速度・加速）
        BrakeMastery,    // ブレーキ強化（急停止）
        SafetyVision,    // 安全確認・視野拡大（左右確認ボーナス・検知距離）
        OneHandedSkill,  // 片手運転（Qキー解放・スマホ回避＆お手振りボーナス）
        LawShield        // 法令メンタル（違反許容上限UP・回復速度UP）
    }

    [Serializable]
    public class UpgradeDef
    {
        public UpgradeType type;
        public string nameJp;
        public string descJp;
        public int maxLevel;
        public int baseCostSP;
        public int costStepSP;
    }

    public static class CyclawDatabase
    {
        public static readonly Dictionary<ViolationType, ViolationDef> Violations = new Dictionary<ViolationType, ViolationDef>
        {
            [ViolationType.RedLight] = new ViolationDef
            {
                type = ViolationType.RedLight,
                titleJp = "信号無視",
                points = 3,
                tier = CardTier.RedViolation,
                fineYen = 6000,
                lawArticle = "道路交通法 第7条",
                tsukkomiJp = "赤は止まれって幼稚園から習ったでしょ！青まで待とう！"
            },
            [ViolationType.StopSign] = new ViolationDef
            {
                type = ViolationType.StopSign,
                titleJp = "一時停止無視",
                points = 2,
                tier = CardTier.BlueTicket,
                fineYen = 5000,
                lawArticle = "道路交通法 第43条",
                tsukkomiJp = "徐行はセーフじゃない！停止線の手前でタイヤを完全に止めよう！"
            },
            [ViolationType.WrongSide] = new ViolationDef
            {
                type = ViolationType.WrongSide,
                titleJp = "右側通行（逆走）",
                points = 1,
                tier = CardTier.YellowWarning,
                fineYen = 6000,
                lawArticle = "道路交通法 第17条・18条",
                tsukkomiJp = "ここは日本！自転車は車道の『左側』を走るのがルール！"
            },
            [ViolationType.SidewalkSpeed] = new ViolationDef
            {
                type = ViolationType.SidewalkSpeed,
                titleJp = "歩道の高速走行",
                points = 1,
                tier = CardTier.YellowWarning,
                fineYen = 3000,
                lawArticle = "道路交通法 第63条の4第2項",
                tsukkomiJp = "歩道は歩行者優先！Ctrlで徐行するかShiftで降りて押そう！"
            },
            [ViolationType.NoHeadlight] = new ViolationDef
            {
                type = ViolationType.NoHeadlight,
                titleJp = "無灯火運転（夜間）",
                points = 2,
                tier = CardTier.BlueTicket,
                fineYen = 5000,
                lawArticle = "道路交通法 第52条",
                tsukkomiJp = "忍者じゃないんだから夜はLキーでライト点けて！"
            },
            [ViolationType.PedestrianObstruction] = new ViolationDef
            {
                type = ViolationType.PedestrianObstruction,
                titleJp = "横断歩道・歩行者妨害",
                points = 2,
                tier = CardTier.BlueTicket,
                fineYen = 6000,
                lawArticle = "道路交通法 第38条",
                tsukkomiJp = "歩行者が渡ってるよ！徐行か一時停止で譲るのがスマート！"
            },
            [ViolationType.PhoneDistraction] = new ViolationDef
            {
                type = ViolationType.PhoneDistraction,
                titleJp = "ながらスマホ運転",
                points = 2,
                tier = CardTier.BlueTicket,
                fineYen = 12000,
                lawArticle = "道路交通法 第71条第5号の5",
                tsukkomiJp = "走行中のスマホ確認は超危険＆高額青切符！止まってから見よう！"
            },
            [ViolationType.BellAbuse] = new ViolationDef
            {
                type = ViolationType.BellAbuse,
                titleJp = "ベルの乱用",
                points = 1,
                tier = CardTier.YellowWarning,
                fineYen = 3000,
                lawArticle = "道路交通法 第54条",
                tsukkomiJp = "歩行者にチリンチリン連打はNG！危険回避の時だけ鳴らそう！"
            },
            [ViolationType.Collision] = new ViolationDef
            {
                type = ViolationType.Collision,
                titleJp = "危険衝突（安全運転義務違反）",
                points = 3,
                tier = CardTier.RedViolation,
                fineYen = 6000,
                lawArticle = "道路交通法 第70条",
                tsukkomiJp = "ぶつかったー！ブレーキと車間距離はしっかり確保して！"
            },
            [ViolationType.Zigzag] = new ViolationDef
            {
                type = ViolationType.Zigzag,
                titleJp = "蛇行運転（安全運転義務違反）",
                points = 1,
                tier = CardTier.YellowWarning,
                fineYen = 6000,
                lawArticle = "道路交通法 第70条",
                tsukkomiJp = "F1のタイヤ温めじゃないんだから真っ直ぐ走って！"
            }
            ,
            [ViolationType.EmergencyBlock] = new ViolationDef
            {
                type = ViolationType.EmergencyBlock,
                titleJp = "緊急車妨害",
                points = 1,
                tier = CardTier.BlueTicket,
                fineYen = 0, // amount for bicycles not confirmed in an official list
                lawArticle = "道路交通法 第40条（緊急自動車の優先）",
                tsukkomiJp = "サイレンが聞こえたら 左に寄って止まる！ 命がかかってるよ！"
            }
        };

        public static readonly StageDef[] Stages = new[]
        {
            new StageDef
            {
                index = 0,
                nameJp = "STAGE 1：ご近所デビュー",
                subtitleJp = "東京工学院 → 丸源ラーメン前（ショート）",
                destinationJp = "丸源ラーメン小金井店",
                targetLandmarkName = "STAGE1_Landmark_MarugenRamen_RoadSign_Pole",
                approxDistanceMeters = 360f,
                timeLimitSeconds = 140f,
                isNightMode = false,
                hasComplexIntersections = false,
                hasPolicePatrol = false,
                hasPhoneTemptation = false,
                hasGagHazards = true,
                baseRewardSP = 120,
                unlockBannerJp = "次ステージ解放：複雑な信号交差点＆ながらスマホ誘惑！",
                descriptionJp = "学校周辺までの短距離コース。左側通行・一時停止（Eで左右確認）・飛び出し猫に注意！"
            },
            new StageDef
            {
                index = 1,
                nameJp = "STAGE 2：東八交差点チャレンジ",
                subtitleJp = "東京工学院 → ファミリーマート小金井店",
                destinationJp = "ファミリーマート前",
                targetLandmarkName = "STAGE1_Landmark_FamilyMart_Sign_Pole",
                approxDistanceMeters = 620f,
                timeLimitSeconds = 230f,
                isNightMode = false,
                hasComplexIntersections = true,
                hasPolicePatrol = false,
                hasPhoneTemptation = true,
                hasGagHazards = true,
                baseRewardSP = 200,
                unlockBannerJp = "強制解放：夜モード（無灯火アウト＆街灯ライト）！",
                descriptionJp = "複雑な信号交差点＆通行車両が解放！目の前で赤になる信号とスマホ通知の誘惑に耐えろ！"
            },
            new StageDef
            {
                index = 2,
                nameJp = "STAGE 3：夜の小金井・マックへ急げ",
                subtitleJp = "東京工学院 → マクドナルド小金井店（夜モード）",
                destinationJp = "マクドナルド小金井店",
                targetLandmarkName = "STAGE1_GOAL_McDonalds_Building",
                approxDistanceMeters = 860f,
                timeLimitSeconds = 300f,
                isNightMode = true,
                hasComplexIntersections = true,
                hasPolicePatrol = false,
                hasPhoneTemptation = true,
                hasGagHazards = true,
                baseRewardSP = 320,
                unlockBannerJp = "最終試験解放：武蔵小金井駅ロータリー＆パトカー巡回！",
                descriptionJp = "【夜モード強制解放】Lキーでライトを点灯しないと即・無灯火青切符！夜の小金井を安全走破！"
            },
            new StageDef
            {
                index = 3,
                nameJp = "STAGE 4：最終試験・武蔵小金井駅",
                subtitleJp = "東京工学院 → 武蔵小金井駅 南口ロータリー",
                destinationJp = "武蔵小金井駅 南口",
                targetLandmarkName = "Station_SouthRotary",
                route = 1,
                approxDistanceMeters = 1800f,
                timeLimitSeconds = 540f,
                isNightMode = false,
                hasComplexIntersections = true,
                hasPolicePatrol = true,
                hasPhoneTemptation = true,
                hasGagHazards = true,
                baseRewardSP = 500,
                unlockBannerJp = "次ステージ解放：夜の東八道路で おつかい！",
                descriptionJp = "小金井街道を北上し駅ロータリーを目指す！パトカー巡回の中、違反ゼロを目指せ！"
            },
            new StageDef
            {
                index = 4,
                nameJp = "STAGE 5：夜のおつかい・東八道路",
                subtitleJp = "東京工学院 → セブン-イレブン 小金井東八貫井南店（夜）",
                destinationJp = "セブン-イレブン東八店",
                targetLandmarkName = "",
                route = 2,
                approxDistanceMeters = 510f,
                timeLimitSeconds = 300f,
                isNightMode = true,
                hasComplexIntersections = true,
                hasPolicePatrol = true,
                hasPhoneTemptation = true,
                hasGagHazards = true,
                baseRewardSP = 450,
                unlockBannerJp = "全ステージ制覇！ 小金井・模範サイクルマスター！",
                descriptionJp = "車の多い東八道路へ左折！ 救急車・清掃車・工事をさばき、お店に入る前は歩道の手前で一時停止！"
            }
        };

        /// <summary>No timer, no arrest: the whole town with living rules. Night can be switched with N.</summary>
        public static readonly StageDef FreeRoam = new StageDef
        {
            index = 5, nameJp = "フリーライド", subtitleJp = "小金井じゅうを自由に走ろう", destinationJp = "小金井", targetLandmarkName = "", approxDistanceMeters = 0f,
            timeLimitSeconds = float.MaxValue, hasComplexIntersections = true, hasPolicePatrol = true, hasGagHazards = true, unlockBannerJp = "", descriptionJp = ""
        };

        public static readonly CharacterDef[] Characters = new[]
        {
            new CharacterDef
            {
                id = 0,
                nameJp = "タクミ",
                roleJp = "工学院の通学生",
                perkJp = "バランス型：クセがなく扱いやすい基本ライダー",
                unlockCostSP = 0,
                jacketColor = CyclawPalette.CharTakumi,
                accentColor = CyclawPalette.BrandCream,
                speedMult = 1.0f,
                brakeMult = 1.0f,
                bonusMaxViolationPts = 0,
                safePointMult = 1.0f,
                startsWithOneHandBonus = false
            },
            new CharacterDef
            {
                id = 1,
                nameJp = "ミサキ",
                roleJp = "安全第一ライダー",
                perkJp = "違反許容+1pt ＆ ブレーキ性能+20%（初心者に最強）",
                unlockCostSP = 0,
                jacketColor = CyclawPalette.CharMisaki,
                accentColor = CyclawPalette.HelmetWhite,
                speedMult = 0.96f,
                brakeMult = 1.2f,
                bonusMaxViolationPts = 1,
                safePointMult = 1.15f,
                startsWithOneHandBonus = false
            },
            new CharacterDef
            {
                id = 2,
                nameJp = "ケンジ",
                roleJp = "剛脚スプリンター",
                perkJp = "最高速＆加速+18%（タイムアタック向け！止まりすぎ注意）",
                unlockCostSP = 120,
                jacketColor = CyclawPalette.CharKenji,
                accentColor = CyclawPalette.AccentGold,
                speedMult = 1.18f,
                brakeMult = 0.95f,
                bonusMaxViolationPts = 0,
                safePointMult = 1.1f,
                startsWithOneHandBonus = false
            },
            new CharacterDef
            {
                id = 3,
                nameJp = "マスター・コガネイ",
                roleJp = "伝説の法令遵守王",
                perkJp = "安全ポイント+35% ＆ 最初から片手運転の達人！",
                unlockCostSP = 280,
                jacketColor = CyclawPalette.CharMaster,
                accentColor = CyclawPalette.BrandBlue,
                speedMult = 1.08f,
                brakeMult = 1.15f,
                bonusMaxViolationPts = 1,
                safePointMult = 1.35f,
                startsWithOneHandBonus = true
            }
        };

        public static readonly UpgradeDef[] Upgrades = new[]
        {
            new UpgradeDef
            {
                type = UpgradeType.LegStrength,
                nameJp = "脚力トレーニング",
                descJp = "ペダル加速＆最高速アップ（Lv毎に+6%）",
                maxLevel = 5,
                baseCostSP = 60,
                costStepSP = 55
            },
            new UpgradeDef
            {
                type = UpgradeType.BrakeMastery,
                nameJp = "ブレーキパッド強化",
                descJp = "制動力アップ！突然の赤信号や猫の飛び出しでもピタッと停止",
                maxLevel = 5,
                baseCostSP = 50,
                costStepSP = 45
            },
            new UpgradeDef
            {
                type = UpgradeType.SafetyVision,
                nameJp = "安全確認・視野Lv",
                descJp = "Eキー左右確認の有効範囲＆獲得安全ポイント(SP)が大幅アップ",
                maxLevel = 5,
                baseCostSP = 55,
                costStepSP = 50
            },
            new UpgradeDef
            {
                type = UpgradeType.OneHandedSkill,
                nameJp = "手信号マスター",
                descJp = "Qキー解放！停止・右左折の前に手信号でボーナス（法53条）。Lvでふらつき減少",
                maxLevel = 3,
                baseCostSP = 90,
                costStepSP = 80
            },
            new UpgradeDef
            {
                type = UpgradeType.LawShield,
                nameJp = "優良ライダー免許",
                descJp = "違反ポイント許容上限+1 ＆ 安全走行時のポイント回復速度UP",
                maxLevel = 3,
                baseCostSP = 100,
                costStepSP = 95
            }
        };
    }

    public enum WardrobeSlot { Jacket, Accent, Shorts, Shoes, Helmet, Hair, Bike }

    /// <summary>What the player looks like. Independent of the rider type (the stats), saved per body.</summary>
    public static class CyclawWardrobe
    {
        public static readonly (WardrobeSlot slot, string nameJp, string[] colours)[] Slots =
        {
            (WardrobeSlot.Jacket, "ジャケット", new[] { "#2F7BE0", "#FF6F91", "#E8463C", "#FFB52E", "#2FA866", "#8A63D2", "#F4F2EC", "#323947" }),
            (WardrobeSlot.Accent, "さし色", new[] { "#FFC531", "#2A3654", "#F8F6F0", "#E8463C", "#35B6A8", "#FF8FB1", "#6EC1FF", "#23272F" }),
            (WardrobeSlot.Shorts, "ズボン", new[] { "#2A3654", "#4B515C", "#C9B48F", "#7A5A3C", "#39704F", "#8C2F3C", "#F0EDE4", "#23272F" }),
            (WardrobeSlot.Shoes, "くつ", new[] { "#E8463C", "#35B6A8", "#F8F6F0", "#2F7BE0", "#FFB52E", "#FF6F91", "#5FBF4A", "#2B3038" }),
            (WardrobeSlot.Helmet, "ヘルメット", new[] { "#F6F7F9", "#2F7BE0", "#FF6F91", "#FFC531", "#E8463C", "#35B6A8", "#8A63D2", "#2B3038" }),
            (WardrobeSlot.Hair, "かみ", new[] { "#4A2E22", "#7A3F2A", "#231D22", "#B5713A", "#E3B45C", "#8E8A88", "#C4506A", "#3E5F9E" }),
            (WardrobeSlot.Bike, "自転車", new[] { "#2F7BE0", "#FF6F91", "#E8463C", "#FFB52E", "#2FA866", "#8A63D2", "#F4F2EC", "#2B3038" }),
        };
        private static readonly int[] BoyDefault = { 0, 0, 0, 0, 0, 0, 0 }, GirlDefault = { 1, 1, 0, 1, 0, 1, 1 };

        public static bool Girl
        {
            get => PlayerPrefs.GetInt("Cyclaw_Look_Girl", 0) == 1;
            set { PlayerPrefs.SetInt("Cyclaw_Look_Girl", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        private static string Key(WardrobeSlot s) => $"Cyclaw_Look_{(Girl ? "G" : "B")}_{s}";
        public static int Get(WardrobeSlot s) => Mathf.Clamp(PlayerPrefs.GetInt(Key(s), (Girl ? GirlDefault : BoyDefault)[(int)s]), 0, 7);
        public static void Set(WardrobeSlot s, int i) { PlayerPrefs.SetInt(Key(s), i); PlayerPrefs.Save(); }
        public static Color Colour(WardrobeSlot s) => CyclawPalette.Hex(Slots[(int)s].colours[Get(s)]);

        /// <summary>Paint of the bike being ridden: the first bike uses the wardrobe colour, shop bikes keep their own until repainted (-1).</summary>
        public static int BikePaint(int bike) => bike == 0 ? Get(WardrobeSlot.Bike) : PlayerPrefs.GetInt("Cyclaw_BikePaint_" + bike, -1);
        public static void SetBikePaint(int bike, int i)
        {
            if (bike == 0) { Set(WardrobeSlot.Bike, i); return; }
            PlayerPrefs.SetInt("Cyclaw_BikePaint_" + bike, BikePaint(bike) == i ? -1 : i);
            PlayerPrefs.Save();
        }

        public static void Shuffle()
        {
            foreach (var s in Slots) PlayerPrefs.SetInt(Key(s.slot), UnityEngine.Random.Range(0, 8));
            if (Get(WardrobeSlot.Accent) == 2 && Get(WardrobeSlot.Jacket) == 6) PlayerPrefs.SetInt(Key(WardrobeSlot.Accent), 0);
            PlayerPrefs.Save();
        }

        public static CharacterLook Look()
        {
            var l = CharacterLook.Default;
            l.detailed = true; l.girl = Girl; l.gear = HeadGear.Helmet; l.backpack = true;
            l.top = Colour(WardrobeSlot.Jacket); l.trim = Colour(WardrobeSlot.Accent); l.bottom = Colour(WardrobeSlot.Shorts); l.shoes = Colour(WardrobeSlot.Shoes);
            l.gearColor = Colour(WardrobeSlot.Helmet); l.gearTrim = Get(WardrobeSlot.Helmet) == 0 ? l.top : l.trim; l.hair = Colour(WardrobeSlot.Hair);
            l.socks = Girl ? Color.Lerp(l.bottom, CyclawPalette.Hex("#23272F"), 0.45f) : CyclawPalette.Hex("#F4F2EC");
            l.bag = l.trim; l.bagTrim = CyclawPalette.Hex("#3A3F4B");
            return l;
        }
    }

    /// <summary>A bicycle from the Asahi shop. Multipliers are relative to the first bike.</summary>
    public class BikeDef
    {
        public string id, nameJp, kindJp, descJp, paintHex;
        public int price;
        public float speed = 1f, accel = 1f, brake = 1f, turn = 1f, wheelbase = 1.12f;
    }

    public static class CyclawBikes
    {
        public static readonly BikeDef[] All =
        {
            new BikeDef { id = "", nameJp = "いつもの自転車", kindJp = "通学車", descJp = "学校に通う、なじみの一台。カゴつきで安定している。", paintHex = "#2F7BE0" },
            new BikeDef { id = "01_Mamachari_Deluxe", nameJp = "ママチャリ デラックス", kindJp = "シティ", price = 250, descJp = "籐カゴと両立スタンド。止まる・曲がるが やさしい。", paintHex = "#3FB08B", speed = 0.97f, accel = 1.02f, brake = 1.10f, turn = 1.08f },
            new BikeDef { id = "07_Beach_Cruiser", nameJp = "ビーチクルーザー", kindJp = "クルーザー", price = 380, descJp = "太いタイヤと大きなハンドル。のんびり走るのが似合う。", paintHex = "#0EA5E9", speed = 0.98f, accel = 0.97f, brake = 1.06f, turn = 1.10f, wheelbase = 1.22f },
            new BikeDef { id = "04_BMX_Street", nameJp = "ストリートBMX", kindJp = "BMX", price = 420, descJp = "小さな車輪で小回り抜群。出だしも速い。", paintHex = "#1D4ED8", speed = 0.96f, accel = 1.18f, brake = 1.06f, turn = 1.24f, wheelbase = 0.90f },
            new BikeDef { id = "08_Tokyo_Urban", nameJp = "トーキョー アーバン", kindJp = "街乗り", price = 560, descJp = "細身のクロモリに前キャリア。街で軽やか。", paintHex = "#7C1D36", speed = 1.04f, accel = 1.08f, brake = 1.05f, turn = 1.10f },
            new BikeDef { id = "05_Student_Crossbike", nameJp = "通学クロスバイク", kindJp = "クロス", price = 680, descJp = "ディスクブレーキと泥よけ。雨の日も通学まかせろ。", paintHex = "#1E3A5F", speed = 1.07f, accel = 1.07f, brake = 1.16f, turn = 1.05f, wheelbase = 1.17f },
            new BikeDef { id = "09_Vintage_Tourer", nameJp = "ビンテージ ツアラー", kindJp = "旅", price = 780, descJp = "革バッグを積んで遠くまで。スピードが落ちにくい。", paintHex = "#114B29", speed = 1.08f, accel = 1.02f, brake = 1.08f, turn = 1.04f },
            new BikeDef { id = "03_Mountain_Trail", nameJp = "マウンテン トレイル", kindJp = "MTB", price = 920, descJp = "前後サスペンション。段差に強く、ブレーキは最強。", paintHex = "#365314", speed = 1.03f, accel = 1.07f, brake = 1.22f, turn = 1.12f, wheelbase = 1.20f },
            new BikeDef { id = "06_Electric_Mamachari", nameJp = "電動アシスト ママチャリ", kindJp = "電動アシスト", price = 1100, descJp = "坂道も発進もラクラク。アシストは法律で時速24kmまで。", paintHex = "#C7A57E", speed = 1.00f, accel = 1.32f, brake = 1.10f, turn = 1.04f, wheelbase = 1.18f },
            new BikeDef { id = "02_Road_Racer", nameJp = "エアロ ロードレーサー", kindJp = "ロード", price = 1500, descJp = "いちばん速い。だからこそ、早めのブレーキを。", paintHex = "#C81E1E", speed = 1.15f, accel = 1.14f, brake = 1.10f, turn = 1.00f },
            new BikeDef { id = "10_Fat_Scrambler", nameJp = "ファット スクランブラー", kindJp = "スクランブラー", price = 1700, descJp = "極太タイヤとベンチシート。存在感なら誰にも負けない。", paintHex = "#23252A", speed = 1.06f, accel = 1.16f, brake = 1.18f, turn = 1.06f, wheelbase = 1.19f },
        };

        public static int Selected
        {
            get { int i = Mathf.Clamp(PlayerPrefs.GetInt("Cyclaw_Bike", 0), 0, All.Length - 1); return Owned(i) ? i : 0; }
            set { PlayerPrefs.SetInt("Cyclaw_Bike", value); PlayerPrefs.Save(); }
        }
        public static BikeDef Current => All[Selected];
        public static bool Owned(int i) => i == 0 || PlayerPrefs.GetInt("Cyclaw_BikeOwned_" + i, 0) == 1;
        public static int OwnedCount { get { int n = 0; for (int i = 0; i < All.Length; i++) if (Owned(i)) n++; return n; } }

        public static bool Buy(int i)
        {
            if (Owned(i) || CyclawSave.SafePoints < All[i].price) return false;
            CyclawSave.SafePoints -= All[i].price;
            PlayerPrefs.SetInt("Cyclaw_BikeOwned_" + i, 1);
            Selected = i;
            return true;
        }
    }

    public static class CyclawSave
    {
        private const string KeySP = "Cyclaw_SP";
        private const string KeyUnlockedStage = "Cyclaw_UnlockedStage";
        private const string KeySelectedChar = "Cyclaw_SelectedChar";
        private const string KeyCharUnlockPrefix = "Cyclaw_CharUnlocked_";
        private const string KeyUpgradePrefix = "Cyclaw_Upgrade_";
        private const string KeyZeroBadgePrefix = "Cyclaw_ZeroBadge_";
        private const string KeyBestTimePrefix = "Cyclaw_BestTime_";
        private const string KeyLawSeenPrefix = "Cyclaw_LawSeen_";

        public static int SafePoints
        {
            get => PlayerPrefs.GetInt(KeySP, 80); // Start with 80 SP so players can try an upgrade early!
            set { PlayerPrefs.SetInt(KeySP, Mathf.Max(0, value)); PlayerPrefs.Save(); }
        }

        public static int HighestUnlockedStage
        {
            // Saves from before course 5 existed: whoever has reached the station may ride it
            get => Mathf.Max(PlayerPrefs.GetInt(KeyUnlockedStage, 0), GetRank(3) != "" ? 4 : 0);
            set { PlayerPrefs.SetInt(KeyUnlockedStage, Mathf.Clamp(value, 0, CyclawDatabase.Stages.Length - 1)); PlayerPrefs.Save(); }
        }

        public static int SelectedCharacterId
        {
            get => PlayerPrefs.GetInt(KeySelectedChar, 0);
            set { PlayerPrefs.SetInt(KeySelectedChar, Mathf.Clamp(value, 0, CyclawDatabase.Characters.Length - 1)); PlayerPrefs.Save(); }
        }

        public static bool IsCharacterUnlocked(int id)
        {
            if (id < 0 || id >= CyclawDatabase.Characters.Length) return false;
            if (CyclawDatabase.Characters[id].unlockCostSP <= 0) return true;
            return PlayerPrefs.GetInt(KeyCharUnlockPrefix + id, 0) == 1;
        }

        public static void UnlockCharacter(int id)
        {
            PlayerPrefs.SetInt(KeyCharUnlockPrefix + id, 1);
            PlayerPrefs.Save();
        }

        public static int GetUpgradeLevel(UpgradeType t) => PlayerPrefs.GetInt(KeyUpgradePrefix + t, 0);

        public static void SetUpgradeLevel(UpgradeType t, int lvl)
        {
            PlayerPrefs.SetInt(KeyUpgradePrefix + t, lvl);
            PlayerPrefs.Save();
        }

        public static int GetUpgradeCost(UpgradeDef def)
        {
            int lvl = GetUpgradeLevel(def.type);
            return def.baseCostSP + lvl * def.costStepSP;
        }

        public static bool HasZeroViolationBadge(int stageIdx) => PlayerPrefs.GetInt(KeyZeroBadgePrefix + stageIdx, 0) == 1;

        public static void SetZeroViolationBadge(int stageIdx)
        {
            PlayerPrefs.SetInt(KeyZeroBadgePrefix + stageIdx, 1);
            PlayerPrefs.Save();
        }

        public static float GetBestTime(int stageIdx) => PlayerPrefs.GetFloat(KeyBestTimePrefix + stageIdx, 0f);

        public static void RecordBestTime(int stageIdx, float time)
        {
            float prev = GetBestTime(stageIdx);
            if (prev <= 0.01f || time < prev)
            {
                PlayerPrefs.SetFloat(KeyBestTimePrefix + stageIdx, time);
                PlayerPrefs.Save();
            }
        }

        public static string GetRank(int stageIdx) => PlayerPrefs.GetString("Cyclaw_Rank_" + stageIdx, "");

        public static void RecordRank(int stageIdx, string rank)
        {
            const string order = "CBAS";
            string old = GetRank(stageIdx);
            if (old != "" && order.IndexOf(old, StringComparison.Ordinal) >= order.IndexOf(rank, StringComparison.Ordinal)) return;
            PlayerPrefs.SetString("Cyclaw_Rank_" + stageIdx, rank);
            PlayerPrefs.Save();
        }

        public static bool IsLawSeen(ViolationType vt) => PlayerPrefs.GetInt(KeyLawSeenPrefix + vt, 0) == 1;

        public static void MarkLawExperienced(ViolationType vt)
        {
            PlayerPrefs.SetInt(KeyLawSeenPrefix + vt, 1);
            PlayerPrefs.Save();
        }

        public static int GetLawsExperiencedCount()
        {
            int c = 0;
            foreach (ViolationType vt in Enum.GetValues(typeof(ViolationType)))
                if (PlayerPrefs.GetInt(KeyLawSeenPrefix + vt, 0) == 1) c++;
            return c;
        }

        public static CharacterDef GetCurrentCharacter()
        {
            int id = SelectedCharacterId;
            return CyclawDatabase.Characters[Mathf.Clamp(id, 0, CyclawDatabase.Characters.Length - 1)];
        }
    }
}
