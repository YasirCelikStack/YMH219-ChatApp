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
│   ├── ChatServer.cs      → bağlantı kabul, mesaj dağıtma, geçmiş, doğrulama, atma, duyuru
│   ├── ClientSession.cs   → bağlı tek istemcinin bilgileri + flood kontrolü
│   └── ServerForm.cs      → sunucu arayüzü (istatistik kartları, istemci listesi, renkli günlük)
└── ChatApp.Client   (Windows Forms)
    ├── ChatClient.cs      → bağlan, gönder, dinle, otomatik yeniden bağlanma
    ├── ChatView.cs        → ChatTheme, ChatItem, BubbleRenderer, MessageView, UserListView
    ├── ClientSettings.cs  → son bağlantı bilgileri ve tema (istemci.json)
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

**Modern arayüz ve ek özellikler**
- 💬 **Mesaj balonları** (WhatsApp tarzı): kendi mesajların sağda mavi, diğerleri solda; renkli **avatar** ve isim,
  art arda gelen mesajlar gruplanır, özel mesajlar mor ve 🔒 etiketli, bildirimler ortada küçük etiket
- ✍️ **"Yazıyor..." göstergesi**: hem mesaj alanının altında hem kullanıcı listesinde
- 🔄 **Otomatik yeniden bağlanma**: bağlantı koparsa 3 sn arayla 5 kez dener (sunucu yeniden açılınca kendiliğinden bağlanır)
- 📜 **Sohbet geçmişi**: sunucu son 50 mesajı tutar, yeni katılan kullanıcı önceki konuşmayı görür (yeniden bağlanınca tekrar eklenmez)
- 😊 **Emoji seçici**, 🌙 **koyu / açık tema**, sağ tık ile **mesajı kopyalama**
- 🔔 Pencere arka plandayken gelen mesajlarda başlıkta **okunmamış sayısı** ve görev çubuğunda **yanıp sönme**
- Son sunucu adresi, port, kullanıcı adı ve tema **hatırlanır**

**Sunucu yönetimi ve güvenlik**
- 📊 İstatistik kartları: bağlı kullanıcı, dağıtılan mesaj, çalışma süresi
- 🚫 Sağ tık ile kullanıcıyı **sohbetten çıkarma** (atılan istemci yeniden bağlanmaya çalışmaz)
- 📢 Herkese **duyuru** gönderme
- 🛡️ **Doğrulama**: mesaj en fazla 500 karakter; 4 saniyede 6'dan fazla mesaja **flood koruması**;
  "Sunucu", "Herkes" gibi ayrılmış adlar ve kontrol karakterleri reddedilir; eksik/bozuk JSON alanları sunucuyu düşürmez
- Renkli olay günlüğü (bağlanma yeşil, ayrılma turuncu, atma kırmızı, duyuru mavi)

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

| Tür | Yön | Açıklama |
|---|---|---|
| `Join` | istemci → sunucu | Kullanıcı adıyla katılma |
| `Chat` / `Private` | iki yönlü | Herkese açık / özel mesaj |
| `Typing` | istemci → sunucu → diğerleri | "Yazıyor..." bildirimi (metin içermez) |
| `System` / `Error` | sunucu → istemci | Bildirim / hata (ad alınmış, flood, atıldınız...) |
| `UserList` | sunucu → istemci | Çevrimiçi kullanıcılar |

`IsHistory: true` olan mesajlar, yeni katılan kullanıcıya gönderilen sohbet geçmişinden gelir.

## Ekran Görüntüleri
![Sunucu](screenshots/sunucu.png)
![İstemciler](screenshots/istemci.png)

## Bilinen Sınırlamalar / Geliştirme Notları
- Bağlantı şifrelenmez (TLS yok); yalnızca yerel ağda ders amaçlı kullanım içindir.
- Tek bir sohbet odası vardır; sohbet geçmişi sunucunun belleğinde tutulur, sunucu kapanınca silinir
  (istemci isterse dosyaya kaydedebilir).
- Özel mesajların içeriği gizlilik için sunucu günlüğüne yazılmaz, sadece kimden kime gittiği yazılır.

## Geliştiren
- Ad Soyad: Muhammet Yasir Çelik
- Öğrenci No: 250542010
