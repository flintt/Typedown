# Panduan kirim ke ponsel

Typedown dapat mengirim dokumen Markdown yang sedang Anda sunting ke ponsel untuk dibaca. PC yang melakukan penataan huruf (rumus, Mermaid dan diagram lainnya, penyorotan kode), sedangkan ponsel hanya menampilkan hasilnya. Jadi yang Anda baca di ponsel sama dengan hasil ekspor dari PC, dan dokumen bisa dibaca tanpa internet setelah diterima. Aplikasi ponsel hanya untuk membaca; tidak bisa menyunting.

Saat ini aplikasi ponsel hanya tersedia dalam bahasa Inggris dan Mandarin, jadi tombol-tombolnya ditulis dalam bahasa Inggris di sini.

## Persiapan

1. Pasang aplikasi **Typeleaf Markdown** di ponsel (Android 8.0 atau lebih baru). Tempat mendapatkannya (Google Play atau langsung APK): https://typeleaf.uk/phone
2. Di PC, buka Typedown dan pilih **File → Ekspor → Membaca di ponsel…**. Jika belum ada ponsel yang ditambahkan, jendela langsung masuk ke **Tambahkan ponsel** dan menampilkan kode QR (kode kecil di bawahnya hanya membuka halaman unduhan aplikasi; bukan untuk pemasangan). Jika sudah ada ponsel yang ditambahkan, jendela menampilkan daftarnya terlebih dahulu; **Tambahkan ponsel** menampilkan kode QR.
3. Di aplikasi ponsel, pilih **Scan pairing code** (Pindai kode pemasangan) lalu pindai kode QR di PC. Setelah ponsel menyatakan PC sudah ditambahkan dan jendela di PC menunjukkan ponsel telah ditambahkan, semuanya siap.

Kode QR adalah kunci kotak masuk PC ini: kode disembunyikan setelah sekitar satu menit (**Tampilkan kode QR baru** menampilkan kode lain) dan hanya berlaku sekali, selama 10 menit. Jangan mengambil tangkapan layarnya atau mengirimkannya kepada siapa pun. Kode QR dan kode pemasangan ditampilkan satu per satu, dan tautan di bawahnya untuk beralih; **Batal** kembali ke daftar ponsel.

### Jika ponsel tidak bisa memindai kode

- **Kode pemasangan**: di jendela **Membaca di ponsel…** pada PC, pilih **Tidak bisa memindai? Gunakan kode pemasangan**; kode QR digantikan oleh 8 huruf, misalnya `KQPM-TXRD` (**Gunakan kode QR saja** untuk kembali). Di ponsel, pilih **Enter pairing code** (Masukkan kode pemasangan) dan ketik huruf-huruf itu (huruf besar atau kecil sama saja; tanda hubung boleh dihilangkan). Kode pemasangan hanya berlaku sekali, selama 10 menit; satu kali salah ketik membuatnya hangus, dan Anda perlu mengambil kode baru di PC. Biarkan jendela di PC tetap terbuka selama pemasangan.
- **Paste pairing text** (Tempel teks pemasangan): teks dari kode QR juga bisa dikirim ke ponsel dengan cara lain, lalu ditempel melalui **Paste pairing text**.

Satu PC dapat menambahkan beberapa ponsel, dan satu ponsel dapat menambahkan beberapa PC (maksimal 8 perangkat per kotak masuk, termasuk PC-nya). Ikon pensil di samping ponsel dalam daftar dipakai untuk memberinya nama (hanya disimpan di PC ini).

### Mengirim lewat penyimpanan awan sendiri

Sebagai ganti relay bawaan, Anda dapat memakai penyimpanan WebDAV sendiri (Nextcloud, NAS, Jianguoyun, dan lain-lain) atau penyimpanan yang kompatibel dengan S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS, dan lain-lain):

