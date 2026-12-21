# JosqueDPI

Windows'ta Discord ve seçtiğiniz HTTPS adresleri için yerel proxy ve şifreli DNS. Kullanıcı arayüzü PowerShell ve WPF, ağ motoru C# ile yazıldı. Ek ağ sürücüsü, tarayıcı eklentisi veya kök sertifika yüklemez.

**[Kaynak kodu ve kurucuyu indir](https://github.com/Josquexecute/JosqueDPI/archive/refs/heads/main.zip)** · [Kullanım koşulları](KULLANIM-KOSULLARI.txt) · [Testler ve sınırlar](docs/testler.md) · [MIT lisansı](LICENSE)

![JosqueDPI bağlantı ekranı](docs/baglanti.png)

## İlk kullanım

Windows 10 1809 veya daha yeni bir sürüm, Windows PowerShell 5.1 ve .NET Framework 4.8 gerekir. Kurulum ve bilgisayar genelindeki değişiklikler için yönetici izni gerekir. Kod, Windows'un .NET Framework derleyicisiyle bilgisayarınızda derlenir.

1. ZIP dosyasını yazma izniniz olan bir klasöre çıkarın. Dosyaları arşivin içinden çalıştırmayın.
2. İsterseniz kurmadan önce **Baglanti-Testi.bat** dosyasını açın. Normal bağlantıyı ve geçici proxy'yi sırayla sınar. Etkin bir kurulum varsa yalnızca o kurulumu kontrol eder.
3. **Kur.bat** dosyasını açın. Kullanım koşullarını okuyun. Başlangıç tercihinizi seçin ve kabul ediyorsanız kutuyu işaretleyip **Kur** düğmesine basın. `hosts` seçeneği başlangıçta kapalıdır.
4. Başlat menüsünde **JosqueDPI**'yi açın. **Bağlantıyı test et** düğmesine basın. Discord eski bağlantısını kullanıyorsa kapatıp yeniden açın.

İlk kurulumda yalnızca **Discord** hazır gelir. Diğer programları ve siteleri **Bağlantı → Uygulama ekle** veya **Site ekle** ile ekleyin. Güncelleme, önceki kurulumdaki Roblox anahtarını ve diğer tercihlerinizi korur.

**X** düğmesi paneli saatin yanındaki bildirim alanına küçültür. Açık sekme ve uygulanmamış değişiklikler korunur. Geri dönmek için JosqueDPI simgesine tıklayın veya Başlat menüsünden uygulamayı tekrar açın. Simge görünmüyorsa saatin yanındaki gizli simgeler menüsüne bakın. **–** düğmesi pencereyi normal şekilde görev çubuğuna küçültür.

Paneli tamamen kapatmak için simgeye sağ tıklayıp **Panelden çık** seçeneğini kullanın. Ağ hizmeti çalışmaya devam eder. Yönlendirmeyi de kapatmak için önce **Bağlantı → Durdur** düğmesine basın.

Windows indirilen betikleri engelliyorsa kaynağı ve dosyaları doğrulayın. Kendi bilgisayarınızda güvendiğiniz ZIP için Özellikler penceresinde **Engellemeyi kaldır** seçeneği varsa uygulayıp tekrar çıkarın. Kurumsal ilkelere uyun. Kurucu PowerShell yürütme ilkesini veya güvenlik yazılımını değiştirmez. Bu sürüm kod imzalama sertifikasıyla imzalanmamıştır.

## Nasıl kullanılır?

| Amaç | Yapılacak işlem | Kapsam |
| --- | --- | --- |
| Discord | **Bağlantı** ekranında anahtarı açın ve **Değişiklikleri uygula** düğmesine basın. | Discord adresleri ve alt alan adları |
| Uygulama eklemek | **Bağlantı → Uygulama ekle** ile bir uygulama seçin. Tanıdığınız adresleri işaretleyip **Ekle** düğmesine basın. | Seçtiğiniz adreslere bağlanan tüm programlar |
| Site eklemek | **Bağlantı → Site ekle** ile bağlantıyı yapıştırın ve **Ekle** düğmesine basın. Adı boş bırakabilirsiniz. | Yalnızca yazdığınız tam alan adı, tüm kullanıcılar için |
| Sadece bir program | **Tek uygulama → Dosyadan seç** ile güvenilir bir `.exe` seçin. Varsa açık örneği kapatın ve **Başlat** düğmesine basın. | Başlatılan işlem ve desteklenen alt işlemleri |
| Değiştirmek veya kaldırmak | **Bağlantı** ekranındaki kayıtta **Düzenle** seçeneğini kullanın. Değişiklikleri kaydedin veya **Listeden çıkar** seçeneğini onaylayın. | Tek uygulama listesindeki kayıt korunur. |
| Uygulamayı listeden silmek | **Tek uygulama** ekranında seçip **Listeden çıkar** düğmesine basın. | Program dosyası silinmez. Çalışan süreç kapanmaz. |

![Örnek uygulama için adres seçimi](docs/uygulama-ekle.png)

**Bilgisayar genelinde** bir uygulama seçtiğinizde JosqueDPI o uygulamanın açık HTTPS bağlantılarıyla Windows DNS önbelleğini karşılaştırır. Aynı dosyadan çalışan işlemler tek satırda gösterilir. Programı listede bulamazsanız **Dosyadan seç** seçeneğini kullanın. **Tek uygulama** ekranındaki kayıtlar için de **Bilgisayar geneline ekle** düğmesi var.

**Adres çıkmazsa** uygulamada bir sayfa açıp **Tekrar bul** düğmesine basın. Windows önbelleği göstermiyorsa **İzinle bul** yalnızca o arama için yönetici izni ister. İsterseniz bağlantıyı doğrudan yapıştırın. Aynı sunucuda farklı siteler bulunabildiğinden öneriler otomatik seçilmez. Yeni adresler sonradan kendiliğinden eklenmez.

**Site eklerken** `https://www.example.org/sayfa?x=1` yazarsanız yalnızca `www.example.org` kaydedilir. Birden fazla adres için her satıra bir tane yazın. Yönlendirme kapalıysa yeni kayıt eklemek onu açmaz. **Başlat** ile etkinleştirebilirsiniz.

Yalnızca uygulama modunu kullanacaksanız **Bağlantı → Durdur** ile genel yönlendirmeyi kapatabilirsiniz. Uygulama modu bağımsız çalışır. Tarayıcı tabanlı bir uygulama için **Chromium / Electron** seçeneğini deneyin. Diğer uygulamaların `HTTPS_PROXY` ortam değişkenini desteklemesi gerekir. Bu modu desteklemeyen programlar ayarı yok sayabilir. Uygulamanın ana işlemi sonlandığında ona ayrılan proxy de kapanır.

## Windows'ta neler değişir?

- Program varsayılan olarak `C:\Program Files\JosqueDPI` altına kurulur. Ağ hizmeti `NT AUTHORITY\LocalService` hesabında çalışır. Başlat menüsünde bir kısayol ve Yüklü uygulamalar listesinde kaldırma kaydı oluşturulur.
- Bilgisayar genelinde yönlendirme açıkken Windows hizmeti otomatik başlar. **Durdur** düğmesi bizim DNS kuralımızı ve varsa onaylanmış `hosts` bölümünü kaldırır, hizmeti el ile başlatma durumuna alır. **Başlat** bunları yeniden etkinleştirir. Pencereyi kapatmak hizmeti durdurmaz.
- Windows Ad Çözümleme İlkesi Tablosu (NRPT), yalnızca seçili adresleri `127.53.53.53` üzerindeki yerel DNS sunucusuna gönderir. Hizmet UDP 53 ve TCP 443 dinler. Proxy dışarıya açılmaz. Hedef IP adresi HTTPS üzerinden Cloudflare, Google veya AdGuard DNS ile çözümlenir. Şifresiz DNS yedeği kullanılmaz.
- Bağlantı motoru TLS başlangıcındaki sunucu adını okur. HTTPS içeriğinin şifresini çözmez. Adaptörün DNS'i, sistem proxy'si, güvenlik duvarı, WireSock veya başka VPN hizmetleri değiştirilmez. Sistem DNS önbelleği kurallar uygulanırken temizlenir.
- **Ayarlar → Uyumluluk** ayrıca açılırsa, `hosts` dosyasına yalnızca işaretli bir bölüm eklenir. Önce yedek alınır. Başka bir kayıtla çakışma veya elle değiştirilmiş bir JosqueDPI bölümü bulunursa işlem durur.
- Sistem ayarları ve yerel hizmet günlüğü `%ProgramData%\JosqueDPI` altında, kullanıcıya özel uygulama listesi `%LOCALAPPDATA%\JosqueDPI\apps.json` dosyasındadır. `Backup` klasörü yönetici ve sistem hesabına ayrılmıştır. Raporlar otomatik gönderilmez.

## Bağlantı sorunları

**Bağlantı testi** her hedef için TLS doğrulamasını, HTTP kodunu ve süreyi gösterir. `403` ve `404` yanıtları sunucuya ulaşıldığını gösterebilir. Hesap erişimini veya oyunun çalıştığını kanıtlamaz. Gösterilen süre HTTPS isteğinin toplamıdır.

![Gerçek bağlantı testi ekranı](docs/test.png)

- **Hizmet durmuşsa** önce **Ayarlar → Yönlendirmeyi onar** seçeneğini deneyin. Bağlantıyı geri almak için **Durdur** düğmesini kullanın.
- **Port veya DNS çakışması varsa** diğer programlar otomatik olarak kapatılmaz. Çakışan profili devre dışı bırakın. Günlükteki açıklamayı kontrol edin.
- **Tarayıcı farklı DNS kullanıyorsa** kendi şifreli DNS ayarı Windows'un yönlendirmesini atlayabilir. Uyumlu tarayıcıyı uygulama modunda deneyin.
- **Yöntem seçimi** varsayılan olarak otomatiktir. Ağ değişince yöntem yeniden kontrol edilir. Gerekirse Ayarlar ekranında tek bir yöntem seçilebilir.
- **Güncelleme** için bildirim alanındaki simgeye sağ tıklayıp **Panelden çık** seçeneğini kullanın. Uygulama moduyla başlattığınız programları kapatın. Yeni klasörden `Kur.bat` dosyasını açıp **Güncelle** düğmesine basın. Profil tercihleri korunur.
- **Kaldırma** için **Ayarlar → Kaldır** veya Windows'un **Yüklü uygulamalar** listesini kullanın. Hizmet, program dosyaları, kendi DNS kuralı ve doğrulanmış `hosts` bölümü kaldırılır. Yedekler, yerel günlükler, kişisel tercihler ve el ile kaydedilen raporlar kalabilir.

### Kapsam

JosqueDPI, seçilmiş HTTPS trafiğine odaklanır. IP adresinizi gizlemez, tüm cihaz için VPN tüneli kurmaz. Oyun içi UDP trafiği ve ses paketleri tünellenmez. Genel kurallar seçilen alan adlarındaki 443 dışı bağlantıları da etkileyebilir. Discord ses sunucuları için `*.discord.media` adresleri, gecikme testi adresi hariç, gerçek IP'lerine çözülür. Şifreli sunucu adı (ECH), uygulamanın kendi DNS'i, başka protokoller ve ağ politikaları uyumluluğu sınırlandırabilir.

## Kaynak ve lisans

[EMYDPI v2.0.0](https://github.com/yigitislamoglu/EMYDPI/tree/v2.0.0) temel alınmıştır. Kaynak revizyonu [85c8dd9](https://github.com/yigitislamoglu/EMYDPI/commit/85c8dd990fb6c518473856e6caf8ec7a06c1cac7). Önceki yazarın telif bildirimi ve yeni katkılar [LICENSE](LICENSE) dosyasında yer alır. Derleme, doğrulama adımları ve test kapsamı [test belgesinde](docs/testler.md) bulunur.
