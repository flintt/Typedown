# Panduan kirim ke ponsel

Typedown dapat mengirim dokumen Markdown yang sedang Anda sunting ke ponsel untuk dibaca. PC yang melakukan penataan huruf (rumus, Mermaid dan diagram lainnya, penyorotan kode), sedangkan ponsel hanya menampilkan hasilnya. Jadi yang Anda baca di ponsel sama dengan hasil ekspor dari PC, dan dokumen bisa dibaca tanpa internet setelah diterima. Aplikasi ponsel hanya untuk membaca; tidak bisa menyunting.

Saat ini aplikasi ponsel hanya tersedia dalam bahasa Inggris dan Mandarin, jadi tombol-tombolnya ditulis dalam bahasa Inggris di sini.

## Persiapan

1. Pasang aplikasi **Typeleaf Markdown** di ponsel (Android 8.0 atau lebih baru). Tempat mendapatkannya (Google Play atau langsung APK): https://typeleaf.uk/phone
2. Di PC, buka Typedown dan pilih **File → Ekspor → Membaca di ponsel…**: sebuah jendela menampilkan kode QR.
3. Di aplikasi ponsel, pilih **Scan pairing code** (Pindai kode pemasangan) lalu pindai kode QR di PC. Setelah ponsel menyatakan PC sudah ditambahkan dan jendela di PC menunjukkan ponsel telah ditambahkan, semuanya siap.

Kode QR adalah kunci kotak masuk PC ini: kode disembunyikan setelah sekitar satu menit (**Kode baru** menampilkannya lagi) dan hanya berlaku sekali, selama 10 menit. Jangan mengambil tangkapan layarnya atau mengirimkannya kepada siapa pun.

### Jika ponsel tidak bisa memindai kode

- **Kode pemasangan**: di jendela **Membaca di ponsel…** pada PC, pilih **Tidak bisa memindai? Gunakan kode pemasangan**; jendela menampilkan 8 huruf (misalnya `KQPM-TXRD`). Di ponsel, pilih **Enter pairing code** (Masukkan kode pemasangan) dan ketik huruf-huruf itu (huruf besar atau kecil sama saja; tanda hubung boleh dihilangkan). Kode pemasangan hanya berlaku sekali, selama 10 menit; satu kali salah ketik membuatnya hangus, dan Anda perlu mengambil kode baru di PC. Biarkan jendela di PC tetap terbuka selama pemasangan.
- **Paste pairing text** (Tempel teks pemasangan): teks dari kode QR juga bisa dikirim ke ponsel dengan cara lain, lalu ditempel melalui **Paste pairing text**.

Satu PC dapat menambahkan beberapa ponsel, dan satu ponsel dapat menambahkan beberapa PC (maksimal 8 perangkat per kotak masuk, termasuk PC-nya).

## Mengirim

- Dengan dokumen terbuka, pilih **File → Ekspor → Kirim ke ponsel**, atau ikon ponsel di bilah status (ikon berubah menjadi lingkaran berputar selama pengiriman). Kartu di kanan atas memberi tahu bahwa dokumen sedang dikirim, lalu menampilkan hasilnya.
- Mengirim dokumen yang sama lagi akan memperbaruinya di ponsel, dan ponsel menyimpan versi sebelumnya (**Previous version** (Versi sebelumnya) di menu dokumen).
- **Gambar**: gambar di samping dokumen dan di tempat lain di PC ini ikut terkirim (maksimal 8 MB per gambar, sekitar 9 MB total; gambar yang melebihi batas dilewati dan hasilnya akan menyebutkannya). Gambar dari web tidak dikemas, dan ponsel tidak memuatnya sampai Anda memilih **Load web pictures** (Muat gambar web) di menu pembaca.
- **Dokumen baru yang belum disimpan** juga bisa dikirim; mengirimnya lagi selama dokumen masih terbuka akan memperbarui dokumen yang sama.

## Menerima dan membaca di ponsel

