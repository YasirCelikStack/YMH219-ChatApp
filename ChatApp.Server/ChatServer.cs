using System.Net;
using System.Net.Sockets;
using ChatApp.Shared;

namespace ChatApp.Server
{
    /// <summary>
    /// TcpListener ile istemcileri kabul eden ve mesajları dağıtan sohbet sunucusu.
    /// Her istemci kendi async döngüsünde dinlenir; arayüzü olaylarla (event) bilgilendirir.
    /// Olaylar arka plan iş parçacığından gelir; form bunları arayüz iş parçacığına aktarmalıdır.
    /// </summary>
    public sealed class ChatServer
    {
        // Sunucunun kendisi için ayrılmış adlar: kimse bu adlarla katılamaz
        private static readonly string[] ReservedNames = { "Sunucu", "Herkes", "Server" };

        private TcpListener? _listener;
        private CancellationTokenSource? _cts;

        // Kullanıcı adı → oturum. Büyük/küçük harf farkı yok sayılır ("ali" ile "Ali" aynı kişi).
        private readonly Dictionary<string, ClientSession> _clients = new(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<ChatMessage> _history = new(); // son herkese açık mesajlar
        private readonly object _sync = new();
        private int _totalMessages;

        public bool IsRunning => _listener != null;
        public int Port { get; private set; }
        public DateTime StartedAt { get; private set; }

        /// <summary>Sunucu açıldığından beri dağıtılan sohbet mesajı sayısı.</summary>
        public int TotalMessages => Volatile.Read(ref _totalMessages);

        /// <summary>Sunucu günlüğüne yazılacak bir olay oldu.</summary>
        public event Action<string>? Log;

        /// <summary>Bağlı istemci listesi değişti.</summary>
        public event Action? ClientsChanged;

        public List<ClientSession> GetClients()
        {
            lock (_sync) return _clients.Values.OrderBy(c => c.ConnectedAt).ToList();
        }

        /// <summary>Sunucuyu başlatır. Port kullanılıyorsa SocketException fırlatır.</summary>
        public void Start(int port)
        {
            if (IsRunning) return;

            var listener = new TcpListener(IPAddress.Any, port); // tüm ağ kartlarından bağlantı kabul et
            listener.Start();

            _listener = listener;
            _cts = new CancellationTokenSource();
            Port = port;
            StartedAt = DateTime.Now;
            _totalMessages = 0;
            lock (_sync) _history.Clear();

            CancellationToken token = _cts.Token;
            _ = Task.Run(() => AcceptLoopAsync(listener, token));

            Log?.Invoke($"Sunucu başlatıldı. Port: {port}");
        }

        public void Stop()
        {
            if (_listener == null) return;

            _cts?.Cancel();
            _listener.Stop();
            _listener = null;
            _cts = null;

            List<ClientSession> sessions;
            lock (_sync)
            {
                sessions = _clients.Values.ToList();
                _clients.Clear();
            }

            // Soketleri kapat: istemcilerin okuma döngüleri kendiliğinden biter
            foreach (ClientSession session in sessions)
            {
                session.Dispose();
            }

            Log?.Invoke("Sunucu durduruldu.");
            ClientsChanged?.Invoke();
        }

        // ---------- Yönetici komutları (sunucu penceresinden) ----------

        /// <summary>Herkese "Duyuru" olarak sistem mesajı gönderir.</summary>
        public async Task AnnounceAsync(string text)
        {
            text = text.Trim();
            if (!IsRunning || text.Length == 0) return;

            if (text.Length > ChatLimits.MaxMessageLength) text = text[..ChatLimits.MaxMessageLength];
            Log?.Invoke($"Duyuru: {text}");
            await BroadcastAsync(ChatMessage.SystemNotice($"📢 Duyuru: {text}"));
        }

        /// <summary>Kullanıcıyı sohbetten çıkarır. Bulunamazsa false döner.</summary>
        public async Task<bool> KickAsync(string userName)
        {
            ClientSession? session;
            lock (_sync) _clients.TryGetValue(userName, out session);
            if (session == null) return false;

            await SafeSendAsync(session, ChatMessage.ErrorNotice("Sunucu yöneticisi tarafından sohbetten çıkarıldınız."));
            Log?.Invoke($"{session.UserName} sunucudan çıkarıldı.");
            await BroadcastAsync(ChatMessage.SystemNotice($"{session.UserName} sunucudan çıkarıldı."), except: session);

            // Soketi kapat: o istemcinin döngüsü biter, listeden çıkarılır ve kullanıcı listesi güncellenir
            session.Kicked = true;
            session.Dispose();
            return true;
        }

        // ---------- Bağlantı kabul ----------

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient tcp;
                try
                {
                    tcp = await listener.AcceptTcpClientAsync(token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                {
                    break; // sunucu durduruldu
                }
                catch (SocketException ex)
                {
                    if (token.IsCancellationRequested) break;
                    Log?.Invoke($"Bağlantı kabul hatası: {ex.Message}");
                    continue;
                }

                _ = HandleClientAsync(tcp, token); // her istemci ayrı async döngüde
            }
        }

        // ---------- Tek istemcinin yaşam döngüsü ----------

        private async Task HandleClientAsync(TcpClient tcp, CancellationToken token)
        {
            var session = new ClientSession(new ChatConnection(tcp));
            bool registered = false;

            try
            {
                // 1) İlk mesaj kullanıcı adını bildiren Join olmalı
                ChatMessage? first = await session.Connection.ReceiveAsync(token);
                string name = first?.From.Trim() ?? "";

                string? nameError = first == null || first.Type != MessageType.Join
                    ? "Geçersiz bağlantı isteği."
                    : ValidateUserName(name);

                if (nameError != null)
                {
                    await session.Connection.SendAsync(ChatMessage.ErrorNotice(nameError), token);
                    return;
                }

                lock (_sync)
                {
                    if (!_clients.ContainsKey(name))
                    {
                        session.UserName = name;
                        _clients[name] = session;
                        registered = true;
                    }
                }

                if (!registered)
                {
                    await session.Connection.SendAsync(
                        ChatMessage.ErrorNotice($"'{name}' kullanıcı adı zaten kullanılıyor."), token);
                    return;
                }

                Log?.Invoke($"{name} bağlandı ({session.EndPoint})");
                ClientsChanged?.Invoke();

                // 2) Yeni gelene sohbet geçmişini gönder, sonra herkese haber ver
                await SendHistoryAsync(session);
                await BroadcastAsync(ChatMessage.SystemNotice($"{name} sohbete katıldı."));
                await BroadcastUserListAsync();

                // 3) Bağlantı açık olduğu sürece mesajları dinle
                while (!token.IsCancellationRequested)
                {
                    ChatMessage? message = await session.Connection.ReceiveAsync(token);
                    if (message == null) break; // istemci bağlantıyı kapattı

                    await HandleMessageAsync(session, message);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // Bağlantı koptu, kullanıcı atıldı veya sunucu durduruldu: normal bir durum, aşağıda temizlenir.
            }
            finally
            {
                if (registered)
                {
                    bool removed;
                    lock (_sync)
                    {
                        // Sadece bu oturum hâlâ kayıtlıysa sil (aynı adla yeniden bağlanan yeni oturumu silme)
                        removed = _clients.TryGetValue(session.UserName, out ClientSession? current)
                                  && current == session
                                  && _clients.Remove(session.UserName);
                    }

                    if (removed) // sunucu durdurulurken zaten temizlendiyse tekrar bildirme
                    {
                        ClientsChanged?.Invoke();
                        if (!session.Kicked)
                        {
                            Log?.Invoke($"{session.UserName} ayrıldı.");
                            await BroadcastAsync(ChatMessage.SystemNotice($"{session.UserName} sohbetten ayrıldı."));
                        }
                        await BroadcastUserListAsync();
                    }
                }

                session.Dispose();
            }
        }

        /// <summary>Kullanıcı adı kurallarını kontrol eder. Geçerliyse null, değilse hata metni döner.</summary>
        private static string? ValidateUserName(string name)
        {
            if (name.Length == 0 || name.Length > ChatLimits.MaxUserNameLength)
                return $"Kullanıcı adı 1-{ChatLimits.MaxUserNameLength} karakter olmalı.";

            if (name.Any(char.IsControl))
                return "Kullanıcı adında geçersiz karakter var.";

            if (ReservedNames.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)))
                return $"'{name}' adı sistem tarafından kullanılıyor, başka bir ad seçin.";

            return null;
        }

