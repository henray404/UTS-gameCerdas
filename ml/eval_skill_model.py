#!/usr/bin/env python3
"""Pre-declared re-evaluation of the skill model (see ml/results/rerun-2026-12-15/PROTOCOL.md).

Usage: python3 ml/eval_skill_model.py --csv ml/data/telemetry_missions.csv --out ml/results/rerun-2026-12-15/eval.md
Needs numpy + scipy (same as train_skill_model.py). Does not write any model file.
"""
import argparse
import platform
import sys
from pathlib import Path

import numpy as np
import scipy

sys.path.insert(0, str(Path(__file__).resolve().parent))
from train_skill_model import (  # noqa: E402
    extract_paired_dataset, fit_logistic, load_rows, predict_proba, roc_auc_score_binary, stratified_kfold_indices)


def oof_auc(X, y, seed, l2, k=5):
    folds = stratified_kfold_indices(y, k=k, seed=seed)
    oof = np.zeros(len(y))
    for f, val in enumerate(folds):
        train = np.concatenate([folds[j] for j in range(k) if j != f])
        w, b, m, s = fit_logistic(X[train], y[train], l2=l2)
        oof[val] = predict_proba(X[val], w, b, m, s)
    return roc_auc_score_binary(y, oof)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--csv", default="ml/data/telemetry_missions.csv")
    ap.add_argument("--out", default="ml/results/rerun-2026-12-15/eval.md")
    ap.add_argument("--l2", type=float, default=2.0)
    ap.add_argument("--seeds", type=int, default=20)
    ap.add_argument("--holdout", type=float, default=0.3)
    ap.add_argument("--boot", type=int, default=2000)
    args = ap.parse_args()

    rows = load_rows([args.csv])
    X, y, rule = extract_paired_dataset(rows)
    n = len(y)
    rule_auc = roc_auc_score_binary(y, rule)

    # A. repeated CV
    cv = np.array([oof_auc(X, y, seed, args.l2) for seed in range(args.seeds)])

    # B. temporal hold-out
    cut = int(round(n * (1 - args.holdout)))
    tr, te = np.arange(cut), np.arange(cut, n)
    w, b, m, s = fit_logistic(X[tr], y[tr], l2=args.l2)
    p_te = predict_proba(X[te], w, b, m, s)
    auc_m = roc_auc_score_binary(y[te], p_te)
    auc_r = roc_auc_score_binary(y[te], rule[te])
    rng = np.random.default_rng(0)
    diffs = []
    for _ in range(args.boot):
        idx = rng.integers(0, len(te), len(te))
        yy = y[te][idx]
        if yy.min() == yy.max():
            continue
        diffs.append(roc_auc_score_binary(yy, p_te[idx]) - roc_auc_score_binary(yy, rule[te][idx]))
    diffs = np.array(diffs)
    lo, hi = np.percentile(diffs, [2.5, 97.5])

    # C. next level alone (context)
    next_level = np.array([float(rows[i + 1]["level_or_day"]) for i in range(len(rows) - 1)
                           if rows[i].get("profile_id", "local") == rows[i + 1].get("profile_id", "local")])
    level_auc = roc_auc_score_binary(y, next_level)

    gate_a = cv.mean() > rule_auc
    gate_b = lo > 0
    lines = [
        "# Skill model re-evaluation (pre-declared protocol: PROTOCOL.md)",
        "",
        f"- Command: `python3 ml/eval_skill_model.py --csv {args.csv} --out {args.out}`",
        f"- Versions: Python {platform.python_version()}, numpy {np.__version__}, scipy {scipy.__version__}",
        f"- Data: {len(rows)} missions, {n} pairs, next-mission fail rate {y.mean():.3f} (all Campaign, ThiefBot)",
        f"- Rule baseline AUC (1 - skill_p), all pairs: **{rule_auc:.4f}**",
        "",
        "## A. Repeated stratified 5-fold CV (fold seeds 0..%d)" % (args.seeds - 1),
        "",
        f"- Model OOF AUC: mean **{cv.mean():.4f}**, sd {cv.std(ddof=1):.4f}, min {cv.min():.4f}, max {cv.max():.4f}",
        f"- Seeds where the model beats the rule ({rule_auc:.4f}): {int((cv > rule_auc).sum())}/{args.seeds}",
        f"- Seed 42 (shipped report) for reference: {oof_auc(X, y, 42, args.l2):.4f}",
        "",
        "## B. Temporal hold-out (train pairs 0..%d, test pairs %d..%d)" % (cut - 1, cut, n - 1),
        "",
        f"- Test fail rate {y[te].mean():.3f} ({int(y[te].sum())}/{len(te)})",
        f"- Model AUC **{auc_m:.4f}**, rule AUC **{auc_r:.4f}**, difference {auc_m - auc_r:+.4f}",
        f"- Paired bootstrap ({len(diffs)} valid resamples, seed 0): 95 % CI of the difference [{lo:+.4f}, {hi:+.4f}]",
        "",
        "## C. Context: next mission's level number alone",
        "",
        f"- AUC {level_auc:.4f}. The label is driven mostly by which level the bot draws next, which no per-run skill",
        "  feature can know. This is why neither the model nor the rule predicts next-mission failure well here.",
        "",
        "## Decision (rule from PROTOCOL.md)",
        "",
        f"- A (mean CV > rule): {'yes' if gate_a else 'no'}; B (hold-out CI above 0): {'yes' if gate_b else 'no'}.",
        ("- **Model may be blended.**" if gate_a and gate_b else
         "- **Model weight stays 0** (`SkillPredictor.BeatsBaseline` false for the shipped JSON). P(fail) stays display-only in F2."),
    ]
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))


if __name__ == "__main__":
    main()
