<p align="center">
  <img src="docs/josquedpi.svg" alt="JosqueDPI" width="100%">
</p>

<p align="center">
  <strong>Discord hazır. Diğer uygulamaları siz seçin.</strong><br>
  Windows için yerel proxy ve şifreli DNS. İsteğe bağlı otomatik uygulama yönlendirmesi.
</p>

<p align="center">
  <a href="https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe"><img src="docs/indir.svg" width="252" alt="Windows için indir (EXE)"></a>
</p>

<p align="center">
  <strong>4.0.2</strong> · Windows 10 (1809+) ve 11 · Türkçe &amp; English<br>
  <a href="docs/english.md">English guide</a> · <a href="docs/kullanim.md">Kullanım kılavuzu</a> · <a href="docs/testler.md">Testler</a>
</p>

## İlk bağlantı

1. [JosqueDPI-Setup.exe dosyasını indirin](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) ve açın.
2. [Koşulları](KULLANIM-KOSULLARI.txt) kabul ediyorsanız kutuyu işaretleyin. **Kur**’a basın ve Windows yönetici iznini onaylayın.
3. **Bağlantıyı kontrol et**’e basın. Discord açıksa kapatıp yeniden açın.

Kurucu projenin kendi sertifikasıyla imzalıdır. Windows **Bilinmeyen Yayımcı** uyarısı gösterebilir. [İmzayı ve dosyayı kontrol etme](docs/testler.md#indirilen-dosyayı-kontrol-etme)

**Eski sürümü güncellemek için** panelden **Ayarlar → Güncellemeleri kontrol et**’e basın. Yeni sürüm görünmüyorsa saat yanındaki simgeye sağ tıklayıp **Panelden çık**’ı seçin ve yukarıdan kurucuyu indirin.

<p align="center">
  <img src="docs/baglanti.png" width="690" alt="JosqueDPI bağlantı ekranı. İlk kurulumda yalnızca Discord açık.">
</p>

## Başka bir uygulama eklemek için

1. **Uygulama ekle → Brave**’e tıklayın veya kısayolunu **Bağlantı** ekranına sürükleyin. Adres gerekmez.
2. Uygulamanın yanında **Bağlan**’a basın. İlk bağlantıda ücretsiz Tor, otomatik ülke ve ek koruma önerilir. İzinleri okuyup onaylayın.
3. Brave’i tamamen kapatıp **kendi simgesinden** açın. **Duraklat** yönlendirmeyi durdurur. Uygulama normal IP adresinizi kullanabilir.

**Ek koruma** seçili uygulamanın tanınan diğer internet bağlantılarını engeller. Sesli sohbet ve oyunlar durabilir. Discord için başlangıçta hazır gelen site kuralı yeterlidir.

<p align="center">
  <img src="docs/brave.png" width="690" alt="Bağlantı ekranında kayıtlı Brave ve Her açılışta yönlendir anahtarı.">
</p>

**Otomatik mod** Windows x64’te [WinDivert 2.2.2-A](https://github.com/basil00/WinDivert/releases/tag/v2.2.2) ve iki yardımcı hizmet kullanır. Yönetici izni gerekir.

## Uygulama için bağlantı modu seçin

**Bağlantı → Mod ve ülke** düğmesine basın. Modu değiştirdikten sonra uygulamayı tamamen kapatıp kendi simgesinden açın.

| Mod | Nasıl kullanılır? |
| --- | --- |
| **Normal** | Kendi IP adresinizle devam etmek için **Kaydet**’e basın. |
| **Hızlı** · Beta | **Ücretsiz profil al** ile kılavuzu açın. Kendi WireGuard profillerinizden 1–4 tanesini **Profil seç** ile ekleyin. Bağlantı kurulamazsa otomatik olarak tekrar denenir. |
| **Gizli** · Beta | Örneğin **Hollanda → Kaydet** ile uygun yeni HTTPS bağlantılarını ücretsiz Tor ağına gönderin. |

Hızlı mod tanınan TCP ve UDP bağlantılarını kapsar. [WireGuard demo sunucusuyla yapılan ölçümde](docs/testler.md#402-performans-ve-uyumluluk) tünel, doğrudan bağlantıdan daha yavaştı. Sonuç seçtiğiniz sunucuya ve ağa bağlıdır. Sistem DNS’i ve bazı bağlantılar normal IP adresinizi kullanabilir. [Kapsam ve sınırlar](docs/kullanim.md#hızlı-mod-beta)

## Windows açıldığında

Oturum açınca JosqueDPI simgesi saatin yanında veya **∧** menüsünde görünür. **Ayarlar**’dan bu tercihi değiştirebilirsiniz. **Yeni sürümleri otomatik kontrol et ve indir** açıkken güncelleme hazır olduğunda bildirim alırsınız. Kurulumu siz onaylarsınız.

## Bağlantıyı karşılaştırmak için

**Bağlantı kontrolü → Bağlantıları karşılaştır** ile seçili sitelerden kaçının doğrudan ve JosqueDPI ile yanıt verdiğini görebilirsiniz. Discord açıksa iki güncelleme listesi de doğrulanır.

**Sürücüsüz** kullanmak için anahtarı kapalı bırakın. Uyumlu uygulamaları JosqueDPI’deki **Başlat** ile açabilirsiniz.

Bir adresi tüm programlarda kullanmak için **Adres seç**, **Site ekle** veya hazır profillerden birini kullanın.

**X** paneli saatin yanına küçültür. **Durdur** genel site kurallarını kapatır. Otomatik uygulama yönlendirmesini kaldırmak için **Her açılışta yönlendir** anahtarını kapatın. [Sorun giderme](docs/kullanim.md#sorun-giderme)

---

<p align="center">
  <a href="docs/kullanim.md#güncelleme-ve-geri-dönüş">Güncelleme ve geri dönüş</a> ·
  <a href="docs/kullanim.md#kaldırma">Kaldırma</a> ·
  <a href="GELISTIRME-NOTLARI.md">Geliştirme notları</a> ·
  <a href="LICENSE">MIT lisansı</a>
</p>

<p align="center">
  <a href="https://github.com/yigitislamoglu/EMYDPI/commit/85c8dd990fb6c518473856e6caf8ec7a06c1cac7">EMYDPI</a> temel alınarak C#, PowerShell ve Go ile geliştirildi.
</p>
