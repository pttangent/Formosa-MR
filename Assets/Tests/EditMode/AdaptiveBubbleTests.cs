using System;
using System.Linq;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Q-learning reproduction against Pelosi et al. 2024 and the authors' code (anatdhn/RLSimulaton).
/// Reference runs of the authors' Python (3 seeds, 400 bubbles/day):
///   case 1 day 10 zone 1 = 335–363 bubbles; case 2 days 4–6 zone 3 = 266–336; case 2 day 10 zone 2 = 266–318.
/// </summary>
public class PaperReproductionTests
{
    static float[] ZoneShare(int[,] shows, int day, WorkspaceGrid g)
    {
        var z = new float[4]; float total = 0;
        for (int c = 0; c < g.Count; c++) { z[SimulatedPatient.PaperZone(g, c)] += shows[day - 1, c]; total += shows[day - 1, c]; }
        for (int i = 1; i < 4; i++) z[i] /= total;
        return z;
    }

    static int[,] RunPaper(SimulatedPatient p, int seed)
    {
        var mask = new SafetyMask(p.grid.Count) { cooling = false };
        var policy = new QPolicy(new QLearningAgent(p.grid, QLearningAgent.Params.Paper()), RewardPolicy.Paper(), mask);
        return p.Run(policy, 10, 400, seed);
    }

    [Test]
    public void RewardFunction_MatchesPublishedTables()
    {
        var r = RewardPolicy.Paper();
        Assert.AreEqual(0.2f, r.Reward(BubbleOutcome.Miss()), 1e-6);                  // Table 4 zone 1 days 1-3: 8.60 / 43
        Assert.AreEqual(-0.3f, r.Reward(BubbleOutcome.Pop(0.85f)), 1e-6);             // zone 3: -55.5 / 185
        Assert.AreEqual(0.7375f, r.Reward(BubbleOutcome.Pop(0.525f)), 1e-5);          // zone 2: 126.85 / 172
        Assert.AreEqual(0.8f, r.Reward(BubbleOutcome.Pop(0.4f)), 1e-6);               // zone 1 days 4-6: 164 / 205
        Assert.AreEqual(0.525f, MovementQuality.Combine(0.3f, 0.5f, 0.7f, 0.6f), 1e-6); // Eq. 3
    }

    [Test]
    public void Grid_PaperZonesHave8_12_236Cells()
    {
        var g = new WorkspaceGrid(8, 8, 4);
        var counts = new int[4];
        for (int c = 0; c < g.Count; c++) counts[SimulatedPatient.PaperZone(g, c)]++;
        CollectionAssert.AreEqual(new[] { 0, 8, 12, 236 }, counts);   // the authors' code (paper text says 4 / 12 / 240)
    }

    [Test]
    public void Case1_Stroke_TrainingMovesToTargetZoneOnceReachable()
    {
        float z2day3 = 0, z1day10 = 0, z3day10 = 0;
        for (int seed = 1; seed <= 3; seed++)
        {
            var shows = RunPaper(SimulatedPatient.PaperCase1(seed), seed);
            var g = new WorkspaceGrid(8, 8, 4);
            var d3 = ZoneShare(shows, 3, g); var d10 = ZoneShare(shows, 10, g);
            Assert.Greater(d3[2], d3[1], "days 1-3: zone 2 (reachable with difficulty) beats unreachable zone 1");
            z2day3 += d3[2] / 3; z1day10 += d10[1] / 3; z3day10 += d10[3] / 3;
        }
        Assert.Greater(z2day3, 0.5f, "days 1-3 focus on zone 2 (authors' code: ~80% on day 3)");
        Assert.Greater(z1day10, 0.75f, "day 10 focus on zone 1 (authors' code: 84-91%)");
        Assert.Less(z3day10, 0.05f, "easy zone almost never shown");
    }

    [Test]
    public void Case2_FrozenShoulder_BacksOffDuringPainFlareAndRecovers()
    {
        float z3day5 = 0, z2day10 = 0;
        for (int seed = 1; seed <= 3; seed++)
        {
            var shows = RunPaper(SimulatedPatient.PaperCase2(seed), seed);
            var g = new WorkspaceGrid(8, 8, 4);
            z3day5 += ZoneShare(shows, 5, g)[3] / 3;
            z2day10 += ZoneShare(shows, 10, g)[2] / 3;
        }
        Assert.Greater(z3day5, 0.55f, "pain flare: training moves to the zone that is now difficult (authors' code: 66-84%)");
        Assert.Greater(z2day10, 0.5f, "recovery: back to zone 2 (authors' code: 66-80%)");
    }

