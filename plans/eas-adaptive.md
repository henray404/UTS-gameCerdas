# Plan Upgrade EAS: Hollow House Adaptive

Acuan tugas: `../context.md` (Project EAS — Adaptive Game AI: PCG + DDA + Game AI, ML/RL opsional).

## 0. Status implementasi EAS (`fp_eas`)

| Syarat | Kondisi awal (pre-`fp_eas`) | Status sekarang |
|---|---|---|
| PCG + validasi | 4 bentuk rumah, 3 variasi tiap ruangan (27 kombinasi), seed statis per level. | **Selesai:** Endless Expedition modular + Campaign adaptive pool (`AdaptiveLayoutPicker`), `ResourceSpawner` + baterai/pil sanity, repair strategy, metrik CSV 27×4 & modular (`Tests/reports/*.csv`). |
| DDA | Kurva tetap `CampaignLevels`, tanpa DDA. | **Selesai:** `AdaptiveDdaController`, `PlayerPerformanceTracker`, `SkillModel`, `DifficultyDirector`, `RubberBandRules`, UI Adaptation, F2/F3 debug, toggle Main Menu. |
| Game AI | FSM 5 state tanpa Attack/Flee/Utility AI. | **Selesai:** HFSM + `Attack` (telegraph + sanity + retreat) + lampu sebagai petunjuk (monster yang melihat lampu menyelidiki *lead* perkiraan; tidak ada kabur dari cahaya), `MonsterTactics` Utility AI, adaptasi 5 label gaya, F1 Utility & Q-value. Hunter RL tidak aktif di produksi (hanya lewat flag CLI `-hunter`, lihat bagian 3b). |
| ML/RL | Belum ada. | **Selesai (ML supervised + Q/PPO integrasi):** `ml/train_skill_model.py` (NumPy/SciPy) melatih `Resources/Adaptive/skill_model.json` pada 160 misi `ThiefBot` (`ml/results/skill_model_report.md`, CV AUC `0.5706` vs rule `0.5896`, sehingga bobotnya di D = 0). Hunter RL hanya aktif lewat flag CLI `-hunter*` (**eksperimen lab**, `HunterDecision.ProductionHunter = false`): belum mengalahkan heuristik GoLastKnown, termasuk di simulasi ulang 2026-12 (lihat bagian 7). Pusat demo pengambilan keputusan adalah Utility AI di F1. |

Prioritas utama DDA sebagai penggerak PCG dan AI kini aktif pada mode Campaign maupun Endless Expedition.

## 1. Alur target

```
Main misi → PlayerPerformance (telemetri) → SkillModel (aturan + ML opsional)
→ DifficultyDirector (D 0..1, dengan hysteresis)
→ DifficultyProfile → [PCG: layout, monster, resource] + [AI: angka + perilaku]
→ misi berikutnya / retry / penyesuaian di tengah misi
```

## 2. Arsitektur file baru

Lokasi: `Assets/SneakHouse/Scripts/Adaptive/`

| File | Isi | Bisa dites dengan mono? |
|---|---|---|
| `PlayerPerformance.cs` | Mencatat per misi: menang/kalah, waktu ÷ waktu acuan, jumlah alert, berapa kali ketahuan, detik dikejar, hit yang diterima (sanity), kaleng dipakai, baterai terpakai, jumlah sembunyi, jumlah retry, progres target. | Ya (inti datanya) |
| `SkillModel.cs` | Skor performa P (0..1), lalu skill S dihaluskan dengan EMA. Disimpan di PlayerPrefs `SneakHouse.Skill.v1`. | Ya |
| `DifficultyDirector.cs` | S → D, dengan batas perubahan dan hysteresis. Juga penyesuaian kecil di tengah misi. | Ya |
| `DifficultyProfile.cs` | Semua parameter hasil keputusan DDA, ditambah daftar alasannya untuk ditampilkan. | Ya |
| `AdaptiveLayoutPicker.cs` | Menilai semua kandidat layout dan memilih yang paling dekat dengan D. | Bagian penilaiannya ya |
| `ResourceSpawner.cs` | Menaruh baterai, pil sanity, dan kaleng secara procedural dengan aturan. | Bagian aturannya ya |
| `MonsterTactics.cs` | Pemilihan aksi monster dengan Utility AI dan pembagian peran (pengejar / pencegat). | Bagian penilaiannya ya |
| `TelemetryLog.cs` | Menulis CSV per misi ke `persistentDataPath`, untuk dataset ML dan grafik laporan. | — |
| `Tests/AdaptiveRulesTests.cs` | Tes logika murni, ikut dijalankan oleh `run-campaign-rules.sh`. | — |

