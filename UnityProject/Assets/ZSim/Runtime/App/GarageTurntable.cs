#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Demo;
using ZSim.Unity.World;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Garage's 3D viewer: a copy of the scene's rider template, dressed exactly as in a ride and
    /// standing on the plinth with the cranks level, turned by a drag (mouse or one finger) with a little inertia, or slowly
    /// on its own. The camera keeps the rider centred in the viewer's rect (the space between the rail and the panel) at
    /// every aspect, at one of two zoom steps: the whole bike, or a close-up of what the open category changes. It sits on
    /// the viewer's transparent image, which takes the drags and the wheel; the rider stands on the stage in the scene.
    /// </summary>
    public sealed class GarageTurntable : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler, IScrollHandler
    {
        public const float AutoDegreesPerSecond = 10f;
        private const float PauseAfterDragS = 4f;
        private const float Pitch = 9f;
        private const float DegreesPerPixel = 0.35f;

        [SerializeField] private Transform? template;
        [SerializeField] private Transform? stage;
        [SerializeField] private Camera? viewCamera;

        private Transform? pivot;
        private GameObject? shown;
        private float yaw = 125f;
        private float spin;
        private float resumeAt;
        private bool dragging;
        private float pinchStart;
        private Vector3 lookAt;
        private float distance;
        private Bounds bounds;
        private bool placed;
        private bool closeUp;

        /// <summary>What the close-up looks at.</summary>
        public enum Focus
        {
            Whole = 0,
            Head = 1,
            Torso = 2,
            FrontEnd = 3,
            RearWheel = 4,
            Bottle = 5,
        }

        public bool AutoRotate { get; set; } = true;

        /// <summary>The close-up; turning it on also turns the rider to the view that shows the focus best.</summary>
        public bool CloseUp
        {
            get => closeUp;
            set
            {
                if (value && !closeUp)
                {
                    Face(CloseUpFocus switch
                    {
                        Focus.Head => 135f,
                        Focus.Torso => 135f,
                        Focus.RearWheel => 45f,
                        _ => 90f,
                    });
                }

                closeUp = value;
            }
        }

        public Focus CloseUpFocus { get; set; } = Focus.Torso;

        /// <summary>The rider's yaw on the plinth, degrees (90 shows the drive side).</summary>
        public float Yaw => yaw;

        /// <summary>The scene's rider template (inactive), which the tile pictures copy too.</summary>
        public Transform? Template => template;

        /// <summary>The dressed rider on the plinth, null before the first <see cref="Show"/>.</summary>
        public GameObject? Rider => shown;

        /// <summary>Raised when a pinch or the wheel changes the zoom step (the screen relabels its button).</summary>
        public event System.Action? ZoomChanged;

        /// <summary>Turns the rider to a view and holds it there for a while (FRONT 180, SIDE 90, REAR 0).</summary>
        public void Face(float degrees)
        {
            yaw = degrees;
            spin = 0f;
            resumeAt = Time.unscaledTime + PauseAfterDragS;
        }

        /// <summary>Puts a freshly dressed rider for this preset and profile on the plinth in place of the one shown.</summary>
        public void Show(AvatarConfig config, RiderProfile profile)
        {
            if (template == null || stage == null)
            {
                return;
            }

            if (pivot == null)
            {
                pivot = new GameObject("Turntable").transform;
                pivot.SetParent(stage, false);
            }

            pivot.localRotation = Quaternion.identity;

            if (shown != null)
            {
                shown.SetActive(false);
                Destroy(shown);
            }

            ItemCatalog catalog = Garages.Catalog;
            BodyMeasures body = BodyMeasures.For(profile, config);
            GameObject copy = Instantiate(template.gameObject, pivot);
            copy.name = "Rider";
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            copy.SetActive(true);
            RiderDresser.Dress(copy.transform, "ZYCLE", config.Helmet, body, KitLook.For(config, catalog), HeadLook.For(config, body.Sex, catalog), BikeLook.For(config, catalog, body.HeightM));
            if (copy.TryGetComponent(out DemoRiderAvatar avatar))
            {
                avatar.PoseAt(90f);
            }

            // Turn about the middle of the bike, not its bottom bracket.
            bounds = RendererBounds(copy.transform);
            copy.transform.localPosition = new Vector3(-bounds.center.x, 0f, -bounds.center.z);
            bounds.center = new Vector3(0f, bounds.center.y, 0f);
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            shown = copy;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TwoFingers())
            {
                return;
            }

            float step = -eventData.delta.x * DegreesPerPixel;
            yaw += step;
            spin = Time.unscaledDeltaTime > 0f ? step / Time.unscaledDeltaTime : 0f;
            resumeAt = Time.unscaledTime + PauseAfterDragS;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            dragging = false;
            resumeAt = Time.unscaledTime + PauseAfterDragS;
        }

        public void OnScroll(PointerEventData eventData)
        {
            bool closer = eventData.scrollDelta.y > 0f;
            if (closer != CloseUp)
            {
                CloseUp = closer;
                ZoomChanged?.Invoke();
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Pinch();
            if (!dragging)
            {
                yaw += spin * dt;
                spin *= Mathf.Exp(-dt * 4f);
                if (Mathf.Abs(spin) < 1f)
                {
                    spin = 0f;
                }

                if (AutoRotate && spin == 0f && Time.unscaledTime >= resumeAt)
                {
                    yaw += AutoDegreesPerSecond * dt;
                }
            }

            yaw = Mathf.Repeat(yaw, 360f);
            if (pivot != null)
            {
                pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        private void LateUpdate()
        {
            var viewer = transform as RectTransform;
            if (viewCamera == null || shown == null || stage == null)
            {
                return;
            }

            // The viewer's rect on screen, as fractions of the screen.
            float left = 0f;
            float right = 1f;
            float bottom = 0f;
            float top = 1f;
            if (viewer != null && Screen.width > 0 && Screen.height > 0)
            {
                var corners = new Vector3[4];
                viewer.GetWorldCorners(corners);
                left = corners[0].x / Screen.width;
                right = corners[2].x / Screen.width;
                bottom = corners[0].y / Screen.height;
                top = corners[2].y / Screen.height;
            }

            float tanV = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * viewCamera.aspect;
            Vector3 target;
            float wanted;
            if (CloseUp)
            {
                target = FocusPoint(CloseUpFocus);
                // Head and shoulders (about 0.6 m) or the part with some of what is round it (about 0.9 m) in the viewer's height.
                wanted = CloseUpFocus == Focus.Head ? 1.3f : 1.9f;
            }
            else
            {
                // The whole rider and bike within 85 % of the viewer's height and width (the bike's length whatever its turn).
                target = stage.position + new Vector3(0f, bounds.center.y, 0f);
                float height = bounds.size.y / 0.85f;
                float width = Mathf.Max(bounds.size.x, bounds.size.z) / 0.85f;
                float byHeight = height / (2f * tanV * Mathf.Max(0.1f, top - bottom));
                float byWidth = width / (2f * tanH * Mathf.Max(0.1f, right - left));
                wanted = Mathf.Max(byHeight, byWidth);
            }

            float blend = placed ? 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f) : 1f;
            lookAt = Vector3.Lerp(lookAt, target, blend);
            distance = Mathf.Lerp(distance, wanted, blend);
            placed = true;

            // Shift the camera so the target lands on the viewer's centre rather than the screen's.
            Quaternion rotation = Quaternion.Euler(Pitch, 0f, 0f);
            float nx = (left + right) - 1f;
            float ny = (bottom + top) - 1f;
            Vector3 position = lookAt - (rotation * Vector3.forward * distance)
                - (rotation * Vector3.right * (nx * distance * tanH))
                - (rotation * Vector3.up * (ny * distance * tanV));
            viewCamera.transform.SetPositionAndRotation(position, rotation);
        }

        private Vector3 FocusPoint(Focus focus)
        {
            Transform root = shown!.transform;
            switch (focus)
            {
                case Focus.Head:
                    return Find(root, "Head")?.position ?? root.position + Vector3.up * 1.4f;
                case Focus.Torso:
                    return (Find(root, "Body")?.position ?? root.position + Vector3.up) + Vector3.up * 0.15f;
                case Focus.FrontEnd:
                    Transform? l = root.Find("Bike/HandL");
                    Transform? r = root.Find("Bike/HandR");
                    return l != null && r != null ? ((l.position + r.position) * 0.5f) + Vector3.down * 0.2f : root.position + Vector3.up;
                case Focus.RearWheel:
                    return root.Find("Bike/RearWheelPivot")?.position ?? root.position + Vector3.up * 0.35f;
                case Focus.Bottle:
                    return root.Find("Bike/Bottle")?.position ?? root.position + Vector3.up * 0.6f;
                default:
                    return stage!.position + new Vector3(0f, bounds.center.y, 0f);
            }
        }

        /// <summary>Two fingers pinching apart go to the close-up, together back to the whole bike.</summary>
        private void Pinch()
        {
            Touchscreen? touch = Touchscreen.current;
            if (touch == null || !TwoFingers())
            {
                pinchStart = 0f;
                return;
            }

            float span = Vector2.Distance(touch.touches[0].position.ReadValue(), touch.touches[1].position.ReadValue());
            if (pinchStart <= 0f)
            {
                pinchStart = span;
                return;
            }

            float ratio = span / Mathf.Max(1f, pinchStart);
            if ((ratio > 1.25f && !CloseUp) || (ratio < 0.8f && CloseUp))
            {
                CloseUp = !CloseUp;
                pinchStart = span;
                ZoomChanged?.Invoke();
            }
        }

        private static bool TwoFingers()
        {
            Touchscreen? touch = Touchscreen.current;
            return touch != null && touch.touches.Count > 1 && touch.touches[0].press.isPressed && touch.touches[1].press.isPressed;
        }

        private static Transform? Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        private static Bounds RendererBounds(Transform root)
        {
            bool any = false;
            var b = new Bounds(root.position, Vector3.zero);
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!any)
                {
                    b = renderer.bounds;
                    any = true;
                }
                else
                {
                    b.Encapsulate(renderer.bounds);
                }
            }

            b.center -= root.position;
            return b;
        }
    }
}