        private async Task HandleMessageAsync(ClientSession sender, ChatMessage message)
        {
            // "Yazıyor..." bildirimi: metin içermez, sadece diğerlerine iletilir
            if (message.Type == MessageType.Typing)
            {
                await BroadcastAsync(ChatMessage.Typing(sender.UserName), except: sender);
                return;
            }

            if (message.Type is not (MessageType.Chat or MessageType.Private)) return; // istemci başka tür gönderemez

            string text = message.Text.Trim();
            if (text.Length == 0) return;

            if (text.Length > ChatLimits.MaxMessageLength)
            {
                await SafeSendAsync(sender, ChatMessage.ErrorNotice($"Mesaj en fazla {ChatLimits.MaxMessageLength} karakter olabilir."));
                return;
            }

            if (!sender.TryRegisterMessage(DateTime.Now))
            {
                await SafeSendAsync(sender, ChatMessage.ErrorNotice("Çok hızlı mesaj gönderiyorsunuz, birkaç saniye bekleyin."));
                return;
            }

            switch (message.Type)
            {
                case MessageType.Chat:
                    // Gönderen adını ve zamanı sunucu belirler: kimse başkası adına yazamaz.
                    var chat = ChatMessage.Chat(sender.UserName, text);
                    AddToHistory(chat);
                    Interlocked.Increment(ref _totalMessages);
                    Log?.Invoke($"{sender.UserName}: {text}");
                    await BroadcastAsync(chat);
                    break;

                case MessageType.Private:
                    ClientSession? target;
                    lock (_sync) _clients.TryGetValue(message.To, out target);

                    if (target == null)
                    {
                        await SafeSendAsync(sender, ChatMessage.ErrorNotice($"'{message.To}' çevrimiçi değil."));
                        break;
                    }

                    var privateMessage = ChatMessage.Private(sender.UserName, target.UserName, text);
                    Interlocked.Increment(ref _totalMessages);
                    await SafeSendAsync(target, privateMessage);
                    if (target != sender) await SafeSendAsync(sender, privateMessage); // gönderen de kendi mesajını görsün

                    // Gizlilik: özel mesajın içeriği sunucu günlüğüne yazılmaz ve geçmişe eklenmez
                    Log?.Invoke($"{sender.UserName} → {target.UserName} (özel mesaj)");
                    break;
            }
        }

