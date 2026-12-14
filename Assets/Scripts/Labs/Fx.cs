using System.Collections.Generic;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>Formosa palette for 3D objects (Formosa Sport Companion: warm cream, orange→red accent, ink).</summary>
    public static class Palette
    {
        public static readonly Color Cream = new Color32(0xfb, 0xf7, 0xf2, 0xff);
        public static readonly Color Sand = new Color32(0xea, 0xdf, 0xd4, 0xff);
        public static readonly Color Ink = new Color32(0x3b, 0x33, 0x30, 0xff);
        public static readonly Color Orange = new Color32(0xff, 0x8a, 0x3d, 0xff);
        public static readonly Color Red = new Color32(0xf2, 0x41, 0x4f, 0xff);
        public static readonly Color Gold = new Color32(0xff, 0xc4, 0x4d, 0xff);
        public static readonly Color Teal = new Color32(0x2f, 0xa8, 0x9a, 0xff);   // "goal / correct" (calm, distinct from accent)
        public static readonly Color Sky = new Color32(0x5b, 0x9b, 0xe6, 0xff);
        public static readonly Color[] Pieces = { Orange, Teal, Sky, Gold, Red };
    }

    /// <summary>
    /// Multisensory feedback without controller haptics (see docs/spatial-design-guidelines.md): every success gets an
    /// expanding ring + sparks + chime; contact gets a click; near-contact is shown by hover glow and fingertip shadows.
    /// One instance per scene; everything is generated in code (no assets beyond two materials).
    /// </summary>
    public sealed class Fx : MonoBehaviour
    {
        public Material solid;     // Companion Toon, tinted per renderer (MaterialPropertyBlock _BaseColor)
        public Material glow;      // Formosa Feedback
        public Transform table;    // fingertip shadows are drawn on this surface
        public IHandSource Hands { get; set; }
        public bool fingertipShadows = true;

        public static Fx Instance { get; private set; }
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        struct Anim { public Transform t; public Renderer r; public float start, life, from, to; public Color c; public Vector3 vel; }
        readonly List<Anim> anims = new List<Anim>();
        readonly Transform[] tipShadow = new Transform[2];
        readonly Dictionary<Transform, (Transform disc, float size)> blobs = new Dictionary<Transform, (Transform, float)>();

        /// <summary>Soft contact shadow on the table under a virtual object (passthrough tables get no real shadow).</summary>
        public static void Shadow(Transform t, float size) { if (Instance && t) Instance.blobs[t] = (null, size); }
        AudioSource audioSrc;
        AudioClip chime, click, soft, fail, clap;

#if UNITY_EDITOR
        public void PreviewShadows()
        {
            Instance = this;
            UpdateBlobs();
        }
#endif
        void Awake()
        {
            Instance = this;
            var emitter = new GameObject("Contact audio");
            emitter.transform.SetParent(transform, false);
            audioSrc = emitter.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false; audioSrc.spatialBlend = 0.6f;
            chime = Tone("chime", new[] { 880f, 1320f, 1760f }, 0.45f, 0.06f);
            clap = Tone("menu",new[]{659f,988f,1318f},.32f,.008f);
            click = Tone("click", new[] { 1900f }, 0.05f, 0.002f);
            soft = Tone("soft", new[] { 520f, 780f }, 0.18f, 0.01f);
            fail = Tone("fail", new[] { 300f, 220f }, 0.3f, 0.02f);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------ public API
        public static void Success(Vector3 at, Color c) { if (Instance) Instance.DoSuccess(at, c); }
        public static void Click(Vector3 at) { if (Instance) Instance.Play(Instance.click, at, 0.8f); }
        public static void Soft(Vector3 at) { if (Instance) Instance.Play(Instance.soft, at, 0.6f); }
        public static void Fail(Vector3 at) { if (Instance) Instance.Play(Instance.fail, at, 0.5f); }

        public static void Clap(Vector3 at, Vector3 eye)
        {
            var fx = Instance;
            if (!fx || !Application.isPlaying) return;
            fx.Play(fx.clap,at,.85f);
            var ring = Make(PrimitiveType.Cylinder,fx.transform,Vector3.zero,Vector3.one,Palette.Orange,false,true).transform;
            Ring(ring);
            ring.SetPositionAndRotation(at,Quaternion.FromToRotation(Vector3.up,(eye-at).normalized));
            ring.localScale = new Vector3(.05f,.001f,.05f);
            fx.anims.Add(new Anim {t=ring,r=ring.GetComponent<Renderer>(),start=Time.time,life=.4f,from=.05f,to=.26f,c=Palette.Orange});
        }

        static MaterialPropertyBlock tintBlock;
        public static void Tint(Renderer r, Color c)
        {
            if (!r) return;
            var mpb = tintBlock ??= new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); mpb.SetColor(BaseColor, c); r.SetPropertyBlock(mpb);
        }

        /// <summary>Creates a tinted primitive (no collider unless asked) under parent, in parent-local metres.</summary>
        public static GameObject Make(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color c, bool collider = false, bool glowMat = false)
        {
            var go = GameObject.CreatePrimitive(type);
            if (!collider) DestroyNow(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos; go.transform.localScale = scale;
            if (!glowMat) RoundedParts.Apply(go, type);
            var r = go.GetComponent<Renderer>();
            var inst = Instance;
            if (inst) r.sharedMaterial = glowMat ? inst.glow : inst.solid;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(r, c);
            return go;
        }

        public static void DestroyNow(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public static void Ring(Transform disc, bool square = false)
        {
            var renderer = disc.GetComponent<Renderer>();
            var props = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(props);
            props.SetFloat("_Ring", square ? 2 : 1);
            renderer.SetPropertyBlock(props);
        }

        // ------------------------------------------------------------ effects
        void DoSuccess(Vector3 at, Color c)
        {
            var up = table ? table.up : Vector3.up;
            var rot = table ? table.rotation : Quaternion.identity;
            // flat ring that grows on the table + a burst of sparks
            var ring = Make(PrimitiveType.Cylinder, transform, Vector3.zero, Vector3.one, c, false, true).transform;
            Ring(ring);
            ring.localScale = new Vector3(.04f, .001f, .04f);
            ring.SetPositionAndRotation(at + up * 0.003f, rot);
            anims.Add(new Anim { t = ring, r = ring.GetComponent<Renderer>(), start = Time.time, life = 0.55f, from = 0.04f, to = 0.22f, c = c });
            for (int i = 0; i < 10; i++)
            {
                var s = Make(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.012f, Color.Lerp(c, Palette.Gold, i % 2), false, true).transform;
                s.position = at + up * 0.02f;
                var dir = Quaternion.AngleAxis(i * 36f, up) * (rot * Vector3.forward);
                anims.Add(new Anim { t = s, r = s.GetComponent<Renderer>(), start = Time.time, life = 0.7f, from = 0.012f, to = 0.002f, c = Color.Lerp(c, Palette.Gold, i % 2), vel = dir * 0.35f + up * 0.6f });
            }
            Play(chime, at, 1f);
        }

        void Play(AudioClip clip, Vector3 at, float vol)
        {
            if (!audioSrc || !clip) return;
            audioSrc.transform.position = at;
            audioSrc.PlayOneShot(clip, vol);
        }

        void Update()
        {
            float now = Time.time;
            for (int i = anims.Count - 1; i >= 0; i--)
            {
                var a = anims[i];
                float k = (now - a.start) / a.life;
                if (k >= 1f || !a.t) { if (a.t) DestroyNow(a.t.gameObject); anims.RemoveAt(i); continue; }
                float e = 1f - (1f - k) * (1f - k);
                if (a.vel != Vector3.zero)
                {
                    a.vel += Physics.gravity * Time.deltaTime * 0.5f;
                    a.t.position += a.vel * Time.deltaTime;
                    anims[i] = a;
                    a.t.localScale = Vector3.one * Mathf.Lerp(a.from, a.to, k);
                }
                else a.t.localScale = new Vector3(Mathf.Lerp(a.from, a.to, e), 0.001f, Mathf.Lerp(a.from, a.to, e));
                var c = a.c; c.a = (1f - k) * 0.9f; Tint(a.r, c);
            }
            UpdateTipShadows();
            UpdateBlobs();
        }

        readonly List<Transform> keys = new List<Transform>();
        void UpdateBlobs()
        {
            keys.Clear(); keys.AddRange(blobs.Keys);
            foreach (var t in keys)
            {
                var (disc, size) = blobs[t];
                if (!t) { if (disc) DestroyNow(disc.gameObject); blobs.Remove(t); continue; }
                if (!disc) { disc = Make(PrimitiveType.Cylinder, transform, Vector3.zero, Vector3.one, Palette.Ink, false, true).transform; blobs[t] = (disc, size); }
                bool show = table && t.gameObject.activeInHierarchy;
                disc.gameObject.SetActive(show);
                if (!show) continue;
                var lp = table.InverseTransformPoint(t.position);
                float h = Mathf.Clamp01(lp.y / 0.4f);
                disc.position = table.TransformPoint(new Vector3(lp.x, 0.0015f, lp.z));
                disc.rotation = table.rotation;
                float d = size * Mathf.Lerp(1.1f, 0.6f, h);
                disc.localScale = new Vector3(d, 0.0005f, d);
                var c = Palette.Ink; c.a = Mathf.Lerp(0.35f, 0.08f, h); Tint(disc.GetComponent<Renderer>(), c);
            }
        }

        /// <summary>
        /// A soft dark disc on the table under each index fingertip: it shrinks and darkens as the finger approaches and
        /// turns orange on contact — the depth cue passthrough lacks (virtual objects cast no shadow on the real table).
        /// </summary>
        void UpdateTipShadows()
        {
            for (int i = 0; i < 2; i++)
            {
                bool show = false;
                if (fingertipShadows && table && Hands != null && Hands.TryGetHand((Side)i, out var h))
                {
                    var lp = table.InverseTransformPoint(h.indexTip);
                    if (lp.y > -0.02f && lp.y < 0.15f && Mathf.Abs(lp.x) < 0.8f && Mathf.Abs(lp.z) < 0.6f)
                    {
                        show = true;
                        if (!tipShadow[i]) tipShadow[i] = Make(PrimitiveType.Cylinder, transform, Vector3.zero, Vector3.one, Palette.Ink, false, true).transform;
                        float k = Mathf.Clamp01(lp.y / 0.15f);
                        tipShadow[i].position = table.TransformPoint(new Vector3(lp.x, 0.002f, lp.z));
                        tipShadow[i].rotation = table.rotation;
                        float d = Mathf.Lerp(0.018f, 0.05f, k);
                        tipShadow[i].localScale = new Vector3(d, 0.0005f, d);
                        var c = lp.y < 0.012f ? Palette.Orange : Palette.Ink;
                        c.a = Mathf.Lerp(0.75f, 0.12f, k);
                        Tint(tipShadow[i].GetComponent<Renderer>(), c);
                    }
                }
                if (tipShadow[i]) tipShadow[i].gameObject.SetActive(show);
            }
        }

        /// <summary>Additive sine partials with a fast attack and exponential decay.</summary>
        static AudioClip Tone(string name, float[] freqs, float seconds, float attack)
        {
            const int rate = 44100;
            int n = (int)(rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, env = Mathf.Min(1f, t / Mathf.Max(attack, 1e-4f)) * Mathf.Exp(-t * 6f / seconds);
                float v = 0; for (int f = 0; f < freqs.Length; f++) v += Mathf.Sin(2 * Mathf.PI * freqs[f] * t) / (f + 1);
                data[i] = v * env * 0.35f;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
