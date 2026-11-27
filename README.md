# İstemci-Sunucu Chat Uygulaması

Nesne Tabanlı Programlama (YMH 219) dersi ek uygulama ödevi.
`TcpListener` / `TcpClient` ile çalışan, birden fazla istemcinin aynı odada mesajlaşabildiği
bir istemci-sunucu sohbet sistemi. Sunucu ve istemci ayrı Windows Forms uygulamalarıdır;
ortak mesaj ve bağlantı sınıfları ayrı bir sınıf kütüphanesinde bulunur.

## Kullanılan Teknolojiler
- C# / .NET 10, Windows Forms
- `System.Net.Sockets`: `TcpListener`, `TcpClient`, `NetworkStream`
- `StreamReader` / `StreamWriter` (UTF-8, satır tabanlı protokol)
- `System.Text.Json` (her mesaj tek satırlık JSON)
- `async` / `await`, `CancellationToken`, `SemaphoreSlim`
- Harici NuGet paketi kullanılmamıştır.

## Proje Yapısı
```
YMH219-ChatApp.slnx
├── ChatApp.Shared   (sınıf kütüphanesi)
│   ├── ChatMessage.cs     → mesaj modeli + MessageType + JSON dönüşümü
│   └── ChatConnection.cs  → TCP bağlantısı üzerinden mesaj gönder/al
├── ChatApp.Server   (Windows Forms)
│   ├── ChatServer.cs      → bağlantı kabul, mesaj dağıtma, kullanıcı listesi
│   ├── ClientSession.cs   → bağlı tek istemcinin bilgileri
│   └── ServerForm.cs      → sunucu arayüzü
└── ChatApp.Client   (Windows Forms)
    ├── ChatClient.cs      → bağlan, gönder, dinle, bağlantıyı kes
    └── ClientForm.cs      → istemci arayüzü
```

## Özellikler
**Sunucu**
- Port seçerek **Başlat / Durdur**
- Bağlı istemcilerin listesi: kullanıcı adı, IP:Port, bağlanma zamanı
- Zaman damgalı olay günlüğü (bağlanma, ayrılma, mesajlar)
- Aynı ağdan bağlanmak için yerel IP adresini gösterir
- Aynı kullanıcı adıyla ikinci kez bağlanmayı engeller

**İstemci**
- Sunucu adresi, port ve **kullanıcı adı** ile **Bağlan**, **Bağlantıyı Kes**
- **Mesaj Gönder** (buton veya Enter)
- Gönderilen ve alınan mesajlar **zaman bilgisiyle** ve renklerle gösterilir
- Çevrimiçi kullanıcı listesi
- Bağlantı durumu göstergesi
- Sunucu kapanırsa veya bağlantı koparsa uygulama kapanmaz, kullanıcıya bildirilir

**İsteğe bağlı geliştirmeler**
- Birden fazla istemci aynı odada
- **Özel mesaj** (Alıcı listesinden kişi seç veya kullanıcıya çift tıkla)
- **Mesaj geçmişini .txt dosyasına kaydetme**

## Kurulum ve Çalıştırma
1. Depoyu klonlayın:
   ```
   git clone https://github.com/YasirCelikStack/YMH219-ChatApp.git
   ```
2. `YMH219-ChatApp.slnx` dosyasını Visual Studio 2026 ile açın (.NET 10 SDK gerekir).
3. Sunucuyu ve istemciyi birlikte başlatmak için:
   Çözüme sağ tık → **Configure Startup Projects** → **Multiple startup projects** →
   `ChatApp.Server` ve `ChatApp.Client` için **Start** seçin → `F5`.
4. Sunucu penceresinde **Sunucuyu Başlat**'a basın (varsayılan port 5000).
5. İstemcide kullanıcı adı yazıp **Bağlan**'a basın.
6. İkinci bir istemci açmak için: Solution Explorer'da `ChatApp.Client` → sağ tık →
   **Debug → Start New Instance**.

Başka bir bilgisayardan bağlanmak için istemcideki sunucu adresine, sunucu penceresinin günlüğünde
yazan yerel IP adresini girin (Windows Güvenlik Duvarı izin isterse "İzin ver" deyin).

## Mesaj Protokolü
Her mesaj tek satırlık bir JSON nesnesidir, satır sonu (`\n`) mesajın bittiğini gösterir:
```json
{"Type":"Chat","From":"Yasir","To":"","Text":"Merhaba","Users":[],"Timestamp":"2026-11-27T23:10:05+03:00"}
```
İstemcinin ilk mesajı `Join` olmalıdır. Gönderen adı ve zaman sunucu tarafından yeniden atanır;
böylece bir istemci başkası adına mesaj gönderemez.

## Ekran Görüntüleri
![Sunucu](screenshots/sunucu.png)
![İstemciler](screenshots/istemci.png)

## Bilinen Sınırlamalar / Geliştirme Notları
- Bağlantı şifrelenmez (TLS yok); yalnızca yerel ağda ders amaçlı kullanım içindir.
- Tek bir sohbet odası vardır; mesajlar sunucu kapanınca saklanmaz (istemci isterse dosyaya kaydedebilir).
- Özel mesajların içeriği gizlilik için sunucu günlüğüne yazılmaz, sadece kimden kime gittiği yazılır.

## Geliştiren
- Ad Soyad: Muhammet Yasir Çelik
- Öğrenci No: 250542010
