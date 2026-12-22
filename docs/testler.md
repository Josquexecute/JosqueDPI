# JosqueDPI 4.0 doğrulama ve uyumluluk

[İndirme sayfası](../README.md) · [Kullanım kılavuzu](kullanim.md) · [English](english.md)

## İndirilen dosyayı kontrol etme

4.0.2 kurucusunun adı `JosqueDPI-Setup.exe`. Dosyanın SHA-256 özeti aşağıdadır.

```text
4645E8A9AED2047CFAF473CD875B6C5AAECE5948F6BDB82C6D5ED155437533AA
```

İndirdiğiniz klasörde PowerShell’i açıp şu komutu çalıştırabilirsiniz.

```powershell
(Get-FileHash -Algorithm SHA256 -LiteralPath .\JosqueDPI-Setup.exe).Hash
```

Sonuç eşleşmiyorsa dosyayı açmayın. Dosya ve bu sayfa aynı depodan gelir. Eşleşme, yayıncının kimliğinin bağımsız olarak doğrulandığı anlamına gelmez.

Windows Authenticode imzası projeye ait, kendinden imzalı bir sertifika kullanır. Denememizde Windows `Bilinmeyen Yayımcı` uyarısı gösterdi (`CERT_E_UNTRUSTEDROOT`). Kurucu kök sertifika yüklemez. Projenin [açık sertifikasının](../windows/publisher.cer) SHA-256 özeti aşağıdadır.

```text
CEF9E8A19AED59E3310E504FDE0B78DD7DCCE978B19537E1935A1BAB8AC10D12
```

Paneldeki güncelleyici `main/windows/current.p7m` dosyasının CMS imzasını uygulamada gömülü sertifikayla kontrol eder. Sadece daha yeni bir sürüm varsa aynı dizindeki kurucuyu indirir. Boyut, SHA-256 ve sürüm uyuşmazsa çalıştırmaz. Güncelleme kontrolü veya indirme başarısız olursa mevcut kurulum çalışmaya devam eder.

## 4.0.2 performans ve uyumluluk

**Yerel aktarım** — Aynı Windows 11 x64 bilgisayarda 4.0.1 ve 4.0.2 aktarım kodlarıyla üçer koşu yapıldı. Test sürecinde 80 yerel bağlantı açıldı. Bir bağlantı üzerinden iki yönde toplam 64 MiB aktarıldı. Diğer bağlantılar açık kaldı. İki yönün bağımsız kapanması ve yanıtların doğru uygulamaya ulaşması denetlendi.

| Ortanca değer | 4.0.1 | 4.0.2 |
| --- | ---: | ---: |
| Açık bağlantılarda işlem özel belleği | 69,0 MiB | 18,1 MiB |
| Fiziksel bellekteki çalışma kümesi | 45,3 MiB | 34,0 MiB |
| İş parçacığı sayısı | 169 | 16 |
| Aktarım sırasında CPU süresi | 62,5 ms | 46,9 ms |

Ölçümler test sürecine aittir. CPU süreleri koşular arasında değişti. Tüm bilgisayar için sabit bir kazanç beklenmemelidir. `tests\Lab.ps1` çıktısındaki `LOAD` satırları aynı testi gösterir.