Aturan penting: `CampaignLevels` tetap jadi **baseline**. DDA hanya menambah lapisan pengali di atasnya, jadi 426 tes yang ada tidak perlu diubah.

## 3. Rancangan DDA

**Skor performa per misi:**

```
P = .35·won + .20·(1 − clamp(timeRatio − .5, 0, 1))
  + .20·(1 − min(alerts, 5)/5) + .15·(1 − hits/maxHits) + .10·(1 − min(chaseSec, 60)/60)
Kalah: tambah .30 × (target terkumpul / target wajib), supaya progres tetap dihargai.
Mati (tertangkap): suku waktu = 0. Mati cepat bukan tanda skill.
```

Tanpa aturan "mati: suku waktu = 0", pemain yang tertangkap di menit pertama mendapat P ≈ 0.40, lebih tinggi dari pemain yang bertahan lama lalu tertangkap (≈ 0.36). Kekalahan dinilai hampir netral (0.5), sehingga D nyaris tidak bergerak setelah dua kali kalah.

**Skill dan difficulty:**

- `S ← S + 0.35·(P − S)`, nilai awal 0.5.
- `D = clamp(S, .1, .95)`. Perubahan maksimal +0.10 / −0.15 per misi (turun lebih cepat daripada naik). D hanya berubah kalau |ΔD| > 0.08, supaya tidak naik-turun terus (kecuali target sudah di batas .1/.95).
- Aturan tambahan sejak overhaul Expedition ada di bagian 3b (kunci arah, streak kalah, bobot bukti, kredit Day).

**Penyesuaian di tengah misi:**

- Pemain kena 2 hit dalam 60 detik → suspicion rate ×0.85 selama 45 detik, dan monster lebih lambat menyadari lampu (`LampNoticeMul` ×0.75).
- ~~Pemain tidak terdeteksi lebih dari 90 detik dan target sudah lebih dari 50% → satu monster berubah peran jadi "Hunter" yang berjaga dekat pintu keluar.~~ **Dimatikan** (`PlayerPerformanceTracker.MidRunPressureEnabled = false`): mengubah musuh di tengah misi di depan pemain melanggar aturan DDA overhaul. Hanya relief (sesudah 2 hit) yang tetap aktif.

**Pemetaan D ke parameter (dikalikan ke baseline level):**

| Kelompok | Parameter | D rendah | D tinggi |
|---|---|---|---|
| PCG musuh | Jumlah monster | baseline −1 | baseline +1 (maks 4, divalidasi) |
| PCG musuh | Frekuensi patroli lewat dekat target | jarang | sering |
| PCG layout | Skor layout yang dipilih | sederhana | kompleks |
| PCG resource | Kaleng / baterai / pil sanity | +2 / +2 / +2 | −1 / 0 / 0 |
| PCG resource | Jarak resource dari rute patroli | ≥ 5 m (aman) | ≥ 2 m (berisiko) |
| Lingkungan | Lampu rumah yang masih menyala, kepadatan kabut | lebih terang | lebih gelap |
| AI angka | Jarak pandang, FOV, suspicion rate, hearing | ×0.8 | ×1.2–1.35 |
| AI angka | Lama mencari, radius laporan | ×0.7 | ×1.4–1.5 |
| AI angka | Jeda antar serangan, damage sanity | 4 s, 25 | 1.5 s, 40 |
| AI angka | Kecepatan menyadari lampu (`LampNoticeMul`) | ×0.85 | ×1.15 |
| **AI perilaku** | Memeriksa tempat sembunyi | hanya kalau melihat pemain masuk | juga memeriksa tempat sembunyi terdekat saat mencari |
| **AI perilaku** | Taktik bersama | semua menuju posisi terakhir pemain | peran pengejar + pencegat (satu monster menghadang jalur keluar) |
| **AI perilaku** | Penyergapan | tidak ada | menunggu di dekat target yang belum diambil |

