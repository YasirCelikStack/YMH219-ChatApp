using ChatApp.Shared;

namespace ChatApp.Server
{
    /// <summary>Sunucuya bağlı tek bir istemcinin bilgileri.</summary>
    public sealed class ClientSession : IDisposable
    {
        public ChatConnection Connection { get; }
        public string UserName { get; set; } = "";
        public string EndPoint => Connection.RemoteEndPoint;
        public DateTime ConnectedAt { get; } = DateTime.Now;

        public ClientSession(ChatConnection connection)
        {
            Connection = connection;
        }

        public void Dispose() => Connection.Dispose();
    }
}
