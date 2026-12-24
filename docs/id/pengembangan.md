# Pengembangan

[English](../en/development.md) · [Kembali ke README](../../README.id.md)

## Kebutuhan

- .NET SDK 10.0.401 atau versi 10.0 yang lebih baru (`global.json`)
- Node.js 22 atau lebih baru
- Hanya untuk membuat ulang aset: Python 3.12 dengan `numpy scipy pillow`, ffmpeg, Blender 5.2

## Build dan jalankan

```
dotnet build IndoWildHike.slnx
dotnet run --project src/IndoWildHike.Desktop.WPF
```

Build solusi sekaligus memasang paket renderer dan membundelnya. Bundel hanya dibuat ulang kalau ada berkas TypeScript yang berubah. Saat mengerjakan renderer saja:

```
cd src/IndoWildHike.Renderer
npm run typecheck
npm test
npm run watch
```

Tutup game sebelum build: Windows mengunci berkas program yang sedang berjalan.

## Tes

```
dotnet test                                                  # semua tes C#
dotnet build tests/IndoWildHike.Tests
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -class IndoWildHike.Tests.SpiritTests
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -method "*Returning_the_gong*"
cd src/IndoWildHike.Renderer && npm test                     # semua tes TypeScript
```

| Tes | Yang dijaga |
|---|---|
| `WorldTests` | Medan yang tersimpan sama dengan hasil pembuatnya; setiap tempat kering, rata, dan terjangkau |
| `RulesTests` | Survival, cuaca, memasak, memancing, nilai foto, batas gerak, rujukan konten |
| `ExpeditionTests` | Seluruh cerita dimainkan lewat laporan dan tindakan publik sampai ketiga akhir; simpanan; pengaturan kenyamanan |
| `SpiritTests` | Senter, api, diam, dan sesajen bekerja di setiap tingkat kengerian |
| `CoopTests` | Server sungguhan di memori: berbagi, menolak kecurangan, rombongan penuh |
| `ContractTests` dan tes renderer | C# dan TypeScript sepakat soal byte, medan, dan air |

Setelah sengaja mengubah format biner atau pembuat medan, tulis ulang berkas bersama, lalu jalankan kedua rangkaian tes sekali lagi tanpa variabel itu. Di shell POSIX:

```
cd src/IndoWildHike.Renderer && IWH_UPDATE_CONTRACTS=1 npm test ; cd ../..
IWH_UPDATE_CONTRACTS=1 dotnet test
```

## Mengemudikan game yang sebenarnya

`tools/drive/drive.mjs` mengeklik, menekan tombol, menunggu, dan mengambil gambar di aplikasi Windows yang sedang berjalan. Semua gambar di dokumentasi ini dibuat dengannya.

```powershell
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=9222"
$env:IWH_DATA = "$env:TEMP\iwh-test"      # simpananmu sendiri tidak tersentuh
Start-Process src/IndoWildHike.Desktop.WPF/bin/Debug/net10.0-windows10.0.19041.0/IndoWildHike.exe
node tools/drive/drive.mjs shots "until:!!document.querySelector('.menu')" "click:Ekspedisi baru" "click:Mulai mendaki" "until:!!document.querySelector('.hud')" wait:3000 shot:start
```

`iwh` di konsol halaman adalah renderer yang sedang berjalan: `iwh.stats()` memberi frame rate dan jumlah draw call, `iwh.debugView(x, z, yaw, pitch)` memindahkan pemain.

## Installer

Satu skrip menerbitkan game lalu mengemasnya. Ia membutuhkan Python 3.10 dengan Pillow, dan untuk Windows juga [Inno Setup 6](https://jrsoftware.org/isinfo.php). Hasilnya ada di `artifacts/installers`.

```
python packaging/package.py win-x64       # setup.exe, sekitar 86 MB; hanya di Windows
python packaging/package.py linux-x64     # .deb dan .tar.gz, 63 dan 77 MB; di sistem apa pun
python packaging/package.py osx-arm64     # .dmg di Mac, di sistem lain .zip berisi aplikasi yang sama
python packaging/package.py osx-x64
```

Paketnya sudah berisi .NET, jadi pemain tidak perlu memasang apa pun lagi, kecuali WebView2 di sebagian Windows 10 (diunduh oleh installer) dan WebKitGTK di Linux (diminta oleh `.deb`). Berikan `.dmg` kepada pemain Mac: hanya Mac yang bisa menandatangani aplikasinya, dan macOS menyebut unduhan tanpa tanda tangan sebagai rusak.

`.github/workflows/release.yml` membuat semuanya di sistem masing-masing, memasangnya, lalu membiarkan game bermain sendiri. Jalankan lewat *Actions* (sepuluh sampai tiga puluh menit, karena GitHub sering kekurangan Mac), atau kirim tag seperti `v0.1.0` untuk mendapat draf rilis dengan semua berkas terlampir. Versinya ada di `Directory.Build.props`.

Untuk memeriksa sendiri game yang sudah terpasang, isi `IWH_SELFTEST` dengan nama berkas sebelum membukanya. Game memulai ekspedisi, menulis laporan dan satu gambar di sana setelah sekitar dua puluh detik, lalu menutup diri:

```powershell
$env:IWH_DATA = "$env:TEMP\iwh-test"; $env:IWH_SELFTEST = "$env:TEMP\iwh-test\report.json"
```

Server co-op: `dotnet publish src/IndoWildHike.Server -c Release -o artifacts/server`.

## Kebiasaan

- Peringatan dianggap galat. Nullable reference types aktif di mana-mana.
- Teks untuk pemain selalu berpasangan, Bahasa Indonesia lebih dulu: `T("Kemah", "Camp")` di layar, `{ "id": …, "en": … }` di konten.
- Versi paket ada di `Directory.Packages.props` dan, dikunci persis, di `package.json`.
- Layar bersama tempatnya di `IndoWildHike.UI`, jangan di proyek desktop.
- Apa pun yang terjadi setiap frame tidak boleh memanggil .NET.