**Uzak WireGuard testi** — [Resmî demo sunucusuna](https://www.wireguard.com/quickstart/#demo-server) üç geçici oturumla bağlanıldı. WireGuard doğrulaması 155, 155 ve 163 ms sürdü. Paketlenmiş JosqueTunnel.exe ile bellekte çalışan bir TCP/IP test istemcisi kullanıldı. Windows rotaları değiştirilmedi. Demo sunucusu deney amaçlıdır. Kişisel trafik gönderilmedi.

Son oturumda aynı Cloudflare hız testi hedefine her yol için üç kez 1 MiB indirme ve 512 KiB yükleme yapıldı. İlk HTTPS isteğinden sonraki üç küçük isteğin süresi de ölçüldü.

| Ortanca değer | Doğrudan | Demo tüneli |
| --- | ---: | ---: |
| İndirme | 123,03 Mbps | 23,99 Mbps |
| Yükleme | 33,65 Mbps | 4,62 Mbps |
| Küçük HTTPS isteği | 46,2 ms | 203,8 ms |

Bu kısa ölçümler oyun pingini veya hattın maksimum kapasitesini göstermez. Canlı WinDivert ile uçtan uca uygulama yönlendirmesi ve diğer sağlayıcılar bu testin dışındadır.

**Oyunlar** — Kurulu WinDivert sürücüsünün dosya özeti ve Microsoft çekirdek imzası doğrulandı. Easy Anti-Cheat, BattlEye, Vanguard, FACEIT ve EA hizmetlerinin bilinen bazı EXE adlarının seçim dışında kaldığı sınandı. Bu kontrol tüm oyunlarla uyumluluğu garanti etmez. Oyunla eş zamanlı sürücü denemesi yapılmadı.

## 21–22 Aralık 2026 tarihli yerel sonuçlar

| Kapsam | Gözlenen sonuç |
| --- | --- |
| 4.0.0 · Discord | Bağımsız motorda App ve Phoenix listeleri TLS 1.2 ve sistem varsayılanıyla doğrulandı. |
| 4.0.0 · Panel | Türkçe ve İngilizce ilk bağlantı, izin iptali, tek uygulama seçimi, ek koruma, duraklatma ve devam sınandı. Saat yanında gizli başlangıç ve geri açma denetlendi. |
| 4.0.0 · Hızlı mod | Yalnızca yerel testte ilk aday sessiz kaldığında ikinci sunucu doğrulandı. Gerçek şifreli istek ve yanıt paketlenmiş yardımcıyla geçti. Ticari sağlayıcı, hız testi ve canlı sürücü üzerinden Hızlı mod denenmedi. |
| 4.0.0 · Bakım | 147 yalıtılmış kontrol. Otomatik güncellemenin tekrar deneme, sıfırlama ve iptal adımları sınandı. Doğrulanmış kurucu yeniden kullanıldı. İçeriği değiştirilmiş kopya yenilendi. |
| 3.0.0 · Hızlı mod | Geçici anahtarlar ve yalnızca geri döngü adresiyle iki WireGuard ucu arasında şifreli istek ve yanıt doğrulandı. C# ile paketlenen Go bileşeni arasındaki aktarım da sınandı. |
| 3.0.0 · Kapsam | WinDivert filtre ifadesi derlendi. Yapay paketlerle uygulama ayrımı, TCP, UDP, yabancı yanıtlar ve IPv6 desteği olmayan profil denetlendi. Canlı VPN hesabı, gerçek uygulama trafiği üzerinden Hızlı mod, ping ve hız ölçümü yapılmadı. |
| 3.0.0 · Panel | Türkçe ve İngilizce mod seçimi, izni reddetme, mevcut Tor seçimini koruma ve Normal moda dönüş sınandı. |
| 2.2.0 · Discord | Bağımsız motorda App ve Phoenix güncelleme listelerindeki sürüm ve HTTPS adresleri doğrulandı. Eksik alanlar, hata sayfası ve yanlış durum kodu reddedildi. |
| 2.2.0 · Karşılaştırma | Discord ve Roblox birlikte açıkken dokuz hedef için doğrudan ve yönlendirilmiş sonuçlar ayrı ayrı üretildi. Yönlendirilmiş testlerin dokuzu da geçti. Sonuçlar operatöre ve zamana göre değişebilir. |
| 2.2.0 · Ülke seçimi | Türkçe ve İngilizce arayüzde onay, iptal, uygulama seçimi, hata sonrasında önceki ayar ve kapatma sınandı. Yerel testte HTTPS isteği ve yanıtı seçili çıkışa aktarıldı. |
| 2.2.0 · Canlı Hollanda çıkışı | 22 Aralık’ta ayrı bir Brave profili ve yönlendirme dışındaki Node.js aynı anda `https://ifconfig.co/json` adresine bağlandı. İki istek de HTTP 200 döndürdü. Dış IP adresleri farklıydı. Brave için hem site hem de Tor’un GeoIP veritabanı Hollanda (`NL`) gösterdi. |
| 2.2.0 · Güncelleme | Kurulu 2.2.0 site hizmetiyle dokuz bağlantı testi geçti. NetBird bağlantısı korundu. Windows DNS kuralları, bağdaştırıcı DNS ayarları, hosts ve sistem proxy ayarları değişmedi. |
| 2.1.0 · Normal açılış | Windows 11 x64 üzerinde Brave iki kez geçici bir profille doğrudan açıldı. Proxy parametresi kullanılmadı. Her açılışta yerel HTTPS hizmeti üzerinden `https://example.com/` yanıtı, HTTP 200, başlık ve sayfa içeriği doğrulandı. |
| 2.1.0 · Uygulama seçimi | Aynı adrese bağlanan iki ayrı test EXE’sinden sadece seçilenin bağlantısı yönlendirildi. Sekiz isteğin tamamı başarılı oldu. Geri döngüde IPv4 ve IPv6 sınandı. |
| 2.1.0 · WinDivert | Türkçe ve İngilizce panellerde onaylama, reddetme, ekleme, kaldırma ve hata sonrası geri dönüş sınandı. Ayrı test hizmetlerinde listeyi kesintisiz yenileme, boş listeyle durma, yeniden açma ve kaldırma geçti. |
| 2.1.0 · Güncelleme | Panelden **Başlat** ile açılan uygulama, sürüm güncellemesini engellemez. Kaldırma ve geri alma öncesinde uygulamayı kapatın. |
| 2.0.3 kayıtlı uygulamalar | Türkçe ve İngilizce panelde adres girmeden kaydetme, yeniden açılışta listeyi yükleme, yinelenen kaydı önleme ve başlatma ayarını koruma geçti. Yönet ve açık tarayıcı uyarısı sınandı. Bilgisayar genelindeki adres kuralları ayrı kaldı. |
| 2.0.3 Brave | Sınırlı yetkili ayrı bir Brave profiliyle yerel proxy üzerinden `https://example.com/` açıldı. CONNECT, HTTP 200, sayfa başlığı ve içeriği doğrulandı. Bu test normal kısayoldan açılışı, UDP’yi ve her internet sağlayıcısını kapsamaz. |
| 2.0.1 kurucusu | Kurulum dilini değiştirdikten sonra koşullara yeniden onay gerekiyor. İptal edildiğinde kurulu panelin dil tercihi korunuyor. Türkçe ve İngilizce ekranlarla doğrulandı. |
| 2.0.2 ilk kurulum | 2.0.0 sürümündeki boş Windows DNS yanıtı hatası yeniden üretildi. Düzeltmeyle eşleşmeyen sorgu boş liste döndürdü. Geçici hizmet, ayrı program klasörü, test `hosts` dosyası ve yalnızca `.invalid` alan adıyla gerçek Windows kurulumu denendi. **Kur** düğmesiyle hem varsayılan hem `hosts` seçili akış geçti. Kural ekleme, çözümleme, onarım ve kaldırma doğrulandı. |
| Windows 11, 2.0.0 → 2.0.2 | Düzeltilmiş güncelleyiciyle yapılan yerel denemede kurucu Windows internet işaretiyle kaydedildi ve açıldı. Kurulu 2.0.2 dosyası imzalı kurucuyla eşleşti. Panel, geri dönüş yedeği ve 8/8 bağlantı kontrolü doğrulandı. |
| Çekirdek | 32 ve 64 bit derlemelerin her birinde 182 kontrol ve 250 bozuk veri örneği geçti. Geçici ve kalıcı dosya kilitleri denendi. |
| Windows 11, 1.1.0 → 2.0.0 | İmzalı kurucu onay kutusu boşken güncellemeyi engelledi. Onaydan sonra kurulu EXE dağıtım dosyasıyla birebir eşleşti. Önceki sürümün yedi dosyası yedeklendi ve özetleri doğrulandı. |
| Ayarlar | Discord ve Roblox seçimleri, kayıtlı uygulamalar, `hosts`, bağdaştırıcı DNS ayarları, DNS kuralları, sistem proxy ayarı ve otomatik başlangıç korundu. Etkin VPN ve JosqueDPI hizmeti aynı işlemlerde çalışmaya devam etti. |
| Yeni motor | Ayrı bir geri döngü adresinde doğrudan UDP DNS yanıtı ve dört Discord ile üç Roblox adresinde HTTPS doğrulandı. Test motoru kapanınca bağlantı noktaları serbest kaldı. |
| Kurulu sistem | Yedi seçili HTTPS hedefi ve kapsam dışında bırakılan bir adres geçti. Discord API ve WebSocket HELLO, Roblox Windows istemci sürümü ve herkese açık oyun bilgisi alındı. Etkin bağlantılar nedeniyle bu ölçüm sırasında önceki hizmet işlemi korundu. |
| Gerçek panel | Bağlantı kontrolü 7/7. X paneli gizledi. İkinci açılış aynı pencereyi geri getirdi. Kayıtlı uygulama araması, Türkçe ve İngilizce geçişi ve önceki sürüm seçeneği doğrulandı. |
| Tek uygulama | Sınırlı yetkili test uygulaması ve alt işlemi bağlandı. İlgisiz işlem reddedildi. Çıkıştan sonra port kapandı. |
| Arayüz testleri | Yeni kurulumda yalnızca Discord, önceki seçimleri koruma, profil ekleme ve çıkarma, hazır web adreslerini gözden geçirme, EXE ve kısayol bırakma, taslak koruma, izinli ve elle adres girişi geçti. |
| Bakım ve geri alma | 111 kontrol geçti. Geçici klasörlerde gerçek dosya ve izin işlemleri kullanıldı. Bu test grubunda Windows hizmeti, kurallar ve kayıt defteri davranışı taklit edildi. Hata, ikinci bir kurtarma hatası, bozuk yedek, çakışma ve sürüm dönüşü senaryoları sınandı. |
| Güncelleme güvenliği | İmza, yayıncı, boyut ve özet kontrolleri geçti. Değiştirilmiş paket, değişmiş imza, geçersiz sürüm bilgisi ve eksik dosya reddedildi. |
| Panelin boşta kullanımı | Dil değişimi, arama ve ağ testinden sonra bildirim alanında 15 saniyelik örnekte çalışma kümesi 139,53 MiB, özel bellek 103,81 MiB, işlemci ortalaması %0,013 ve ölçülen GPU süresi 0 ms idi. Bu ölçüm yalnızca panel içindir. |

Bu sonuçlar tek bir bilgisayara ve test sırasındaki ağa aittir. Temiz Windows kurulumu, farklı operatörler, her VPN, her cihaz, gerçek kullanıcı hesabıyla giriş, sesli kanal ve oyun oturumu doğrulanmadı. TLS testinde 403 ve 404 yanıtları sunucuya ulaşıldığını gösterir. Uygulama içindeki her özelliğin çalıştığını kanıtlamaz.

### İsteğe bağlı Tor bileşeni

[Tor Expert Bundle 16.0.4](https://dist.torproject.org/torbrowser/16.0.4/) Windows x64 paketinin Tor Browser Developers imzası doğrulandı. Kurulum sırasında arşiv, tor.exe, geoip ve geoip6 için [sabit SHA-256 özetleri](../Administration/TorBundle.cs) kontrol edilir. Değiştirilmiş arşiv reddedildi. Yeni bir paket kullanmadan önce [imzayı doğrulayın](https://support.torproject.org/tbb/how-to-verify-signature/).

Altı ülke ayarı Tor’un çevrimdışı yapılandırma kontrolünden geçti. Canlı çıkış yalnızca Hollanda için sınandı. Cloudflare ve country.is ülke yerine Tor kodu (`T1`) döndürdü. İki konum hizmeti ise Brave isteğine HTTP 403 ve 429 yanıtı verdi. Sonuçlar siteye ve çıkış noktasına göre değişebilir.

### Bilinen uyumluluk sorunu

Windows 11 x64’te Easy Anti-Cheat kullanan bir oyun açıkken Windows, WinDivert ağ filtresinin açılışını `0x8032000A` (FWP_E_IN_USE) ile reddetti. Panel zaman aşımı bildirdi. Otomatik mod kapalı kaldı ve mevcut site ayarları korundu.

Oyun kapatıldıktan sonra aynı bilgisayarda otomatik mod etkinleştirildi. Brave ayrı bir test profiliyle iki kez doğrudan açıldı. Her iki denemede de yerel HTTPS hizmeti üzerinden bağlantı ve HTTP 200 yanıtı doğrulandı. NetBird bağlantısı çalışmaya devam etti. Hatanın kesin nedeni ve oyunla eş zamanlı kullanım henüz doğrulanmadı.

### Otomatik yönlendirme testi

`tests\Automatic.ps1 -EnableDriver` yönetici izniyle gerçek WinDivert sürücüsünü çalıştırır. Yalnızca sürücü dosyalarının doğrulanıp hazırlandığı, WinDivert veya JosqueDPIApps hizmetinin kurulu olmadığı x64 test bilgisayarında kullanın. Kullanımda olan bir hizmet algılanırsa test durur.

## Başka bir bilgisayarda veya hatta deneme

1. İlk kurulumda yalnızca Discord göründüğünü ve `hosts` seçeneğinin kapalı olduğunu kontrol edin.
2. **Bağlantıyı kontrol et**’i çalıştırın. Kullanıyorsanız VPN ve yerel ağ bağlantılarınızı ayrıca kontrol edin.
3. Kullanmak istediğiniz programı kapatıp tekrar açın. Mesaj, ses veya oyun bağlantısını uygulamanın içinde ayrıca deneyin.
4. Farklı bir ağa geçtiğinizde denemeyi tekrarlayın. **Teknik ayrıntılar → Raporu kaydet** ile sonuçları yerel olarak saklayabilirsiniz.

## Senaryo testleri

Kaynak dizininde yönetici yetkili Windows PowerShell 5.1 ve aşağıdaki derleme araçlarını kullanın.

```powershell
.\tests\Lab.ps1
```

`-Network` eklerseniz ayrı bir yerel motordan Discord ve Roblox sunucularına da istek gönderilir. Go bağımlılıklarının ilk derlemede indirilmesi gerekebilir. Testler sanal makine kurmaz. WinDivert hizmetini, Windows ağ ayarlarını ve kayıtlı uygulama profillerini değiştirmez. Geçici dizin çalışmanın sonunda temizlenir. Son çalışmanın özeti `.local\lab-result.json` dosyasındadır. İmzalı dağıtım kontrolü `windows` klasöründeki paketi sınar. Motor ve panel kontrolleri çalışma dizinindeki kaynakla yapılır.

| Senaryo | Kapsam |
| --- | --- |
| İki uygulama | 1.024 mod, duraklatma ve koruma birleşimi. Aynı dosya adıyla farklı yollar, izin değişikliği ve 256 kayıt sınırı |
| Discord | 352 yöntem ve yanıt birleşimi. İlk çalışan yöntemde durma ve tekrarların önlenmesi |
| Sürücü öncesi paket işleme | 840 IPv4, IPv6, TCP, UDP ve hedef birleşimi. Yerel ağ istisnaları, tünel kesilmesi ve dönüş trafiği |
| Portun yeniden kullanımı | 22 mod ve yeniden iletim adımı. 4.0.0’da kapanış paketi gelmediğinde Normal’den Hollanda’ya geçişte önceki yönlendirme kalabiliyordu. 4.0.1’de IPv4 ve IPv6 sınandı. Bağdaştırıcı değişimi de denendi |
| Eşzamanlı trafik | 4.096 HTTPS akışı arasına ses, uzak masaüstü ve SSH paketleri yerleştirilerek kural ayrımı sınandı |
| Tor ve WireGuard | 51 tam veya yarım SOCKS yanıtı, bekleyen profil yüklemesi ve yerel WireGuard eşleri |
| Güncelleme | İşleme özel yerel proxy ile HTTP 503, yinelenen istek, iptal ve tekrar deneme. İmzalı ve bozuk dosya kontrolleri |

Bu sayılar program içindeki deneme durumlarını gösterir. Gerçek Discord ses oturumu, RustDesk oturumu, farklı operatör ağları, fiziksel bağdaştırıcılar ve oyunların koruma yazılımları ayrıca değerlendirilmelidir.

## Geliştirici denetimleri

Kaynak derlemesi için Windows PowerShell 5.1, Windows’un .NET Framework derleyicisi, WPF ve [Go](https://go.dev/dl/) x64 gerekir. Testlerde Go 1.27.5 kullanıldı. Go paketlerinin sürümleri `Fast/go.mod` ve özetleri `Fast/go.sum` içindedir. Hazır kurucu Go kurulumu gerektirmez. Komutları kaynak klasöründe ayrı işlemler olarak çalıştırın.

```powershell
powershell.exe -NoProfile -File .\Build.ps1
powershell.exe -NoProfile -STA -File .\tests\Run.ps1
powershell.exe -NoProfile -STA -File .\tests\Panel.ps1
powershell.exe -NoProfile -STA -File .\tests\Experience.ps1
powershell.exe -NoProfile -STA -File .\tests\Experience.ps1 -English
powershell.exe -NoProfile -STA -File .\tests\Tray.ps1
powershell.exe -NoProfile -File .\tests\Updates.ps1
```

Yönetici oturumunda `.\Build.ps1 -MaintenanceTests` geçici dizinlerde bakım ve geri alma testlerini çalıştırır. `.\Build.ps1` kaynak derlemesini `bin` altına yazar. Bu derleme dağıtım imzası taşımaz.

İnternet gerektiren kontroller ayrı çalışır.

```powershell
powershell.exe -NoProfile -File .\tests\Isolated.ps1
powershell.exe -NoProfile -File .\tests\Resolvers.ps1
powershell.exe -NoProfile -STA -File .\tests\Panel.ps1 -CheckSuggestions
powershell.exe -NoProfile -File .\tests\Compatibility.ps1
powershell.exe -NoProfile -File .\tests\Updates.ps1 -Live
```

`Isolated.ps1` motoru ayrı bir test adresiyle derler ve Windows ayarlarına dokunmadan denetler. `Compatibility.ps1` hizmet çalışıyorsa mevcut yönlendirmeyi sınar. Çalışmıyorsa doğrudan bağlantıyı ve geçici motoru ayrı ayrı ölçer. `-CheckSuggestions` seçeneği Windows erişimi sınırladığında canlı adres önerisini atladığını bildirir.

Aşağıdakiler etkin bir kurulum içindir. Son denetimde yalnızca hazır profiller açık olmalıdır.

```powershell
powershell.exe -NoProfile -File .\tests\App.ps1
powershell.exe -NoProfile -File .\tests\Services.ps1
powershell.exe -NoProfile -STA -File .\tests\Experience.ps1 -Installed -CheckNetwork
```

## Dağıtım

`Package.ps1` için Windows SDK SignTool ve `windows/publisher.cer` ile eşleşen kod imzalama anahtarı gerekir. Özel anahtar depoya girmez. Betik kurucuyu imzalar ve güncelleme bilgisini üretir. `tests/Updates.ps1` dağıtım dosyalarına karşı çalıştırılır. Kullanıcıların indirdiği dosya `main` dalındaki [windows/JosqueDPI-Setup.exe](../windows/JosqueDPI-Setup.exe) dosyasıdır.
