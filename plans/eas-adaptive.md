# Plan Upgrade EAS: Hollow House Adaptive

Acuan tugas: `../context.md` (Project EAS — Adaptive Game AI: PCG + DDA + Game AI, ML/RL opsional).

## 0. Status implementasi EAS (`fp_eas`)

| Syarat | Kondisi awal (pre-`fp_eas`) | Status sekarang |
|---|---|---|
| PCG + validasi | 4 bentuk rumah, 3 variasi tiap ruangan (27 kombinasi), seed statis per level. | **Selesai:** Endless Expedition modular + Campaign adaptive pool (`AdaptiveLayoutPicker`), `ResourceSpawner` + baterai/pil sanity, repair strategy, metrik CSV 27×4 & modular (`Tests/reports/*.csv`). |
| DDA | Kurva tetap `CampaignLevels`, tanpa DDA. | **Selesai:** `AdaptiveDdaController`, `PlayerPerformanceTracker`, `SkillModel`, `DifficultyDirector`, `RubberBandRules`, UI Adaptation, F2/F3 debug, toggle Main Menu. |
| Game AI | FSM 5 state tanpa Attack/Flee/Utility AI. | **Selesai:** HFSM + `Attack` (telegraph + sanity + retreat) + `Flee` (`D >= 0.75`), `MonsterTactics` Utility AI, adaptasi 5 label gaya, Hunter gate `D >= 0.6`, F1 Utility & Q-value. |
| ML/RL | Belum ada. | **Selesai (ML supervised + Q/PPO integrasi):** `ml/train_skill_model.py` (NumPy/SciPy) melatih `Resources/Adaptive/skill_model.json` pada 160 misi `ThiefBot` (`ml/results/skill_model_report.md`, CV AUC `0.5706` vs rule `0.5896`, sehingga bobotnya di D = 0). Hunter RL (`D >= 0.6`) terintegrasi sebagai **eksperimen lab**: belum mengalahkan heuristik GoLastKnown (lihat bagian 7). Pusat demo pengambilan keputusan adalah Utility AI di F1. |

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
- `D = clamp(S, .1, .95)`. Perubahan maksimal ±0.15 per misi. D hanya berubah kalau |ΔD| > 0.08, supaya tidak naik-turun terus.

**Penyesuaian di tengah misi:**

- Pemain kena 2 hit dalam 60 detik → suspicion rate ×0.85 selama 45 detik, dan monster lebih cepat kabur dari senter.
- Pemain tidak terdeteksi lebih dari 90 detik dan target sudah lebih dari 50% → satu monster berubah peran jadi "Hunter" yang berjaga dekat pintu keluar.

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
| **AI perilaku** | Reaksi terhadap senter | kabur setelah 1 detik disorot | kebal cahaya, malah menoleh ke arah cahaya (cahaya membongkar posisi pemain) |
| **AI perilaku** | Memeriksa tempat sembunyi | hanya kalau melihat pemain masuk | juga memeriksa tempat sembunyi terdekat saat mencari |
| **AI perilaku** | Taktik bersama | semua menuju posisi terakhir pemain | peran pengejar + pencegat (satu monster menghadang jalur keluar) |
| **AI perilaku** | Penyergapan | tidak ada | menunggu di dekat target yang belum diambil |

Baris perilaku inilah yang menjawab poin "adaptasi tidak hanya mengubah angka statistik".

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
  - Recover: **Flee/Retreat**, Return.
- **Attack:** jarak ≤ 1.4 m dan ada line of sight → ancang-ancang 0.45 detik (jeritan + mata membesar sebagai tanda) → kalau pemain masih dalam jangkauan, sanity berkurang dan pemain terhuyung → monster masuk **Retreat** selama jeda serangan, lalu Search. Game over terjadi saat sanity 0, menggantikan tangkap instan di `GuardBrain.cs:109`. Data hit ini juga jadi input DDA.
- **Flee dari cahaya:** paparan senter dihitung dari sudut, jarak, dan line of sight. Kalau melewati ambang (ditentukan D), monster kabur ke waypoint terjauh di luar sorotan. Senter jadi pilihan taktis yang punya risiko.
- **Utility AI** untuk memilih aksi di state Alert dan Hostile. Kandidat aksi: Investigate, Search, CheckHidingSpot, Intercept, Ambush, Return. Pertimbangannya: jarak, umur memori, suspicion, peran rekan monster (supaya tidak dobel), dan bobot agresi dari D. Skor tiap aksi ditampilkan di panel F1.

## 6. Bahan demo dan cara mengamatinya

