# INDO WILD HIKE
## Game Design Document

**Tagline:** Explore the Untamed Indonesia  
**Genre:** Open-World Adventure, Survival, Exploration, Hiking Simulator, Action RPG, Mystery, Wildlife Simulation  
**Platform:** Windows, Linux, macOS; mobile melalui host tambahan  
**Technology:** Three.js + Blazor Hybrid + .NET 10 + WPF/WebView2 atau Photino.NET

## 1. Konsep Utama

Indo Wild Hike adalah game petualangan open-world 3D dengan target visual sinematik setara AAA, menghadirkan ekspedisi ke pegunungan, hutan, rawa, savana, pantai, kepulauan, kawasan pasir vulkanik, gua, dan desa atau bangunan terbengkalai di Indonesia. Dunia dipenuhi satwa, NPC lokal, mitologi, cuaca dinamis, serta aktivitas outdoor yang mendalam.

**Pilar:** eksplorasi, survival, petualangan, wildlife, misteri, crafting, pembangunan basecamp, interaksi sosial, fotografi, discovery, action opsional, dan simulasi alam.

## 2. Dunia Open World

Gunakan **Connected Open-World Regions**: beberapa kawasan besar dihubungkan lewat sistem perjalanan. Setiap kawasan memiliki bioma, flora-fauna, NPC, budaya, cuaca, quest, legenda, dan lokasi tersembunyi tersendiri.

| Komponen | Target jangka panjang |
|---|---|
| Kawasan awal | 12 |
| Kawasan ekspansi | 20+ |
| Luas per kawasan | 4–25 km² |
| Bioma | 15+ |
| Spesies satwa | 100+ |
| Jenis NPC | 150+ |
| Makhluk supernatural | 40+ |
| Lokasi rahasia | 200+ |
| Aktivitas outdoor | 30+ |

Angka ini target desain, bukan janji kapasitas engine.

## 3. Kawasan Petualangan

### Pegunungan
- **Semeru:** hutan gunung, Ranu Kumbolo, pasir vulkanik, sunrise, kabut, penyelamatan pendaki, misteri suara gamelan.
- **Rinjani:** Segara Anak, air panas, fishing, camping dan eksplorasi gua.
- **Kerinci:** hutan lebat, jejak harimau, jalur berlumpur dan penelitian satwa.
- **Jayawijaya:** ekspedisi dataran tinggi, panjat tebing, suhu rendah dan navigasi.

### Hutan tropis
- **Kalimantan:** orangutan, bekantan, beruang madu, macan dahan, enggang, canopy climbing, perjalanan sungai dan legenda Kuyang.
- **Sumatra:** harimau, gajah, tapir, siamang, rangkong, migrasi satwa dan misi konservasi.

### Rawa dan mangrove
Inspirasi Rawa Pening, rawa Papua, mangrove Kalimantan dan gambut Sumatra. Aktivitas: perahu, menembus lumpur, birdwatching, memancing, menghindari buaya dan investigasi cahaya misterius.

### Savana
- **Baluran:** banteng, rusa, merak, safari foto dan tracking.
- **Sumba:** bukit savana, kuda, desa tradisional, air terjun dan sunset photography.

### Pantai dan pulau
Raja Ampat, Kepulauan Seribu, Karimunjawa, Wakatobi, Pulau Weh dan Nusa Penida. Aktivitas: island hopping, snorkeling, diving, kayaking, fishing, kapal karam dan treasure hunting.

### Gurun dan lautan pasir
Lautan Pasir Bromo dan Gumuk Pasir Parangkusumo: sand trekking, sandboarding, off-road dan navigasi. Indonesia tidak memiliki gurun luas seperti Sahara.

### Abandoned places
Desa pascabencana, hotel tua, rumah sakit lama, pabrik, stasiun, benteng kolonial, mercusuar, tambang, terowongan, bunker dan gua. Gameplay: urban exploration, puzzle, dokumentasi sejarah dan investigasi paranormal.

## 4. Karakter

| Karakter | Latar belakang | Keunggulan |
|---|---|---|
| Arga | Pendaki profesional | Hiking dan stamina |
| Kirana | Wildlife photographer | Fotografi dan observasi |
| Bima | Survival expert | Crafting dan survival |
| Laras | Peneliti biologi | Identifikasi flora-fauna |
| Jaka | Explorer dan climber | Panjat tebing |
| Naya | Penyelam dan navigator | Eksplorasi laut |
| Raka | Paranormal investigator | Investigasi supernatural |
| Sari | Dokter lapangan | Pertolongan pertama |