1. Di **Pengaturan → Penyimpanan awan**, pilih **Tambahkan penyimpanan awan…**, isi nama, alamat, nama pengguna, dan kata sandi (untuk S3: endpoint, wilayah, dan kunci akses), pilih **Uji koneksi**, lalu **Simpan**. Kata sandi dan kunci disimpan di PC ini, dienkripsi untuk akun Windows Anda; menghapus koneksi di halaman itu tidak menghapus apa pun di penyimpanan.
2. Di **Membaca di ponsel…**, pilih **Ubah…** di bagian atas, pilih penyimpanan itu di bawah **Ke mana dokumen dikirim**, isi folder untuk kotak masuk ponsel (untuk S3, juga bucket-nya) – sebaiknya ponsel memakai kredensial lain – lalu pilih **Simpan dan gunakan**. Jika belum ada penyimpanan yang ditambahkan, **Tambahkan penyimpanan awan…** membuka halaman pengaturan, dan setelah penyimpanan ditambahkan, **Kembali ke Membaca di ponsel** untuk melanjutkan.
3. Saat menambahkan ponsel, Anda diminta membuat frasa sandi kode QR terlebih dahulu (minimal 6 karakter), lalu memilih **Tampilkan kode QR**; setelah memindai, ketik frasa sandi yang sama di ponsel. Kodenya rapat: jika ponsel tidak bisa membacanya, **Tampilkan lebih besar** (atau klik kodenya) membuat kode memenuhi jendela; klik di mana saja atau tekan Esc untuk menutupnya.

Sebagian layanan membatasi jumlah permintaan (akun gratis Jianguoyun sekitar 600 per 30 menit) dan untuk sementara menjawab 503 jika batas itu terlampaui. PC memeriksa ada tidaknya ponsel baru setiap 5 detik, hanya selama kode QR atau kode pemasangan ditampilkan; jika mendapat 503, PC berhenti memeriksa, menjelaskan alasannya di bagian atas jendela, dan beberapa menit kemudian bisa dipakai lagi.

## Mengirim

- Dengan dokumen terbuka, pilih **File → Ekspor → Kirim ke ponsel**, atau ikon ponsel di bilah status (ikon berubah menjadi lingkaran berputar selama pengiriman). Kartu di kanan atas memberi tahu bahwa dokumen sedang dikirim, lalu menampilkan hasilnya.
- Mengirim dokumen yang sama lagi akan memperbaruinya di ponsel, dan ponsel menyimpan versi sebelumnya (**Previous version** (Versi sebelumnya) di menu dokumen).
- **Gambar**: gambar di samping dokumen dan di tempat lain di PC ini ikut terkirim (maksimal 8 MB per gambar, sekitar 9 MB total; gambar yang melebihi batas dilewati dan hasilnya akan menyebutkannya). Gambar dari web tidak dikemas, dan ponsel tidak memuatnya sampai Anda memilih **Load web pictures** (Muat gambar web) di menu pembaca.
- **Dokumen baru yang belum disimpan** juga bisa dikirim; mengirimnya lagi selama dokumen masih terbuka akan memperbarui dokumen yang sama.

### Beberapa sekaligus

- **Seret ke area penyuntingan**: seret satu atau beberapa file Markdown atau teks (atau sebuah folder: file yang langsung ada di dalamnya) dari File Explorer atau bilah samping ke area penyuntingan. Dua area muncul di sana, **Buka** dan jalur **Kirim ke ponsel** di sepanjang bagian bawahnya; area yang berada di bawah penunjuk menyala. Jika dilepas di **Kirim ke ponsel**, file masuk ke kartu lebih dulu, tidak pernah langsung ke ponsel; jika dilepas di **Buka**, file dibuka seperti biasa.
- **Beberapa di bilah samping**: Ctrl+klik memilih file satu per satu, Shift+klik serangkaian file berurutan; klik kanan salah satunya lalu pilih **Kirim n dokumen ke ponsel…**.
- **Kartu**: setiap dokumen dengan nama dan ukurannya. Masing-masing diperiksa dulu (ditata, gambar dikemas), dan Kirim siap setelah semuanya siap; dokumen yang tidak bisa dikirim tampil redup beserta alasannya (terlalu besar, tidak bisa dibaca, melebihi batas ukuran per dokumen atau jumlah hari ini). Lewat relay, kartu juga menyebutkan berapa di antaranya yang bisa dikirim. Dokumen dengan perubahan yang belum disimpan dikirim apa adanya seperti di editor. Jika ada dua ponsel atau lebih, centang ponsel tujuannya. Pilih **Kirim n**.
- **Selama pengiriman**: dokumen ditata dan dikirim di latar belakang, satu per satu, tanpa berpindah tab, dan Anda tetap bisa menyunting. Bilah status menampilkan "Mengirim 2/5" di samping ikon ponsel, dengan tombol untuk menghentikannya. Setelah selesai, sebuah pemberitahuan mencantumkan setiap hasil; **Kirim ulang n yang belum terkirim** mengirim sisanya. Menutup jendela terakhir saat pengiriman berlangsung akan menanyakan dulu: tetap mengirim, atau berhenti dan menutup.
- Hingga 20 sekaligus: jika lebih dari 20 yang dilepas, tidak ada yang dikirim, jadi lepaskan dalam kelompok yang lebih kecil. File yang bukan Markdown atau teks dilewati.