        // ---------- Sohbet geçmişi ----------

        private void AddToHistory(ChatMessage message)
        {
            lock (_sync)
            {
                _history.Enqueue(message);
                while (_history.Count > ChatLimits.HistorySize) _history.Dequeue();
            }
        }

        private async Task SendHistoryAsync(ClientSession session)
        {
            List<ChatMessage> history;
            lock (_sync) history = _history.Select(m => m.AsHistory()).ToList();

            if (history.Count == 0) return;

            foreach (ChatMessage message in history)
            {
                await SafeSendAsync(session, message);
            }
            // Geçmişin bittiğini bildiren not da "geçmiş" olarak işaretlenir:
            // yeniden bağlanan istemci zaten gördüğü mesajları ve bu notu tekrar göstermez.
            ChatMessage endNotice = ChatMessage.SystemNotice($"Yukarıda sohbetin son {history.Count} mesajı var.");
            endNotice.IsHistory = true;
            await SafeSendAsync(session, endNotice);
        }

        // ---------- Gönderme yardımcıları ----------

        private async Task BroadcastAsync(ChatMessage message, ClientSession? except = null)
        {
            foreach (ClientSession client in GetClients())
            {
                if (client != except) await SafeSendAsync(client, message);
            }
        }

        private Task BroadcastUserListAsync()
        {
            var names = GetClients().Select(c => c.UserName);
            return BroadcastAsync(ChatMessage.UserListOf(names));
        }

        /// <summary>Gönderim hatası olursa (istemci kopmuş) yok say; o istemcinin döngüsü zaten kapanacak.</summary>
        private static async Task SafeSendAsync(ClientSession client, ChatMessage message)
        {
            try
            {
                await client.Connection.SendAsync(message);
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
            }
        }
    }
}
