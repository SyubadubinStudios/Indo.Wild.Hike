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
| Linux x64 | ✅ `.deb` 63 MB, `.tar.gz` 77 MB, made on Windows / dibuat di Windows | 🟡 Contents and permissions only; never run on Linux / Baru isi dan izinnya; belum pernah dijalankan di Linux |
| macOS arm64, x64 | 🟡 `.zip` made on Windows; the `.dmg` needs a Mac / `.zip` dibuat di Windows; `.dmg` membutuhkan Mac | 🟡 Folder layout tried with the Windows build; never run on a Mac / Susunan folder dicoba dengan versi Windows; belum pernah dijalankan di Mac |

Not tried / Belum dicoba: the WebView2 download on a Windows 10 without it / pengunduhan WebView2 di Windows 10 yang belum memilikinya.

`.github/workflows/build.yml` tests on all three systems, `release.yml` makes the installers there, installs them and lets the game play itself. Neither has run yet.

*`.github/workflows/build.yml` menguji di ketiga sistem, `release.yml` membuat installer di sana, memasangnya, dan membiarkan game bermain sendiri. Keduanya belum pernah berjalan.*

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