Baris perilaku inilah yang menjawab poin "adaptasi tidak hanya mengubah angka statistik".

## 3b. DDA v2 untuk Endless Expedition (overhaul 2026-12)

Masalah yang ditemukan di audit (`evidence/dda/AUDIT.md`): D awal .50 langsung menaikkan rute Day 1 dari .22 ke .50, waktu acuan Endless tetap 240 dtk, keluar hidup di bawah kuota dicatat sebagai mati, kekalahan bisa *menaikkan* D (P .73 → D .58), kalah pertama tidak terlihat, dan walk-out cepat tidak pernah meringankan. Semua aturan di bawah dikunci tes `Tests/DdaPolicyTests.cs`.

**Pipeline per run** (`DdaPolicy.Step` di `SkillModel.cs`, fungsi murni; `AdaptiveDdaController.RecordMissionEnd` hanya memanggilnya dan menyimpan hasil):

1. **Outcome** (`PlayerPerformance.Outcome`, enum `DdaOutcome`; nilai 0..3 sama dengan `RunOutcome` di `ExpeditionLoop`): `Extracted` (keluar, kuota dan objektif terpenuhi → Day+1), `Retreated` (keluar hidup di bawah kuota → hari yang sama), `Caught` / `NerveLost` (mati → Day 1), `Abandoned` (keluar lewat menu jeda di tengah run → Day 1).
2. **Skor** `P = SkillModel.Score` (rumus bagian 3) + **kredit Day** `+.05·(min(day,6)−1)` khusus Endless: mati di Day 5 lebih berat daripada mati di Day 1, jadi progres hari dipisahkan dari skill.
3. **Bobot bukti** `e` (`alpha = .35·e`): mati dan ekstraksi = 1. **Retreat** lebih ringan dari mati: .25 kalau cepat tanpa kontak, .5 setelah kontak atau 60 dtk, maksimal .5, dan **tidak pernah** dihitung ke streak (walk-out tidak bisa membeli comeback kit). **Abandon**: hanya dari waktu di dalam (kontak terlalu murah untuk dipalsukan), .25 minimal, penuh setelah 120 dtk; dihitung ke streak kalau `e ≥ .5` (≥ 60 dtk di dalam).
4. **EMA + kunci arah:** kalah tidak pernah menaikkan skill/D, menang tidak pernah menurunkannya.
5. **Streak:** kalah terhitung ke-2 berturut-turut → D turun minimal .08 (`StreakEase`), maksimal .15. Menang mereset streak.
6. **Director** (`DifficultyDirector.Decide`): hysteresis .08, langkah +.10/−.15, alasan singkat ("Easier: 2 losses in a row (D 0.50->0.42)").
7. **Pemetaan ke run berikutnya** (`EndlessDifficulty`): D = .50 berarti *kurva hari yang dirancang* (`ExpeditionRules.Difficulty(day)`), D menggeser kurva itu: `LayoutTarget = curve + .5·(D − .5)` (clamp .05..95). Lever lain: jarak spawn minimal `8·(1 + .4·(.5 − D))` m (≥ 6.5), baterai/pil/kaleng cadangan, waktu cari monster, jumlah monster (± dari baseline hari, dibatasi roster). **Comeback kit:** selama streak kalah ≥ 2, +1 baterai, +1 pil, +1 kaleng sampai menang lagi. Musuh tidak pernah diubah di depan pemain.
8. **Penjelasan** (`DdaExplain.Build` → `DdaExplanation`): input → skor → skill/D sebelum-sesudah → alasan → parameter run berikutnya. Dipakai layar Results (`ToResultsText`) dan F2 (`AdaptiveDebugUI.DdaStatusText`, termasuk pratinjau "If you walked out now").

