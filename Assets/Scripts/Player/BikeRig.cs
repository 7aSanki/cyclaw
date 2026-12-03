using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Moving parts of one bicycle. The prefabs in Resources/Cyclaw/Bikes are made by "Cyclaw/Import Shop Bicycles"
    /// from the models in Tools/Bicycles; every node is axis-aligned except the steering, whose up axis is the head tube.
    /// </summary>
    public class BikeRig : MonoBehaviour
    {
        public Transform root, frontWheel, backWheel, steerPivot, crankPivot, pedalL, pedalR, seatPoint, gripL, gripR, kickstand;
        public float wheelRadius = 0.335f, standFold = 80f;
        public Light headlightSpot;
        public Renderer lens;
        /// <summary>Every material slot that carries the frame colour.</summary>
        public Renderer[] paintRenderers = new Renderer[0];
        public int[] paintSlots = new int[0];
        public Material originalPaint;

        public void Paint(Color? c)
        {
            Material m = c == null ? originalPaint : CyclawPalette.GetLitMaterial("BikeFrame_" + ColorUtility.ToHtmlStringRGB(c.Value), c.Value, 0.72f, 0.1f);
            for (int i = 0; i < paintRenderers.Length; i++)
            {
                var all = paintRenderers[i].sharedMaterials;
                all[paintSlots[i]] = m;
                paintRenderers[i].sharedMaterials = all;
            }
        }

        /// <summary>How much further forward than on an upright city bike the rider has to bend to reach the bars.</summary>
        public float ExtraLean => Mathf.Clamp((root.InverseTransformPoint(gripR.position).z - root.InverseTransformPoint(seatPoint.position).z - 0.62f) * 105f, 0f, 27f);

        private float _crank;
        private Quaternion _rest;
        private bool _ready;

        /// <summary>Simple riding pose for bikes that are not the player's: rolling wheels, turning cranks, folded stand.</summary>
        public void Roll(float speed, float dt, bool pedalling)
        {
            if (!_ready) { _rest = steerPivot.localRotation; _ready = true; }
            float spin = speed / wheelRadius * Mathf.Rad2Deg * dt;
            frontWheel.Rotate(steerPivot.right, spin, Space.World);
            backWheel.Rotate(root.right, spin, Space.World);
            if (pedalling) _crank += spin / 2.6f;
            crankPivot.localRotation = Quaternion.Euler(_crank, 0, 0);
            pedalL.rotation = pedalR.rotation = crankPivot.parent.rotation;
            if (kickstand != null) kickstand.localRotation = Quaternion.Euler(speed > 0.05f ? standFold : 0f, 0, 0);
        }
    }
}
