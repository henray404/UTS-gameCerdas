# Progres FP per Pertemuan dan Pembagian Tugas

Materi Pertemuan 9-14 dijadikan daftar progres untuk Hollow House. Setiap progres menyebut konsep dari slide, kondisi di game sekarang, apa yang ditambahkan, dan bukti yang bisa didemokan. Detail teknis tetap di [`eas-adaptive.md`](eas-adaptive.md) (DDA, PCG, AI) dan [`rl-enemy-design.md`](rl-enemy-design.md) (RL).

**Arah baru (extraction):** pemain mengumpulkan loot bernilai (maksimal 4 slot inventory), lalu memilih keluar lewat exit. Keluar dengan nilai loot >= quota level (campaign) atau quota day (endless) berarti menang. Map dibangun dari modul (PCG modular) dan berubah tiap run, dan musuh bisa muncul sepanjang waktu. Konsep lama "target wajib" diganti "loot bernilai dan quota". Rencana lengkap dan konflik dengan rencana lama ada di [`extraction-pcg-implementation.md`](extraction-pcg-implementation.md).

Slide ada di folder `TM-9` sampai `TM-14` di luar repo (tidak di-commit karena ukurannya sekitar 17 MB per file).

## Pembagian peran

| Anggota | Peran | Pertemuan utama | Folder kode yang dipegang |
|---|---|---|---|
| **A** (Fazle) | PCG modular dan level, penempatan loot dan titik spawn | P9, P10 | `Scripts/Adaptive/Pcg/`, `InteriorLayout.cs`, `Editor/*Builder.cs` |
| **B** (Jeremy) | DDA dan player modeling, `RunConfig`, quota, inventory 4 slot, extraction | P11, P12 | `Scripts/Adaptive/Dda/`, `Scripts/Adaptive/Telemetry/`, UI F2 dan layar hasil |
| **C** (Henry) | Enemy AI, ML, dan RL, jadwal spawn musuh | P13, P14 | `GuardBrain.cs`, `Scripts/Adaptive/RL/`, `ml/` |

Setiap anggota memegang folder sendiri supaya tidak saling menimpa. Bagian yang dipakai bersama ditulis sebagai **kontrak** (lihat bagian akhir) dan disepakati di minggu pertama.

## Pertemuan 9: Procedural Content Generation (Anggota A)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 9.1 | Seed dan reproducibility (hal. 16-20) | Seed interior tetap per level | Seed run dan signature struktur modular tampil di panel debug. RNG terpisah per subsistem (layout, loot, encounter). Tes "seed dan config sama → signature sama"; retry menolak signature run sebelumnya | Screenshot 2 seed, tes lolos |
| 9.2 | Procedural spawning dan spawn rule (hal. 44-49) | Kaleng diberikan sebagai jumlah, tidak diletakkan | Penempatan loot bernilai (ID stabil, nilai bulat) dan kandidat titik spawn musuh. `ResourceSpawner`: baterai senter dan pil sanity ditaruh dengan `NavMesh.SamplePosition`, `Physics.CheckSphere`, jarak minimal dari rute patroli, dan jarak antar-item (setelah mekanik resource disepakati B/C) | Gizmo titik spawn dan alasan penolakan |
| 9.3 | Weighted random dan controlled randomness (hal. 12-14) | Roster monster diacak rata | Bobot pemilihan modul ruangan dan loot; bobot monster dikoordinasikan dengan C. Bisa diatur dari inspector | Tabel frekuensi dari 100 seed |
| 9.4 | Generate-and-test (hal. 27-31) | `ValidatePaths` sudah ada | `GeneratedLevel` mencatat jumlah percobaan dan alasan penolakan tiap kandidat | Log validasi di panel F2 |

