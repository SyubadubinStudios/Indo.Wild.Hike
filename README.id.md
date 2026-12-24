# Indo Wild Hike

Bahasa Indonesia · **[English](README.md)**

![Mencocokkan foto tahun 1979 di Curug Sangkala](docs/screenshots/echo.webp)

Game 3D tentang mendaki, bertahan hidup, dan memecahkan misteri di pegunungan berkabut Jawa Barat. Seorang fotografer satwa sudah tiga hari hilang di Lembah Kabut. Kamu naik sebagai Arga, pendaki profesional dan relawan SAR, atau Kirana, fotografer satwa. Yang satu lagi ikut menemanimu.

Jalan ke atas melewati sawah, hutan bambu, jembatan gantung tua, dan danau yang mengembuskan kabut di malam hari. Jalan menuju kebenaran melewati tiga foto dari tahun 1979, sebuah kampung yang sudah tidak ada di peta mana pun, dan sopan santun yang diajarkan sejak kecil: ucapkan *punten* sebelum masuk, jangan bersiul setelah gelap, bawa pulang sampahmu.

| | |
|---|---|
| ![Fajar di Cikabut](docs/screenshots/dawn.webp) | ![Matahari terbit di atas awan](docs/screenshots/summit.webp) |
| Setiap ekspedisi dimulai saat fajar di tepi sawah | Hadiah bagi yang sampai di Puncak Sangkala sebelum matahari terbit |
| ![Memasak di Kemah Situ Leungit](docs/screenshots/cook.webp) | ![Sosok di antara pepohonan](docs/screenshots/spirit.webp) |
| Nasi liwet di atas api unggun | Ada yang bersiul setelah gelap |

## Yang membuatnya berbeda

- **Foto Gema.** Temukan tempat sebuah foto lama diambil, bidik persis sama, dan lembah memperlihatkan jalur yang puluhan tahun tidak dilewati.
- **Pamali.** Pantangan setempat adalah aturan main. Beri salam di tempat keramat, jaga suara di malam hari, jangan tinggalkan apa pun. Lembah ikut menghitung.
- **Kabut bernapas.** Kabut bisa menutup dalam hitungan detik. Cari api, atau nyalakan senter dan tetap di jalur.
- **Rekan yang punya akal.** Ia mencari kayu, menyalakan api, duduk di sampingnya, dan memberi tahu saat ada yang terasa janggal.
- **Ekspedisi yang menyimak.** Seorang sutradara di balik layar memperhatikan seberapa lelah, takut, dan tersesatnya kamu, lalu memilih kejadian berikutnya: suara owa, langkah kaki, atau tidak ada apa-apa.
- **Kengerian adalah pilihan.** Mati, Ringan, Petualangan, atau Penuh. Misterinya utuh di setiap tingkat.
- **Satwa bukan sasaran.** Kamu berburu dengan kamera. Setiap ancaman bisa dihindari dengan cahaya, diam, kesabaran, atau sesajen.
- **Tiga akhir cerita**, tujuh cerita sampingan, dan empat kisah api unggun, dalam Bahasa Indonesia dan Inggris.

Bisa dimainkan sendiri tanpa internet sama sekali, atau bersama dua sampai empat pendaki lewat server milikmu sendiri.

## Memasang

Ambil berkas untuk sistemmu di [halaman rilis](https://github.com/SyubadubinStudios/Indo.Wild.Hike/releases). Kalau belum ada di sana, [buat sendiri](docs/id/pengembangan.md#installer).

| Sistem | Berkas | Caranya |
|---|---|---|
| Windows 10 (2004) atau 11, 64 bit | `…-windows-x64-setup.exe` | Buka. Kalau SmartScreen muncul: *Info selengkapnya* → *Tetap jalankan*. Tidak perlu administrator. |
| macOS 14 ke atas | `…-macos-arm64.dmg` (Apple silicon) atau `…-macos-x64.dmg` (Intel) | Seret game ke Applications. Pertama kali: *System Settings* → *Privacy & Security* → *Open Anyway*. |
| Ubuntu 24.04, Debian 13 ke atas | `…-linux-x64.deb` | `sudo apt install ./IndoWildHike-*.deb` |
| Linux lain dengan glibc 2.38 dan WebKitGTK 4.1 | `…-linux-x64.tar.gz` | Ekstrak lalu jalankan `./install.sh`. `./install.sh --remove` menghapusnya lagi. |

Peringatan itu muncul karena paketnya tidak memakai sertifikat berbayar. Menghapus game tidak pernah menghapus simpananmu.

## Menjalankan dari kode sumber

Kamu butuh [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) dan [Node.js 22 atau lebih baru](https://nodejs.org).

```
dotnet run --project src/IndoWildHike.Desktop.WPF -c Release        # Windows
dotnet run --project src/IndoWildHike.Desktop.Photino -c Release    # Linux dan macOS, bisa juga di Windows
```

Build pertama sekaligus mengunduh paket JavaScript. Windows membutuhkan runtime WebView2, yang sudah ada di Windows 11. Linux membutuhkan WebKitGTK 4.1 (`libwebkit2gtk-4.1-0` di Debian dan Ubuntu).

Untuk mendaki bersama, satu orang menjalankan server, lalu semua memasukkan alamatnya dan kode rombongan yang sama di menu **Mendaki bersama**:

```
dotnet run --project src/IndoWildHike.Server -c Release --urls http://0.0.0.0:5179
```

## Status

Versi 0.1 berisi wilayah pertama beserta ekspedisinya secara lengkap. Game ini sudah dibangun, diuji, dan dimainkan di Windows 11 dengan grafis bawaan (Intel UHD 620, 1366×768): sekitar 39 fps pada kualitas Sedang dan 48 fps pada Rendah.

Installer Windows sudah dipasang, dimainkan, dan dihapus lagi di komputer itu. Paket Linux dan macOS sudah dipasang di mesin milik GitHub, dan di sana game terbuka serta menampilkan lembah dengan sendirinya; belum ada orang yang memainkannya di sistem itu. [Progress.md](Progress.md) merinci apa saja yang sudah dan belum diperiksa.

## Dokumentasi

| | Bahasa Indonesia | English |
|---|---|---|
| Cara bermain | [Panduan bermain](docs/id/panduan.md) | [Player guide](docs/en/guide.md) |
| Cara kerjanya | [Arsitektur](docs/id/arsitektur.md) | [Architecture](docs/en/architecture.md) |
| Build, uji, terbitkan | [Pengembangan](docs/id/pengembangan.md) | [Development](docs/en/development.md) |
| Menambah tempat, orang, model, suara | [Konten dan aset](docs/id/konten.md) | [Content and assets](docs/en/content.md) |
| Gambar untuk media sosial | [Bahan media sosial](docs/marketing/id/README.md) | [Social media kit](docs/marketing/en/README.md) |
| Rencana dan keadaan | [PLAN.md](PLAN.md), [Progress.md](Progress.md) | berkas yang sama, dua bahasa |

## Kredit

**Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios**

Game ini dirilis dengan [lisensi MIT](LICENSE). Karya pihak ketiga dan gambar yang dibuat dengan bantuan AI tercantum di [Konten dan aset](docs/id/konten.md#lisensi-dan-kredit).
