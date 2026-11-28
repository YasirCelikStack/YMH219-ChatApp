using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChatApp.Shared
{
    /// <summary>Ağ üzerinden gönderilen mesajın türü.</summary>
    public enum MessageType
    {
        Join,      // istemci → sunucu: "bu kullanıcı adıyla katılıyorum"
        Chat,      // herkese açık mesaj
        Private,   // özel mesaj (tek kişiye)
        System,    // sunucu bildirimi ("Ali katıldı" vb.)
        UserList,  // sunucu → istemci: çevrimiçi kullanıcı listesi
        Error,     // sunucu → istemci: hata bildirimi
        Typing     // "yazıyor..." bildirimi (istemci → sunucu → diğer istemciler)
    }

    /// <summary>Sunucu ve istemcinin ortak kullandığı sınırlar.</summary>
    public static class ChatLimits
    {
        public const int MaxMessageLength = 500;
        public const int MaxUserNameLength = 20;
        public const int HistorySize = 50;          // sunucuda tutulan son mesaj sayısı
        public const int FloodMessageCount = 6;     // bu kadar mesaj...
        public const double FloodWindowSeconds = 4; // ...bu kadar saniyede gönderilirse yavaşlatılır
    }

    /// <summary>
    /// Sunucu ile istemci arasında taşınan tek mesaj.
    /// Ağda her mesaj tek satırlık JSON olarak gönderilir (satır sonu = mesaj sonu).
    /// </summary>
    public class ChatMessage
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            Converters = { new JsonStringEnumConverter() } // enum'lar "Chat" gibi okunur yazılsın
        };

        public MessageType Type { get; set; }
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string Text { get; set; } = "";
        public List<string> Users { get; set; } = new();
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>true ise mesaj, yeni katılan kullanıcıya gönderilen sohbet geçmişinden gelir.</summary>
        public bool IsHistory { get; set; }

        public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

        /// <summary>
        /// JSON satırını mesaja çevirir. Bozuk veri gelirse null döner (uygulama çökmez).
        /// Eksik (null) alanlar boş değerle doldurulur; böylece karşı taraf kötü niyetli olsa bile
        /// NullReferenceException oluşmaz.
        /// </summary>
        public static ChatMessage? FromJson(string json)
        {
            try
            {
                ChatMessage? message = JsonSerializer.Deserialize<ChatMessage>(json, JsonOptions);
                if (message == null || !Enum.IsDefined(message.Type)) return null;

                message.From ??= "";
                message.To ??= "";
                message.Text ??= "";
                message.Users ??= new List<string>();
                message.Users.RemoveAll(u => u == null);
                return message;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Geçmişten gönderilecek kopyası (orijinal değişmesin).</summary>
        public ChatMessage AsHistory() => new()
        {
            Type = Type,
            From = From,
            To = To,
            Text = Text,
            Timestamp = Timestamp,
            IsHistory = true
        };

        // ---------- Kolay oluşturma metotları (factory) ----------

        public static ChatMessage Join(string userName) =>
            new() { Type = MessageType.Join, From = userName };

        public static ChatMessage Chat(string from, string text) =>
            new() { Type = MessageType.Chat, From = from, Text = text };

        public static ChatMessage Private(string from, string to, string text) =>
            new() { Type = MessageType.Private, From = from, To = to, Text = text };

        public static ChatMessage SystemNotice(string text) =>
            new() { Type = MessageType.System, From = "Sunucu", Text = text };

        public static ChatMessage UserListOf(IEnumerable<string> users) =>
            new() { Type = MessageType.UserList, From = "Sunucu", Users = users.ToList() };

        public static ChatMessage ErrorNotice(string text) =>
            new() { Type = MessageType.Error, From = "Sunucu", Text = text };

        public static ChatMessage Typing(string from) =>
            new() { Type = MessageType.Typing, From = from };
    }
}