Data rusak (NaN/Inf di PlayerPrefs) disanitasi ke .5. Streak disimpan di key baru `SneakHouse.DdaLossStreak.v1` (key lama tidak diganti). DDA off / override F3 tetap mencatat input tetapi tidak mengubah D (`DdaRule.Disabled` / `DebugFixed`).

**Simulasi pemain** (`Tests/DdaPlayerSim.cs`, `ml/sim/run-dda-sim.sh`, 500 seed × 40 run, seed sama untuk Off/Old/New; hasil `ml/results/sim/dda_sim_summary.md`). Loop hari mengikuti `ExpeditionLoop` (ekstraksi Day+1, retreat hari yang sama, mati/abandon Day 1, marks hanya dari ekstraksi) untuk semua kondisi. Model hasil run adalah model mainan (sigmoid skill − tantangan), jadi angka ini menguji *aturan*, bukan rasa game:

| Pemain | Ukuran | Off | Lama (ec4240b) | Baru |
|---|---|---:|---:|---:|
| novice (.25) | win rate / marks | .326 / 45.1 | .332 / 47.3 | **.372 / 56.3** |
| novice | kalah terhitung ke-2 berturut → D turun ≥ .08 | – | 27% | **100%** |
| semua | tantangan run pertama | .220 | .332 | **.220** |
| skilled (.8) | D akhir / rata-rata \|ΔD\| | .50 / 0 | .65 / .067 | **.77 / .059** (naik bertahap) |
| zigzag (.8/.2) | D bolak-balik per 10 run | 0 | 8.45 | **5.87** |
| farmer-retreat (walk-out 15 dtk saat D > .55) | D akhir / marks (jujur: .77 / 144.0) | – | .61 / 108.4 | **.77 / 136.7** (D tidak turun) |
| farmer-abandon (quit 15 dtk saat D > .55) | D akhir / marks | – | .64 / 111.2 | **.77 / 136.4** (D tidak turun) |
| farmer-die (sengaja mati) | marks vs main jujur | – | 75.8 vs 158.1 | 76.5 vs 144.0 (mati sengaja tetap rugi) |

Biaya yang dibayar: pemain stable/skilled menang lebih jarang daripada DDA off (tantangan memang dinaikkan), dan karena retreat tidak menghitung streak, keuntungan novice turun dari +.07 ke +.046 win rate dibanding off.

## 4. PCG adaptif dengan constraint

**AdaptiveLayoutPicker (generate-and-test):**

1. Bangkitkan kandidat: semua kombinasi layout × N seed encounter (misalnya 27 × 6).
2. Buang kandidat yang gagal validasi (validasi yang ada, ditambah constraint baru):
   - Di D rendah, setiap target punya minimal 1 tempat sembunyi dalam radius 5 m.
   - Jalur dari target ke pintu keluar tidak boleh 100% terlihat dari rute patroli.
3. Hitung fitur memakai NavMesh:
   - L = panjang jalur start → semua target → keluar.
   - C = persentase titik jalur yang terlihat dari waypoint patroli.
   - H = jumlah tempat sembunyi di sekitar jalur.
   - T = jarak terdekat dari rute patroli ke target.
4. `score = .35·norm(L) + .35·C − .15·norm(H) + .15·(1 − norm(T))`, lalu pilih kandidat dengan |score − D| terkecil.
5. Konsekuensi: **retry setelah kalah bisa menghasilkan layout berbeda yang lebih mudah**. README bagian retry perlu diperbarui.