    [Test]
    public void PaperEpsilon_FollowsAuthorsSchedule()
    {
        var g = new WorkspaceGrid(8, 8, 4);
        var a = new QLearningAgent(g, QLearningAgent.Params.Paper());
        Assert.AreEqual(0.9f, a.Epsilon, 1e-6);
        a.Update(0, 0, g.Move(0, WorkspaceGrid.Action.Up), 0.2f);
        Assert.AreEqual(0.5f, a.Epsilon, 1e-6, "10000 / (1 * 0.2) clamps to 0.5");
        for (int i = 0; i < 500; i++) a.Update(0, 0, g.Move(0, WorkspaceGrid.Action.Up), 1f);
        Assert.AreEqual(0.3f, a.Epsilon, 1e-6, "large step*reward clamps to 0.3");
    }

    [Test]
    public void OutOfGridActions_StartAtMinus100_AndAreNeverTaken()
    {
        var g = new WorkspaceGrid(8, 8, 4);
        var a = new QLearningAgent(g, QLearningAgent.Params.Paper());
        int corner = g.Index(0, 0, 0);
        Assert.AreEqual(QLearningAgent.Invalid, a.Q(corner, (int)WorkspaceGrid.Action.Left));
        Assert.AreEqual(0f, a.Q(corner, (int)WorkspaceGrid.Action.Right));
        var rng = new System.Random(5);
        for (int i = 0; i < 300; i++)
        {
            int act = a.SelectAction(corner, rng);
            Assert.GreaterOrEqual(g.Move(corner, (WorkspaceGrid.Action)act), 0);
        }
    }
}

public class ProductPolicyTests
{
    static readonly WorkspaceGrid G = new WorkspaceGrid(5, 5, 3);

    static (QPolicy, SafetyMask) Q(float eps = 0.2f)
    {
        var mask = new SafetyMask(G.Count);
        return (new QPolicy(new QLearningAgent(G, QLearningAgent.Params.Product(eps)), RewardPolicy.Safe(), mask), mask);
    }

    [Test]
    public void ForbiddenCells_AreNeverShown_ByAnyPolicy()
    {
        foreach (var make in new Func<SafetyMask, IBubblePolicy>[] {
            m => new FixedPolicy(m), m => new RulePolicy(G, m),
            m => new QPolicy(new QLearningAgent(G, QLearningAgent.Params.Product()), RewardPolicy.Safe(), m) })
        {
            var mask = new SafetyMask(G.Count);
            for (int c = 0; c < G.Count; c++) if (G.Coord(c).y == 4 || G.Coord(c).x == 0) mask.allowed[c] = false;   // top row + far left
            var p = SimulatedPatient.FromAbility(G, (d, c) => 0.5f);
            var shows = p.Run(make(mask), 3, 200, 11);
            for (int c = 0; c < G.Count; c++)
                if (!mask.allowed[c]) for (int d = 0; d < 3; d++) Assert.AreEqual(0, shows[d, c], $"{make(mask).Name} showed forbidden cell {c}");
        }
    }

    [Test]
    public void DifficultLeftSide_GetsMostPractice()
    {
        var (policy, _) = Q();
        // left two columns reachable with difficulty (K 0.5), the rest easy (K 0.9)
        var p = SimulatedPatient.FromAbility(G, (d, c) => G.Coord(c).x <= 1 ? 0.5f : 0.9f);
        var shows = p.Run(policy, 3, 300, 21);
        float left = 0, all = 0;
        for (int c = 0; c < G.Count; c++) { all += shows[2, c]; if (G.Coord(c).x <= 1) left += shows[2, c]; }
        Assert.Greater(left / all, 0.6f, "left columns are 40% of the cells but should dominate practice by day 3");
    }

