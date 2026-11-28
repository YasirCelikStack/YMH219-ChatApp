using ChatApp.Shared;

namespace ChatApp.Server
{
    /// <summary>Sunucuya bağlı tek bir istemcinin bilgileri.</summary>
    public sealed class ClientSession : IDisposable
    {
        // Son mesajların zamanları: çok hızlı mesaj gönderen (flood) istemciyi yavaşlatmak için
        private readonly Queue<DateTime> _recentMessages = new();

        public ChatConnection Connection { get; }
        public string UserName { get; set; } = "";
        public string EndPoint => Connection.RemoteEndPoint;
        public DateTime ConnectedAt { get; } = DateTime.Now;

        /// <summary>Bu istemcinin gönderdiği mesaj sayısı (sunucu penceresinde gösterilir).</summary>
        public int MessageCount { get; private set; }

        /// <summary>Yönetici tarafından atıldı mı? (Atılınca ayrıca "ayrıldı" bildirimi gönderilmez.)</summary>
        public bool Kicked { get; set; }

        public ClientSession(ChatConnection connection)
        {
            Connection = connection;
        }

        /// <summary>
        /// Yeni bir mesaj kaydeder. Son birkaç saniyede sınırdan fazla mesaj gönderildiyse false döner
        /// (mesaj dağıtılmaz, kullanıcı uyarılır).
        /// </summary>
        public bool TryRegisterMessage(DateTime now)
        {
            while (_recentMessages.Count > 0 && (now - _recentMessages.Peek()).TotalSeconds > ChatLimits.FloodWindowSeconds)
            {
                _recentMessages.Dequeue();
            }

            if (_recentMessages.Count >= ChatLimits.FloodMessageCount) return false;

            _recentMessages.Enqueue(now);
            MessageCount++;
            return true;
        }

        public void Dispose() => Connection.Dispose();
    }
}