**ResourceSpawner:**

- Mekanik baru: baterai senter (senter menguras baterai, dan ini sekaligus resource yang dibaca DDA) dan pil sanity.
- Aturan penempatan: ada di NavMesh dan terjangkau dari start, jarak minimal dari waypoint patroli tergantung D, antar-item minimal 3 m, tidak di dalam tempat sembunyi.
- Kalau aturan tidak terpenuhi, longgarkan bertahap, lalu fallback ke titik aman yang sudah ditentukan.

## 5. Upgrade Game AI

- **HFSM**, dikelompokkan jadi 4 lapis:
  - Calm: Patrol, Idle, Peek.
  - Alert: Investigate, Search, CheckHidingSpot.
  - Hostile: Chase, **Attack**, Flank.
  - Recover: **Retreat**, Return.
- **Attack:** jarak ≤ 1.4 m dan ada line of sight → ancang-ancang 0.45 detik (jeritan + mata membesar sebagai tanda) → kalau pemain masih dalam jangkauan, sanity berkurang dan pemain terhuyung → monster masuk **Retreat** selama jeda serangan, lalu Search. Game over terjadi saat sanity 0, menggantikan tangkap instan di `GuardBrain.cs:109`. Data hit ini juga jadi input DDA.
- **Lampu sebagai petunjuk:** monster yang punya garis pandang ke lampu, menghadap ke sana, berada dalam jarak pandang × `LampSightMul`, dan melihatnya cukup lama mendapat *lead* perkiraan ke posisi lampu, lalu datang menyelidiki (tidak langsung mengejar). Tidak ada monster yang kabur dari cahaya dan tidak ada ambang D; DDA hanya mengubah kecepatan sadar (`LampNoticeMul` 0.85–1.15, ×0.75 saat relief). Sumber kebenaran: `plans/monster-character-design.md` bagian 10.
- **Utility AI** untuk memilih aksi di state Alert dan Hostile. Kandidat aksi: Investigate, Search, CheckHidingSpot, Intercept, Ambush, Return. Pertimbangannya: jarak, umur memori, suspicion, peran rekan monster (supaya tidak dobel), dan bobot agresi dari D. Skor tiap aksi ditampilkan di panel F1.

## 6. Bahan demo dan cara mengamatinya

| Yang harus ditunjukkan | Cara menunjukkannya |
|---|---|
| Variasi PCG dan spawn aman | Di briefing Expedition, tekan F3 untuk Low lalu High dan buka F2 lagi setelah reload. Bandingkan seed, skor layout, kandidat, waktu kedatangan, dan log spawn. |
| Data performa dan DDA | Biarkan F3 di `Auto`. Main Campaign sampai kewalahan, lihat F2 (alert, hit, detik chase) dan catat perbedaan D serta parameter di Results dan briefing berikutnya. |
| Deteksi, memori, dan keputusan | Di Campaign 5/6, tunjukkan tiga atau lebih penjaga aktif. Perlihatkan dinding memutus FOV, bunyi kaleng memicu Investigate, lalu Chase → Search di F1 bersama memori, peran, dan skor Utility. **Ini pusat demo untuk poin rubrik "decision making"**: skor Utility di F1 menjelaskan setiap pilihan aksi. |
| RL sebagai eksperimen lab | Jangan jadikan Hunter RL bukti utama (di build normal Hunter RL tidak aktif). Tampilkan `ml/results/sim/hunter_sim_summary.md` (simulasi ulang 2026-12, layout held-out) dan tabel lama `ml/results/summary.md` sebagai eksperimen: di L1 Q-learning menangkap 167/350, sama persis dengan Hunter yang selalu GoLastKnown (167/350, p = 1,000), dan PPO deterministik memilih GoLastKnown 100%. Angka PPO 220/350 berasal dari mode simulasi ML-Agents, bukan hasil belajar. Keunggulan Hunter atas FSM datang dari mekanik hunt loop. |
| Navigasi dan extraction | Di Expedition, isi empat slot, keluar dengan kuota tercapai, lalu lanjut Day 2. Perlihatkan pengambilan item, rute kembali ke teras berlonceng, dan apa yang terjadi jika kuota tidak terpenuhi. |
| ML dan batas bukti | F2 menampilkan P(gagal) beserta status bobotnya (saat ini 0, tampilan saja). Laporkan AUC vs baseline dan bahwa data berasal dari bot. F3 hanya pembanding; perubahan `Auto` adalah bukti adaptasi. |

