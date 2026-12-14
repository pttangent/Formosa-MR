using System.IO;
using System.Text;
using Formosa.MR.AdaptiveBubble;
using UnityEngine;

// Headless research report: scripts/scene.sh BubbleSimulationReport.Run → Logs/bubble-sim/
//  - paper reproduction: bubbles per zone per day for test cases 1 and 2 (compare with Tables 4–5)
//  - study arms A/B/C (fixed / rule / Q-learning) on the same simulated patients, product grid 5×5×3
public static class BubbleSimulationReport
{
    public static void Run()
    {
        var dir = Path.Combine("Logs", "bubble-sim");
        Directory.CreateDirectory(dir);
        var md = new StringBuilder("# Adaptive Bubble Lab — headless simulation\n\n");

        foreach (var (name, make) in new (string, System.Func<int, SimulatedPatient>)[] { ("case1", s => SimulatedPatient.PaperCase1(s)), ("case2", s => SimulatedPatient.PaperCase2(s)) })
        {
            var csv = new StringBuilder("seed,day,zone1,zone2,zone3\n");
            md.Append($"## Paper {name} (8×8×4, α 0.4, γ 1, authors' ε) — bubbles per zone, seed 1\n\n| day | zone 1 | zone 2 | zone 3 |\n|---|---|---|---|\n");
            for (int seed = 1; seed <= 5; seed++)
            {
                var p = make(seed);
                var policy = new QPolicy(new QLearningAgent(p.grid, QLearningAgent.Params.Paper()), RewardPolicy.Paper(), new SafetyMask(p.grid.Count) { cooling = false });
                var shows = p.Run(policy, 10, 400, seed);
                for (int d = 0; d < 10; d++)
                {
                    var z = new int[4];
                    for (int c = 0; c < p.grid.Count; c++) z[SimulatedPatient.PaperZone(p.grid, c)] += shows[d, c];
                    csv.Append($"{seed},{d + 1},{z[1]},{z[2]},{z[3]}\n");
                    if (seed == 1) md.Append($"| {d + 1} | {z[1]} | {z[2]} | {z[3]} |\n");
                }
            }
            File.WriteAllText(Path.Combine(dir, $"paper_{name}.csv"), csv.ToString());
            md.Append('\n');
        }

        // study arms on one patient: difficult left columns, unreachable top row
        var g = new WorkspaceGrid(5, 5, 3);
        md.Append("## Study arms (5×5×3, patient: left columns difficult, top row unreachable), day 3 of 300 bubbles/day\n\n| policy | % in difficult cells | % in unreachable cells | pop rate |\n|---|---|---|---|\n");
        foreach (var arm in new[] { "fixed", "rule", "q" })
        {
            var mask = new SafetyMask(g.Count);
            IBubblePolicy pol = arm == "fixed" ? new FixedPolicy(mask) : arm == "rule" ? (IBubblePolicy)new RulePolicy(g, mask)
                : new QPolicy(new QLearningAgent(g, QLearningAgent.Params.Product()), RewardPolicy.Safe(), mask);
            var p = SimulatedPatient.FromAbility(g, (d, c) => g.Coord(c).y == 4 ? 0f : g.Coord(c).x <= 1 ? 0.5f : 0.9f);
            int pops = 0, n = 0;
            var shows = p.Run(pol, 3, 300, 7, (day, c, o, r) => { if (day == 3) { n++; if (o.popped) pops++; } });
            float diff = 0, unr = 0, all = 0;
            for (int c = 0; c < g.Count; c++)
            {
                all += shows[2, c];
                if (g.Coord(c).y == 4) unr += shows[2, c]; else if (g.Coord(c).x <= 1) diff += shows[2, c];
            }
            md.Append($"| {arm} | {100 * diff / all:0} | {100 * unr / all:0} | {100f * pops / n:0} |\n");
        }
        File.WriteAllText(Path.Combine(dir, "report.md"), md.ToString());
        Debug.Log("[BubbleSimulationReport] wrote " + dir);
    }
}
