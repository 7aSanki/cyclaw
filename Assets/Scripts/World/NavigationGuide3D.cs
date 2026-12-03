using System.Collections.Generic;
using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Crazy-Taxi / Mario-Kart style 3D Navigation Guide:
    /// 1) Floating glowing 3D directional arrow above the rider pointing smoothly toward
    ///    the next curve/waypoint 28m ahead along the real Koganei road.
    /// 2) Pulsing ground guide chevrons laid right on the legal left bike lane every 18m
    ///    so the player always sees the exact path around every intersection!
    /// 3) Computes clean turn instruction ("↑ まっすぐ" / "↰ 左折" / "↱ 右折" / "ゴール目前") for the HUD.
    /// </summary>
    public class NavigationGuide3D : MonoBehaviour
    {
        public BicycleController player;
        public KoganeiMapAnchor mapAnchor;

        public string CurrentTurnHintJp { get; private set; } = "↑ まっすぐ";

        private Transform _floatingArrowRoot;
        private Transform _groundChevronsRoot;
        private readonly List<Renderer> _chevronRenderers = new List<Renderer>();
        private Material _arrowMat;
        private Material _chevronMat;

        private void Awake()
        {
            _arrowMat = CyclawPalette.CreateUniqueLitMaterial("NavArrow3D", CyclawPalette.SafeGreen, 0.4f, 0.1f, CyclawPalette.SafeGreen * 1.8f);
            _chevronMat = CyclawPalette.CreateUniqueLitMaterial("NavGroundChevron", CyclawPalette.BrandBlue, 0.3f, 0f, CyclawPalette.BrandBlue * 2.2f);
            BuildFloatingArrow();
        }

        private void BuildFloatingArrow()
        {
            _floatingArrowRoot = new GameObject("FloatingNavArrow3D").transform;
            _floatingArrowRoot.SetParent(transform, false);

            // Pitch arrow model 32 deg so the camera behind the bike ALWAYS sees a crisp pointed arrow silhouette!
            var pitchHolder = new GameObject("ArrowMesh").transform;
            pitchHolder.SetParent(_floatingArrowRoot, false);
            pitchHolder.localRotation = Quaternion.Euler(32f, 0f, 0f);

            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(pitchHolder, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, -0.28f);
            shaft.transform.localScale = new Vector3(0.20f, 0.09f, 0.54f);
            shaft.GetComponent<Renderer>().sharedMaterial = _arrowMat;

            var wingL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(wingL.GetComponent<Collider>());
            wingL.transform.SetParent(pitchHolder, false);
            wingL.transform.localPosition = new Vector3(-0.20f, 0f, 0.14f);
            wingL.transform.localRotation = Quaternion.Euler(0f, 36f, 0f);
            wingL.transform.localScale = new Vector3(0.16f, 0.10f, 0.58f);
            wingL.GetComponent<Renderer>().sharedMaterial = _arrowMat;

            var wingR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(wingR.GetComponent<Collider>());
            wingR.transform.SetParent(pitchHolder, false);
            wingR.transform.localPosition = new Vector3(0.20f, 0f, 0.14f);
            wingR.transform.localRotation = Quaternion.Euler(0f, -36f, 0f);
            wingR.transform.localScale = new Vector3(0.16f, 0.10f, 0.58f);
            wingR.GetComponent<Renderer>().sharedMaterial = _arrowMat;

            _floatingArrowRoot.gameObject.SetActive(false);
        }

        public void RebuildGroundChevrons()
        {
            if (_groundChevronsRoot != null) Destroy(_groundChevronsRoot.gameObject);
            _chevronRenderers.Clear();
            if (mapAnchor == null || mapAnchor.ActiveRouteLength < 10f) return;

            _groundChevronsRoot = new GameObject("GroundGuideChevrons").transform;
            _groundChevronsRoot.SetParent(transform, false);

            float step = 18f;
            for (float d = 14f; d < mapAnchor.ActiveRouteLength - 10f; d += step)
            {
                Vector3 pos = mapAnchor.SampleRouteByDistance(d, KoganeiMapAnchor.LeftLaneOffset, out Vector3 fwd);
                var chev = new GameObject("Chev_" + Mathf.RoundToInt(d));
                chev.transform.SetParent(_groundChevronsRoot, false);
                chev.transform.position = pos + Vector3.up * 0.12f;
                chev.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);

                // Clean V-shaped glowing chevron on the left bike lane!
                var l = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(l.GetComponent<Collider>());
                l.transform.SetParent(chev.transform, false);
                l.transform.localPosition = new Vector3(-0.36f, 0f, 0f);
                l.transform.localRotation = Quaternion.Euler(0f, 40f, 0f);
                l.transform.localScale = new Vector3(0.18f, 0.03f, 1.05f);
                var lr = l.GetComponent<Renderer>();
                lr.sharedMaterial = _chevronMat;
                _chevronRenderers.Add(lr);

                var r = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(r.GetComponent<Collider>());
                r.transform.SetParent(chev.transform, false);
                r.transform.localPosition = new Vector3(0.36f, 0f, 0f);
                r.transform.localRotation = Quaternion.Euler(0f, -40f, 0f);
                r.transform.localScale = new Vector3(0.18f, 0.03f, 1.05f);
                var rr = r.GetComponent<Renderer>();
                rr.sharedMaterial = _chevronMat;
                _chevronRenderers.Add(rr);
            }
        }

        private void Update()
        {
            var gm = CyclawGameManager.Instance;
            bool visible = gm != null && gm.State == GameState.Playing && player != null && mapAnchor != null;
            if (_floatingArrowRoot != null) _floatingArrowRoot.gameObject.SetActive(visible);
            if (!visible) return;

            mapAnchor.EvaluateRoadPosition(player.transform.position, out _, out _, out float distAlong, out _, out Vector3 curRoadFwd);

            // Look 30m ahead along the real road's left lane (or directly at Goal if close)
            float rem = mapAnchor.ActiveRouteLength - distAlong;
            Vector3 targetPt = rem < 34f
                ? mapAnchor.ActiveGoalPosition
                : mapAnchor.SampleRouteByDistance(distAlong + 30f, KoganeiMapAnchor.LeftLaneOffset, out _);

            Vector3 toTarget = targetPt - player.transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.01f) toTarget = curRoadFwd;
            toTarget.Normalize();

            // Position arrow smoothly above the rider for clear readability!
            float bob = Mathf.Sin(Time.time * 4.5f) * 0.07f;
            _floatingArrowRoot.position = player.transform.position + Vector3.up * (2.60f + bob) + player.transform.forward * 0.7f;
            Quaternion desiredRot = Quaternion.LookRotation(toTarget, Vector3.up);
            _floatingArrowRoot.rotation = Quaternion.Slerp(_floatingArrowRoot.rotation, desiredRot, Time.deltaTime * 10f);

            // Compute upcoming turn angle (compare current road direction vs road direction 45m ahead!)
            mapAnchor.SampleRouteByDistance(Mathf.Min(mapAnchor.ActiveRouteLength, distAlong + 45f), KoganeiMapAnchor.LeftLaneOffset, out Vector3 aheadFwd);
            float turnAngle = Vector3.SignedAngle(curRoadFwd, aheadFwd, Vector3.up);

            Color arrowCol;
            if (rem < 55f)
            {
                CurrentTurnHintJp = "ゴール目前！";
                arrowCol = CyclawPalette.AccentGold;
            }
            else if (turnAngle < -22f)
            {
                CurrentTurnHintJp = "← まもなく左折";
                arrowCol = CyclawPalette.CautionYellow;
            }
            else if (turnAngle > 22f)
            {
                CurrentTurnHintJp = "→ まもなく右折";
                arrowCol = CyclawPalette.CautionYellow;
            }
            else
            {
                CurrentTurnHintJp = "↑ まっすぐ";
                arrowCol = CyclawPalette.SafeGreen;
            }

            _arrowMat.SetColor("_BaseColor", arrowCol);
            _arrowMat.SetColor("_EmissionColor", arrowCol * 0.85f);

            // Gentle animated pulse on ground chevrons
            float pulse = 1.4f + 0.8f * Mathf.Sin(Time.time * 4f);
            _chevronMat.SetColor("_EmissionColor", CyclawPalette.BrandBlue * pulse);
        }
    }
}
