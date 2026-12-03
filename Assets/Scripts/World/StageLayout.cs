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
        public float[] stops, crossings, cats, coneZones;
        public int carsSameWay, carsOncoming;

        /// <summary>Same streets without hazards, for the world behind the menus.</summary>
        public static StageLayout ForMenu(StageLayout l)
        {
            l.cats = l.coneZones = l.stops = new float[0];
            l.carsSameWay = 0;   // the title camera rides in that lane
            return l;
        }

        public static StageLayout For(int stage)
        {
            var l = new StageLayout();
            const SignalPlan red = SignalPlan.TurnsRedOnApproach, cyc = SignalPlan.Cycle;
            if (stage < 3)
            {
                // Campus -> Kaido x Shin-Koganei junction (150 m) -> Tohachi junction (302-338 m) -> south on Route 248
                l.signals.Add(new SignalSpec(144f, 148.5f, true, stage == 0 ? red : cyc));
                l.signals.Add(new SignalSpec(297.5f, 303f, false, stage == 1 ? red : cyc));
                l.signals.Add(new SignalSpec(594f, 599.7f, false, red));
                l.signals.Add(new SignalSpec(763.5f, 769.4f, false, cyc));
                l.crossRoads.Add(new CrossRoadSpec(322.5f, 317f, 7.4f, 1));
                l.stops = stage == 0 ? new[] { 50f, 254f } : stage == 1 ? new[] { 50f, 254f, 446f } : new[] { 254f, 446f, 657f };
                l.crossings = stage == 0 ? new[] { 98f } : stage == 1 ? new[] { 98f, 400f, 540f } : new[] { 98f, 400f, 710f };
                l.cats = stage == 0 ? new[] { 208f } : stage == 1 ? new[] { 208f, 490f } : new[] { 208f, 520f, 820f };
                l.coneZones = stage == 0 ? new float[0] : stage == 1 ? new[] { 372f } : new[] { 372f, 560f };
                l.carsSameWay = stage == 0 ? 0 : 3;
                l.carsOncoming = stage == 0 ? 0 : 4;
            }
            else
            {
                // Koganei Kaido all the way north to the station rotary, with its six real signals (OpenStreetMap positions)
                l.signals.Add(new SignalSpec(144f, 148.5f, true, cyc));
                l.signals.Add(SignalSpec.Junction(372.6f, 375.7f, 432.0f, 0, red));    // 前原交番前 (Tohachi-doro)
                l.signals.Add(SignalSpec.Junction(628.7f, 631.8f, 648.0f, 1, cyc));    // 前原町五丁目
                l.signals.Add(SignalSpec.Junction(915.8f, 918.9f, 948.0f, 2, red));    // 前原小入口
                l.signals.Add(SignalSpec.Junction(1123.9f, 1127.0f, 1150.8f, 3, cyc)); // 前原坂下
                l.signals.Add(SignalSpec.Junction(1562.1f, 1565.2f, 1583.6f, 4, red)); // 前原坂上
                l.signals.Add(SignalSpec.Junction(1696.1f, 1699.2f, 1714.5f, 5, cyc)); // 小金井駅南口
                l.crossRoads.Add(new CrossRoadSpec(391.5f, 407f, 6.5f, 1));
                l.stops = new[] { 50f, 268f, 565f, 688f, 753f, 1169f, 1603f, 1659f };
                l.crossings = new[] { 98f, 480f, 820f, 1030f, 1270f, 1410f };
                l.cats = new[] { 208f, 608f, 985f, 1325f };
                l.coneZones = new[] { 525f, 1080f, 1638f };
                l.carsSameWay = 4;
                l.carsOncoming = 5;
            }
            return l;
        }
    }
}
