# VisionML — ML.NET ile Görüntü Sınıflandırma

**Nesne Tabanlı Programlama** dersi kapsamında **C# (.NET 8 Windows Forms)** ve **ML.NET** kullanılarak geliştirilmiş modern, modüler masaüstü görüntü sınıflandırma uygulamasıdır.

Uygulama, **MobileNetV2 (ONNX)** derin öğrenme modeli ile görsel öznitelik çıkarımı (transfer öğrenme) yapar ve **ML.NET `LbfgsMaximumEntropy`** çok sınıflı sınıflandırıcısı ile seçilen görüntüleri **Araba**, **Bisiklet**, **Gemi** ve **Tren** kategorilerine ayırır.

---

## Ekran Görüntüleri

### Tekil Görüntü Sınıflandırma ve Güven Skoru Dağılımı
![Tekil Görüntü Tahmini](screenshots/01_tekil_tahmin.png)

### Klasör Bazlı Toplu Sınıflandırma ve Tahmin Geçmişi
![Toplu Klasör Tahmini](screenshots/02_toplu_tahmin.png)

---

## Temel Özellikler

- **Tekil Görüntü Seçme ve Önizleme:** `OpenFileDialog` veya doğrudan pencereye **sürükle-bırak (Drag & Drop)** ile `.jpg`, `.jpeg`, `.png`, `.bmp`, `.gif` dosyalarını kilit oluşturmadan (`MemoryStream`) yükler ve önizler.
- **Gerçek Zamanlı ML.NET Sınıflandırma:** En yüksek olasılıklı kategori, dairesel **güven skoru göstergesi (`ConfidenceGauge`)**, milisaniye cinsinden çıkarım süresi ve **tüm sınıfların güven dağılımı (`ClassScoreBarList`)** eş zamanlı görüntülenir.
- **Uygulama İçi Model Eğitimi:** Seçilen veri seti klasörü üzerinden sınıf dengeli (*stratified*) `%80 eğitim / %20 doğrulama` ayrımı ile yeni ML.NET modeli eğitilir, metrikler raporlanır ve tek dosya `.zip` olarak kaydedilir.
- **Hazır Model Yükleme (`.zip`):** Önceden eğitilmiş `Models/image_classifier.zip` modeli başlangıçta otomatik yüklenir; istenirse arayüzden farklı bir `.zip` model dosyası da seçilebilir.
- **Klasörü Toplu Tahmin Et:** Bir klasördeki tüm görüntüleri asenkron olarak analiz eder, ilerleme çubuğu ve iptal (`CancellationToken`) desteği sunar. Geçmiş tablosundaki herhangi bir satıra tıklandığında ilgili görüntü ve tüm sınıf skorları yeniden incelenebilir.
- **Sonuçları Dışa Aktarma:** Tahmin geçmişini Türkçe karakter uyumlu **UTF-8 BOM `.csv`** veya özet **`.txt` raporu** olarak kaydeder.
- **Sağlam Hata Yönetimi:** Bozuk/okunamayan görüntüler, desteklenmeyen dosya uzantıları, eksik/geçersiz `.zip` modelleri ve yetersiz veri setleri kullanıcı dostu Türkçe mesajlarla yönetilir; uygulama çökmez.

---

## Kullanılan Teknolojiler ve NuGet Paketleri

| Bileşen | Sürüm / Açıklama |
|---|---|
| **Platform** | `.NET 8.0` (`net8.0-windows`, Windows Forms) |
| **Programlama Dili** | C# 12 (Nullable Reference Types aktif) |
| `Microsoft.ML` | `3.0.1` — ML.NET veri hattı, `LbfgsMaximumEntropy` eğitici, değerlendirme ve `.zip` model serileştirme |
| `Microsoft.ML.OnnxTransformer` | `3.0.1` — ML.NET içinde ONNX derin öğrenme modeli uygulama (`ApplyOnnxModel`) |
| `Microsoft.ML.OnnxRuntime` | `1.19.2` — Platform bağımsız (`win-x64` & `win-arm64`) yüksek performanslı yerel çıkarım motoru |
| **Öznitelik Çıkarıcı** | `MobileNetV2` (`Models/mobilenetv2-12.onnx`, 224×224 RGB ImageNet normalizasyonu) |