Semua karakter dapat menjalankan aktivitas inti. Kustomisasi meliputi wajah, rambut, warna kulit, postur, pakaian, sepatu, tas, topi dan perlengkapan. Outfit memiliki efek kontekstual terhadap suhu, perlindungan dan mobilitas.

## 5. Core Gameplay Loop

**Persiapan → Ekspedisi → Eksplorasi → Penemuan → Tantangan → Survival → Kembali ke Basecamp → Upgrade → Ekspedisi Baru.**

Contoh: menerima misi danau tersembunyi, memilih companion, membeli perlengkapan, mempelajari peta, hiking, menghadapi hujan, membangun shelter, menemukan jejak satwa, bertemu NPC misterius, memecahkan puzzle, memotret danau, lalu kembali untuk reputasi dan reward. Dynamic Expedition Director membuat setiap perjalanan berbeda.

## 6. Hiking dan Navigasi

**Movement:** walking, jogging, sprinting, crouching, crawling, jumping, vaulting, climbing, sliding, swimming, diving dan rappelling.

**Terrain:** lumpur memperlambat, pasir menguras stamina, batu basah licin, lereng membutuhkan keseimbangan, sungai memiliki arus dan semak mengurangi visibilitas.

**Equipment:** trekking pole, headlamp, GPS, kompas, peta, sepatu gunung, raincoat, jaket, filter air, peluit darurat, first aid kit dan climbing rope.

**Mode navigasi:** Casual (minimap dan marker), Explorer (peta-kompas), Hardcore (landmark dan navigasi manual).

## 7. Camping dan Basecamp

Aktivitas: memilih lokasi, mendirikan tenda dan flysheet, menata sleeping bag, memasak, menyalakan lampu, mengamati bintang, berbagi cerita, memperbaiki gear dan tidur.

Api unggun mensimulasikan bahan bakar, cahaya, suhu, asap, angin dan risiko kebakaran; hanya tersedia pada lokasi aman dan diizinkan.

Basecamp permanen di zona khusus: tenda utama, gudang, workshop, dapur, research station, medical station, menara observasi, communication center, garage dan dock.

## 8. Wildlife Simulation dan Hunting

AI satwa memodelkan habitat, jadwal, makanan, air, perilaku sosial, teritorial, cuaca dan respons terhadap manusia. Contoh: harimau menjaga wilayah, orangutan mencari buah dan membangun sarang, komodo berpatroli dan berburu.

Interaksi: observasi, foto, rekam, tracking jejak, identifikasi suara, penelitian dan rescue.

**Hunting:** wildlife tracking, photo hunting, survival hunting pada skenario/zona legal dengan satwa yang tidak dilindungi atau fiktif, dan monster hunting. Satwa dilindungi bukan target perburuan.

## 9. Mitologi dan Supernatural

| Makhluk | Inspirasi | Gameplay |
|---|---|---|
| Kuntilanak | Jawa/Nusantara | Horror encounter |
| Pocong | Jawa | Night encounter |
| Genderuwo | Jawa | Forest mystery |
| Wewe Gombel | Jawa | Investigation |
| Kuyang | Kalimantan | Night pursuit |
| Leak | Bali | Supernatural quest |
| Palasik | Sumatra Barat | Mystery |
| Orang Bunian | Melayu/Sumatra | Hidden village |
| Banaspati | Jawa | Fire apparition |
| Jenglot | Cerita urban | Artifact mystery |
| Begu Ganjang | Batak | Paranormal investigation |
| Suanggi | Indonesia Timur | Horror quest |

Encounter dipicu lokasi, waktu, cuaca, quest dan tindakan pemain. Makhluk tidak selalu musuh; sebagian penjaga wilayah atau tokoh cerita. Fear/sanity opsional: suara, distorsi, kompas terganggu, bayangan dan respons companion. Intensitas: Off, Mild, Adventure Horror, Hardcore Horror.

## 10. NPC dan Companion AI

NPC kawasan gunung: pendaki, porter, ranger, pedagang, pemandu, SAR. Hutan: peneliti, konservasi, masyarakat lokal, fotografer. Pantai: nelayan, operator kapal, penyelam. Desa: kepala desa, pengrajin, petani, anak-anak, tetua adat, penjaga warung.

