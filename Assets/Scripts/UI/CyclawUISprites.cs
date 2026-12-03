using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cyclaw
{
    /// <summary>
    /// Procedural SDF anti-aliased 9-sliced UI sprites (rounded cards, pills, outlines,
    /// speedometer rings, keycaps, soft shadows) so Cyclaw UI looks crisp, tactile, and modern
    /// with zero flat 90-degree programmer rectangles.
    /// </summary>
    public static class CyclawUISprites
    {
        public static Sprite RoundedCard { get; private set; }      // 24px radius 9-slice
        public static Sprite RoundedSmall { get; private set; }     // 14px radius 9-slice
        public static Sprite Pill { get; private set; }             // Capsule pill 9-slice
        public static Sprite RoundedBorder { get; private set; }    // Crisp 3px inner road-sign border 9-slice
        public static Sprite CircleFill { get; private set; }       // Smooth filled circle
        public static Sprite CircleRing { get; private set; }       // Smooth hollow speedometer ring
        public static Sprite SoftShadow { get; private set; }       // Soft blurred drop shadow 9-slice
        public static Sprite HorizontalFade { get; private set; }   // Smooth left-to-right gradient scrim
        public static Sprite WhiteSolid { get; private set; }

        private static bool _initialized;

        public static void EnsureInitialized()
        {
            if (_initialized && RoundedCard != null) return;
            _initialized = true;

            WhiteSolid = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));
            RoundedCard = CreateRoundedRectSprite(96, 24, 0f, false);
            RoundedSmall = CreateRoundedRectSprite(64, 14, 0f, false);
            Pill = CreateRoundedRectSprite(64, 31, 0f, false);
            RoundedBorder = CreateRoundedRectSprite(96, 22, 3.5f, true);
            CircleFill = CreateCircleSprite(96, 0f);
            CircleRing = CreateCircleSprite(128, 12f);
            SoftShadow = CreateSoftShadowSprite(96, 26);
            HorizontalFade = CreateHorizontalFadeSprite(128);
        }

        private static Sprite CreateHorizontalFadeSprite(int width)
        {
            var tex = new Texture2D(width, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[width * 2];
            for (int x = 0; x < width; x++)
            {
                float t = x / (float)(width - 1);
                // Smooth ease-out fade from 1 on left to 0 on right
                float a = Mathf.Pow(1f - t, 1.8f);
                var c = new Color(1f, 1f, 1f, a);
                px[x] = c;
                px[width + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, width, 2), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateRoundedRectSprite(int size, float radius, float borderWidth, bool hollow)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = size * 0.5f;
            float innerHalf = half - radius - 1f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - innerHalf;
                    float py = Mathf.Abs(y + 0.5f - half) - innerHalf;
                    float dx = Mathf.Max(px, 0f);
                    float dy = Mathf.Max(py, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    float alpha;
                    if (!hollow)
                    {
                        alpha = Mathf.Clamp01(0.5f - dist);
                    }
                    else
                    {
                        float outer = Mathf.Clamp01(0.5f - dist);
                        float inner = Mathf.Clamp01(0.5f - (dist + borderWidth));
                        alpha = Mathf.Clamp01(outer - inner);
                    }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();

            float b = Mathf.Min(radius + 4f, size * 0.45f);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        private static Sprite CreateCircleSprite(int size, float ringThickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = size * 0.5f;
            float outerR = half - 1.5f;
            float innerR = ringThickness > 0f ? outerR - ringThickness : -10f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha = Mathf.Clamp01(outerR - d + 0.5f);
                    if (ringThickness > 0f)
                        alpha *= Mathf.Clamp01(d - innerR + 0.5f);

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateSoftShadowSprite(int size, float radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = size * 0.5f;
            float innerHalf = half - radius - 10f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - innerHalf;
                    float py = Mathf.Abs(y + 0.5f - half) - innerHalf;
                    float dx = Mathf.Max(px, 0f);
                    float dy = Mathf.Max(py, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    float alpha = Mathf.Clamp01(1f - Mathf.Clamp01((dist + 2f) / 12f));
                    alpha = alpha * alpha * 0.45f;
                    pixels[y * size + x] = new Color(0.04f, 0.08f, 0.16f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();

            float b = radius + 10f;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }
    }

    /// <summary>
    /// Nintendo-style tactile spring hover/press animation + audio feedback for buttons.
    /// Runs on unscaledDeltaTime so it stays snappy even when the game is Paused!
    /// </summary>
    public class CyclawUIButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        public float hoverScale = 1.045f;
        public float pressScale = 0.955f;
        public float speed = 16f;

        private float _targetScale = 1f;
        private Button _btn;

        private void Awake() => _btn = GetComponent<Button>();

        private void OnEnable()
        {
            _targetScale = 1f;
            transform.localScale = Vector3.one;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_btn == null || _btn.interactable)
                _targetScale = hoverScale;
        }

        public void OnPointerExit(PointerEventData eventData) => _targetScale = 1f;
        public void OnSelect(BaseEventData e) => _targetScale = hoverScale;
        public void OnDeselect(BaseEventData e) => _targetScale = 1f;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_btn == null || _btn.interactable)
                _targetScale = pressScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_btn == null || _btn.interactable)
            {
                _targetScale = hoverScale;
                CyclawAudio.Instance?.PlayClick();
            }
        }

        private void Update()
        {
            float s = Mathf.Lerp(transform.localScale.x, _targetScale, Time.unscaledDeltaTime * speed);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>
    /// Smooth unscaled-time spring pop-in animation for cards, tickets, and toasts.
    /// </summary>
    public class CyclawUIPopAnim : MonoBehaviour
    {
        private float _t = 1f;

        public void PlayPop()
        {
            _t = 0f;
            transform.localScale = new Vector3(0.76f, 0.76f, 1f);
        }

        private void Update()
        {
            if (_t >= 1f) return;
            _t = Mathf.Min(1f, _t + Time.unscaledDeltaTime * 5.2f);
            // Overshoot elastic ease-out
            float s = 1f + Mathf.Sin(_t * Mathf.PI) * 0.085f * (1f - _t) - (1f - _t) * (1f - _t) * 0.24f;
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