## Pertemuan 10: PCG untuk Level dan Dungeon (Anggota A)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 10.1 | Hard dan soft constraint (hal. 43-45) | Hanya hard constraint (jalur ada) | Hard: modul tidak overlap, start/exit terjangkau, 4 loot bernilai tertinggi yang terjangkau >= quota. Soft: loot punya tempat sembunyi dalam 5 m, jalur ke exit tidak 100% terlihat patroli | Skor soft constraint per kandidat |
| 10.2 | Repair strategy (hal. 46) | Gagal validasi → coba ulang | Repair dulu: pindahkan loot atau resource, pilih titik spawn lain, kurangi 1 monster (koordinasi C), baru generate ulang | Log "repaired: …" |
| 10.3 | Enemy dan item placement (hal. 48-50) | Rute patroli menjauhi target | Safe zone di pintu masuk/exit (tidak ada spawn di awal), baterai sebelum area gelap, loot bernilai tinggi lebih jauh dari exit atau dekat patroli | Overlay zona aman |
| 10.4 | Level metrics dan difficulty metrics (hal. 51-52) | `DifficultyScore` statis per level | `LevelMetrics`: panjang jalur L (start → loot → exit), coverage patroli C, tempat sembunyi H, jarak patroli-loot T, lalu skor kompleksitas | Tabel metrik 27 layout × 4 rumah (baseline, perlu dikonfirmasi) plus tabel seed modular |
| 10.5 | Constraint-based pipeline (hal. 44) | Belum ada | `AdaptiveLayoutPicker` memilih kandidat valid yang skornya paling dekat dengan D dari DDA, dengan tie-break deterministik | D rendah vs tinggi menghasilkan layout berbeda (bila katalog menghasilkan skor berbeda) |

## Pertemuan 11: Dynamic Difficulty Adjustment (Anggota B)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 11.1 | Static vs dynamic difficulty (hal. 9-11) | Kurva tetap di `CampaignLevels` | `CampaignLevels` (dan quota per level/day di `RunConfig`) jadi baseline, DDA menambah lapisan pengali | Grafik static vs dynamic |
| 11.2 | Performance metrics dan normalisasi (hal. 15-22) | Hanya skor akhir | `PlayerPerformanceTracker`: waktu ÷ waktu acuan, alert, waktu dikejar, hit, kaleng, baterai, retry, nilai loot ÷ quota; semua dinormalisasi 0..1 | Panel metrik live |
| 11.3 | Skill score (hal. 23, 61) | Belum ada | Skill score berbobot sesuai rumus P di `eas-adaptive.md` bagian 3 | Nilai P dan S tiap misi |
| 11.4 | Adjustment step, batas, smoothing, oscillation (hal. 38-44) | Belum ada | `DifficultyDirector`: EMA, langkah ±0.15, hysteresis 0.08, batas 0.1-0.95 | Grafik D stabil dalam 10 misi |
| 11.5 | Parameter adaptation (hal. 29-32) | Belum ada | D mengubah minimal 3 kelompok: angka AI, jumlah atau jadwal spawn monster, resource. D tidak menimpa quota | Diff parameter sebelum → sesudah |
| 11.6 | Rubber banding (hal. 33-35, pptx slide 15) | Belum ada | Penyesuaian di tengah misi: 2 hit dalam 60 dtk → suspicion ×0.85 selama 45 dtk; tidak membangun ulang map | Log event rubber band |
| 11.7 | Visible vs invisible adaptation, transparansi (hal. 36, 47, pptx slide 16 dan 30) | Belum ada | Bagian "Adaptation" di layar hasil, plus opsi mematikan DDA di menu (agency pemain) | Screenshot layar hasil |
| 11.8 | Debug UI DDA (hal. 63-64) | F1 hanya untuk AI | Panel F2: skill, D, parameter aktif, arah adjustment | Rekaman F2 |

