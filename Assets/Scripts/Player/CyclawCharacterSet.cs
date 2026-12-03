using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>All sculpted character meshes in one binary asset (made by Tools/Character/sculpt.py + "Cyclaw/Import Character Meshes").</summary>
    [PreferBinarySerialization]
    public class CyclawCharacterSet : ScriptableObject
    {
        public Mesh[] meshes;
        private Dictionary<string, Mesh> _map;
        private static CyclawCharacterSet _instance;

        public static CyclawCharacterSet Instance => _instance != null ? _instance : _instance = Resources.Load<CyclawCharacterSet>("Cyclaw/Character/CharacterSet");

        public Mesh Get(string name)
        {
            if (_map == null)
            {
                _map = new Dictionary<string, Mesh>();
                foreach (var m in meshes) if (m != null) _map[m.name] = m;
            }
            return _map.TryGetValue(name, out Mesh r) ? r : null;
        }
    }
}
