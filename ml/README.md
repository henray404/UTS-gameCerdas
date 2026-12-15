# ML dan RL: setup trainer

Desain agent ada di [`../plans/rl-enemy-design.md`](../plans/rl-enemy-design.md).

## Versi

| Komponen | Versi | Catatan |
|---|---|---|
| Unity package `com.unity.ml-agents` | 4.2.0 | Minimal Unity 6000.0, memakai `com.unity.ai.inference` 2.6.1 |
| Python trainer `mlagents` | 1.1.0 | Butuh Python 3.10.1–3.10.12 |
| Python | 3.10.12 | Dipasang lewat `uv` |

## Pasang trainer (macOS dan Linux)

```bash
uv venv --python 3.10.12 ml/.venv
uv pip install --python ml/.venv/bin/python --build-constraints ml/build-constraints.txt -r ml/requirements.txt
ml/.venv/bin/mlagents-learn --help
```

Dua jebakan yang sudah ditangani oleh file di folder ini:

- `mlagents` 1.1.0 mematok `grpcio==1.48.2`, yang tidak punya wheel untuk Mac Apple Silicon. Wheel itu di-build dari source dan butuh `setuptools` lama. Batasan build-nya ada di `build-constraints.txt`. Build pertama di Mac makan waktu beberapa menit. Di Linux x86 (lab `dnp`) wheel-nya sudah tersedia.
- `mlagents-learn` masih meng-import `pkg_resources`, yang sudah dihapus dari setuptools 81, jadi `requirements.txt` mematok `setuptools<70`.

`ml/.venv/` dan `ml/results/` tidak ikut di-commit.

## Tahap A: Q-learning (tanpa Python)

Hunter dan bot hanya aktif lewat flag command line. Tanpa flag, game berjalan seperti biasa.

| Flag | Efek |
|---|---|
| `-thiefbot` | `ThiefBot` mengendalikan pemain (di game juga bisa dinyalakan atau dimatikan dengan F6) |
| `-hunter` | `guards[0]` menjadi Hunter dan memakai tabel Q yang sudah dilatih |
| `-hunter-train` | Hunter belajar melawan `ThiefBot` di level 1; misi diulang otomatis dengan kecepatan 4×, skor dan progres tidak disimpan |
| `-hunter-eval` | Seperti training, tapi Hunter memakai tabel dari Resources secara greedy tanpa belajar |
| `-hunter-baseline` | Loop misi yang sama dengan monster FSM biasa, sebagai pembanding |
| `-hunter-ppo-train` | Hunter dikendalikan policy ML-Agents (`HunterAgent`) yang dilatih `mlagents-learn ml/hunter_ppo.yaml` |
| `-hunter-ppo-eval` | Policy dari `Resources/Adaptive/HunterGuard.onnx` tanpa trainer (kalau file belum ada: heuristik GoLastKnown) |
| `-hunter-episodes N` | Berhenti setelah N episode (untuk training Q: setelah tabel berisi N episode). Player build keluar sendiri |
| `-hunter-level 1..6` atau `random` | Level tiap misi (default 1). Mode loop membuka semua level tanpa menyimpan progres |
| `-hunter-table <path>` | Lokasi tabel Q untuk dibaca dan ditulis, menggantikan `persistentDataPath` dan Resources |
| `-hunter-solo` | Mode loop saja: hanya `guards[0]` (Hunter) yang aktif, monster lain dinonaktifkan |
| `-thiefbot-skill 0..1` | Keahlian bot; bobot tiap episode diacak ±0,15 di sekitar nilai ini. Makin tinggi: makin sering mengendap, bersembunyi, melempar kaleng, menunggu monster yang menghalangi rute, dan memilih target yang menjauhi monster terakhir yang terlihat/terdengar. Tanpa flag: perilaku lama |
| `-hunter-seed-offset K` | Mode loop saja: seed layout = `LayoutSeed + K` (K ≥ 0) untuk interior, rumah, dan NavMesh. Beat patroli yang gagal validasi jatuh ke rute bawaan |
| `-hunter-seed random` | Seperti di atas, K diacak 0–999 tiap misi (mengalahkan `-hunter-seed-offset`) |
| `-hunter-eps-decay N` | Epsilon Q-learning turun ke 0,05 dalam N episode (default 150) |