    [Test]
    public void UnreachableHighCells_RestInsteadOfRepeatingFailures()
    {
        var (policy, mask) = Q();
        var p = SimulatedPatient.FromAbility(G, (d, c) => G.Coord(c).y >= 3 ? 0f : G.Coord(c).y == 2 ? 0.55f : 0.9f);
        var shows = p.Run(policy, 3, 300, 31);
        float top = 0, all = 0;
        for (int c = 0; c < G.Count; c++) { all += shows[2, c]; if (G.Coord(c).y >= 3) top += shows[2, c]; }
        Assert.Less(top / all, 0.15f, "safe reward: misses are discouraged, not trained");
    }

    [Test]
    public void AllEasy_DoesNotCollapseOnOneCell()
    {
        var (policy, _) = Q();
        var shows = SimulatedPatient.FromAbility(G, (d, c) => 0.9f).Run(policy, 1, 400, 41);
        int max = 0; for (int c = 0; c < G.Count; c++) max = Math.Max(max, shows[0, c]);
        Assert.Less(max / 400f, 0.2f);
    }

    [Test]
    public void ImprovingPatient_ShiftsPracticeOutward()
    {
        var (policy, _) = Q();
        // far depth layer: unreachable on days 1-2, difficult from day 3; near layers become easy
        var p = SimulatedPatient.FromAbility(G, (d, c) => G.Coord(c).z == 2 ? (d <= 2 ? 0f : 0.5f) : G.Coord(c).z == 1 ? (d <= 2 ? 0.5f : 0.9f) : 0.9f);
        var shows = p.Run(policy, 5, 300, 51);
        float FarShare(int day) { float f = 0, a = 0; for (int c = 0; c < G.Count; c++) { a += shows[day, c]; if (G.Coord(c).z == 2) f += shows[day, c]; } return f / a; }
        Assert.Less(FarShare(1), 0.2f);
        Assert.Greater(FarShare(4), 0.5f);
    }

    [Test]
    public void TrackingLoss_IsNotLearnedFrom()
    {
        var (policy, _) = Q();
        var p = SimulatedPatient.FromAbility(G, (d, c) => 0.5f, n => true);   // every bubble invalid
        p.Run(policy, 1, 100, 61);
        Assert.AreEqual(0, policy.agent.Steps);
        foreach (var v in policy.agent.q) Assert.IsTrue(v == 0f || v == QLearningAgent.Invalid);
    }

    [Test]
    public void RulePolicy_LevelFollowsPerformance()
    {
        var mask = new SafetyMask(G.Count);
        var rule = new RulePolicy(G, mask);
        float start = rule.Level;
        for (int i = 0; i < 5; i++) rule.Report(0, BubbleOutcome.Pop(0.9f));
        Assert.Greater(rule.Level, start);
        for (int i = 0; i < 10; i++) rule.Report(0, BubbleOutcome.Miss());
        Assert.Less(rule.Level, start);
    }

    [Test]
    public void QTable_SurvivesSaveLoad_AndRejectsOtherGrids()
    {
        var a = new QLearningAgent(G, QLearningAgent.Params.Product());
        a.Update(0, 0, G.Move(0, WorkspaceGrid.Action.Up), 0.8f);
        var json = a.ToJson();
        var b = new QLearningAgent(G, QLearningAgent.Params.Product());
        Assert.IsTrue(b.LoadJson(json));
        Assert.AreEqual(a.Q(0, 0), b.Q(0, 0));
        Assert.AreEqual(1, b.Steps);
        Assert.IsFalse(new QLearningAgent(new WorkspaceGrid(8, 8, 4), QLearningAgent.Params.Product()).LoadJson(json));
    }

    [Test]
    public void SafeMask_RestsCellAfterThreeMisses()
    {
        var m = new SafetyMask(G.Count);
        for (int i = 0; i < 3; i++) m.Report(7, BubbleOutcome.Miss());
        Assert.IsFalse(m.Ok(7)); Assert.IsTrue(m.Cooling(7));
        for (int i = 0; i < 10; i++) m.Report(8, BubbleOutcome.Pop(0.5f));
        Assert.IsTrue(m.Ok(7));
    }
}

