using Formosa.MR.HandTracking;
using Oculus.Interaction;
using Oculus.Interaction.PoseDetection;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    // Tick the SDK sequence exactly once per sampled hand pair, also in replay/tests.
    public sealed class ClapSequence : Sequence
    {
        sealed class Gate : IActiveState { public bool Active { get; set; } }
        readonly Gate apart = new Gate(), contact = new Gate();
        float clock, previous, missing, swiftUntil, refractory;
        bool configured, armed;
        public Vector3 Centre { get; private set; }

        protected override void Update() { } // StartMenu owns the clock
        protected override void Start() { Configure(); base.Start(); }

        void Configure()
        {
            if (configured) return;
            configured = true;
            SetTimeProvider(()=>clock);
            InjectOptionalStepsToActivate(new[] {
                new ActivationStep(apart,0,0),
                new ActivationStep(contact,0,.48f)
            });
        }

        public void Clear()
        {
            armed = apart.Active = contact.Active = false;
            missing = previous = 0;
            swiftUntil = -1;
        }

        public bool Sample(IHandSource hands, float dt)
        {
            Configure();
            if (dt<=0 || dt>.15f) { Clear(); return false; }
            clock += dt;
            // Sequence finalises a step on the following sample. A measured
            // contact remains valid even if the palms occlude each other then.
            if (contact.Active)
            {
                base.Update();
                bool fired = Active;
                Clear();
                refractory = clock+.65f;
                return fired;
            }
            if (Active || clock < refractory) { base.Update(); return false; }
            if (hands==null || !hands.TryGetHand(Side.Left,out var l) || !hands.TryGetHand(Side.Right,out var r))
            {
                missing += dt;
                if (missing>.085f) Clear();
                return false;
            }
            var delta = r.palm-l.palm;
            float d = delta.magnitude;
            var axis = delta.normalized;
            if (l.grip>.48f || r.grip>.48f || d<.012f || d>.65f ||
                Vector3.Dot(l.palmNormal,axis)<.58f || Vector3.Dot(r.palmNormal,-axis)<.58f ||
                Vector3.Dot(l.palmNormal,r.palmNormal)>-.55f)
            {
                Clear();
                return false;
            }
            float speed = (previous-d)/(dt+missing);
            missing = 0;
            previous = d;
            if (d>=.16f) armed = true;
            if (armed && speed>.38f) swiftUntil = clock+.11f;
            apart.Active = armed && d>=.16f;
            contact.Active = armed && d<=.068f && clock<=swiftUntil;
            if (contact.Active) Centre=(l.palm+r.palm)*.5f;
            bool first = CurrentActivationStep==0;
            base.Update();
            // Fast closure can cross both thresholds between adjacent frames.
            if (first && contact.Active && CurrentActivationStep==1) base.Update();
            return false;
        }
    }
}
