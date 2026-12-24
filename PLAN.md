# Plan / Rencana

*Bahasa Indonesia di bawah · [Jump to Bahasa Indonesia](#bahasa-indonesia)*

**Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios**

## English

The order follows one rule from the [design document](solution-design.md): one excellent region before many average ones. What is done and what has been checked is in [Progress.md](Progress.md).

### 0.1 Valley of Mist: done

The recommended MVP: a 4 km² region, Arga and Kirana, ten kinds of villagers, eight species, two spirits, the full expedition with three endings, co-op, two languages.

### 0.2 Proven everywhere

The game is finished on one laptop. Before adding more, prove it on others.

- [x] Installers for Windows, Linux and macOS, licence file, social media kit
- [ ] Run and fix the Linux and macOS packages on real machines; decide on paid certificates for Windows and macOS
- [ ] Measure mid-range and high-end graphics cards against the targets: 1080p at 60 and 1440p at 60 fps
- [ ] Play-test with people who have never seen it: time to the first campfire, where they get lost, when they are truly scared
- [ ] Mix the sound with good speakers and with headphones
- [ ] Remappable keys, colour-blind check of the clouds and the cooking bar, screen reader pass over menus
- [ ] Crash reports kept on the player's computer

### 0.3 A richer valley

- [ ] More life in Cikabut: children, market morning, gardening, voices
- [ ] Weather with consequences: fallen trees, a flooded crossing, small landslides that change the route
- [ ] A rival group of explorers who want the gong and can be outwitted, reported or persuaded
- [ ] Binoculars, animal tracks to follow, sound recording for the journal
- [ ] Rope work: anchors, rappelling, helping your companion up
- [ ] Recorded voices in Indonesian and Sundanese

### 0.4 A second region: Rawa Pening

A swamp of floating islands: boats, mud, birdwatching, crocodiles to avoid, lights over the water.

- [ ] Region selection, and progress that travels between regions
- [ ] Load terrain and models region by region, compress textures as KTX2
- [ ] Boats with real water behaviour
- [ ] Bima and Laras as playable hikers

### 0.5 Basecamp

- [ ] A permanent camp that grows: kitchen, workshop, research post, medical post
- [ ] Up to three companions with different temperaments
- [ ] Co-op expeditions that can be saved and resumed
- [ ] Modes: peaceful hiking, survival, wildlife photographer, paranormal

### Later

Semeru, Rinjani and the savanna of Baluran; then coast and islands with diving. Vehicles come with the regions that need them.

### Ideas under conditions

| Idea | Add it when |
|---|---|
| Conversations by a local language model | It runs offline beside the game on a mid-range PC, stays within a character's knowledge and the current facts, and the written dialogue remains the default |
| WebGPU | All three web views support it without flags |
| Rust library | A profile shows a hot path that C# and Rapier cannot handle |
| Quantised models | Total model size becomes a download problem; coat patterns must then move to a separate attribute |

### Risks

| Risk | Answer |
|---|---|
| Web views differ between systems | WebGL 2 only, one renderer, build on all three systems in CI |
| Integrated graphics | Low preset, dynamic resolution, budgets per preset in one table |
| Respect for living beliefs and communities | Fictional places, taboos treated as wisdom, no spirit as a trophy; ask Sundanese readers to review the text before a public release |
| Artwork made with AI assistance | Declared in the credits; replaceable file by file |

---

## Bahasa Indonesia

Urutannya mengikuti satu aturan dari [dokumen desain](solution-design.md): satu wilayah yang sangat baik sebelum banyak wilayah yang biasa saja. Apa yang sudah selesai dan sudah diperiksa ada di [Progress.md](Progress.md).

### 0.1 Lembah Kabut: selesai

MVP yang direkomendasikan: wilayah 4 km², Arga dan Kirana, sepuluh jenis warga, delapan satwa, dua makhluk halus, ekspedisi lengkap dengan tiga akhir, co-op, dua bahasa.

### 0.2 Terbukti di mana saja

Game ini selesai di satu laptop. Sebelum ditambah, buktikan dulu di komputer lain.

- [x] Installer untuk Windows, Linux, dan macOS, berkas lisensi, bahan media sosial
- [ ] Jalankan dan perbaiki paket Linux dan macOS di mesin sungguhan; putuskan soal sertifikat berbayar untuk Windows dan macOS
- [ ] Ukur kartu grafis menengah dan atas terhadap target: 1080p 60 fps dan 1440p 60 fps
- [ ] Uji main dengan orang yang belum pernah melihatnya: waktu sampai api unggun pertama, di mana mereka tersesat, kapan mereka benar-benar takut
- [ ] Setel campuran suara dengan speaker bagus dan dengan headphone
- [ ] Tombol yang bisa diatur ulang, pemeriksaan buta warna untuk awan dan bilah memasak, pembaca layar di menu
- [ ] Laporan galat yang disimpan di komputer pemain

### 0.3 Lembah yang lebih kaya

- [ ] Cikabut lebih hidup: anak-anak, pagi hari pasar, berkebun, suara
- [ ] Cuaca yang berakibat: pohon tumbang, penyeberangan banjir, longsor kecil yang mengubah rute
- [ ] Kelompok penjelajah saingan yang mengincar gong dan bisa diakali, dilaporkan, atau dibujuk
- [ ] Teropong, jejak satwa untuk diikuti, rekaman suara untuk jurnal
- [ ] Kerja tali: jangkar, rappelling, membantu rekan naik
- [ ] Rekaman suara dalam Bahasa Indonesia dan Sunda

### 0.4 Wilayah kedua: Rawa Pening

Rawa dengan pulau terapung: perahu, lumpur, pengamatan burung, buaya yang harus dihindari, cahaya di atas air.

- [ ] Pemilihan wilayah, dan kemajuan yang terbawa antarwilayah
- [ ] Muat medan dan model per wilayah, kompresi tekstur KTX2
- [ ] Perahu dengan perilaku air yang meyakinkan
- [ ] Bima dan Laras sebagai pendaki yang bisa dimainkan

### 0.5 Basecamp

- [ ] Kemah tetap yang berkembang: dapur, bengkel, pos riset, pos medis
- [ ] Sampai tiga rekan dengan watak berbeda
- [ ] Ekspedisi co-op yang bisa disimpan dan dilanjutkan
- [ ] Mode: mendaki santai, survival, fotografer satwa, paranormal

### Nanti

Semeru, Rinjani, dan savana Baluran; setelah itu pantai dan pulau dengan penyelaman. Kendaraan hadir bersama wilayah yang membutuhkannya.

### Gagasan bersyarat

| Gagasan | Ditambahkan kalau |
|---|---|
| Percakapan oleh model bahasa lokal | Berjalan tanpa internet bersama game di PC menengah, terbatas pada pengetahuan tokoh dan fakta saat itu, dan dialog tertulis tetap menjadi bawaan |
| WebGPU | Ketiga web view mendukungnya tanpa pengaturan khusus |
| Pustaka Rust | Hasil profil menunjukkan bagian berat yang tidak sanggup ditangani C# dan Rapier |
| Kuantisasi model | Ukuran model menjadi masalah unduhan; corak bulu harus dipindahkan ke atribut tersendiri |

### Risiko

| Risiko | Jawaban |
|---|---|
| Web view berbeda di tiap sistem | Hanya WebGL 2, satu renderer, build di ketiga sistem lewat CI |
| Grafis bawaan | Kualitas Rendah, resolusi dinamis, anggaran per tingkat dalam satu tabel |
| Menghormati kepercayaan dan masyarakat yang hidup | Tempat rekaan, pamali diperlakukan sebagai kearifan, makhluk halus bukan piala; minta pembaca Sunda meninjau teks sebelum rilis umum |
| Gambar dengan bantuan AI | Dinyatakan di kredit; bisa diganti berkas demi berkas |
