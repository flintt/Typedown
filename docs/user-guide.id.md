# Panduan Pengguna Typedown

Typedown adalah editor Markdown WYSIWYG untuk Windows: yang Anda lihat saat menulis adalah halaman yang sudah terformat, sedangkan yang disimpan adalah file teks `.md` biasa yang dapat dibuka oleh editor apa pun.

Panduan ini membahas versi 1.4. Nama menu dan pengaturan ditulis sebagaimana tampil di antarmuka bahasa Indonesia; bahasa antarmuka dapat diubah di **Pengaturan → Umum**.

- [1. Mulai cepat](#1-mulai-cepat)
- [2. Empat mode](#2-empat-mode)
- [3. Pemformatan dan pintasan](#3-pemformatan-dan-pintasan)
- [4. Gambar](#4-gambar)
- [5. Unggah gambar](#5-unggah-gambar)
- [6. Tema](#6-tema)
- [7. Ekspor, cetak, dan bagikan](#7-ekspor-cetak-dan-bagikan)
- [8. Folder jarak jauh (WebDAV / S3)](#8-folder-jarak-jauh-webdav--s3)
- [9. Tanya jawab](#9-tanya-jawab)

---

## 1. Mulai cepat

**Membuka file**: File → Buka (Ctrl+O), atau seret file `.md` ke jendela. Setiap dokumen mendapat tabnya sendiri; berpindah tab dengan Ctrl+Tab / Ctrl+Shift+Tab dan tutup tab dengan Ctrl+W. Roda mouse di atas bilah tab juga berpindah tab: setelah tab terakhir, kembali ke tab pertama; jika **Pengaturan → Umum → Roda mouse berputar mengelilingi tab** dimatikan, perpindahan berhenti di kedua ujung.

**Membuka folder**: File → Buka Folder. Bilah samping di kiri (Ctrl+Shift+L menampilkan/menyembunyikannya; **Pengaturan → Penampilan → Bilah samping di kanan** memindahkannya ke kanan) memiliki dua halaman:

- **File**: dokumen di dalam folder. Satu klik mempratinjau file (tabnya diganti saat Anda membuka file lain); klik dua kali membukanya sungguhan. Kaca pembesar di bagian atas bilah samping mencari di seluruh folder (Ctrl+Shift+F): nama file dan folder dicantumkan lebih dulu, di bawah Nama berkas, lalu file yang teksnya memuat kata-kata tersebut, di bawah Isi, seiring ditemukan. File yang nama dan teksnya sama-sama cocok dicantumkan sekali, di bawah Nama berkas, dengan tanda "Isinya juga cocok". Nama berkas menampilkan lima hasil sampai Anda memilih Tampilkan semua; judul sebuah grup melipatnya. Mengklik folder menampilkannya di pohon File; mengklik file membukanya, dan menemukan kata-kata itu di dalamnya jika teksnya cocok. Pencarian lebih dulu melihat folder dokumen yang sedang di depan, lalu folder yang ditampilkan pohon File; jika dokumen tidak berada di folder itu, file-file di sebelahnya dicantumkan dengan nama foldernya di depan Dua tombol di kanan nama folder di bagian atas panel samping membuat **File baru** atau **Folder baru** di folder itu; ruang kosong di bawah baris terakhir pohon memberi pilihan yang sama lewat klik kanan.
- **Kerangka**: judul-judul dokumen saat ini; klik salah satunya untuk melompat ke sana. Saat Anda menulis (juga dalam mode kode sumber), judul tempat Anda berada disorot

**Menyimpan**: Ctrl+S; Simpan Sebagai adalah Ctrl+Shift+S. Saat dokumen baru disimpan pertama kali, nama file yang disarankan adalah judul tingkat 1 pertamanya (`# Judul`). Perubahan yang belum disimpan dicadangkan secara berkala, dan jika aplikasi tertutup secara tak terduga, perubahan itu dipulihkan saat aplikasi dibuka berikutnya. Saat aplikasi dimulai lagi, tab yang terakhir terbuka kembali secara otomatis. Menutup dokumen yang memiliki perubahan belum disimpan akan menanyakan apakah perubahan itu ingin disimpan; jika **Pengaturan → Umum → Pertahankan perubahan yang belum disimpan saat menutup** aktif, aplikasi tidak bertanya, dan dokumen yang belum disimpan kembali seperti semula, tetap bertanda belum disimpan.

**File yang diubah oleh program lain**: file dimuat ulang (**Muat ulang otomatis saat ada perubahan dari luar**), setelah bertanya lebih dulu (**Tanya sebelum memuat ulang**). Jika opsi bertanya dimatikan, dokumen tanpa perubahan Anda yang belum disimpan langsung dimuat dari disk tanpa jendela apa pun; jika ada perubahan yang belum disimpan, aplikasi tetap bertanya lebih dulu, sehingga tidak ada teks Anda yang hilang. Untuk tetap memuat versi dari disk bahkan dalam keadaan itu, tanpa pertanyaan, aktifkan **Muat ulang file yang berubah di disk meski ada perubahan yang belum disimpan** (nonaktif secara default): perubahan Anda disimpan sebagai salinan yang dapat dikembalikan dengan Ctrl+Z. Jika pertanyaan muncul dan Anda punya perubahan sendiri, tidak ada versi yang hilang: **Pertahankan milik saya** adalah pilihan default (Enter), dan versi di disk disimpan sebagai salinan; dengan **Muat ulang**, versi Anda disimpan sebagai salinan dan Ctrl+Z mengembalikannya. Salinan-salinan itu ada di folder Backup\Kept di data aplikasi; pertanyaannya menampilkan jalur lengkapnya. Penyimpanan yang mendapati file telah diubah program lain tanpa disadari (misalnya saat **Muat ulang otomatis saat ada perubahan dari luar** sedang nonaktif) juga bertanya lebih dulu alih-alih menimpanya, dan simpan otomatis tidak menulis apa pun selama Anda ditanya. Dokumen yang Anda buka lagi kembali ke posisi terakhir Anda menyunting (**Ingat posisi kursor**). Ketiganya ada di **Pengaturan → Umum**.

**Pengodean file**: file tanpa BOM dibaca dengan pengodean yang ditunjukkan isinya: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, atau UTF-16 tanpa penanda. File yang tidak dapat dibaca kembali secara persis tidak pernah ditimpa oleh simpan otomatis, dan penyimpanan manual lebih dulu menanyakan apakah file disimpan sebagai UTF-8; item enkode di bilah status membukanya kembali dengan pengodean lain.

**Pengaturan**: Ctrl+, atau ikon roda gigi di pojok kanan atas jendela.

**Aplikasi default**: penginstal memungkinkan Anda memilih apakah file `.md` dibuka dengan aplikasi ini secara default; apa pun pilihannya, aplikasi tercantum di "Buka dengan" dan di Aplikasi default Windows. Menghapus instalasi akan menghapusnya dari sana.

Menu **Bantuan**: **Panduan pengguna** (panduan ini), **Pintasan** (halaman pintasan di pengaturan), umpan balik (lihat bagian 9), dan **Tentang**.

**Beranda**: tab kosong menampilkan beranda: dokumen baru, buka file atau folder, favorit Anda, serta file dan folder yang baru-baru ini dibuka. Langsung saja mengetik untuk menulis di dokumen kosong. File → Beranda (Ctrl+Shift+H) atau ⌂ di kiri bilah tab menampilkannya kembali tanpa menutup apa pun. Beranda dapat dimatikan di Pengaturan → Umum → Startup.

**File terbaru dan favorit**: File → Buka Terbaru mencantumkan file dan, di submenu Folder, folder. Setiap entri menampilkan nama dan folder tempatnya berada; arahkan penunjuk ke entri untuk melihat jalur lengkapnya. File atau folder yang sudah tidak ada ditampilkan abu-abu. Klik kanan sebuah entri (atau tekan Delete) untuk menghapusnya; **Hapus File Terbaru**, dan **Hapus folder terbaru** di submenu Folder, mengosongkan kedua daftar itu satu per satu. Di **Pengaturan → Umum** Anda dapat mematikan **Ingat file yang baru dibuka**, atau mengosongkan kedua daftar sekaligus dengan **Hapus file dan folder terbaru**. Klik kanan file atau folder di bilah samping, atau sebuah tab, untuk menambahkannya ke favorit, yang muncul di atas pohon file; untuk folder yang ditampilkan pohon, klik kanan ruang kosong pohon atau nama folder di bagian atas bilah samping → **Tambahkan ke favorit**. File atau folder yang dihapus dari pohon (klik kanan → **Hapus**) masuk ke Keranjang Sampah dan hilang dari pohon, begitu juga dokumen yang sedang terbuka. Nama folder di bagian atas bilah samping membuka menu untuk naik satu tingkat, ke folder di atasnya, atau ke folder favorit atau terbaru.

**Pengaturan lain yang perlu diketahui**:

- **Pengaturan → Penampilan → Mode kompak**: bilah menu dan judul dalam satu baris
- **Pengaturan → Penampilan → Animasi jendela** (nonaktif secara default): jika nonaktif, halaman, bilah samping, dan menu langsung muncul, dan pengaturan terbuka serta tertutup lebih cepat; jika aktif, halaman bergeser masuk dan menu memudar
- **Pengaturan → Umum → Izinkan otomatisasi lokal** (nonaktif secara default): program yang Anda jalankan di komputer ini dapat membaca dan menyunting dokumen yang terbuka; judul jendela menunjukkan saat ada program yang terhubung. **Sorot perubahan yang dibuat oleh program** menyorot sebentar teks yang diubah oleh program semacam itu
- **Pengaturan → Umum → Lepaskan memori saat diminimalkan** (nonaktif secara default): editor di jendela yang diminimalkan mengembalikan memori yang bisa dilepasnya (sekitar 1 GB untuk dokumen panjang); jendela mungkin perlu sedikit lebih lama untuk muncul kembali
- **Pengaturan → Umum → Editor Markdown default**: **Buka Aplikasi default** membuka Aplikasi default di Pengaturan Windows, tempat Anda memilih aplikasi ini untuk file `.md` (Windows tidak mengizinkan aplikasi menjadikan dirinya default: Anda memilihnya di sana sekali)

---

## 2. Empat mode

| Mode | Cara mengaktifkan | Kegunaan |
|---|---|---|
| Penyuntingan visual | Default | WYSIWYG: Anda menulis langsung di halaman yang terformat |
| Mode Kode Sumber | Tampilan → Mode Kode Sumber, Ctrl+/ | Menyunting Markdown mentah |
| Mode baca | Tampilan → Mode baca, Ctrl+Shift+R | Hanya-baca, sehingga tidak ada yang berubah tanpa sengaja; Anda tetap bisa memilih dan menyalin |
| Mode Fokus / Mode Mesin Tik | F8 / F9 | Mode Fokus meredupkan paragraf lain; Mode Mesin Tik menjaga baris saat ini tetap di tengah layar |

File teks biasa (`.txt`, `.text`, `.log`, serta file konfigurasi dan data: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) tidak diurai sebagai Markdown: dalam penyuntingan visual ditata sebagai teks prosa (tanpa nomor baris), dalam mode kode sumber sebagai kode (dengan nomor baris), tanpa `#` atau `*` yang disorot di keduanya, dan Anda berpindah di antara keduanya seperti biasa; file disimpan persis seperti semula kecuali bagian yang Anda ubah. Bagian yang dipagari sebagai ` ```md ` atau ` ```markdown ` digambar sebagai Markdown dalam penyuntingan visual, dan baris-barisnya ditampilkan lagi saat kursor masuk ke dalamnya; untuk blok kode di dalamnya, pagari bagian itu dengan pagar yang lebih panjang (` ````md `) atau tilde (`~~~md`).

**Pemberitahuan pada penyuntingan visual pertama**: beberapa cara penulisan ditulis ulang saat disunting di editor visual (HTML mentah, beberapa bentuk daftar atau tabel). Saat pertama kali Anda menyunting dokumen seperti itu secara visual, sebuah kartu di kanan bawah menyebutkan apa yang mungkin ditulis ulang; untuk mempertahankannya apa adanya, sunting dalam mode kode sumber. **Jangan tampilkan lagi untuk dokumen ini** pada kartu menghentikannya untuk dokumen itu; mematikan **Beri tahu saat pengeditan pertama dalam mode visual dapat menulis ulang konten** di pengaturan menghentikannya untuk semua dokumen.

**Menyunting beberapa tempat sekaligus (mode sumber)**: Ctrl+klik menambah kursor di tempat yang diklik; Alt+seret ke atas atau ke bawah menaruh kursor di setiap baris yang dilewati; Ctrl+D memilih kata di kursor, dan setiap tekanan berikutnya menambahkan kemunculan berikutnya. Apa yang Anda ketik atau hapus setelah itu terjadi di semua tempat; satu Ctrl+Z membatalkan semuanya, dan Esc kembali ke satu kursor. Ctrl+D juga bekerja di penyuntingan visual: memilih kata di kursor, setiap tekanan berikutnya menambahkan kemunculan berikutnya (juga dalam teks tebal, daftar, dan tabel), dan Ctrl+Shift+D melepas yang terakhir ditambahkan lalu mengambil yang berikutnya; apa yang kemudian Anda ketik menggantikan semuanya dengan format tetap (kata tebal tetap tebal), satu Ctrl+Z membatalkannya, dan Esc, klik, atau memindahkan kursor mengakhirinya. Di penyuntingan visual setiap tempat mendapat teks yang sama: ini bukan kursor yang bisa disunting terpisah. Jika "Hanya dalam pilihan" aktif di bilah pencarian, Ctrl+D hanya mencari di dalam rentang itu. Di mode sumber, Ctrl+Shift+D juga melewati. Alt+↑/↓ memindahkan baris di kursor (atau baris yang dipilih) satu baris ke atas atau ke bawah, dan Shift+Alt+↑/↓ menyalinnya ke atas atau ke bawah. Dalam penyuntingan visual, Alt+↑/↓ memindahkan blok di kursor (paragraf, judul, tabel, blok kode, dan sebagainya; di dalam daftar, butir daftar beserta sub-butirnya, tetap di daftarnya) melewati blok di atas atau di bawahnya, dan Shift+Alt+↑/↓ menyalinnya ke atas atau ke bawah.

F11 mengaktifkan/menonaktifkan layar penuh.

Di **Pengaturan → Editor**, beberapa pengaturan mengubah apa yang Anda lihat:

- **Font**: **Pilih…** di sebelahnya mencantumkan semua font yang terpasang di komputer, masing-masing ditampilkan dengan rupanya sendiri, dengan kotak pencarian di atasnya; font yang Anda pilih ditempatkan pertama, dan font cadangan yang ditulis setelahnya (misalnya font Tionghoa) tetap ada
- **Selalu tampilkan tanda Markdown**: tanda Markdown (`**`, `#`, alamat tautan) tampil di setiap paragraf, bukan hanya di tempat kursor berada
- **Tampilkan baris kosong tambahan**: baris kosong di antara paragraf juga memakan ruang di Mode baca serta di ekspor HTML dan PDF, seperti saat menyunting; file itu sendiri tidak diubah
- **Gabungkan baris paragraf**: cara jeda baris tunggal di dalam paragraf (misalnya yang dibuat dengan Shift+Enter) tampil di Mode baca dan di setiap ekspor (HTML, PDF, gambar, Salin sebagai HTML). Jika nonaktif (default), jeda itu tetap menjadi jeda baris, seperti yang Anda lihat saat menyunting; jika aktif, jeda itu tampil sebagai spasi, sesuai spesifikasi Markdown, tanpa spasi di antara karakter Tionghoa atau Jepang. Bagaimanapun, untuk mempertahankan jeda, akhiri baris dengan dua spasi atau garis miring terbalik. Saat menyunting, baris-baris selalu tampil seperti di dalam file, dan file tidak diubah
- **\( \) dan \[ \] sebagai pembatas rumus**: selain `$…$` dan `$$…$$`, `\(…\)` (sebaris) dan `\[…\]` (blok: `\[` dan `\]` di barisnya masing-masing, atau satu baris utuh `\[ … \]`) dari LaTeX juga ditampilkan sebagai rumus, dan diekspor sebagai rumus; penyimpanan mempertahankan pembatas seperti yang ditulis. Nonaktif secara default: dalam keadaan itu `\(` dan `\[` adalah kurung yang di-escape, seperti dalam Markdown. Rumus tanpa pembatas sama sekali (misalnya disalin dari OCR) tidak dapat dibedakan dari teks: tambahkan `$$` atau `\[ \]` di sekelilingnya
- **Superskrip dan subskrip** (default mati): bila aktif, `^teks^` tampil sebagai superskrip dan `~teks~` sebagai subskrip (tanpa spasi di dalamnya: `x^2^`, `H~2~O`), juga saat ekspor dan salin; `~~teks~~` tetap dicoret, dan file tidak diubah. Default mati karena `~` atau `^` tunggal umum di teks biasa (`1~6`)
- **Baru dari Papan Klip** (menu File, Alt+Shift+N): tab baru dengan teks dari papan klip ditempelkan dan ditampilkan - ditempel seperti Ctrl+V menempel (format halaman web menjadi Markdown); jika papan klip tidak berisi teks, aplikasi memberitahukannya dan tidak membuat tab. Pengaturan > Umum > "Baru dari Papan Klip di program lain juga" (nonaktif secara default): tombol pintas itu kemudian berfungsi di program apa pun, dan jendela aplikasi maju ke depan; tombolnya diubah di Cara pintas, dan tombol yang sudah dipakai program lain akan dilaporkan. Aplikasi harus sedang berjalan (jika tidak ada jendela terbuka, aktifkan Terus berjalan)
- **Periksa pembaruan** (Pengaturan > Tentang): apakah ada versi yang lebih baru, beserta halaman unduhannya; tidak ada yang diunduh atau dipasang. "Periksa pembaruan secara otomatis (sekali sehari)" nonaktif secara default; jika aktif, aplikasi memeriksa sekali sehari saat dimulai dan versi yang lebih baru diberitahukan di kanan bawah jendela. Hanya ada pada build yang memiliki umpan rilis; versi yang dipasang dari Microsoft Store diperbarui oleh Store dan tidak menampilkan semua ini
- **Nomor baris di blok kode**: nomor di samping baris-baris blok kode. Jika aktif, baris panjang di blok kode tidak lagi dibungkus; baris itu digulir ke samping. Nomor tidak ditulis ke file, tidak ikut disalin, dan tidak dicetak
- **Gulir melewati akhir**: halaman terus bergulir sampai baris terakhir berada di tengah jendela, sehingga baris itu tidak lagi menempel di bawah saat Anda menulis (mode mesin tik sudah melakukannya)
- **Pilih semua bertahap**: Ctrl+A pertama-tama memilih paragraf tempat kursor berada, lalu daftar, kutipan, atau blok lain di sekelilingnya, satu tingkat demi satu tingkat, dan akhirnya seluruh dokumen (dalam mode kode sumber: paragraf, lalu dokumen). Aktif secara default; jika dimatikan, Ctrl+A langsung memilih semuanya
- **Tombol Vim**: Vim di Mode Kode Sumber (`:w` menyimpan, `:q` menutup tab); j/k, gg/G, ]] dan / untuk bergerak di Mode baca. Tidak tersedia dalam penyuntingan visual

Di Mode baca, menu klik kanan hanya berisi perintah menyalin dan Pilih Semua:

- **Salin**: mempertahankan format saat Anda menempel ke Word atau email
- **Salin sebagai Teks Biasa**: membuang markah Markdown dan menyalin teks seperti yang tampak di halaman

Saat menyunting, menu klik kanan juga berisi **Salin sebagai Markdown** (Ctrl+Shift+C), yang menyalin Markdown mentah. Dari keyboard, tombol menu atau Shift+F10 membuka menu klik kanan di posisi kursor.

**Menyalin diagram, rumus, dan tabel**: arahkan penunjuk ke diagram, blok matematika, atau tabel, dan tombol salin muncul di kanan atasnya. Diagram disalin sebagai gambar: menjadi gambar di Word, dan kembali menjadi Markdown-nya saat ditempel lagi di sini. Rumus yang ditempel ke Word menjadi persamaan yang masih bisa disunting; tabel yang ditempel ke Word atau editor teks kaya lain menjadi tabel. Klik kanan tabel untuk **Salin Tabel** juga (tidak tersedia di Mode Kode Sumber).

**Menyalin tabel sebagai teks**: klik kanan sebuah tabel lalu pilih **Salin tabel sebagai** > **Teks biasa**, **CSV**, atau **TSV**, di editor visual, mode baca, dan mode kode sumber. Teks biasa merapikan kolom dengan spasi dan memberi garis di bawah baris judul, untuk email, obrolan, dan komentar kode; CSV dan TSV untuk spreadsheet dan program (spreadsheet menempelkan TSV sebagai sel). Tautan, kode, dan huruf tebal di sel menjadi teksnya, `\|` menjadi `|`, dan `<br>` menjadi baris baru di teks biasa dan CSV serta spasi di TSV. Pilih beberapa sel dulu (seret di atasnya, atau pilih dari satu sel ke sel lain) dan menunya menjadi **Salin sel terpilih sebagai**, yang hanya menyalin sel-sel itu.

**Bilah status** (di bagian bawah jendela; Tampilan → Bilah Status menampilkan dan menyembunyikannya):

- **Tombol mode**: ikonnya menunjukkan mode saat ini (visual, kode sumber, baca); klik untuk melihat daftar mode. Ikon mata di sebelahnya masuk ke Mode baca dengan satu klik, dan label "Mode baca" membawa Anda kembali ke mode sebelumnya (Mode Kode Sumber jika Anda berada di sana)
- **Judul saat ini**: judul tempat kursor berada; klik untuk membuka kerangka
- **Pengodean dan akhir baris**: misalnya "UTF-8 · LF". Klik untuk mengubah akhir baris (LF / CRLF), mengonversi file ke UTF-8, atau membuka kembali file tanpa BOM dengan pengodean lain seperti GB18030 atau Big5 (tidak bisa saat ada perubahan yang belum disimpan). Tersembunyi secara default: klik kanan bilah status untuk menampilkannya
- **Status simpan**: Disimpan / Belum disimpan / Simpan otomatis dijeda. Arahkan penunjuk ke sana untuk melihat mengapa simpan otomatis dijeda (misalnya file yang tidak dapat dibaca tanpa kehilangan data); klik untuk menyimpan
- **Jumlah kata**: dihitung dari teks yang Anda lihat di halaman (tanpa markah Markdown atau alamat tautan; setiap karakter Han atau kana dihitung sebagai satu kata); jika ada pilihan, yang ditampilkan adalah bagian yang dipilih. Klik untuk melihat rinciannya: karakter dengan dan tanpa spasi, karakter CJK, paragraf, judul, gambar, tautan, dan perkiraan waktu baca, serta untuk memilih apakah bilah status menampilkan karakter atau kata
- **Pemberitahuan** (ikon lonceng): pemberitahuan yang tampil di kanan bawah selama sesi ini - ekspor yang selesai ditulis, salinan yang gagal dibuat, penulisan ulang pada penyuntingan pertama, rilis yang lebih baru - yang terbaru lebih dulu, beserta tombol-tombolnya (misalnya Buka Lokasi File); titik pada lonceng menandakan ada yang belum dibaca. Pemberitahuan yang Anda matikan ("Jangan tampilkan lagi untuk dokumen ini") tidak tampil lagi, tetapi tetap tercantum di sini. Disimpan sampai aplikasi ditutup.

Klik kanan bilah status untuk memilih item mana yang ditampilkan; di jendela yang terlalu sempit untuk semuanya, item yang tidak muat masuk ke menu "..." di sebelah kanan.

---

## 3. Pemformatan dan pintasan

Dalam penyuntingan visual, sintaks Markdown yang diketik langsung berubah menjadi format: `## ` di awal baris membuat judul tingkat 2, `- ` memulai daftar, `> ` kutipan, tiga backtick blok kode, dan `$$` blok matematika.

**Menyeret item daftar**: saat penunjuk berada di atas item daftar, sebuah pegangan (⋮⋮) muncul di sebelah kirinya; tahan pegangan itu dan seret item ke atas atau ke bawah dalam daftarnya, beserta item yang bersarang di dalamnya; sambil menyeret, geser ke kanan untuk menaruhnya di bawah item di atasnya, ke kiri untuk mengeluarkannya satu tingkat. Item juga bisa dipindahkan ke daftar lain di dokumen (melewati paragraf dan judul, atau ke daftar di dalam kutipan), dan di sana mengikuti butir atau penomoran daftar tersebut; jika dilepas di luar daftar, di antara dua paragraf, item menjadi daftar tersendiri dengan satu item. Jika dilepas tepat di sebelah daftar dengan penanda yang sama, item bergabung dengan daftar itu (setelah disimpan, keduanya memang akan terbaca sebagai satu daftar). Di dekat tepi atas atau bawah jendela, halaman menggulir, makin cepat makin dekat ke tepi. Sebuah garis menunjukkan tempat dan tingkat item akan mendarat (di luar daftar, garis dimulai di tepi kiri teks); Esc membatalkan seretan, dan satu Ctrl+Z membatalkan pemindahan, mengembalikan kedua daftar seperti semula.

**Tabel**: pilih beberapa sel dengan menyeret, lalu Ctrl+C / Ctrl+X menyalin atau memotongnya; menempel ke sel yang dipilih (misalnya baris dan kolom yang disalin dari Excel) mengisinya sel demi sel. Ctrl+A di dalam sel pertama-tama memilih teks sel itu.

**Tebal, miring, dan format lainnya** (sama untuk menu klik kanan, menu **Format**, dan pintasan):

- Pada kata dengan beberapa format (`***tebal miring***`, `<u>**tebal**</u>`), setiap format tampil tertekan, dan format yang Anda tekan dilepas, baik yang di dalam maupun di luar, sementara format lain tetap. Begitu pula jika tanda tersembunyinya ikut terpilih (misalnya dengan Ctrl+A).
- Tanpa pilihan, hanya kursor, Tebal (juga Miring, Garis bawah, Coret, Kode sebaris, dan sejenisnya) tidak memasukkan apa pun ke dokumen: tombolnya tampil tertekan dan teks yang Anda ketik berikutnya memakai format itu, seperti di Word; jika ditekan lagi, atau kursor dipindahkan, format itu dibatalkan. Satu Ctrl+Z menghapus ketikan beserta formatnya.
- Enter (atau Shift+Enter) di akhir format HTML seperti `<u>…</u>`, `<sub>` atau `<sup>` membiarkan tag penutup tetap bersama teks di barisnya; baris baru berupa teks biasa.

| Tindakan | Pintasan |
|---|---|
| Judul 1–6 / Paragraf | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Naikkan / turunkan tingkat judul | Ctrl+= / Ctrl+- |
| Tebal / miring / garis bawah | Ctrl+B / Ctrl+I / Ctrl+U |
| Coret | Alt+Shift+5 |
| Kode sebaris | Ctrl+Shift+` |
| Tautan / gambar | Ctrl+K / Ctrl+Shift+I |
| Hapus format | Ctrl+\ |
| Daftar bernomor / poin / daftar tugas | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Kutipan / blok kode / blok matematika / tabel | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Sisipkan paragraf sebelum / sesudah | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabel: tambah baris di bawah / jeda baris di sel / keluar dari tabel | Enter / Shift+Enter atau Alt+Enter / Ctrl+Enter |
| Cari / ganti / cari berikutnya | Ctrl+F / Ctrl+H / F3 |
| Ganti kecocokan saat ini / ganti semua | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Pasang/lepas tanda / tanda berikutnya / tanda sebelumnya | Ctrl+F2 / F2 / Shift+F2 |
| Tempel sebagai teks biasa | Ctrl+Shift+V |
| Perbesar / perkecil / atur ulang zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+roda juga mengubah zoom) |
| Tab terakhir dipakai / tab 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Cetak | Alt+Shift+P |

Semua pintasan dapat diubah di **Pengaturan → Umum → Pintasan**. Untuk berpindah ke tab menurut posisinya, Anda hanya memilih tombol pengubahnya; angkanya selalu 1–9.

Grup terakhir di halaman pintasan adalah **Tombol penyuntingan (tidak disarankan diubah)**: menjorok / sel tabel berikutnya (Tab), kurangi jorok / sel tabel sebelumnya (Shift+Tab), jeda baris di dalam paragraf (Shift+Enter), jeda baris di sel tabel (Alt+Enter), ke awal / akhir dokumen (Ctrl+Home / Ctrl+End), menutup bilah pencarian, dialog, atau panel (Esc), mempratinjau gambar yang dipilih (Space), membuka tautan (Ctrl+klik saat menyunting; Anda hanya memilih tombol pengubah yang ditahan saat mengklik, dan di mode baca klik biasa sudah membukanya), serta keluar dari tabel (Ctrl+Enter; secara default sama dengan tombol **Sisipkan Paragraf Sesudahnya**, dan mengubah salah satunya tidak mengubah yang lain). Tombol-tombol ini juga dapat diubah, bahkan menjadi satu tombol tanpa pengubah; pemilih tombol lalu memperingatkan "Tombol ini sering dipakai saat menyunting. Mengubahnya dapat bentrok dengan kebiasaan Anda atau program lain." dan tetap mengizinkan Anda mengonfirmasi; **Pulihkan default** di pemilih tombol mengembalikan tombol semula (setiap pintasan memilikinya). Setelah urungkan, ulangi, pilih semua, dan sejenisnya diberi tombol lain, Ctrl+Z, Ctrl+Y, dan Ctrl+A yang lama tidak berfungsi lagi.

**Cari di dokumen**: bilah pencarian menunjukkan kecocokan ke berapa yang sedang aktif dan berapa jumlah seluruhnya. Tombol "Tampilkan semua hasil" di bilah itu membuka halaman Cari di dokumen di bilah samping: jumlah kecocokan dan teks di sekitar masing-masing (hingga 500; jika lebih, Anda diminta terus mengetik). Klik salah satunya, atau pilih dengan tombol panah lalu tekan Enter, untuk pergi ke sana dengan kecocokan itu terpilih. Tombol tutup halaman itu mengembalikan bilah samping ke halaman sebelumnya (atau menutupnya lagi jika tadinya tertutup); menutup bilah pencarian juga menutup halaman itu.

**Hanya dalam pilihan**: jika tombol "Hanya dalam pilihan" di bilah pencarian aktif, hitungan, sebelumnya/berikutnya, Ganti, dan Ganti semua hanya berlaku di dalam teks yang dipilih saat tombol itu diaktifkan (ditandai dengan latar pucat; bisa mencakup beberapa paragraf, butir daftar, dan sel tabel), dan rentangnya memanjang atau memendek mengikuti teks yang diganti. Pilih beberapa baris atau bagian yang lebih panjang lalu tekan Ctrl+F atau Ctrl+H, maka tombol ini aktif sendiri (kata di kotak pencarian tetap); tanpa pilihan ia tidak aktif, dan ia mati saat bilah pencarian ditutup. Ganti semua adalah satu perubahan di kedua mode: satu Ctrl+Z membatalkannya.

**Tanda**: tempat-tempat yang ingin Anda datangi kembali dalam dokumen panjang dapat ditandai, dan tombol pintas membawa Anda dari satu tanda ke tanda berikutnya. Dengan kursor di sebuah paragraf (juga judul, item daftar, atau blok kode), tekan **Ctrl+F2**: pita penanda kecil muncul di margin di samping blok itu; tekan lagi untuk melepas tandanya. **F2** pergi ke tanda berikutnya dan **Shift+F2** ke tanda sebelumnya, berputar dari yang terakhir ke yang pertama; kursor pindah ke blok itu dan halaman menggulir ke sana. Perintah-perintahnya ada di **Edit → Tanda**, bersama **Hapus tanda di dokumen ini**. Dalam mode kode sumber, tanda tampil pada nomor baris, dan dalam mode baca F2 dan Shift+F2 juga melompat.

- Tanda tidak ditulis ke file: Markdown sama sekali tidak berubah. Tanda disimpan di data aplikasi di komputer ini menurut jalur file, sehingga masih ada saat Anda membuka dokumen lagi. Mengganti nama atau memindahkannya di bilah samping, atau **Simpan Sebagai**, ikut membawa tandanya.
- Selama Anda menyunting, tanda tetap menempel pada bloknya (paragraf ditambahkan atau dihapus di atasnya, teksnya sendiri diubah). Jika file diubah di tempat lain, tanda-tandanya ditemukan kembali berdasarkan teksnya saat file dibuka, dan tanda yang teksnya sudah tidak ada akan dibuang.
- Dokumen baru yang belum pernah disimpan juga dapat memiliki tanda, yang dipertahankan saat Anda menyimpannya; tetapi berpindah ke tab lain lalu kembali sebelum menyimpan akan menghilangkannya.

Menu **Paragraf** juga memungkinkan Anda menyisipkan diagram (Diagram Alir, Diagram Urutan, Mermaid, Diagram PlantUML, Bagan Vega), catatan kaki, garis horizontal, front matter YAML, dan lainnya.

**Blok yang dapat dilipat (`<details>`)**: ditulis seperti cara GitHub menulisnya - `<details>`, satu baris `<summary>Judul</summary>`, baris kosong, Markdown di dalamnya, baris kosong, `</details>` - blok ini tampil sebagai blok yang dapat dibuka dan ditutup, dengan daftar, kutipan, kode, tabel, dan gambar di dalamnya ditampilkan dan disunting seperti di tempat lain.

- **Membuka dan menutup**: klik judulnya atau segitiga di sebelah kirinya. Ini mengubah cara blok ditampilkan, bukan filenya; blok yang ditulis `<details open>` ditampilkan terbuka.
- **Mengganti judul**: klik dua kali judulnya. Enter di judul tidak membuat jeda baris: Enter membuka blok dan menaruh kursor di dalamnya.
- **Membuat blok**: **Paragraf > Blok lipat** menaruh paragraf tempat kursor berada (atau paragraf yang dipilih) dalam blok baru, dengan kursor di judulnya yang masih kosong agar Anda memberinya nama; atau ketik `<details>` di baris kosong lalu tekan Enter. **Paragraf > Blok lipat** lagi di dalam sebuah blok, atau Backspace di awal judulnya, membongkar blok itu dan membiarkan isinya di tempat.
- **Lainnya**: tombol panah hanya berhenti di judul blok yang tertutup; pencarian, kerangka, atau urungkan yang mendarat di blok tertutup akan membukanya; kerangka juga mencantumkan judul-judul di dalam blok. Blok yang disalin, atau yang disalin dari halaman web (milik GitHub), kembali menjadi blok saat ditempel. Saat diekspor ke HTML, setiap blok tetap seperti di dalam file; ke PDF, sebagai gambar, dan saat dicetak, semuanya terbuka; ke Word (Pro), judulnya menjadi paragraf tebal diikuti isi bloknya.
- Blok disimpan seperti saat ditulis: dibuka lalu disimpan lagi, file tidak berubah. Hanya bentuk itu yang dikenali; `<details>` dengan atribut lain (misalnya `class`) atau tanpa baris `</details>` tersendiri ditampilkan sebagai blok HTML, seperti sebelumnya. Untuk kembali ke perilaku sebelumnya, matikan **Pengaturan > Editor > Blok `<details>` yang dapat dilipat**.

Diagram PlantUML tidak digambar kecuali Anda mengaktifkan **Pengaturan → Editor → Gambar diagram PlantUML**, yang mengirim sumber diagram ke plantuml.com untuk digambar. Masukkan alamat server Anda sendiri di **Server PlantUML** di bawahnya, maka sumber diagram tetap berada di tangan Anda.

Diagram Mermaid digambar oleh Pele: jauh lebih cepat (sekitar satu milidetik per diagram), lebih banyak jenis diagram (misalnya agentflow dan usecase), dan diwarnai mengikuti tema. Pilih **Mermaid** di **Pengaturan → Editor → Gambar diagram Mermaid dengan** agar Mermaid yang menggambarnya, dengan tata letak seperti Mermaid sendiri. Ekspor dan tombol salin memakai yang dipilih.

---

## 4. Gambar

### 4.1 Cara menyisipkan gambar

| Cara | Langkah |
|---|---|
| Menempel tangkapan layar | Gambar di papan klip (dari alat tangkapan layar, "Salin gambar" di peramban, dan sebagainya): tekan Ctrl+V |
| Menempel file gambar | Salin file gambar di File Explorer, lalu tekan Ctrl+V |
| Menyeret | Seret file gambar ke jendela; jika beberapa diseret sekaligus, masing-masing mendapat paragrafnya sendiri secara berurutan, dan satu kali urungkan menghapus semuanya |
| Menu | Format → Gambar (Ctrl+Shift+I); di dialog "Edit Gambar", ketik jalur atau klik "Telusuri..." (Anda dapat memilih beberapa file) |
| Manual | Ketik `![说明文字](路径)` |

Format gambar yang didukung: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Apa yang terjadi pada gambar saat disisipkan

Buka **Pengaturan → Gambar → Tindakan sisipkan gambar**. Gambar terbagi menjadi tiga jenis, dan Anda memilih tindakan terpisah untuk masing-masing:

- **Gambar Papan Klip**: tangkapan layar dan sejenisnya; bukan file gambar yang disalin dan bukan gambar web
- **Gambar Lokal**: file gambar di komputer Anda (ditempel, diseret, atau dipilih di dialog)
- **Gambar Web**: alamat gambar yang diawali `http(s)://`

| Tindakan | Gambar Papan Klip | Gambar Lokal | Gambar Web |
|---|---|---|---|
| **Tidak ada tindakan** (default) | Disimpan sebagai PNG di "Folder akar gambar default"; dokumen mendapat jalur absolut (`file:///...`) | Dokumen merujuk ke file aslinya | Dokumen merujuk ke alamat web |
| **Salin ke jalur** | Disimpan sebagai PNG di folder yang Anda pilih | Salinannya masuk ke folder yang Anda pilih | Diunduh ke folder yang Anda pilih |
| **Unggah gambar** | Diunggah ke layanan hosting gambar Anda; dokumen mendapat alamat web | Diunggah; dokumen mendapat alamat web | Diunduh, lalu diunggah; dokumen mendapat alamat web |

Saat Anda memilih "Salin ke jalur", kotak folder muncul di bawahnya; defaultnya `./images`. Jalur relatif dihitung dari **folder tempat dokumen berada**. Anda dapat memakai variabel berikut:

| Variabel | Arti | Contoh (dokumen `D:\笔记\周报.md`, tanggal 2026-10-07) |
|---|---|---|
| `${filename}` | Nama file dokumen tanpa ekstensi | `周报` |
| `${filedir}` | Folder tempat dokumen berada | `D:\笔记` |
| `${year}` `${month}` `${day}` | Tahun, bulan, dan tanggal hari ini | `2026` `10` `07` |

**Contoh:**

| Pengaturan folder | Gambar disimpan di | Ditulis di dokumen sebagai |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Jalur absolut |

`./${filename}.assets` mengikuti konvensi Typora: satu folder gambar per dokumen. Saat memindahkan dokumen, pindahkan juga foldernya.

**Pengaturan terkait lainnya** (di halaman yang sama):

- **Folder akar gambar default**: dipakai sebagai dasar jalur relatif selama dokumen belum disimpan; gambar dari papan klip juga disimpan di sini jika tindakannya "Tidak ada tindakan". Defaultnya `Pictures\Typedown`.
- **Utamakan jalur relatif**: jika tindakan untuk gambar lokal adalah "Tidak ada tindakan", jalur absolut ditulis ulang relatif terhadap dokumen. Berguna jika gambar dan dokumen berada di folder yang sama yang Anda pindahkan sebagai satu kesatuan atau simpan di Git.
- **Tambahkan "./" sebelum jalur relatif**: menaruh `./` di depan jalur relatif dari pengaturan sebelumnya.

> Spasi dalam jalur ditulis sebagai `%20`; karakter non-ASCII seperti huruf Tionghoa dibiarkan apa adanya, misalnya `![](./images/我的%20截图.png)`.

### 4.3 Penyiapan yang disarankan

**Catatan yang disimpan secara lokal atau di folder sinkronisasi (OneDrive, Nutstore, dan sebagainya)**: gambar ikut berpindah bersama dokumen.

- Gambar Papan Klip: Salin ke jalur, `./${filename}.assets`
- Gambar Lokal: Salin ke jalur, `./${filename}.assets`
- Gambar Web: Tidak ada tindakan

**Blog atau publikasi daring**: taruh semua gambar di layanan hosting gambar (lihat bagian 5).

- Pilih "Unggah gambar" untuk ketiga jenis
- Atau menulislah dengan penyiapan di atas, dan sebelum menerbitkan, gunakan **File → Unggah gambar lokal** untuk mengunggah semuanya sekaligus

### 4.4 Menu klik kanan gambar

Klik kanan gambar → **Gambar**:

| Item menu | Fungsi |
|---|---|
| Simpan Gambar Sebagai... | Menyimpan salinan; dokumen tetap seperti semula |
| Salin dan perbarui referensi... | Menyalinnya ke tempat yang Anda pilih, **dan dokumen kini merujuk ke lokasi baru** |
| Pindahkan dan perbarui referensi... | Sama seperti di atas, dan menghapus file aslinya (hanya gambar lokal) |
| Unggah Gambar | Pilih konfigurasi unggahan; mengunggah gambar ini dan mengganti alamatnya dengan alamat web |
| Buka Lokasi Gambar | Membuka folder gambar di File Explorer (hanya gambar lokal) |
| Hapus file gambar... | Menghapus file gambar dan menghapus gambar itu dari dokumen (hanya gambar lokal) |

Di mode baca hanya **Simpan Gambar Sebagai** dan **Buka Lokasi Gambar** yang tersedia; item yang mengubah dokumen atau file tidak tersedia.

Mengklik gambar menampilkan bilah alat mengambang: Edit, Inline / Rata Kiri / Rata Tengah / Rata Kanan, Zoom (25%–200%), dan Hapus. Perataan dan zoom menulis gambar sebagai tag `<img>`. Saat gambar dipilih, Anda juga dapat menyeret kotak kecil di sudut kanan bawahnya untuk mengubah ukurannya dengan bebas (proporsinya tetap dan ditulis sebagai zoom yang sama).

---

## 5. Unggah gambar

### 5.1 Penyiapan dalam tiga langkah

1. **Pengaturan → Gambar → Konfigurasi unggahan gambar → Tambah**: beri nama dan pilih metode unggah
2. Isi parameter di halaman konfigurasi, lalu klik **Uji unggahan → Pilih File** dan pilih gambar untuk mencobanya. Jika berhasil, alamat hasil unggahan ditampilkan. (Jika sakelar "Aktifkan" di bagian atas halaman konfigurasi nonaktif, konfigurasi itu tidak muncul di menu unggah)
3. Kembali di **Pengaturan → Gambar**, pilih konfigurasi ini di **Unggah dengan**

Sejak saat itu:

- Gambar yang tindakan sisipnya "Unggah gambar" diunggah saat Anda menyisipkannya
- **File → Unggah gambar lokal** mengunggah semua gambar lokal di dokumen saat ini sekaligus
- Klik kanan gambar → Gambar → Unggah Gambar mengunggah gambar itu saja

Saat ini tersedia tiga metode unggah: **S3 / R2 / OSS / COS** (penyimpanan objek yang kompatibel dengan S3), **WebDAV** (NAS, Nextcloud, dan sebagainya), dan **PowerShell** (skrip Anda sendiri, yang dapat berkomunikasi dengan layanan hosting gambar apa pun). S3 dan WebDAV dapat memakai akun yang disimpan di **Pengaturan → Penyimpanan awan**: akun yang sama melayani unggah gambar dan Kirim ke ponsel, dan kata sandi atau kuncinya disimpan terenkripsi di PC ini dan hanya dapat dibuka oleh akun Windows Anda.

### 5.2 S3 / R2 / OSS / COS

Untuk penyimpanan objek dengan API S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO, dan sebagainya.

**Penyimpanan awan** di bagian atas halaman konfigurasi memilih akun yang dipakai unggahan ini:

- Koneksi S3 yang disimpan di **Pengaturan → Penyimpanan awan**: Endpoint, Region, kunci akses, dan pengaturan gaya jalur diambil dari koneksi itu; halaman hanya meminta **Bucket**, **Folder di bucket**, dan **URL publik**
- "Pengaturan unggahan ini sendiri (di bawah)": isi semua kolom di bawah, seperti sebelumnya
- **Tambahkan penyimpanan awan…** membuka **Pengaturan → Penyimpanan awan**; setelah Anda menambahkan satu koneksi, klik **Kembali ke unggahan gambar** di bagian atas halaman itu, dan koneksi yang Anda tambahkan langsung terpilih

Saat versi yang memiliki Penyimpanan awan pertama kali dijalankan, setiap konfigurasi unggah S3 yang terisi lengkap diubah menjadi koneksi tersimpan (dinamai sesuai konfigurasinya, dengan kunci rahasianya disimpan di PC ini, dienkripsi untuk akun Windows Anda) dan memakainya sejak saat itu; kolom-kolomnya sendiri tetap disimpan, sehingga jika Anda kembali ke versi lama, unggahan tetap berjalan. Jika akun yang sama sudah tersimpan, akun itulah yang dipakai, bukan akun kedua. Konfigurasi yang Endpoint-nya berupa alamat `http://` biasa di internet (bukan https, bukan jaringan lokal) tidak diubah dan tetap memakai kolom-kolomnya sendiri.

| Kolom | Keterangan |
|---|---|
| Endpoint | Alamat layanan; `https://` ditambahkan jika Anda tidak menuliskannya |
| Region | Wilayah; kosong berarti `us-east-1`; untuk R2 masukkan `auto` |
| Bucket | Nama bucket |
| Access Key ID / Secret Access Key | Kunci akses. Kunci rahasia disimpan terenkripsi dengan akun Windows Anda, tidak pernah dalam teks biasa |
| Alamat gaya jalur | Aktifkan untuk MinIO dan beberapa penyedia |
| Folder di bucket | Misalnya `images/${year}/${month}`; variabelnya sama seperti di 4.2; kosong berarti file ditaruh di akar bucket |
| URL publik | Domain yang dipakai orang untuk melihat gambar, misalnya `https://img.example.com`; kosong berarti memakai alamat Endpoint |

File yang diunggah diberi nama `原文件名-8位哈希.扩展名` (nama asli, hash 8 karakter, ekstensi), misalnya `截图-3fa2c91b.png`; tangkapan layar yang ditempel diberi nama `image-哈希.png` (`image-` ditambah hash). Gambar yang sama selalu mendapat nama yang sama, sehingga tidak pernah diunggah menjadi beberapa salinan.

**Contoh: Cloudflare R2**

| Kolom | Nilai |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Buat di R2 → Manage R2 API Tokens, dengan izin "Object Read & Write" |
| Folder di bucket | `images/${year}/${month}` |
| URL publik | Domain khusus yang terikat ke bucket, atau `https://pub-xxxx.r2.dev` setelah akses publik diaktifkan |

Setelah Anda menyisipkan `截图.png`, dokumen berisi:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Contoh: Tencent Cloud COS**

| Kolom | Nilai |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (gunakan wilayah bucket) |
| Region | `ap-guangzhou` |
| Bucket | Nama bucket lengkap, misalnya `blog-1250000000` |
| URL publik | Domain CDN yang terikat, atau `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Contoh: MinIO (dihosting sendiri)**

| Kolom | Nilai |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Biarkan kosong |
| Alamat gaya jalur | Aktif |
| URL publik | Biarkan kosong, atau domain reverse proxy Anda |

> Bucket harus mengizinkan akses baca publik; jika tidak, orang lain tidak akan bisa melihat gambar di dokumen Anda. Untuk format Endpoint dan Region yang tepat, ikuti dokumentasi kompatibilitas S3 dari penyedia Anda.

### 5.3 WebDAV

Menaruh gambar di koneksi WebDAV yang disimpan di **Pengaturan → Penyimpanan awan** (Synology atau NAS lain, Nextcloud, Jianguoyun, dan sebagainya).

| Kolom | Keterangan |
|---|---|
| Penyimpanan awan | Koneksi WebDAV yang tersimpan; jika belum ada, klik **Tambahkan penyimpanan awan…**, tambahkan satu, lalu klik **Kembali ke unggahan gambar** |
| Folder untuk gambar | Folder di bawah alamat koneksi, misalnya `images/${year}/${month}`; variabelnya sama seperti di 4.2; folder yang belum ada akan dibuat |
| URL publik | **Wajib.** Alamat tempat file-file ini dapat dibaca tanpa masuk akun, misalnya `https://img.example.com/` |

**Mengapa URL publik wajib**: WebDAV meminta nama pengguna dan kata sandi untuk membaca file, tetapi editor, perangkat Anda yang lain, dan pembaca Anda membuka gambar tanpa kata sandi WebDAV Anda, sehingga gambar yang ditautkan ke alamat WebDAV tidak akan tampil (dan Typedown tidak pernah menulis kata sandi ke dalam dokumen). Masukkan alamat yang menyajikan file yang sama tanpa perlu masuk akun, misalnya situs Web Station di NAS yang mengarah ke folder yang sama, atau reverse proxy yang mengizinkan pembacaan anonim (setiap file harus terbuka di alamat + folder + nama file; tautan berbagi dengan token, seperti yang dibuat Nextcloud, tidak bisa dipakai). Tautan di dokumen adalah **URL publik + folder untuk gambar + nama file**; URL publik mewakili alamat koneksi itu sendiri (bukan folder untuk gambar).

**Contoh**: alamat koneksi `https://nas.example.com:5006/photo/`, folder untuk gambar `blog/${year}`, URL publik `https://img.example.com/` (situs web yang akarnya adalah folder bersama photo di NAS). Setelah Anda menyisipkan `截图.png`, file berada di `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` dan dokumen berisi `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Penamaan file sama seperti pada S3 (nama asli, hash 8 karakter, ekstensi). Jika server menjawab 503 atau 429 (terlalu banyak permintaan, misalnya batas Jianguoyun untuk akun gratis), pesannya menyebutkan hal itu dan berapa lama harus menunggu, dan tidak ada permintaan yang dikirim ke server sampai saat itu.

### 5.4 Skrip PowerShell

Skrip mendefinisikan fungsi `Upload-Image`. Typedown memanggilnya untuk setiap gambar yang diunggah, dengan meneruskan jalur lengkap gambar; **baris terakhir yang dikeluarkan fungsi** adalah alamat gambar.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Hal yang perlu diketahui:

- Skrip dijalankan di Windows PowerShell 5.1 (`powershell.exe`), yang sudah ada di Windows, bukan PowerShell 7
- Setiap gambar mendapat waktu paling lama 60 detik; melewati batas waktu dihitung sebagai kegagalan
- Hanya baris keluaran terakhir yang tidak kosong yang diambil sebagai alamat; apa pun yang dicetak sebelumnya diabaikan
- Untuk melaporkan kesalahan, biarkan skrip melempar exception (`throw "..."`); pesannya muncul di dialog kesalahan
- Gunakan **Impor dari File / Simpan ke File** untuk mengelola skrip

**Contoh 1: baris perintah PicGo**

Pasang dulu [Node.js](https://nodejs.org/), lalu jalankan `npm install picgo -g` untuk memasang PicGo versi baris perintah (PicGo-Core), dan konfigurasikan layanan hosting gambar Anda dengan `picgo set uploader`. **Aplikasi desktop** PicGo tidak menyertakan perintah `picgo`, jadi contoh ini tidak bisa langsung dipakai dengannya.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Contoh 2: API HTTP layanan hosting gambar yang dihosting sendiri** (di sini API yang mengembalikan JSON `{"url": "..."}`)

`curl.exe` sudah ada di Windows 10 (1803 dan yang lebih baru) dan Windows 11; tidak perlu memasang apa pun. Perhatikan bahwa Anda harus menulis `curl.exe`: di PowerShell, `curl` saja adalah perintah lain. Ganti `YOUR_TOKEN` dengan token yang diberikan layanan hosting gambar Anda.

```powershell
function Upload-Image($FilePath)
{
    $json = curl.exe -sS -F "file=@$FilePath" -H "Authorization: Bearer YOUR_TOKEN" https://img.example.com/api/upload
    if ($LASTEXITCODE -ne 0) { throw "curl 上传失败（退出码 $LASTEXITCODE）" }
    $result = $json | ConvertFrom-Json
    if (-not $result.url) { throw "接口没有返回网址：$json" }
    $result.url
}
```

**Contoh 3: menyalin ke folder situs web atau folder sinkronisasi**

Hanya memakai perintah bawaan PowerShell; tidak perlu memasang apa pun.

```powershell
function Upload-Image($FilePath)
{
    $month = Get-Date -Format yyyy-MM
    $dir = "D:\site\static\img\$month"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $name = [IO.Path]::GetFileName($FilePath)
    Copy-Item -LiteralPath $FilePath -Destination $dir -Force
    "https://example.com/img/$month/" + [Uri]::EscapeDataString($name)
}
```

**Contoh 4: rclone (mendukung puluhan layanan penyimpanan dan cloud drive)**

Unduh dulu rclone dari [rclone.org](https://rclone.org/downloads/), taruh di PATH Anda, dan gunakan `rclone config` untuk menyiapkan remote bernama `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 File → Unggah gambar lokal

Mengunggah setiap **gambar lokal** di dokumen saat ini dan mengganti alamatnya di dokumen dengan alamat web:

- Mencakup `![](...)`, gambar gaya referensi, dan `<img src="...">`; alamat web, gambar `data:`, dan apa pun di dalam blok kode dibiarkan
- File yang muncul beberapa kali di dokumen hanya diunggah sekali
- Penggantian dilakukan dalam satu langkah, sehingga **satu kali urungkan (Ctrl+Z) mengembalikan semua jalur lokal**
- Gambar yang gagal diunggah tetap seperti semula, dan alasannya dicantumkan di akhir

**Riwayat unggahan**: gambar yang sudah diunggah dengan konfigurasi yang sama tidak diunggah lagi; alamat sebelumnya yang dipakai. Jika Anda menghapus file di layanan hosting gambar, buka **Pengaturan → Gambar → Riwayat unggahan** dan klik "Bersihkan" agar file-file itu diunggah lagi lain kali.

Saat Anda **Bagikan ke HedgeDoc** dokumen yang berisi gambar lokal, Typedown lebih dulu menanyakan apakah gambar-gambar itu akan diunggah: pembaca catatan tidak dapat melihat file di komputer Anda.

---

## 6. Tema

Ganti tema di **Tampilan → Tema**: Terang, Gelap, Hitam (OLED), ditambah beberapa skema warna bawaan (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Tema kustom**:

- **Tampilan → Tema → Tema kustom…** membuka perancang tema; sesuaikan warnanya dan ekspor CSS-nya
- Taruh file CSS di folder tema (untuk versi penginstal dan portabel, folder ini adalah `文档\Typedown\themes\`, yaitu `Dokumen\Typedown\themes\`; versi Store menyimpannya di data aplikasinya di `LocalState\themes\`; **Pengaturan → Penampilan → Buka folder tema** langsung membukanya), lalu klik **Tampilan → Tema → Muat ulang tema** dan tema baru muncul di menu
- Warna aksen yang ditetapkan dalam tema juga dipakai untuk tanda pilihan di kerangka dan pohon file, serta untuk sakelar, tombol, dan kotak centang di pengaturan dan dialog; tema tanpa warna aksen memakai warna aksen Windows

---

## 7. Ekspor, cetak, dan bagikan

- **File → Ekspor**: HTML, PDF (dengan bookmark), teks biasa. Format dan opsi ekspor diatur di **Pengaturan → Ekspor**. Setelah ekspor selesai, jendela menyebutkan tempat file disimpan, dengan **Buka** dan **Buka Lokasi File**; **Pengaturan → Ekspor → Setelah ekspor** dapat langsung membuka file atau foldernya
- **File → Cetak**: Alt+Shift+P
- **File → Bagikan ke HedgeDoc…**: menerbitkan dokumen ke server HedgeDoc dan memberi Anda tautan

### 7.1 Kirim ke ponsel

Baca dokumen yang sedang Anda sunting di ponsel: di PC pilih **File → Ekspor → Kirim ke ponsel** (atau ikon ponsel di bilah status), dan aplikasi Typeleaf Markdown di ponsel menerimanya. Rumus dan diagram ditata di PC sebelum dikirim, sehingga ponsel menampilkannya tanpa internet.

- **Beberapa sekaligus**: seret dokumen dari File Explorer atau bilah samping ke area penyuntingan dan lepaskan di jalur **Kirim ke ponsel** di bagian bawahnya, atau pilih beberapa di bilah samping lalu klik kanan **Kirim n dokumen ke ponsel…**. Sebuah kartu bertanya lebih dulu; lalu dokumen dikirim satu per satu di latar belakang.
- **Menambahkan ponsel**: **File → Ekspor → Membaca di ponsel…** menampilkan kode QR; pindai dengan aplikasi ponsel. Jika ponsel tidak bisa memindainya, pilih **Tidak bisa memindai? Gunakan kode pemasangan** dan ketik 8 huruf itu di ponsel. Kode QR disembunyikan setelah sekitar satu menit dan hanya berlaku sekali, selama 10 menit.
- **Enkripsi**: dokumen dienkripsi di PC dan melewati relay Typeleaf, yang hanya pernah menyimpan teks terenkripsi dan menghapusnya setelah semua ponsel menerimanya, paling lama setelah 15 hari.
- **Sebelum pengiriman pertama**: relay dijalankan oleh Typeleaf (versi aplikasi ini yang diterbitkan di Microsoft Store) dan gratis dalam batas-batasnya, tetapi ketersediaan maupun keandalannya tidak dijamin; Anda juga dapat mengirim melalui penyimpanan WebDAV atau S3 Anda sendiri (tanpa batas relay): di **Membaca di ponsel…**, pada "Ke mana dokumen dikirim", klik **Ubah…**. Pertama kali, aplikasi memberitahukan hal ini dan baru terhubung setelah Anda memilih **Aktifkan**.
- **Beberapa versi di satu PC** (Typedown dan Typeleaf, atau versi penginstal dan versi Store): masing-masing memiliki kotak masuk dan pemasangannya sendiri, terpisah dari yang lain; ponsel yang sama dapat menambahkan masing-masing, dan mencantumkannya sebagai PC yang berbeda.
- **Mematikan**: menonaktifkan **Pengaturan → Ekspor → Kirim ke ponsel** menyembunyikan semua jalan masuknya (menu, menu tab dan file, ikon bilah status); tidak ada yang dikirim ke relay.
- **Menghapus ponsel**: pilih **Hapus** di samping ponsel itu di **Membaca di ponsel…**. Kunci kemudian berganti: ponsel yang dihapus tidak bisa membaca apa pun yang dikirim setelahnya.

Memasang aplikasi ponsel, cara kerja pengiriman dan penerimaan, batas, dan pemecahan masalah: [Panduan kirim ke ponsel](user-guide.phone.id.md).

---

## 8. Folder jarak jauh (WebDAV / S3)

Jelajahi, buka, dan simpan file Markdown di NAS, Jianguoyun, Nextcloud, atau penyimpanan yang kompatibel dengan S3 (R2, OSS, COS, MinIO, dan lainnya) langsung di bilah samping.

### 8.1 Menambahkan folder jarak jauh

1. Klik panah di samping nama folder di bagian atas bilah samping, lalu pilih **Tambahkan folder jarak jauh…**.
2. Belum ada koneksi yang disimpan? Dialognya hanya berisi **Koneksi baru…**: masukkan alamat server, nama pengguna, dan kata sandi, pilih **Uji koneksi**, lalu **Simpan**; Anda kembali ke dialog dengan koneksi itu sudah terpilih.
3. Pilih koneksinya (dan untuk S3, bucket-nya), lalu klik folder untuk masuk ke dalamnya; **Tambahkan** memakai folder yang ditampilkan di atas daftar. Periksa nama yang akan ditampilkan bilah samping, lalu pilih **Tambahkan**. Saat ditambahkan, aplikasi memeriksa apakah server dapat mencegah dua perangkat saling menimpa perubahan.
4. Folder terbuka di bilah samping.

Jika ada kendala, pesannya memuat tombol untuk mengatasinya: **Edit koneksi…** (kata sandi salah, alamat salah) atau **Coba lagi** (server tidak menjawab). Folder yang dapat dibaca tetapi tidak dapat ditulisi tetap bisa ditambahkan: tombolnya menjadi **Tambahkan sebagai hanya-baca**. Di **Pengaturan → Penyimpanan awan**, setiap koneksi juga memiliki **Tambahkan folder ke bilah samping…**.

Sejak itu folder tersebut ada di menu itu bersama folder terbaru: satu klik mengarahkan bilah samping ke sana; klik kanan untuk **Hapus dari daftar** (file di server tidak disentuh). **Pengaturan → Penyimpanan awan** juga mencantumkan folder jarak jauh di bawah setiap koneksi.

### 8.2 Menjelajah

- Isi folder diambil saat Anda membukanya, satu tingkat setiap kali; "Memuat…" hanya muncul jika itu memakan waktu lebih dari satu detik, dan menutup folder menghentikannya.
- Tidak ada yang diperbarui berdasarkan pengatur waktu: tombol segarkan di bagian atas bilah samping, atau F5, mengambil ulang isi tingkat yang terbuka; saat jendela kembali ke depan, tingkat yang belum diambil lebih dari 2 menit diambil ulang.
- Tingkat dengan lebih dari 1.000 item menampilkan 1.000 lebih dulu; **Tampilkan … lagi** di bagian akhir menampilkan sisanya.
- Jika server tidak dapat dijangkau, daftar terakhir tetap ditampilkan beserta waktu pembuatannya; klik baris itu untuk mencoba lagi. Setelah memulai ulang tanpa jaringan, Anda tetap melihat daftar terakhir dan dapat membuka file yang sudah Anda unduh.

### 8.3 Membuka dan menyimpan

- Klik atau klik dua kali untuk membuka, seperti file lokal. File diunduh ke salinan kerja di PC ini; gambar yang dirujuk dokumen dengan jalur relatif ikut diunduh.
- Penyimpanan selalu masuk ke PC ini lebih dulu dan diunggah di latar belakang: **Ctrl+S** langsung mengunggah; jika simpan otomatis aktif, unggahan menyusul 3 detik setelah Anda berhenti mengetik, dan paling sering setiap 30 detik untuk dokumen yang sama. Anda tetap bisa menyunting selama unggahan berjalan; tidak ada yang menunggu jaringan.
- Lencana awan kecil di depan nama tab menandai dokumen jarak jauh (tombol folder di bilah samping juga memilikinya); ↑ menandai unggahan yang menunggu atau sedang berjalan, ! sesuatu yang perlu Anda tangani. Bilah status menampilkan "Disimpan ke X · waktu", "Disimpan di PC ini, menunggu diunggah (alasan)", dan seterusnya; klik untuk mencoba lagi.
- Jika server tidak dapat dijangkau, teks tetap ada di PC ini dan diunggah sendiri nanti; saat keluar, aplikasi menunggu paling lama 5 detik lagi, dan sisanya diunggah saat aplikasi dimulai berikutnya.
- Jika orang lain (atau perangkat lain) mengubah file di server, Anda ditanya: **Pertahankan milik saya** atau **Muat ulang**; versi yang tidak Anda pertahankan masuk ke folder Kept, dan setelah Muat ulang, Ctrl+Z mengembalikan perubahan Anda. Jika Anda tidak mengubah apa pun, versi yang lebih baru di server dimuat dengan sendirinya; jika **Muat ulang otomatis saat ada perubahan dari luar** dimatikan di Pengaturan, sebuah pemberitahuan menyebutkan adanya versi baru dan menyediakan **Muat ulang**.
- **File → Simpan sebagai Jarak Jauh…** menyimpan dokumen saat ini ke folder jarak jauh (jika belum ada, aplikasi lebih dulu menawarkan **Tambahkan folder jarak jauh…**).

### 8.4 File dan pencarian

- Klik kanan folder jarak jauh untuk File baru, Folder baru, Ganti nama, dan Hapus (dihapus di server, tidak ke Keranjang Sampah; salinan di PC ini disimpan dulu di Kept). File juga memiliki **Unduh salinan…** dan **Salin alamat jarak jauh** (tanpa kata sandi di dalamnya).
- Menyeret file jarak jauh ke folder lain di lokasi yang sama akan memindahkannya; menyeret file dari File Explorer ke folder jarak jauh mengunggah salinannya, dengan bertanya jika namanya sudah ada (Ganti, Simpan keduanya, atau Lewati).
- Pencarian di bilah samping juga bekerja di folder jarak jauh: nama file dicari di folder yang belum dibuka (paling banyak 200 folder, dan Anda dapat menghentikannya); isi hanya dicari di file yang sudah diunduh, sampai Anda memilih **Cari di seluruh isi folder jarak jauh…**, yang mengunduh sisanya untuk mencarinya dan lebih dulu memberi tahu kira-kira seberapa banyak jika jumlahnya besar.
- **Buka cepat** (Ctrl+P) di folder jarak jauh menawarkan file-filenya dari folder yang sudah dibuka, tanpa bertanya lagi ke server.

---

## 9. Tanya jawab

**Gambar tidak tampil**

- Gambar lokal: periksa apakah jalurnya benar relatif terhadap folder dokumen; selama dokumen belum disimpan, jalur relatif didasarkan pada "Folder akar gambar default"
- Gambar web: periksa apakah alamatnya bisa dibuka di peramban

**Unggah gambar gagal**

- Coba dulu **Uji unggahan** di halaman konfigurasi dan baca pesan kesalahannya
- Pastikan sakelar "Aktifkan" pada konfigurasi aktif dan konfigurasi itu dipilih di **Pengaturan → Gambar → Unggah dengan**
- S3: periksa Endpoint, Region, izin kunci, dan pengaturan baca publik bucket; dengan koneksi tersimpan, gunakan **Edit → Uji koneksi** di **Pengaturan → Penyimpanan awan**
- WebDAV: jika pesannya menyebut folder tidak ditemukan, periksa apakah alamat koneksi diakhiri dengan nama folder bersama dan `/` (misalnya `https://nas:5006/share/`); jika server untuk sementara menolak permintaan, coba lagi setelah waktu yang disebutkannya
- Jika pesannya menyebut penyimpanan awan yang dipakai unggahan ini sudah tidak tersimpan: koneksi itu telah dihapus di **Pengaturan → Penyimpanan awan**; pilih koneksi lain di konfigurasi unggahan
- PowerShell: pastikan keluaran terakhir skrip adalah alamatnya; Anda dapat menjalankan `Upload-Image 'C:\某张图片.png'` secara manual di jendela PowerShell lebih dulu dan melihat keluarannya

**Dokumen panjang lambat dibuka atau tampil tidak benar**

- Dokumen panjang digambar secara bertahap: dokumen terbuka di posisi terakhir Anda, dan sisanya digambar di latar belakang. Jika ada yang tampak salah saat dokumen dibuka, matikan **Pengaturan → Editor → Gambar dokumen panjang secara bertahap** agar semuanya digambar sekaligus
- **Prediksi tata letak dokumen panjang (eksperimental)** (di halaman yang sama): bilah gulir dan lompatan dari kerangka lebih akurat pada dokumen panjang

**Melaporkan masalah**

Gunakan item umpan balik di menu **Bantuan** (juga di balik tombol **Kirim Umpan Balik** di **Pengaturan → Tentang**). Sertakan nomor versi dan langkah-langkah untuk mereproduksi masalah: versinya ada di halaman **Pengaturan → Tentang**; klik **Buka Folder Log** di halaman itu dan lampirkan `debug.log` dari sana. Log tetap berada di komputer Anda dan tidak pernah diunggah secara otomatis.
