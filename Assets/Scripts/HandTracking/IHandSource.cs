using UnityEngine;

namespace Formosa.MR.HandTracking
{
    public static class HandColors
    {
        public static Color For(Side side) => side==Side.Left ?
            new Color32(42,148,247,255) : new Color32(253,141,51,255);
    }

    public enum Side { Left = 0, Right = 1 }

    /// <summary>Four joint positions along one tracked finger.</summary>
    public struct FingerChain
    {
        public Vector3 root, middle, distal, tip;
        public bool tracked;
        public FingerChain(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        { root=a; middle=b; distal=c; tip=d; tracked=true; }
    }

    public struct HandSample
    {
        public FingerChain thumb,index,middle,ring,little;
        public FingerChain Finger(int i) => i switch {0=>thumb,1=>index,2=>middle,3=>ring,_=>little};
        public bool TouchesSphere(Vector3 c,float radius)
        {
            static bool Near(Vector3 c,Vector3 a,Vector3 b,float r)
            {
                var v=b-a;
                float t=Mathf.Clamp01(Vector3.Dot(c-a,v)/Mathf.Max(.000001f,v.sqrMagnitude));
                return (a+t*v-c).sqrMagnitude<=r*r;
            }
            float skin=radius+.015f;
            if ((palm-c).sqrMagnitude<=skin*skin ||
                (pinchPoint!=Vector3.zero && (pinchPoint-c).sqrMagnitude<=skin*skin) ||
                (indexTip!=Vector3.zero && (indexTip-c).sqrMagnitude<=skin*skin)) return true;
            bool hasWrist=(wrist-palm).sqrMagnitude<.14f*.14f && wrist!=Vector3.zero;
            for(int i=0;i<5;i++)
            {
                var f=Finger(i);
                if(!f.tracked) continue;
                if(Near(c,f.root,f.middle,radius+.01f) || Near(c,f.middle,f.distal,radius+.01f) ||
                    Near(c,f.distal,f.tip,radius+.01f) || Near(c,hasWrist ? wrist : palm,f.root,skin)) return true;
            }
            return false;
        }

        public Vector3 palm;            // palm centre (world)
        public Vector3 wrist, palmNormal;
        public Quaternion rotation;     // palm orientation (world)
        public Vector3 pinchPoint;      // midpoint of thumb tip and index tip (world)
        public Vector3 indexTip;        // index fingertip (world) — pokes menu buttons
        public float pinch;             // 0 open .. 1 thumb and index touching
        public float grip;              // 0 open hand .. 1 fist (mean finger curl)
    }

    /// <summary>Implemented by the Meta hand-tracking reader and by the simulator.</summary>
    public interface IHandSource
    {
        bool TryGetPalm(Side side, out Vector3 worldPosition);
        bool TryGetHand(Side side, out HandSample sample);
    }

    public static class HandMath
    {
        /// <summary>Finger curl from fingertip-to-palm distance, normalised by hand size (palm-to-middle-tip when open ≈ 0.09 m).</summary>
        public static float Curl(float tipToPalm, float handScale = 1f)
        {
            const float open = 0.085f, closed = 0.035f;
            return Mathf.Clamp01((open * handScale - tipToPalm) / ((open - closed) * handScale));
        }

        /// <summary>Pinch from thumb-tip to index-tip distance: 1 at ≤ 1 cm, 0 at ≥ 6 cm.</summary>
        public static float Pinch(float thumbToIndex, float handScale = 1f) =>
            Mathf.Clamp01((0.06f * handScale - thumbToIndex) / (0.05f * handScale));
    }
}
