# Skill model re-check: protocol (written before running the evaluation)

Date: 2026-12-15. Area: DDA/ML. CPU only. No new data was collected; no Unity run.

## Data
`ml/data/telemetry_missions.csv`: 160 ThiefBot missions, all **Campaign** (levels 1-6, random level and bot skill per
mission), 159 consecutive pairs. Label: failure of the *next* mission. No Endless rows exist, so no result here says
anything about Endless players.

## Step 1: reproduction
Re-run `ml/train_skill_model.py` with its defaults (5-fold stratified, fold seed 42, L2 = 2.0) and compare the exported
JSON with the shipped `Assets/SneakHouse/Resources/Adaptive/skill_model.json` byte-for-byte after JSON normalisation.

## Step 2: pre-declared evaluation (`ml/eval_skill_model.py`)
- Model: the shipped logistic regression (same 10 features, L2 = 2.0). Rule: `1 - skill_p` (SkillModel.Score).
- A. Repeated stratified 5-fold CV, fold seeds 0..19: pooled out-of-fold AUC per seed; report mean, sd, min, max and how
  many seeds beat the rule.
- B. Temporal hold-out: pairs 0..110 (first 70 %) train, pairs 111..158 (last 30 %) test, evaluated once.
  Paired bootstrap (2000 resamples, seed 0) of AUC(model) - AUC(rule) on the test pairs, 95 % percentile CI.
- C. Context check (not a candidate model): AUC of the *next* mission's level number alone, to show how much of the
  label is the randomly drawn next level rather than skill.
- Decision rule: the model may receive its 0.4 blend weight only if (A) mean CV AUC > rule AUC **and** (B) the
  hold-out CI of the difference lies above 0. Otherwise the weight stays 0 (current `BeatsBaseline` gate).