---

## Veri Seti ve Model Performansı

Proje, 4 farklı ulaşım kategorisinden oluşan toplam **112 gerçek fotoğraf** ile hazırlanmıştır:

- **Eğitim / Doğrulama Veri Seti (`dataset/`):** Her kategoride 25 olmak üzere toplam **100 görüntü**
  - `dataset/Araba/` — 25 görüntü
  - `dataset/Bisiklet/` — 25 görüntü
  - `dataset/Gemi/` — 25 görüntü
  - `dataset/Tren/` — 25 görüntü
- **Bağımsız Test Örnekleri (`test_samples/`):** Eğitimde hiç kullanılmamış, kategori başına 3 adet olmak üzere **12 test görüntüsü**

### Ölçülen Eğitim ve Doğrulama Metrikleri

| Metrik | Değer |
|---|---|
| **Mimari** | `MobileNetV2 (ONNX) + ML.NET LbfgsMaximumEntropy` |
| **Eğitim / Doğrulama Ayrımı** | 80 eğitim / 20 doğrulama (sınıf başına 20 / 5, dengeli) |
| **Micro Doğruluk (MicroAccuracy)** | `%90,0` |
| **Macro Doğruluk (MacroAccuracy)** | `%90,0` |
| **LogLoss** | `0,371` |
| **Eğitim Süresi** | `2,7 saniye` (CPU) |
| **Ortalama Tekil Tahmin Süresi** | `~19 ms` |
| **Eğitilmiş Model Boyutu** | `12 MB` (`Models/image_classifier.zip`) |

---

## Proje Mimarisi ve Klasör Yapısı

```text
YMH219-ImageClassifier/
├── Program.cs                         # Uygulama giriş noktası ve global hata yakalama
├── YMH219-ImageClassifier.csproj      # .NET 8 WinForms & ML.NET proje yapılandırması
├── Models/
│   ├── ImageInput.cs                  # ML.NET giriş şeması (224x224 RGB NCHW tensör)
│   ├── ImagePrediction.cs             # ML.NET çıkış şeması (PredictedLabel, Score[])
│   ├── ClassScore.cs                  # Tek sınıf adı ve olasılık yüzdesi
│   ├── PredictionResult.cs            # Tekil/toplu tahmin sonucu veri modeli
│   ├── DatasetSummary.cs              # Veri seti kategori ve dosya özeti
│   ├── TrainingReport.cs              # Model eğitim metrikleri (.info.json)
│   ├── mobilenetv2-12.onnx            # Önceden eğitilmiş MobileNetV2 ONNX öznitelik çıkarıcı
│   ├── image_classifier.zip           # Hazır eğitilmiş ML.NET sınıflandırma modeli
│   └── image_classifier.info.json     # Model eğitim metrikleri ve meta verileri
├── Services/
│   ├── ImageFileValidator.cs          # Dosya doğrulama, kilitlenmeyen önizleme ve 224x224 tensör dönüşümü
│   ├── DatasetLoader.cs               # Alt klasörlerden etiketli veri seti tarama ve doğrulama
│   ├── ImageClassifierService.cs      # MobileNetV2 ONNX + ML.NET eğitim, tahmin ve model yönetimi
│   └── ResultExporter.cs              # UTF-8 BOM CSV ve özet TXT dışa aktarma
├── UI/
│   ├── Theme.cs                       # Koyu tema renk paleti ve Windows DWM başlık çubuğu
│   ├── ModernControls.cs              # Özel WinForms bileşenleri (ConfidenceGauge, ClassScoreBarList vb.)
│   ├── MainForm.Designer.cs           # Ana pencere düzeni
│   └── MainForm.cs                    # Kullanıcı etkileşimi, asenkron iş akışı ve durum yönetimi
├── dataset/                           # 4 kategori x 25 eğitim görüntüsü
├── test_samples/                      # 12 bağımsız test görüntüsü
└── screenshots/                       # Çalışan uygulama ekran görüntüleri
```

