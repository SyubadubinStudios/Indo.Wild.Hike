# Arsitektur

[English](../en/architecture.md) · [Kembali ke README](../../README.id.md)

## Gagasannya dalam satu gambar

```mermaid
flowchart LR
  subgraph net["Proses .NET 10"]
    Host["Jendela WPF atau Photino"] --> UI["UI Blazor (IndoWildHike.UI)"]
    UI --> Session["GameSession: 10 tick per detik"]
    Session --> AI["AI, cuaca, cerita, survival"]
    Session --> Save[("Simpanan SQLite")]
  end
  subgraph web["Web view"]
    Three["Adegan Three.js"] --- Rapier["Fisika Rapier"]
    Three --- Audio["Web Audio"]
    Input["Keyboard, mouse, gamepad"] --> Rapier
  end
  Rapier -- "laporan pemain 48 byte" --> Session
  Session -- "satu snapshot biner" --> Three
  Session <-. "SignalR, hanya co-op" .-> Server["IndoWildHike.Server"]
```

C# menentukan apa yang benar. JavaScript menentukan bagaimana rupanya. Blazor menampilkannya kepada pemain.

## Mengapa dibagi di situ

Panggilan antara .NET dan web view lambat dan diserialkan sebagai teks. Mengirim setiap pohon dan anggota badan 60 kali per detik lebih mahal daripada menggambarnya. Karena itu:

- **Semua yang terjadi setiap frame tetap di JavaScript**: gerak, kamera, animasi, partikel, posisi suara.
- **Tepat satu panggilan ke tiap arah per tick**, sepuluh kali per detik. Renderer mengirim 48 byte tentang pemain. C# menjawab dengan header 44 byte, 28 byte per makhluk atau orang yang terlihat, dan kejadian yang jarang sebagai JSON. Satu tick biasa di hutan bambu sekitar 400 byte.
- Renderer menginterpolasi antar-snapshot sehingga sepuluh pembaruan per detik tampak mulus.
- Nama model dan animasi dikirim sekali saat mulai. Setelah itu hanya angka.

Kedua bahasa membaca byte yang sama di `tests/Contracts`, sehingga perubahan format yang hanya diketahui satu pihak akan menggagalkan tes.

## Proyek

| Proyek | Tanggung jawab | Bergantung pada |
|---|---|---|
| `Core` | Matematika, noise, bilangan acak berbenih, teks dua bahasa | tidak ada |
| `World` | Definisi wilayah, pembuatan medan, air, permukaan, vegetasi | Core |
| `Physics` | *Aturan* gerak: kecepatan, stamina, terpeleset, jatuh, kewajaran | Core, World |
| `AI` | Kisi navigasi, behaviour tree, pilihan utilitas, perencana, satwa, warga, makhluk halus | World, Physics |
| `Gameplay` | Permainannya: `GameSession`, cerita, misi, ransel, cuaca, sutradara, berkas konten | AI |
| `Persistence` | Simpanan (SQLite) dan pengaturan (JSON) | Gameplay |
| `Networking` | Pesan dan klien co-op | Physics |
| `Server` | Server ASP.NET Core SignalR | Gameplay, Networking |
| `Renderer` | TypeScript: Three.js, Rapier, Web Audio, shader, dan aset game | tidak ada di .NET |
| `UI` | Layar Blazor, `GameHost`, jembatan ke renderer | semua di atas |
| `Desktop.WPF` | Jendela Windows | UI |
| `Desktop.Photino` | Jendela Linux dan macOS, bisa juga di Windows | UI |
| `Tools` | Membuat, memeriksa, mempratinjau, dan mengekspor wilayah | Gameplay |

Ada dua hal bernama fisika, dan itu disengaja. Rapier di renderer menjawab *di mana badan pemain berakhir*, setiap frame. `IndoWildHike.Physics` menyimpan aturan yang dibutuhkan game dan server co-op: seberapa cepat pendaki lelah dengan beban 15 kg boleh bergerak, dan apakah gerakan yang dilaporkan mungkin terjadi.

## Satu tick

`GameSession.Tick` menjalankan ini berurutan: membaca laporan, memajukan cuaca dan kondisi tubuh, memberi giliran berpikir kepada para tokoh, membiarkan sutradara memutuskan, memeriksa misi, lalu menulis snapshot. Ia tidak pernah menyentuh UI. Layar mendengarkan `GameHost.Changed` dan menggambar ulang dari keadaan sesi.

Satu sesi mengambil bilangan acak dari satu generator berbenih yang keadaannya ikut disimpan. Memuat simpanan berarti melanjutkan ekspedisi yang sama, termasuk dadunya.

## AI

