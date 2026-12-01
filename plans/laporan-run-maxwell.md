# Laporan run lab: mulai tugas A (PCG) dan B (DDA)

> Catatan (laptop): bagian A (PCG) dari run ini tidak dipakai. Fazle sudah push PCG-nya sendiri di `521c4cf`, jadi commit PCG lab (`32c9255`: `GeneratedLevel`, `LevelMetrics`, `AdaptiveLayoutPicker`, `PcgRulesTests`) dibuang dan yang dipakai versi Fazle. Bagian B (DDA), progres, dan tes DDA tetap masuk dengan hash baru.


Tanggal: 2026-12-01, 14:02 sampai 14:10 WIB, PC lab v-maxwell-pc2. Repo `UTS-gameCerdas`, branch `fp_eas`. Semua commit lokal, belum di-push.

## Commit

| Hash | Pesan |
|---|---|
| `ea5b96a` | selaraskan progres dengan rencana extraction |
| `32c9255` | tambah kontrak level dan metrik pcg |
| `9d626a6` | tambah kontrak dda, skill model, dan director |
| `4f70b0e` | daftarkan tes pcg dan dda di skrip tes |
| `005f7af` | catat commit pcg dan dda di progres |

Run ini tidak mengubah folder RL, `ml/`, `GuardBrain.cs`, atau `HunterContract`.

## File baru

A (PCG, Fazle), `Assets/SneakHouse/Scripts/Adaptive/Pcg/` (+ `Pcg.meta`):
- `GeneratedLevel.cs`: kontrak hasil generator. Isinya seed, versi generator, `ConfigKey`, modul (jenis, sel, rotasi, sambungan), titik bertipe (`PlayerStart`, `Exit`, `Loot` dengan id stabil dan nilai int, `Hiding`, `Patrol`, `EnemySpawn`), `Attempts`, `RejectionReasons`, `IsValid`, dan `Metrics`. Signature kanonis memakai FNV-1a 64-bit di atas string modul yang diurutkan. RNG per subsistem (`PcgRandom.For(seed, Layout/Loot/Encounter)`) memakai SplitMix64.
- `LevelMetrics.cs`: metrik L, C, H, T dan skor kompleksitas 0..1 dari data titik.
- `AdaptiveLayoutPicker.cs`: memilih kandidat valid dengan |skor - D| terkecil, tie-break signature lalu seed.
- `Tests/PcgRulesTests.cs`.

B (DDA, Jeremy), `Assets/SneakHouse/Scripts/Adaptive/Dda/` (+ `Dda.meta`):
- `RunConfig.cs`: mode Campaign/Endless, level/day, quota >= 0, 4 slot, rentang map dan nilai loot, ancaman dasar, profil. Immutable.
- `DifficultyProfile.cs`: `FromD(d, reason)` memetakan D ke tiga kelompok parameter: AI, encounter (monster), dan resource. Juga flag perilaku dan alasan.
- `PlayerPerformance.cs` (11.2): metrik mentah per misi dan normalisasi 0..1 dengan clamp.
- `SkillModel.cs` (11.3): rumus P dan EMA dari `eas-adaptive.md` bagian 3.
- `DifficultyDirector.cs` (11.4): langkah ±0.15, hysteresis 0.08, batas 0.1..0.95.
- `Tests/DdaRulesTests.cs`.

Lainnya:
- `Tests/run-campaign-rules.sh`: blok compile pcg-rules dan dda-rules. Ada opsi baru `MONO_BIN_DIR` untuk Mono di luar Unity.
- `Tests/README.md`: cara pakai `MONO_BIN_DIR`.
- `plans/progres-per-pertemuan.md`: diselaraskan dengan arah extraction dan quota, status C diisi, butir A/B ditandai.

Semua file `.meta` memakai GUID dari `uuidgen`. Agent A sempat mengarang GUID tanpa `uuidgen`, lalu lead menggantinya. Hasil pengecekan: 328 file meta di `Assets/`, tidak ada GUID ganda.

## Hasil tes

Mono dipasang di `~/kelompok-sel-hen-jer/.mono` (conda-forge). Setiap suite dicompile dengan `.mono/bin/mcs -langversion:latest`:

| Suite | Hasil |
|---|---|
| campaign | PASS: 426 campaign assertions |
| score | PASS: 55 score assertions |
| hunter | PASS: 5104 hunter and thief assertions |
| pcg (baru) | PASS: 1133 PCG assertions |
| dda (baru) | PASS: 154 DDA assertions |

