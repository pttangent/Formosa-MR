# Adaptive Bubble Lab（自適應泡泡訓練）

A level of the MR Rehabilitation Scene, based on
Pelosi A.D. et al., *Personalized rehabilitation approach for reaching movement using reinforcement learning*,
Sci Rep 14:17675 (2024), doi:10.1038/s41598-024-64514-6 — and the authors' simulation code
(github.com/anatdhn/RLSimulaton, `main_version_qlearning.py`).

## How it rehabilitates

One bubble at a time; the patient reaches and touches it with the trained hand (shoulder + elbow reaching).
Every reach is scored (Eq. 3, K = mean of m1–m4, 1 = healthy reach):

| | measure | here |
|---|---|---|
| m1 | path length | straight distance ÷ travelled path |
| m2 | smoothness | 1 ÷ number of speed peaks |
| m3 | time to pop | expected time (0.6 s + distance ÷ 0.35 m/s) ÷ actual |
| m4 | peak speed | peak ÷ 0.8 m/s |

The therapist's strategy is the reward (Eq. 4): **reachable with difficulty → many bubbles, easy → few, unreachable → a few retries**.
Q-learning (state = bubble cell, actions = up/down/left/right/forward/back) learns *where* the patient is at that edge and
keeps placing bubbles there; as the patient changes, the focus follows.

| outcome | paper reward | safe reward (default) |
|---|---|---|
| not popped | +0.2 | −0.2, and 3 misses in a row rest the cell for 10 bubbles |
| popped, K ≥ 0.8 | −0.3 | −0.3 |
| popped, K < 0.8 | 1 − 0.5·K | 1 − 0.5·K |
| hand tracking lost | — | not scored, no learning |

## Modes

- **Layouts**: tabletop (bubbles resting on the calibrated table, forearm supported), wall (vertical plane), 3-D space.
- **Grid**: paper 8×8×4, product 5×5×3 (coarser, fewer bubbles to learn).
- **Policies** (study arms, same game otherwise): A fixed (uniform), B rule-based staircase on reach distance, C Q-learning.
- **Paper reproduction** = grid "paper" + reward "paper": α 0.4, γ 1, ε = clamp(10000 ÷ (steps × total reward), 0.3, 0.5)
  from 0.9, and the authors' update rule `Q ← (1−α)Q + α(r + γ·maxQ' − Q)` (differs from the paper's Eq. 1; kept to reproduce the tables).
  Otherwise product mode: α 0.3, γ 0.9, fixed ε (0.2), textbook update, max over safe actions only.
- Therapist-forbidden cells are never used in any mode. The therapist can force the next bubble, freeze or reset learning.
- Q-tables persist per subject, layout, grid and mode, so learning continues across sessions (the paper's "days").

## Verification (headless, `scripts/test.sh`, report via `scripts/scene.sh BubbleSimulationReport.Run`)

Simulated patients follow the paper's Tables 2–3 (zones as in the authors' code: zone 1 = 8 cells, zone 2 = 12, zone 3 = 236).

| bubbles in zone (of 400) | paper Table 4/5 | authors' code, 3 seeds | this implementation, seed 1 |
|---|---|---|---|
| case 1, day 10, zone 1 | 351 | 335–363 | 346 |
| case 1, day 7 dip, zone 1 | 317 | — | 297 |
| case 2, day 5, zone 3 | 316 | — | 393 |
| case 2, day 10, zone 2 | 318 | 266–318 | 304 |

Product-mode tests: forbidden cells never shown (all policies); difficult left side gets > 60 % of practice;
unreachable cells < 15 %; improving patient shifts practice outward; lost tracking never updates the table.

## Limits

The paper is a proof-of-concept simulation; clinical benefit has not been shown. The kinematic reference speeds,
safe-mode reward and product parameters are engineering defaults that need calibration on patients (bare-hand
tracking on Quest 3, seated MR tabletop use) before any clinical claim.