| Teknik | Dipakai untuk |
|---|---|
| A* pada kisi 4 m, jalur lebih murah daripada semak | Semua yang berjalan |
| Behaviour tree | Rekan: bicara, menyusul, berkemah, duduk dekat api, mengikuti |
| Perencana berorientasi tujuan | Tugas kemah rekan: kayu → tungku → api |
| Skor utilitas | Sutradara memilih kejadian berikutnya |
| State machine | Satwa dan makhluk halus, yang butuh reaksi tegas dan mudah dibaca |
| Jadwal harian | Warga sepanjang hari |

Sutradara menilai setiap kemungkinan kejadian dari jam, tempat, ketegangan terakhir, kondisi pemain, pamali yang dilanggar, dan tingkat kengerian. Setelah itu ia menunggu satu sampai dua menit, lebih singkat saat lembah sedang gelisah. Tidak ada kejadian gaib yang bernilai di atas nol ketika kengerian dimatikan.

## Medan

`worlds/<wilayah>/region.json` menempatkan ketinggian, sungai, danau, jalur, dan tempat. `Tools bake` mengubahnya menjadi `terrain.iwh`:

1. Interpolasi ketinggian yang ditentukan, tambahkan punggungan dan tepi pegunungan.
2. Jalankan erosi hidrolik dengan 210.000 tetes air.
3. Potong air, pelataran, dan jalur paling akhir, supaya tempat yang ditentukan persis pada ketinggiannya.
4. Lukis enam permukaan dan sebar vegetasi menurut kemiringan, ketinggian, kelembapan, dan jarak ke jalur.

Hasilnya satu peta ketinggian 1025×1025 untuk 4 km², tertanam di assembly World. Byte yang sama menggerakkan simulasi, fisika, dan gambar.

## Rendering

- **Medan**: petak-petak dari satu kisi datar bersama per tingkat detail, dibentuk GPU dari peta ketinggian, dengan tepi menjuntai untuk menutup sambungan dan tekstur permukaan yang dibaurkan menurut ketinggian.
- **Vegetasi**: instanced; pohon jauh digambar sebagai satu bidang yang dipotret ke atlas saat memuat. Angin dihitung di vertex shader.
- **Cahaya**: langit dengan matahari, bulan, bintang, dan awan; satu peta bayangan yang mengikuti pemain per texel utuh; cahaya lingkungan dibuat ulang saat langit berubah.
- **Kabut**: kabut ketinggian per piksel dari satu rumus yang dipakai semua material, sehingga tidak ada yang tembus.
- **Pasca-proses**: ambient occlusion (Tinggi dan Ultra), bloom, tone mapping AgX, grading, SMAA. *Rendah* tanpa semuanya; grading pindah ke material.
- **Resolusi dinamis** menurunkan jumlah piksel saat gambar terlambat dan memulihkannya saat longgar.

WebGL 2 dipilih daripada WebGPU karena game harus berjalan di tiga web view berbeda (WebView2, WKWebView, dan WebKitGTK), dan WebGL 2 adalah yang dimiliki ketiganya.

## Co-op

Server memegang jam, cuaca, posisi, dan fakta yang ditemukan. Setiap klien mensimulasikan tubuh, ransel, satwa, dan makhluk halusnya sendiri. Server memeriksa setiap gerakan dengan `MovementRules` yang sama dengan game dan mengembalikan pendaki kalau gerakannya mustahil. Ia hanya menerima fakta yang ada di konten, dan rombongan yang kosong ditutup. Ekspedisi bersama tidak disimpan.

Tidak ada akun atau kata sandi: rombongan hanya dilindungi kode enam hurufnya. Pasang reverse proxy TLS di depan sebelum membuka server ke internet.

## Keputusan yang perlu diketahui

| Keputusan | Alasan |
|---|---|
| Tanpa Rust | Bagian yang berat ada di GPU dan di Rapier, yang memang Rust dalam bentuk WebAssembly. Satu tick C# penuh hanya sekitar 0,1 ms di prosesor laptop tahun 2017. Toolchain tambahan tidak memberi apa-apa. |
| Model tidak dikuantisasi | Corak bulu dihitung dari posisi vertex yang persis. Semua model hanya 17 MB di disk. |
| Audio disintesis oleh skrip | Tidak ada lisensi yang harus dilacak, dan setiap suara bisa dibuat ulang serta disetel. |
| Dialog tanpa model bahasa | Tidak dibutuhkan cerita ini. [PLAN.md](../../PLAN.md) menjelaskan syarat untuk menambahkannya. |
| `GameHost` berupa layanan scoped | Runtime JavaScript sebuah web view milik scope-nya. Singleton akan memegang runtime mati setelah dimuat ulang. |