---

## Kurulum ve Çalıştırma

### Gereksinimler
- **Windows 10 / 11** (`x64` veya `ARM64`)
- **.NET 8.0 SDK** (veya uyumlu üst sürüm; `.csproj` içinde `RollForward=LatestMajor` yapılandırılmıştır)

### Komut Satırından Çalıştırma

```bash
git clone https://github.com/sefakozan/YMH219-ImageClassifier.git
cd YMH219-ImageClassifier
dotnet build
dotnet run
```

> Uygulama açıldığında `Models/image_classifier.zip` dosyasını otomatik olarak yükler ve doğrudan tahmin yapmaya hazır hale gelir.

---

## Kullanım Rehberi

1. **Tekil Görüntü Tahmini:**
   - Sol menüdeki **Görüntü Seç** butonunu kullanın, bir görseli pencereye sürükleyip bırakın veya hızlı test için **Örnek Test Et** butonuna tıklayın.
   - Sağ panelde tahmin edilen kategori, güven göstergesi ve tüm sınıfların olasılık dağılımı anında görüntülenir.
2. **Toplu Klasör Analizi:**
   - **Klasörü Toplu Tahmin Et** butonuna tıklayıp görüntü içeren bir klasör (ör. `test_samples`) seçin.
   - Tüm görüntüler analiz edilerek **Tahmin Geçmişi ve Toplu Analiz Sonuçları** tablosuna eklenir. Herhangi bir satıra tıklayarak o görüntünün önizlemesini ve skor dağılımını inceleyebilirsiniz.
3. **Modeli Yeniden Eğitme:**
   - İsterseniz **Veri Seti Klasörü** butonu ile kendi kategorilerinizi içeren bir klasör seçin (her alt klasör bir kategori adıdır, en az 2 kategori ve kategori başına en az 2 görüntü gereklidir).
   - **Modeli Eğit** butonuna tıklayarak yeni ML.NET modelini eğitin; eğitim sonunda yeni model otomatik olarak `Models/image_classifier.zip` konumuna kaydedilir ve aktif edilir.
4. **Sonuçları Kaydetme:**
   - **Sonuçları Kaydet** butonuna tıklayarak tablodaki tüm tahmin kayıtlarını `.csv` veya `.txt` biçiminde dışa aktarın.

---

## Hata Yönetimi

- **Eksik / Bozuk Görüntü:** Dosya varlığı, uzantısı ve `System.Drawing` ile geçerli görüntü başlığı kontrol edilir; geçersiz dosyalar kullanıcıya bildirilir ve toplu işlemde diğer görüntüleri engellemeden `Hatalı` olarak raporlanır.
- **Model Yüklü Değil veya Geçersiz `.zip`:** Model bulunamadığında uygulama tahmin butonlarını güvenli biçimde yönetir ve kullanıcıyı **Modeli Eğit** veya **Model Yükle (.zip)** adımlarına yönlendirir; geçersiz `.zip` seçildiğinde mevcut çalışan model korunur.
- **Yetersiz Veri Seti:** Eğitim öncesi kategori ve geçerli görüntü sayısı denetlenir; eksik koşulda açıklayıcı uyarı gösterilir.
- **İşlem İptali:** Uzun sürebilecek eğitim veya toplu tahmin işlemleri alt çubuktaki **İptal** butonu ile güvenli biçimde durdurulabilir.

---

## Öğrenci Bilgileri

- **Ad Soyad:** Muhammet Sefa Kozan
- **Öğrenci No:** 250541057
