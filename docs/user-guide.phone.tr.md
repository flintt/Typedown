# Telefona gönderme kılavuzu

Typedown, düzenlediğiniz Markdown belgesini okumak için telefonunuza gönderebilir. Dizgiyi (formüller, Mermaid ve diğer diyagramlar, kod vurgulama) bilgisayar yapar, telefon yalnızca sonucu gösterir; bu nedenle telefonda okuduğunuz şey bilgisayardan yapılan dışa aktarımla aynıdır ve alındıktan sonra çevrimdışı da okunabilir. Telefon uygulaması yalnızca okuma içindir; düzenleme yapamaz.

Telefon uygulaması şu anda yalnızca İngilizce ve Çince olduğundan düğmeleri burada İngilizce verilmiştir.

## Hazırlık

1. Telefona **Typeleaf Markdown** uygulamasını yükleyin (Android 8.0 veya üzeri). Nereden alınır (Google Play ya da doğrudan APK): https://typeleaf.uk/phone
2. Bilgisayarda Typedown'i açın ve **Dosya → Dışa aktar → Telefonda okuma…** seçeneğini seçin: bir pencerede QR kodu görünür.
3. Telefon uygulamasında **Scan pairing code** (Eşleştirme kodunu tara) seçeneğini seçin ve bilgisayardaki QR kodunu tarayın. Telefon bilgisayarın eklendiğini, bilgisayardaki pencere de bir telefonun eklendiğini gösterdiğinde hazırsınız.

QR kodu bu bilgisayarın gelen kutusunun anahtarıdır: yaklaşık bir dakika sonra gizlenir (**Yeni kod** onu yeniden gösterir) ve 10 dakika içinde yalnızca bir kez kullanılabilir. Ekran görüntüsünü almayın ve kimseye göndermeyin.

### Telefon kodu tarayamıyorsa

- **Eşleştirme kodu**: bilgisayardaki **Telefonda okuma…** penceresinde **Tarayamıyor musunuz? Eşleştirme kodu kullanın** seçeneğini seçin; pencerede 8 harf görünür (örneğin `KQPM-TXRD`). Telefonda **Enter pairing code** (Eşleştirme kodunu gir) seçeneğini seçin ve bu harfleri yazın (büyük/küçük harf fark etmez; tire isteğe bağlıdır). Eşleştirme kodu 10 dakika içinde yalnızca bir kez kullanılabilir; tek bir hatalı deneme onu geçersiz kılar ve bilgisayardan yeni bir kod almanız gerekir. Eşleştirme sırasında bilgisayardaki pencereyi açık tutun.
- **Paste pairing text** (Eşleştirme metnini yapıştır): QR kodunun metni telefona başka bir yolla da ulaştırılıp **Paste pairing text** ile yapıştırılabilir.

Bir bilgisayara birden fazla telefon, bir telefona da birden fazla bilgisayar eklenebilir (bilgisayar dahil, gelen kutusu başına en fazla 8 cihaz).

## Gönderme

- Belge açıkken **Dosya → Dışa aktar → Telefona gönder** seçeneğini veya durum çubuğundaki telefon simgesini seçin (gönderim sırasında dönen bir halkaya dönüşür). Sağ üstteki kart gönderildiğini bildirir, ardından sonucu gösterir.
- Aynı belgeyi yeniden göndermek onu telefonda günceller; telefon önceki sürümü saklar (belgenin menüsündeki **Previous version** (Önceki sürüm)).
- **Resimler**: belgenin yanındaki ve bu bilgisayarın başka yerlerindeki resimler de birlikte gönderilir (her biri en fazla 8 MB, toplamda yaklaşık 9 MB; bunu aşanlar atlanır ve sonuçta belirtilir). Web resimleri pakete eklenmez ve okuyucunun menüsünde **Load web pictures** (Web resimlerini yükle) seçeneğini seçene kadar telefon onları yüklemez.
- **Kaydedilmemiş yeni bir belge** de gönderilebilir; belge açık kaldığı sürece yeniden göndermek aynı belgeyi günceller.

## Telefonda alma ve okuma

