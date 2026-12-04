using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Painted bicycle marks (自転車ナビマーク) along the legal left edge, and how much the course bends ahead.
    /// Where to go is shown on the round map of the HUD, so nothing hangs in front of the rider.
    /// </summary>
    public class NavigationGuide3D : MonoBehaviour
    {
        public BicycleController player;
        public KoganeiMapAnchor mapAnchor;

        /// <summary>Signed bend of the road over the next 40 m (negative = left).</summary>
        public float TurnAngle { get; private set; }
        private Transform _marks;

        public void RebuildGroundChevrons()
        {
            if (_marks != null) Destroy(_marks.gameObject);
            if (mapAnchor == null || mapAnchor.ActiveRouteLength < 10f || CyclawGameManager.Instance.FreeRide) return;
            _marks = new GameObject("RouteMarks").transform;
            _marks.SetParent(transform, false);
            for (float d = 12f; d < mapAnchor.ActiveRouteLength - 8f; d += 36f)
            {
                Vector3 p = mapAnchor.SampleSlope(d, KoganeiMapAnchor.LeftLaneOffset, out Quaternion q);
                var m = CyclawMesh.Quad("BikeMark", _marks, Vector3.zero, new Vector2(0.95f, 1.9f), "road_bike", true);
                m.SetPositionAndRotation(p + q * Vector3.up * 0.022f, q * Quaternion.Euler(90, 0, 0));
            }
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            if (_marks != null && gm != null) _marks.gameObject.SetActive(gm.State == GameState.Playing || gm.State == GameState.Paused || gm.State == GameState.Busted);
            if (gm == null || gm.State != GameState.Playing || player == null || mapAnchor == null) return;
            if (gm.FreeRide) { TurnAngle = gm.Nav.TurnDistance < 38f ? gm.Nav.TurnAngle : 0f; return; }
            gm.BindMain();
            mapAnchor.SampleRouteByDistance(gm.PlayerS + 4f, 0f, out Vector3 now);
            mapAnchor.SampleRouteByDistance(Mathf.Min(mapAnchor.ActiveRouteLength, gm.PlayerS + 40f), 0f, out Vector3 ahead);
            TurnAngle = Vector3.SignedAngle(now, ahead, Vector3.up);
        }
    }
}
