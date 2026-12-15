# Supervised Skill Model Report (P13.1 & P13.2)

- Dataset CSV: `UTS-gameCerdas/ml/data/telemetry_missions.csv` (160 missions, 159 consecutive pairs)
- Next-mission failure rate: 0.836 (133 fails / 159 pairs)
- 5-Fold Stratified CV ROC-AUC (Logistic Regression): **0.5706** (mean fold: 0.5927)
- Rule-based baseline (`1 - SkillModel.Score`) ROC-AUC: **0.5896**
- Delta AUC (ML - Baseline): **-0.0191**
- Exported weights: `UTS-gameCerdas/Assets/SneakHouse/Resources/Adaptive/skill_model.json` (bias=1.7938)

## Standardized Feature Weights

| Feature | Mean | Scale | Weight |
|---|---:|---:|---:|
| `time_ratio` | 0.1163 | 0.0943 | +0.3767 |
| `alerts_norm` | 0.4289 | 0.3766 | +0.3154 |
| `detected_norm` | 0.3736 | 0.3305 | -0.2464 |
| `chase_norm` | 0.0532 | 0.0598 | +0.0067 |
| `hit_norm` | 0.8208 | 0.3251 | -0.0883 |
| `loot_norm` | 0.2704 | 0.3765 | -0.8186 |
| `cans_used` | 0.3270 | 0.3045 | +0.1635 |
| `battery_used` | 0.1731 | 0.0977 | -0.0011 |
| `won` | 0.1635 | 0.3698 | +0.4008 |
| `difficulty_d` | 0.5297 | 0.1087 | -0.3461 |

## How the game uses this model

`SkillPredictor.Blend` gives the model its 0.4 share of `S'` only when its CV AUC beats the rule baseline.
This model does not (**0.5706** <= 0.5896), so its weight in the difficulty calculation is **0**: D follows the EMA skill alone, and P(fail) is shown in the F2 panel for display only.

Note on `won` (weight +0.40): winning a mission raises the predicted chance of failing the next one. That is not a skill effect but a confounder in how the bot data was collected (the next level is drawn at random and a win does not change the bot's skill), so the weight should not be read causally.
