using System.Text.Json;

namespace ChatApp.Client
{
    /// <summary>İstemcinin hatırladığı ayarlar: son sunucu, port, kullanıcı adı ve tema.</summary>
    public class ClientSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5000;
        public string UserName { get; set; } = "";
        public bool DarkTheme { get; set; }

        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YMH219-ChatApp", "istemci.json");

        /// <summary>Ayarları okur. Dosya yoksa veya bozuksa varsayılan ayarlar döner.</summary>
        public static ClientSettings Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new ClientSettings();
                ClientSettings settings = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(FilePath)) ?? new ClientSettings();
                settings.Host ??= "127.0.0.1";
                settings.UserName ??= "";
                if (settings.Port is < 1024 or > 65535) settings.Port = 5000;
                return settings;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return new ClientSettings();
            }
        }

        /// <summary>Ayarları kaydeder; yazılamazsa sessizce vazgeçer (önemli bir veri değil).</summary>
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
