using System.Net.Sockets;
using System.Text;

namespace ChatApp.Shared
{
    /// <summary>
    /// Tek bir TCP bağlantısı üzerinden ChatMessage gönderip almayı sağlar.
    /// Hem sunucu (her istemci için bir tane) hem istemci bu sınıfı kullanır.
    /// NetworkStream'i StreamReader/StreamWriter ile sarar; her mesaj bir satırdır.
    /// </summary>
    public sealed class ChatConnection : IDisposable
    {
        private readonly TcpClient _client;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;

        // Aynı anda iki yerden yazılırsa satırlar birbirine karışmasın diye yazma kilidi
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private bool _disposed;

        /// <summary>Bundan uzun satırlar (bozuk veya kötü niyetli veri) yok sayılır.</summary>
        private const int MaxLineLength = 16 * 1024;

        /// <summary>Karşı tarafın adresi (ör. 127.0.0.1:52344).</summary>
        public string RemoteEndPoint { get; }

        public ChatConnection(TcpClient client)
        {
            _client = client;
            NetworkStream stream = client.GetStream();

            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false); // Türkçe karakterler için UTF-8
            _reader = new StreamReader(stream, utf8);
            _writer = new StreamWriter(stream, utf8) { AutoFlush = true, NewLine = "\n" };

            RemoteEndPoint = client.Client.RemoteEndPoint?.ToString() ?? "?";
        }

        public async Task SendAsync(ChatMessage message, CancellationToken cancellationToken = default)
        {
            await _writeLock.WaitAsync(cancellationToken);
            try
            {
                await _writer.WriteLineAsync(message.ToJson().AsMemory(), cancellationToken);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        /// <summary>
        /// Bir sonraki mesajı bekler. Karşı taraf bağlantıyı kapatırsa null döner.
        /// Bozuk (JSON olmayan) satırlar atlanır.
        /// </summary>
        public async Task<ChatMessage?> ReceiveAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                string? line = await _reader.ReadLineAsync(cancellationToken);
                if (line == null) return null;          // bağlantı kapandı
                if (line.Length == 0 || line.Length > MaxLineLength) continue;

                ChatMessage? message = ChatMessage.FromJson(line);
                if (message != null) return message;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // Bağlantı zaten kopmuşsa kapatırken hata atabilir; yok sayıyoruz.
            try { _writer.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
            try { _reader.Dispose(); } catch (IOException) { }
            _client.Dispose();
            _writeLock.Dispose();
        }
    }
}