- **Alma**: telefon, uygulamayı açtığınızda ya da uygulamaya geri döndüğünüzde ve listeyi aşağı çektiğinizde yeni belgeleri denetler.
- **Liste**: en yeniler önce, sık kullanılanlar en üstte; başlıklarda, bilgisayarlarda, dosya adlarında ve metinde arama yapılabilir; silmek için sola kaydırın (**Undo** (Geri al) ile); her belgenin menüsünde **Favourite** (Sık kullanılan), **Previous version** (Önceki sürüm), **Share Markdown** (Markdown'u paylaş) ve **Delete** (Sil) bulunur.
- **Okuma**: aşağı doğru okudukça çubuk kaybolur, yukarı kaydırdığınızda veya metne dokunduğunuzda geri gelir; çubukta içindekiler ve bir menü vardır. Okuma ayarlarından metin boyutu, satır aralığı ve tema (sistem, açık, koyu, sepya) ayarlanır. Bir resmi tam ekran görmek için ona dokunun, yakınlaştırmak için iki parmakla sıkıştırın; web bağlantıları telefonun tarayıcısında açılır. Belge, kaldığınız yerden açılır.

## Gizlilik ve güvenlik

- Belgeler bilgisayarda rastgele oluşturulan bir anahtarla (AES-256-GCM) şifrelenir ve yalnızca şifreli metni tutan, onu okuyamayan Typeleaf aktarıcısından geçer; hesap oluşturmanız gerekmez.
- Aktarıcı, her telefon şifreli metni aldığı anda onu siler; alınmayanlar kotaya göre 3 ila 15 gün sonra silinir.
- Anahtarlar, belirteçler ve belgeler bilgisayarda ve telefonda kalır; telefonun verileri sistem yedeklerine dahil edilmez. Telefon uygulamasındaki **App lock** (Uygulama kilidi), uygulama açılırken telefonun ekran kilidini ister ve içeriği son uygulamalar ekranında ve ekran görüntülerinde gizler.

## Kaldırma ve yeniden ekleme

- **Bilgisayarda bir telefonu kaldırma**: **Telefonda okuma…** içinde telefonun yanındaki **Kaldır** seçeneğini seçin. Bilgisayar anahtarı değiştirir ve yenisini diğer telefonlara gönderir; kaldırılan telefon bundan sonra gönderilen hiçbir şeyi okuyamaz. O telefonun listesinde bilgisayarın onu kaldırdığı yazar; yeniden eklemek için yeni bir kod tarayın.
- **Telefonda bir bilgisayarı kaldırma**: **Settings → PCs → Remove** (Ayarlar → Bilgisayarlar → Kaldır): telefon o bilgisayardan belge almayı bırakır.

## Kotalar

- **Ücretsiz**: bir gelen kutusu henüz alınmamış en fazla 5 MB tutar ve 3 güne kadar saklar; bir belge (resimler dahil) şifrelenmiş hâliyle en fazla 2 MB olabilir; günde en fazla 20 belge. Typedown kullanıcıları da bu katmanı kullanabilir.
- **Pro**: 25 MB, 7 gün saklama; bir belge en fazla 10 MB; günde en fazla 100.
- **Store Plus** (yakında): 50 MB, 15 gün saklama; bir belge en fazla 25 MB; günde en fazla 200.
- **Test süresince** (2026 sonuna kadar) herkes en az Pro kotasına sahiptir.
- Gönderme ve alma ağ gerektirir; gelmiş belgeleri okumak gerektirmez.

## Sorun giderme

- **Kod kullanılmış veya süresi dolmuş**: bilgisayarda yeni bir QR kodu gösterin veya yeni bir eşleştirme kodu alın.
- **Telefon bir bilgisayarın kendisini kaldırdığını söylüyor**: o bilgisayarda yeniden bir QR kodu gösterin ve tarayın.
- **Hiçbir şey gelmiyor**: yeniden denetlemek için listeyi aşağı çekin; yine bir şey gelmiyorsa bilgisayarın gönderildiğini bildirdiğinden ve bu telefonun bilgisayardaki **Telefonda okuma…** listesinde hâlâ bulunduğundan emin olun.
- **Telefon bazı belgeler için uygulama güncellemesi gerektiğini söylüyor**: bilgisayar daha yeni bir biçim kullandı; telefon uygulamasını güncelleyin.
- **Bilgisayar, bir telefonu kaldırdıktan sonra anahtar değişikliğini tamamlamaya çalıştığını söylüyor**: yeni anahtar henüz gönderilemedi; gönderim, anahtar gidene kadar bekler ve çevrimiçi olunca yeniden denenir.
- **Bilgisayar eşleştirmesinin kaybolduğunu söylüyor ve baştan başlamayı öneriyor**: bu bilgisayarda kayıtlı gelen kutusu anahtarı okunamıyor; **Baştan başla** seçeneğinden sonra telefonlarınızı yeniden ekleyin.
