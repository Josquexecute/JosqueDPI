# Doğrulama ve uyumluluk

## Panelin kaynak kullanımı

1.1.0 sürümünde panel, WPF arayüzünü doğrudan C# ile çalıştırır. İkinci açılışta Windows bir sinyal gönderir. Panel bu sinyali beklerken düzenli sorgu yapmaz. Arama göstergesi yalnızca ekranda adres aranırken hareket eder. Sekme ve anahtar geçişleri Windows’un animasyon tercihine uyar.

Aynı bilgisayarda iki sürümü ayrı test pencerelerinde açtık. Brave için adres aradıktan sonra bağlantı ekranına döndük ve her durumda 7 saniye ölçüm yaptık.

| Panel | RAM, açık | RAM, bildirim alanında | CPU, bildirim alanında | GPU süresi, bildirim alanında |
| --- | ---: | ---: | ---: | ---: |
| 1.0.0 | 266,31 MiB | 266,27 MiB | %1,02 | 26,07 ms |
| 1.1.0 | 121,61 MiB | 121,64 MiB | %0,00 | 0 ms |

Bu denemede açık panelin çalışma kümesi yaklaşık %54 küçüldü. Kurulu 1.1.0 panelinde ayrı bir 10 saniyelik ölçümde, bildirim alanında 124,55 MiB ve ortalama %0,02 CPU gördük. CPU yüzdesi sekiz mantıksal işlemcinin toplamına göre hesaplandı. GPU süresi Windows’un işlem bazlı GPU sayaçlarının toplam farkıdır. Sıfır, örnek boyunca sayaç artışı görülmediğini belirtir. Ölçümler yalnızca paneli kapsar. Ağ hizmeti, diğer uygulamalar ve uzun süreli kullanım için sonuçlar değişebilir.

## Yerel test sonuçları

21 Aralık 2026 tarihinde Windows 11 Pro 26H2, x64, Windows PowerShell 5.1 ve .NET Framework 4.8.1 ile tek bir fiziksel internet bağlantısında ölçüldü. Tablo geliştirme sürecindeki farklı sürümlerin kontrollerini bir araya getirir. Yedi hedefli ölçümlerde mevcut kurulumun Discord ve Roblox profilleri açıktı. Yeni kurulum yalnızca dört Discord adresini sınar.