NPC memiliki jadwal, pekerjaan, relasi, dialog, memori interaksi dan respons reputasi. Hingga tiga companion AI offline dapat membantu navigasi, tenda, bahan, memasak, pertolongan pertama dan investigasi. Kepribadian: pemberani, penakut, humoris, rasional, spiritual atau pecinta alam.

## 11. Aktivitas Outdoor

- **Exploration:** hiking, trekking, caving, ruins exploration.
- **Climbing:** rock climbing, bouldering, rappelling, rope traversal; grip, stamina, anchor dan fall protection.
- **Water:** swimming, diving, kayaking, snorkeling.
- **Fishing:** memilih umpan dan spot, casting, bite, tension dan reeling; spesies sesuai habitat.
- **Cooking:** ikan bakar, nasi liwet, jagung bakar, sup ikan, sate, papeda, sagu; minigame suhu/waktu.
- **Survival:** foraging aman, pemurnian air, shelter, first aid.
- **Wildlife:** tracking, photography, birdwatching, penelitian.
- **Sports:** trail running, mountain biking, horseback riding.
- **Creative:** photo mode, videography, journaling.
- **Social:** group camping, trading, storytelling.

## 12. Dynamic Expedition Director

Event alami: hujan, badai, kabut, longsor, banjir, aktivitas vulkanik, pohon tumbang. Event satwa: migrasi, predator berburu, hewan terluka, spesies langka. Event manusia: pendaki tersesat, ekspedisi ilmiah, festival, SAR, perdagangan satwa ilegal, artefak. Event misteri: cahaya aneh, NPC menghilang, bangunan tidak terpetakan, jejak tak dikenal.

Event mempertimbangkan lokasi, waktu, cuaca, progres cerita, reputasi dan kondisi pemain, dengan beberapa solusi dan konsekuensi.

## 13. Quest dan Narasi

**Main Quest: The Lost Expedition.** Jurnal ekspedisi lama menuntun pemain ke situs kuno, fenomena alam, legenda lokal dan jejak organisasi penelitian misterius.

Side quest:
- The Missing Hiker: menyelamatkan pendaki sebelum cuaca buruk.
- The Last Orangutan: membantu peneliti menemukan satwa terluka.
- Whispers of the Forest: menyelidiki suara di Kalimantan.
- The Sunken Village: menjelajahi permukiman terendam.
- The Forgotten Lighthouse: memperbaiki mercusuar dan mengungkap sejarah.
- The Hidden Waterfall: mencari air terjun dari petunjuk warga.

## 14. Progression

Skill tree: Explorer (navigasi/peta), Survivalist (crafting/shelter), Naturalist (botani/tracking/foto), Adventurer (climbing/swimming/diving), Investigator (puzzle/artefak), Social (reputasi/negosiasi/companion).

Achievement: Seven Summits Explorer, Master Camper, Wildlife Photographer, Legendary Fisher, Cave Explorer, Nusantara Explorer, Ghost Hunter dan Conservation Hero.

## 15. Transportasi

Darat: sepeda gunung, motor trail, jeep 4x4, ATV dan kuda. Air: kano, kayak, perahu nelayan, speedboat dan kapal ekspedisi. Udara: helikopter misi khusus, paragliding dan drone survei. Kendaraan dibatasi berdasarkan kondisi kawasan.

## 16. Kamera dan Photo Mode

Third-person, first-person, cinematic, photo, drone, binocular dan underwater camera. Photo mode: depth of field, exposure, focal length, filter, preview waktu, framing satwa dan screenshot resolusi tinggi. Album ekspedisi menyimpan foto dan penemuan.

## 17. Cuaca dan Waktu

Clear, cloudy, rain, heavy rain, thunderstorm, fog, tropical storm, mountain frost dan volcanic ash. Cuaca memengaruhi visibilitas, suhu, stamina, perilaku satwa/NPC, terrain, level air dan suara. Siang-malam mengubah aktivitas NPC, satwa nokturnal dan peluang misteri.

## 18. Grafis AAA dan VFX

Target artistik: realistic cinematic open world, terinspirasi Red Dead Redemption 2, Death Stranding, The Forest, Sons of the Forest dan Microsoft Flight Simulator. Ini target kualitas, bukan jaminan performa Three.js.