## Pertemuan 12: Player Modeling dan Adaptive Game AI (Anggota B, perilaku musuh oleh C)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 12.1 | Event-based telemetry (hal. 10-17) | Belum ada | `TelemetryLog`: event Seen, Chased, Hid, CanThrown, LootTaken, LootDropped, Sprint, Caught, Extracted (nilai dan quota), disimpan sebagai CSV di `persistentDataPath` | Isi CSV 1 misi |
| 12.2 | Play style dan multi-label (hal. 29-38) | Belum ada | Skor gaya khusus stealth: **Ghost** (tidak pernah terlihat), **Hider** (sering sembunyi), **Distractor** (banyak kaleng), **Speedrunner** (waktu cepat), **Risk-taker** (sering lari dan dikejar) | Profil berbeda untuk 3 cara main |
| 12.3 | Profil sementara dan jangka panjang (hal. 40-41) | Belum ada | Profil misi ini plus profil gabungan EMA yang disimpan di PlayerPrefs | Profil setelah 1 vs 5 misi |
| 12.4 | Confidence dan cold start (hal. 42-43) | Belum ada | Confidence naik sesuai jumlah misi; di bawah 3 misi, adaptasi gaya tidak aktif | Panel menampilkan confidence |
| 12.5 | Adaptation policy table (hal. 44-53) | Belum ada | Tabel gaya → adaptasi. Hider: monster lebih sering cek tempat sembunyi. Distractor: monster mulai mengabaikan kaleng berulang di titik sama. Speedrunner: Hunter menjaga jalur keluar. Ghost: patroli lebih sering lewat titik intip | Video 2 gaya berbeda → monster bereaksi berbeda |
| 12.6 | Adaptive enemy AI (hal. 58-60, pptx slide 26) | FSM tanpa adaptasi | Anggota C mengimplementasikan perilaku dari 12.5 di `GuardBrain`, plus Attack/sanity dan kabur dari senter (`eas-adaptive.md` bagian 5). *Catatan: kabur dari senter kemudian diganti; lampu kini hanya petunjuk (monster yang melihat lampu memeriksa sumbernya, tidak lari).* | F1 menampilkan alasan aksi |
| 12.7 | Etika dan privasi telemetri (hal. 79, pptx slide 31) | Belum ada | Telemetri hanya lokal, tanpa data pribadi, ada tombol hapus data | Paragraf di laporan |

## Pertemuan 13: Machine Learning for Games (Anggota C, data dari B)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 13.1 | Supervised learning pipeline (hal. 11-14) | Belum ada | `ml/train_skill_model.py`: logistic regression memprediksi "gagal di misi berikutnya" dari CSV telemetri | AUC cross-validation vs baseline aturan |
| 13.2 | ML dan DDA (hal. 74) | Belum ada | Bobot model diekspor ke JSON, inference di C# (dot product + sigmoid), lalu `S' = .6·EMA + .4·(1 − P(gagal))` | F2 menampilkan P(gagal) |
| 13.3 | Q-learning, state, reward, epsilon-greedy (hal. 18-34) | Belum ada | Tahap A di `rl-enemy-design.md`: Q-learning tabular 48 state × 6 aksi untuk Hunter | Kurva reward dan tabel Q |
| 13.4 | Discretization (hal. 41-42) | Belum ada | Diskretisasi jarak, umur memori, sumber memori | Tabel state di laporan |
| 13.5 | Explainability (hal. 77) | F1 menampilkan state FSM | F1 juga menampilkan Q-value aksi Hunter | Screenshot F1 |
| 13.6 | Data playtest | Belum ada | Bot pencuri (`ThiefBot`) menghasilkan data tambahan; target minimal 150 misi manusia + bot | Jumlah baris dataset |

## Pertemuan 14: RL dengan Unity ML-Agents (Anggota C)

| # | Konsep di slide | Di game sekarang | Progres yang ditambahkan | Bukti demo |
|---|---|---|---|---|
| 14.1 | Setup ML-Agents (hal. 38-40) | Package belum ada | Spike 1 hari: package di Unity 6000.6 dan `mlagents` Python 3.10. Kalau gagal, berhenti di 13.3. Setup trainer: [`ml/README.md`](../ml/README.md) | Catatan hasil spike |
| 14.2 | Observation, action, reward, episode (hal. 14-35) | Belum ada | `HunterAgent` dengan kontrak di `rl-enemy-design.md` bagian 3 | Kode dan tes observasi |
| 14.3 | Parallel training area dan randomization (hal. 49-50) | Belum ada | Scene `HunterTraining` dengan 4-8 rumah dan seed acak | Screenshot scene |
| 14.4 | Curriculum learning (hal. 51) | Belum ada | 4 tahap curriculum bot | Kurva reward per tahap |
| 14.5 | Measuring training progress (hal. 56) | Belum ada | TensorBoard: cumulative reward, episode length | Grafik di laporan |
| 14.6 | Heuristic vs trained policy (hal. 78) | Belum ada | Bandingkan Heuristic (aturan FSM), Q-learning, dan PPO di 200 episode seed baru | Tabel catch rate |
| 14.7 | Integrasi dengan AI klasik (hal. 67) | Belum ada | FSM tetap mode besar, policy hanya memilih tujuan; Hunter hanya muncul saat D ≥ 0.6 | Video Hunter vs monster FSM |

