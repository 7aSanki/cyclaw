using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>A vehicle model with everything the traffic moves or lights up. Prefabs come from "Cyclaw/Import Vehicles".</summary>
    public class VehicleRig : MonoBehaviour
    {
        public Transform body;
        public Transform[] wheels = new Transform[0];
        public Renderer head, tail, sirenL, sirenR;
        public float length, width, height, wheelRadius;

        private static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
        /// <summary>What people in Koganei really drive: white, silver and black first.</summary>
        public static readonly string[] Paints = { "#F2F3F1", "#C2C7CC", "#2B2E34", "#F2F3F1", "#28324A", "#B4373D", "#E4D8C0", "#8FB1C6", "#8A9299", "#6D7F70", "#7A4B40", "#D9C36A" };

        public static VehicleRig Spawn(string id, Transform parent, string paint, bool night)
        {
            var g = Instantiate(Load(id), parent, false);
            g.name = "Model";
            var r = g.GetComponent<VehicleRig>();
            if (!string.IsNullOrEmpty(paint)) Paint(g, paint);
            r.Lights(night);
            return r;
        }

        /// <summary>One light mesh without moving parts, for car parks.</summary>
        public static GameObject Park(string id, Transform parent, Vector3 p, Quaternion q, string paint)
        {
            var g = Instantiate(Load("parked_" + id), p, q, parent);
            g.name = "ParkedCar";
            if (!string.IsNullOrEmpty(paint)) Paint(g, paint);
            return g;
        }

        private static GameObject Load(string id)
        {
            if (!Prefabs.TryGetValue(id, out var p) || p == null) Prefabs[id] = p = Resources.Load<GameObject>("Cyclaw/Vehicles/" + id);
            return p;
        }

        public static void Paint(GameObject g, string hex)
        {
            Material m = CyclawPalette.GetLitMaterial("CarPaint_" + hex.Substring(1), CyclawPalette.Hex(hex), 0.74f, 0.08f);
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                var l = r.sharedMaterials; bool hit = false;
                for (int i = 0; i < l.Length; i++) if (l[i] != null && l[i].name == "Veh_Paint") { l[i] = m; hit = true; }
                if (hit) r.sharedMaterials = l;
            }
        }

        public void Lights(bool night)
        {
            if (head != null) head.sharedMaterial = CyclawPalette.GetLitMaterial("CarHeadlamp", CyclawPalette.Hex("#FFF8E0"), 0.8f, 0f, CyclawPalette.HeadlightWarm * (night ? 4f : 0.35f));
        }
    }
}
