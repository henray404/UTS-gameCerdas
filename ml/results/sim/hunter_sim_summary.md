# Hunter decision-layer simulation (pure C#, CPU)

- Train layouts: ModularGrid seeds 0..999 (12/14/16 rooms). Held-out layouts: seeds 100000..100199 (200 houses), never used in training.
- Q-learning: 5 independent tables (train seeds 1..5), 3000 episodes each, epsilon 1 -> 0.05 over 600 episodes, thief skill U(0.1, 0.9). Training wall time 0.7 s total.
- Evaluation: greedy, 5 episodes per held-out house per condition, identical episode seeds for every policy (paired). Episode cap 180 s = timeout (truncation).
- Shipped table = `Resources/Adaptive/hunter_qtable.json` (trained in the old Unity build on Campaign shells), evaluated here without retraining: a transfer check, not a claim about the game.
- p = two-sided two-proportion z test against GoLastKnown in the same condition, uncorrected. With 15 Q-learning comparisons (3 thieves x 5 seeds) the Bonferroni threshold is 0.0033.
- Baselines: "FSM" is a crude go-to-memory + 8 s random search, not the game's MonsterTactics Utility AI (that needs NavMesh/Unity and is not simulated here).
- Calibration (chase speed, strike chance, sight probabilities) was swept once on houses 100000..100039 with GoLastKnown/FSM/random only, before any Q-table was trained, then frozen.
- Runtime: Mono, CLR 4.0.30319.42000, Unix. Command: `ml/sim/run-hunter-sim.sh` (args 5 3000 200 5).

## Thief: ThiefStyle.ForSkill(0.2)

| policy | caught/episodes | catch rate [95% Wilson] | vs GoLastKnown | mean catch time s | timeouts | decisions/ep | empty hide checks/ep | dry arrivals/ep | action mix % (GoLast Sweep Intcp Ambush Check GiveUp) | us/decision |
|---|---:|---|---|---:|---:|---:|---:|---:|---|---:|
| Always GoLastKnown | 606/1000 | 60.6% [57.5, 63.6] | – | 49.9 | 2.0% | 11.04 | 0.00 | 1.99 | 100 0 0 0 0 0 | 0.1 |
| FSM baseline (search 8 s) | 592/1000 | 59.2% [56.1, 62.2] | -1.4 pts, p=0.523 | 49.3 | 0.9% | 0.00 | 0.00 | 0.00 | - - - - - - | 0.0 |
| Random allowed action | 590/1000 | 59.0% [55.9, 62.0] | -1.6 pts, p=0.466 | 51.5 | 2.5% | 9.77 | 0.26 | 0.94 | 18 18 18 14 16 16 | 0.2 |
| Q-learning seed 1 | 622/1000 | 62.2% [59.2, 65.2] | +1.6 pts, p=0.462 | 52.0 | 0.6% | 10.20 | 0.69 | 1.22 | 25 18 25 1 29 2 | 0.2 |
| Q-learning seed 2 | 653/1000 | 65.3% [62.3, 68.2] | +4.7 pts, p=0.030 | 52.7 | 0.7% | 10.00 | 0.92 | 0.86 | 20 27 1 6 41 5 | 0.2 |
| Q-learning seed 3 | 623/1000 | 62.3% [59.3, 65.3] | +1.7 pts, p=0.435 | 51.6 | 2.2% | 10.24 | 0.53 | 1.08 | 19 19 25 12 20 5 | 0.2 |
| Q-learning seed 4 | 629/1000 | 62.9% [59.9, 65.8] | +2.3 pts, p=0.290 | 54.8 | 3.2% | 10.50 | 0.69 | 1.18 | 27 16 4 20 31 3 | 0.2 |
| Q-learning seed 5 | 647/1000 | 64.7% [61.7, 67.6] | +4.1 pts, p=0.058 | 53.1 | 2.8% | 9.57 | 0.50 | 0.74 | 16 38 2 18 21 4 | 0.2 |
| Shipped Q-table (no retrain) | 634/1000 | 63.4% [60.4, 66.3] | +2.8 pts, p=0.197 | 53.0 | 1.5% | 10.22 | 0.36 | 1.26 | 49 28 5 6 11 1 | 0.2 |

Q-learning across seeds: mean 63.5% (sd 1.4) vs GoLastKnown 60.6%; significantly better in 1/5 seeds, worse in 0/5.

## Thief: ThiefStyle.ForSkill(0.8)

