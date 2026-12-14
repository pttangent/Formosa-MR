using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.InputSimulation
{
    /// <summary>Scriptable hands for tests and the Editor: place a palm, pinch / close the hand, or lose tracking.</summary>
    public sealed class SimulatedHandSource : IHandSource
    {
        readonly HandSample?[] hands = new HandSample?[2];

        public void Set(Side side, Vector3 palm, float pinch = 0, float grip = 0) =>
            hands[(int)side] = new HandSample { palm = palm, rotation = Quaternion.identity, pinchPoint = palm + new Vector3(0, 0, 0.05f), indexTip = palm + new Vector3(0, 0, 0.08f), pinch = pinch, grip = grip };

        public void Set(Side side, HandSample sample) => hands[(int)side] = sample;
        public void Lose(Side side) => hands[(int)side] = null;

        public bool TryGetPalm(Side side, out Vector3 p)
        {
            var h = hands[(int)side];
            p = h?.palm ?? default;
            return h.HasValue;
        }

        public bool TryGetHand(Side side, out HandSample s)
        {
            var h = hands[(int)side];
            s = h ?? default;
            return h.HasValue;
        }
    }
}
