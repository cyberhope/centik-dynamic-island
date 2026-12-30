<div align="center">

# ✨ Çentik — Windows 11 Dynamic Island

**macOS / iOS Dynamic Island deneyimini çok daha fazlasıyla Windows 11 masaüstünüze taşıyan açık kaynaklı, ultra akıcı üst çentik ve üretkenlik merkezi.**

*An open-source, fluid Dynamic Island & desktop productivity command center for Windows 11 — featuring real-time WASAPI FFT audio spectrum, zero-flash Windows notification interception, AirPods-style Bluetooth capsules, Gemini AI, floating PiP sticky notes/images, and 20+ modular tools.*

[![WebSite](https://img.shields.io/badge/Website-centik.techyazilim.com-14B8A6?style=for-the-badge&logo=googlechrome&logoColor=white)](https://centik.techyazilim.com)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?style=for-the-badge&logo=windows)](https://github.com/cyberhope/centik-dynamic-island)
[![Build](https://img.shields.io/github/actions/workflow/status/cyberhope/centik-dynamic-island/build.yml?style=for-the-badge&label=Build)](https://github.com/cyberhope/centik-dynamic-island/actions)
[![.NET](https://img.shields.io/badge/.NET-9.0%20WPF%20%2B%20WinRT-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![WebView2](https://img.shields.io/badge/UI-WebView2%20Glassmorphism-8B5CF6?style=for-the-badge)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981?style=for-the-badge)](LICENSE)

[**🌐 centik.techyazilim.com**](https://centik.techyazilim.com) · [**🇹🇷 Türkçe**](#-özellikler-tr) · [**🇬🇧 English**](#-features-en) · [**⌨️ Kısayollar / Shortcuts**](#️-varsayılan-klavye-kısayolları--default-hotkeys) · [**🚀 Kurulum / Installation**](#-kurulum--installation)

</div>

---

## 🇹🇷 Özellikler (TR)

**Çentik**, ekranınızın üst kenarına yerleşen, kullanmadığınızda tıklamaları arkadaki pencerelere geçiren (`Click-Through`), tam ekran oyun ve videolarda otomatik gizlenen modüler bir masaüstü komuta merkezidir:

### 🎵 Canlı Medya, WASAPI FFT Spektrum & Şarkı Sözleri
- **Evrensel Medya Kontrolü:** **Spotify**, **Apple Music**, **YouTube / Chrome / Edge / Brave**, **VLC** ve tüm Windows medya oturumlarıyla otomatik çalışır.
- **Arka Plan Canlı Frekans Spektrumu:** `WASAPI Loopback` üzerinden 512 örnekli gerçek zamanlı **FFT (28 frekans bandı)** analiziyle medya kartının arkasında albüm kapağı renginde 60 FPS spektrum ve bas ritimli dış ambiyans ışığı üretir.
- **Canlı Karaoke Şarkı Sözleri:** Çalan parçanın senkronize şarkı sözlerini (`LRCLIB`) saniyesiyle akıtır; satıra tıklayarak şarkının o saniyesine sarabilirsiniz.
- **Yeni Şarkı Üst Bildirim Kartı:** Çentik kapalıyken şarkı değiştiğinde üstten albüm kapaklı, ekolayzerli **Yeni Şarkı** kartı iner; kartına tıklayınca doğrudan çalan uygulama öne gelir.

### 🔔 Sıfır Parlamalı (Zero-Flash) Windows Bildirim Yakalayıcı & Bluetooth Kapsülü
- **Windows Bildirimlerini Çentiğe Taşıma:** Sağ alt köşedeki klasik Windows bildirim penceresini DWM katmanında sıfır parlamayla (`0 ms`) gizleyip tüm bildirimleri üstteki **Çentik** kartından gösterir.
- **Akıllı Tıklama Yönlendirmesi:** Gelen bildirime tıkladığınızda çentik açılmaz; doğrudan ilgili uygulamanın açık penceresi (ör. Chrome, WhatsApp, Telegram, Discord, VS Code) öne getirilir veya başlatılır.
- **🎧 AirPods Tarzı Bluetooth Kapsülü:** Kablosuz kulaklık, hoparlör veya oyun kolu bağlandığında/koptuğunda pil yüzdesiyle birlikte üstten animasyonlu Bluetooth kapsülü iner; çentik içinden eşleşmiş cihazları yönetebilirsiniz.

### 🤖 Çift Modlu Gemini Yapay Zeka & Hızlı Windows Arama
- **Google Hesaplı Resmi Gemini & API Asistanı (`Alt + G`):** İster doğrudan Google hesabınızla resmi Gemini web arayüzünü kullanın, ister API modunda tek tıkla ekran görüntünüzü veya panodaki metni analiz ettirin. Alt/köşe tutamacından serbestçe boyutlandırılabilir.
- **Anlık Windows Arama & Hesap Makinesi (`Alt + Space`):** Uygulamaları, sistem araçlarını ve dosyalarınızı Türkçe karakter duyarsız indeksle anında arayın veya matematik işlemi yazıp sonucu kopyalayın.

### 🧩 Seçilebilir İkili Bento Widget'lar & Otomatik Konumlu Hava Durumu (v1.1)
- **8 Modüler Çentik İçi Bento Widget:** İlk kurulumda sade görünüm için kapalı gelir; **Ayarlar → Çentik Widget'ları** sekmesinden dilediklerinizi açıp `↑ / ↓` oklarıyla sıralayabilirsiniz. Açtığınız widget'lar üstteki müzik kartını hiç daraltmadan yan yana **ikili Bento kartları** halinde yerleşir:
  1. **Kontrol Merkezi:** Wi-Fi, Bluetooth, Kafein, Ekran Kırpma, Yazı OCR ve RAM Boost donanım matrisi.
  2. **Canlı Piyasa & Portföy:** USD, EUR, Gram Altın, BTC 24s değişim yüzdesi ve 10 günlük gradyan dolgulu kur grafiği (*sparkline*).
  3. **5 Günlük Hava & Yağış Tahmini:** Seçili şehrin 5 günlük yüksek/düşük sıcaklık ve yağış olasılığı sütunları.
  4. **Çeviri & Tek Satır Asistan:** Sekme değiştirmeden otomatik **TR ↔ EN** çeviri ve tek satır Gemini soru-cevap kutusu.
  5. **Günlük Ajanda & Hızlı Yapılacaklar:** Özel vektör onay kutulu görev listesi ve bugünkü yaklaşan alarmlar.
  6. **Canlı Gündem (RSS):** Teknoloji, Genel Haber ve Geliştirici/Dev başlıkları.
  7. **Canlı Maç Skoru & Fikstür:** Süper Lig, Şampiyonlar Ligi ve seçtiğiniz favori takımın canlı skor/maç takibi.
  8. **Su & 20-20-20 Göz Sağlığı:** Günlük su barları (`+1 Bardak`) ve dairesel SVG halkalı göz molası sayacı.
- **📍 Konuma Göre Otomatik Hava Durumu:** Windows Konum Servisi (`GPS / Wi-Fi`) ve çoklu `Ağ / IP Konumu` yedek katmanıyla bulunduğunuz şehri hem çentik içinden tek tıkla hem de otomatik takip moduyla günceller.

### 📌 Yüzen Masaüstü Notları / Görsel (PiP) & 15+ Üretkenlik Aracı
- **Masaüstü Yüzen Mini Kartlar (PiP):** Notlarınızı, şablonlarınızı veya **Dosya Rafı**ndaki referans görselleri (fare tekerleğiyle `Zoom` ve şeffaflık ayarlı) her şeyin üstünde duran cam kartlar olarak masaüstüne bırakın.
- **📲 Wi-Fi Telefon Dosya Gönder/Al (AirDrop):** Aynı Wi-Fi ağındaki telefonunuzla QR kod okutarak çift yönlü kablosuz dosya ve fotoğraf aktarın.
- **🎙️ Türkçe Dikte (Sesi Yazıya Çevirme) & `.wav` Kaydedici:** Takılı mikrofonu algılar; konuşmanızı hem `.wav` ses dosyası hem de Türkçe `.txt` metni olarak kaydeder (`Win+H` yerleşik dikte destekli).
- **🔒 AES-256 + DPAPI PIN Korumalı Gizli Kasa & Tek Tık Şablonlar (`IBAN / E-Posta / Adres`)**
- **🎥 Hızlı Ekran Video Kaydedici (`.webm`)**, **🔍 Ekrandan Yazı Kopyalama / OCR (`Ctrl + Alt + O`)**, **🎨 Ekran Renk Seçici**
- **📅 Notlu & Sesli Alarmlı İnteraktif Takvim**, **⏱️ Pomodoro Odak Sayacı**, **🌧️ Çevrimdışı Doğa & Odak Ambiyans Ses Stüdyosu**
- **📊 Canlı Sistem & Ağ Sparkline İzleyici, Görev Avcısı (Yüksek CPU/RAM Sonlandırıcı), Tek Tık RAM Rahatlatıcı, Görsel Dönüştürücü (`WEBP/PNG/JPG`), Günlük Ekran Süresi & Akıllı Gece/Kilit Otomasyonları**
- **⚙️ Bağımsız Özelleştirme Merkezi:** 5 görünüm kabuğu (*Obsidyen, Buzlu Cam, RGB Oyuncu, Saf OLED, Siber Matrix*), 4 tipografi teması, özel renk seçici, ekran üstünde **Sol ↔ Sağ** serbest konumlandırma, **Özel Klavye Kısayolu Yöneticisi** ve her modülü tek tek açıp kapatabilme.

---

## 🇬🇧 Features (EN)

**Çentik** (*"Notch" in Turkish*) brings an ultra-fluid, click-through Dynamic Island shell to the top of your Windows 11 desktop with automatic fullscreen game/video hiding and a standalone dark Control Center window:

- **Universal Media & Real-Time WASAPI Loopback FFT Spectrum:** Works seamlessly with Spotify, Apple Music, Chrome/Edge/YouTube, VLC, and all GSMTC sessions — complete with a 60 FPS multi-band background spectrum, synced karaoke lyrics, per-app volume mixer, and a drop-down "New Song" card.
- **Zero-Flash Windows Notification Interceptor:** Cloaks Windows 11's bottom-right toast banner at the DWM compositor level (`0 ms` corner flash) and routes notifications exclusively through the top Dynamic Island. Clicking a notification activates or restores the target app window directly.
- **AirPods-Style Bluetooth Device Capsule:** Live connection/disconnection animations with battery level badges for wireless headphones, speakers, gamepads, and peripherals.
- **8 Selectable 2-Column In-Notch Bento Widgets (v1.1):** Off by default for a clean minimal footprint, individually toggleable & reorderable in **Settings → Notch Widgets** without ever compressing the top media card: *Quick Control Center, Live FX/Gold/BTC Portfolio Sparkline, 5-Day Weather & Rain Probability, Instant TR↔EN Neural Translate & 1-Line Gemini, Daily Agenda & Quick To-Do, Live Tech/News/Dev RSS Feed, Live Football Scoreboard & Favorite Team Tracker, and Hydration + 20-20-20 Eye-Rest Ring*.
- **Auto-Location Weather Engine:** Hybrid Windows `Geolocator` (`GPS / Wi-Fi`) + multi-provider IP geolocation fallback with 1-click inline city detection and automatic travel tracking.
- **Floating Desktop Sticky Notes & Reference Image PiP:** Pin translucent, resizable, zoomable always-on-top notes, snippets, or reference images anywhere on your screen.
- **Dual-Mode Google Gemini AI (`Alt + G`), Instant Local Search (`Alt + Space`), Screen OCR (`Ctrl + Alt + O`), Screen Video Recorder (`.webm`), Bidirectional Wi-Fi Phone File Drop via QR, Speech-to-Text + `.wav` Voice Notes, Procedural WebAudio Ambient Sound Mixer, PIN-Encrypted AES-256/DPAPI Vault, Interactive Calendar Alarms, Daily Screen Time & Custom Global Hotkey Recorder.**

---

## ⌨️ Varsayılan Klavye Kısayolları / Default Hotkeys

> Tüm kısayollar **Ayarlar (⚙️) → Klavye Kısayolları** ekranından dilediğiniz tuş kombinasyonuna değiştirilebilir.

| Eylem / Action | Varsayılan Kısayol / Shortcut |
| :--- | :--- |
| **Hızlı Windows Arama / Instant Search** | `Alt + Space` |
| **Gemini Yapay Zeka / Gemini AI** | `Alt + G` |
| **Aktif Pencereyi Üstte Tut / Always-on-Top Pin** | `Ctrl + Alt + T` |
| **Ekrandan Yazı Kopyala / Screen OCR** | `Ctrl + Alt + O` |
| **Ekran Video Kaydı Başlat-Durdur / Screen Recorder** | `Ctrl + Alt + R` |
| **Masaüstüne Yüzen Not Bırak / Floating PiP Note** | `Ctrl + Alt + N` |
| **Şifreli Gizli Kasa & Şablonlar / Secret Vault** | `Ctrl + Alt + K` |

---

## 🚀 Kurulum / Installation

### Seçenek 1: Hazır Sürüm (Releases)
1. Sağ taraftaki [**Releases**](../../releases) bölümünden en son `Centik-win-x64.zip` dosyasını indirin ve bir klasöre çıkartın.
2. `Centik.exe` dosyasına çift tıklayarak başlatın (Windows 10/11 WebView2 çalışma zamanı Windows 11'de yerleşik gelir; [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) gerektirir).

### Seçenek 2: Kaynak Koddan Derleme (Build from Source)
```powershell
git clone https://github.com/cyberhope/centik-dynamic-island.git
cd centik-dynamic-island
dotnet build -c Release
dotnet run -c Release
```

---

## 📄 Lisans / License

Bu proje [MIT Lisansı](LICENSE) altında açık kaynak olarak sunulmuştur. Katkılarınızı (Pull Request / Issue) ve yıldızlarınızı (⭐) bekleriz!
