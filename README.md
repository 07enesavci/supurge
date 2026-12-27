# Süpürge

[![CI](https://github.com/07enesavci/supurge/actions/workflows/ci.yml/badge.svg)](https://github.com/07enesavci/supurge/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/github/license/07enesavci/supurge)](LICENSE)
[![Release](https://img.shields.io/github/v/release/07enesavci/supurge?sort=semver)](https://github.com/07enesavci/supurge/releases)

Projelerindeki `node_modules`, `build`, `.gradle` gibi yeniden üretilebilen klasörleri bulur, kaç GB tuttuklarını gösterir, seçtiklerini siler.

<img src="docs/supurge.png" width="720" alt="Süpürge: bulunan klasörler, yaşları ve boyutları">

## İndirme

[**Supurge.exe**](../../releases/latest/download/Supurge.exe) dosyasını indir ve çift tıkla. Kurulum yok, tek dosya. Kaldırmak için dosyayı ve `%AppData%\Supurge` klasörünü sil.

Exe imzalı değildir. Windows ilk açılışta "Windows kişisel bilgisayarınızı korudu" diyebilir: **Ek bilgi**, sonra **Yine de çalıştır**.

## Kullanım

1. Projelerinin olduğu klasörü seç ve **Tara**'ya bas.
2. Silinecekleri işaretle veya **30 günden eskileri seç**.
3. **Seçilenleri sil**. Varsayılan olarak geri dönüşüm kutusuna gider; yer, kutuyu boşaltınca açılır.

## Neleri bulur

Node, Gradle ve Android, Flutter, .NET, Rust, Maven, CMake, web derlemeleri, Python sanal ortamları, Composer paketleri, Unity ve Godot önbellekleri. 1 MB'tan küçükler listelenmez.

## Neye dokunmaz

- **Yalnızca ada bakmaz.** `build` klasörünün yanında onu yeniden üretecek proje dosyası yoksa listeye almaz.
- **Git'e eklenmiş dosya varsa** klasörü hiç göstermez.
- **Kendi başına bir git deposu olan** klasörü (gh-pages worktree'si, alt modül) hiç göstermez.
- **APK, imza anahtarı, veritabanı gibi dosyalar** varsa satırda yazar ve kendiliğinden seçmez.
- **Kurulu programların** ve `.vscode` gibi araçların klasörlerine girmez.
- **Bağlantıların** (junction, symlink) gösterdiği yeri silmez.
- **Kullanımdaki klasörü** yarım silmez; olduğu gibi bırakır ve söyler.
- Silmeden hemen önce klasörü yeniden denetler.

Yönetici izni ve internet gerekmez. Ayarlar `%AppData%\Supurge` klasöründedir.

## Derleme

Windows ve .NET SDK 9 veya üstü gerekir. Program .NET Framework 4.8 kullanır; Windows 10 (1903+) ve 11'de hazır gelir.

```
dotnet build Supurge.sln -c Release
dotnet test Supurge.sln -c Release
```

Exe `src/Supurge/bin/Release/net48` klasörüne yazılır. `Category=Desktop` testleri birkaç saniye pencere açar. Gerçek klavye ve fare isteyenler oturum kilitliyken atlanır.