Rendering: PBR, HDR lighting, cascaded shadows, SSAO, SSR, volumetric fog, atmospheric scattering, dynamic clouds, water shaders, terrain blending, GPU instancing, wind animation, anti-aliasing, color grading dan cinematic DOF.

VFX: hujan, percikan air, air terjun, debu, lumpur, asap, bara, kunang-kunang, daun, jejak kaki, petir, lava dan supernatural effects.

Vegetasi: LOD pohon, GPU-instanced grass, gerak angin, reaksi terhadap karakter, biome blending. Air: sungai, danau, laut, rawa, foam, refraction dan underwater fog.

## 19. AI Architecture

| Sistem | Fungsi |
|---|---|
| Wildlife AI | Ekologi dan perilaku satwa |
| NPC AI | Rutinitas dan interaksi manusia |
| Companion AI | Pendamping pemain |
| Monster AI | Encounter supernatural |
| Expedition Director | Event dinamis |
| Navigation AI | Pathfinding |
| Dialogue AI | Percakapan kontekstual |
| Ecosystem AI | Simulasi lingkungan |

Teknik: Behavior Trees, Utility AI, FSM, navmesh, GOAP dan local LLM opsional. Dialog AI dibatasi lore, identitas NPC dan state quest.

## 20. Technology Stack

| Layer | Teknologi |
|---|---|
| Rendering | Three.js, WebGL2, WebGPU jika didukung |
| Gameplay core | C# / .NET 10 |
| UI | Blazor / Razor Components |
| Windows desktop | WPF + WebView2 |
| Cross-platform desktop | Photino.NET |
| Physics | Rapier JavaScript |
| Audio | Web Audio API |
| Data/save | JSON, SQLite, .NET |
| Multiplayer | ASP.NET Core + SignalR |
| Assets | glTF/GLB, KTX2, Meshopt, Draco |
| Offline AI | C# Behavior Trees |

WPF hanya untuk Windows. Photino memerlukan integrasi host Razor/Blazor khusus yang harus diuji. Mobile memerlukan host tambahan seperti .NET MAUI Blazor Hybrid.

### Struktur Solusi

```text
IndoWildHike/
├── src/
│   ├── IndoWildHike.Core/
│   ├── IndoWildHike.Gameplay/
│   ├── IndoWildHike.World/
│   ├── IndoWildHike.AI/
│   ├── IndoWildHike.Physics/
│   ├── IndoWildHike.Networking/
│   ├── IndoWildHike.Persistence/
│   ├── IndoWildHike.Renderer/
│   │   ├── threejs/
│   │   ├── shaders/
│   │   ├── terrain/
│   │   ├── vegetation/
│   │   ├── water/
│   │   ├── weather/
│   │   └── vfx/
│   ├── IndoWildHike.UI/
│   ├── IndoWildHike.Desktop.WPF/
│   ├── IndoWildHike.Desktop.Photino/
│   ├── IndoWildHike.Server/
│   └── IndoWildHike.Tools/
├── assets/
├── worlds/
└── tools/
```

## 21. Engine dan Performa

C# menangani quest, inventory, stats, survival, AI tingkat tinggi, save dan multiplayer state. JavaScript/TypeScript menangani rendering, animasi, kamera, VFX, input sampling, fisika dan scene. Blazor menangani menu, inventory, peta, jurnal, crafting, settings dan kustomisasi.

Optimasi: chunk streaming, frustum/occlusion culling, hierarchical LOD, GPU instancing, texture streaming, pooling, async loading dan spatial partitioning. Hindari JS interop untuk ribuan transform tiap frame; batch pesan state.

**Target benchmark:** high-end PC 1440p/60 FPS, mid-range 1080p/60, low-end 1080p/30, Linux/macOS 1080p/30–60. Semua perlu diuji di hardware nyata.

## 22. Offline dan Multiplayer

Single-player offline memiliki NPC dan companion AI serta save lokal. Cooperative multiplayer menargetkan 2–4 pemain: shared camp, climbing, survival, rescue dan photo challenge. Mode expedition: mountain, jungle, island, paranormal dan wildlife. Multiplayer menggunakan otoritas server untuk state bersama.

## 23. Fitur Pembeda