Baris `HUNTER` juga diakhiri `seed=<seed> solo=<True|False> skill=<x.xx> exitTime=<detik>`. `skill=-1.00` artinya tanpa `-thiefbot-skill`, dan `exitTime` adalah lama `guards[0]` berada < 4 m dari pintu keluar.

Mode training dan evaluasi membatasi misi 180 detik (dicatat `timeout=True`).

Training dari editor, di **salinan proyek** (jangan di folder repo yang sedang terbuka di Unity):

```bash
Unity -batchmode -nographics -projectPath <salinan> \
  -executeMethod SneakHouseEditor.HunterTrainingRunner.Run -hunter-train -hunter-episodes 200 -logFile train.log
grep HUNTER train.log
```

Ringkasan per 20 episode (tingkat tangkap, tingkat lolos bot, distribusi aksi) dan aksi greedy per state:

```bash
python3 ml/hunter_log_summary.py train.log "<persistentDataPath>/hunter_qtable.json" --csv ml/results/hunter.csv
```

Membandingkan evaluasi dengan baseline (interval kepercayaan Wilson 95% dan uji dua proporsi):

```bash
python3 ml/hunter_log_summary.py eval.log --against baseline.log
```

Setiap misi menulis satu baris `HUNTER episode=... won=... hunterCaught=... actions=[...]`, dan tabel disimpan ke `persistentDataPath/hunter_qtable.json` setelah setiap misi, jadi training bisa dilanjutkan. Untuk dipakai di game, salin file itu ke `Assets/SneakHouse/Resources/Adaptive/hunter_qtable.json`.

## Lab: satu pintu untuk Tugas 1–6

`ml/lab/hh.sh` menjalankan seluruh pipeline lab (setup, smoke test, Q-learning, PPO, evaluasi, laporan) di tmux `hh-*`, dengan batas core dan pemilihan GPU paling kosong. Script ini sudah diuji end-to-end dengan build tiruan. File terkait:

| File | Isi |
|---|---|
| `ml/lab/hh.sh` | Runner lab; `hh.sh` tanpa argumen menampilkan cara pakai |
| `ml/hunter_ppo.yaml` | Config PPO (rencana lab bagian 8), sudah divalidasi dengan parser ML-Agents 1.1.0 |
| `ml/ppo_watch.py` | Reward, panjang episode, lesson, distribusi aksi, verdict "reward naik di 30k step" |
| `ml/make_summary.py` | Menulis `ml/results/summary.md` + CSV: catch rate, CI Wilson, p (dan Holm), distribusi aksi, state Q |
| `ml/rl-expansion.md` | Rencana perluasan RL (Tahap C) dan gerbang robustness terhadap perubahan map |
| `ml/hunter_ppo_solo.yaml` | Config PPO build v2 (curriculum L1→L3→L5→L6, threshold 0,3 / 500 episode, 200k step) |

Pengaturan runner lewat env (semua opsional): `HH_GAME_ARGS` (default `-job-worker-count 0`), `HH_Q_ARGS`, `HH_PPO_ARGS`, `HH_PPO_YAML`, `HH_RUN_ID`, `HH_EVAL_OFFSETS` (layout held-out, misi dibagi rata), `HH_PPO_EVAL` (`auto`/`python`/`build`/`none`), `HH_REPORT_DIR`. Setelan eksperimen v2 lengkap ada di `ml/results/v2/analysis_v2.md`.

## Tahap B: training PPO

Rencana lengkap training di PC lab, termasuk prompt untuk agent di sana: [`../plans/rl-training-lab.md`](../plans/rl-training-lab.md).

Training panjang dijalankan di lab `dnp` lewat `gpurun` dengan build Linux headless, bukan di laptop. Untuk percobaan singkat dari editor, jalankan `mlagents-learn <config>.yaml --run-id <nama>` lalu tekan Play di Unity.

## Verifikasi ulang 2026-12 (CPU saja, seed tetap)

