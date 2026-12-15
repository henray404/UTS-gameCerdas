#!/usr/bin/env python3
"""
Supervised ML skill predictor pipeline (P13.1 & P13.2).
Reads telemetry_missions.csv, constructs next-mission failure labels,
compares Logistic Regression 5-fold CV ROC-AUC against the rule-based SkillModel baseline,
and exports standardized weights to Assets/SneakHouse/Resources/Adaptive/skill_model.json.
"""
import argparse
import csv
import json
import math
from pathlib import Path

import numpy as np
from scipy.optimize import minimize

FEATURES = [
    "time_ratio",
    "alerts_norm",
    "detected_norm",
    "chase_norm",
    "hit_norm",
    "loot_norm",
    "cans_used",
    "battery_used",
    "won",
    "difficulty_d",
]


def clamp01(v: float) -> float:
    return max(0.0, min(1.0, v))


def load_rows(csv_paths):
    rows = []
    for path in csv_paths:
        with open(path, newline="", encoding="utf-8") as f:
            reader = csv.DictReader(f)
            for row in reader:
                rows.append(row)
    return rows


def extract_paired_dataset(rows):
    """Pair consecutive missions (i -> i+1) so features at mission i predict fail(i+1)."""
    X_list, y_list, rule_fail_probs = [], [], []
    for i in range(len(rows) - 1):
        cur = rows[i]
        nxt = rows[i + 1]
        if cur.get("profile_id", "local") != nxt.get("profile_id", "local"):
            continue

        time_ratio = min(3.0, float(cur["time_ratio"]))
        alerts = float(cur["alerts"])
        detected = float(cur["times_detected"])
        chase_sec = float(cur["chase_sec"])
        hits = float(cur["hits_taken"])
        max_hits = max(1.0, float(cur["max_hits"]))
        loot_ratio = clamp01(float(cur["loot_ratio"]))
        cans = float(cur["cans_used"])
        battery = clamp01(float(cur["battery_used"]))
        won = float(int(cur["won"]))
        diff_d = clamp01(float(cur["difficulty_d"]))
        skill_p = clamp01(float(cur["skill_p"]))

        alerts_norm = min(alerts, 5.0) / 5.0
        detected_norm = min(detected, 5.0) / 5.0
        chase_norm = min(chase_sec, 60.0) / 60.0
        hit_norm = clamp01(hits / max_hits)
        cans_norm = min(1.0, cans / 4.0)

        X_list.append([
            time_ratio,
            alerts_norm,
            detected_norm,
            chase_norm,
            hit_norm,
            loot_ratio,
            cans_norm,
            battery,
            won,
            diff_d,
        ])
        y_list.append(1 - int(nxt["won"]))
        # Rule-based baseline failure probability proxy = 1 - SkillModel.Score(P)
        rule_fail_probs.append(1.0 - skill_p)

    return (
        np.asarray(X_list, dtype=np.float64),
        np.asarray(y_list, dtype=np.int64),
        np.asarray(rule_fail_probs, dtype=np.float64),
    )


def sigmoid(z):
    z = np.clip(z, -20.0, 20.0)
    return 1.0 / (1.0 + np.exp(-z))


def fit_logistic(X, y, l2=1.0):
    means = X.mean(axis=0)
    scales = X.std(axis=0)
    scales = np.where(scales < 1e-6, 1.0, scales)
    Xs = (X - means) / scales
    n, d = Xs.shape

    def loss_and_grad(params):
        w = params[:d]
        b = params[d]
        z = Xs @ w + b
        p = sigmoid(z)
        eps = 1e-12
        loss = -np.mean(y * np.log(p + eps) + (1 - y) * np.log(1 - p + eps)) + 0.5 * (l2 / n) * np.sum(w * w)
        diff = (p - y) / n
        grad_w = Xs.T @ diff + (l2 / n) * w
        grad_b = np.sum(diff)
        return loss, np.concatenate([grad_w, [grad_b]])

    init = np.zeros(d + 1, dtype=np.float64)
    res = minimize(loss_and_grad, init, jac=True, method="L-BFGS-B")
    w = res.x[:d]
    b = float(res.x[d])
    return w, b, means, scales


def predict_proba(X, w, b, means, scales):
    Xs = (X - means) / scales
    return sigmoid(Xs @ w + b)


def roc_auc_score_binary(y_true, y_score):
    pos = y_score[y_true == 1]
    neg = y_score[y_true == 0]
    if len(pos) == 0 or len(neg) == 0:
        return 0.5
    wins = 0.0
    for p in pos:
        wins += np.sum(p > neg) + 0.5 * np.sum(p == neg)
    return float(wins / (len(pos) * len(neg)))


def stratified_kfold_indices(y, k=5, seed=42):
    rng = np.random.default_rng(seed)
    pos_idx = np.where(y == 1)[0]
    neg_idx = np.where(y == 0)[0]
    rng.shuffle(pos_idx)
    rng.shuffle(neg_idx)
    folds = [[] for _ in range(k)]
    for i, idx in enumerate(pos_idx):
        folds[i % k].append(idx)
    for i, idx in enumerate(neg_idx):
        folds[i % k].append(idx)
    return [np.asarray(f, dtype=np.int64) for f in folds]