## Urutan kerja

| Minggu | Anggota A (PCG) | Anggota B (DDA dan modeling) | Anggota C (AI, ML, RL) |
|---|---|---|---|
| 1 | 9.1, 9.4, 10.4 metrik layout, kontrak `GeneratedLevel` | Kontrak `RunConfig`, `DifficultyProfile` dan CSV, 11.2, 12.1 | Spike 14.1, `ThiefBot`, kontrak `HunterDecision` |
| 2 | Struktur modular dan NavMesh, 9.2 loot, 10.1-10.3 | 11.3-11.6, 12.2-12.4, inventory 4 slot dan quota | 13.3-13.5 Q-learning, Attack/sanity |
| 3 | 9.3, 10.5 (butuh D dari B) | 11.7-11.8, 12.5 policy table, campaign dan endless | 12.6 perilaku adaptif, 14.2-14.4 training, jadwal spawn musuh |
| 4 | Capture layout untuk laporan | Pengumpulan data playtest, 13.2 integrasi model | 13.1 training model, 14.5-14.7 evaluasi |
| Akhir | Semua: playtest bersama, video demo, laporan | | |

## Kontrak bersama (disepakati minggu 1)

- **`RunConfig`** (pemilik B): mode Campaign atau Endless, nomor level/day, quota, kapasitas 4 slot, rentang ukuran map, aturan loot, parameter dasar ancaman, dan `DifficultyProfile`. Dibaca oleh A (generasi map) dan C (ancaman).
- **`DifficultyProfile`** (pemilik B): nilai D, pengali angka AI, jumlah monster, jumlah resource, flag perilaku (`checksHidingSpots`, `useHunter`, `hunterModel`), dan daftar alasan. Dibaca oleh A (layout dan resource) dan C (perilaku monster).
- **`GeneratedLevel`** (pemilik A): seed run, versi generator, signature struktur, titik start/exit, kandidat loot, hiding, patrol, dan spawn, hasil validasi, jumlah percobaan, alasan penolakan, serta `LevelMetrics`. Dibaca oleh B (loot dan quota) dan C (spawn dan patroli; C mengecek ulang keamanan titik saat spawn).
- **`PlayerProfile`** (pemilik B): skill, confidence, dan skor 5 gaya bermain. Dibaca oleh C.
- **Skema CSV telemetri** (pemilik B): satu baris per misi untuk ML, satu file event per misi untuk analisis. Dibaca oleh C.
- **`LevelMetrics`** (pemilik A): L, C, H, T, skor kompleksitas. Dibaca oleh B untuk panel dan laporan.

## Status

Status mengikuti versi FP. P14 memakai Hunter sebagai padanan latihan RL; proyek praktikum `MoveToTarget` dan scene arena khusus bukan bagian build Hollow House.

- [x] P9: 9.1 · 9.2 · 9.3 · 9.4
  - `521c4cf`: layout modular & endless expedition, `WeightedPicker`, `LevelMetrics`, `ExpeditionRules`, `ModularGridTests` (`101238` assertions) & `AdaptivePcgRulesTests` (`234` assertions).
  - `7ad0cc3`: `ResourceSpawner` + `ResourceSpawnRules` (Gizmos titik spawn, alasan penolakan, jarak aman patroli/exit), pemilihan bobot monster di `GuardEncounter` + loot modular di `ModularExpedition`, serta `LevelMetricsReportBuilder` menghasilkan `Tests/reports/weighted-frequency-100seeds.csv`.
- [x] P10: 10.1 · 10.2 · 10.3 · 10.4 · 10.5
  - `7ad0cc3`: soft constraint hiding/LoS di `ModularLayout`, repair strategy (mengurangi monster saat patrol validation gagal + fallback seed dengan log `"repaired: ..."`), safe zone entrance + resource placement, `LevelMetricsReportBuilder` untuk `Tests/reports/level-metrics-27x4.csv` (108 kombinasi, 95 valid, complexity `0.734..0.930`) dan `Tests/reports/modular-seed-metrics.csv` (20 seed × D 0.15/0.85), serta `AdaptiveLayoutPicker` di `RuntimeNavigation` & `ModularExpedition`. Terverifikasi di `ExpeditionValidation.RunMultiSeedBatch` (`63` checks across 30 seeds, `lowD=0.573 highD=0.725`) dan `ExpeditionValidation.RunPlayModeBatch` (`43` assertions).
