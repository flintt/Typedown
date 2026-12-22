# Typedown Kullanım Kılavuzu

Typedown, Windows için bir WYSIWYG Markdown düzenleyicisidir: yazarken gördüğünüz şey biçimlendirilmiş sayfadır, kaydedilen ise herhangi bir düzenleyicinin açabileceği düz bir `.md` metin dosyasıdır.

Bu kılavuz 1.4 sürümünü anlatır. Menü ve ayar adları Türkçe arayüzde göründükleri gibi verilmiştir; arayüz dilini **Ayarlar → Genel** altında değiştirebilirsiniz.

- [1. Hızlı başlangıç](#1-hızlı-başlangıç)
- [2. Dört mod](#2-dört-mod)
- [3. Biçimlendirme ve kısayollar](#3-biçimlendirme-ve-kısayollar)
- [4. Resimler](#4-resimler)
- [5. Resim yükleme](#5-resim-yükleme)
- [6. Temalar](#6-temalar)
- [7. Dışa aktarma, yazdırma ve paylaşma](#7-dışa-aktarma-yazdırma-ve-paylaşma)
- [8. Uzak klasörler (WebDAV / S3)](#8-uzak-klasörler-webdav--s3)
- [9. Sık sorulan sorular](#9-sık-sorulan-sorular)

---

## 1. Hızlı başlangıç

**Dosya açma**: Dosya → Aç (Ctrl+O) ya da bir `.md` dosyasını pencereye sürükleyin. Her belge kendi sekmesinde açılır; sekmeler arasında Ctrl+Tab / Ctrl+Shift+Tab ile geçilir, Ctrl+W bir sekmeyi kapatır. Sekme çubuğunun üzerinde fare tekerleği de sekme değiştirir: son sekmeden sonra başa döner; **Ayarlar → Genel → Fare tekerleği sekmeler arasında döner** kapalıyken iki uçta durur.

**Klasör açma**: Dosya → Klasörü aç. Soldaki kenar çubuğunun (Ctrl+Shift+L gösterir/gizler; **Ayarlar → Görünüş → Kenar çubuğu sağda** onu sağa taşır) iki sayfası vardır:

- **Dosyalar**: klasördeki belgeler. Tek tıklama dosyayı önizler (başka bir dosya açtığınızda sekmenin yerini o alır); çift tıklama dosyayı gerçekten açar. Kenar çubuğunun üstündeki büyüteç tüm klasörde arar (Ctrl+Shift+F): önce adı eşleşen dosya ve klasörler Dosya adları altında, ardından metni aranan sözcükleri içeren dosyalar, bulundukça İçerik altında listelenir. Hem adı hem metni eşleşen bir dosya yalnızca bir kez, Dosya adları altında, "İçerik de eşleşiyor" işaretiyle listelenir. Dosya adları, Tümünü göster seçilene kadar beş sonuç gösterir; bir grubun başlığı onu daraltır. Bir klasöre tıklamak onu Dosyalar ağacında gösterir; bir dosyaya tıklamak onu açar ve metni eşleştiyse sözcükleri içinde bulur. Arama önce öndeki belgenin klasörüne, sonra Dosyalar ağacının gösterdiği klasöre bakar; belge o klasörde değilse yanındaki dosyalar, önlerinde klasörlerinin adıyla listelenir Kenar çubuğunun üstünde klasör adının sağındaki iki düğme bu klasörde **Yeni dosya** veya **Yeni klasör** oluşturur; ağacın son satırının altında bırakılan boşluğa sağ tıklamak da aynısını sunar.
- **Anahat**: geçerli belgenin başlıkları; birine tıklayınca oraya atlanır. Yazarken (kaynak kodu modunda da) altında bulunduğunuz başlık vurgulanır

**Kaydetme**: Ctrl+S; Farklı kaydet için Ctrl+Shift+S. Yeni bir belge ilk kez kaydedilirken dosya adı olarak ilk 1. düzey başlığı (`# Başlık`) önerilir. Kaydedilmemiş değişiklikler düzenli olarak yedeklenir; uygulama beklenmedik biçimde kapanırsa bir sonraki açılışta geri yüklenir. Bir sonraki başlangıçta, geçen sefer açık olan sekmeler kendiliğinden geri gelir. Kaydedilmemiş değişiklikleri olan bir belgeyi kapatırken kaydedilip kaydedilmeyeceği sorulur; **Ayarlar → Genel → Kapatırken kaydedilmemiş değişiklikleri koru** açıkken sorulmaz ve kaydedilmemiş belgeler, hâlâ kaydedilmemiş olarak işaretli, bıraktığınız gibi geri gelir.

**Başka bir programın değiştirdiği dosya**: dosya yeniden yüklenir (**Dış değişiklikte otomatik yeniden yükle**), ama önce sorulur (**Yeniden yüklemeden önce sor**). Bu ayar kapalıysa, sizin kaydedilmemiş değişikliğiniz olmayan bir belge hiçbir pencere açılmadan hemen diskten yüklenir; kaydedilmemiş değişiklikler varsa yine önce sorulur, böylece metninizden hiçbir şey kaybolmaz. Bu durumda bile diskteki sürümü soru sormadan yüklemek için **Kaydedilmemiş değişiklikler olsa da diskte değişen dosyayı yeniden yükle** ayarını açın (varsayılan olarak kapalıdır): değişiklikleriniz, Ctrl+Z ile geri getirilebilen bir kopya olarak saklanır. Soru geldiğinde ve sizin de değişiklikleriniz varsa iki sürümden hiçbiri kaybolmaz: varsayılan **Benimkini koru** (Enter) seçeneğidir ve diskteki sürüm bir kopya olarak kaydedilir; **Yeniden yükle** seçilirse sizinki kopya olarak kaydedilir ve Ctrl+Z onu geri getirir. Kopyalar uygulama verilerindeki Backup\Kept klasöründedir; soru penceresi tam yolu gösterir. Dosyanın başka bir program tarafından fark edilmeden değiştirildiğini gören bir kaydetme (örneğin o sırada **Dış değişiklikte otomatik yeniden yükle** kapalıyken) de üzerine yazmak yerine önce sorar ve size sorulurken otomatik kaydetme hiçbir şey yazmaz. Yeniden açtığınız bir belge, düzenlemeyi bıraktığınız yere döner (**İmleç konumunu hatırla**). Bu üç ayar da **Ayarlar → Genel** altındadır.

**Dosya kodlamaları**: BOM'suz bir dosya, içeriğinin gösterdiği kodlamayla okunur: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252 ya da işaretsiz UTF-16. Birebir geri okunamayan bir dosyanın üzerine otomatik kaydetme asla yazmaz; elle kaydetmede de önce UTF-8 olarak kaydedilip kaydedilmeyeceği sorulur. Durum çubuğundaki kodlama öğesi dosyayı başka bir kodlamayla yeniden açar.

**Ayarlar**: Ctrl+, ya da pencerenin sağ üst köşesindeki dişli simgesi.

**Varsayılan uygulama**: yükleyici, `.md` dosyalarının varsayılan olarak bu uygulamayla açılıp açılmayacağını seçmenize izin verir; her iki durumda da uygulama "Birlikte aç" listesinde ve Windows'un Varsayılan uygulamalar ayarında yer alır. Kaldırıldığında oradan da silinir.

**Yardım** menüsü: **Kullanım kılavuzu** (bu kılavuz), **Kısayollar** (ayarların kısayollar sayfası), geri bildirim (bkz. bölüm 9) ve **Hakkında**.

**Giriş sayfası**: boş bir sekme giriş sayfasını gösterir: yeni belge, dosya ya da klasör açma, sık kullanılanlarınız ve son açtığınız dosya ve klasörler. Boş belgede yazmak için doğrudan yazmaya başlayın. Dosya → Giriş (Ctrl+Shift+H) ya da sekme çubuğunun solundaki ⌂ hiçbir şeyi kapatmadan onu geri getirir. Ayarlar → Genel → Başlangıç altında kapatılabilir.

**Son kullanılan dosyalar ve sık kullanılanlar**: Dosya → Son kullanılanları aç dosyaları, Klasörler alt menüsünde de klasörleri listeler. Her girdi adı ve içinde bulunduğu klasörü gösterir; tam yol için üzerine gelin. Artık var olmayan bir dosya ya da klasör soluk gösterilir. Bir girdiyi kaldırmak için sağ tıklayın (ya da Delete tuşuna basın); **Son kullanılan dosyaları temizle** ve Klasörler alt menüsündeki **Son kullanılan klasörleri temizle** iki listeyi ayrı ayrı boşaltır. **Ayarlar → Genel** altında **Son açılan dosyaları hatırla** ayarını kapatabilir ya da **Son dosya ve klasörleri temizle** ile iki listeyi birden boşaltabilirsiniz. Kenar çubuğundaki bir dosya ya da klasöre veya bir sekmeye sağ tıklayarak onu sık kullanılanlarınıza ekleyin; bunlar dosya ağacının üstünde görünür. Ağacın gösterdiği klasör için ağacın boş alanına ya da kenar çubuğunun üstündeki klasör adına sağ tıklayın → **Sık kullanılanlara ekle**. Ağaçtan silinen bir dosya ya da klasör (sağ tıklama → **Sil**) Geri Dönüşüm Kutusu'na gider ve ağaçtan çıkar; açık bir belge de. Kenar çubuğunun üstündeki klasör adı, bir üst düzeye, yukarıdaki bir klasöre ya da sık kullanılan veya son kullanılan bir klasöre gitmek için bir menü açar.

**Bilmeye değer diğer ayarlar**:

- **Ayarlar → Görünüş → Kompakt mod**: menü çubuğu ve başlık aynı satırda
- **Ayarlar → Görünüş → Pencere animasyonları** (varsayılan olarak kapalı): kapalıyken sayfalar, kenar çubuğu ve menüler anında görünür, ayarlar da daha hızlı açılıp kapanır; açıkken sayfalar kayarak gelir, menüler yavaşça belirir
- **Ayarlar → Genel → Yerel otomasyona izin ver** (varsayılan olarak kapalı): bu bilgisayarda çalıştırdığınız programlar açık belgeleri okuyup düzenleyebilir; bir program bağlandığında pencere başlığı bunu gösterir. **Programların yaptığı değişiklikleri vurgula**, böyle bir programın değiştirdiği metni kısa süre vurgular
- **Ayarlar → Genel → Simge durumuna küçültünce belleği bırak** (varsayılan olarak kapalı): simge durumuna küçültülmüş bir pencerenin düzenleyicisi bırakabildiği belleği geri verir (uzun bir belgeyle yaklaşık 1 GB); pencerenin geri gelmesi biraz daha uzun sürebilir
- **Ayarlar → Genel → Varsayılan Markdown düzenleyicisi**: **Varsayılan uygulamaları aç**, Windows Ayarları'nda Varsayılan uygulamaları açar; orada `.md` dosyaları için bu uygulamayı seçersiniz (Windows bir uygulamanın kendini varsayılan yapmasına izin vermez: orada bir kez seçersiniz)

---

## 2. Dört mod

| Mod | Nasıl açılır | Ne işe yarar |
|---|---|---|
| Görsel düzenleme | Varsayılan | WYSIWYG: doğrudan biçimlendirilmiş sayfanın üzerine yazarsınız |
| Kaynak kodu modu | Görünüm → Kaynak kodu modu, Ctrl+/ | Ham Markdown'u düzenleme |
| Okuma modu | Görünüm → Okuma modu, Ctrl+Shift+R | Salt okunur, böylece hiçbir şey yanlışlıkla değişmez; yine de seçip kopyalayabilirsiniz |
| Odak / Daktilo modu | F8 / F9 | Odak modu diğer paragrafları soluklaştırır; Daktilo modu geçerli satırı ekranın ortasında tutar |

Düz metin dosyalarında (`.txt`, `.text`, `.log` ile yapılandırma ve veri dosyaları: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) Markdown ayrıştırılmaz: görsel düzenlemede düz yazı olarak (satır numarasız), kaynak kodu modunda kod olarak (satır numaralı) dizilir, ikisinde de hiçbir `#` ya da `*` vurgulanmaz ve ikisi arasında her zamanki gibi geçersiniz; değiştirdikleriniz dışında tam olarak oldukları gibi kaydedilirler. ` ```md ` ya da ` ```markdown ` ile çitlenmiş bir bölüm görsel düzenlemede Markdown olarak çizilir; imleç içine girince satırları yeniden gösterilir. İçinde bir kod bloğu olacaksa bölümü daha uzun bir çitle (` ````md `) ya da tilde ile (`~~~md`) çitleyin.

**İlk görsel düzenlemedeki uyarı**: bazı yazım biçimleri görsel düzenleyicide düzenlendiğinde yeniden yazılır (ham HTML, bazı liste ya da tablo biçimleri). Böyle bir belgeyi ilk kez görsel olarak düzenlediğinizde sağ altta bir kart neyin yeniden yazılabileceğini söyler; olduğu gibi kalmasını istiyorsanız kaynak modunda düzenleyin. Karttaki **Bu belge için bir daha gösterme** o belge için uyarıyı durdurur; ayarlarda **Görsel moddaki ilk düzenleme içeriği yeniden yazabilecekse bildir** ayarını kapatmak tüm belgeler için durdurur.

**Birden çok yeri aynı anda düzenleme (kaynak modu)**: Ctrl+tıklama, tıkladığınız yere bir imleç ekler; Alt ile yukarı veya aşağı sürüklemek, üzerinden geçilen her satıra bir imleç koyar; Ctrl+D imlecin bulunduğu sözcüğü seçer, sonraki her basış bir sonraki aynı sözcüğü ekler. Ardından yazdığınız veya sildiğiniz her şey hepsinde birden olur; tek bir Ctrl+Z hepsini geri alır, Esc tek imlece döner. Ctrl+D görsel düzenlemede de çalışır: imlecin bulunduğu sözcüğü seçer, sonraki her basış bir sonraki aynı sözcüğü ekler (kalın yazıda, listelerde ve tablolarda da) ve Ctrl+Shift+D en son ekleneni bırakıp bir sonrakini alır; ardından yazdığınız şey biçimleri korunarak hepsinin yerine geçer (kalın bir sözcük kalın kalır), tek bir Ctrl+Z geri alır; Esc, bir tıklama ya da imleci taşımak bunu bitirir. Görsel düzenlemede her yer aynı metni alır: bunlar ayrı ayrı düzenlenebilen imleçler değildir. Bul çubuğunda “Yalnızca seçimde” açıksa Ctrl+D yalnızca o aralıkta arar. Kaynak modunda da Ctrl+Shift+D atlar. Alt+↑/↓ imlecin bulunduğu satırı (veya seçili satırları) bir satır yukarı ya da aşağı taşır; Shift+Alt+↑/↓ onları üstüne ya da altına kopyalar. Görsel düzenlemede Alt+↑/↓ imlecin bulunduğu bloğu (paragraf, başlık, tablo, kod bloğu vb.; listede, alt öğeleriyle birlikte liste öğesini, kendi listesi içinde) üstündeki ya da altındaki bloğun öbür yanına taşır; Shift+Alt+↑/↓ onu üstüne ya da altına kopyalar.

F11 tam ekranı açıp kapatır.

**Ayarlar → Düzenleyici** altındaki birkaç ayar gördüğünüzü değiştirir:

- **Yazı tipi**: yanındaki **Seç…** bilgisayarda yüklü tüm yazı tiplerini, her birini kendi görünümüyle, üstünde arama kutusuyla listeler; seçtiğiniz yazı tipi en başa gelir, ondan sonra yazılmış yedek yazı tipleri (örneğin bir Çince yazı tipi) yerinde kalır
- **Markdown işaretlerini her zaman göster**: Markdown işaretleri (`**`, `#`, bir bağlantının adresi) yalnızca imlecin bulunduğu yerde değil, her paragrafta görünür
- **Fazladan boş satırları göster**: paragraflar arasındaki boş satırlar, düzenlerken olduğu gibi Okuma modunda ve HTML ile PDF dışa aktarımlarında da yer kaplar; dosyanın kendisi değişmez
- **Paragraf satırlarını birleştir**: bir paragraf içindeki tek satır sonunun (örneğin Shift+Enter ile yapılan) Okuma modunda ve tüm dışa aktarımlarda (HTML, PDF, resim, HTML olarak kopyalama) nasıl görüneceği. Kapalıyken (varsayılan) düzenlerken gördüğünüz gibi satır sonu olarak kalır; açıkken Markdown'un öngördüğü gibi boşluk olarak görünür, Çince ya da Japonca karakterler arasında boşluk olmadan. Her iki durumda da bir satır sonunu korumak için satırı iki boşlukla ya da ters eğik çizgiyle bitirin. Düzenlerken satırlar her zaman dosyadaki gibi görünür ve dosya değişmez
- **\( \) ve \[ \] formül sınırlayıcısı olarak**: `$…$` ve `$$…$$` dışında LaTeX'in `\(…\)` (satır içi) ve `\[…\]` (blok: `\[` ve `\]` kendi satırlarında ya da bütün bir satır `\[ … \]`) biçimleri de formül olarak görünür ve formül olarak dışa aktarılır; kaydetme sınırlayıcıları yazıldıkları gibi korur. Varsayılan olarak kapalıdır: o zaman `\(` ve `\[`, Markdown'daki gibi kaçışlı parantezlerdir. Hiç sınırlayıcısı olmayan bir formül (örneğin OCR'dan kopyalanmış) metinden ayırt edilemez: etrafına `$$` ya da `\[ \]` ekleyin
- **Üst simge ve alt simge** (varsayılan olarak kapalı): açıkken `^metin^` üst simge, `~metin~` alt simge olarak gösterilir (içinde boşluk olmadan: `x^2^`, `H~2~O`), dışa aktarma ve kopyalamada da; `~~metin~~` üstü çizili kalır ve dosya değişmez. Sıradan metinde tek bir `~` veya `^` sık görüldüğü için (`1~6`) varsayılan olarak kapalıdır
- **Panodan yeni** (Dosya menüsü, Alt+Shift+N): panodaki metnin yapıştırıldığı yeni bir sekme; Ctrl+V nasıl yapıştırıyorsa öyle yapıştırılır (bir web sayfasının biçimlendirmesi Markdown olarak). Panoda metin yoksa bunu söyler ve sekme açmaz. Ayarlar > Genel > "«Panodan yeni» diğer programlarda da" (varsayılan olarak kapalı): tuş o zaman her programda çalışır ve pencere öne gelir; tuş Kısayollar bölümünde değiştirilir, başka bir programın tuttuğu bir tuş bildirilir. Uygulamanın çalışıyor olması gerekir (hiç pencere açık değilken **Arka planda çalışmaya devam et** ayarını açın)
- **Güncellemeleri denetle** (Ayarlar > Hakkında): daha yeni bir sürüm çıkıp çıkmadığını, indirme sayfasıyla birlikte gösterir; hiçbir şey indirilmez ya da yüklenmez. "Güncellemeleri otomatik denetle (günde bir kez)" varsayılan olarak kapalıdır; açıkken uygulama günde bir kez başlangıçta bakar ve daha yeni bir sürüm varsa pencerenin sağ altında bildirir. Yalnızca sürüm akışı olan derlemelerde bulunur; Microsoft Store'dan yüklenen sürümü Store günceller ve bunların hiçbirini göstermez
- **Kod bloklarında satır numaraları**: bir kod bloğunun satırlarının yanında numaralar. Açıkken kod bloğundaki uzun bir satır artık kaydırılmaz; yana doğru kayar. Numaralar dosyaya yazılmaz, kopyalanmaz ve yazdırılmaz
- **Sonun ötesine kaydır**: sayfa, son satır pencerenin ortasına gelene kadar kaymaya devam eder; böylece yazarken son satır pencerenin dibinde kalmaz (daktilo modu bunu zaten yapar)
- **Tümünü adım adım seç**: Ctrl+A önce imlecin bulunduğu paragrafı, sonra çevresindeki listeyi, alıntıyı ya da başka bloğu birer düzey seçer, en sonunda da tüm belgeyi (kaynak modunda: paragraf, sonra belge). Varsayılan olarak açıktır; kapalıyken Ctrl+A her şeyi bir kerede seçer
- **Vim tuşları**: Kaynak kodu modunda Vim (`:w` kaydeder, `:q` sekmeyi kapatır); Okuma modunda gezinmek için j/k, gg/G, ]] ve /. Görsel düzenlemede yoktur

Okuma modunda sağ tıklama menüsünde yalnızca kopyalama ve Tümünü seç vardır:

- **Kopyala**: Word'e ya da bir e-postaya yapıştırdığınızda biçimlendirmeyi korur
- **Düz metin olarak kopyala**: Markdown işaretlemesini atar ve metni sayfada göründüğü gibi kopyalar

Düzenlerken sağ tıklama menüsünde ham Markdown'u kopyalayan **Markdown olarak kopyala** (Ctrl+Shift+C) da bulunur. Klavyeden, menü tuşu ya da Shift+F10 sağ tıklama menüsünü imlecin bulunduğu yerde açar.

**Diyagramları, formülleri ve tabloları kopyalama**: bir diyagramın, formül bloğunun ya da tablonun üzerine geldiğinizde sağ üstünde bir kopyalama düğmesi belirir. Diyagram resim olarak kopyalanır: Word'de bir resimdir, buraya geri yapıştırıldığında yine Markdown'u olur. Word'e yapıştırılan bir formül, düzenlemeye devam edebileceğiniz bir denklemdir; Word'e ya da başka bir zengin metin düzenleyicisine yapıştırılan tablo bir tablodur. Bir tabloya sağ tıklayarak **Tabloyu kopyala** da seçilebilir (Kaynak kodu modunda değil).

**Tabloyu metin olarak kopyalama**: bir tabloya sağ tıklayıp **Tabloyu farklı kopyala** > **Düz metin**, **CSV** veya **TSV** seçin; görsel düzenleyicide, okuma modunda ve kaynak kod modunda çalışır. Düz metin sütunları boşluklarla hizalar ve başlık satırının altına bir çizgi çeker; e-posta, sohbet ve kod yorumları içindir. CSV ve TSV elektronik tablolar ve programlar içindir (elektronik tablo TSV'yi hücre hücre yapıştırır). Hücrelerdeki bağlantılar, kod ve kalın yazı metinlerine dönüşür, `\|` `|` olur; `<br>` düz metinde ve CSV'de satır sonu, TSV'de boşluktur. Önce birkaç hücre seçerseniz (üzerlerinden sürükleyerek ya da bir hücreden diğerine seçerek) menü **Seçili hücreleri farklı kopyala** olur ve yalnızca onları kopyalar.

**Durum çubuğu** (pencerenin altında; Görünüm → Durum çubuğu açıp kapatır):

- **Mod düğmesi**: simgesi geçerli modu gösterir (görsel, kaynak kodu, okuma); tıklayınca modları listeler. Yanındaki göz tek tıklamayla Okuma moduna geçirir, "Okuma modu" etiketi ise sizi geldiğiniz moda geri götürür (oradaysanız Kaynak kodu moduna)
- **Geçerli başlık**: imlecin altında bulunduğu başlık; tıklayınca anahat açılır
- **Kodlama ve satır sonları**: örneğin "UTF-8 · LF". Tıklayınca satır sonlarını değiştirebilir (LF / CRLF), dosyayı UTF-8'e dönüştürebilir ya da BOM'suz bir dosyayı GB18030 veya Big5 gibi başka bir kodlamayla yeniden açabilirsiniz (kaydedilmemiş değişiklikler varken değil). Varsayılan olarak gizlidir: göstermek için durum çubuğuna sağ tıklayın
- **Kaydetme durumu**: Kaydedildi / Kaydedilmedi / Otomatik kaydetme duraklatıldı. Otomatik kaydetmenin neden duraklatıldığını görmek için üzerine gelin (örneğin kayıpsız okunamayan bir dosya); tıklamak kaydeder
- **Kelime sayısı**: sayfada gördüğünüz metin üzerinden sayılır (Markdown işaretlemesi ve bağlantı adresleri olmadan; her Han karakteri ya da kana bir sözcük sayılır); bir seçim varsa seçili kısmı gösterir. Tıklayınca ayrıntılar görünür: boşluklu ve boşluksuz karakterler, CJK karakterleri, paragraflar, başlıklar, resimler, bağlantılar ve tahmini okuma süresi; durum çubuğunun karakter mi kelime mi göstereceğini de buradan seçersiniz
- **Bildirimler** (zil): bu çalışma sırasında sağ altta gösterilen bildirimler - yazılan bir dışa aktarım, yapılamayan bir kopyalama, ilk düzenlemedeki yeniden yazma, daha yeni bir sürüm - en yenisi önce, düğmeleriyle birlikte (örneğin Dosya konumunu aç); okunmamışlar varken zilde bir nokta görünür. Kapattığınız bir bildirim ("Bu belge için bir daha gösterme") artık gösterilmez, ama burada yine listelenir. Uygulama kapatılana kadar saklanır.

Durum çubuğunun hangi öğeleri göstereceğini seçmek için ona sağ tıklayın; tümüne yetmeyecek kadar dar bir pencerede sığmayanlar sağdaki "..." menüsüne geçer.

---

## 3. Biçimlendirme ve kısayollar

Görsel düzenlemede Markdown sözdizimi yazdığınız anda biçimlendirmeye dönüşür: satır başındaki `## ` 2. düzey bir başlık oluşturur, `- ` bir liste, `> ` bir alıntı, üç ters tırnak bir kod bloğu, `$$` ise bir matematik bloğu başlatır.

**Liste öğelerini sürükleme**: işaretçi bir liste öğesinin üzerindeyken solunda bir tutamaç (⋮⋮) görünür; tutamacı tutup öğeyi, içine yerleşmiş öğelerle birlikte listesinde yukarı ya da aşağı sürükleyin. Sürüklerken sağa giderseniz öğe üstteki öğenin altına girer, sola giderseniz bir düzey dışarı çıkar. Belgedeki başka bir listeye de gidebilir (paragrafları ve başlıkları geçerek ya da bir alıntının içindeki listeye); orada o listenin madde işaretini ya da numaralandırmasını alır. Listelerin dışına, iki paragrafın arasına bırakılırsa tek öğelik kendi listesi olur. Aynı işareti kullanan bir listenin hemen yanına bırakılırsa o listeye katılır (kaydedildiğinde ikisi zaten tek liste olarak okunurdu). Pencerenin üst ya da alt kenarına yakınken sayfa kayar; kenara ne kadar yakınsanız o kadar hızlı. Bir çizgi öğenin nereye ve hangi düzeye ineceğini gösterir (listelerin dışında çizgi metnin sol kenarından başlar); Esc sürüklemeyi bırakır, tek bir Ctrl+Z de bir taşımayı geri alır ve iki liste eski hâline döner.

**Tablolar**: sürükleyerek birkaç hücre seçin, ardından Ctrl+C / Ctrl+X onları kopyalar ya da keser; seçili hücrelerin üzerine yapıştırmak (örneğin Excel'den kopyalanmış satır ve sütunları) onları hücre hücre doldurur. Bir hücrede Ctrl+A önce o hücrenin metnini seçer.

**Kalın, italik ve diğer biçimler** (sağ tıklama menüsü, **Biçim** menüsü ve kısayollar için aynı):

- Birden çok biçimi olan bir sözcükte (`***kalın italik***`, `<u>**kalın**</u>`) her biri basılı görünür ve bastığınız, içte ya da dışta olsun, kalkar; diğerleri kalır. Gizli işaretler de seçiliyken (örneğin Ctrl+A ile) aynısı geçerlidir.
- Hiçbir şey seçili değilken, yalnızca imleç varken, Kalın (İtalik, Altı çizili, Üstü çizili, Satır içi kod ve benzerleri de) belgeye hiçbir şey eklemez: düğme basılı görünür ve sonra yazdığınız şey, Word'deki gibi, o biçimi alır; yeniden basılırsa ya da imleç başka yere götürülürse vazgeçilir. Tek bir Ctrl+Z yazdığınızı biçimiyle birlikte geri alır.
- `<u>…</u>`, `<sub>` ya da `<sup>` gibi bir HTML biçiminin sonunda Enter (ya da Shift+Enter), kapanış etiketini kendi satırındaki metinle birlikte tutar; yeni satır düz olur.

| İşlem | Kısayol |
|---|---|
| Başlık 1–6 / Paragraf | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Başlık düzeyini artır / azalt | Ctrl+= / Ctrl+- |
| Kalın / italik / altı çizili | Ctrl+B / Ctrl+I / Ctrl+U |
| Üstü çizili | Alt+Shift+5 |
| Satır içi kod | Ctrl+Shift+` |
| Bağlantı / resim | Ctrl+K / Ctrl+Shift+I |
| Biçimi temizle | Ctrl+\ |
| Numaralı liste / madde işaretleri / görev listesi | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Alıntı / kod bloğu / matematik bloğu / tablo | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Önce / sonra paragraf ekle | Ctrl+Shift+Enter / Ctrl+Enter |
| Tablo: alta satır ekle / hücrede satır sonu / tablodan çık | Enter / Shift+Enter ya da Alt+Enter / Ctrl+Enter |
| Bul / değiştir / sonrakini bul | Ctrl+F / Ctrl+H / F3 |
| Geçerli eşleşmeyi değiştir / tümünü değiştir | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| İşareti aç/kapat / sonraki işaret / önceki işaret | Ctrl+F2 / F2 / Shift+F2 |
| Düz metin olarak yapıştır | Ctrl+Shift+V |
| Yakınlaştır / uzaklaştır / yakınlaştırmayı sıfırla | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+tekerlek de yakınlaştırır) |
| Son kullanılan sekme / sekme 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Yazdır | Alt+Shift+P |

Tüm kısayolları **Ayarlar → Genel → Kısayollar** altında değiştirebilirsiniz. Konumuna göre bir sekmeye geçmek için yalnızca değiştirici tuşları seçersiniz; rakamlar her zaman 1–9'dur.

Kısayollar sayfasındaki son grup **Düzenleme tuşları (değiştirilmesi önerilmez)** grubudur: girinti / sonraki tablo hücresi (Tab), girintiyi azalt / önceki tablo hücresi (Shift+Tab), paragraf içinde satır sonu (Shift+Enter), tablo hücresinde satır sonu (Alt+Enter), belgenin başına / sonuna git (Ctrl+Home / Ctrl+End), bul çubuğunu, bir iletişim kutusunu ya da paneli kapat (Esc), seçili resmi önizle (Space), bağlantı aç (düzenlerken Ctrl tuşuyla tıklama; yalnızca tıklarken basılı tutulan değiştirici tuşları seçersiniz, okuma modunda ise düz bir tıklama açar) ve tablodan çık (Ctrl+Enter; varsayılan olarak **Sonrasına paragraf ekle** ile aynı tuştur ve birini değiştirmek diğerini olduğu gibi bırakır). Bunları da, değiştiricisi olmayan tek bir tuşa bile değiştirebilirsiniz; seçici o zaman "Bu tuş düzenleme sırasında sık kullanılır. Değiştirmek alışkanlıklarınızla ya da başka programlarla çakışabilir." uyarısını verir ve yine de onaylamanıza izin verir; seçicideki **Varsayılana döndür** tuşu eski hâline getirir (her kısayolda vardır). Geri alma, yineleme, tümünü seçme ve benzerlerine başka tuşlar verildiğinde eski Ctrl+Z, Ctrl+Y ve Ctrl+A hiçbir şey yapmaz.

**Belgede ara**: bul çubuğu kaçıncı eşleşmede olduğunuzu ve kaç eşleşme bulunduğunu gösterir. "Tüm sonuçları göster" düğmesi kenar çubuğunun Belgede ara sayfasını açar: eşleşme sayısı ve her birinin çevresindeki metin (en fazla 500; daha fazlası varsa yazmaya devam etmenizi ister). Birine tıklayın ya da ok tuşlarıyla seçip Enter'a basın; eşleşme seçili olarak oraya gidilir. Sayfanın kapatma düğmesi kenar çubuğunu önceki sayfasına döndürür (kapalıysa yeniden kapatır); bul çubuğunu kapatmak sayfayı da kapatır.

**Yalnızca seçimde**: bul çubuğundaki “Yalnızca seçimde” düğmesi açıkken sayım, önceki/sonraki, Değiştir ve Tümünü değiştir yalnızca düğme açıldığında seçili olan metnin içinde çalışır (soluk bir arka planla gösterilir; birkaç paragraf, liste öğesi ve tablo hücresine yayılabilir) ve aralık değiştirilen metinle birlikte uzar ya da kısalır. Birkaç satırı ya da daha uzun bir bölümü seçip Ctrl+F veya Ctrl+H’ye basarsanız kendiliğinden açılır (arama kutusundaki sözcük değişmez); seçim yoksa açılmaz, bul çubuğu kapanınca kapanır. Tümünü değiştir iki modda da tek bir değişikliktir: tek bir Ctrl+Z geri alır.

**İşaretler**: uzun bir belgede geri döneceğiniz yerler işaretlenebilir ve tuşlarla birinden diğerine gidilebilir. İmleç bir paragraftayken (bir başlık, liste öğesi ya da kod bloğu da olur) **Ctrl+F2** tuşuna basın: bloğun yanında, kenar boşluğunda küçük bir yer imi şeridi belirir; işareti kaldırmak için yeniden basın. **F2** sonraki işarete, **Shift+F2** öncekine gider; sonuncudan sonra başa döner. İmleç o bloğa gider ve sayfa oraya kayar. Komutlar **Düzenle → İşaretler** altında, **Bu belgedeki işaretleri temizle** ile birliktedir. Kaynak modunda işaretler satır numaralarında görünür; okuma modunda da F2 ve Shift+F2 atlar.

- İşaretler dosyaya yazılmaz: Markdown hiç değişmez. Bu bilgisayarda uygulamanın verilerinde dosyanın yoluna göre saklanırlar; böylece belgeyi yeniden açtığınızda hâlâ oradadırlar. Belgeyi kenar çubuğunda yeniden adlandırmak ya da taşımak veya **Farklı kaydet** onları da götürür.
- Siz düzenlerken bir işaret bloğuyla birlikte kalır (üstüne paragraf eklenip silinse, kendi metni değişse bile). Dosya başka bir yerde değiştirildiyse işaretleri açılışta metinlerine göre yeniden bulunur; metni artık bulunmayan bir işaret düşürülür.
- Hiç kaydedilmemiş yeni bir belgenin de işaretleri olabilir ve kaydettiğinizde korunur; ama kaydetmeden önce başka bir sekmeye geçip geri dönmek onları kaybettirir.

**Paragraf** menüsü ayrıca grafikler (Akış şeması, Sıra diyagramı, Mermaid, PlantUML diyagramı, Vega grafiği), dipnotlar, yatay çizgi, YAML Front Matter ve daha fazlasını eklemenizi sağlar.

**Katlanabilir bloklar (`<details>`)**: GitHub'ın yazdığı gibi yazılmış bir blok - `<details>`, bir `<summary>Başlık</summary>` satırı, boş bir satır, içindeki Markdown, boş bir satır, `</details>` - açılıp kapanan bir blok olarak görünür; içindeki listeler, alıntılar, kod, tablolar ve resimler başka her yerdeki gibi gösterilir ve düzenlenir.

- **Açma ve kapama**: başlığına ya da solundaki üçgene tıklayın. Bu, dosyayı değil, nasıl gösterildiğini değiştirir; `<details open>` olarak yazılmış bir blok açık gösterilir.
- **Yeniden adlandırma**: başlığa çift tıklayın. Başlıkta Enter satır sonu oluşturmaz: bloğu açar ve imleci içine koyar.
- **Oluşturma**: **Paragraf > Katlanabilir blok**, imlecin bulunduğu paragrafı (ya da seçili paragrafları) yeni bir bloğa koyar ve ad vermeniz için imleci boş başlığına yerleştirir; ya da boş bir satıra `<details>` yazıp Enter'a basın. Bir bloğun içinde yeniden **Paragraf > Katlanabilir blok** ya da başlığının başında Backspace bloğu çözer; içindekiler yerinde kalır.
- **Geri kalanı**: ok tuşları kapalı bir blokta yalnızca başlıkta durur; kapalı bir bloğa düşen bir arama, anahat ya da geri alma onu açar; anahat blokların içindeki başlıkları da listeler. Kopyalanan bir blok ya da bir web sayfasından (GitHub'dan) kopyalanan bir blok yapıştırıldığında yine blok olur. HTML'e dışa aktarıldığında her biri dosyadaki hâlini korur; PDF'e, resim olarak ve yazdırıldığında hepsi açıktır; Word'e (Pro) başlık kalın bir paragraf, ardından bloğun içindekiler olur.
- Yazıldığı gibi kaydedilir: açılıp yeniden kaydedildiğinde dosya değişmez. Yalnızca bu biçim alınır; başka öznitelikleri olan (örneğin bir `class`) ya da kendi satırında bir `</details>` bulunmayan bir `<details>`, eskisi gibi bir HTML bloğu olarak gösterilir. Hepsini eskisi gibi görmek için **Ayarlar > Düzenleyici > Katlanabilir `<details>` blokları** ayarını kapatın.

PlantUML diyagramları, **Ayarlar → Düzenleyici → PlantUML diyagramlarını çiz** ayarını açmadıkça çizilmez; bu ayar diyagramın kaynağını çizilmesi için plantuml.com'a gönderir. Altındaki **PlantUML sunucusu** kutusuna kendi sunucunuzun adresini yazarsanız diyagramların kaynağı sizde kalır.

Mermaid diyagramlarını Pele çizer: çok daha hızlı (her biri yaklaşık bir milisaniye), daha fazla diyagram türü (örneğin agentflow ve usecase), temaya göre renklendirilmiş. Mermaid'in kendisinin dizdiği gibi Mermaid'e çizdirmek için **Ayarlar → Düzenleyici → Mermaid diyagramlarını çizme aracı** altında **Mermaid** seçin. Dışa aktarımlar ve kopyalama düğmesi seçilen aracı kullanır.

---

## 4. Resimler

### 4.1 Resim eklemenin yolları

| Yöntem | Nasıl |
|---|---|
| Ekran görüntüsü yapıştırma | Panoda bir resim varken (bir ekran görüntüsü aracından, tarayıcının "Resmi kopyala" komutundan vb.) Ctrl+V tuşuna basın |
| Resim dosyası yapıştırma | Dosya Gezgini'nde resim dosyasını kopyalayın, ardından Ctrl+V tuşuna basın |
| Sürükleyip bırakma | Resim dosyalarını pencereye sürükleyin; birkaçını birden sürüklerseniz her biri sırayla kendi paragrafını alır ve tek bir geri alma hepsini çıkarır |
| Menü | Biçim → Resim (Ctrl+Shift+I); "Resmi düzenle" iletişim kutusunda bir yol yazın ya da "Gözat..." düğmesine tıklayın (birden çok dosya seçebilirsiniz) |
| Elle | `![说明文字](路径)` yazın |

Desteklenen resim biçimleri: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Eklediğiniz bir resme ne olur

**Ayarlar → Resim → Resim ekleme eylemi** bölümünü açın. Resimler üç türe ayrılır ve her biri için ayrı bir eylem seçersiniz:

- **Pano resmi**: ekran görüntüleri ve benzerleri; kopyalanmış resim dosyaları ve web resimleri bu türe girmez
- **Yerel resim**: bilgisayarınızdaki resim dosyaları (yapıştırılan, sürüklenen ya da bir iletişim kutusunda seçilen)
- **Web resmi**: `http(s)://` ile başlayan resim adresleri

| Eylem | Pano resmi | Yerel resim | Web resmi |
|---|---|---|---|
| **Eylem yok** (varsayılan) | "Varsayılan resim kök dizini" içine PNG olarak kaydedilir; belgeye mutlak bir yol (`file:///...`) yazılır | Belge özgün dosyayı gösterir | Belge web adresini gösterir |
| **Yola kopyala** | Seçtiğiniz klasöre PNG olarak kaydedilir | Seçtiğiniz klasöre bir kopyası konur | Seçtiğiniz klasöre indirilir |
| **Resim yükle** | Resim barındırma hizmetinize yüklenir; belgeye web adresi yazılır | Yüklenir; belgeye web adresi yazılır | İndirilir, sonra yüklenir; belgeye web adresi yazılır |

"Yola kopyala" seçildiğinde altında bir klasör kutusu belirir; varsayılan değer `./images` olur. Göreli bir yol **belgenin bulunduğu klasöre** göredir. Şu değişkenleri kullanabilirsiniz:

| Değişken | Anlamı | Örnek (belge `D:\笔记\周报.md`, tarih 2026-10-07) |
|---|---|---|
| `${filename}` | Uzantısız belge dosya adı | `周报` |
| `${filedir}` | Belgenin bulunduğu klasör | `D:\笔记` |
| `${year}` `${month}` `${day}` | Bugünün yılı, ayı ve günü | `2026` `10` `07` |

**Örnekler:**

| Klasör ayarı | Resimlerin gittiği yer | Belgeye yazılış biçimi |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Mutlak yol |

`./${filename}.assets`, Typora'nın alışkanlığını izler: her belge için bir resim klasörü. Belgeyi taşıdığınızda klasörü de birlikte taşıyın.

**İlgili diğer ayarlar** (aynı sayfada):

- **Varsayılan resim kök dizini**: belge henüz kaydedilmemişken göreli yollar için temel olarak kullanılır; eylemleri "Eylem yok" olan pano resimleri de buraya gider. Varsayılan değer `Resimler\Typedown` klasörüdür.
- **Göreli yolu tercih et**: yerel resimlerin eylemi "Eylem yok" olduğunda mutlak yollar belgeye göre göreli yola çevrilir. Resimler ve belgeler, bütün olarak taşıdığınız ya da Git'te tuttuğunuz aynı klasörde duruyorsa işe yarar.
- **Göreli yolun önüne "./" ekle**: önceki ayarın ürettiği göreli yolların başına `./` ekler.

> Yoldaki boşluklar `%20` olarak yazılır; Çince gibi ASCII olmayan karakterler olduğu gibi kalır, örneğin `![](./images/我的%20截图.png)`.

### 4.3 Önerilen düzenler

**Yerelde ya da eşitlenen bir klasörde (OneDrive, Nutstore vb.) tutulan notlar**: resimler belgeyle birlikte gider.

- Pano resmi: Yola kopyala, `./${filename}.assets`
- Yerel resim: Yola kopyala, `./${filename}.assets`
- Web resmi: Eylem yok

**Blog yazma ya da çevrimiçi yayımlama**: tüm resimleri bir resim barındırma hizmetine koyun (bkz. bölüm 5).

- Üç tür için de "Resim yükle" seçin
- Ya da yukarıdaki düzenle yazın, yayımlamadan önce **Dosya → Yerel resimleri yükle** ile hepsini tek seferde yükleyin

### 4.4 Resmin sağ tıklama menüsü

Bir resme sağ tıklayın → **Resim**:

| Menü öğesi | Ne yapar |
|---|---|
| Resmi farklı kaydet... | Bir kopyasını kaydeder; belge olduğu gibi kalır |
| Kopyala ve başvuruyu güncelle... | Seçtiğiniz bir yere kopyalar **ve belge artık yeni konumu gösterir** |
| Taşı ve başvuruyu güncelle... | Yukarıdakiyle aynı, ayrıca özgün dosyayı siler (yalnızca yerel resimler) |
| Resim yükle | Bir yükleme yapılandırması seçin; bu resmi yükler ve adresini web adresiyle değiştirir |
| Resim konumunu aç | Resmin klasörünü Dosya Gezgini'nde açar (yalnızca yerel resimler) |
| Resim dosyasını sil... | Resim dosyasını siler ve resmi belgeden kaldırır (yalnızca yerel resimler) |

Okuma modunda yalnızca **Resmi farklı kaydet** ve **Resim konumunu aç** kullanılabilir; belgeyi ya da dosyaları değiştiren öğeler kullanılamaz.

Bir resme tıklamak kayan bir araç çubuğu gösterir: Düzenle, Satır içi / Sola hizala / Ortala / Sağa hizala, Yakınlaştır (%25–%200) ve Sil. Hizalama ve yakınlaştırma resmi bir `<img>` etiketi olarak yazar. Bir resim seçiliyken sağ alt köşesindeki küçük kareyi sürükleyerek boyutunu serbestçe de değiştirebilirsiniz (oranları korunur ve aynı yakınlaştırma olarak yazılır).

---

## 5. Resim yükleme

### 5.1 Üç adımda kurulum

1. **Ayarlar → Resim → Resim yükleme yapılandırmaları → Ekle**: bir ad verin ve bir yükleme yöntemi seçin
2. Yapılandırma sayfasında parametreleri doldurun, ardından **Yüklemeyi test et → Dosya seç** düğmesine tıklayıp denemek için bir resim seçin. Başarılı olursa yüklenen adres gösterilir. (Yapılandırma sayfasının üstündeki "Etkinleştir" anahtarı kapalıyken yapılandırma yükleme menülerinde görünmez)
3. **Ayarlar → Resim** sayfasına dönüp **Şununla yükle** altında bu yapılandırmayı seçin

Bundan sonra:

- Ekleme eylemi "Resim yükle" olan resimler, eklediğiniz anda yüklenir
- **Dosya → Yerel resimleri yükle**, geçerli belgedeki tüm yerel resimleri bir kerede yükler
- Bir resme sağ tıklayın → Resim → Resim yükle yalnızca o resmi yükler

Şu anda üç yükleme yöntemi vardır: **S3 / R2 / OSS / COS** (S3 uyumlu nesne depolama), **WebDAV** (bir NAS, Nextcloud vb.) ve **PowerShell** (herhangi bir resim barındırma hizmetiyle konuşabilen kendi betiğiniz). S3 ve WebDAV, **Ayarlar → Bulut depolama** içinde kayıtlı bir hesabı kullanabilir: aynı hesap hem resim yüklemeye hem de Telefona gönder özelliğine hizmet eder; parolası ya da anahtarları bu bilgisayarda şifrelenmiş olarak tutulur ve yalnızca Windows hesabınız tarafından okunabilir.

### 5.2 S3 / R2 / OSS / COS

S3 API'si olan nesne depolama hizmetleri için: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO vb.

Yapılandırma sayfasının üstündeki **Bulut depolama**, bu yüklemenin kullanacağı hesabı seçer:

- **Ayarlar → Bulut depolama** içinde kayıtlı bir S3 bağlantısı: Endpoint, Region, erişim anahtarları ve yol stili ayarı bağlantınınkidir; sayfa yalnızca **Bucket**, **Bucket içindeki klasör** ve **Genel URL** ister
- "Bu yüklemenin kendi ayarları (aşağıda)": aşağıdaki tüm alanları eskisi gibi doldurun
- **Bulut depolama ekle…** **Ayarlar → Bulut depolama** sayfasını açar; bir bağlantı ekledikten sonra o sayfanın üstündeki **Resim yüklemeye dön** düğmesine tıklayın, eklediğiniz bağlantı seçilmiş olur

Bulut depolamalı bir sürüm ilk kez başladığında, eksiksiz doldurulmuş her S3 yükleme yapılandırması kayıtlı bir bağlantıya dönüşür (yapılandırmanın adını taşır, gizli anahtarı bu bilgisayarda Windows hesabınız için şifrelenmiş olarak tutulur) ve bundan sonra onu kullanır; kendi alanları korunur, böylece eski bir sürüme dönülse de yükleme çalışır. Aynı hesap zaten kayıtlıysa ikincisi yerine o kullanılır. Endpoint değeri internette düz bir `http://` adresi olan (https olmayan, yerel ağda olmayan) bir yapılandırma dönüştürülmez ve kendi alanlarını korur.

| Alan | Açıklama |
|---|---|
| Endpoint | Hizmet adresi; yazmazsanız `https://` eklenir |
| Region | Bölge; boş bırakılırsa `us-east-1`; R2 için `auto` girin |
| Bucket | Bucket adı |
| Access Key ID / Secret Access Key | Erişim anahtarları. Gizli anahtar asla düz metin olarak değil, Windows hesabınızla şifrelenmiş olarak saklanır |
| Yol stili adresler | MinIO ve bazı sağlayıcılar için açın |
| Bucket içindeki klasör | Örneğin `images/${year}/${month}`; 4.2'dekiyle aynı değişkenler; boş bırakılırsa dosyalar bucket'ın köküne konur |
| Genel URL | İnsanların resimleri görmek için kullandığı alan adı, örneğin `https://img.example.com`; boş bırakılırsa Endpoint adresi kullanılır |

Yüklenen dosyalar `原文件名-8位哈希.扩展名` (özgün ad, 8 karakterlik bir karma, uzantı) biçiminde adlandırılır, örneğin `截图-3fa2c91b.png`; yapıştırılan bir ekran görüntüsünün adı `image-哈希.png` olur (`image-` ve ardından karma). Aynı resim her zaman aynı adı alır; böylece asla birden çok kopya olarak yüklenmez.

**Örnek: Cloudflare R2**

| Alan | Değer |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | R2 → Manage R2 API Tokens bölümünde "Object Read & Write" izniyle oluşturun |
| Bucket içindeki klasör | `images/${year}/${month}` |
| Genel URL | Bucket'a bağlı özel alan adı ya da genel erişimi etkinleştirdikten sonra `https://pub-xxxx.r2.dev` |

`截图.png` eklendikten sonra belgede şu yer alır:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Örnek: Tencent Cloud COS**

| Alan | Değer |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (bucket'ın bölgesini kullanın) |
| Region | `ap-guangzhou` |
| Bucket | Bucket'ın tam adı, örneğin `blog-1250000000` |
| Genel URL | Bağlı CDN alan adı ya da `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Örnek: MinIO (kendi sunucunuzda)**

| Alan | Değer |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Boş bırakın |
| Yol stili adresler | Açık |
| Genel URL | Boş bırakın ya da ters vekil sunucunuzun alan adını yazın |

> Bucket herkese açık okumaya izin vermelidir; aksi hâlde başkaları belgenizdeki resimleri göremez. Endpoint ve Region'ın tam biçimi için sağlayıcınızın S3 uyumluluk belgelerine bakın.

### 5.3 WebDAV

Resimleri **Ayarlar → Bulut depolama** içinde kayıtlı bir WebDAV bağlantısına koyar (Synology ya da başka bir NAS, Nextcloud, Jianguoyun vb.).

| Alan | Açıklama |
|---|---|
| Bulut depolama | Kayıtlı bir WebDAV bağlantısı; henüz yoksa **Bulut depolama ekle…** düğmesine tıklayın, bir tane ekleyin, ardından **Resim yüklemeye dön** düğmesine tıklayın |
| Resimler için klasör | Bağlantının adresi altındaki klasör, örneğin `images/${year}/${month}`; 4.2'dekiyle aynı değişkenler; eksik klasörler oluşturulur |
| Genel URL | **Zorunlu.** Bu dosyaların oturum açmadan okunabildiği bir adres, örneğin `https://img.example.com/` |

**Genel URL neden zorunlu**: WebDAV bir dosyayı okumak için kullanıcı adı ve parola ister; ama düzenleyici, diğer cihazlarınız ve okurlarınız resimleri WebDAV parolanız olmadan açar, bu yüzden WebDAV adresine bağlanmış bir resim görünmez (Typedown parolayı asla belgeye yazmaz). Aynı dosyaları oturum açmadan sunan bir adres girin; örneğin NAS'ta aynı klasörü gösteren bir Web Station sitesi ya da anonim okumaya izin veren bir ters vekil sunucu (her dosya adres + klasör + dosya adı ile açılabilmelidir; Nextcloud'un oluşturduğu gibi belirteçli bir paylaşım bağlantısı işe yaramaz). Belgedeki bağlantı **genel URL + resimler için klasör + dosya adı** olur; genel URL, bağlantının adresinin kendisinin yerine geçer (resimler için klasörün değil).

**Örnek**: bağlantı adresi `https://nas.example.com:5006/photo/`, resimler için klasör `blog/${year}`, genel URL `https://img.example.com/` (kökü NAS'ın photo paylaşılan klasörü olan bir web sitesi). `截图.png` eklendikten sonra dosya `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` adresinde olur ve belgede `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)` yer alır.

Dosyalar S3'teki gibi adlandırılır (özgün ad, 8 karakterlik bir karma, uzantı). Sunucu 503 ya da 429 yanıtı verdiğinde (çok fazla istek; örneğin Jianguoyun'un ücretsiz hesaplardaki sınırı) ileti bunu ve ne kadar beklenmesi gerektiğini söyler; o zamana kadar sunucuya hiçbir istek gönderilmez.

### 5.4 PowerShell betiği

Betik bir `Upload-Image` işlevi tanımlar. Typedown, yüklediği her resim için onu resmin tam yoluyla çağırır; **işlevin çıktısının son satırı** resmin adresidir.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Bilmeniz gerekenler:

- Betik PowerShell 7'de değil, Windows ile birlikte gelen Windows PowerShell 5.1'de (`powershell.exe`) çalışır
- Her resim için en fazla 60 saniye tanınır; zaman aşımı başarısızlık sayılır
- Çıktının yalnızca boş olmayan son satırı adres olarak alınır; ondan önce yazdırılan her şey yok sayılır
- Bir hata bildirmek için betiğin hata fırlatmasını sağlayın (`throw "..."`); ileti hata penceresinde görünür
- Betiği yönetmek için **Dosyadan içe aktar / Dosyaya kaydet** düğmelerini kullanın

**Örnek 1: PicGo komut satırı**

Önce [Node.js](https://nodejs.org/) yükleyin, ardından PicGo'nun komut satırı sürümünü (PicGo-Core) yüklemek için `npm install picgo -g` komutunu çalıştırın ve resim barındırma hizmetinizi `picgo set uploader` ile yapılandırın. PicGo **masaüstü uygulaması** `picgo` komutunu içermez; bu yüzden bu örnek onunla olduğu gibi çalışmaz.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Örnek 2: kendi sunucunuzdaki bir resim barındırma hizmetinin HTTP API'si** (burada JSON `{"url": "..."}` döndüren bir API)

`curl.exe` Windows 10 (1803 ve sonrası) ve Windows 11 ile birlikte gelir; hiçbir şey yüklemeniz gerekmez. `curl.exe` yazmanız gerektiğini unutmayın: PowerShell'de düz `curl` başka bir komuttur. `YOUR_TOKEN` yerine resim barındırma hizmetinizin size verdiği belirteci yazın.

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

**Örnek 3: bir web sitesi klasörüne ya da eşitlenen bir klasöre kopyalama**

Yalnızca PowerShell'in yerleşik komutlarını kullanır; hiçbir şey yüklemeniz gerekmez.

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

**Örnek 4: rclone (onlarca bulut sürücü ve depolama hizmetiyle çalışır)**

Önce rclone'u [rclone.org](https://rclone.org/downloads/) adresinden indirin, PATH'inize ekleyin ve `rclone config` ile `myremote` adında bir uzak konum ayarlayın.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Dosya → Yerel resimleri yükle

Geçerli belgedeki tüm **yerel resimleri** yükler ve belgedeki adreslerini web adresiyle değiştirir:

- `![](...)`, başvuru stilindeki resimleri ve `<img src="...">` etiketlerini kapsar; web adreslerine, `data:` resimlerine ve kod blokları içindeki hiçbir şeye dokunulmaz
- Belgede birkaç kez geçen bir dosya yalnızca bir kez yüklenir
- Değiştirme tek adımda yapılır; böylece **tek bir geri alma (Ctrl+Z) tüm yerel yolları geri getirir**
- Yüklenemeyen resimler olduğu gibi kalır ve nedenleri sonda listelenir

**Yükleme geçmişi**: aynı yapılandırmayla daha önce yüklenmiş bir resim yeniden yüklenmez; önceki adresi kullanılır. Resim barındırma hizmetinizdeki dosyaları silerseniz, bir dahaki sefere yeniden yüklenmeleri için **Ayarlar → Resim → Yükleme geçmişi** bölümüne gidip "Temizle" düğmesine tıklayın.

Yerel resimleri olan bir belgeyi **HedgeDoc'ta paylaş** ile paylaştığınızda Typedown önce onları yüklemek isteyip istemediğinizi sorar: notun okurları bilgisayarınızdaki dosyaları göremez.

---

## 6. Temalar

Temaları **Görünüm → Tema** altında değiştirin: Açık, Koyu, Siyah (OLED) ve birkaç yerleşik renk düzeni (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Özel temalar**:

- **Görünüm → Tema → Özel tema…** tema tasarımcısını açar; renkleri ayarlayıp CSS'i dışa aktarın
- CSS dosyasını temalar klasörüne koyun (yükleyici ve taşınabilir sürümlerde bu `文档\Typedown\themes\`, yani `Belgeler\Typedown\themes\` klasörüdür; Store sürümü onu uygulama verilerinde `LocalState\themes\` altında tutar; **Ayarlar → Görünüş → Temalar klasörünü aç** onu doğrudan açar), ardından **Görünüm → Tema → Temaları yeniden yükle** seçeneğine tıklayın; yeni tema menüde görünür
- Bir temada belirlenen vurgu rengi, anahat ve dosya ağacındaki seçim işaretlerinde, ayarlardaki ve iletişim kutularındaki anahtarlarda, düğmelerde ve onay kutularında da kullanılır; vurgu rengi olmayan bir tema Windows'un vurgu rengini kullanır

---

## 7. Dışa aktarma, yazdırma ve paylaşma

- **Dosya → Dışa aktar**: HTML, PDF (yer imleriyle), düz metin. Dışa aktarma biçimleri ve seçenekleri **Ayarlar → Dışa aktarma** altında ayarlanır. Bir dışa aktarım bittiğinde pencere nereye kaydedildiğini, **Aç** ve **Dosya konumunu aç** düğmeleriyle birlikte bildirir; **Ayarlar → Dışa aktarma → Dışa aktardıktan sonra** bunun yerine dosyayı ya da klasörünü açabilir
- **Dosya → Yazdır**: Alt+Shift+P
- **Dosya → HedgeDoc'ta paylaş…**: belgeyi bir HedgeDoc sunucusunda yayımlar ve size bir bağlantı verir

### 7.1 Telefona gönder

Düzenlediğiniz belgeyi telefonunuzda okuyun: bilgisayarda **Dosya → Dışa aktar → Telefona gönder** seçeneğini (ya da durum çubuğundaki telefon simgesini) seçin; telefondaki Typeleaf Markdown uygulaması belgeyi alır. Formüller ve diyagramlar gönderilmeden önce bilgisayarda dizilir; böylece telefon onları çevrimdışı gösterir.

- **Birkaç belge birden**: belgeleri Dosya Gezgini'nden veya kenar çubuğundan düzenleme alanına sürükleyin ve alanın altındaki **Telefona gönder** şeridine bırakın ya da kenar çubuğunda birkaçını seçip sağ tıklayarak **n belgeyi telefona gönder…** seçeneğini seçin. Önce bir kart onay ister; ardından belgeler arka planda tek tek gönderilir.
- **Telefon ekleme**: **Dosya → Dışa aktar → Telefonda okuma…** bir QR kodu gösterir; kodu telefon uygulamasıyla tarayın. Telefon kodu tarayamıyorsa **Tarayamıyor musunuz? Eşleştirme kodu kullanın** seçeneğini seçin ve 8 harfi telefona yazın. QR kodu yaklaşık bir dakika sonra gizlenir ve 10 dakika içinde yalnızca bir kez kullanılabilir.
- **Şifreleme**: belgeler bilgisayarda şifrelenir ve Typeleaf aktarıcısından geçer; aktarıcı yalnızca şifreli metni tutar ve her telefon onu aldığında, en geç 15 gün sonra siler.
- **İlk gönderimden önce**: aktarıcıyı Typeleaf (bu uygulamanın Microsoft Store'da yayımlanan bir sürümü) işletir ve sınırları içinde ücretsizdir, ancak ne erişilebilirliği ne de güvenilirliği garanti edilir; bunun yerine kendi WebDAV veya S3 depolamanız üzerinden de gönderebilirsiniz (aktarıcı sınırları olmadan): **Telefonda okuma…** penceresinde "Belgeler nereye gider" altında **Değiştir…** düğmesine tıklayın. Uygulama ilk seferde bunu söyler ve ancak **Aç** seçeneğini seçtiğinizde bağlanır.
- **Bir bilgisayarda birkaç sürüm** (Typedown ve Typeleaf ya da yükleyici sürümü ve Store sürümü): her birinin, diğerlerinden ayrı, kendi gelen kutusu ve eşleştirmeleri vardır; aynı telefon her birini ekleyebilir ve onları farklı bilgisayarlar olarak listeler.
- **Kapatma**: **Ayarlar → Dışa aktarma → Telefona gönder** kapatıldığında tüm girişler (menüler, sekme ve dosya menüleri, durum çubuğu simgesi) gizlenir; o zaman aktarıcıya hiçbir şey gönderilmez.
- **Bir telefonu kaldırma**: **Telefonda okuma…** içinde telefonun yanındaki **Kaldır** seçeneğini seçin. Anahtar bunun üzerine değişir: kaldırılan bir telefon bundan sonra gönderilen hiçbir şeyi okuyamaz.

Telefon uygulamasının yüklenmesi, gönderme ve almanın nasıl işlediği, sınırlar ve sorun giderme: [Telefona gönderme kılavuzu](user-guide.phone.tr.md).

---

## 8. Uzak klasörler (WebDAV / S3)

NAS, Jianguoyun, Nextcloud veya S3 uyumlu depolamadaki (R2, OSS, COS, MinIO ve diğerleri) Markdown dosyalarına doğrudan kenar çubuğunda göz atın, onları açın ve kaydedin.

### 8.1 Uzak klasör ekleme

1. Kenar çubuğunun üstündeki klasör adının yanındaki oka tıklayın ve **Uzak klasör ekle…** seçeneğini seçin.
2. Henüz kayıtlı bağlantı yok mu? İletişim kutusunda yalnızca **Yeni bağlantı…** bulunur: sunucunun adresini, kullanıcı adını ve parolayı girin, **Bağlantıyı test et**, ardından **Kaydet** seçeneğini seçin; bu bağlantı seçili olarak iletişim kutusuna dönersiniz.
3. Bağlantıyı (S3 için ayrıca bucket'ı) seçin ve içine girmek için bir klasöre tıklayın; **Ekle**, listenin üstünde gösterilen klasörü kullanır. Kenar çubuğunun göstereceği adı kontrol edin ve **Ekle** seçeneğini seçin. Ekleme sırasında sunucunun iki cihazın birbirinin değişikliklerinin üzerine yazmasını engelleyip engelleyemediği kontrol edilir.
4. Klasör kenar çubuğunda açılır.

Bir engel çıktığında ileti, onu çözen düğmeyi içerir: **Bağlantıyı düzenle…** (yanlış parola, yanlış adres) veya **Tekrar dene** (sunucu yanıt vermedi). Okunabilen ama yazılamayan bir klasör de eklenebilir: düğme **Salt okunur ekle** olur. **Ayarlar → Bulut depolama** altında her bağlantıda ayrıca **Kenar çubuğuna klasör ekle…** bulunur.

Bundan sonra klasör o menüde son klasörlerle birlikte durur: tek tıklama kenar çubuğunu ona getirir; **Listeden kaldır** için sağ tıklayın (sunucudaki dosyalara dokunulmaz). **Ayarlar → Bulut depolama** da uzak klasörleri her bağlantının altında listeler.

### 8.2 Göz atma

- Bir klasör, onu açtığınızda ve her seferinde bir düzey olarak listelenir; "Yükleniyor…" yalnızca bu bir saniyeden uzun sürerse görünür ve klasörü kapatmak işlemi durdurur.
- Hiçbir şey bir zamanlayıcıyla yenilenmez: kenar çubuğunun üstündeki yenile düğmesi ya da F5 açık düzeyleri yeniden listeler; pencere yeniden öne geldiğinde 2 dakikadan uzun süredir listelenmemiş düzeyler yeniden listelenir.
- 1.000'den fazla öğe içeren bir düzey önce 1.000 öğe gösterir; sondaki **… tane daha göster** kalanları gösterir.
- Sunucuya ulaşılamadığında son liste, ne zaman alındığı belirtilerek ekranda kalır; yeniden denemek için o satıra tıklayın. Ağ olmadan yeniden başlattıktan sonra da son listeyi görürsünüz ve indirdiğiniz dosyaları açabilirsiniz.

### 8.3 Açma ve kaydetme

- Yerel dosyalarda olduğu gibi açmak için tıklayın ya da çift tıklayın. Dosya bu bilgisayardaki bir çalışma kopyasına indirilir; belgenin göreli yolla andığı resimler de onunla birlikte gelir.
- Kaydetme her zaman önce bu bilgisayara yapılır ve arka planda karşıya yüklenir: **Ctrl+S** hemen yükler; otomatik kaydetme açıksa yükleme, yazmayı bıraktıktan 3 saniye sonra ve aynı belge için en fazla 30 saniyede bir yapılır. Yükleme sürerken düzenlemeye devam edersiniz; hiçbir şey ağı beklemez.
- Sekme adının önündeki küçük bulut rozeti uzak bir belgeyi gösterir (kenar çubuğunun klasör düğmesinde de bulunur); ↑ bekleyen ya da süren bir yüklemeyi, ! ilgilenmeniz gereken bir şeyi gösterir. Durum çubuğu "X konumuna kaydedildi · saat", "Bu bilgisayara kaydedildi, yüklenmeyi bekliyor (neden)" gibi bilgiler verir; yeniden denemek için ona tıklayın.
- Sunucuya ulaşılamadığında metin bu bilgisayarda kalır ve daha sonra kendiliğinden yüklenir; çıkarken en fazla 5 saniye daha beklenir, kalanlar bir sonraki başlatmada yüklenir.
- Dosyayı sunucuda başka biri (ya da başka bir cihaz) değiştirdiyse size sorulur: **Benimkini koru** veya **Yeniden yükle**; tutmadığınız sürüm Kept klasörüne gider ve Yeniden yükle'den sonra Ctrl+Z değişikliklerinizi geri getirir. Siz hiçbir şey değiştirmediyseniz sunucudaki daha yeni sürüm kendiliğinden yüklenir; Ayarlar'da **Dış değişiklikte otomatik yeniden yükle** kapalıysa bir bildirim yeni bir sürüm olduğunu söyler ve **Yeniden yükle** düğmesini sunar.
- **Dosya → Uzak olarak kaydet…** geçerli belgeyi bir uzak klasöre kaydeder (henüz uzak klasör yoksa önce **Uzak klasör ekle…** seçeneğini sunar).

### 8.4 Dosyalar ve arama

- Yeni dosya, Yeni klasör, Yeniden adlandır ve Sil için bir uzak klasöre sağ tıklayın (sunucuda silinir, Geri Dönüşüm Kutusu'na gitmez; bu bilgisayardaki kopya önce Kept içinde saklanır). Bir dosyada ayrıca **Bir kopya indir…** ve **Uzak adresi kopyala** (içinde parola yoktur) bulunur.
- Bir uzak dosyayı aynı konumdaki başka bir klasöre sürüklemek onu taşır; Dosya Gezgini'nden bir uzak klasöre dosya sürüklemek kopyalarını yükler ve orada zaten bulunan bir ad için sorar (Değiştir, İkisini de tut veya Atla).
- Kenar çubuğundaki arama uzak klasörlerde de çalışır: dosya adları henüz açılmamış klasörlerde aranır (en fazla 200 klasör ve aramayı durdurabilirsiniz); içerik yalnızca önceden indirilmiş dosyalarda aranır, ta ki **Uzak klasörün tüm içeriğinde ara…** seçeneğini seçene kadar; bu seçenek kalanları aramak için indirir ve çok sayıda dosya varsa önce bunun kabaca ne kadar olduğunu söyler.
- Uzak bir klasörde **Hızlı aç** (Ctrl+P), zaten açılmış klasörlerdeki dosyaları sunucuya yeniden sormadan sunar.

---

## 9. Sık sorulan sorular

**Resimler görünmüyor**

- Yerel resimler: yolun belgenin klasörüne göre doğru olup olmadığını denetleyin; belge kaydedilmemişken göreli yollar "Varsayılan resim kök dizini" temel alınarak çözülür
- Web resimleri: adresin bir tarayıcıda açılıp açılmadığını denetleyin

**Resim yükleme başarısız oluyor**

- Önce yapılandırma sayfasında **Yüklemeyi test et** ile deneyin ve hata iletisini okuyun
- Yapılandırmanın "Etkinleştir" anahtarının açık olduğundan ve **Ayarlar → Resim → Şununla yükle** altında seçili olduğundan emin olun
- S3: Endpoint, Region, anahtar izinleri ve bucket'ın herkese açık okuma ayarını denetleyin; kayıtlı bir bağlantıyla **Ayarlar → Bulut depolama** içinde **Düzenle → Bağlantıyı test et** kullanın
- WebDAV: klasörün bulunamadığı söyleniyorsa bağlantının adresinin paylaşılan klasörün adıyla ve `/` ile bittiğini denetleyin (örneğin `https://nas:5006/share/`); sunucu istekleri şimdilik reddediyorsa verdiği süreden sonra yeniden deneyin
- Bu yüklemenin kullandığı bulut depolamanın artık kayıtlı olmadığı söyleniyorsa: bağlantı **Ayarlar → Bulut depolama** içinde kaldırılmıştır; yükleme yapılandırmasında başka birini seçin
- PowerShell: betiğin son çıktısının adres olduğundan emin olun; önce bir PowerShell penceresinde `Upload-Image 'C:\某张图片.png'` komutunu elle çalıştırıp çıktıya bakabilirsiniz

**Uzun belgeler yavaş açılıyor ya da yanlış görünüyor**

- Uzun bir belge aşamalı olarak çizilir: bıraktığınız yerden açılır, geri kalanı arka planda çizilir. Açılırken bir şey yanlış görünüyorsa belgeyi bir kerede çizmek için **Ayarlar → Düzenleyici → Uzun belgeleri aşamalı olarak çiz** ayarını kapatın
- **Uzun belgelerin düzenini önceden hesapla (deneysel)** (aynı sayfada): uzun belgelerde kaydırma çubuğu ve anahattan atlamalar daha isabetli olur

**Sorun bildirme**

**Yardım** menüsündeki geri bildirim öğelerini kullanın (**Ayarlar → Hakkında** içindeki **Geri bildirim gönder** düğmesinin altında da bulunur). Sürüm numarasını ve sorunu yeniden oluşturma adımlarını ekleyin: sürüm **Ayarlar → Hakkında** sayfasındadır; o sayfadaki **Günlük klasörünü aç** düğmesine tıklayıp oradaki `debug.log` dosyasını ekleyin. Günlük bilgisayarınızda kalır ve asla kendiliğinden yüklenmez.
