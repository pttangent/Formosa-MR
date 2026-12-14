using UnityEngine;

namespace Formosa.MR.Labs
{
    // One shared bank of deterministic mono samples and bounded positional voices.
    // No sample generation, object creation or clip loading on the contact path.
    public sealed class SurfaceAudio : MonoBehaviour
    {
        public enum Sound { Wood, Polymer, Metal, Touch, Roll, Slide, Fabric, Mechanism }
        public const int Rate = 24000;
        public static SurfaceAudio Instance { get; private set; }
        readonly AudioClip[] bank = new AudioClip[8];
        sealed class Voice
        {
            public AudioSource source;
            public Component owner;
            public float until, gain;
        }
        readonly Voice[] voices = new Voice[16];
        const int Hits = 8;
        int hit;

        public static float[] Synthesize(Sound sound)
        {
            bool loop = sound>=Sound.Roll;
            int count = loop ? Rate : Rate/3;
            var pcm = new float[count];
            var noise = new System.Random(829+(int)sound);
            float smooth=0, bass=0;
            float hz = sound switch { Sound.Metal=>960, Sound.Polymer=>620, Sound.Touch=>270, _=>340 };
            float decay = sound switch { Sound.Metal=>18, Sound.Touch=>68, Sound.Polymer=>43, _=>32 };
            for(int i=0;i<count;i++)
            {
                float t = (float)i/Rate;
                float white = (float)noise.NextDouble()*2-1;
                smooth += .42f*(white-smooth);
                bass += .055f*(smooth-bass);
                float grain = smooth-bass;
                float phase = t*2*Mathf.PI;
                float value;
                if (!loop)
                {
                    float a = phase*hz;
                    value = (.39f*Mathf.Sin(a)+.19f*Mathf.Sin(a*1.57f)+.12f*Mathf.Sin(a*2.71f))*Mathf.Exp(-t*decay)
                            +.27f*grain*Mathf.Exp(-t*170);
                }
                else
                {
                    float pulse = .72f+.17f*Mathf.Sin(phase*7)+.11f*Mathf.Sin(phase*13);
                    value = sound switch {
                        Sound.Roll => (.92f*bass+.09f*Mathf.Sin(phase*93)+.045f*Mathf.Sin(phase*157))*pulse,
                        Sound.Slide => (bass+.38f*grain)*pulse,
                        Sound.Fabric => (.57f*grain+.06f*white)*(.86f+.14f*Mathf.Sin(phase*19)),
                        _ => (.42f*grain+.12f*Mathf.Sin(phase*245))*Mathf.Pow(.5f+.5f*Mathf.Cos(phase*24),4)
                    };
                }
                pcm[i] = Mathf.Clamp(value,-.95f,.95f)*Mathf.Clamp01(Mathf.Min(i,count-1-i)/(loop ? 96f : 9f));
            }
            return pcm;
        }

        void Awake()
        {
            Instance=this;
            for(int i=0;i<bank.Length;i++)
            {
                var data=Synthesize((Sound)i);
                bank[i]=AudioClip.Create(((Sound)i).ToString(),data.Length,1,Rate,false);
                bank[i].SetData(data,0);
            }
            for(int i=0;i<voices.Length;i++)
            {
                var go=new GameObject("Surface voice "+i);
                go.transform.SetParent(transform,false);
                var src=go.AddComponent<AudioSource>();
                src.playOnAwake=false;
                src.spatialBlend=1; src.dopplerLevel=0; src.minDistance=.55f;
                src.maxDistance=3; src.rolloffMode=AudioRolloffMode.Linear;
                src.loop=i>=Hits;
                voices[i]=new Voice { source=src };
            }
        }

        void OnDestroy()
        {
            if(Instance==this) Instance=null;
            foreach(var clip in bank) if(clip) Destroy(clip);
        }

        public void Strike(Sound sound,Vector3 point,float speed,float pitch=1)
        {
            var src=voices[hit++%Hits].source;
            src.transform.position=point;
            src.pitch=Mathf.Clamp(pitch*(.94f+.1f*Mathf.Clamp01(speed)),.58f,1.7f);
            src.volume=(sound==Sound.Touch ? .19f : .42f)*Mathf.Sqrt(Mathf.Clamp01(speed/1.3f));
            src.clip=bank[(int)sound];
            src.Play();
        }

        public void Motion(Component owner,Sound sound,Vector3 point,float speed)
        {
            if (speed<(sound==Sound.Fabric ? .045f : .012f)) return;
            Voice chosen=null;
            var clip=bank[(int)sound];
            for(int i=Hits;i<voices.Length;i++)
            {
                var v=voices[i];
                if (v.owner==owner && v.source.clip==clip) { chosen=v; break; }
                if (!v.owner) chosen=v;
            }
            if(chosen==null) return;
            var src=chosen.source;
            if (!chosen.owner)
            {
                chosen.owner=owner; src.volume=0; src.pitch=1; src.clip=clip;
                src.Play();
            }
            src.transform.position=point;
            float effort=Mathf.Sqrt(Mathf.Clamp01((speed-.012f)/.65f));
            src.pitch=Mathf.Lerp(src.pitch,.56f+effort*1.02f,.28f);
            chosen.gain=MotionGain(sound,speed);
            chosen.until=Time.unscaledTime+.052f;
        }

        // Cloth is a background texture. Suppress tracking noise, then ease
        // in at low speeds. The peak gain is 10 dB below the original mix.
        const float FabricPeak = .115f * .31622777f; // 10^(-10/20)
        public static float MotionGain(Sound sound,float speed)
        {
            if (sound==Sound.Fabric)
                return FabricPeak*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.55f,speed));
            return (sound==Sound.Slide ? .08f : .235f)*Mathf.Sqrt(Mathf.Clamp01((speed-.012f)/.65f));
        }

        readonly HandTracking.HandSample[] samples = new HandTracking.HandSample[2];
        readonly bool[] tracked = new bool[2];
        void Update()
        {
            var hands=Fx.Instance ? Fx.Instance.Hands : null;
            for (int i=0;i<2;i++)
                tracked[i]=hands!=null && hands.TryGetHand((HandTracking.Side)i,out samples[i]);
        }

        public bool Hand(int i,out HandTracking.HandSample h)
        {
            h=samples[i];
            return tracked[i];
        }

        void LateUpdate()
        {
            for(int i=Hits;i<voices.Length;i++)
            {
                var v=voices[i];
                if (!v.source.clip) continue;
                float target=v.owner && v.owner.gameObject.activeInHierarchy && Time.unscaledTime<v.until ? v.gain : 0;
                v.source.volume=Mathf.MoveTowards(v.source.volume,target,Time.unscaledDeltaTime*(v.source.clip==bank[(int)Sound.Fabric] ? FabricPeak/.096f : 2.8f));
                if (target==0 && v.source.volume==0)
                {
                    v.source.Stop(); v.source.clip=null; v.owner=null;
                }
            }
        }
    }
}
