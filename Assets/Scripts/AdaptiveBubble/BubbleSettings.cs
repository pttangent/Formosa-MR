using System;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>Everything the therapist can set for Adaptive Bubble Lab (sent as one object over the control protocol).</summary>
    [Serializable]
    public class BubbleSettings
    {
        public string layout = "space";     // table (on the table top) | wall (vertical plane) | space (3-D box)
        public string grid = "product";     // paper (8×8×4) | product (5×5×3)
        public string policy = "q";         // q (Q-learning) | rule (rule-based staircase) | fixed (uniform)
        public string reward = "safe";      // paper (miss +0.2) | safe (miss −0.2, resting cells)
        public bool learning = true;        // freeze the Q-table when false
        public float epsilon = 0.2f;        // product mode exploration
        public float diameter = 0.10f;      // m
        public float lifetime = 10f;        // s before an untouched bubble counts as a miss
        public int count = 30;              // bubbles per set
        public string hand = "right";       // left | right | both
        public float width = 0.7f, height = 0.5f, depth = 0.35f;   // workspace (m)
        public float midlineOffset; // signed distance from selected region centre (m)
        public float centerX; // table-local horizontal offset
        public float near = -0.15f;         // table-local z of the workspace's near face
        public float baseHeight = 0.1f;     // wall / space: lowest bubble row above the table (m)

        public BubbleSettings Clamped()
        {
            var s = (BubbleSettings)MemberwiseClone();
            if (s.layout != "table" && s.layout != "wall") s.layout = "space";
            if (s.grid != "paper") s.grid = "product";
            if (s.policy != "rule" && s.policy != "fixed") s.policy = "q";
            if (s.reward != "paper") s.reward = "safe";
            if (s.hand != "left" && s.hand != "both") s.hand = "right";
            s.epsilon = Clamp(s.epsilon, 0f, 0.9f);
            s.diameter = Clamp(s.diameter, 0.05f, 0.2f);
            s.lifetime = Clamp(s.lifetime, 3f, 30f);
            s.count = s.count < 1 ? 1 : s.count > 400 ? 400 : s.count;
            if (s.hand=="both" && s.count%2!=0) s.count++; // complete pairs
            s.centerX = Clamp(s.centerX,-1f,1f);
            s.width = Clamp(s.width, 0.2f, 1.2f);
            s.midlineOffset=s.hand=="both" ? Clamp(s.midlineOffset,-s.width*.45f,s.width*.45f) : 0;
            s.height = Clamp(s.height, 0.1f, 0.9f);
            s.depth = Clamp(s.depth, 0.1f, 0.6f);
            s.near = Clamp(s.near, -0.4f, 0.4f);
            s.baseHeight = Clamp(s.baseHeight, 0f, 0.5f);
            return s;
        }

        /// <summary>Grid dims for the layout: the paper's 8×8×4, or a coarser 5×5×3 for shorter clinical sets.</summary>
        public WorkspaceGrid MakeGrid()
        {
            int a = grid == "paper" ? 8 : 5, d = grid == "paper" ? 4 : 3;
            return layout == "table" ? new WorkspaceGrid(a, 1, d) : layout == "wall" ? new WorkspaceGrid(a, a, 1) : new WorkspaceGrid(a, a, d);
        }

        static float Clamp(float v, float lo, float hi) => float.IsNaN(v) ? lo : v < lo ? lo : v > hi ? hi : v;
    }
}
