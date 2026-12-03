using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cyclaw.EditorTools
{
    /// <summary>Builds skinned Unity meshes from the raw files written by Tools/Character/sculpt.py.</summary>
    public static class CyclawCharacterImport
    {
        private const string Asset = "Assets/Resources/Cyclaw/Character/CharacterSet.asset";
        private static string Raw => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Tools/Character/build");

        [MenuItem("Cyclaw/Import Character Meshes")]
        public static void Run()
        {
            if (!Directory.Exists(Raw)) { Debug.LogError("[Character] Run Tools/Character/sculpt.py first: " + Raw); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(Asset));
            AssetDatabase.DeleteAsset(Asset);
            var set = ScriptableObject.CreateInstance<CyclawCharacterSet>();
            AssetDatabase.CreateAsset(set, Asset);
            Matrix4x4[] bind = ChunkyCharacter.RestBindPoses();
            var list = new List<Mesh>();
            foreach (string f in Directory.GetFiles(Raw, "*.bytes"))
            {
                Mesh m = Read(f, bind);
                AssetDatabase.AddObjectToAsset(m, set);
                list.Add(m);
            }
            set.meshes = list.ToArray();
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Character] Imported {list.Count} meshes.");
        }

        private static Mesh Read(string file, Matrix4x4[] bind)
        {
            using var r = new BinaryReader(File.OpenRead(file));
            int nv = r.ReadInt32(), ni = r.ReadInt32();
            Vector3[] V3() { var a = new Vector3[nv]; for (int i = 0; i < nv; i++) a[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); return a; }
            Vector3[] p = V3(), n = V3();
            var uv = new Vector2[nv]; for (int i = 0; i < nv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var c = new Color[nv]; for (int i = 0; i < nv; i++) c[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), 1);
            var bw = new BoneWeight[nv];
            for (int i = 0; i < nv; i++) { bw[i].boneIndex0 = r.ReadInt32(); bw[i].boneIndex1 = r.ReadInt32(); bw[i].boneIndex2 = r.ReadInt32(); bw[i].boneIndex3 = r.ReadInt32(); }
            for (int i = 0; i < nv; i++) { bw[i].weight0 = r.ReadSingle(); bw[i].weight1 = r.ReadSingle(); bw[i].weight2 = r.ReadSingle(); bw[i].weight3 = r.ReadSingle(); }
            var t = new int[ni]; for (int i = 0; i < ni; i++) t[i] = r.ReadInt32();
            var m = new Mesh { name = Path.GetFileNameWithoutExtension(file), indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = p; m.normals = n; m.uv = uv; m.colors = c; m.boneWeights = bw; m.bindposes = bind; m.triangles = t;
            // Unity is left-handed: the sculpt's winding is checked against its own normals
            Vector3 fn = Vector3.zero; float agree = 0f;
            for (int i = 0; i < ni; i += 300) { fn = Vector3.Cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]); agree += Vector3.Dot(fn, n[t[i]]); }
            if (agree < 0f) { for (int i = 0; i < ni; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.triangles = t; }
            m.RecalculateBounds();
            MeshUtility.Optimize(m);
            return m;
        }
    }
}