### Skrip rekaman DDA (satu kali ambil)

Rubrik meminta perubahan kesulitan yang **terlihat**. Rekam segmen ini tanpa potong. Angkanya dikunci oleh tes `Tests/DdaRulesTests.cs` ("Demo: ..."), jadi kalau rumus DDA berubah, tes yang gagal memberi tahu sebelum rekaman ulang.

1. Menu utama → Privacy → **Delete Local Telemetry & Adaptive Data**. D kembali ke 0.50. Pastikan F3 di `Auto`.
2. Buka Campaign Level 3, tekan **F2** di briefing. Tunjukkan D = 0.50 dan parameternya: jumlah monster, baterai/pil tambahan +1, cek tempat sembunyi dekat aktif.
3. **Kalah pertama, dengan jelas buruk:** lari di depan penjaga, biarkan dikejar sekitar satu menit atau lebih, picu 5+ alert, sampai tertangkap. Kalah yang diam-diam dan singkat menggeser D lebih sedikit. Layar Results menampilkan ringkasan adaptasi: D 0.50 → 0.35.
4. **Kalah kedua di Level 3 dengan cara yang sama.** Results: D 0.35 → 0.21.
5. Di briefing berikutnya buka F2 lagi dan bandingkan dengan langkah 2: **+1 baterai dan +1 pil sanity** (2 vs 1), **satu monster lebih sedikit**, jangkauan pandang monster ×0.88 (sebelumnya ×1.00), jeda serangan 3.5 dtk (sebelumnya 2.75 dtk), damage sanity 28 (sebelumnya 32.5), dan monster tidak lagi memeriksa tempat sembunyi di dekatnya.
6. Tutup dengan briefing Expedition: D yang sama memilih layout untuk tingkat rendah (skor layout serta metrik rute, LOS, dan tempat sembunyi di F2) dan meletakkan resource lebih jauh dari rute patroli.

### Skrip rekaman DDA Endless (overhaul)

Angka dikunci tes `Tests/DdaPolicyTests.cs` ("ENDLESS DEMO", dicetak oleh `Tests/run-campaign-rules.sh`). UI Results/F2 bergantung pada permintaan ke area UI (lihat `evidence/dda/REPORT.md`); sampai itu digabung, baris `DDA_UPDATE` di Console/Player.log memuat teks yang sama.

1. Menu utama → Privacy → **Delete Local Telemetry & Adaptive Data** (D .50, streak 0). F3 di `Auto`.
2. Mulai Endless Day 1, tekan **F2**: D 0.50, "route target 0.22 (day curve 0.22, offset +0.00)", jarak spawn ≥ 8.0 m.
3. **Mati pertama di Day 1** (2 alert, ~20 dtk dikejar, loot 30/96). Results: `Hold D 0.50` — kalah pertama tidak menaikkan D, dan skill turun.
4. **Mati kedua di Day 1** dengan cara yang sama. Results: `Easier: 2 losses in a row (D 0.50->0.37)` dan baris "Next: Day 1: comeback kit, route 0.22->…, spawn >=8.0->…m, batteries …, pills …, cans …".
5. Buka F2 di briefing berikutnya: comeback kit aktif (+1 baterai, +1 pil, +1 kaleng), target rute di bawah kurva hari, jarak spawn lebih jauh.
6. Ekstraksi sukses → streak 0, comeback kit hilang; D naik paling banyak +0.10 per run.
7. Untuk anti-exploit: retreat 10 detik dari teras tiga kali (atau quit lewat menu jeda) → D tidak turun dan comeback kit tidak muncul (bobot bukti .25, tidak dihitung sebagai streak).

