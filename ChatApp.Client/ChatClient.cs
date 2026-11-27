using System.Net.Sockets;
using ChatApp.Shared;

namespace ChatApp.Client
{
    /// <summary>
    /// Sunucuya bağlanan, mesaj gönderen ve gelen mesajları olay (event) olarak bildiren istemci.
    /// Form ağ ayrıntılarını bilmez; sadece bu sınıfın metotlarını ve olaylarını kullanır.
    /// </summary>
    public sealed class ChatClient
    {
        private ChatConnection? _connection;
        private CancellationTokenSource? _cts;

        public string UserName { get; private set; } = "";
        public bool IsConnected => _connection != null;

        /// <summary>Sunucudan bir mesaj geldi.</summary>
        public event Action<ChatMessage>? MessageReceived;

        /// <summary>Bağlantı kapandı (sebep metniyle).</summary>
        public event Action<string>? Disconnected;

        /// <summary>
        /// Sunucuya bağlanır ve kullanıcı adını bildirir.
        /// Sunucu yoksa SocketException, 5 sn içinde cevap gelmezse OperationCanceledException fırlatır.
        /// </summary>
        public async Task ConnectAsync(string host, int port, string userName)
        {
            if (IsConnected) throw new InvalidOperationException("Zaten bağlısınız.");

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

        public void Disconnect()
        {
            _cts?.Cancel();
            _connection?.Dispose(); // okuma döngüsü sonlanır ve Disconnected olayı tetiklenir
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

                    MessageReceived?.Invoke(message);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
                reason = token.IsCancellationRequested ? "Bağlantı kesildi." : $"Bağlantı koptu: {ex.Message}";
            }
            finally
            {
                if (token.IsCancellationRequested) reason = "Bağlantı kesildi.";

                if (_connection == connection)
                {
                    _connection = null;
                    _cts = null;
                }
                connection.Dispose();
                Disconnected?.Invoke(reason);
            }
        }
    }
}
