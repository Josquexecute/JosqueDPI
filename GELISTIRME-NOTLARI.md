# JosqueDPI geliştirme notları

## 2.2.0

- Discord’un App ve Phoenix güncelleme listeleri için gerçek yanıt doğrulaması eklendi.
- Otomatik mod, hızlı bağlantı kesilmelerinde başka yönteme geçer. Uzun beklemeler için süre sınırı vardır.
- **Bağlantı kontrolü** ekranında aynı hedefler doğrudan ve JosqueDPI üzerinden karşılaştırılabilir.

## Ücretsiz ülke seçimi (beta)

**Yönet ve ülke seç** ile her uygulama için ayrı tercih saklanır. Seçenek varsayılan olarak kapalıdır. [Kapsam, gizlilik ve kullanım](docs/kullanim.md#ülke-seçimi-beta)

- [x] Altı Tor çıkış tercihini, ayrı onayı ve yerel yönlendirmeye dönüşü ekle.
- [x] Tor paketini, çevrimdışı ayarları, uygulamaların birbirinden ayrılmasını ve hata durumlarını test et.
- [ ] Canlı bir Tor bağlantısında Brave’in dış IP adresini ve ülkesini bağımsız olarak doğrula. Aynı anda ikinci bir uygulamanın IP’sini ve VPN bağlantısını karşılaştır.
