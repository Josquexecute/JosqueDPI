# JosqueDPI geliştirme notları

## 2.2.0

- Discord’un App ve Phoenix güncelleme listeleri için gerçek yanıt doğrulaması eklendi.
- Otomatik mod, hızlı bağlantı kesilmelerinde başka yönteme geçer. Uzun beklemeler için süre sınırı vardır.
- **Bağlantı kontrolü** ekranında aynı hedefler doğrudan ve JosqueDPI üzerinden karşılaştırılabilir.

## Ücretsiz ülke seçimi (beta)

**Yönet ve ülke seç** ile her uygulama için ayrı tercih saklanır. Seçenek varsayılan olarak kapalıdır. [Kapsam, gizlilik ve kullanım](docs/kullanim.md#ülke-seçimi-beta)

- [x] Altı Tor çıkış tercihini, ayrı onayı ve yerel yönlendirmeye dönüşü ekle.
- [x] Tor paketini, çevrimdışı ayarları, uygulamaların birbirinden ayrılmasını ve hata durumlarını test et.
- [x] Hollanda seçiliyken Brave’in çıkışını bağımsız olarak doğrula. [Canlı testte](docs/testler.md) Brave ve doğrudan bağlanan ikinci uygulama farklı IP adresleri kullandı. NetBird bağlı kaldı.
