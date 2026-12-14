using UnityEngine;

namespace Formosa.MR.HandTracking
{
    /// <summary>Reads palm pose, pinch and grip from the OVRHandPrefab skeletons (OpenXR XRHand or legacy layout).</summary>
    public sealed class OvrHandSource : MonoBehaviour, IHandSource
    {
        public OVRHand leftHand, rightHand;
        public OVRSkeleton leftSkeleton, rightSkeleton;

        public bool TryGetPalm(Side side, out Vector3 p)
        {
            bool ok = TryGetHand(side, out var s);
            p = s.palm;
            return ok;
        }

        public bool TryGetHand(Side side, out HandSample s)
        {
            s = default;
            var hand = side == Side.Left ? leftHand : rightHand;
            var skel = side == Side.Left ? leftSkeleton : rightSkeleton;
            if (hand == null || skel == null || !hand.IsTracked || !hand.IsDataHighConfidence || !skel.IsDataValid || skel.Bones == null) return false;

            var type = skel.GetSkeletonType();
            bool openXr = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            // bone ids alias between the two skeleton layouts, so look them up by layout
            Transform palm = null, wrist = null, middle1 = null, thumb = null, index = null;
            var tips = new Transform[4];
            foreach (var b in skel.Bones)
            {
                var id = b.Id;
                if (openXr)
                {
                    if (id == OVRSkeleton.BoneId.XRHand_Palm) palm = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_ThumbTip) thumb = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_IndexTip) { index = b.Transform; tips[0] = b.Transform; }
                    else if (id == OVRSkeleton.BoneId.XRHand_MiddleTip) tips[1] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_RingTip) tips[2] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_LittleTip) tips[3] = b.Transform;
                }
                else
                {
                    if (id == OVRSkeleton.BoneId.Hand_WristRoot) wrist = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_Middle1) middle1 = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_ThumbTip) thumb = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_IndexTip) { index = b.Transform; tips[0] = b.Transform; }
                    else if (id == OVRSkeleton.BoneId.Hand_MiddleTip) tips[1] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_RingTip) tips[2] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_PinkyTip) tips[3] = b.Transform;
                }
            }
            if (palm != null) { s.palm = palm.position; s.rotation = palm.rotation; }
            else if (wrist != null && middle1 != null) { s.palm = (wrist.position + middle1.position) * 0.5f; s.rotation = wrist.rotation; }
            else return false;

            float scale = Mathf.Max(0.5f, hand.HandScale);
            if (thumb != null && index != null)
            {
                s.pinchPoint = (thumb.position + index.position) * 0.5f;
                s.pinch = Mathf.Max(hand.GetFingerPinchStrength(OVRHand.HandFinger.Index), HandMath.Pinch(Vector3.Distance(thumb.position, index.position), scale));
            }
            else s.pinchPoint = s.palm;
            s.indexTip = index != null ? index.position : s.pinchPoint;
            float curl = 0; int n = 0;
            foreach (var t in tips) if (t != null) { curl += HandMath.Curl(Vector3.Distance(t.position, s.palm), scale); n++; }
            s.grip = n > 0 ? curl / n : 0;
            return true;
        }
    }
}