- **Menerima**: ponsel memeriksa dokumen baru saat Anda membuka aplikasi atau kembali ke aplikasi, dan saat Anda menarik daftar ke bawah.
- **Daftar**: yang terbaru di atas, favorit paling atas; cari judul, PC, nama file, dan isi teks; geser ke kiri untuk menghapus (bisa **Undo** (Urungkan)); menu setiap dokumen berisi **Favourite** (Favorit), **Previous version** (Versi sebelumnya), **Share Markdown** (Bagikan Markdown), dan **Delete** (Hapus).
- **Membaca**: bilah atas bergeser hilang saat Anda menggulir ke bawah dan muncul lagi saat Anda menggulir ke atas atau mengetuk teks; bilah ini berisi daftar isi dan menu. Pengaturan baca mengatur ukuran teks, jarak baris, dan tema (sistem, terang, gelap, sepia). Ketuk gambar untuk melihatnya layar penuh dan cubit untuk memperbesar; tautan web dibuka di peramban ponsel. Dokumen dibuka kembali di posisi terakhir Anda membaca.

## Privasi dan keamanan

- Dokumen dienkripsi di PC dengan kunci yang dibuat secara acak (AES-256-GCM) dan melewati relay Typeleaf, yang hanya menyimpan teks terenkripsi dan tidak dapat membacanya; Anda tidak perlu membuat akun.
- Relay menghapus teks terenkripsi segera setelah semua ponsel menerimanya; yang tidak diambil dihapus setelah 3 sampai 15 hari, tergantung kuota.
- Kunci, token, dan dokumen tetap berada di PC dan ponsel; data di ponsel tidak ikut dalam cadangan sistem. **App lock** (Kunci aplikasi) di aplikasi ponsel meminta kunci layar ponsel saat aplikasi dibuka dan menyembunyikan isinya dari daftar aplikasi terbaru dan tangkapan layar.

## Menghapus dan menambahkan kembali

- **Menghapus ponsel di PC**: pilih **Hapus** di samping ponsel tersebut di **Membaca di ponsel…**. PC mengganti kunci dan mengirim kunci baru ke ponsel lainnya; ponsel yang dihapus tidak bisa membaca apa pun yang dikirim setelahnya. Daftar di ponsel itu akan menyebutkan bahwa PC telah menghapusnya; pindai kode baru untuk menambahkannya lagi.
- **Menghapus PC di ponsel**: **Settings → PCs → Remove** (Pengaturan → PC → Hapus): ponsel berhenti menerima dari PC itu.

## Kuota

- **Gratis**: satu kotak masuk menampung hingga 5 MB yang belum diambil, disimpan hingga 3 hari; satu dokumen (termasuk gambar) maksimal 2 MB setelah dienkripsi; hingga 20 dokumen per hari. Pengguna Typedown juga dapat memakai tingkat ini.
- **Pro**: 25 MB, disimpan 7 hari; satu dokumen maksimal 10 MB; hingga 100 per hari.
- **Store Plus** (segera hadir): 50 MB, disimpan 15 hari; satu dokumen maksimal 25 MB; hingga 200 per hari.
- **Selama masa uji** (sampai akhir 2026) semua orang mendapat setidaknya kuota Pro.
- Mengirim dan menerima memerlukan jaringan; membaca dokumen yang sudah diterima tidak.

## Pemecahan masalah

- **Kode sudah dipakai atau kedaluwarsa**: tampilkan kode QR baru atau ambil kode pemasangan baru di PC.
- **Ponsel menyatakan sebuah PC telah menghapusnya**: tampilkan kode QR lagi di PC itu dan pindai.
- **Tidak ada yang masuk**: tarik daftar ke bawah untuk memeriksa lagi; jika masih tidak ada, pastikan PC menyatakan dokumen sudah terkirim dan ponsel ini masih ada di daftar **Membaca di ponsel…** pada PC.
- **Ponsel menyatakan beberapa dokumen memerlukan pembaruan aplikasi**: PC menggunakan format yang lebih baru; perbarui aplikasi ponsel.
- **PC menyatakan sedang menyelesaikan penggantian kunci setelah menghapus ponsel**: kunci baru belum bisa dikirim; pengiriman menunggu sampai kunci terkirim, dan dicoba lagi saat online.
- **PC menyatakan data pemasangannya hilang dan menawarkan untuk memulai dari awal**: kunci kotak masuk yang tersimpan di PC ini tidak dapat dibaca; setelah **Mulai dari awal**, tambahkan kembali ponsel Anda.