| Yang harus ditunjukkan | Cara menunjukkannya |
|---|---|
| Variasi PCG dan spawn aman | Di briefing Expedition, tekan F3 untuk Low lalu High dan buka F2 lagi setelah reload. Bandingkan seed, skor layout, kandidat, waktu kedatangan, dan log spawn. |
| Data performa dan DDA | Biarkan F3 di `Auto`. Main Campaign sampai kewalahan, lihat F2 (alert, hit, detik chase) dan catat perbedaan D serta parameter di Results dan briefing berikutnya. |
| Deteksi, memori, dan keputusan | Di Campaign 5/6, tunjukkan tiga atau lebih penjaga aktif. Perlihatkan dinding memutus FOV, bunyi kaleng memicu Investigate, lalu Chase → Search di F1 bersama memori, peran, dan skor Utility. **Ini pusat demo untuk poin rubrik "decision making"**: skor Utility di F1 menjelaskan setiap pilihan aksi. |
| RL sebagai eksperimen lab | Jangan jadikan Hunter RL bukti utama. Tampilkan tabel `ml/results/summary.md` sebagai eksperimen: di L1 Q-learning menangkap 167/350, sama persis dengan Hunter yang selalu GoLastKnown (167/350, p = 1,000), dan PPO deterministik memilih GoLastKnown 100%. Angka PPO 220/350 berasal dari mode simulasi ML-Agents, bukan hasil belajar. Keunggulan Hunter atas FSM datang dari mekanik hunt loop. |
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

## 7. ML (pengembangan)

**Opsi A, direkomendasikan: prediktor skill dengan logistic regression.**

- Input: fitur telemetri CSV.
- Label: "gagal di attempt berikutnya".
- Training offline dengan Python (`ml/train_skill_model.py`, NumPy + SciPy L-BFGS-B), bobot diekspor ke `Resources/Adaptive/skill_model.json`, lalu inference di C# (`SkillPredictor`) berupa dot product + sigmoid.
- Rumus akhir (`SkillPredictor.Blend`): `S' = 0.6·EMA + 0.4·(1 − P(gagal))`, **hanya jika** CV AUC model mengalahkan baseline aturan. Jika tidak, bobot ML = 0 dan `S' = EMA`; P(gagal) tetap tampil di F2 sebagai informasi saja.
- Model yang dikirim saat ini kalah dari aturan (`0.5706 < 0.5896`), jadi **bobotnya 0** dalam perhitungan D. Ini disengaja dan dinyatakan terbuka: model yang lebih lemah dari aturan sederhana tidak boleh ikut menentukan kesulitan. Melatih ulang dengan data yang lebih baik (urutan level tetap, skill bot seimbang, 500+ misi) akan mengaktifkannya kembali tanpa mengubah kode.
- Catatan bobot `won` (+0.40): menang justru menaikkan prediksi gagal di misi berikutnya. Ini confounder dari cara data bot dikumpulkan (level berikutnya acak, skill bot tidak berubah), bukan efek skill.
- Hasil evaluasi pada 160 misi `ThiefBot` (`159` pasangan berurutan, `fail_rate=0.836`, level & skill diacak tiap misi): **5-Fold Stratified CV ROC-AUC = `0.5706`** dibanding baseline aturan (`1 - SkillModel.Score`) **`0.5896`** (`ml/results/skill_model_report.md`). Catatan jujur: dataset masih kecil dan level misi berikutnya acak sehingga prediktabilitas antar-misi terbatas.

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
| 3 | Sanity + Attack + Retreat, flee dari cahaya, Utility AI, pengejar/pencegat, perilaku yang dikunci oleh D | 2.5 hari | F1 menampilkan state, skor, dan peran, perilaku berbeda di D rendah vs tinggi |
| 4 | Panel F2, laporan Adaptation di layar hasil, F3, perluasan tool capture | 1 hari | Semua poin demo bisa direkam dalam 10 menit |
| 5 | ML opsi A: pengumpulan data, training, integrasi | 1.5 hari | Model termuat, AUC tercatat |
| 6 | Balancing, video demo, README/laporan | 1 hari | Video lengkap sesuai poin demo |

## 9. Risiko

- **D naik-turun terus:** dicegah dengan hysteresis dan batas langkah per misi.
- **Validasi gagal saat monster ditambah:** fallback ke jumlah monster lebih sedikit, dan alasannya dicatat di profile.
- **Pemain sengaja kalah supaya lebih mudah:** bisa diterima untuk tugas ini, cukup disebutkan di laporan.
- **Penilaian 27 × N kandidat lambat:** dibagi ke beberapa frame di layar briefing.
- **Monster terasa curang di D tinggi:** setiap serangan wajib ada tanda (telegraph), dan monster tidak boleh menembus dinding.
- **Bukti demo:** gunakan skenario pada bagian 6 untuk versi first person saat ini. Naskah lama bukan sumber untuk kontrol, arsitektur, atau hasil uji versi ini.