- [x] P11: 11.1 · 11.2 · 11.3 · 11.4 · 11.5 · 11.6 · 11.7 · 11.8
  - `37068dd`: kontrak murni `RunConfig`, `DifficultyProfile`, `PlayerPerformance`, `SkillModel`, `DifficultyDirector` di `Scripts/Adaptive/Dda/`.
  - `7ad0cc3`: integrasi Unity lengkap via `AdaptiveDdaController` & `PlayerPerformanceTracker` (`185` DDA assertions di `Tests/DdaRulesTests.cs`), `RubberBandRules` (2 hit dalam 60 dtk -> suspensi 0.85 selama 45 dtk), layar Results **"Adaptation"**, toggle DDA di Main Menu, panel debug **F2** & override **F3**. Terverifikasi end-to-end di `AdaptiveValidation.Run` (`24` assertions: 2 kekalahan menurunkan D `0.50 -> 0.35 -> 0.21`).
- [x] P12: 12.1 · 12.2 · 12.3 · 12.4 · 12.5 · 12.6 · 12.7
  - `7ad0cc3`: `TelemetryCsv`, `PlayerProfile` (`19` assertions di `Tests/TelemetryRulesTests.cs`), `TelemetryLog` (CSV misi + event lokal di `persistentDataPath/Telemetry`, EMA PlayerPrefs, cold start < 3 misi), UI Main Menu **"Data & Privacy"** dengan tombol hapus data lokal (`DeleteAllLocalData()`).
  - `7ad0cc3`: `MonsterTactics` (`18` assertions di `Tests/MonsterTacticsRulesTests.cs`) & `GuardBrain` HFSM (Attack windup + SanityDamage + Retreat, Flee/FlashlightImmune pada `D >= 0.75` (kemudian diganti: lampu sebagai petunjuk, tanpa kabur), Utility AI action selection + deduplikasi peran, adaptasi gaya Hider/Distractor/Ghost), `MonsterSkin` attack surge, `HidingSpot` sanity damage. Etika & privasi (P12.7) didokumentasikan di `LAPORAN-SISTEM-LEVEL.md` dan `README.md`.
- [x] P13: 13.1 · 13.2 · 13.3 · 13.4 · 13.5 · 13.6
  - `13.3` & `13.4`: Q-learning 48 state × 6 aksi & `HunterContract.StateIndex` selesai (`4d79b1c`, `9c7a10c`, `e744ed8`).
  - `13.5`: `AdaptiveDebugUI` & `ExpeditionUI` menampilkan Q-value 6 aksi Hunter dan skor Utility pada debug **F1** (`7ad0cc3`).
  - `13.1`, `13.2`, `13.6`: `TelemetryCollectionRunner` mengumpulkan `160` misi `ThiefBot` (`ml/data/telemetry_missions.csv`, 159 pasangan berurutan, `fail_rate=0.836`), `ml/train_skill_model.py` menghasilkan `Resources/Adaptive/skill_model.json` & `ml/results/skill_model_report.md` (**5-fold CV ROC-AUC `0.5706`** vs baseline aturan **`0.5896`**; dataset mengacak level & skill per misi dan `SkillPredictor.BlendSkill` memadukan `0.6·EMA + 0.4·(1 - P(gagal))`). Terverifikasi termuat di `AdaptiveValidation.Run` (`Pfail=0.919`, `0.948`).
- [x] P14 untuk FP: setup, kontrak agent, pelatihan paralel, kurikulum, pengukuran, evaluasi, dan integrasi.
  - Pelatihan memakai enam proses headless dan layout acak. Kurikulum PPO melewati L1 → L3 → L5 → L6. [Laporan lab v2](../ml/results/v2/summary.md) memuat kurva reward, lama training, hasil held-out, dan batas pembanding; policy belum menunjukkan kenaikan signifikan di atas heuristik sejenis.
  - Dalam permainan normal, Hunter memakai Q-table pada `D >= 0.6` atau saat tekanan rubber-band aktif. `-hunter-ppo-eval` memilih ONNX. Smoke Win64 memuat model `HunterGuard`, mendapat keputusan dari policy, dan selesai setelah dua misi.
