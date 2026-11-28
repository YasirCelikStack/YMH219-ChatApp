using System.Net.Sockets;
using ChatApp.Shared;

namespace ChatApp.Client
{
    /// <summary>
    /// Sunucuya bağlanan, mesaj gönderen ve gelen mesajları olay (event) olarak bildiren istemci.
    /// Bağlantı beklenmedik şekilde koparsa birkaç kez otomatik yeniden bağlanmayı dener.
    /// Form ağ ayrıntılarını bilmez; sadece bu sınıfın metotlarını ve olaylarını kullanır.
    /// </summary>
    public sealed class ChatClient
    {
        public const int MaxReconnectAttempts = 5;
        private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(3);

        private ChatConnection? _connection;
        private CancellationTokenSource? _cts;          // o anki bağlantının dinleme döngüsü için
        private CancellationTokenSource? _reconnectCts; // yeniden bağlanma denemelerini durdurmak için
        private bool _serverRejected;                   // sunucu hata gönderip kapattıysa (ad alınmış, atıldı) yeniden deneme

        private string _host = "";
        private int _port;

        public string UserName { get; private set; } = "";
        public bool IsConnected => _connection != null;
        public bool IsReconnecting => _reconnectCts != null;

        /// <summary>Bağlantı koptuğunda otomatik yeniden bağlanılsın mı?</summary>
        public bool AutoReconnect { get; set; } = true;

        /// <summary>Sunucudan bir mesaj geldi.</summary>
        public event Action<ChatMessage>? MessageReceived;

        /// <summary>Bağlantı tamamen kapandı (sebep metniyle). Yeniden bağlanma denenmeyecek.</summary>
        public event Action<string>? Disconnected;

        /// <summary>Bağlantı koptu, yeniden bağlanma deneniyor: (deneme no, en fazla deneme).</summary>
        public event Action<int, int>? Reconnecting;

        /// <summary>Kopan bağlantı yeniden kuruldu.</summary>
        public event Action? Reconnected;

        /// <summary>
        /// Sunucuya bağlanır ve kullanıcı adını bildirir.
        /// Sunucu yoksa SocketException, 5 sn içinde cevap gelmezse OperationCanceledException fırlatır.
        /// </summary>
        public async Task ConnectAsync(string host, int port, string userName)
        {
            if (IsConnected) throw new InvalidOperationException("Zaten bağlısınız.");

            StopReconnecting();
            await OpenConnectionAsync(host, port, userName);
            _host = host;
            _port = port;
        }

        private async Task OpenConnectionAsync(string host, int port, string userName)
        {
            var tcp = new TcpClient();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await tcp.ConnectAsync(host, port, timeout.Token);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }

            var connection = new ChatConnection(tcp);
            try
            {
                await connection.SendAsync(ChatMessage.Join(userName));
            }
            catch
            {
                connection.Dispose();
                throw;
            }

            _connection = connection;
            _cts = new CancellationTokenSource();
            _serverRejected = false;
            UserName = userName;

            _ = ReceiveLoopAsync(connection, _cts.Token); // gelen mesajları arka planda dinle
        }

        public async Task SendAsync(string text, string? privateTo = null)
        {
            ChatConnection connection = _connection ?? throw new InvalidOperationException("Sunucuya bağlı değilsiniz.");

            ChatMessage message = privateTo == null
                ? ChatMessage.Chat(UserName, text)
                : ChatMessage.Private(UserName, privateTo, text);

            await connection.SendAsync(message);
        }

        /// <summary>"Yazıyor..." bildirimi gönderir. Hata olursa sessizce yok sayılır (önemli bir mesaj değil).</summary>
        public async Task SendTypingAsync()
        {
            ChatConnection? connection = _connection;
            if (connection == null) return;

            try
            {
                await connection.SendAsync(ChatMessage.Typing(UserName));
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
            }
        }

        /// <summary>Kullanıcı isteğiyle bağlantıyı keser (yeniden bağlanma denenmez).</summary>
        public void Disconnect()
        {
            bool wasReconnecting = IsReconnecting;
            StopReconnecting();

            _cts?.Cancel();
            _connection?.Dispose(); // okuma döngüsü sonlanır ve Disconnected olayı tetiklenir

            if (wasReconnecting && _connection == null)
            {
                Disconnected?.Invoke("Yeniden bağlanma iptal edildi.");
            }
        }

        private void StopReconnecting()
        {
            _reconnectCts?.Cancel();
            _reconnectCts = null;
        }

        private async Task ReceiveLoopAsync(ChatConnection connection, CancellationToken token)
        {
            string reason = "Sunucu bağlantıyı kapattı.";
            try
            {
                while (!token.IsCancellationRequested)
                {
                    ChatMessage? message = await connection.ReceiveAsync(token);
                    if (message == null) break;

                    // Sunucu hata gönderip bağlantıyı kapatırsa (ad alınmış, atıldı) tekrar denemenin anlamı yok
                    if (message.Type == MessageType.Error) _serverRejected = true;
                    else if (message.Type is MessageType.Chat or MessageType.UserList) _serverRejected = false;

                    MessageReceived?.Invoke(message);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
                reason = token.IsCancellationRequested ? "Bağlantı kesildi." : $"Bağlantı koptu: {ex.Message}";
            }
            finally
            {
                bool userRequested = token.IsCancellationRequested;
                if (userRequested) reason = "Bağlantı kesildi.";

                if (_connection == connection)
                {
                    _connection = null;
                    _cts = null;
                }
                connection.Dispose();

                if (!userRequested && AutoReconnect && !_serverRejected && _host.Length > 0)
                {
                    _ = ReconnectLoopAsync(reason);
                }
                else
                {
                    Disconnected?.Invoke(reason);
                }
            }
        }

        /// <summary>Kopan bağlantıyı birkaç saniye arayla yeniden kurmayı dener.</summary>
        private async Task ReconnectLoopAsync(string originalReason)
        {
            var cts = new CancellationTokenSource();
            _reconnectCts = cts;

            for (int attempt = 1; attempt <= MaxReconnectAttempts; attempt++)
            {
                Reconnecting?.Invoke(attempt, MaxReconnectAttempts);

                try
                {
                    await Task.Delay(ReconnectDelay, cts.Token);
                    await OpenConnectionAsync(_host, _port, UserName);

                    if (_reconnectCts == cts) _reconnectCts = null;
                    Reconnected?.Invoke();
                    return;
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    return; // kullanıcı vazgeçti (Disconnect zaten bildirdi)
                }
                catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
                {
                    // sunucu hâlâ yok: bir sonraki denemeye geç
                }
            }

            if (_reconnectCts == cts) _reconnectCts = null;
            Disconnected?.Invoke($"{originalReason} {MaxReconnectAttempts} denemede yeniden bağlanılamadı.");
        }
    }
}