Semua perintah ini jalan tanpa Unity dan tanpa GPU. Hasilnya berkas kecil di `ml/results/`.

| Apa | Perintah | Hasil |
|---|---|---|
| Reproduksi skill model | `python3 ml/train_skill_model.py --csv ml/data/telemetry_missions.csv --out <tmp>.json` (seed default 42) | `skill_model.json` identik dengan yang dikirim: CV AUC .5706 vs aturan .5896 |
| Evaluasi pra-deklarasi | `python3 ml/eval_skill_model.py --csv ml/data/telemetry_missions.csv --out ml/results/rerun-2026-12-15/eval.md` (protokol: `ml/results/rerun-2026-12-15/PROTOCOL.md`) | CV berulang 20 seed: .5884 ± .027 (menang 10/20). Hold-out temporal: +.112, CI95 [−.075, +.280]. **Bobot ML tetap 0.** `ml/results/rerun-2026-12-15/eval.md` |
| Simulasi DDA | `ml/sim/run-dda-sim.sh [out] [seeds] [runs]` (default 500 × 40) | `ml/results/sim/dda_sim_summary.md` + trace CSV, byte-identik bila diulang |
| Simulasi lapisan keputusan Hunter | `ml/sim/run-hunter-sim.sh [out] [train-seeds] [episodes] [held-out] [per-house]` (default 5 3000 200 5) | `ml/results/sim/hunter_sim_summary.md`. Q-learning tidak signifikan lebih baik dari GoLastKnown (Bonferroni). Q-table lama −9.4 poin vs thief terampil |

Versi: Python 3.14.10, NumPy 2.5.5, SciPy 1.18.1 (tanpa scikit-learn), Mono 6.13.0. Kedua skrip `ml/sim` butuh `mono` + `mcs` (`MONO_BIN_DIR` seperti `Tests/run-campaign-rules.sh`).

Batas yang belum diuji: simulasi Hunter memakai graf ruangan (1 tik = 1 dtk), bukan NavMesh. Pembanding "FSM" di sana adalah baseline kasar, bukan Utility AI `MonsterTactics`. Biaya inference PPO di WebGL (`HunterGuard.onnx` 98 KB, `com.unity.ai.inference`) **belum diukur**; inference hanya dimuat lewat flag CLI, jadi build WebGL normal tidak menjalankannya.

## Supervised Skill Prediction (P13.1 & P13.2, non-RL)

Model prediksi kegagalan misi berikutnya (`SkillPredictor`) menggunakan logistic regression (NumPy + SciPy L-BFGS-B) atas pasangan misi berurutan dari `ml/data/telemetry_missions.csv`:

Before collecting telemetry, prepare the disposable project and player identity described in [Tests/README.md](../Tests/README.md#unity-integration). Do not run collection against your normal game profile.

```bash
# Kumpulkan 160 misi ThiefBot secara batch (di salinan /tmp terisolasi):
Unity -batchmode -nographics -projectPath /tmp/sneakhouse-level-validation \
  -executeMethod SneakHouse.EditorTools.TelemetryCollectionRunner.Run \
  -thiefbot -telemetry-collect -telemetry-no-events -telemetry-episodes 160 \
  -telemetry-out ml/data

# Latih model & ekspor ke Unity Resources:
python3 ml/train_skill_model.py \
  --csv ml/data/telemetry_missions.csv \
  --out Assets/SneakHouse/Resources/Adaptive/skill_model.json \
  --report ml/results/skill_model_report.md
```

Hasil run 160 misi `ThiefBot` (`159` pasangan berurutan, `fail_rate=0.836`): **5-Fold Stratified CV ROC-AUC = `0.5706`** dibanding rule baseline (`1 - SkillModel.Score`) **`0.5896`** (`ml/results/skill_model_report.md`). Karena setiap episode mengacak level (`1..6`) dan skill bot, inference C# memakai blending `0.6·EMA + 0.4·(1 - P(gagal))` (`SkillPredictor.BlendSkill`). Karena model kalah dari aturan, bobot blending di runtime = 0 (`SkillPredictor.BlendWeight`), jadi P(gagal) hanya tampil di F2.