def main():
    parser = argparse.ArgumentParser(description="Train logistic regression skill predictor from telemetry CSV.")
    parser.add_argument("--csv", nargs="+", default=["ml/data/telemetry_missions.csv"])
    parser.add_argument("--out", default="Assets/SneakHouse/Resources/Adaptive/skill_model.json")
    parser.add_argument("--report", default="ml/results/skill_model_report.md")
    parser.add_argument("--folds", type=int, default=5)
    parser.add_argument("--l2", type=float, default=2.0)
    args = parser.parse_args()

    rows = load_rows(args.csv)
    X, y, rule_probs = extract_paired_dataset(rows)
    if len(y) < 20:
        raise SystemExit(f"Need at least 20 paired missions, got {len(y)}.")
    if len(np.unique(y)) < 2:
        raise SystemExit("Target failed_next_mission has only one class; collect mixed win/loss data.")

    folds = stratified_kfold_indices(y, k=args.folds)
    oof_ml = np.zeros_like(y, dtype=np.float64)
    fold_aucs = []
    for f_idx, val_idx in enumerate(folds):
        train_idx = np.concatenate([folds[j] for j in range(len(folds)) if j != f_idx])
        w, b, means, scales = fit_logistic(X[train_idx], y[train_idx], l2=args.l2)
        probs = predict_proba(X[val_idx], w, b, means, scales)
        oof_ml[val_idx] = probs
        fold_aucs.append(roc_auc_score_binary(y[val_idx], probs))

    cv_auc = roc_auc_score_binary(y, oof_ml)
    baseline_auc = roc_auc_score_binary(y, rule_probs)

    w_full, b_full, means_full, scales_full = fit_logistic(X, y, l2=args.l2)

    out_path = Path(args.out)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    payload = {
        "version": 1,
        "training_rows": int(len(rows)),
        "paired_samples": int(len(y)),
        "cv_auc": round(float(cv_auc), 6),
        "baseline_auc": round(float(baseline_auc), 6),
        "bias": round(float(b_full), 6),
        "weights": [round(float(v), 6) for v in w_full],
        "means": [round(float(v), 6) for v in means_full],
        "scales": [round(float(v), 6) for v in scales_full],
    }
    out_path.write_text(json.dumps(payload, separators=(",", ":")), encoding="utf-8")

    report_path = Path(args.report)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    pos_rate = float(np.mean(y))
    lines = [
        "# Supervised Skill Model Report (P13.1 & P13.2)",
        "",
        f"- Dataset CSV: `{', '.join(args.csv)}` ({len(rows)} missions, {len(y)} consecutive pairs)",
        f"- Next-mission failure rate: {pos_rate:.3f} ({int(y.sum())} fails / {len(y)} pairs)",
        f"- {args.folds}-Fold Stratified CV ROC-AUC (Logistic Regression): **{cv_auc:.4f}** (mean fold: {np.mean(fold_aucs):.4f})",
        f"- Rule-based baseline (`1 - SkillModel.Score`) ROC-AUC: **{baseline_auc:.4f}**",
        f"- Delta AUC (ML - Baseline): **{cv_auc - baseline_auc:+.4f}**",
        f"- Exported weights: `{args.out}` (bias={b_full:.4f})",
        "",
        "## Standardized Feature Weights",
        "",
        "| Feature | Mean | Scale | Weight |",
        "|---|---:|---:|---:|",
    ]
    for name, m, s, wt in zip(FEATURES, means_full, scales_full, w_full):
        lines.append(f"| `{name}` | {m:.4f} | {s:.4f} | {wt:+.4f} |")
    beats = cv_auc > baseline_auc
    lines += [
        "",
        "## How the game uses this model",
        "",
        "`SkillPredictor.Blend` gives the model its 0.4 share of `S'` only when its CV AUC beats the rule baseline.",
        (f"This model does (**{cv_auc:.4f}** > {baseline_auc:.4f}), so DDA uses `S' = 0.6*EMA + 0.4*(1 - P(fail))`."
         if beats else
         f"This model does not (**{cv_auc:.4f}** <= {baseline_auc:.4f}), so its weight in the difficulty calculation is **0**: "
         "D follows the EMA skill alone, and P(fail) is shown in the F2 panel for display only."),
    ]
    won_i = FEATURES.index("won")
    if w_full[won_i] > 0:
        lines += [
            "",
            f"Note on `won` (weight {w_full[won_i]:+.2f}): winning a mission raises the predicted chance of failing the next one. "
            "That is not a skill effect but a confounder in how the bot data was collected (the next level is drawn at random "
            "and a win does not change the bot's skill), so the weight should not be read causally.",
        ]
    report_path.write_text("\n".join(lines) + "\n", encoding="utf-8")

    print(
        f"SKILL_MODEL_DONE rows={len(rows)} pairs={len(y)} fail_rate={pos_rate:.3f} "
        f"cv_auc={cv_auc:.4f} baseline_auc={baseline_auc:.4f} out={out_path}"
    )


if __name__ == "__main__":
    main()
