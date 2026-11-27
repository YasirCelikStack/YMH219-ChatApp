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
        Error      // sunucu → istemci: hata bildirimi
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

        public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

        /// <summary>JSON satırını mesaja çevirir. Bozuk veri gelirse null döner (uygulama çökmez).</summary>
        public static ChatMessage? FromJson(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<ChatMessage>(json, JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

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
    }
}