1. **Living Expedition Journal:** otomatis merekam rute, foto, satwa, NPC, cuaca dan penemuan.
2. **Dynamic Lost World:** gua terbuka ketika air surut, desa misterius muncul dalam quest, air terjun ditemukan lewat petunjuk.
3. **Expedition Rival System:** kelompok penjelajah lain bersaing atau bekerja sama dalam kontrak dan penemuan.
4. **Legendary Discovery:** spesies langka, artefak, gua, situs sejarah, fenomena dan makhluk legenda.
5. **Campfire Stories:** cerita rakyat dari companion memicu quest misteri.
6. **Preparation Matters:** berat tas, air, perlengkapan dan pilihan companion memengaruhi ekspedisi.
7. **Discovery Without Combat:** stealth, investigasi, observasi, puzzle, negosiasi, pelarian dan interaksi lingkungan.

## 24. Game Modes

Story Adventure, Free Exploration, Survival, Hardcore Survival, Wildlife Photographer, Paranormal Explorer, Peaceful Hiking, Expedition Co-op, Creative Camp dan Challenge Mode.

## 25. Roadmap

| Fase | Estimasi | Hasil |
|---|---|---|
| Technical Foundation | 2–3 bulan | .NET, Three.js, Blazor, WPF/Photino, controller, terrain, save |
| Playable Prototype | 3–4 bulan | Satu kawasan, hiking, camping, inventory, cuaca, satwa/NPC dasar |
| Vertical Slice | 4–6 bulan | Kawasan polished, 2–3 karakter, 10–15 satwa, 5–10 NPC, 2–3 makhluk, companion, VFX |
| Alpha | 6–12 bulan | Beberapa kawasan, progression, cerita, basecamp, optimasi |
| Beta/Release | Tergantung hasil uji | Multiplayer, balancing, accessibility, QA, lokalisasi |

Estimasi merupakan asumsi dan sangat dipengaruhi ukuran tim, aset, serta kualitas target.

## 26. Lima Prioritas Utama

1. **Indonesia Living Wilderness:** satwa, NPC, cuaca dan ekosistem saling memengaruhi.
2. **Adventure + Mystery:** petualangan dapat berubah menjadi investigasi; horror opsional.
3. **Deep Outdoor Activities:** hiking, camping, climbing, fishing dan cooking interaktif.
4. **Smart AI Companions:** pendamping membantu, bercanda dan bereaksi terhadap dunia.
5. **Cinematic Expedition Experience:** visual, audio, animasi, cuaca dan cerita mendukung pengalaman.

## 27. MVP yang Direkomendasikan

**Lokasi:** kawasan fiktif terinspirasi hutan-pegunungan Jawa Barat.  
**Ukuran:** 2–4 km².  
**Karakter:** Arga dan Kirana.  
**NPC:** 10 tipe.  
**Satwa:** 8 spesies.  
**Supernatural:** 2 jenis.  
**Aktivitas:** hiking, camping, fishing, cooking, wildlife photography, exploration, basic climbing, mystery investigation.  
**Target pengalaman:** 60–90 menit dengan variasi cuaca, jalur, event dan hasil quest.

### Ekspedisi MVP: Misteri Lembah Kabut

Seorang fotografer hilang di pegunungan. Pemain melewati hutan bambu, menyeberangi sungai, mengamati satwa, mendirikan tenda, menghadapi hujan malam, menemukan kamera, mengikuti petunjuk ke desa terbengkalai, mengalami fenomena supernatural, menyelamatkan fotografer dan mengungkap misteri. Berbagai pendekatan menghasilkan ending berbeda.

## 28. Visi Akhir

Indo Wild Hike memadukan perjalanan dan traversal ala Death Stranding, dunia hidup ala Red Dead Redemption 2, survival ala The Forest, misteri ala Firewatch, discovery ala Subnautica, investigasi ala Phasmophobia dan inspirasi bentang alam ala Microsoft Flight Simulator, dengan identitas utama alam, budaya, satwa dan legenda Indonesia.

> **Setiap perjalanan harus menghasilkan cerita baru.** Pemain mungkin berangkat untuk menikmati sunrise, tetapi pulang membawa kisah tentang badai, satwa langka, pendaki misterius atau tempat tersembunyi.

**Catatan produksi:** Prioritaskan satu kawasan berkualitas tinggi. Tantangan terbesar untuk visual AAA adalah aset, animasi, streaming, vegetasi, lighting, VFX, dan integrasi rendering .NET, bukan sekadar shader.