| Deneme | Gözlem |
| --- | --- |
| 1.1.0 paneli | Güncelleme sırasında çalışan hizmet korundu. Ardından yedi hedef ve yönlendirme dışındaki kontrol adresi geçti. 1.1.0 ağ motoru ayrı bir yerel adreste sınandı. Doğrudan UDP sorgusu beklenen DNS yanıtını verdi ve dört Discord hedefinin TLS doğrulaması geçti. |
| Doğrudan bağlantı | 7 Discord ve Roblox hedefinden 1'i TLS doğrulamasını geçti. 6 adreste sertifika adı uyuşmazlığı oluştu. |
| Kurulumsuz geçici proxy | Aynı 7 hedefin tamamında TLS doğrulandı. Kontrol adresi doğrudan bağlandı. Test sonunda port kapandı. |
| Kurulu hizmet | 5 turda 35/35 TLS kontrolü başarılı. 5/5 kontrol isteği proxy dışında kaldı. |
| Discord | Ağ geçidi API'si HTTP 200 döndürdü. WebSocket bağlantısında `HELLO` mesajı ve kalp atışı aralığı alındı. Genel avatar görseli PNG olarak yüklendi. |
| Roblox | Ana sayfa HTTP 200 döndürdü. Windows istemci sürümü ve herkese açık oyun bilgisi JSON olarak alındı. Genel oyun görseli doğrudan CDN üzerinden geldi. |
| Bağlantı yöntemleri | Bu hatta Discord için 12 seçeneğin 11'i TLS denemesini geçti. `plain` başarısız oldu. Otomatik mod `tlsrec` kullandı. |
| Şifreli DNS | 9/9 DoH adresi yanıt verdi. İki adres IPv6 üzerinden sınandı. Birincil grup ve tüm DNS sunucuları ayrı ayrı test sürecinde devre dışı bırakıldı. Şifresiz DNS'e düşmedi. Sunucular geri geldiğinde çözümleme düzeldi. |
| Uygulama modu | Normal kullanıcı, ana uygulama, alt işlem ve ayrı Chrome profili sınandı. Farklı bir sürecin aynı porta bağlantısı reddedildi. Uygulama kapandığında port kapandı. |
| Özel alan adı | Geçici olarak eklenen tam alan adı yerel proxy üzerinden HTTP 200 döndürdü. Alt alan adı kurala dahil olmadı. Profil kaldırıldığında önceki ayarlar geri geldi. |
| Kurulum ve kurtarma | Kilitli dosyayla güncelleme hatası oluşturuldu. Önceki dosya özetleri, hizmet ve DNS kuralı geri geldi. Kaldırma ve yeniden kurulum sınandı. Önceden var olan DNS kuralı ve gerçek `hosts` dosyası değişmedi. |
| Windows arayüzü | Yönetici olmayan oturumda panel ve bağlantı testi çalıştı. Sözleşme onayı, profil düzenleme, uygulama listesi, adres önerileri ve günlük kontrol edildi. |
| Uygulama ve site ekleme | Aynı dosyanın farklı harf büyüklüğüyle gelen yolları tek satırda toplandı. Uygulama arama, tek uygulamadan geçiş, bağlantıdan alan adı çıkarma, seçim yenileme, onaylı kaldırma ve başarısız işlemde taslak koruma sınandı. |
| Adres bulma | Açık bir HTTPS bağlantısından `www.iana.org` bulundu. DNS önbelleğine erişimi kısıtlı oturumda isteğe bağlı izin düğmesi ve bağlantı yapıştırma sınandı. |
| Yeni kayıtla bağlantı | Panelin oluşturduğu geçici ayarlar, test için ayrı bir yerel adreste çalıştırılan motorla DNS yanıtı ve HTTPS 200 verdi. Kurulu hizmetin ayarları değiştirilmedi. |
| Bildirim alanı | X ile gizleme, simgeye tıklayarak taslağı geri getirme, menüden açma ve panelden çıkma sınandı. Kurulu başlatıcı pencereyi aynı işlemde geri açtı. Hizmet yeniden başlamadı. |
| İlk kurulum ve güncelleme | Geçici ayarlarla yeni panelde yalnızca Discord göründü. Roblox elle eklenip kaldırıldı. Eski ayarlarda Roblox anahtarı açık ve kapalı durumlarda korundu. |
| Çekirdek | 32 ve 64 bit süreçlerde ayrı ayrı 155 kontrol ve 250 bozuk girdi örneği geçti. İki farklı kodlamada geçici `hosts` dosyasının baytları korundu. |

Aşağıdaki süreler 5 gerçek HTTPS isteğinin ortancasıdır. Ortam, sunucu ve önbelleğe göre değişir. Oyun gecikmesi veya paket kaybı ölçümü değildir.

| Hedef | HTTP | Süre |
| --- | ---: | ---: |
| `discord.com/api/v10/gateway` | 200 | 109 ms |
| `gateway.discord.gg/` | 404 | 263 ms |
| `cdn.discordapp.com/` | 403 | 101 ms |
| `media.discordapp.net/` | 403 | 101 ms |
| `www.roblox.com/` | 200 | 524 ms |
| `auth.roblox.com/` | 404 | 258 ms |
| `gamejoin.roblox.com/` | 404 | 229 ms |
| `www.iana.org/` (doğrudan kontrol) | 200 | 242 ms |

Bir HTTP yanıtı TLS bağlantısının kurulduğunu gösterir. `403` ve `404` alan kök yollar için içerik erişimi doğrulanmamıştır. Discord sesli görüşmesi, Roblox hesabıyla oturum açma ve oyun içi UDP trafiği sınanmadı. Windows 10, fiziksel 32 bit bilgisayar, ARM64 ve diğer operatörler için saha ölçümü yoktur. Otomatik başlatma hizmet ayarından doğrulandı. Bilgisayar yeniden başlatılmadı.

## Başka bir bilgisayarda veya hatta deneme

