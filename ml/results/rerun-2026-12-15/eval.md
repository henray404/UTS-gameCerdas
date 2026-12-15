# Skill model re-evaluation (pre-declared protocol: PROTOCOL.md)

- Command: `python3 ml/eval_skill_model.py --csv ml/data/telemetry_missions.csv --out ml/results/rerun-2026-12-15/eval.md`
- Versions: Python 3.14.10, numpy 2.5.5, scipy 1.18.1
- Data: 160 missions, 159 pairs, next-mission fail rate 0.836 (all Campaign, ThiefBot)
- Rule baseline AUC (1 - skill_p), all pairs: **0.5896**

## A. Repeated stratified 5-fold CV (fold seeds 0..19)

- Model OOF AUC: mean **0.5884**, sd 0.0270, min 0.5309, max 0.6348
- Seeds where the model beats the rule (0.5896): 10/20
- Seed 42 (shipped report) for reference: 0.5706

## B. Temporal hold-out (train pairs 0..110, test pairs 111..158)

- Test fail rate 0.729 (35/48)
- Model AUC **0.5934**, rule AUC **0.4813**, difference +0.1121
- Paired bootstrap (2000 valid resamples, seed 0): 95 % CI of the difference [-0.0746, +0.2802]

## C. Context: next mission's level number alone

- AUC 0.9453. The label is driven mostly by which level the bot draws next, which no per-run skill
  feature can know. This is why neither the model nor the rule predicts next-mission failure well here.

## Decision (rule from PROTOCOL.md)

- A (mean CV > rule): no; B (hold-out CI above 0): no.
- **Model weight stays 0** (`SkillPredictor.BeatsBaseline` false for the shipped JSON). P(fail) stays display-only in F2.
