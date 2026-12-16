# Telefona gönderme kılavuzu

Typedown, düzenlediğiniz Markdown belgesini okumak için telefonunuza gönderebilir. Dizgiyi (formüller, Mermaid ve diğer diyagramlar, kod vurgulama) bilgisayar yapar, telefon yalnızca sonucu gösterir; bu nedenle telefonda okuduğunuz şey bilgisayardan yapılan dışa aktarımla aynıdır ve alındıktan sonra çevrimdışı da okunabilir. Telefon uygulaması yalnızca okuma içindir; düzenleme yapamaz.

Telefon uygulaması şu anda yalnızca İngilizce ve Çince olduğundan düğmeleri burada İngilizce verilmiştir.

## Hazırlık

1. Telefona **Typeleaf Markdown** uygulamasını yükleyin (Android 8.0 veya üzeri). Nereden alınır (Google Play ya da doğrudan APK): https://typeleaf.uk/phone
2. Bilgisayarda Typedown'i açın ve **Dosya → Dışa aktar → Telefonda okuma…** seçeneğini seçin. Henüz telefon eklenmemişse pencere doğrudan **Telefon ekle** adımına geçer ve bir QR kodu gösterir (altındaki küçük kod yalnızca uygulamanın indirme sayfasını açar; eşleştirme için değildir). Eklenmiş telefonlar varsa önce bunları listeler; **Telefon ekle** QR kodunu gösterir.
3. Telefon uygulamasında **Scan pairing code** (Eşleştirme kodunu tara) seçeneğini seçin ve bilgisayardaki QR kodunu tarayın. Telefon bilgisayarın eklendiğini, bilgisayardaki pencere de bir telefonun eklendiğini gösterdiğinde hazırsınız.

QR kodu bu bilgisayarın gelen kutusunun anahtarıdır: yaklaşık bir dakika sonra gizlenir (**Yeni QR kodu göster** başka bir kod gösterir) ve 10 dakika içinde yalnızca bir kez kullanılabilir. Ekran görüntüsünü almayın ve kimseye göndermeyin. QR kodu ve eşleştirme kodu aynı anda değil, tek tek gösterilir; aralarında alttaki bağlantıyla geçilir. **İptal** telefon listesine döner.

### Telefon kodu tarayamıyorsa

- **Eşleştirme kodu**: bilgisayardaki **Telefonda okuma…** penceresinde **Tarayamıyor musunuz? Eşleştirme kodu kullanın** seçeneğini seçin; QR kodunun yerinde 8 harf görünür, örneğin `KQPM-TXRD` (**Bunun yerine QR kodunu kullan** geri döner). Telefonda **Enter pairing code** (Eşleştirme kodunu gir) seçeneğini seçin ve bu harfleri yazın (büyük/küçük harf fark etmez; tire isteğe bağlıdır). Eşleştirme kodu 10 dakika içinde yalnızca bir kez kullanılabilir; tek bir hatalı deneme onu geçersiz kılar ve bilgisayardan yeni bir kod almanız gerekir. Eşleştirme sırasında bilgisayardaki pencereyi açık tutun.
- **Paste pairing text** (Eşleştirme metnini yapıştır): QR kodunun metni telefona başka bir yolla da ulaştırılıp **Paste pairing text** ile yapıştırılabilir.

Bir bilgisayara birden fazla telefon, bir telefona da birden fazla bilgisayar eklenebilir (bilgisayar dahil, gelen kutusu başına en fazla 8 cihaz). Listede bir telefonun yanındaki kalem simgesiyle ona bir ad verebilirsiniz (ad yalnızca bu bilgisayarda saklanır).

### Kendi bulut depolamanız üzerinden gönderme

Varsayılan aktarıcı yerine kendi WebDAV (Nextcloud, NAS, Jianguoyun…) veya S3 uyumlu depolamanızı (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…) kullanabilirsiniz:

