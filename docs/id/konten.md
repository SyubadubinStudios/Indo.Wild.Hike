# Konten dan aset

[English](../en/content.md) · [Kembali ke README](../../README.id.md)

## Isi cerita

Semua yang dibaca atau dikumpulkan pemain adalah JSON di `src/IndoWildHike.Gameplay/Content`:

| Berkas | Isi |
|---|---|
| `quests.json` | Tahap misi, syarat selesai, hadiah |
| `dialogue.json` | Percakapan: apa yang diucapkan, jawaban mana yang muncul kapan, apa yang berubah |
| `npcs.json` | Siapa mereka dan di mana mereka pada tiap jam |
| `story.json` | Foto Gema, petunjuk, catatan, kisah api unggun, celetukan rekan, akhir cerita |
| `items.json`, `recipes.json`, `skills.json`, `species.json` | Barang, resep, keahlian, catatan lapangan |
| `placements.json` | Benda di posisi tetap |

Cerita mengingat **fakta**: nama pendek seperti `reach.bridge` atau `karta.story`. Dialog dan misi menanyakan fakta lalu menetapkannya. Hanya itu bahasanya, dan karena itulah setiap langkah bisa diuji dan dibagikan dalam co-op.

Setelah mengubah sesuatu, periksa rujukan, jalur, tempat, dan berkas model:

```
dotnet run --project src/IndoWildHike.Tools -- validate lembah-kabut
```

## Wilayah baru

1. Salin `worlds/lembah-kabut/region.json` ke `worlds/<nama>/`, lalu ubah id, benih, ketinggian, sungai, danau, jalur, dan tempatnya.
2. `dotnet run --project src/IndoWildHike.Tools -c Release -- bake <nama>`
3. `dotnet run --project src/IndoWildHike.Tools -- preview <nama> peta.ppm` menggambar hasilnya.

Saat ini game selalu memuat `lembah-kabut`. Memilih wilayah termasuk tonggak berikutnya di [PLAN.md](../../PLAN.md).

## Model

Setiap model dibuat oleh skrip Python di `tools/blender`, tanpa jendela atau di Blender yang sedang terbuka lewat server MCP Blender:

```
blender --background --python tools/blender/build_all.py
```

| Skrip | Membuat |
|---|---|
| `characters.py`, `rig.py` | 13 orang dan 2 makhluk halus dengan satu kerangka, serta klip animasi bersama |
| `animals.py` | 8 satwa dengan kerangka dan gerak masing-masing |
| `plants.py`, `structures.py` | Pohon, semak, batu, rumah, jembatan, tempat keramat, perlengkapan |

Tokoh dan satwa punya dua tingkat detail. Warna vertex membawa warna kulit dan bulu, sedangkan alfanya membawa kekasaran, sehingga tokoh tidak membutuhkan tekstur. Dua aturan: jangan mengkuantisasi posisi vertex, karena corak dihitung darinya, dan hadapkan model ke −Y di Blender.

## Tekstur dan gambar

Gambar sumber ada di `assets/source`. `python tools/textures/build_textures.py` mengubah gambar permukaan menjadi tekstur tanpa sambungan beserta ketinggian dan normalnya.

Ketiga foto tahun 1979 diambil di dalam game sendiri lalu dituakan dengan `tools/textures/age_photos.py`. Kalau medan atau vegetasi di sekitarnya berubah, ambil ulang dari posisi di `story.json`.

## Suara

`python tools/audio/build_audio.py` menyintesis ke-40 suara: cuaca, air, satwa, langkah, dan musik bernuansa gamelan yang lapisannya berubah mengikuti ketegangan. Tambahkan nama untuk membuat yang itu saja.

## Lisensi dan kredit

**Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios**

| Karya | Asal | Lisensi |
|---|---|---|
| Mesh dasar manusia | Blender Studio, *Human Base Meshes* | CC0 |
| Potret, sketsa satwa, gambar utama, ikon, gambar sumber permukaan, ilustrasi di `docs/marketing/art` | Dibuat dengan GPT Image Flare lewat server MCP Rodin | Periksa ketentuan penyedianya sebelum rilis komersial |
| Semua model, animasi, suara, dan musik lainnya | Dibuat oleh skrip di repositori ini | Sama dengan repositori |
| Bricolage Grotesque, Plus Jakarta Sans | Pembuatnya masing-masing, lewat Fontsource | SIL Open Font License 1.1 |
| three.js | Pembuatnya | MIT |
| postprocessing | Pembuatnya | Zlib |
| N8AO | Pembuatnya | CC0 1.0 |
| Rapier | Pembuatnya | Apache 2.0 |
| Photino, paket SQLite, klien SignalR | Pembuatnya masing-masing | Lihat lisensi tiap paket |

Game ini sendiri memakai [lisensi MIT](../../LICENSE).

Lembah ini, warganya, dan peristiwanya fiktif. Satwanya nyata; sebagian besar dilindungi undang-undang, dan game ini tidak pernah membiarkanmu memburunya.
