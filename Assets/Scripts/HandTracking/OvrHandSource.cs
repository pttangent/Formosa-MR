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
        FingerChain Chain(Transform[] bones,int i,int side)
        {
            if(!bones[i] || !bones[i+1] || !bones[i+2] || !bones[i+3]) return default;
            return new FingerChain(Real(side,bones[i].position),Real(side,bones[i+1].position),Real(side,bones[i+2].position),Real(side,bones[i+3].position));
        }

        // ------------------------------------------------------------ rendered hand held by physics
        // While a hand holds a part, its mesh is moved so the tracked grasp point lands on the physics hand:
        // p -> to + turn * (p - from). Tracking data stays the real hand: bones are mapped back by the inverse.
        readonly Vector3[] shiftFrom=new Vector3[2], shiftTo=new Vector3[2];
        readonly Quaternion[] shiftTurn={Quaternion.identity,Quaternion.identity};
        readonly float[] weight=new float[2];
        readonly bool[] wantShift=new bool[2];
        // What is applied to the mesh right now (blended).
        readonly Vector3[] appliedFrom=new Vector3[2], appliedTo=new Vector3[2];
        readonly Quaternion[] appliedTurn={Quaternion.identity,Quaternion.identity};

        public void SetShift(Side side,Vector3 from,Vector3 to,Quaternion turn)
        { int i=(int)side; wantShift[i]=true; shiftFrom[i]=from; shiftTo[i]=to; shiftTurn[i]=turn; }
        public void ClearShift(Side side)=>wantShift[(int)side]=false;
        public bool Shifted(Side side)=>weight[(int)side]>0;

        Vector3 Real(int side,Vector3 p)=>weight[side]<=0 ? p :
            appliedFrom[side]+Quaternion.Inverse(appliedTurn[side])*(p-appliedTo[side]);
        Quaternion RealRotation(int side,Quaternion q)=>weight[side]<=0 ? q : Quaternion.Inverse(appliedTurn[side])*q;
        Vector3 Shown(int side,Vector3 p)=>weight[side]<=0 ? p : appliedTo[side]+appliedTurn[side]*(p-appliedFrom[side]);

        void ApplyShift(int i,OVRHand hand)
        {
            if(!hand) return;
            // Snap on (the hand closes on the handle), ease off over 0.12 s on release.
            weight[i]=wantShift[i] ? 1 : Mathf.MoveTowards(weight[i],0,Time.deltaTime/.12f);
            var t=hand.transform;
            if(weight[i]<=0)
            {
                t.localPosition=Vector3.zero; t.localRotation=Quaternion.identity;
                return;
            }
            if(wantShift[i]){appliedFrom[i]=shiftFrom[i];appliedTo[i]=shiftTo[i];appliedTurn[i]=shiftTurn[i];}
            var to=Vector3.Lerp(appliedFrom[i],appliedTo[i],weight[i]);
            var turn=Quaternion.Slerp(Quaternion.identity,appliedTurn[i],weight[i]);
            appliedTo[i]=to; appliedTurn[i]=turn;
            var anchor=t.parent;
            if(!anchor) return;
            var pos=to+turn*(anchor.position-appliedFrom[i]);
            t.SetPositionAndRotation(pos,turn*anchor.rotation);
        }
        readonly Transform[] tips = new Transform[4];
        MaterialPropertyBlock glove;
        SkinnedMeshRenderer leftRenderer, rightRenderer;

        void LateUpdate()
        {
            if (leftHand && !leftRenderer) leftRenderer = leftHand.GetComponent<SkinnedMeshRenderer>();
            if (rightHand && !rightRenderer) rightRenderer = rightHand.GetComponent<SkinnedMeshRenderer>();
            ApplyShift(0,leftHand); ApplyShift(1,rightHand);
            if (leftRenderer && TryGetHand(Side.Left,out var left)) Paint(leftRenderer,ShownSample(left,0),Side.Left);
            if (rightRenderer && TryGetHand(Side.Right,out var right)) Paint(rightRenderer,ShownSample(right,1),Side.Right);
        }

        HandSample ShownSample(HandSample s,int i)
        {
            if(weight[i]<=0) return s;
            s.palm=Shown(i,s.palm); s.wrist=Shown(i,s.wrist); s.indexTip=Shown(i,s.indexTip);
            return s;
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
            int si=(int)side;
            s.thumb=Chain(bones,0,si); s.index=Chain(bones,4,si); s.middle=Chain(bones,8,si);
            s.ring=Chain(bones,12,si); s.little=Chain(bones,16,si);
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
            if (palm != null) { s.palm = Real(si,palm.position); s.rotation = RealRotation(si,palm.rotation); }
            else if (wrist != null && middle1 != null) { s.palm = Real(si,(wrist.position + middle1.position) * 0.5f); s.rotation = RealRotation(si,wrist.rotation); }
            else return false;

            s.wrist = wrist ? Real(si,wrist.position) : s.palm;
            if (wrist && indexBase && littleBase)
                s.palmNormal = Rehabilitation.PalmMenuGesture.Normal(side,s.wrist,Real(si,indexBase.position),Real(si,littleBase.position));
            float scale = Mathf.Max(0.5f, hand.HandScale);
            if (thumb != null && index != null)
            {
                s.pinchPoint = Real(si,(thumb.position + index.position) * 0.5f);
                s.pinch = Mathf.Max(hand.GetFingerPinchStrength(OVRHand.HandFinger.Index), HandMath.Pinch(Vector3.Distance(thumb.position, index.position), scale));
            }
            else s.pinchPoint = s.palm;
            s.indexTip = index != null ? Real(si,index.position) : s.pinchPoint;
            float curl = 0; int n = 0;
            foreach (var t in tips) if (t != null) { curl += HandMath.Curl(Vector3.Distance(Real(si,t.position), s.palm), scale); n++; }
            s.grip = n > 0 ? curl / n : 0;
            return true;
        }
    }
}
