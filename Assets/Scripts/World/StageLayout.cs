using System.Collections.Generic;

namespace Cyclaw
{
    public enum SignalPlan { Cycle, TurnsRedOnApproach }

    public struct SignalSpec
    {
        public float stopS;      // metres from the start to the stop line
        public float crossS;     // centre of the pedestrian crossing
        public bool paintZebra;  // false where the Maya map already has the stripes
        public SignalPlan plan;
        /// <summary>Stop line of the oncoming side when the signal guards a whole junction (0 = single crossing). Its paint is part of the map.</summary>
        public float backS;
        /// <summary>Index of the junction name plate texture, -1 = none.</summary>
        public int plate;
        public SignalSpec(float stop, float cross, bool paint, SignalPlan p) { stopS = stop; crossS = cross; paintZebra = paint; plan = p; backS = 0f; plate = -1; }

        public static SignalSpec Junction(float stop, float cross, float back, int plate, SignalPlan p) =>
            new SignalSpec(stop, cross, false, p) { backS = back, plate = plate };

    }

    /// <summary>A real side road with through traffic: route distance where it meets lateral -10 m and +10 m.</summary>
    public struct CrossRoadSpec
    {
        public float leftS, rightS, laneOffset;
        public int signalIndex;
        public CrossRoadSpec(float l, float r, float o, int sig) { leftS = l; rightS = r; laneOffset = o; signalIndex = sig; }
    }

    /// <summary>
    /// Where every rule sits on the real Koganei map. Distances were measured on the map meshes
    /// (zebra crossings, junction surfaces and side streets), so signals stand at real junctions and
    /// 「止まれ」 lines stand at real side-street mouths.
    /// </summary>
    public class StageLayout
    {
        public readonly List<SignalSpec> signals = new List<SignalSpec>();
        public readonly List<CrossRoadSpec> crossRoads = new List<CrossRoadSpec>();
        public float[] stops, crossings, cats;
        /// <summary>Events: road works, refuse collection, where a siren starts (odd = fire engine), balls rolling into the road.</summary>
        public float[] works = new float[0], trash = new float[0], sirens = new float[0], balls = new float[0];
        /// <summary>Where the rider leaves the road across a pavement (-1 = nowhere).</summary>
        public float driveway = -1f;
        public int carsSameWay, carsOncoming;

        /// <summary>Same streets without hazards, for the world behind the menus.</summary>
        public static StageLayout ForMenu(StageLayout l)
        {
            l.cats = l.stops = l.works = l.trash = l.sirens = l.balls = new float[0];
            l.carsSameWay = 0;   // the title camera rides in that lane
            return l;
        }

        private const SignalPlan OnApproach = SignalPlan.TurnsRedOnApproach, Cyc = SignalPlan.Cycle;

        /// <summary>Courses 1-5 (0-4). Stop signs stand only at junctions without a signal.</summary>
        public static StageLayout For(int stage)
        {
            var l = new StageLayout();
            if (stage < 3)
            {
                // Campus -> Kaido x Shin-Koganei junction (150 m) -> Tohachi junction (302-338 m) -> along Route 248
                l.signals.Add(new SignalSpec(144f, 148.5f, true, stage == 0 ? OnApproach : Cyc));
                l.signals.Add(new SignalSpec(297.5f, 303f, false, stage == 1 ? OnApproach : Cyc));
                l.signals.Add(new SignalSpec(594f, 599.7f, false, OnApproach));
                l.signals.Add(new SignalSpec(763.5f, 769.4f, false, Cyc));
                l.crossRoads.Add(new CrossRoadSpec(322.5f, 317f, 7.4f, 1));
                l.stops = stage == 0 ? new[] { 36f } : stage == 1 ? new[] { 445f } : new[] { 656f };
                l.crossings = stage == 0 ? new[] { 98f } : stage == 1 ? new[] { 98f, 540f } : new[] { 98f, 400f, 710f };
                l.cats = stage == 0 ? new[] { 262f } : stage == 1 ? new[] { 208f, 500f } : new[] { 208f, 820f };
                l.trash = stage == 0 ? new[] { 212f } : stage == 1 ? new float[0] : new[] { 362f };
                l.works = stage == 0 ? new float[0] : stage == 1 ? new[] { 385f } : new[] { 540f };
                l.sirens = stage == 0 ? new float[0] : stage == 1 ? new[] { 170f } : new[] { 160f };
                l.balls = stage == 1 ? new[] { 250f } : stage == 2 ? new[] { 262f } : new float[0];
                l.carsSameWay = stage == 0 ? 1 : 3;
                l.carsOncoming = stage == 0 ? 2 : 4;
            }
            else if (stage == 3)
            {
                Kaido(l, false);
                l.stops = new[] { 751f, 1265f };
                l.crossings = new[] { 98f, 480f, 820f, 1030f, 1270f, 1410f };
                l.cats = new[] { 208f, 608f, 1500f };
                l.works = new[] { 1070f };
                l.trash = new[] { 545f, 1345f };
                l.sirens = new[] { 850f };
                l.balls = new[] { 700f, 1210f };
                l.carsSameWay = 4;
                l.carsOncoming = 5;
            }
            else
            {
                // Campus -> left turn into Tohachi-doro -> jumbo 7-Eleven (signal at the real junction beside the shop)
                l.signals.Add(new SignalSpec(144f, 148.5f, true, Cyc));
                l.signals.Add(new SignalSpec(297.5f, 303f, false, OnApproach));
                Tohachi(l, OnApproach);
                l.stops = new[] { 36f };
                l.crossings = new[] { 98f, 356f };
                l.cats = new[] { 208f };
                l.balls = new[] { 258f };
                l.sirens = new[] { 165f };
                l.works = new[] { 415f };
                l.carsSameWay = 4;
                l.carsOncoming = 5;
            }
            return l;
        }

