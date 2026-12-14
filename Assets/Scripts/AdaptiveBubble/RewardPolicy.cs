using System;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>Outcome of one bubble.</summary>
    public struct BubbleOutcome
    {
        public bool popped;
        public bool valid;     // tracking lost / therapist skipped: no learning from this bubble
        public float K;        // kinematic score 0..1 (only meaningful when popped)
        public static BubbleOutcome Pop(float k) => new BubbleOutcome { popped = true, valid = true, K = k };
        public static BubbleOutcome Miss() => new BubbleOutcome { popped = false, valid = true };
        public static BubbleOutcome Invalid() => new BubbleOutcome { valid = false };
    }

    /// <summary>
    /// Therapist strategy as a reward (paper Eq. 4, verified against Tables 4–5): miss 0.2, easy pop (K ≥ 0.8) −0.3,
    /// pop with difficulty 1 − 0.5·K — i.e. train at the edge of what the patient can do.
    /// The "safe" variant discourages repeated misses instead of rewarding them.
    /// </summary>
    [Serializable]
    public class RewardPolicy
    {
        public float miss = 0.2f;
        public float easy = -0.3f;
        public float easyThreshold = 0.8f;
        public float difficultBase = 1f;
        public float difficultSlope = 0.5f;

        public static RewardPolicy Paper() => new RewardPolicy();
        public static RewardPolicy Safe() => new RewardPolicy { miss = -0.2f };

        public float Reward(BubbleOutcome o)
        {
            if (!o.popped) return miss;
            if (o.K >= easyThreshold) return easy;
            return difficultBase - difficultSlope * o.K;
        }
    }
}