public class MovementQualityTests
{
    [Test]
    public void StraightBellShapedReach_ScoresHigh_JerkyDetourScoresLow()
    {
        var r = new MovementQuality.Reference();
        var target = new Vector3(0, 0, 0.4f);
        var good = new MovementQuality(); good.Begin(target);
        for (int i = 0; i <= 40; i++)   // 1 s minimum-jerk-ish reach, straight
        {
            float t = i / 40f, s = t * t * t * (10 - 15 * t + 6 * t * t);
            good.Add(t, new Vector3(0, 0, 0.4f * s));
        }
        var g = good.Finish(1f, r);
        Assert.IsTrue(g.valid);
        Assert.Greater(g.m1, 0.95f); Assert.AreEqual(1f, g.m2, 1e-4); Assert.Greater(g.K, 0.8f);

        var bad = new MovementQuality(); bad.Begin(target);
        for (int i = 0; i <= 120; i++)   // 3 s, sideways detour, stop-and-go
        {
            float t = i / 40f, s = Mathf.Clamp01(t / 3f);
            float stutter = Mathf.Abs(Mathf.Sin(t * 6f));
            bad.Add(t, new Vector3(0.15f * Mathf.Sin(s * Mathf.PI), 0, 0.4f * (s - 0.04f * stutter * (1 - s))));
        }
        var b = bad.Finish(3f, r);
        Assert.Less(b.m1, g.m1); Assert.Less(b.m2, 1f); Assert.Less(b.m3, g.m3);
        Assert.Less(b.K, 0.8f, "difficult reach → positive training reward");
    }

    [Test]
    public void SparseTracking_IsInvalid()
    {
        var q = new MovementQuality(); q.Begin(Vector3.one);
        for (int i = 0; i < 20; i++) q.Add(i * 0.05f, i % 3 == 0 ? Vector3.zero : (Vector3?)null);
        Assert.IsFalse(q.Finish(1f, new MovementQuality.Reference()).valid);
    }
}

public class BubbleGameTests
{
    GameObject root; BubbleGame game; SimulatedHandSource hands;

    [SetUp] public void SetUp()
    {
        root = new GameObject("bubbles");
        game = root.AddComponent<BubbleGame>();
        game.Configure(new BubbleSettings { layout = "table", grid = "product", count = 3, lifetime = 3f, hand = "right" });
        game.table = new GameObject("table").transform; game.table.SetParent(root.transform);
        hands = new SimulatedHandSource(); game.Hands = hands;
    }