        private static void Kaido(StageLayout l, bool free)
        {
            // Koganei Kaido all the way north to the station rotary, with its six real signals (OpenStreetMap positions)
            SignalPlan red = free ? Cyc : OnApproach;
            l.signals.Add(new SignalSpec(144f, 148.5f, true, Cyc));
            l.signals.Add(SignalSpec.Junction(372.6f, 375.7f, 432.0f, 0, red));    // 前原交番前 (Tohachi-doro)
            l.signals.Add(SignalSpec.Junction(628.7f, 631.8f, 648.0f, 1, Cyc));    // 前原町五丁目
            l.signals.Add(SignalSpec.Junction(915.8f, 918.9f, 948.0f, 2, red));    // 前原小入口
            l.signals.Add(SignalSpec.Junction(1123.9f, 1127.0f, 1150.8f, 3, Cyc)); // 前原坂下
            l.signals.Add(SignalSpec.Junction(1562.1f, 1565.2f, 1583.6f, 4, red)); // 前原坂上
            l.signals.Add(SignalSpec.Junction(1696.1f, 1699.2f, 1714.5f, 5, Cyc)); // 小金井駅南口
            l.crossRoads.Add(new CrossRoadSpec(391.5f, 407f, 6.5f, 1));
        }

        private static void Tohachi(StageLayout l, SignalPlan plan)
        {
            l.signals.Add(new SignalSpec(TohachiStop, TohachiStop + 4.4f, true, plan));
            l.driveway = TohachiDriveway;
        }

        /// <summary>Course 5 distances on Tohachi-doro: stop line at the junction beside the shop, and the kerb before its car park.</summary>
        public const float TohachiStop = 451f, TohachiDriveway = 483f;

        /// <summary>The same streets for free roam. Shared pieces belong to course 0 only, so nothing exists twice.</summary>
        public static StageLayout Free(int course)
        {
            var l = For(course == 0 ? 2 : course == 1 ? 3 : 4);
            for (int i = 0; i < l.signals.Count; i++) { var g = l.signals[i]; g.plan = Cyc; l.signals[i] = g; }
            float from = course == 0 ? 0f : course == 1 ? 175f : 330f;
            float[] Cut(float[] a) { var k = new List<float>(); foreach (float v in a) if (v >= from) k.Add(v); return k.ToArray(); }
            l.signals.RemoveAll(g => g.stopS < from);
            if (course == 0) { l.stops = new[] { 36f, 656f }; /* a real signal stands at the 445 m corner */ l.crossings = new[] { 98f, 400f, 710f }; l.sirens = new[] { 420f }; l.trash = new[] { 212f, 362f }; }
            l.stops = Cut(l.stops); l.crossings = Cut(l.crossings); l.cats = Cut(l.cats); l.works = Cut(l.works); l.trash = Cut(l.trash); l.sirens = Cut(l.sirens); l.balls = Cut(l.balls);
            return l;
        }
    }
}
