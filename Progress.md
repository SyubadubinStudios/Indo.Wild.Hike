# Progress / Perkembangan

**Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios**

Version / Versi **0.1**, 24 December / Desember 2026. The road ahead / Rencana berikutnya: [PLAN.md](PLAN.md).

✅ done and checked / selesai dan diperiksa · 🟡 done, not fully checked / selesai, belum diperiksa penuh · ⬜ not built / belum dibuat

## MVP

| Design document §27 | | Notes / Catatan |
|---|---|---|
| Region of 2–4 km² / Wilayah 2–4 km² | ✅ | Lembah Kabut, 4 km², 15 places / tempat |
| Arga and / dan Kirana | ✅ | Different starting skills / Keahlian awal berbeda |
| 10 kinds of NPC / 10 tipe NPC | ✅ | 10 villagers with timetables, and Dimas / 10 warga berjadwal, dan Dimas |
| 8 species / 8 satwa | ✅ | Own habits, field notes, photo scores / Kebiasaan, catatan, dan nilai foto sendiri |
| 2 spirits / 2 makhluk halus | ✅ | Kuntilanak, Genderuwo, four horror levels / empat tingkat kengerian |
| Hiking, camping, cooking / Mendaki, berkemah, memasak | ✅ | |
| Fishing / Memancing | 🟡 | Rules tested; casting seen on screen, landing a fish only in tests / Aturan teruji; melempar kail terlihat di layar, mendaratkan ikan baru lewat tes |
| Wildlife photography / Fotografi satwa | ✅ | |
| Exploration, basic climbing / Eksplorasi, panjat dasar | ✅ | |
| Mystery, three endings / Misteri, tiga akhir | 🟡 | All three played by tests; "Pulang" also seen on screen / Ketiganya dimainkan oleh tes; "Pulang" juga dilihat di layar |
| Varying weather, routes, events / Cuaca, rute, kejadian bervariasi | ✅ | |
| 60–90 minutes / menit | 🟡 | Not yet timed with real players / Belum diukur dengan pemain sungguhan |

## Beyond the MVP / Di luar MVP

| | | |
|---|---|---|
| Echo photographs, Pamali, breathing mist, living journal, campfire stories / Foto Gema, Pamali, kabut bernapas, jurnal hidup, kisah api unggun | ✅ | |
| Expedition Director, companion with camp chores / Sutradara ekspedisi, rekan dengan tugas kemah | ✅ | |
| Co-op for 2–4 / Co-op 2–4 pemain | ✅ | Real server with one game and one scripted hiker; not over the internet / Server sungguhan dengan satu game dan satu pendaki skrip; belum lewat internet |
| Two languages, scrolling credits / Dua bahasa, kredit bergulir | ✅ | |
| Gamepad | 🟡 | Mapped, no controller was available / Sudah dipetakan, belum ada kontroler untuk mencoba |
| Rust library, local language model / Pustaka Rust, model bahasa lokal | ⬜ | Not needed so far, reasons in / Belum dibutuhkan, alasannya di [PLAN.md](PLAN.md) |

## Platforms and installers / Platform dan installer

| | Package / Paket | Checked / Diperiksa |
|---|---|---|
| Windows x64 | ✅ `setup.exe`, 86 MB | ✅ Installed, played by itself, removed; saves stayed. Windows 11 / Dipasang, bermain sendiri, dihapus; simpanan tetap ada. Windows 11 |
| Linux x64 | ✅ `.deb` 63 MB, `.tar.gz` 77 MB | 🟡 The `.deb` was installed and played by itself on GitHub's Ubuntu 24.04, on a virtual screen / `.deb` dipasang dan bermain sendiri di Ubuntu 24.04 milik GitHub, di layar virtual |
| macOS arm64, x64 | ✅ `.dmg` | 🟡 Both were installed and played by themselves on GitHub's Apple silicon Mac, the Intel version through Rosetta / Keduanya dipasang dan bermain sendiri di Mac Apple silicon milik GitHub, versi Intel lewat Rosetta |

"Played by itself" means: an expedition starts, the simulation runs, and a picture is drawn, for about twenty seconds. No person has played on Linux or macOS yet. Also not tried: sound, controls and speed there, `install.sh` from the `.tar.gz`, a real Intel Mac, the first-start warning of macOS, and the WebView2 download on a Windows 10 without it.

*"Bermain sendiri" artinya: ekspedisi dimulai, simulasi berjalan, dan gambar tampil, selama sekitar dua puluh detik. Belum ada orang yang bermain di Linux atau macOS. Yang juga belum dicoba: suara, kendali, dan kecepatan di sana, `install.sh` dari `.tar.gz`, Mac Intel sungguhan, peringatan pertama macOS, dan pengunduhan WebView2 di Windows 10 yang belum memilikinya.*

`.github/workflows/build.yml` tests every push on Windows and Ubuntu. `release.yml` makes the installers on all three systems, runs the C# tests on macOS, installs the packages and lets the game play itself. Both pass.

*`.github/workflows/build.yml` menguji setiap push di Windows dan Ubuntu. `release.yml` membuat installer di ketiga sistem, menjalankan tes C# di macOS, memasang paketnya, dan membiarkan game bermain sendiri. Keduanya lolos.*

## Measurements / Pengukuran

Intel Core i7-8650U, Intel UHD 620, 16 GB, 1366×768, release build.

| | |
|---|---|
| Low / Rendah | about / sekitar 48 fps |
| Medium / Sedang | about / sekitar 39 fps, 46 in the opening village / 46 di desa pembuka |
| High / Tinggi, 1600×900 | about / sekitar 23 fps |
| Memory / Memori | about / sekitar 1.0 GB: .NET 120 MB, web view 350 MB, graphics / grafis 470 MB |
| One simulation tick / Satu tick simulasi | about / sekitar 0.1 ms of a 100 ms budget / dari jatah 100 ms |
| Data per tick | about / sekitar 400 bytes |

Targets for mid-range and high-end graphics cards have **not** been measured.
*Target untuk kartu grafis menengah dan atas **belum** diukur.*

## Tests / Tes

| | |
|---|---|
| C# | 49 passed / lulus |
| TypeScript | 22 passed / lulus |
| Region and story references / Rujukan wilayah dan cerita | no problems / tidak ada masalah |

## Known limits / Keterbatasan yang diketahui

- The music and sound were checked by measurement, not by ear. / Musik dan suara diperiksa dengan pengukuran, belum dengan telinga.
- Mouse look was tested with simulated input. / Gerak kamera dengan mouse diuji lewat input tiruan.
- Cikabut feels a little empty. / Cikabut terasa agak lengang.
- Edges of puddles are hard; a fading spirit looks grainy up close. / Tepi genangan terlalu tegas; makhluk halus yang memudar tampak berbintik dari dekat.
- Characters have no lip movement and no recorded voices. / Tokoh belum menggerakkan bibir dan belum bersuara.
- Shared expeditions are not saved. / Ekspedisi bersama tidak disimpan.
- The realism of large commercial games is a direction, not something this version reaches. / Realisme game komersial besar adalah arah, belum dicapai versi ini.
