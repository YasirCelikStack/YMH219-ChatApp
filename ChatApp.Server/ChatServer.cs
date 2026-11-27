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
        private const int MaxUserNameLength = 20;

        private TcpListener? _listener;
        private CancellationTokenSource? _cts;

        // Kullanıcı adı → oturum. Büyük/küçük harf farkı yok sayılır ("ali" ile "Ali" aynı kişi).
        private readonly Dictionary<string, ClientSession> _clients = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new();

        public bool IsRunning => _listener != null;
        public int Port { get; private set; }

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

                if (first == null || first.Type != MessageType.Join || name.Length == 0 || name.Length > MaxUserNameLength)
                {
                    await session.Connection.SendAsync(
                        ChatMessage.ErrorNotice($"Geçersiz kullanıcı adı (1-{MaxUserNameLength} karakter olmalı)."), token);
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
                await BroadcastAsync(ChatMessage.SystemNotice($"{name} sohbete katıldı."));
                await BroadcastUserListAsync();

                // 2) Bağlantı açık olduğu sürece mesajları dinle
                while (!token.IsCancellationRequested)
                {
                    ChatMessage? message = await session.Connection.ReceiveAsync(token);
                    if (message == null) break; // istemci bağlantıyı kapattı

                    await HandleMessageAsync(session, message);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // Bağlantı koptu veya sunucu durduruldu: normal bir durum, aşağıda temizlenir.
            }
            finally
            {
                if (registered)
                {
                    bool removed;
                    lock (_sync) removed = _clients.Remove(session.UserName);

                    if (removed) // sunucu durdurulurken zaten temizlendiyse tekrar bildirme
                    {
                        Log?.Invoke($"{session.UserName} ayrıldı.");
                        ClientsChanged?.Invoke();
                        await BroadcastAsync(ChatMessage.SystemNotice($"{session.UserName} sohbetten ayrıldı."));
                        await BroadcastUserListAsync();
                    }
                }

                session.Dispose();
            }
        }

        private async Task HandleMessageAsync(ClientSession sender, ChatMessage message)
        {
            string text = message.Text.Trim();
            if (text.Length == 0) return;

            switch (message.Type)
            {
                case MessageType.Chat:
                    // Gönderen adını ve zamanı sunucu belirler: kimse başkası adına yazamaz.
                    Log?.Invoke($"{sender.UserName}: {text}");
                    await BroadcastAsync(ChatMessage.Chat(sender.UserName, text));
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
                    await SafeSendAsync(target, privateMessage);
                    if (target != sender) await SafeSendAsync(sender, privateMessage); // gönderen de kendi mesajını görsün

                    // Gizlilik: özel mesajın içeriği sunucu günlüğüne yazılmaz
                    Log?.Invoke($"{sender.UserName} → {target.UserName} (özel mesaj)");
                    break;
            }
        }

        // ---------- Gönderme yardımcıları ----------

        private async Task BroadcastAsync(ChatMessage message)
        {
            foreach (ClientSession client in GetClients())
            {
                await SafeSendAsync(client, message);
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
