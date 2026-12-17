#nullable enable
using UnityEngine;
using ZSim.Core.Ride;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// What everybody sees of a running boost: the boost's icon floats above the rider's helmet
    /// and a ring in its colour pulses on the road under the bike, in every pane. Two sprites under the rider's root,
    /// hidden while no boost runs; presentation only.
    /// </summary>
    public sealed class BoostAura : MonoBehaviour
    {
        private const float IconHeightM = 2.45f;
        private const float IconSizeM = 0.95f;
        private const float RingSizeM = 2.3f;

        private SpriteRenderer? icon;
        private SpriteRenderer? ring;
        private BoostKind shown = BoostKind.None;
        private float shownSince;
        private int warmUpFrames = 3;

        /// <summary>The boost shown now (<see cref="BoostKind.None"/>: nothing).</summary>
        public BoostKind Shown => shown;

        /// <summary>Adds the aura to a rider.</summary>
        public static BoostAura Attach(Transform riderRoot)
        {
            var go = new GameObject("BoostAura");
            go.transform.SetParent(riderRoot, false);
            BoostAura aura = go.AddComponent<BoostAura>();
            aura.icon = Sprite(go.transform, "Icon", new Vector3(0f, IconHeightM, 0f), Quaternion.identity, IconSizeM, 20);
            aura.ring = Sprite(go.transform, "Ring", new Vector3(0f, 0.07f, 0f), Quaternion.Euler(90f, 0f, 0f), RingSizeM, 10);
            aura.ring.sprite = BoostIcons.Ring();

            // Drawn invisibly for the first frames of the ride, so that the icons exist and the sprite shader is
            // ready before the first boost, not in the frame it starts.
            BoostIcons.Prepare();
            aura.icon.sprite = BoostIcons.Ring();
            aura.icon.color = Color.clear;
            aura.ring.color = Color.clear;
            return aura;
        }

        /// <summary>Shows the aura of <paramref name="kind"/>, or hides it for <see cref="BoostKind.None"/>.</summary>
        public void Show(BoostKind kind)
        {
            if (kind == shown)
            {
                return;
            }

            shown = kind;
            shownSince = Time.time;
            if (kind == BoostKind.None || icon == null || ring == null)
            {
                gameObject.SetActive(false);
                return;
            }

            Color colour = BoostIcons.Colour(kind);
            icon.sprite = BoostIcons.Icon(kind);
            icon.color = Color.white;
            ring.color = new Color(colour.r, colour.g, colour.b, 0.85f);
            gameObject.SetActive(true);
        }

        private void LateUpdate()
        {
            if (icon == null || ring == null)
            {
                return;
            }

            if (shown == BoostKind.None)
            {
                if (--warmUpFrames <= 0)
                {
                    gameObject.SetActive(false);
                }

                return;
            }

            // The ring breathes twice a second; the icon pops in and then bobs gently.
            float t = Time.time - shownSince;
            float pulse = 1f + (0.1f * Mathf.Sin(t * Mathf.PI * 4f));
            ring.transform.localScale = Vector3.one * (RingSizeM * pulse);
            float pop = Mathf.Min(1f, t / 0.18f);
            icon.transform.localScale = Vector3.one * (IconSizeM * (0.4f + (0.6f * pop)));
            icon.transform.localPosition = new Vector3(0f, IconHeightM + (0.05f * Mathf.Sin(t * 3f)), 0f);
        }

        private static SpriteRenderer Sprite(Transform parent, string name, Vector3 position, Quaternion rotation, float sizeM, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one * sizeM;
            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
