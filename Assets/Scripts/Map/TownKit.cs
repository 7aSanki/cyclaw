using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Ready-made buildings and street furniture from asset packs (Assets/ThirdParty, not in the public repository).
    /// The town works without it: every house then uses the procedural look.
    /// </summary>
    public class TownKit : ScriptableObject
    {
        [Serializable] public class Building { public string name; public GameObject prefab; public float w, d, h; public int floors; public bool shop, home; }
        [Serializable] public class Prop { public string id; public GameObject prefab; public Vector3 size; }

        public Building[] buildings = new Building[0];
        public Prop[] props = new Prop[0];
        public Material[] glow = new Material[0];

        /// <summary>Order is part of the baked town file: only add at the end.</summary>
        public static readonly string[] PropIds =
        {
            "vending_red", "vending_blue", "vending_green", "vending_white", "phone", "garbage_station", "bicycle_shelter", "mirror_round", "security_light",
            "pot_flower_red", "pot_flower_yellow", "pot_flower_purple", "pot_foliage", "pot_shelf", "planter", "azalea", "cone", "bike_black", "bike_silver", "bike_child",
            "kei_truck", "kei_wagon_beige", "kei_wagon_silver", "kei_wagon_white", "sign_dental", "sign_parking", "menu_ramen", "recycle_bin", "beer_crates",
            "torii", "stone_lantern", "machiya", "stall_takoyaki", "stall_yakisoba", "stall_kakigori", "stall_kingyo", "stall_shateki", "yagura", "taiko", "lantern_string",
            "koori_nobori", "long_table", "crate_stool", "billboard", "water_tank", "ac_rack", "water_tower", "tree_ginkgo", "tree_keyaki", "tree_sakura"
        };
        public static int Index(string id) => Array.IndexOf(PropIds, id);

        private Dictionary<string, Prop> _map;
        public Prop Find(string id)
        {
            if (_map == null) { _map = new Dictionary<string, Prop>(); foreach (var p in props) _map[p.id] = p; }
            return _map.TryGetValue(id, out var r) ? r : null;
        }

        public void SetNight(bool night)
        {
            foreach (var m in glow)
            {
                if (m == null) continue;
                if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", night ? 2f : 0f);
                else m.SetColor("_EmissionColor", night ? Color.white * 1.25f : Color.black);
            }
        }

        /// <summary>The building that suits a surveyed footprint (w along the street, d away from it), or null.</summary>
        public Building Match(float w, float d, int floors, bool shop, int seed, out Vector3 scale)
        {
            scale = Vector3.one;
            Building a = null, b = null, c = null; float sa = 99f, sb = 99f, sc = 99f;
            foreach (var e in buildings)
            {
                float x = w / e.w, z = d / e.d;
                if (x < 0.74f || x > 1.28f || z < 0.74f || z > 1.28f || x / z > 1.38f || z / x > 1.38f) continue;
                int df = Mathf.Abs(e.floors - floors);
                if (df > (floors <= 3 ? 1 : 3)) continue;
                float s = Mathf.Abs(Mathf.Log(x)) + Mathf.Abs(Mathf.Log(z)) + df * 0.12f + (shop != e.shop ? shop ? 0.35f : 0.6f : 0f) + ((seed * 31 + e.name.Length * 17 + e.name[e.name.Length - 1]) % 23) * 0.012f;
                if (s < sa) { c = b; sc = sb; b = a; sb = sa; a = e; sa = s; } else if (s < sb) { c = b; sc = sb; b = e; sb = s; } else if (s < sc) { c = e; sc = s; }
            }
            var pick = a;
            if (c != null && seed % 3 == 2 && sc < sa + 0.25f) pick = c; else if (b != null && seed % 3 == 1 && sb < sa + 0.25f) pick = b;
            if (pick == null) return null;
            float sx = w / pick.w, sz = d / pick.d;
            scale = new Vector3(sx, Mathf.Clamp(Mathf.Sqrt(sx * sz), 0.92f, 1.08f), sz);
            return pick;
        }
    }
}