    [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

    [Test]
    public void Layouts_MakeTheirGrids()
    {
        Assert.AreEqual(new Vector3Int(5, 1, 3), Dims(game.Grid));
        game.Configure(new BubbleSettings { layout = "wall", grid = "paper" });
        Assert.AreEqual(new Vector3Int(8, 8, 1), Dims(game.Grid));
        game.Configure(new BubbleSettings { layout = "space", grid = "paper" });
        Assert.AreEqual(new Vector3Int(8, 8, 4), Dims(game.Grid));
    }

    static Vector3Int Dims(WorkspaceGrid g) => new Vector3Int(g.nx, g.ny, g.nz);

    [Test]
    public void TouchPops_TimeoutMisses_SetEnds()
    {
        int ended = 0; bool finished = false;
        game.BubbleEnded += (c, o, k, r) => ended++;
        game.Finished += () => finished = true;
        Assert.IsTrue(game.StartSet());
        var start = new Vector3(0, 0.1f, -0.4f);

        // 1: reach straight to the bubble in 0.8 s
        var b = game.BubblePosition.Value;
        for (int i = 0; i <= 16 && game.LastResult == ""; i++) { hands.Set(Side.Right, Vector3.Lerp(start, b, i / 16f), 0, 0); game.Advance(0.05f); }
        Assert.AreEqual("pop", game.LastResult);
        Assert.AreEqual(1, game.Popped);

        // 2: hand stays away → miss after lifetime
        game.Advance(0.7f);   // gap
        Assert.IsNotNull(game.BubblePosition);
        hands.Set(Side.Right, start, 0, 0);
        for (int i = 0; i < 80 && game.Done < 2; i++) game.Advance(0.05f);
        Assert.AreEqual("miss", game.LastResult);

        // 3: tracking lost the whole time → invalid, not a miss
        game.Advance(0.7f);
        hands.Lose(Side.Right);
        for (int i = 0; i < 80 && game.Done < 3; i++) game.Advance(0.05f);
        Assert.AreEqual("invalid", game.LastResult);
        Assert.AreEqual(3, ended);
        Assert.IsTrue(finished);
        Assert.AreEqual("idle", game.State);
    }

    [TestCase("table","fixed")]
    [TestCase("wall","rule")]
    [TestCase("space","q")]
    public void PairUsesMatchingHandsAndDoesNotRespawnCompletedSide(string layout,string policy)
    {
        game.Configure(new BubbleSettings {hand="both",layout=layout,policy=policy,count=3,centerX=.11f});
        Assert.AreEqual(4,game.Settings.count);
        Assert.IsTrue(game.StartSet());
        var left=game.Position(Side.Left).Value;
        var right=game.Position(Side.Right).Value;
        Assert.Less(left.x,.11f);
        Assert.Greater(right.x,.11f);
        hands.Set(Side.Left,right);
        hands.Set(Side.Right,left);
        game.Advance(.02f);
        Assert.Zero(game.Done);
        hands.Set(Side.Left,left);
        game.Advance(.02f);
        Assert.AreEqual(1,game.LeftPops);
        Assert.AreEqual(0,game.RightPops);
        game.Pause();
        Assert.IsNull(game.BubblePosition);
        game.Resume();
        Assert.IsNull(game.Position(Side.Left));
        Assert.AreEqual(right,game.Position(Side.Right));
        hands.Set(Side.Right,right);
        game.Advance(.02f);
        game.Advance(.7f);
        hands.Set(Side.Left,game.Position(Side.Left).Value);
        hands.Set(Side.Right,game.Position(Side.Right).Value);
        game.Advance(.02f);
        Assert.AreEqual(2,game.LeftPops);
        Assert.AreEqual(2,game.RightPops);
        Assert.AreEqual(4,game.Pops.Sum());
        Assert.AreEqual("idle",game.State);
    }

    [Test]
    public void PairedPolicyRespectsExcludedCellsAndTimeout()
    {
        game.Configure(new BubbleSettings {hand="both",count=4,lifetime=3});
        game.SetForbidden(Enumerable.Range(0,game.Grid.Count).Except(new[]{0,4}).ToArray());
        Assert.IsTrue(game.StartSet());
        Assert.AreEqual(0,game.LeftCell);
        Assert.AreEqual(4,game.RightCell);
        game.Advance(3.1f);
        Assert.AreEqual(2,game.Done);
        game.Advance(.7f);
        game.SetForbidden(new[]{game.LeftCell});
        Assert.AreNotEqual(0,game.LeftCell);
        game.SetForbidden(Enumerable.Range(0,game.Grid.Count).Except(new[]{4}).ToArray());
        Assert.AreEqual("idle",game.State);
        Assert.IsFalse(game.StartSet());
    }

    [Test]
    public void LittleFingerSegmentCanPopWithoutPalmOrIndexContact()
    {
        game.Configure(new BubbleSettings{hand="left"});
        game.StartSet();
        var c=game.Position(Side.Left).Value;
        hands.Set(Side.Left,new HandSample {palm=c-Vector3.forward*.12f,
            little=new FingerChain(c-Vector3.forward*.08f,c-Vector3.forward*.042f,c-Vector3.forward*.02f,c)});
        game.Advance(.02f);
        Assert.AreEqual(1,game.LeftPops);
    }

    [Test]
    public void WrongHand_DoesNotPop()
    {
        game.StartSet();
        hands.Set(Side.Left, game.BubblePosition.Value, 0, 0);
        game.Advance(0.05f);
        Assert.AreEqual(0, game.Popped, "right-hand set ignores the left hand");
    }

    [Test]
    public void TableLayout_BubblesSitOnTheTable_InsideTheWorkspace()
    {
        game.Box(out var min, out var size);
        for (int c = 0; c < game.Grid.Count; c++)
        {
            var p = game.CellWorld(c);
            Assert.AreEqual(game.Settings.diameter / 2 + 0.01f, p.y, 1e-4);
            Assert.That(p.x, Is.InRange(min.x, min.x + size.x));
            Assert.That(p.z, Is.InRange(min.z, min.z + size.z));
        }
    }

    [Test]
    public void ForcedNext_And_ForbiddenCells()
    {
        game.SetForbidden(Enumerable.Range(0, game.Grid.Count).Where(c => c != 4 && c != 9).ToArray());
        Assert.IsFalse(game.ForceNext(0), "cannot force a forbidden cell");
        Assert.IsTrue(game.ForceNext(9));
        game.StartSet();
        Assert.AreEqual(9, game.Current);
        game.SetForbidden(new int[0]);
    }
}
