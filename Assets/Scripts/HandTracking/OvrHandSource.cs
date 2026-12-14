using UnityEngine;

namespace Formosa.MR.HandTracking
{
    /// <summary>Reads palm pose, pinch and grip from the OVRHandPrefab skeletons (OpenXR XRHand or legacy layout).</summary>
    public sealed class OvrHandSource : MonoBehaviour, IHandSource
    {
        public OVRHand leftHand, rightHand;
        public OVRSkeleton leftSkeleton, rightSkeleton;

        static readonly OVRSkeleton.BoneId[] openIds = {
            OVRSkeleton.BoneId.XRHand_ThumbMetacarpal, OVRSkeleton.BoneId.XRHand_ThumbProximal, OVRSkeleton.BoneId.XRHand_ThumbDistal, OVRSkeleton.BoneId.XRHand_ThumbTip,
            OVRSkeleton.BoneId.XRHand_IndexProximal, OVRSkeleton.BoneId.XRHand_IndexIntermediate, OVRSkeleton.BoneId.XRHand_IndexDistal, OVRSkeleton.BoneId.XRHand_IndexTip,
            OVRSkeleton.BoneId.XRHand_MiddleProximal, OVRSkeleton.BoneId.XRHand_MiddleIntermediate, OVRSkeleton.BoneId.XRHand_MiddleDistal, OVRSkeleton.BoneId.XRHand_MiddleTip,
            OVRSkeleton.BoneId.XRHand_RingProximal, OVRSkeleton.BoneId.XRHand_RingIntermediate, OVRSkeleton.BoneId.XRHand_RingDistal, OVRSkeleton.BoneId.XRHand_RingTip,
            OVRSkeleton.BoneId.XRHand_LittleProximal, OVRSkeleton.BoneId.XRHand_LittleIntermediate, OVRSkeleton.BoneId.XRHand_LittleDistal, OVRSkeleton.BoneId.XRHand_LittleTip,
        };
        static readonly OVRSkeleton.BoneId[] legacyIds = {
            OVRSkeleton.BoneId.Hand_Thumb1, OVRSkeleton.BoneId.Hand_Thumb2, OVRSkeleton.BoneId.Hand_Thumb3, OVRSkeleton.BoneId.Hand_ThumbTip,
            OVRSkeleton.BoneId.Hand_Index1, OVRSkeleton.BoneId.Hand_Index2, OVRSkeleton.BoneId.Hand_Index3, OVRSkeleton.BoneId.Hand_IndexTip,
            OVRSkeleton.BoneId.Hand_Middle1, OVRSkeleton.BoneId.Hand_Middle2, OVRSkeleton.BoneId.Hand_Middle3, OVRSkeleton.BoneId.Hand_MiddleTip,
            OVRSkeleton.BoneId.Hand_Ring1, OVRSkeleton.BoneId.Hand_Ring2, OVRSkeleton.BoneId.Hand_Ring3, OVRSkeleton.BoneId.Hand_RingTip,
            OVRSkeleton.BoneId.Hand_Pinky1, OVRSkeleton.BoneId.Hand_Pinky2, OVRSkeleton.BoneId.Hand_Pinky3, OVRSkeleton.BoneId.Hand_PinkyTip,
        };
        readonly Transform[][] joints={new Transform[20],new Transform[20]};
        FingerChain Chain(Transform[] bones,int i)
        {
            if(!bones[i] || !bones[i+1] || !bones[i+2] || !bones[i+3]) return default;
            return new FingerChain(bones[i].position,bones[i+1].position,bones[i+2].position,bones[i+3].position);
        }
        readonly Transform[] tips = new Transform[4];
        MaterialPropertyBlock glove;
        SkinnedMeshRenderer leftRenderer, rightRenderer;

        void LateUpdate()
        {
            if (leftHand && !leftRenderer) leftRenderer = leftHand.GetComponent<SkinnedMeshRenderer>();
            if (rightHand && !rightRenderer) rightRenderer = rightHand.GetComponent<SkinnedMeshRenderer>();
            if (leftRenderer && TryGetHand(Side.Left,out var left)) Paint(leftRenderer,left,Side.Left);
            if (rightRenderer && TryGetHand(Side.Right,out var right)) Paint(rightRenderer,right,Side.Right);
        }

        public void Paint(Renderer renderer, HandSample sample, Side side)
        {
            glove ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(glove);
            var axis = (sample.palm-sample.wrist).normalized;
            glove.SetColor("_BaseColor",HandColors.For(side));
            glove.SetVector("_Cuff",new Vector4(axis.x,axis.y,axis.z,-Vector3.Dot(axis,sample.wrist)));
            glove.SetVector("_Tip",sample.indexTip);
            renderer.SetPropertyBlock(glove);
        }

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
            var bones=joints[(int)side];
            if(!bones[0] || !bones[19])
            {
                var ids=openXr ? openIds : legacyIds;
                foreach(var bone in skel.Bones)
                {
                    int slot=System.Array.IndexOf(ids,bone.Id);
                    if(slot>=0) bones[slot]=bone.Transform;
                }
            }
            s.thumb=Chain(bones,0); s.index=Chain(bones,4); s.middle=Chain(bones,8);
            s.ring=Chain(bones,12); s.little=Chain(bones,16);
            Transform palm = null, wrist = null, middle1 = null, thumb = null, index = null;
            Transform indexBase = null, littleBase = null;
            System.Array.Clear(tips,0,tips.Length);
            foreach (var b in skel.Bones)
            {
                var id = b.Id;
                if (openXr)
                {
                    if (id == OVRSkeleton.BoneId.XRHand_Wrist) wrist = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_IndexProximal) indexBase = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_LittleProximal) littleBase = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_Palm) palm = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_ThumbTip) thumb = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_IndexTip) { index = b.Transform; tips[0] = b.Transform; }
                    else if (id == OVRSkeleton.BoneId.XRHand_MiddleTip) tips[1] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_RingTip) tips[2] = b.Transform;
                    else if (id == OVRSkeleton.BoneId.XRHand_LittleTip) tips[3] = b.Transform;
                }
                else
                {
                    if (id == OVRSkeleton.BoneId.Hand_WristRoot) wrist = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_Index1) indexBase = b.Transform;
                    else if (id == OVRSkeleton.BoneId.Hand_Pinky1) littleBase = b.Transform;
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

            s.wrist = wrist ? wrist.position : s.palm;
            if (wrist && indexBase && littleBase)
                s.palmNormal = Rehabilitation.PalmMenuGesture.Normal(side,s.wrist,indexBase.position,littleBase.position);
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
