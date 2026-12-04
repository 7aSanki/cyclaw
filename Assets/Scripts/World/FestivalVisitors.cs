using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>People standing and dancing at the summer festival; they exist only while the rider is near.</summary>
    public class FestivalVisitors : MonoBehaviour
    {
        public float radius = 11f;
        private readonly List<(ChunkyCharacter c, float a, bool dance, float off)> _people = new List<(ChunkyCharacter, float, bool, float)>();

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            if (gm == null || gm.player == null) return;
            float d = (gm.player.transform.position - transform.position).magnitude;
            if (_people.Count == 0) { if (d < 95f) Arrive(); return; }
            foreach (var p in _people)
            {
                bool on = d < 110f;
                if (p.c.gameObject.activeSelf != on) p.c.gameObject.SetActive(on);
                if (!on) continue;
                float t = Time.time + p.off;
                if (p.dance)
                {
                    // Bon dance: slowly round the tower, arms up in turn
                    float a = p.a + Time.time * 4f;
                    Place(p.c.transform.parent, a, 5.4f, a + 90f);
                    p.c.PoseWalk(0.45f, Time.deltaTime);
                    float up = Mathf.Sin(t * 1.8f);
                    p.c.PoseArmLocal(-1, p.c.ShoulderLocal(-1) + new Vector3(-0.2f, 0.25f + up * 0.3f, 0.2f), Vector3.left);
                    p.c.PoseArmLocal(1, p.c.ShoulderLocal(1) + new Vector3(0.2f, 0.25f - up * 0.3f, 0.2f), Vector3.right);
                }
                else p.c.PoseIdle(t);
            }
        }

        private void Place(Transform t, float a, float r, float yaw)
        {
            Vector3 p = transform.position + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
            CyclawGameManager.Instance.mapAnchor.RoadY(p + Vector3.up * 3f, 8f, out p.y);
            t.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
        }

        private void Arrive()
        {
            var rng = new System.Random(77);
            for (int i = 0; i < 14; i++)
            {
                bool dance = i < 6;
                var g = new GameObject("Visitor") { layer = CyclawLayers.Actor };
                g.transform.SetParent(transform, false);
                float a = dance ? i * 60f : -110f + (i - 6) * 31f + rng.Next(8);
                if (dance) Place(g.transform, a, 5.4f, a + 90f); else Place(g.transform, a, 9.0f + (float)rng.NextDouble() * 0.5f, a + rng.Next(-25, 25));
                var look = rng.Next(3) == 0 ? CharacterLook.SchoolKid(rng) : CharacterLook.RandomCitizen(rng);
                var c = ChunkyCharacter.Create(g.transform, look);
                var col = g.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, 0.8f, 0); col.height = 1.6f; col.radius = 0.24f;
                g.AddComponent<Rigidbody>().isKinematic = true;
                _people.Add((c, a, dance, rng.Next(20)));
            }
        }
    }
}