1. Kaynak klasöründeki **Baglanti-Testi.bat** dosyasını açın. JosqueDPI zaten çalışıyorsa test mevcut kuralları kullanır. Normal bağlantıyı da karşılaştırmak istiyorsanız panelde **Durdur** seçeneğiyle yönlendirmeyi kapatıp aracı çalıştırın.
2. Testler bitince pencerede belirtilen `.local\kontrol-…` klasöründeki CSV dosyalarına bakın. Önceden çalışan bir kurulumda `Installed.csv`, diğer durumda `Baseline.csv` ve `Isolated.csv` oluşur. Tesadüfi farkları ayırt etmek için aynı cihazda ve aynı ağda ölçün.
3. `TLS` sertifika doğrulamasını, `Local` yerel proxy kullanımını ve `Route` beklenen yolun kullanıldığını gösterir. `HTTP` sıfırsa HTTP yanıtı alınmamıştır. `Exit` Windows curl çıkış kodudur. `Ms` toplam istek süresidir. Son satır yönlendirme dışındaki kontrol adresidir.
4. Yeni bir operatörde aynı adımları tekrarlayın. Karşılaştırma için Windows sürümü, bağlantı türü, denenen yöntem ve başarı sayıları yeterlidir. Özel alan adlarını içeren raporu paylaşmadan önce inceleyin.

## Geliştirici denetimleri

Depo kökünde Windows PowerShell 5.1 ile çalıştırın. Betikler ek test çerçevesi indirmez. `bin` ve `.local` Git kapsamı dışındadır.

```powershell
.\Build.ps1
.\tests\Run.ps1
powershell.exe -NoProfile -STA -File .\tests\Panel.ps1
```

`Run.ps1` ağ ayarlarını değiştirmez. Yerel testler yapılandırmayı, alan adı sınırlarını, IPv4 ve IPv6 filtrelerini, DNS yanıtlarını, CONNECT isteklerini, farklı parçalara bölünmüş TLS kayıtlarını, kurulum onayını ve geçici dosyada geri almayı kapsar.

Aşağıdaki komutlar internet bağlantısı gerektirir. İlk iki komutu kurulumdan önce veya yönlendirme kapalıyken kullanın. Geçici proxy için `127.53.53.53` üzerinde TCP 443 ve UDP 53 boş olmalıdır.

```powershell
.\tests\Network.ps1 -Scope Baseline
.\tests\Network.ps1 -Scope Isolated
.\tests\Resolvers.ps1
```

Kurulumdan sonra Discord yönlendirmesi açıkken aşağıdaki kontrolleri çalıştırabilirsiniz. `Services.ps1` eski Roblox profili de etkinse Roblox hizmetlerini ayrıca sınar. Her betiği ayrı bir Windows PowerShell sürecinde çalıştırmak, yüklenmiş .NET derlemelerinin başka bir kontrolün sonucunu etkilemesini önler.

```powershell
powershell.exe -NoProfile -File .\tests\Network.ps1 -Scope Installed -Repeat 5
powershell.exe -NoProfile -File .\tests\Services.ps1
powershell.exe -NoProfile -STA -File .\tests\Panel.ps1 -CheckSuggestions -Installed
powershell.exe -NoProfile -STA -File .\tests\Tray.ps1 -Installed
powershell.exe -NoProfile -File .\tests\App.ps1
```

`Services.ps1` hesap veya oturum bilgisi kullanmaz. `Panel.ps1` ve `Tray.ps1` geçici ayarlarla çalışır. `-Installed` kurulu uygulamayı seçer. Bu seçenek olmadan `Build.ps1` ile üretilen `bin\JosqueDPI.exe` kullanılır. `-CheckSuggestions` bir HTTPS bağlantısı açar. Yönetici oturumunda yardımcı arama işlemi de sınanır. DNS önbelleği kısıtlıysa izin seçeneği ve elle ekleme kontrol edilir.

`App.ps1` küçük bir yerel test istemcisi derler ve ana işlem ile alt işlemin bağlantı kapsamını kontrol eder. `Resolvers.ps1` yalnızca kendi test sürecindeki sunucu listesini geçici olarak değiştirir. ISS kesintisini veya tüm ağ topolojilerini simüle etmez.
