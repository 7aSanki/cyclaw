using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Route guidance: painted bicycle arrows (自転車ナビマーク) along the legal left edge, glowing chevrons that
    /// light up just ahead of the rider, and a small 3D arrow that only appears when a turn is coming.
    /// </summary>
    public class NavigationGuide3D : MonoBehaviour
    {
        public BicycleController player;
        public KoganeiMapAnchor mapAnchor;

        public string CurrentTurnHintJp { get; private set; } = "まっすぐ";
        /// <summary>Signed bend of the road over the next 40 m (negative = left).</summary>
        public float TurnAngle { get; private set; }

        private Transform _arrow, _marks;
        private readonly List<(float s, Transform t)> _chevrons = new List<(float, Transform)>();
        private Material _arrowMat, _chevMat;
        private float _arrowShow;

        private void Awake()
        {
            _arrowMat = CyclawPalette.CreateUniqueLitMaterial("NavArrow3D", CyclawPalette.CautionYellow, 0.4f, 0f, CyclawPalette.CautionYellow * 0.6f);
            _chevMat = CyclawPalette.CreateUniqueLitMaterial("NavChevron", CyclawPalette.Hex("#3BA3FF"), 0.3f, 0f, CyclawPalette.Hex("#3BA3FF") * 0.9f);
            _arrow = new GameObject("TurnArrow").transform;
            _arrow.SetParent(transform, false);
            // Tip raised toward the far side so the chase camera reads it as an arrow pointing "ahead"
            var h = new GameObject("Mesh").transform;
            h.SetParent(_arrow, false);
            h.localRotation = Quaternion.Euler(-38f, 0, 0);
            CyclawMesh.Box("Shaft", h, new Vector3(0, 0, -0.16f), new Vector3(0.15f, 0.08f, 0.5f), 0.035f, _arrowMat);
            CyclawMesh.Box("L", h, new Vector3(-0.15f, 0, 0.10f), new Vector3(0.15f, 0.08f, 0.50f), 0.035f, _arrowMat, 1, 1, Quaternion.Euler(0, 45, 0));
            CyclawMesh.Box("R", h, new Vector3(0.15f, 0, 0.10f), new Vector3(0.15f, 0.08f, 0.50f), 0.035f, _arrowMat, 1, 1, Quaternion.Euler(0, -45, 0));
            _arrow.gameObject.SetActive(false);
        }

        public void RebuildGroundChevrons()
        {
            if (_marks != null) Destroy(_marks.gameObject);
            _chevrons.Clear();
            if (mapAnchor == null || mapAnchor.ActiveRouteLength < 10f || CyclawGameManager.Instance.FreeRide) return;
            _marks = new GameObject("RouteMarks").transform;
            _marks.SetParent(transform, false);

            for (float d = 12f; d < mapAnchor.ActiveRouteLength - 8f; d += 36f)
            {
                Vector3 p = mapAnchor.SampleSlope(d, KoganeiMapAnchor.LeftLaneOffset, out Quaternion q);
                var m = CyclawMesh.Quad("BikeMark", _marks, Vector3.zero, new Vector2(0.95f, 1.9f), "road_bike", true);
                m.SetPositionAndRotation(p + q * Vector3.up * 0.022f, q * Quaternion.Euler(90, 0, 0));
            }
            for (float d = 8f; d < mapAnchor.ActiveRouteLength - 6f; d += 6f)
            {
                Vector3 p = mapAnchor.SampleSlope(d, KoganeiMapAnchor.LeftLaneOffset, out Quaternion q);
                var c = new GameObject("Chevron").transform;
                c.SetParent(_marks, false);
                c.SetPositionAndRotation(p + q * Vector3.up * 0.035f, q);
                CyclawMesh.Box("L", c, new Vector3(-0.17f, 0, 0), new Vector3(0.11f, 0.02f, 0.52f), 0.009f, _chevMat, 1, 1, Quaternion.Euler(0, 45, 0));
                CyclawMesh.Box("R", c, new Vector3(0.17f, 0, 0), new Vector3(0.11f, 0.02f, 0.52f), 0.009f, _chevMat, 1, 1, Quaternion.Euler(0, -45, 0));
                c.gameObject.SetActive(false);
                _chevrons.Add((d, c));
            }
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            bool live = gm != null && gm.State == GameState.Playing && player != null && mapAnchor != null;
            if (_marks != null && gm != null) _marks.gameObject.SetActive(gm.State == GameState.Playing || gm.State == GameState.Paused || gm.State == GameState.Busted);
            if (!live) { _arrow.gameObject.SetActive(false); return; }

            gm.BindMain();
            if (gm.FreeRide) { FreeArrow(gm); return; }
            float s = gm.PlayerS, rem = gm.DistanceToGoal;
            foreach (var (cs, t) in _chevrons)
            {
                float d = cs - s;
                bool on = d > 3f && d < 34f;
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                // A wave of light running away from the rider
                float wave = Mathf.Repeat(Time.time * 1.5f - d / 18f, 1f);
                float fade = Mathf.Clamp01((d - 3f) / 4f) * Mathf.Clamp01((34f - d) / 12f);
                t.localScale = Vector3.one * (fade * (0.75f + 0.45f * Mathf.Exp(-wave * 5f)));
            }

            mapAnchor.SampleRouteByDistance(s + 4f, 0f, out Vector3 now);
            mapAnchor.SampleRouteByDistance(Mathf.Min(mapAnchor.ActiveRouteLength, s + 40f), 0f, out Vector3 ahead);
            TurnAngle = Vector3.SignedAngle(now, ahead, Vector3.up);
            CurrentTurnHintJp = rem < 50f ? "ゴール目前" : TurnAngle < -25f ? "← 左へ" : TurnAngle > 25f ? "右へ →" : "まっすぐ";

            mapAnchor.SampleRouteByDistance(s, 0f, out Vector3 roadHere);
            bool lost = Vector3.Angle(player.transform.forward, roadHere) > 70f || Mathf.Abs(gm.PlayerLateral) > 10f;
            bool show = !player.IsCrashed && (lost || Mathf.Abs(TurnAngle) > 25f);
            _arrowShow = Mathf.MoveTowards(_arrowShow, show ? 1f : 0f, Time.deltaTime * 4f);
            _arrow.gameObject.SetActive(_arrowShow > 0.01f);
            if (_arrowShow <= 0.01f) return;

            Vector3 to = mapAnchor.SampleRouteByDistance(s + 22f, KoganeiMapAnchor.LeftLaneOffset, out _) - player.transform.position;
            to.y = 0f;
            _arrow.position = player.transform.position + Vector3.up * (2.25f + Mathf.Sin(Time.time * 4.5f) * 0.05f) + player.transform.forward * 0.5f;
            _arrow.localScale = Vector3.one * (0.85f * Mathf.SmoothStep(0f, 1f, _arrowShow));
            if (to.sqrMagnitude > 0.1f) _arrow.rotation = Quaternion.Slerp(_arrow.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-9f * Time.deltaTime));
            Color c = lost ? CyclawPalette.DangerRed : CyclawPalette.CautionYellow;
            _arrowMat.SetColor("_BaseColor", c);
            _arrowMat.SetColor("_EmissionColor", c * 0.6f);
        }

        // Free roam: a calm blue arrow toward the chosen place, following the streets of the course network
        private void FreeArrow(CyclawGameManager gm)
        {
            TurnAngle = 0f;
            Vector3 to = gm.GuideTarget() - player.transform.position;
            to.y = 0f;
            bool show = !player.IsCrashed && gm.HasGuide && gm.GuideDistance > 14f;
            _arrowShow = Mathf.MoveTowards(_arrowShow, show ? 1f : 0f, Time.deltaTime * 4f);
            _arrow.gameObject.SetActive(_arrowShow > 0.01f);
            float a = Vector3.SignedAngle(player.transform.forward, to, Vector3.up);
            CurrentTurnHintJp = !gm.HasGuide ? "じゆうに" : gm.GuideDistance < 25f ? "もうすぐ" : Mathf.Abs(a) > 130f ? "↓ うしろ" : a < -35f ? "← 左" : a > 35f ? "右 →" : "↑ まっすぐ";
            if (_arrowShow <= 0.01f) return;
            _arrow.position = player.transform.position + Vector3.up * (2.25f + Mathf.Sin(Time.time * 4.5f) * 0.05f) + player.transform.forward * 0.5f;
            _arrow.localScale = Vector3.one * (0.62f * Mathf.SmoothStep(0f, 1f, _arrowShow));
            if (to.sqrMagnitude > 0.1f) _arrow.rotation = Quaternion.Slerp(_arrow.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-6f * Time.deltaTime));
            Color c = CyclawPalette.Hex("#3BA3FF");
            _arrowMat.SetColor("_BaseColor", c);
            _arrowMat.SetColor("_EmissionColor", c * 0.6f);
        }
    }
}
