#nullable enable
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using ZSim.Core.Workouts;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Drag and drop in the workout builder: on a timeline tile it moves that block, on a palette tile it inserts a new
    /// block of that type. The drag goes to <see cref="WorkoutBuilderView"/>, which draws the ghost and the drop marker. Works with a
    /// mouse and a finger (the EventSystem's drag events). A click that ends a drag is not a click: <see cref="IsDragging"/> stays
    /// true until the drag has ended, and the tile's button ignores its click meanwhile.
    /// </summary>
    public sealed class BuilderDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private WorkoutBuilderView? view;

        /// <summary>The timeline block this tile stands for; -1 on a palette tile.</summary>
        public int BlockIndex { get; private set; } = -1;

        /// <summary>The block type a palette tile adds (on a timeline tile, the block's type).</summary>
        public WorkoutBlockType Type { get; private set; }

        public bool IsDragging { get; private set; }

        public static BuilderDrag OnTile(GameObject tile, WorkoutBuilderView view, int index, WorkoutBlockType type)
        {
            BuilderDrag drag = tile.AddComponent<BuilderDrag>();
            drag.view = view;
            drag.BlockIndex = index;
            drag.Type = type;
            return drag;
        }

        public static BuilderDrag OnPalette(GameObject tile, WorkoutBuilderView view, WorkoutBlockType type)
        {
            return OnTile(tile, view, -1, type);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            // Start dragging at once: the default threshold makes a short drag on a phone read as a tap.
            eventData.useDragThreshold = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (view == null)
            {
                return;
            }

            IsDragging = true;
            view.BeginDrag(this, eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (IsDragging)
            {
                view?.DragTo(eventData.position);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!IsDragging)
            {
                return;
            }

            view?.EndDrag(eventData.position);

            // The click of this release has already been sent; clear the flag after it.
            IsDragging = false;
        }
    }

    /// <summary>
    /// A − or + of the builder: one step when pressed, then repeating while held (after 0.45 s, about 11 steps a second); Submit from
    /// a keyboard or pad steps once.
    /// </summary>
    public sealed class HoldRepeat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ISubmitHandler
    {
        private const float FirstDelayS = 0.45f;
        private const float RepeatS = 0.09f;

        private Action? step;
        private bool held;
        private float next;

        public static HoldRepeat On(GameObject button, Action step)
        {
            HoldRepeat repeat = button.AddComponent<HoldRepeat>();
            repeat.step = step;
            return repeat;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            held = true;
            next = Time.unscaledTime + FirstDelayS;
            step?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            held = false;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            held = false;
        }

        public void OnSubmit(BaseEventData eventData)
        {
            step?.Invoke();
        }

        private void OnDisable()
        {
            held = false;
        }

        private void Update()
        {
            if (held && Time.unscaledTime >= next)
            {
                next = Time.unscaledTime + RepeatS;
                step?.Invoke();
            }
        }
    }
}