| policy | caught/episodes | catch rate [95% Wilson] | vs GoLastKnown | mean catch time s | timeouts | decisions/ep | empty hide checks/ep | dry arrivals/ep | action mix % (GoLast Sweep Intcp Ambush Check GiveUp) | us/decision |
|---|---:|---|---|---:|---:|---:|---:|---:|---|---:|
| Always GoLastKnown | 766/1000 | 76.6% [73.9, 79.1] | – | 65.7 | 6.4% | 16.21 | 0.00 | 7.94 | 100 0 0 0 0 0 | 0.1 |
| FSM baseline (search 8 s) | 555/1000 | 55.5% [52.4, 58.6] | -21.1 pts, p=0.000 | 63.4 | 9.1% | 0.00 | 0.00 | 0.00 | - - - - - - | 0.0 |
| Random allowed action | 614/1000 | 61.4% [58.3, 64.4] | -15.2 pts, p=0.000 | 69.4 | 10.5% | 11.62 | 0.21 | 3.15 | 18 18 18 14 16 16 | 0.1 |
| Q-learning seed 1 | 790/1000 | 79.0% [76.4, 81.4] | +2.4 pts, p=0.197 | 58.8 | 3.8% | 10.20 | 0.33 | 1.32 | 21 15 15 1 47 1 | 0.2 |
| Q-learning seed 2 | 807/1000 | 80.7% [78.1, 83.0] | +4.1 pts, p=0.025 | 59.2 | 3.5% | 9.87 | 0.41 | 1.04 | 21 16 0 5 55 3 | 0.2 |
| Q-learning seed 3 | 774/1000 | 77.4% [74.7, 79.9] | +0.8 pts, p=0.671 | 60.9 | 4.3% | 9.58 | 0.28 | 1.07 | 14 13 17 7 42 7 | 0.2 |
| Q-learning seed 4 | 786/1000 | 78.6% [76.0, 81.0] | +2.0 pts, p=0.283 | 62.2 | 5.4% | 10.50 | 0.32 | 1.54 | 21 12 5 13 48 2 | 0.2 |
| Q-learning seed 5 | 809/1000 | 80.9% [78.3, 83.2] | +4.3 pts, p=0.019 | 59.6 | 3.7% | 9.24 | 0.25 | 0.87 | 14 25 2 13 43 3 | 0.2 |
| Shipped Q-table (no retrain) | 672/1000 | 67.2% [64.2, 70.0] | -9.4 pts, p=0.000 | 70.0 | 14.7% | 13.43 | 0.17 | 4.45 | 46 17 10 13 12 2 | 0.2 |

Q-learning across seeds: mean 79.3% (sd 1.5) vs GoLastKnown 76.6%; significantly better in 2/5 seeds, worse in 0/5.

## Thief: ThiefStyle.Random (legacy bot)

| policy | caught/episodes | catch rate [95% Wilson] | vs GoLastKnown | mean catch time s | timeouts | decisions/ep | empty hide checks/ep | dry arrivals/ep | action mix % (GoLast Sweep Intcp Ambush Check GiveUp) | us/decision |
|---|---:|---|---|---:|---:|---:|---:|---:|---|---:|
| Always GoLastKnown | 681/1000 | 68.1% [65.1, 70.9] | – | 55.6 | 2.4% | 12.15 | 0.00 | 3.97 | 100 0 0 0 0 0 | 0.1 |
| FSM baseline (search 8 s) | 573/1000 | 57.3% [54.2, 60.3] | -10.8 pts, p=0.000 | 53.5 | 2.1% | 0.00 | 0.00 | 0.00 | - - - - - - | 0.0 |
| Random allowed action | 614/1000 | 61.4% [58.3, 64.4] | -6.7 pts, p=0.002 | 58.0 | 3.6% | 10.09 | 0.22 | 1.69 | 18 18 18 14 16 16 | 0.1 |
| Q-learning seed 1 | 683/1000 | 68.3% [65.4, 71.1] | +0.2 pts, p=0.923 | 51.4 | 1.6% | 9.45 | 0.44 | 1.15 | 24 18 20 1 36 1 | 0.2 |
| Q-learning seed 2 | 693/1000 | 69.3% [66.4, 72.1] | +1.2 pts, p=0.563 | 52.6 | 1.4% | 9.19 | 0.60 | 0.91 | 21 22 0 6 47 4 | 0.2 |
| Q-learning seed 3 | 700/1000 | 70.0% [67.1, 72.8] | +1.9 pts, p=0.358 | 52.2 | 1.9% | 9.10 | 0.33 | 1.03 | 17 17 22 10 28 6 | 0.2 |
| Q-learning seed 4 | 694/1000 | 69.4% [66.5, 72.2] | +1.3 pts, p=0.531 | 54.1 | 2.5% | 9.47 | 0.42 | 1.16 | 24 15 5 16 38 2 | 0.2 |
| Q-learning seed 5 | 704/1000 | 70.4% [67.5, 73.1] | +2.3 pts, p=0.265 | 54.6 | 2.5% | 9.02 | 0.37 | 0.72 | 15 32 2 16 31 4 | 0.2 |
| Shipped Q-table (no retrain) | 648/1000 | 64.8% [61.8, 67.7] | -3.3 pts, p=0.118 | 55.8 | 3.4% | 10.75 | 0.25 | 2.20 | 47 23 8 9 12 2 | 0.2 |

Q-learning across seeds: mean 69.5% (sd 0.8) vs GoLastKnown 68.1%; significantly better in 0/5 seeds, worse in 0/5.

