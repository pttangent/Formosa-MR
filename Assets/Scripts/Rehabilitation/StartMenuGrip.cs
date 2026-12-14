using System.Collections.Generic;
using Formosa.MR.HandTracking;
using Formosa.MR.Labs;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    // Moving the world-locked menu: pinch at any panel edge and carry it; it stays where it is let go.
    // The only visual is a short row of dots centred on each edge, faint until a hand comes near.
    // A system recenter (long press of the Meta button, or the hand pinch-and-hold) brings it back in front.
    public sealed partial class StartMenu
    {
        public const float EdgeIn = .018f, EdgeOut = .03f, EdgeDepth = .04f;   // metres around the panel border
        const float PinchOn = .75f, PinchOff = .5f;
        static readonly Color DotIdle = new Color32(0x80, 0x75, 0x6E, 0xFF), DotNear = new Color32(0xFD, 0x8D, 0x33, 0xFF),
            DotHeld = new Color32(0x2F, 0xA8, 0x9A, 0xFF);

        bool userPlaced;
        int recenterIn;
        Transform dotRoot;
        readonly List<Renderer> dots = new List<Renderer>();
        Rect dotRect;
        readonly bool[] wasPinching = new bool[2];
        int dragHand = -1;
        Vector3 dragLocal;

        /// <summary>The user carried the menu somewhere; it stays there until a clap or a recenter.</summary>
        public bool UserPlaced => userPlaced;
        public bool Dragging => dragHand >= 0;

        // Head poses are updated after the event; place the menu two frames later.
        void OnRecentered() => recenterIn = 2;

        void Recenter()
        {
            if (recenterIn <= 0 || --recenterIn > 0) return;
            dragHand = -1;
            SnapToHead();
        }

        /// <summary>Union of the visible panels, in the menu's local (canvas) units.</summary>
        public bool PanelRect(out Rect rect)
        {
            rect = default;
            bool any = false;
            foreach (Transform child in transform)
            {
                if (!child.gameObject.activeSelf || child == dotRoot || child is not RectTransform r) continue;
                var p = (Vector2)r.localPosition;
                var c = new Rect(p + r.rect.min, r.rect.size);
                rect = any ? Rect.MinMaxRect(Mathf.Min(rect.xMin, c.xMin), Mathf.Min(rect.yMin, c.yMin),
                    Mathf.Max(rect.xMax, c.xMax), Mathf.Max(rect.yMax, c.yMax)) : c;
                any = true;
            }
            return any;
        }

        /// <summary>True when a world point is in the grab band around the visible panels' border.</summary>
        public bool OnEdge(Vector3 world)
        {
            if (!PanelRect(out var rect)) return false;
            float unit = Mathf.Max(1e-6f, transform.lossyScale.x);
            var p = transform.InverseTransformPoint(world);
            if (Mathf.Abs(p.z) * unit > EdgeDepth) return false;
            float o = EdgeOut / unit, i = EdgeIn / unit;
            var outer = Rect.MinMaxRect(rect.xMin - o, rect.yMin - o, rect.xMax + o, rect.yMax + o);
            var inner = Rect.MinMaxRect(rect.xMin + i, rect.yMin + i, rect.xMax - i, rect.yMax - i);
            return outer.Contains((Vector2)p) && !inner.Contains((Vector2)p);
        }

        void Dots(Rect rect)
        {
            if (!dotRoot)
            {
                dotRoot = new GameObject("Grip dots").transform;
                dotRoot.SetParent(transform, false);
                for (int i = 0; i < 20; i++)
                    dots.Add(Fx.Make(PrimitiveType.Sphere, dotRoot, Vector3.zero, Vector3.one * 5, DotIdle, false, true).GetComponent<Renderer>());
            }
            if (rect == dotRect) return;
            dotRect = rect;
            // Five dots, 9 mm apart, 12 mm outside the middle of each edge (canvas units are millimetres at 1:1).
            float gap = 9, pad = 12;
            var c = rect.center;
            for (int e = 0; e < 4; e++)
                for (int k = 0; k < 5; k++)
                {
                    float t = (k - 2) * gap;
                    Vector3 at = e switch
                    {
                        0 => new Vector3(c.x + t, rect.yMin - pad, 0),
                        1 => new Vector3(c.x + t, rect.yMax + pad, 0),
                        2 => new Vector3(rect.xMin - pad, c.y + t, 0),
                        _ => new Vector3(rect.xMax + pad, c.y + t, 0),
                    };
                    dots[e * 5 + k].transform.localPosition = at + Vector3.back * 4;
                }
        }

        void Grip(bool active, float dt)
        {
            var hands = scene ? scene.Hands : null;
            if (!active || hands == null || !head || !PanelRect(out var rect))
            {
                dragHand = -1;
                if (dotRoot) dotRoot.gameObject.SetActive(false);
                return;
            }
            Dots(rect);
            dotRoot.gameObject.SetActive(true);
            bool near = false;
            for (int i = 0; i < 2; i++)
            {
                if (!hands.TryGetHand((Side)i, out var h)) { wasPinching[i] = false; if (dragHand == i) Drop(); continue; }
                bool pinching = h.pinch >= (wasPinching[i] ? PinchOff : PinchOn);
                bool started = pinching && !wasPinching[i];
                wasPinching[i] = pinching;
                bool edge = OnEdge(h.pinchPoint) || OnEdge(h.indexTip);
                near |= edge;
                if (dragHand == i)
                {
                    if (!pinching) { Drop(); continue; }
                    // Keep the pinched point under the fingers and turn the panel to face the eyes.
                    var face = Quaternion.LookRotation(Flatten(h.pinchPoint - head.position));
                    var pos = h.pinchPoint - face * Vector3.Scale(dragLocal, transform.lossyScale);
                    transform.SetPositionAndRotation(pos, face);
                    anchor = new Pose(pos, face);
                    anchorEye = head.position;
                }
                else if (dragHand < 0 && started && OnEdge(h.pinchPoint))
                {
                    dragHand = i;
                    dragLocal = transform.InverseTransformPoint(h.pinchPoint);
                    Fx.Click(h.pinchPoint);
                }
            }
            var tint = Dragging ? DotHeld : near ? DotNear : DotIdle;
            foreach (var d in dots) Fx.Tint(d, tint);
        }

        void Drop()
        {
            dragHand = -1;
            userPlaced = placed = true;
        }

        static Vector3 Flatten(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }
    }
}
