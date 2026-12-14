using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Mechanical Lab — buttons, knobs and levers (plan: 按鈕、旋鈕、拉桿操作). One device is active at a time, in turn:
    ///   button — press the cap down with a fingertip (finger isolation, controlled downward push)
    ///   knob   — pinch the knob and turn the wrist until the pointer meets the green mark (forearm rotation)
    ///   lever  — grab the handle and pull it toward you (elbow flexion / shoulder extension)
    /// mode: "" (all three in turn) | "button" | "knob" | "lever".
    /// </summary>
    public sealed class MechanicalLab : Lab
    {
        public override string Kind => "mechanical";
        public override string Title => "按鈕・旋鈕・拉桿";

        public const float CapTop = 0.045f, PressTravel = 0.012f, ButtonRadius = 0.045f;
        public const float KnobTop = 0.05f, KnobReach = 0.06f, KnobTolerance = 12f, KnobHold = 0.5f;
        public const float LeverFar = 0.08f, LeverNear = -0.12f, LeverReach = 0.07f;

        public static readonly string[] Devices = { "button", "knob", "lever" };
        int device = -1;

        // button
        Transform cap; Vector3 buttonAt; bool pressed;
        // knob
        Transform knob, mark; Vector3 knobAt; float knobAngle, knobTarget, holdT; bool turning; float grabYaw, grabKnob;
        // lever
        Transform handle, stalk; Vector3 leverAt; float leverZ = LeverFar; bool pulling, leverArmed = true;
        Renderer capR, knobR, handleR;

        public float KnobAngle => knobAngle;
        public float KnobTarget => knobTarget;
        public float LeverZ => leverZ;
        public Vector3 ButtonAt => buttonAt;
        public Vector3 KnobAt => knobAt;
        public Vector3 LeverHandleLocal => leverAt + new Vector3(0, 0.07f, leverZ);
        public string Device => device >= 0 ? Devices[device] : "";

        protected override void Build()
        {
            float s = SideSign;
            buttonAt = new Vector3(-0.17f * s, 0, -0.02f);
            knobAt = new Vector3(0, 0, 0.05f);
            leverAt = new Vector3(0.19f * s, 0, -0.02f);

            Part(PrimitiveType.Cylinder, buttonAt + Vector3.up * 0.01f, new Vector3(0.11f, 0.01f, 0.11f), Palette.Sand);
            cap = Part(PrimitiveType.Cylinder, buttonAt + Vector3.up * (CapTop - 0.0125f), new Vector3(0.075f, 0.0125f, 0.075f), Palette.Cream).transform;
            capR = cap.GetComponent<Renderer>();

            Part(PrimitiveType.Cylinder, knobAt + Vector3.up * 0.005f, new Vector3(0.12f, 0.005f, 0.12f), Palette.Sand);
            for (int i = 0; i < 12; i++)
            {
                var a = i * 30f * Mathf.Deg2Rad;
                Part(PrimitiveType.Cube, knobAt + new Vector3(Mathf.Sin(a) * 0.052f, 0.011f, Mathf.Cos(a) * 0.052f), new Vector3(0.004f, 0.002f, 0.004f), Palette.Ink);
            }
            mark = Part(PrimitiveType.Cube, knobAt, new Vector3(0.012f, 0.004f, 0.022f), Palette.Teal).transform;
            knob = new GameObject("Knob").transform; knob.SetParent(root, false); knob.localPosition = knobAt;
            var body = Fx.Make(PrimitiveType.Cylinder, knob, new Vector3(0, KnobTop * 0.5f, 0), new Vector3(0.055f, KnobTop * 0.5f, 0.055f), Palette.Cream);
            SoundingPart.Attach(body,PrimitiveType.Cylinder,SurfaceAudio.Sound.Metal).mechanism=true;
            knobR = body.GetComponent<Renderer>();
            Fx.Make(PrimitiveType.Cube, knob, new Vector3(0, KnobTop + 0.002f, 0.016f), new Vector3(0.008f, 0.004f, 0.028f), Palette.Ink);

            Part(PrimitiveType.Cube, leverAt + new Vector3(0, 0.006f, (LeverFar + LeverNear) * 0.5f), new Vector3(0.035f, 0.012f, LeverFar - LeverNear + 0.04f), Palette.Sand);
            Part(PrimitiveType.Cube, leverAt + new Vector3(0, 0.013f, LeverNear), new Vector3(0.05f, 0.002f, 0.012f), Palette.Teal, true);
            stalk = Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.012f, 0.03f, 0.012f), Palette.Ink).transform;
            handle = Part(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.05f, Palette.Cream).transform;
            handle.GetComponent<SoundingPart>().mechanism=true;
            handleR = handle.GetComponent<Renderer>();
            Fx.Shadow(handle, 0.05f);
            PlaceLever();
            Expose("button", "按鈕", new Vector2(.11f, .11f), () => buttonAt, v => { var d = v - buttonAt; d.y = 0; ShiftChildren(buttonAt, new Vector2(.06f, .06f), d, knob, handle, stalk); buttonAt += d; });
            Expose("knob", "旋鈕", new Vector2(.12f, .12f), () => knobAt, v => { var d = v - knobAt; d.y = 0; ShiftChildren(knobAt, new Vector2(.065f, .065f), d, handle, stalk); knobAt += d; });
            Expose("lever", "拉桿", new Vector2(.05f, LeverFar - LeverNear + .05f), () => leverAt, v => { var d = v - leverAt; d.y = 0; ShiftChildren(leverAt + new Vector3(0, 0, (LeverFar + LeverNear) * .5f), new Vector2(.035f, (LeverFar - LeverNear) * .5f + .03f), d, knob, handle, stalk, cap, mark); leverAt += d; PlaceLever(); });
        }

        protected override void Next()
        {
            if (ctx.mode == "button" || ctx.mode == "knob" || ctx.mode == "lever") device = System.Array.IndexOf(Devices, ctx.mode);
            else device = (device + 1) % Devices.Length;
            pressed = false; turning = false; pulling = false; holdT = 0;
            Fx.Tint(capR, device == 0 ? Palette.Orange : Palette.Cream);
            Fx.Tint(knobR, device == 1 ? Palette.Orange : Palette.Cream);
            Fx.Tint(handleR, device == 2 ? Palette.Orange : Palette.Cream);
            Step = Devices[device];
            switch (device)
            {
                case 0: Say("用一根手指把橘色按鈕壓下去"); break;
                case 1:
                    knobTarget = Wrap(knobAngle + (rng.Next(2) == 0 ? -1 : 1) * Rand(60f, 120f));
                    mark.localPosition = knobAt + Quaternion.Euler(0, knobTarget, 0) * new Vector3(0, 0.012f, 0.052f);
                    mark.localRotation = Quaternion.Euler(0, knobTarget, 0);
                    Say("捏住旋鈕，轉到綠色記號");
                    break;
                default: Say("握住拉桿的球，拉向自己"); break;
            }
        }

        protected override void Update(float dt)
        {
            switch (device)
            {
                case 0: UpdateButton(); break;
                case 1: UpdateKnob(dt); break;
                default: UpdateLever(dt); break;
            }
        }

        void UpdateButton()
        {
            float depth = 0; bool above = true;
            foreach (var h in Hands())
            {
                var tip = L(h.indexTip);
                if (FlatDist(tip, buttonAt) > ButtonRadius) continue;
                depth = Mathf.Max(depth, Mathf.Clamp(CapTop - tip.y, 0, PressTravel));
                if (tip.y < CapTop + 0.01f) above = false;
            }
            cap.localPosition = buttonAt + Vector3.up * (CapTop - 0.0125f - depth);
            if (!pressed && depth >= PressTravel * 0.9f)
            {
                pressed = true;
                Fx.Click(cap.position);
                if (!Score(cap.position, "button")) return;
                Next();
                if (device == 0) pressed = true;   // button-only mode: lift the finger before the next press
            }
            if (pressed && above) pressed = false;
        }

        void UpdateKnob(float dt)
        {
            bool holding = false;
            foreach (var h in Hands())
            {
                bool closed = h.pinch >= ctx.grab.EffectivePinch || h.grip >= ctx.grab.EffectiveGrip;
                var p = L(h.pinchPoint);
                bool near = Vector3.Distance(p, knobAt + Vector3.up * KnobTop) < KnobReach * (turning ? 1.6f : 1f);
                if (!closed || !near) continue;
                holding = true;
                float yaw = HandYaw(h);
                if (!turning) { turning = true; grabYaw = yaw; grabKnob = knobAngle; Fx.Click(knob.position); }
                knobAngle = Wrap(grabKnob + Mathf.DeltaAngle(grabYaw, yaw));
                break;
            }
            turning = holding;
            knob.localRotation = Quaternion.Euler(0, knobAngle, 0);
            if (Mathf.Abs(Mathf.DeltaAngle(knobAngle, knobTarget)) < KnobTolerance)
            {
                holdT += dt;
                Fx.Tint(knobR, Color.Lerp(Palette.Orange, Palette.Teal, holdT / KnobHold));
                if (holdT >= KnobHold) { if (Score(knob.position, "knob")) Next(); }
            }
            else { holdT = 0; Fx.Tint(knobR, Palette.Orange); }
        }

        void UpdateLever(float dt)
        {
            bool holding = false;
            var hp = LeverHandleLocal;
            foreach (var h in Hands())
            {
                bool closed = h.pinch >= ctx.grab.EffectivePinch || h.grip >= ctx.grab.EffectiveGrip;
                var at = h.grip >= ctx.grab.EffectiveGrip ? L(h.palm) : L(h.pinchPoint);
                if (!closed || Vector3.Distance(at, hp) > LeverReach * (pulling ? 1.8f : 1f)) continue;
                holding = true;
                if (!pulling) Fx.Click(handle.position);
                leverZ = Mathf.Clamp(at.z - leverAt.z, LeverNear, LeverFar);
                break;
            }
            pulling = holding;
            if (!pulling) leverZ = Mathf.MoveTowards(leverZ, LeverFar, dt * 0.4f);   // spring back
            if (!leverArmed && leverZ > LeverFar - 0.02f) leverArmed = true;
            PlaceLever();
            if (leverArmed && leverZ <= LeverNear + 0.012f)
            {
                leverArmed = false;
                if (Score(handle.position, "lever")) Next();
            }
        }

        void PlaceLever()
        {
            var hp = LeverHandleLocal;
            handle.localPosition = hp;
            stalk.localPosition = new Vector3(hp.x, 0.04f, hp.z);
        }

        /// <summary>Wrist roll around the table's up axis, from the hand's lateral axis projected on the table.</summary>
        float HandYaw(HandSample h)
        {
            var right = ctx.table.InverseTransformDirection(h.rotation * Vector3.right);
            return Mathf.Atan2(right.x, right.z) * Mathf.Rad2Deg;
        }

        static float Wrap(float a) { a %= 360f; return a < 0 ? a + 360f : a; }
    }
}