Skrip Campaign lama di atas tetap berlaku: tes "Demo" di `Tests/DdaRulesTests.cs` masih mencetak `D 0.50 -> 0.35 -> 0.21`.

## 7. ML (pengembangan)

**Opsi A, direkomendasikan: prediktor skill dengan logistic regression.**

- Input: fitur telemetri CSV.
- Label: "gagal di attempt berikutnya".
- Training offline dengan Python (`ml/train_skill_model.py`, NumPy + SciPy L-BFGS-B), bobot diekspor ke `Resources/Adaptive/skill_model.json`, lalu inference di C# (`SkillPredictor`) berupa dot product + sigmoid.
- Rumus akhir (`SkillPredictor.Blend`): `S' = 0.6·EMA + 0.4·(1 − P(gagal))`, **hanya jika** CV AUC model mengalahkan baseline aturan. Jika tidak, bobot ML = 0 dan `S' = EMA`; P(gagal) tetap tampil di F2 sebagai informasi saja.
- Model yang dikirim saat ini kalah dari aturan (`0.5706 < 0.5896`), jadi **bobotnya 0** dalam perhitungan D. Ini disengaja dan dinyatakan terbuka: model yang lebih lemah dari aturan sederhana tidak boleh ikut menentukan kesulitan. Melatih ulang dengan data yang lebih baik (urutan level tetap, skill bot seimbang, 500+ misi) akan mengaktifkannya kembali tanpa mengubah kode.
- Catatan bobot `won` (+0.40): menang justru menaikkan prediksi gagal di misi berikutnya. Ini confounder dari cara data bot dikumpulkan (level berikutnya acak, skill bot tidak berubah), bukan efek skill.
- Hasil evaluasi pada 160 misi `ThiefBot` (`159` pasangan berurutan, `fail_rate=0.836`, level & skill diacak tiap misi): **5-Fold Stratified CV ROC-AUC = `0.5706`** dibanding baseline aturan (`1 - SkillModel.Score`) **`0.5896`** (`ml/results/skill_model_report.md`). Catatan jujur: dataset masih kecil dan level misi berikutnya acak sehingga prediktabilitas antar-misi terbatas.

**Verifikasi ulang 2026-12 (CPU, seed tetap, protokol ditulis sebelum dijalankan: `ml/results/rerun-2026-12-15/PROTOCOL.md`):**

- `python ml/train_skill_model.py` dengan default menghasilkan `skill_model.json` **identik** dengan yang dikirim (CV AUC .5706 vs aturan .5896). Dataset: 160 misi Campaign, tidak ada data Endless.
- CV berulang (seed 0..19): rata-rata .5884 (sd .027), model menang 10/20 kali melawan aturan. Hold-out temporal (latih misi 0..110, uji 111..158): model .5934 vs aturan .4813, selisih +.112 tetapi CI bootstrap 95% [−.075, +.280] memuat 0. **Keputusan: bobot tetap 0.** Hasil: `ml/results/rerun-2026-12-15/eval.md`.
- Hunter: simulasi lapisan keputusan C# murni (`Tests/HunterSim.cs`, `ml/sim/run-hunter-sim.sh`) pada 200 layout `ModularGrid` held-out, 1000 episode per kondisi, 5 seed training Q-learning. Q-learning hasil latih di simulator: +0.2 s/d +4.7 poin atas GoLastKnown, tidak ada yang signifikan setelah koreksi Bonferroni (p < .0033). Q-table yang dikirim **lebih buruk** melawan thief terampil (−9.4 poin, p < .001). **Keputusan: Utility AI tetap produksi, RL tetap opsional.** Hasil: `ml/results/sim/hunter_sim_summary.md`.

