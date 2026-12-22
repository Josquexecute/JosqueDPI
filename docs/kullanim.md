# JosqueDPI 4.0 kullanım kılavuzu

[Windows için indir](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) · [English](english.md) · [Kullanım koşulları](../KULLANIM-KOSULLARI.txt)

## Kurulum

1. Windows 10 sürüm 1809 veya daha yeni bir Windows bilgisayarda **JosqueDPI-Setup.exe** dosyasını açın. Windows yönetici izni gerekir. Kurulum ekranından dili değiştirebilirsiniz.
2. İlk kurulumda **Discord** seçilidir. Windows açıldığında hizmetin başlamasını istemiyorsanız ilgili kutuyu kaldırın. **Gelişmiş seçenekler** içindeki `hosts` uyumluluğu varsayılan olarak kapalıdır.
3. Koşulları okuyun. Kabul ediyorsanız kutuyu işaretleyip **Kur**’a basın. Panel açılınca **Bağlantıyı kontrol et**’i seçin. Önceden açık olan Discord’u tamamen kapatıp yeniden açın.

Kurucu projenin kendi sertifikasıyla imzalıdır. Windows yayıncıyı tanımayabilir. [Dosya doğrulama](testler.md#indirilen-dosyayı-kontrol-etme)

![Kurulum ekranındaki koşullar ve seçenekler](kurulum.png)

## Uygulama veya site ekleme

**Bağlantı** ekranında kayıtlı uygulamalar Windows hesabınıza özeldir. **Bilgisayar genelinde** bölümündeki adresler aynı adresi kullanan diğer programları ve kullanıcıları da etkiler.

- **Hazır profil** için **Uygulama ekle**’ye tıklayın. Discord ve Roblox kendi alan adlarını ve alt alanlarını kapsar. Steam, Twitch ve Telegram Web için önerilen web adreslerini inceleyip düzenleyin ve **Ekle**’ye basın.
- **Sadece bir program** için **Uygulama ekle**’de adına tıklayın. Kısayolunu Bağlantı’ya sürükleyebilir veya **Dosyadan seç…**’i kullanabilirsiniz. Adres gerekmez.
- **Tüm bilgisayar** için uygulamanın yanındaki **Adres seç**’e basın. Program açıksa ve internete bağlıysa adresleri bulmak kolaylaşır.
- **Site** için **Site ekle**’ye basın ve bağlantıyı yapıştırın. Örneğin `https://www.ornek.com/sayfa?q=1` yalnızca `www.ornek.com` olarak kaydedilir. Birden çok adresi ayrı satırlara yazın. İsim alanı isteğe bağlıdır.

![Hazır profiller ve bilgisayardaki uygulamaları arama](katalog.png)

Aynı sunucuyu birden fazla site kullanabilir. Yalnızca tanıdığınız adresleri işaretleyip **Ekle**’ye basın. Öneriler için Windows izni gerekiyorsa **İzinle bul**’u kullanabilir veya bağlantıyı kendiniz girebilirsiniz. Kısayoldaki ek komutlar çalıştırılmaz.

![İşaretlenmiş örnek adres ve elle bağlantı girme alanı](uygulama-ekle.png)

**Adres kurallarını açmak veya kapatmak** için anahtarı değiştirin, ardından **Değişiklikleri uygula**’ya basın. Son açık profil kapandığında bilgisayar genelinde yönlendirme durur. Kendi profilinizi düzenleyerek **Listeden çıkar**’ı seçebilirsiniz. Roblox’u **Kaldır** ile listeden çıkarabilirsiniz. Discord anahtarını kapalı bırakabilirsiniz.

## Yalnızca bir programı yönlendirme

**Uygulama ekle → uygulamayı seç → Bağlan**. İlk bağlantıda otomatik ülke seçimiyle ücretsiz Tor ve ek koruma önerilir. WinDivert kapalıysa ilk onayla yalnızca seçtiğiniz uygulama etkinleşir. Diğer kayıtlar duraklatılır. Daha önce etkinleştirilmiş kurallar korunur.

**Duraklat** uygulamanın modunu ve profilini saklar. Gerçek IP adresiniz görünebilir. **Bağlan** ile devam edin. Değiştirdikten sonra uygulamayı tamamen kapatıp açın. Tarayıcınızda **Mod ve ülke → IP adresimi kontrol et** düğmesi onayınızla ifconfig.co sitesini açar.

### Kendi IP adresinizle otomatik yönlendirme

1. **Uygulama ekle → Brave**’e basın. Kayıt **Bağlantı** ve **Tek uygulama** ekranlarında kalır. Önceden eklediğiniz programlar otomatik görünür.
2. **Bağlantı → Her açılışta yönlendir** anahtarını açın. Açıklamayı okuyup WinDivert kurulumunu kabul ediyorsanız onaylayın. Windows yönetici izni ister.
3. Brave’i kapatıp normal simgesinden açın. Yeni bağlantılarda otomatik yönlendirme uygulanır. Paneli açık tutmanız gerekmez.
4. **Mod ve ülke → Listeden çıkar** ile bir programı kaldırabilirsiniz. Otomatik mod açıkken yeni bir EXE eklemek veya kaldırmak da yönetici izni gerektirir.

**Açıldığını nasıl anlarım?** Bağlantı ekranında **WinDivert açık** ve Brave’in altında **Kendi simgesinden açabilirsiniz** yazılarını arayın. Ülke seçimi kapalıyken bir IP kontrol sitesinde aynı IP adresini görmeniz normaldir.

![Brave listede ve Her açılışta yönlendir anahtarı açık](brave.png)

**Oyun ve anti-cheat uyumu** — JosqueDPI bilinen bazı oyun koruma hizmetlerini uygulama yönlendirmesi dışında tutar. WinDivert sistem genelinde çalıştığı için bir oyun sürücüyü kabul etmeyebilir. Sorun yaşarsanız oyunu normal şekilde kapatın ve sürücüsüz site kurallarını kullanın. Otomatik yönlendirmeyi kapatmak, içe aktarılan WireGuard kopyalarını siler. Kendi `.conf` dosyanızı saklayın. Güvenlik yazılımını açık bırakın.

**Otomatik modu açarken zaman aşımı olursa** uygulamanın yanında “Yalnızca Başlat ile” yazıyorsa otomatik mod devreye girmemiştir. Bir oyun açıksa normal şekilde kapattıktan sonra yeniden deneyin. Güvenlik yazılımını veya VPN’i kapatmanız gerekmez. Sorun sürerse desteklenen uygulamalar için **Başlat** düğmesini kullanabilirsiniz.

Anahtar kapalıyken **Başlat** ile açılan uyumlu uygulama ve alt işlemleri yerel proxy ayarını alır. Bazı programlar bu ayarı yok sayabilir. Bilgisayar genelindeki adresler ayrı çalışır.

### Hızlı mod (beta)

1. **Bağlantı → Mod ve ülke** ekranında **Hızlı** seçin.
2. Profiliniz yoksa **Ücretsiz profil al** düğmesi [Proton VPN’in WireGuard kılavuzunu](https://protonvpn.com/support/wireguard-configurations) açar. Ücretsiz hesabınızda sunulan bir sunucuyu seçip yapılandırmayı indirin. Hangi ülkelerin sunulduğu sağlayıcıya bağlıdır.
3. **Profil seç** düğmesine basın, onayı okuyun ve 1–4 farklı sunucuya ait `.conf` dosyalarını seçin. Başka birinin dosyasını kullanmayın. Özel anahtarı içeren bu dosyayı paylaşmayın.
4. Uygulamayı tamamen kapatıp tekrar açın. Tarayıcı kullanıyorsanız [ifconfig.co](https://ifconfig.co/) üzerinde görünen ülkeyi kontrol edin. Profili değiştirmek veya kaldırmak için **Normal → Kaydet** seçin.

![Brave için Hızlı mod ve profil seçimi](hizli.png)

**Neler değişir?** Windows x64’te WinDivert genel internet TCP ve UDP trafiğini süzer. Seçili uygulamanın tanınan bağlantıları WireGuard üzerinden gider. Sunucu yanıt vermezse bu paketler doğrudan gönderilmez. Hizmet ve sürücü çalışmalıdır. Uygulama açılmadan önce otomatik yönlendirmenin çalıştığını kontrol edin. Sunucuların ilk doğrulama süreleri karşılaştırılır. Paneldeki milisaniye değeri bu ilk bağlantıya aittir. Oyun içi gecikme ve indirme hızı farklı olabilir. Doğrulama yenilenmezse uygulamanın tanınan trafiği durur ve sunucular yeniden denenir. Yeniden bağlanma sırasında bazı oturumları tekrar açmanız gerekebilir.

**Sınırlar** — Sistem DNS’i, yerel ağlar, diğer EXE’ler, parçalanmış paketler, bazı IPv6 başlıkları ve sahibi belirlenemeyen bağlantılar kapsam dışıdır. Hizmet kapalıyken IP adresiniz görünür. Sağlayıcı gerçek IP adresinizi bilir. Hız, gecikme ve anonimlik garanti edilmez.

Tek sunuculu, sayısal IPv4 uç noktalı ve `AllowedIPs = 0.0.0.0/0` içeren profiller desteklenir. IPv6 için ayrıca IPv6 tünel adresi ve `::/0` gerekir. Yoksa tanınan genel IPv6 bağlantıları engellenir. Windows DNS ayarları, ağ geçidi ve bağdaştırıcılar değişmez. Profildeki DNS ve komutlar uygulanmaz. Aynı anda sekiz ayrı profil kullanılabilir. Windows yerel kopyayı şifreler. Otomatik yönlendirmeyi kapatmak içe aktarılan kopyaları siler.

### Ülke seçimi (beta)

1. **Bağlantı** ekranında uygulamanın yanındaki **Mod ve ülke** düğmesine basın. Gerekirse **Otomatik yönlendirmeyi aç** düğmesini kullanın.
2. **Gizli** modunu seçin. Listeden Otomatik, Hollanda, Almanya, Fransa, Birleşik Krallık, ABD veya İsviçre’yi seçin. **Kaydet**’e basın ve izin metnini okuyun.
3. Onaylarsanız ilk kullanımda Tor Project’in yaklaşık 24 MB’lık paketi indirilir. Uygulamayı tamamen kapatıp kendi simgesinden açın. İlk bağlantı zaman alabilir.
4. Kapatmak için **Normal** seçeneğini kaydedip uygulamayı yeniden açın. **Her açılışta yönlendir** anahtarını kapatırsanız tüm ülke seçimleri kaldırılır.

![Tek uygulama ekranında Brave için Hollanda seçimi](ulke.png)

Sonucu görmek için seçtiğiniz tarayıcıda [ifconfig.co](https://ifconfig.co/) adresini açın. 2.2.0 testinde Brave’in ülkesi Hollanda olarak göründü. Doğrudan bağlantının IP adresi farklıydı.

Uygulama seçtiğiniz ülkeyi gösterir. Siteler farklı bir konum veya ülke yerine Tor kodu (`T1`) gösterebilir.

**Diğer internet bağlantılarını engelle** açıkken WinDivert, seçili EXE’nin tanınan genel UDP ve 443 dışındaki TCP bağlantılarını engeller. Oyun ve sesli sohbet etkilenebilir. Sürücü ve hizmet çalışmazsa koruma durur. Sistem DNS’i, yerel ağ, mevcut oturumlar, parçalanmış paketler, bazı IPv6 başlıkları ve tanınmayan işlemler kapsam dışıdır. Bu seçenek eski profillerde kapalı kalır.

Ücretsiz Tor ağına hesap açmadan bağlanılır. Belirli bir ülke için kullanılabilir çıkış bulunmayabilir. Bazı siteler Tor bağlantılarını engeller. Operatörünüz Tor kullanımını görebilir. Yakalanan bağlantı Tor’a ulaşamazsa istek kesilir. Diğer EXE’ler, kapsama girmeyen adresler, DNS, UDP, WebRTC, oyun ve ses trafiği gerçek IP adresinizi gösterebilir. Özellik anonimlik sağlamaz.

### Bağlantıları karşılaştırma

**Bağlantı kontrolü → Bağlantıları karşılaştır** düğmesi seçili siteleri aynı HTTPS isteğiyle iki yoldan dener. Doğrudan istekte şifreli DNS’ten alınan sunucu IP’si kullanılır. Bu sırada siteler normal çıkış adresinizi görür. Mevcut ağ ve VPN ayarlarınız korunur. Sonuçlar site kurallarını gösterir. Bir uygulamanın Tor çıkışını ölçmez.

**Teknik ayrıntılar** bölümünde her hedefin sürelerini görebilirsiniz. Normal sitelerde HTTP 403 veya 404 sunucuya erişildiğini gösterir. Discord güncelleme listeleri için HTTP 200, sürüm bilgisi ve bir HTTPS indirme adresi gerekir. Discord güncellemesi indirilmez.

![JosqueDPI ve doğrudan bağlantı sonuçlarının örneği](karsilastirma.png)

### Otomatik modun kapsamı

- Windows x64 üzerinde [WinDivert 2.2.2-A](https://github.com/basil00/WinDivert/releases/tag/v2.2.2) resmi sürüm arşivi GitHub’dan indirilir. Arşivin ve dosyaların SHA-256 özetleri doğrulanır. Sürücü ile imzasız yardımcı DLL yönetici korumalı ProgramData klasörüne yazılır. [Lisans ve kaynak kodu](https://github.com/basil00/WinDivert/tree/v2.2.2).
- JosqueDPIApps hizmeti SYSTEM olarak paketlerin yönünü belirler. JosqueDPIWeb hizmeti Yerel Hizmet hesabında HTTPS bağlantılarını işler. İki hizmet de panel kapalıyken çalışabilir. Yardımcılar yalnızca liste doluyken çalışır.
- Bilgisayarda tek Windows hesabının listesi etkin olabilir. Kural, o kullanıcı ile EXE’nin tam dosya yolunu eşleştirir. Aynı isimli başka bir EXE, farklı bir alt işlem veya güncellemede taşınan program için ayrı kayıt gerekebilir. Önceki bağlantıları kapatıp yeniden açın.
- Sürücü sistem çapında 443 trafiğini süzer. Yeni genel internet bağlantılarında TCP 443 ve okunabilir sunucu adı taşıyan HTTPS hedeflenir. Seçili uygulamalarda QUIC v1/v2 başlangıç paketleri engellenerek TCP’ye dönüş denenir. ECH, farklı portlar, engelli DNS, VPN, sabit IP, özel protokoller ve süreç kimliğinin bulunamaması erişimi etkileyebilir. Başka bir WinDivert kurulumu ile çakışırsa mevcut sürücü değiştirilmez.
- **Her açılışta yönlendir** anahtarını kapatmak otomatik kuralları ve yardımcı hizmetleri kaldırır. Paylaşılan sürücü kullanımdayken dosyalar yeniden başlatmaya kadar kalabilir. **Durdur** yalnızca site kurallarını yönetir.

## Günlük kullanım

- **X** paneli bildirim alanına küçültür. Saat yanındaki JosqueDPI simgesine tıklayın veya Başlat menüsünden tekrar açın.
- **Panelden çık** için simgeye sağ tıklayın. Hizmet çalışmayı sürdürür.
- **Durdur** genel yönlendirmeyi ve hizmetin otomatik başlatılmasını kapatır. **Başlat** ikisini yeniden açar.
- **Ayarlar → English** ile dili değiştirin. **Settings → Türkçe** ile geri dönebilirsiniz.
- **Ayarlar → Gelişmiş seçenekler** içinde bağlantı yöntemini **Otomatik** bırakabilirsiniz. Motor kullanılabilir bir ağ kimliği bulursa en fazla 12 ağ için başarılı yöntemi yerel olarak hatırlar.

## Sorun giderme

**Simge gelmiyorsa** Ayarlar’da **Oturum açınca JosqueDPI simgesini saatin yanında göster** seçeneğini kontrol edin. Windows’ta **Görev Yöneticisi → Başlangıç uygulamaları** altında JosqueDPI devre dışıysa etkinleştirin. Saatin yanındaki **∧** menüsüne de bakın. Panel tercihi mevcut Windows hesabınız içindir. Site hizmeti ayrı çalışır.

**Discord “Update failed” diyorsa** 4.0’da bağlantı yöntemini Otomatik yapıp Discord’u tamamen kapatıp açın. Eski sürümlerde bağlantı testi başarılı görünse bile güncelleme kopabiliyordu. 4.0, App ve Phoenix listelerini hem TLS 1.2 hem Windows’un varsayılan protokolüyle sınar. Sorun sürüyorsa yalnız Discord etkin olduğunda **Ayarlar → Gelişmiş seçenekler → Bağlantı yöntemi → multi** seçeneğini deneyin. Bu ayar tüm site kurallarını etkiler.

**Kur’a bastıktan sonra “Nesne başvurusu bir nesnenin örneğine ayarlanmadı” çıkıyorsa** [güncel kurucuyu yeniden indirin](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe). 2.0.0 ve 2.0.1’de ilk kurulum sırasında Windows’un boş DNS yanıtı bu hatayı oluşturabiliyordu. Eski panelde güncelleme açılamıyorsa panelden çıkıp yeni kurucuyu çalıştırın. Önceki ayarları silmeniz gerekmez.

1. **Bağlantıyı kontrol et**’e basın. **Teknik ayrıntılar** altında her adresin sonucunu görebilirsiniz. 403 ve 404, HTTPS bağlantısı başarılı olsa da istenen sayfanın sunulmadığı anlamına gelebilir.
2. Bir DNS çakışması bildirilirse çakışan profili kapatın. Kurumsal ağ kurallarını değiştirmeden önce ağ yöneticinize danışın. JosqueDPI diğer VPN hizmetlerini kapatmaz.
3. Ekranda **Onar ve tekrar dene** görünüyorsa seçin. İsterseniz **Ayarlar → Yönlendirmeyi onar**’ı kullanın. Onarım yalnızca JosqueDPI hizmetine ve kendi kurallarına uygulanır. Yönlendirilen bağlantılar kısa süre kesilebilir.
4. Sorun sürerse **Durdur** ile genel yönlendirmeyi kapatın. **Raporu kaydet**’i kullanırsanız dosyayı paylaşmadan önce alan adlarını kontrol edin.

![Discord ve Roblox etkin bir bilgisayarda doğrulanan yedi HTTPS hedefi](test.png)

## Güncelleme ve geri dönüş

**Ayarlar → Güncellemeleri kontrol et** ile yeni sürümü arayın. İsterseniz **Yeni sürümleri otomatik kontrol et ve indir**’i açın. Bu seçenek varsayılan olarak kapalıdır. Panel açıkken veya bildirim alanındayken açılışta ve saatte bir GitHub kontrol edilir. Hata olursa 2, 10 ve ardından 30 dakikalık aralıklarla tekrar denenir. Doğrulanmış kurucu yerel Updates klasöründe saklanır. Windows bildirimleri kapalıysa **Ayarlar**’a bakın. **Panelden çık** kontrolleri durdurur. İndirilen dosyanın imzası ve özeti kontrol edilir. Kurulum ayrıca onayınızı ister.

1.x sürümünden geçiyorsanız simgeye sağ tıklayıp **Panelden çık**’ı seçin. JosqueDPI ile başlattığınız programları kapatın. [Kurucuyu indirin](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe), koşulları okuyup kabul ediyorsanız **Güncelle**’ye basın. Mevcut profiller korunur. Ana sürüm değiştiğinde hizmet yenilenir ve bağlantılar kısa süre kesilebilir. 4.0 öncesine dönmek için duraklatılmış, Hızlı, ek korumalı veya Otomatik ülke seçili uygulamaları önce Normal moda alın. Hızlı moddan çıkmak JosqueDPI’daki profil kopyasını siler.

Yedek varsa **Ayarlar → Önceki sürüme dön** seçeneğinde sürüm numarasını görürsünüz. Geri dönüşten önce JosqueDPI ile başlattığınız programları kapatın. Dosyalar doğrulanır, güncel profiller korunur. İşlem sırasında yönlendirilen bağlantılar kesilebilir. Kurulum veya ayar değişikliği başarısız olursa JosqueDPI önceki durumu geri yüklemeyi dener. Geri alma tamamlanamazsa ekrandaki yedek yolunu ve hata mesajını saklayın.

## Kaldırma

**Ayarlar → Kaldır**’ı seçin. Windows’un **Yüklü uygulamalar** listesini kullanacaksanız önce bildirim alanındaki **Panelden çık**’ı seçin. Hizmet, kurulum dosyaları, JosqueDPI’nin DNS kuralı ve doğrulanmış `hosts` bölümü kaldırılır. Yedekler, günlükler, kişisel tercihler ve elle kaydettiğiniz raporlar kalabilir.

## Windows’ta neler değişir?

- Kurulum yolu normalde `C:\Program Files\JosqueDPI` olur. Ana hizmet sınırlı `NT AUTHORITY\LocalService` hesabında çalışır. WinDivert yalnızca ayrı onayla kurulur. Güvenilir kök sertifika eklenmez.
- Seçili adresler Windows DNS ilkesi (NRPT) üzerinden `127.53.53.53` adresine yönlendirilir. Hizmet bu adreste UDP 53 ve TCP 443 kullanır. Şifreli DNS istekleri Cloudflare, Google veya AdGuard’a iletilebilir. Bağdaştırıcı DNS ayarları, genel proxy ve güvenlik duvarı değiştirilmez.
- `hosts` uyumluluğu ayrıca açılırsa önce yedek alınır. Yalnızca JosqueDPI’nin işaretli bölümü yönetilir. Başka bir kayıtla çakışma veya daha önce eklenen bölümde bir değişiklik saptanırsa işlem durur.
- Sistem ayarları, yerel ağ kimliklerinin özetleri, günlükler ve yönetici yedekleri `%ProgramData%\JosqueDPI` altındadır. Kişisel tercihler ve uygulama listesi `%LOCALAPPDATA%\JosqueDPI` altında saklanır. Raporlar otomatik gönderilmez.

JosqueDPI seçili HTTPS trafiği için tasarlanmıştır. HTTPS içeriğini çözmez, oyun veya ses için UDP tüneli oluşturmaz. DNS kuralları aynı adreslerde 443 dışındaki bağlantıları etkileyebilir. Uygulamanın kendi DNS’i, şifreli sunucu adı (ECH), ağ politikaları veya farklı protokoller erişimi sınırlayabilir.

[Derleme ve testler](testler.md) · [Kaynak alınan EMYDPI sürümü](https://github.com/yigitislamoglu/EMYDPI/commit/85c8dd990fb6c518473856e6caf8ec7a06c1cac7) · [MIT lisansı](../LICENSE)