Saya juga mencompile Pcg, Dda, `CampaignLevels.cs`, dan `HunterContract.cs` sekaligus sebagai library. Tidak ada bentrok nama.

Catatan: `Tests/run-campaign-rules.sh` belum dijalankan utuh sebagai satu script karena izin di sesi ini menolaknya. Kelima blok compile di dalamnya saya jalankan satu per satu dengan perintah yang sama, dan semuanya lulus. Di laptop, jalankan `MONO_BIN_DIR=<env>/bin Tests/run-campaign-rules.sh` atau versi dengan path Unity. `Tests/check-unity-metadata.sh` gagal jalan di sini karena `rg` tidak terpasang, jadi pengecekan GUID ganda saya lakukan dengan grep.

## Status butir progres

- Sebagian (kode murni + tes, belum integrasi Unity): 9.1, 9.4, 10.4, 10.5 (A); kontrak `RunConfig`/`DifficultyProfile`, 11.2, 11.3, 11.4 (B).
- Status C diisi dari bukti commit dan `ml/results`. Selesai: 13.3, 13.4, 13.6 (untuk bot), 14.1, 14.2, 14.6. Sebagian: 14.3, 14.4, 14.5, 14.7. Belum: 13.1, 13.2, 13.5.

## Keputusan yang perlu dikonfirmasi

Fazle (A):
1. T dihitung sebagai rata-rata jarak dari tiap loot ke waypoint patroli terdekat, bukan minimum. Kalau tidak ada loot atau patroli, T = TMax.
2. Rentang normalisasi sementara dalam meter: L 10..120, H 0..6, T 2..20. Jarak sampel 0.5, radius pandang 8, radius hiding 3.
3. Skor = rumus mentah + 0.15, lalu di-clamp ke 0..1. Rentang mentahnya -0.15..0.85.
4. Rute L: nearest-neighbor greedy dari start ke semua loot, lalu ke exit. Kalau yang dihitung hanya loot untuk quota, caller harus menyaringnya dulu.
5. Jarak masih Euclidean. Line of sight default selalu true. Signature hanya mencakup struktur, tidak memasukkan seed. Arah sisi sambungan: 0=N, 1=E, 2=S, 3=W.
6. Apakah tabel 27 layout x 4 rumah tetap jadi baseline di samping tabel seed modular?

Jeremy (B):
1. Bobot P mengikuti dokumen (.35/.20/.20/.15/.10), tidak sama rata. Saat kalah, ada tambahan .30 x (loot/quota) yang menggantikan "target terkumpul".
2. Alpha EMA 0.35 dan S awal 0.5.
3. Hysteresis: D hanya berubah kalau |clamp(S) - D| > 0.08. Akibatnya D bisa berhenti sampai 0.08 dari target.
4. Quota 0 dihitung LootNorm = 1. Keluar dengan loot di bawah quota dihitung kalah.
5. D tetap selama satu run. Penyesuaian di tengah misi belum dibuat.
6. Ambang flag perilaku masih usulan: periksa tempat sembunyi D >= .5, peran pencegat >= .6, kebal senter >= .75, menyergap di loot >= .8. Baseline baterai dan pil masih memakai dokumen lama.
7. Event telemetri baru (LootTaken, LootDropped, Extracted) perlu disetujui.

Henry (C): apakah 14.3 dan 14.4 dianggap terpenuhi oleh training paralel lewat build dan curriculum per level? Butir aslinya meminta scene `HunterTraining` dan curriculum bot.

## Yang harus dicek di Unity (laptop)

1. Unity mengimpor 8 script baru dan 10 `.meta` baru (2 folder, 8 file) tanpa error atau GUID yang diganti. Proyek tidak punya asmdef, jadi semuanya masuk Assembly-CSharp.
2. Tidak ada bentrok nama di namespace `SneakHouse` dengan script MonoBehaviour yang lain. Di sini hanya dicek terhadap `CampaignLevels.cs` dan `HunterContract.cs`.
3. Jalankan `Tests/run-campaign-rules.sh` utuh dan `Tests/check-unity-metadata.sh`.
4. Integrasi yang belum dibuat:
   - Generator layout modular dan NavMesh: kirim polyline jalur NavMesh sebagai `path` dan raycast sebagai `lineOfSight` ke `LevelMetrics.Compute`.
   - Pengali `DifficultyProfile` belum disambungkan ke `CampaignLevel` atau GuardBrain (perlu kontrak B/C).
   - Penyimpanan S di PlayerPrefs `SneakHouse.Skill.v1` belum ada.
   - Panel F2 belum ada.
