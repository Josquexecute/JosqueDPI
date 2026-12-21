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
  <strong>2.1.0</strong> · Windows 10 (1809+) ve 11 · Türkçe &amp; English<br>
  <a href="docs/english.md">English guide</a> · <a href="docs/kullanim.md">Kullanım kılavuzu</a> · <a href="docs/testler.md">Testler</a>
</p>

## İlk bağlantı

1. [JosqueDPI-Setup.exe dosyasını indirin](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) ve açın.
2. [Koşulları](KULLANIM-KOSULLARI.txt) kabul ediyorsanız kutuyu işaretleyin. **Kur**’a basın ve Windows yönetici iznini onaylayın.
3. **Bağlantıyı kontrol et**’e basın. Discord açıksa kapatıp yeniden açın.

Kurucu projenin kendi sertifikasıyla imzalıdır. Windows **Bilinmeyen Yayımcı** uyarısı gösterebilir. [İmzayı ve dosyayı kontrol etme](docs/testler.md#indirilen-dosyayı-kontrol-etme)

**2.0.0 veya 2.0.1’de kurulum hatası aldıysanız** yukarıdaki düğmeden güncel sürümü indirin. Önceki sürüm açıksa saat yanındaki JosqueDPI simgesine sağ tıklayın ve **Panelden çık**’ı seçin.

<p align="center">
  <img src="docs/baglanti.png" width="690" alt="JosqueDPI bağlantı ekranı. İlk kurulumda yalnızca Discord açık.">
</p>

## Başka bir uygulama eklemek için

1. **Uygulama ekle → Brave**’e tıklayın veya kısayolunu **Bağlantı** ekranına sürükleyin. Adres gerekmez.
2. **Bağlantı → Her açılışta yönlendir**’i açın. WinDivert kurulumunu istiyorsanız onaylayın.
3. Brave’i kapatıp **kendi simgesinden** açın. Bundan sonra eklediğiniz uygulamalar da aynı ayarı kullanır.

<p align="center">
  <img src="docs/brave.png" width="690" alt="Bağlantı ekranında kayıtlı Brave ve Her açılışta yönlendir anahtarı.">
</p>

**Otomatik mod** Windows x64’te [WinDivert 2.2.2-A](https://github.com/basil00/WinDivert/releases/tag/v2.2.2) sürücüsü ve iki yardımcı hizmet kullanır. Ayrı onay ve yönetici izni gerekir. Yalnızca seçtiğiniz EXE’lerin yeni HTTPS bağlantıları hedeflenir. İnternette görünen IP adresiniz ve ülkeniz değişmez. Ses ve oyun için UDP tüneli sağlanmaz.

**Sürücüsüz** kullanmak için anahtarı kapalı bırakın. Uyumlu uygulamaları JosqueDPI’deki **Başlat** ile açabilirsiniz.

Bir adresi tüm programlarda kullanmak için **Adres seç**, **Site ekle** veya hazır profillerden birini kullanın.

**X** paneli saatin yanına küçültür. **Durdur** genel site kurallarını kapatır. Otomatik uygulama yönlendirmesini kaldırmak için **Her açılışta yönlendir** anahtarını kapatın. [Sorun giderme](docs/kullanim.md#sorun-giderme)

---

<p align="center">
  <a href="docs/kullanim.md#güncelleme-ve-geri-dönüş">Güncelleme ve geri dönüş</a> ·
  <a href="docs/kullanim.md#kaldırma">Kaldırma</a> ·
  <a href="GELISTIRME-NOTLARI.md">Planlanan özellikler</a> ·
  <a href="LICENSE">MIT lisansı</a>
</p>

<p align="center">
  <a href="https://github.com/yigitislamoglu/EMYDPI/commit/85c8dd990fb6c518473856e6caf8ec7a06c1cac7">EMYDPI</a> temel alınarak C# ve PowerShell ile geliştirildi.
</p>
