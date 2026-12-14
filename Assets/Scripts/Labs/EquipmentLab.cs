using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    public sealed partial class EquipmentLab : PhysicalLab
    {
        public static readonly string[] Modes={"ladder","wheel","tower","bike","box","turn","stand"};
        public static readonly string[] Titles={"上肢爬升架","肩臂桌輪","垂直套環塔","桌上手踏車","交替推拉箱","前臂旋轉器","站立桌目標"};
        public override string Kind=>"equipment";
        public override string Title=>Titles[Mathf.Max(0,System.Array.IndexOf(Modes,ctx?.mode))];
        public float FitProgress {get;private set;}
        public Vector2 HandScale {get;private set;}
        public Vector3 Handle(int index)=>grips[index].position;
        readonly Transform[] pads=new Transform[3];
        Vector2 initial;
        int frames;
        int Single=>ctx.side=="left"?0:1;

        protected override void Build()
        {
            Step="fit";
            FitProgress=0;
            frames=0;
            HandScale=Vector2.zero;
            parts.Clear();
        }

        // Wrist to middle tip and index-to-little MCP span. Reject curled or incomplete skeletons.
        bool Measure(Side side,out float scale)
        {
            scale=0;
            if(ctx.hands==null || !ctx.hands.TryGetHand(side,out var h) ||
               !h.index.tracked || !h.middle.tracked || !h.little.tracked || h.grip>.28f) return false;
            float length=Vector3.Distance(h.wrist,h.middle.tip);
            float width=Vector3.Distance(h.index.root,h.little.root);
            if(length<.10f || length>.26f || width<.031f || width>.093f ||
               Vector3.Dot((h.middle.root-h.wrist).normalized,(h.middle.tip-h.middle.root).normalized)<.75f) return false;
            scale=.6f*length/.18f+.4f*width/.060f;
            return true;
        }
        void Fit(float dt)
        {
            if(!Measure(Side.Left,out float l) || !Measure(Side.Right,out float r))
            {
                frames=0; FitProgress=0; return;
            }
            var sample=new Vector2(l,r);
            if(frames==0 || (sample-initial).magnitude>.065f)
            {
                initial=sample; frames=0; FitProgress=0;
            }
            HandScale=Vector2.Lerp(HandScale,sample,1f/++frames);
            FitProgress=Mathf.Min(1,FitProgress+Mathf.Min(dt,.05f));
            if(FitProgress<1) return;
            HandScale=new Vector2(Mathf.Clamp(HandScale.x,.75f,1.2f),Mathf.Clamp(HandScale.y,.75f,1.2f));
            UseFit(HandScale);
        }

        public void UseFit(Vector2 sizes)
        {
            if(State!="running" || Step!="fit" || sizes.x<.75f || sizes.y<.75f || sizes.x>1.2f || sizes.y>1.2f) return;
            HandScale=sizes;
            FitProgress=1;
            root.localScale=Vector3.one*((HandScale.x+HandScale.y)*.5f);
            Step=System.Array.IndexOf(Modes,ctx.mode)<0?"ladder":ctx.mode;
            Model();
            if(Step=="box") PlaceSleds();
            if(Step=="wheel") pivots[0].localRotation=Quaternion.AngleAxis(Single==0?52:-52,Y);
            if(Step=="bike") pivots[1].localRotation=Quaternion.AngleAxis(180,X);
            Assemble();
            Fx.Soft(root.position);
            Next();
        }

        void PlaceSleds()
        {
            for(int i=0;i<2;i++) grips[i].parent.localPosition=Z*(i==0?-.089f:.089f);
        }

        protected override void Next()
        {
            Say(Step switch
            {
                "fit"=>"雙手攤開，保持一秒",
                "ladder"=>"提起橫桿，向外取出或放回任一層",
                "wheel"=>"握住把手，自由轉動桌輪",
                "bike"=>"單手或雙手帶動曲柄",
                "box"=>"兩邊滑座可以分別推拉",
                "turn"=>"握住把手，向內或向外轉動前臂",
                "tower"=>"自由拿取套環，放上桌面或任一桿",
                _=>"自由輕按，請勿倚靠虛擬目標"
            });
        }

        protected override void Update(float dt)
        {
            if(Step=="fit") Fit(dt);
        }
    }
}