1. **Ayarlar → Bulut depolama** bölümünde **Bulut depolama ekle…** seçeneğini seçin; bir ad, adres, kullanıcı adı ve parola girin (S3 için: uç nokta, bölge ve erişim anahtarı), **Bağlantıyı test et** düğmesini, ardından **Kaydet** düğmesini seçin. Parolalar ve anahtarlar bu bilgisayarda, Windows hesabınız için şifrelenmiş olarak saklanır; bu sayfada bir bağlantıyı kaldırmak depolamadaki hiçbir şeyi silmez.
2. **Telefonda okuma…** penceresinin üstünde **Değiştir…** düğmesini seçin, **Belgeler nereye gider** altında bu depolamayı seçin, telefonların gelen kutusu olacak klasörü girin (S3 için bucket'ı da) – telefonlar için başka kimlik bilgileri önerilir – ve **Kaydet ve kullan** düğmesini seçin. Henüz depolama eklenmemişse **Bulut depolama ekle…** ayarlar sayfasını açar; depolama eklendikten sonra **Telefonda okumaya dön** ile devam edersiniz.
3. Telefon eklerken önce bir QR kodu geçiş ifadesi (en az 6 karakter) belirlenir, ardından **QR kodunu göster** seçilir; telefonda kodu taradıktan sonra aynı geçiş ifadesini yazarsınız. Kod oldukça sıktır: telefon okuyamazsa **Daha büyük göster** (veya koda tıklamak) kodu tüm pencereye yayar; herhangi bir yere tıklamak veya Esc tuşu onu kapatır.

Bazı hizmetler istek sayısını sınırlar (Jianguoyun ücretsiz hesaplarında 30 dakikada yaklaşık 600) ve sınır aşılınca bir süre 503 yanıtı verir. Bilgisayar yalnızca QR kodu veya eşleştirme kodu gösterilirken her 5 saniyede bir yeni telefon olup olmadığına bakar; 503 alınca durur, nedenini pencerenin üstünde bildirir ve birkaç dakika sonra yeniden çalışır.

## Gönderme

- Belge açıkken **Dosya → Dışa aktar → Telefona gönder** seçeneğini veya durum çubuğundaki telefon simgesini seçin (gönderim sırasında dönen bir halkaya dönüşür). Sağ üstteki kart gönderildiğini bildirir, ardından sonucu gösterir.
- Aynı belgeyi yeniden göndermek onu telefonda günceller; telefon önceki sürümü saklar (belgenin menüsündeki **Previous version** (Önceki sürüm)).
- **Resimler**: belgenin yanındaki ve bu bilgisayarın başka yerlerindeki resimler de birlikte gönderilir (her biri en fazla 8 MB, toplamda yaklaşık 9 MB; bunu aşanlar atlanır ve sonuçta belirtilir). Web resimleri pakete eklenmez ve okuyucunun menüsünde **Load web pictures** (Web resimlerini yükle) seçeneğini seçene kadar telefon onları yüklemez.
- **Kaydedilmemiş yeni bir belge** de gönderilebilir; belge açık kaldığı sürece yeniden göndermek aynı belgeyi günceller.

### Birkaç belge birden

- **Düzenleme alanına sürükleme**: bir veya daha fazla Markdown ya da metin dosyasını (veya bir klasörü: doğrudan içindeki dosyalar) Dosya Gezgini'nden ya da kenar çubuğundan düzenleme alanına sürükleyin. Alanın üzerinde iki bölge belirir: **Aç** ve alt kenar boyunca bir **Telefona gönder** şeridi; işaretçinin altındaki bölge vurgulanır. **Telefona gönder** üzerine bırakılan dosyalar önce bir karta gider, asla doğrudan telefona gitmez; **Aç** üzerine bırakılanlar eskisi gibi açılır.
- **Kenar çubuğunda birkaç dosya**: Ctrl+tıklama dosyaları tek tek, Shift+tıklama art arda bir grubu seçer; bunlardan birine sağ tıklayıp **n belgeyi telefona gönder…** seçeneğini seçin.
- **Kart**: her belge adı ve boyutuyla listelenir. Her biri önce denetlenir (dizilir, resimleri paketlenir) ve hepsi hazır olduğunda gönderilebilir; gönderilemeyen bir belge nedeniyle birlikte gri görünür (çok büyük, okunamıyor, belge başına boyut sınırını ya da bugünkü sayıyı aşıyor). Aktarıcı üzerinden gönderirken kart bunlardan kaçının gönderilebileceğini de belirtir. Kaydedilmemiş değişiklikleri olan bir belge düzenleyicide nasılsa öyle gider. İki veya daha fazla telefon varsa gönderilecek olanları işaretleyin. **n belgeyi gönder** seçeneğini seçin.
- **Gönderim sırasında**: belgeler arka planda tek tek dizilir ve gönderilir, sekme değiştirilmez ve siz düzenlemeye devam edersiniz. Durum çubuğu telefon simgesinin yanında "Gönderiliyor 2/5" gösterir ve yanında durdurma düğmesi vardır. Bitince bir bildirim her sonucu listeler; **Gönderilmeyen n belgeyi yeniden dene** kalanları gönderir. Gönderim sırasında son pencereyi kapatmak önce sorar: göndermeye devam mı, yoksa durdurup kapatmak mı.
- Bir seferde en fazla 20: 20'den fazlası bırakılırsa hiçbiri gönderilmez, bu yüzden onları daha küçük gruplar hâlinde bırakın. Markdown ya da metin olmayan dosyalar atlanır.

## Telefonda alma ve okuma

- **Alma**: telefon, uygulamayı açtığınızda ya da uygulamaya geri döndüğünüzde ve listeyi aşağı çektiğinizde yeni belgeleri denetler.
- **Liste**: en yeniler önce, sık kullanılanlar en üstte; başlıklarda, bilgisayarlarda, dosya adlarında ve metinde arama yapılabilir; silmek için sola kaydırın (**Undo** (Geri al) ile); her belgenin menüsünde **Favourite** (Sık kullanılan), **Previous version** (Önceki sürüm), **Share Markdown** (Markdown'u paylaş) ve **Delete** (Sil) bulunur.
- **Okuma**: aşağı doğru okudukça çubuk kaybolur, yukarı kaydırdığınızda veya metne dokunduğunuzda geri gelir; çubukta içindekiler ve bir menü vardır. Okuma ayarlarından metin boyutu, satır aralığı ve tema (sistem, açık, koyu, sepya) ayarlanır. Bir resmi tam ekran görmek için ona dokunun, yakınlaştırmak için iki parmakla sıkıştırın; web bağlantıları telefonun tarayıcısında açılır. Belge, kaldığınız yerden açılır.

## Gizlilik ve güvenlik

- Belgeler bilgisayarda rastgele oluşturulan bir anahtarla (AES-256-GCM) şifrelenir ve yalnızca şifreli metni tutan, onu okuyamayan Typeleaf aktarıcısından geçer; hesap oluşturmanız gerekmez.
- Eşleştirilmiş tüm telefonlar alımı onayladığında aktarıcı şifreli içeriği siler. Ücretsiz kotada henüz alınmamış belgeler en fazla 3 gün saklanır.
- Anahtarlar, belirteçler ve belgeler bilgisayarda ve telefonda kalır; telefonun verileri sistem yedeklerine dahil edilmez. Telefon uygulamasındaki **App lock** (Uygulama kilidi), uygulama açılırken telefonun ekran kilidini ister ve içeriği son uygulamalar ekranında ve ekran görüntülerinde gizler.

## Kaldırma ve yeniden ekleme

- **Bilgisayarda bir telefonu kaldırma**: **Telefonda okuma…** içinde telefonun yanındaki **Kaldır** seçeneğini seçin. Bilgisayar anahtarı değiştirir ve yenisini diğer telefonlara gönderir; kaldırılan telefon bundan sonra gönderilen hiçbir şeyi okuyamaz. O telefonun listesinde bilgisayarın onu kaldırdığı yazar; yeniden eklemek için yeni bir kod tarayın.
- **Telefonda bir bilgisayarı kaldırma**: **Settings → PCs → Remove** (Ayarlar → Bilgisayarlar → Kaldır): telefon o bilgisayardan belge almayı bırakır.

## Kotalar

- **Ücretsiz**: bir gelen kutusu henüz alınmamış en fazla 5 MB tutar ve 3 güne kadar saklar; bir belge (resimler dahil) şifrelenmiş hâliyle en fazla 2 MB olabilir; günde en fazla 20 belge.
- Bunlar ücretsiz sınırlardır; daha büyük sınırlar sunan bir sürüm bunları kendi kılavuzunda açıklar.
- Gönderme ve alma ağ gerektirir; gelmiş belgeleri okumak gerektirmez.

## Sorun giderme

- **Kod kullanılmış veya süresi dolmuş**: bilgisayarda **Yeni QR kodu göster** veya **Yeni kod al** seçeneğini seçin.
- **Depolama şimdilik istekleri reddediyor (503)**: büyük olasılıkla hizmetin sınırını aşan sayıda istek yapıldı; birkaç dakika sonra yeniden deneyin.
- **Telefon bir bilgisayarın kendisini kaldırdığını söylüyor**: o bilgisayarda yeniden bir QR kodu gösterin ve tarayın.
- **Hiçbir şey gelmiyor**: yeniden denetlemek için listeyi aşağı çekin; yine bir şey gelmiyorsa bilgisayarın gönderildiğini bildirdiğinden ve bu telefonun bilgisayardaki **Telefonda okuma…** listesinde hâlâ bulunduğundan emin olun.
- **Telefon bazı belgeler için uygulama güncellemesi gerektiğini söylüyor**: bilgisayar daha yeni bir biçim kullandı; telefon uygulamasını güncelleyin.
- **Bilgisayar, bir telefonu kaldırdıktan sonra anahtar değişikliğini tamamlamaya çalıştığını söylüyor**: yeni anahtar henüz gönderilemedi; gönderim, anahtar gidene kadar bekler ve çevrimiçi olunca yeniden denenir.
- **Bilgisayar eşleştirmesinin kaybolduğunu söylüyor ve baştan başlamayı öneriyor**: bu bilgisayarda kayıtlı gelen kutusu anahtarı okunamıyor; **Baştan başla** seçeneğinden sonra telefonlarınızı yeniden ekleyin.
