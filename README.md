# mer4t - System Gauge

Windows için gerçek zamanlı sistem izleme uygulaması. [mer4t.com](https://mer4t.com) ile aynı sade temayı kullanan tek pencerede CPU, GPU, anakart, RAM, SSD ve ağ kullanımını takip et.

![Sürüm](https://img.shields.io/badge/sürüm-v2.0-C15F3C?style=flat-square)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-2D2D2D?style=flat-square)

## Özellikler

* CPU ve GPU kullanımı — sade, dairesel yüzde göstergesi
* CPU ve GPU sıcaklık, saat hızı ve fan devri takibi
* Anakart, RAM ve SSD bilgileri — donanımından otomatik tespit edilir
* İndirme ve yükleme hızı takibi; istersen otomatik, istersen kendi gireceğin maksimum hıza göre
* Açık / Koyu / Sistem teması — Windows tema ayarını otomatik takip eder
* Windows ile otomatik başlatma
* Sistem tepsisine küçültme
* Pencere konumunu hatırlama

## v2.0 ile gelenler

* **Yeni sade tasarım** — arayüz [mer4t.com](https://mer4t.com) ile aynı temaya kavuştu: aynı renk paleti, aynı Merriweather / Inter font ikilisi, aynı sade kart dili
* **Açık / Koyu / Sistem teması** — Windows'un açık/koyu tema ayarını otomatik takip eder, ayarlar panelinden manuel de seçilebilir
* **Yeni gösterge tasarımı** — eski ibre + kadran (speedometre) görünümü yerine sade, dairesel yüzde göstergesi
* **Donanım tespiti düzeltildi** — RAM ve SSD bilgileri artık kodda sabit yazılı metinler yerine WMI ile gerçek zamanlı tespit ediliyor; CPU/GPU sensör okuma artık marka bağımsız (Intel/AMD işlemci, Nvidia/AMD/Intel ekran kartı fark etmeksizin çalışır)
* **Kendine göre ölçeklenen göstergeler** — saat hızı ve fan devri çubukları artık tek bir donanıma özel sabit tavan değerler yerine, kendi donanımının gerçek sınırlarına göre otomatik ölçekleniyor
* **Manuel ağ hızı ayarı** — indirme ve yükleme yüzdeleri istersen otomatik algılanan bağlantı hızına, istersen ayarlardan ayrı ayrı gireceğin maksimum indirme / yükleme hızına (Mbps) göre hesaplanır

## İndirme

[En son sürümü indirmek için Releases sayfasına gidin.](https://github.com/mer4t/mer4t-System-Gauge/releases/latest)

## Sistem Gereksinimleri

* Windows 10 veya Windows 11
* 64-bit işletim sistemi
* Uygulama yönetici yetkisiyle çalışır

## Kullanım

Uygulamayı çalıştırmadan önce **donanım sensörlerini kullanan diğer uygulamaları** kapatın.

Sağ üstteki dişli simgesinden temayı (Sistem / Açık / Koyu) değiştirebilir, Windows ile başlatma ve sistem tepsisine küçültme ayarlarını yönetebilir, ağ hızı yüzdesini otomatik ya da kendi gireceğin maksimum hıza göre hesaplatabilirsin.

## Kurulum

1. Releases bölümünden son sürümü indirin.
2. İndirilen dosyayı çalıştırın.
3. Uygulama ayarlarını yapılandırın.
4. Başlat düğmesine basın.

## Geliştirici

**mer4t**
