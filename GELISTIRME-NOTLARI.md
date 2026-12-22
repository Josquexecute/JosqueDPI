# JosqueDPI geliştirme notları

## 3.0.0

- Normal, Hızlı ve Gizli modları uygulama başına seçilir. Eski ülke tercihleri Gizli modda korunur.
- Hızlı mod için [wireguard-go](https://git.zx2c4.com/wireguard-go/) ve mevcut WinDivert kullanılır. Kullanıcının kendi profili gerekir. Ücretli hizmet veya paylaşılan anahtar eklenmedi.
- İki yerel uç ve paketlenmiş bileşenle çift yönlü aktarım doğrulandı. Gerçek sağlayıcıyla hız, gecikme, bağlantı kopması ve sürücü üzerinden uygulama ayrımı henüz sınanmadı.

## 2.2.0

- Discord’un App ve Phoenix güncelleme listeleri için gerçek yanıt doğrulaması eklendi.
- Otomatik mod, hızlı bağlantı kesilmelerinde başka yönteme geçer. Uzun beklemeler için süre sınırı vardır.
- **Bağlantı kontrolü** ekranında aynı hedefler doğrudan ve JosqueDPI üzerinden karşılaştırılabilir.

## Ücretsiz ülke seçimi (beta)

**Yönet ve ülke seç** ile her uygulama için ayrı tercih saklanır. Seçenek varsayılan olarak kapalıdır. [Kapsam, gizlilik ve kullanım](docs/kullanim.md#ülke-seçimi-beta)

- [x] Altı Tor çıkış tercihini, ayrı onayı ve yerel yönlendirmeye dönüşü ekle.
- [x] Tor paketini, çevrimdışı ayarları, uygulamaların birbirinden ayrılmasını ve hata durumlarını test et.
- [x] Hollanda seçiliyken Brave’in çıkışını bağımsız olarak doğrula. [Canlı testte](docs/testler.md) Brave ve doğrudan bağlanan ikinci uygulama farklı IP adresleri kullandı. NetBird bağlı kaldı.
