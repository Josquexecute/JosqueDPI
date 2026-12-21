# JosqueDPI kullanım kılavuzu

[Kurulum ve indirme](../README.md) · [Sorun giderme](#sorun-giderme) · [Güncelleme ve kaldırma](#güncelleme-ve-kaldırma) · [Test sonuçları](testler.md)

JosqueDPI, seçtiğiniz HTTPS bağlantılarını bilgisayarınızdaki bir proxy üzerinden yönlendirir. Alan adlarını şifreli DNS ile çözer. Ek sürücü, tarayıcı eklentisi veya kök sertifika kurmaz.

## Kurmadan önce

Windows 10 sürüm 1809 veya üzeri, Windows PowerShell 5.1 ve .NET Framework 4.8 gerekir. Windows 11 de desteklenir. Kurulum ve bilgisayar genelindeki değişiklikler için yönetici izni istenir. Kurucu, C# panelini ve ağ hizmetini Windows’un .NET Framework derleyicisiyle bilgisayarınızda derler. Panel açıkken arka planda PowerShell çalıştırmak gerekmez.

Kurulum yapmadan denemek için ZIP’i bir klasöre çıkarıp **`Baglanti-Testi.bat`** dosyasını açın. Araç önce normal bağlantıyı, ardından geçici proxy’yi sınar. Çalışan bir kurulum varsa yalnızca o kurulumu kontrol eder.

Kurucuya geçmek için çıkardığınız klasördeki **`Kur.bat`** dosyasını açın. İlk kurulumda yalnızca Discord hazır gelir. Windows açılışında yönlendirmenin başlamasını istemiyorsanız ilk kutunun işaretini kaldırın. `hosts` uyumluluğu varsayılan olarak kapalıdır. [Kullanım koşullarını ve izinleri](../KULLANIM-KOSULLARI.txt) kurulumdan önce inceleyebilirsiniz.

## Uygulama veya site ekleme

**Bağlantı → Bilgisayar genelinde** bölümünde eklediğiniz adresler bu bilgisayardaki tüm kullanıcılar için geçerli olur. Aynı adreslere bağlanan programlar da etkilenir.

### Uygulama ekleme

1. Eklemek istediğiniz programı açın ve içinde bir sayfaya girin.
2. JosqueDPI’de **Uygulama ekle** düğmesine basın. Programı seçin. Listede yoksa **Yenile** veya **Dosyadan seç** seçeneğini kullanın.
3. Yalnızca tanıdığınız adresleri işaretleyin ve **Ekle** düğmesine basın.

![Örnek uygulama için bulunan adreslerden birinin seçilmesi](uygulama-ekle.png)

JosqueDPI aynı dosyadan çalışan işlemleri tek satırda gösterir. Açık HTTPS bağlantılarını Windows DNS önbelleğiyle karşılaştırır. Aynı sunucuda farklı siteler bulunabildiği için öneriler otomatik seçilmez. Uygulamanın daha sonra kullandığı yeni adresleri ayrıca eklemeniz gerekir.

**Adres bulunamadıysa** programda bir sayfa daha açıp **Tekrar bul** düğmesine basın. Windows önbelleği göstermiyorsa **İzinle bul** yalnızca o arama için yönetici izni ister. İsterseniz bağlantıyı kendiniz yapıştırabilirsiniz.

### Site ekleme

**Site ekle** düğmesine basın, bağlantıyı yapıştırın ve **Ekle**’yi seçin. İsim alanını boş bırakabilirsiniz. Birden fazla bağlantı için her satıra bir tane yazın.

Örneğin `https://www.example.org/sayfa?x=1` bağlantısından yalnızca `www.example.org` kaydedilir. `api.example.org` için ayrı bir kayıt gerekir. Discord’un hazır profili kendi alt alan adlarını da kapsar.

### Kayıtları değiştirme

- Bir kaydı açmak veya kapatmak için yanındaki anahtarı kullanıp **Değişiklikleri uygula** düğmesine basın.
- Adını veya adreslerini değiştirmek için **Düzenle → Kaydet** yolunu izleyin.
- Kaydı kaldırmak için **Düzenle → Listeden çıkar** seçeneğini onaylayın.

Genel yönlendirme kapalıysa kayıt eklemek onu açmaz. Etkinleştirmek için **Bağlantı → Başlat** düğmesine basın.

## Yalnızca bir programı yönlendirme

1. Genel yönlendirme de açıksa ve onu kullanmak istemiyorsanız **Bağlantı → Durdur** düğmesine basın.
2. **Tek uygulama → Dosyadan seç** ile güvendiğiniz programın `.exe` dosyasını seçin.
3. Program açıksa kapatın. JosqueDPI’de **Başlat** düğmesine basın.

Tarayıcı tabanlı bir program için **Chromium / Electron** seçeneğini deneyin. Diğer programların `HTTPS_PROXY` ayarını desteklemesi gerekir. Yönlendirme, başlatılan programı ve ayarı devralan alt işlemleri kapsar. Ana işlem kapandığında ona ayrılan proxy de kapanır.

**Listeden çıkar** yalnızca kaydı siler. Program dosyası ve çalışan işlemler korunur. **Bilgisayar geneline ekle** düğmesiyle programın adreslerini ayrıca seçebilirsiniz. İki liste birbirinden bağımsızdır.

## Pencereyi kapatma ve yönlendirmeyi durdurma

| Yapmak istediğiniz | Nasıl yapılır? |
| --- | --- |
| Paneli gizlemek | **X** düğmesine basın. Açık sekme ve kaydedilmemiş değişiklikler korunur. |
| Paneli geri açmak | Saatin yanındaki JosqueDPI simgesine tıklayın veya Başlat menüsünden açın. Simge, gizli simgeler menüsünde olabilir. |
| Görev çubuğuna küçültmek | **–** düğmesine basın. |
| Panelden çıkmak | Simgeye sağ tıklayıp **Panelden çık** seçeneğini kullanın. Ağ hizmeti çalışmaya devam eder. |
| Genel yönlendirmeyi kapatmak | **Bağlantı → Durdur** düğmesine basın. Tek uygulama modu bağımsız çalışır. |

## Sorun giderme

**Kur.bat açılmıyor.** Dosyaları arşivden yazma izniniz olan bir klasöre çıkarın. Bu sürüm kod imzalama sertifikasıyla imzalanmamıştır. Windows dosyaları engelliyorsa kaynağı ve içeriği doğrulayın. Kendi bilgisayarınızda güvendiğiniz ZIP için **Özellikler → Engellemeyi kaldır** seçeneği varsa uygulayıp tekrar çıkarın. Kurumsal ilkelere uyun. Kurucu güvenlik yazılımını veya PowerShell yürütme ilkesini değiştirmez.

**Discord bağlanmıyor.** **Bağlantı** ekranında yönlendirmenin ve Discord anahtarının açık olduğunu kontrol edin. **Bağlantıyı test et** düğmesine basın. Discord hâlâ eski bağlantıyı kullanıyorsa tamamen kapatıp yeniden açın.

**Hizmet durmuş.** **Ayarlar → Yönlendirmeyi onar** seçeneğini deneyin. Port veya DNS çakışması varsa **Günlük** bölümündeki açıklamayı kontrol edin. JosqueDPI diğer programları otomatik kapatmaz. Önceki bağlantınıza dönmek için **Durdur** düğmesini kullanın.

**VPN bağlanmıyor.** Önce VPN uygulamasında tünelin bağlı göründüğünü kontrol edin. NetBird kullanıyorsanız PowerShell’de `netbird status` komutu bağlantı durumunu gösterir. JosqueDPI’deki **Yönlendirmeyi onar** yalnızca JosqueDPI ayarlarını yeniden uygular. VPN sürücüsünü veya tünelini onarmaz.

**Tarayıcıda site açılmıyor.** Tarayıcının kendi şifreli DNS ayarı Windows’un kuralını atlayabilir. Uyumlu bir tarayıcıyı **Tek uygulama** modunda deneyin. Yöntem seçimi varsayılan olarak otomatiktir. Ağ değişince yeniden kontrol edilir. Gerekirse **Ayarlar** bölümünden farklı bir yöntem seçebilirsiniz.

**Testte 403 veya 404 görüyorum.** Bu yanıtlar sunucuya ulaşıldığını gösterebilir. Test, TLS bağlantısını ve sunucunun yanıtını kontrol eder. Hesaba giriş yapmaz, ses kanalına veya oyuna katılmaz. Gösterilen süre HTTPS isteğinin toplam süresidir.

![Discord’un dört adresi için bağlantı testi](test.png)

## Güncelleme ve kaldırma

**Güncellemek için** saatin yanındaki JosqueDPI simgesine sağ tıklayıp **Panelden çık** seçeneğini kullanın. Tek uygulama moduyla başlattığınız programları kapatın. [Yeni ZIP’i indirin](https://github.com/Josquexecute/JosqueDPI/archive/refs/heads/main.zip) ve ayrı bir klasöre çıkarın. **`Kur.bat`** dosyasını açıp **Güncelle** düğmesine basın. Eski kurulumlardaki Roblox anahtarı ve diğer tercihleriniz korunur.

**Kaldırmak için** JosqueDPI’de **Ayarlar → Kaldır** seçeneğini veya Windows’un **Yüklü uygulamalar** listesini kullanın. Kaldırıcı hizmeti, program dosyalarını, JosqueDPI’nin DNS kuralını ve doğrulanmış `hosts` bölümünü kaldırır. Yedekler, günlükler, kişisel tercihler ve elle kaydettiğiniz raporlar kalabilir.

## Windows’ta neler değişir?

- Program `C:\Program Files\JosqueDPI` altına kurulur. Başlat menüsüne bir kısayol ve Yüklü uygulamalar listesine bir kaldırma kaydı eklenir. Ağ hizmeti `NT AUTHORITY\LocalService` hesabında çalışır.
- Genel yönlendirme açıkken hizmet Windows ile başlar. **Durdur** düğmesi JosqueDPI’nin DNS kuralını ve varsa onaylanmış `hosts` bölümünü kaldırır. Hizmet elle başlatılacak şekilde ayarlanır. **Başlat** düğmesi yönlendirmeyi tekrar etkinleştirir.
- Windows DNS ilkesi (NRPT) yalnızca seçili adresleri `127.53.53.53` üzerindeki yerel sunucuya gönderir. Hizmet UDP 53 ve TCP 443 bağlantı noktalarını dinler. Proxy dışarıya açılmaz. IP adresleri HTTPS üzerinden Cloudflare, Google veya AdGuard DNS ile çözümlenir. Şifresiz DNS yedeği kullanılmaz.
- JosqueDPI, TLS bağlantısının başındaki sunucu adını okur. HTTPS içeriğinin şifresini çözmez. Ağ bağdaştırıcısının DNS ayarı, sistem proxy’si, güvenlik duvarı, WireSock ve diğer VPN hizmetleri değiştirilmez. Kurallar uygulanırken Windows DNS önbelleği temizlenir.
- **Ayarlar → Uyumluluk** açılırsa `hosts` dosyası yedeklenir ve yalnızca işaretli bir bölüm eklenir. Çakışan bir kayıt veya elle değiştirilmiş bir JosqueDPI bölümü varsa işlem durur.
- Sistem ayarları ve hizmet günlüğü `%ProgramData%\JosqueDPI` altında, kişisel uygulama listesi `%LOCALAPPDATA%\JosqueDPI\apps.json` dosyasındadır. `Backup` klasörüne yalnızca yöneticiler ve sistem hesabı erişebilir. Raporlar otomatik gönderilmez.

### Bağlantı sınırları

JosqueDPI seçilen HTTPS trafiğini yönlendirir. IP adresinizi gizlemez. Ses ve oyun içi UDP trafiğini tünellemez. Genel kurallar seçili alan adlarında 443 dışındaki bağlantıları da etkileyebilir. Discord ses sunucularının `*.discord.media` adresleri, gecikme testi adresi hariç, gerçek IP’lerine çözülür. Şifreli sunucu adı (ECH), uygulamanın kendi DNS’i, farklı protokoller ve ağ politikaları uyumluluğu sınırlandırabilir.

[Derleme ve doğrulama adımları](testler.md) · [Kaynak alınan EMYDPI sürümü](https://github.com/yigitislamoglu/EMYDPI/commit/85c8dd990fb6c518473856e6caf8ec7a06c1cac7) · [MIT lisansı ve telif bildirimleri](../LICENSE)
