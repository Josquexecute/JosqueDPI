# JosqueDPI geliştirme notları

## 4.0.2

- Açık bağlantılarda eşzamansız aktarım ve trafiğe göre büyüyen tamponlar kullanılır. Ağ değişimi bildirimleri tek zamanlayıcıda birleştirilir.
- Simge önbelleği eklendi. Panel gizliyken, küçültüldüğünde ve Bağlantı sayfasından çıkınca durum kontrolü durur.
- Bazı oyun koruma hizmetleri uygulama seçimi dışında tutulur. Uygulama hizmeti başlatılamadığında izlenebilecek adımlar gösterilir.
- [Yük testi, uzak WireGuard ölçümleri ve sınırlar](docs/testler.md#402-performans-ve-uyumluluk).

## 4.0.1

- Uygulama aynı yerel port ve hedefle yeniden bağlanırken önceki ülke veya ağ bağdaştırıcısına ait kayıt artık kullanılmaz. Aynı bağlantı için yinelenen istekler mevcut eşleşmeyi korur.
- [Tek komutla senaryo testleri](docs/testler.md#senaryo-testleri) uygulama tercihlerini, Discord yöntemlerini, ağ kesintilerini ve güncelleme hatalarını sınar.

## 4.0.0

- Bağlan ve Duraklat düğmeleri uygulama başına çalışır. İlk bağlantıda açık onayla otomatik Tor çıkışı ve ek koruma önerilir. Önceki tercihler korunur.
- Hızlı mod 1–4 profilin ilk doğrulama sürelerini karşılaştırır. Sunucu yanıt vermezse seçili trafik bekler ve yeniden bağlantı denenir.
- Discord güncelleyicisi için TLS 1.2 ile gerçek liste yanıtı denetlenir. Ana sürüm yükselirken hizmet yeni motorla başlar.
- Saat yanındaki simge oturum açılışında başlatılabilir. Otomatik güncelleme başarısız olursa yeniden denenir. Doğrulanmış kurucu yeniden kullanılabilir.
- [Kapsam ve testler](docs/testler.md). Gerçek sağlayıcı performansı ve tüm sistemlerdeki uyumluluk doğrulanmadı.

## 3.0.0

- Normal, Hızlı ve Gizli modları uygulama başına seçilir. Eski ülke tercihleri Gizli modda korunur.
- Hızlı mod için [wireguard-go](https://git.zx2c4.com/wireguard-go/) ve mevcut WinDivert kullanılır. Kullanıcının kendi profili gerekir. Ücretli hizmet veya paylaşılan anahtar eklenmedi.
- İki yerel uç ve paketlenmiş bileşenle çift yönlü aktarım doğrulandı. Gerçek sağlayıcıyla hız, gecikme, bağlantı kopması ve sürücü üzerinden uygulama ayrımı henüz sınanmadı.

## 2.2.0

- Discord’un App ve Phoenix güncelleme listeleri için gerçek yanıt doğrulaması eklendi.
- Otomatik mod, hızlı bağlantı kesilmelerinde başka yönteme geçer. Uzun beklemeler için süre sınırı vardır.
- **Bağlantı kontrolü** ekranında aynı hedefler doğrudan ve JosqueDPI üzerinden karşılaştırılabilir.

## Ücretsiz ülke seçimi (beta)

**Mod ve ülke** ile her uygulama için ayrı tercih saklanır. Seçenek varsayılan olarak kapalıdır. [Kapsam, gizlilik ve kullanım](docs/kullanim.md#ülke-seçimi-beta)

- [x] Altı Tor çıkış tercihini, ayrı onayı ve yerel yönlendirmeye dönüşü ekle.
- [x] Tor paketini, çevrimdışı ayarları, uygulamaların birbirinden ayrılmasını ve hata durumlarını test et.
- [x] Hollanda seçiliyken Brave’in çıkışını bağımsız olarak doğrula. [Canlı testte](docs/testler.md) Brave ve doğrudan bağlanan ikinci uygulama farklı IP adresleri kullandı. NetBird bağlı kaldı.