**Opsi B, hanya kalau waktu sisa: RL dengan ML-Agents** untuk satu monster "Hunter".

> **Status: eksperimen lab, bukan fitur andalan.** Q-learning dan PPO sama-sama berakhir di kebijakan "selalu GoLastKnown", yang sudah bisa ditulis sebagai satu aturan. Laporkan RL sebagai eksperimen dengan hasil negatif yang jujur (`ml/results/summary.md`), dan tunjukkan Utility AI di F1 untuk pengambilan keputusan. Sebelum melatih ulang, pakai reward terminal yang sudah diperbaiki: `HunterContract.TerminalReward` hanya memberi CatchReward untuk pukulan yang benar-benar mengakhiri misi. Sejak 12-02, temuan di tempat sembunyi yang tidak fatal sempat ikut dihitung sebagai tangkapan.

- Observation: ray sensor + posisi terakhir pemain. Action: arah gerak. Reward: menangkap pemain, dikurangi waktu.
- Risikonya tinggi (instal package, training berjam-jam, perilaku sulit dikontrol). Jangan dijadikan andalan.
- Desain lengkapnya, termasuk fallback Q-learning tanpa package, ada di [`rl-enemy-design.md`](rl-enemy-design.md).

## 8. Fase kerja (perkiraan total sekitar 10 hari kerja)

Pemetaan fase ini ke materi Pertemuan 9–14 dan pembagian tugas 3 orang ada di [`progres-per-pertemuan.md`](progres-per-pertemuan.md).

| Fase | Isi | Estimasi | Selesai kalau |
|---|---|---|---|
| 0 | Commit konversi horor ke branch `eas-adaptive`, perbarui naskah demo | 0.5 hari | Build dan `./check-and-run.sh check` lolos |
| 1 | Telemetri, SkillModel aturan, DifficultyDirector, Profile, penyimpanan; diterapkan ke angka AI, jumlah monster, kaleng; tes | 2 hari | Kalah 2× di level 3 membuat D turun dan minimal 3 parameter berubah, tes logika lolos |
| 2 | AdaptiveLayoutPicker, ResourceSpawner, baterai senter, pil sanity | 2 hari | D rendah dan tinggi menghasilkan layout dan resource yang terukur berbeda, semuanya lolos validasi |
| 3 | Sanity + Attack + Retreat, lampu sebagai petunjuk, Utility AI, pengejar/pencegat, perilaku yang dikunci oleh D | 2.5 hari | F1 menampilkan state, skor, dan peran, perilaku berbeda di D rendah vs tinggi |
| 4 | Panel F2, laporan Adaptation di layar hasil, F3, perluasan tool capture | 1 hari | Semua poin demo bisa direkam dalam 10 menit |
| 5 | ML opsi A: pengumpulan data, training, integrasi | 1.5 hari | Model termuat, AUC tercatat |
| 6 | Balancing, video demo, README/laporan | 1 hari | Video lengkap sesuai poin demo |

## 9. Risiko

- **D naik-turun terus:** dicegah dengan hysteresis dan batas langkah per misi.
- **Validasi gagal saat monster ditambah:** fallback ke jumlah monster lebih sedikit, dan alasannya dicatat di profile.
- **Pemain sengaja kalah supaya lebih mudah:** retreat tidak pernah dihitung streak dan maksimal berbobot .5; abandon cepat hanya .25; mati sengaja tetap menurunkan D tetapi di simulasi menghasilkan marks jauh lebih rendah daripada main jujur (76.5 vs 144.0), jadi tidak menguntungkan.
- **Penilaian 27 × N kandidat lambat:** dibagi ke beberapa frame di layar briefing.
- **Monster terasa curang di D tinggi:** setiap serangan wajib ada tanda (telegraph), dan monster tidak boleh menembus dinding.
- **Bukti demo:** gunakan skenario pada bagian 6 untuk versi first person saat ini. Naskah lama bukan sumber untuk kontrol, arsitektur, atau hasil uji versi ini.