## Menerima dan membaca di ponsel

- **Menerima**: ponsel memeriksa dokumen baru saat Anda membuka aplikasi atau kembali ke aplikasi, dan saat Anda menarik daftar ke bawah.
- **Daftar**: yang terbaru di atas, favorit paling atas; cari judul, PC, nama file, dan isi teks; geser ke kiri untuk menghapus (bisa **Undo** (Urungkan)); menu setiap dokumen berisi **Favourite** (Favorit), **Previous version** (Versi sebelumnya), **Share Markdown** (Bagikan Markdown), dan **Delete** (Hapus).
- **Membaca**: bilah atas bergeser hilang saat Anda menggulir ke bawah dan muncul lagi saat Anda menggulir ke atas atau mengetuk teks; bilah ini berisi daftar isi dan menu. Pengaturan baca mengatur ukuran teks, jarak baris, dan tema (sistem, terang, gelap, sepia). Ketuk gambar untuk melihatnya layar penuh dan cubit untuk memperbesar; tautan web dibuka di peramban ponsel. Dokumen dibuka kembali di posisi terakhir Anda membaca.

## Privasi dan keamanan

- Dokumen dienkripsi di PC dengan kunci yang dibuat secara acak (AES-256-GCM) dan melewati relay Typeleaf, yang hanya menyimpan teks terenkripsi dan tidak dapat membacanya; Anda tidak perlu membuat akun.
- Server relai menghapus data terenkripsi setelah semua ponsel yang dipasangkan mengonfirmasi penerimaan. Dengan kuota gratis, dokumen yang belum diambil disimpan paling lama 3 hari.
- Kunci, token, dan dokumen tetap berada di PC dan ponsel; data di ponsel tidak ikut dalam cadangan sistem. **App lock** (Kunci aplikasi) di aplikasi ponsel meminta kunci layar ponsel saat aplikasi dibuka dan menyembunyikan isinya dari daftar aplikasi terbaru dan tangkapan layar.

## Menghapus dan menambahkan kembali

- **Menghapus ponsel di PC**: pilih **Hapus** di samping ponsel tersebut di **Membaca di ponsel…**. PC mengganti kunci dan mengirim kunci baru ke ponsel lainnya; ponsel yang dihapus tidak bisa membaca apa pun yang dikirim setelahnya. Daftar di ponsel itu akan menyebutkan bahwa PC telah menghapusnya; pindai kode baru untuk menambahkannya lagi.
- **Menghapus PC di ponsel**: **Settings → PCs → Remove** (Pengaturan → PC → Hapus): ponsel berhenti menerima dari PC itu.

## Kuota

- **Gratis**: satu kotak masuk menampung hingga 5 MB yang belum diambil, disimpan hingga 3 hari; satu dokumen (termasuk gambar) maksimal 2 MB setelah dienkripsi; hingga 20 dokumen per hari.
- Ini adalah batas gratis; edisi yang menawarkan batas lebih besar menjelaskannya di panduannya sendiri.
- Mengirim dan menerima memerlukan jaringan; membaca dokumen yang sudah diterima tidak.

## Pemecahan masalah

- **Kode sudah dipakai atau kedaluwarsa**: pilih **Tampilkan kode QR baru** atau **Minta kode baru** di PC.
- **Penyimpanan menolak permintaan untuk sementara (503)**: kemungkinan besar permintaan melebihi batas layanan; coba lagi beberapa menit kemudian.
- **Ponsel menyatakan sebuah PC telah menghapusnya**: tampilkan kode QR lagi di PC itu dan pindai.
- **Tidak ada yang masuk**: tarik daftar ke bawah untuk memeriksa lagi; jika masih tidak ada, pastikan PC menyatakan dokumen sudah terkirim dan ponsel ini masih ada di daftar **Membaca di ponsel…** pada PC.
- **Ponsel menyatakan beberapa dokumen memerlukan pembaruan aplikasi**: PC menggunakan format yang lebih baru; perbarui aplikasi ponsel.
- **PC menyatakan sedang menyelesaikan penggantian kunci setelah menghapus ponsel**: kunci baru belum bisa dikirim; pengiriman menunggu sampai kunci terkirim, dan dicoba lagi saat online.
- **PC menyatakan data pemasangannya hilang dan menawarkan untuk memulai dari awal**: kunci kotak masuk yang tersimpan di PC ini tidak dapat dibaca; setelah **Mulai dari awal**, tambahkan kembali ponsel Anda.
