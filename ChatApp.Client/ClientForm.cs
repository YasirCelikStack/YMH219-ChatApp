using System.Net.Sockets;
using ChatApp.Shared;

namespace ChatApp.Client
{
    /// <summary>İstemci penceresi: bağlan/kes, mesaj listesi, çevrimiçi kullanıcılar, özel mesaj, geçmişi kaydet.</summary>
    public class ClientForm : Form
    {
        private const string EveryoneOption = "Herkes";

        private readonly ChatClient _client = new();

        // Bağlantı alanları
        private readonly TextBox _txtHost = new() { Text = "127.0.0.1", Width = 110 };
        private readonly NumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Value = 5000, Width = 70 };
        private readonly TextBox _txtUserName = new() { Width = 110, MaxLength = 20, PlaceholderText = "Kullanıcı adı" };
        private readonly Button _btnConnect = new() { Text = "Bağlan", Width = 80, Height = 27 };
        private readonly Button _btnDisconnect = new() { Text = "Bağlantıyı Kes", Width = 105, Height = 27, Enabled = false };
        private readonly Label _lblStatus = new() { AutoSize = true, Margin = new Padding(10, 7, 0, 0) };

        // Mesajlar ve kullanıcılar
        private readonly RichTextBox _rtbMessages = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.White,
            Font = new Font("Segoe UI", 10)
        };
        private readonly ListBox _lstUsers = new() { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10) };

        // Gönderme alanı
        private readonly ComboBox _cmbRecipient = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        private readonly TextBox _txtMessage = new() { Width = 330, MaxLength = 500, Enabled = false };
        private readonly Button _btnSend = new() { Text = "Gönder", Width = 80, Height = 27, Enabled = false };
        private readonly Button _btnSaveHistory = new() { Text = "Geçmişi Kaydet", Width = 110, Height = 27 };

        public ClientForm()
        {
            Text = "Chat İstemcisi - YMH219";
            Size = new Size(820, 560);
            MinimumSize = new Size(720, 420);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();

            _btnConnect.Click += BtnConnect_Click;
            _btnDisconnect.Click += (s, e) => _client.Disconnect();
            _btnSend.Click += async (s, e) => await SendCurrentMessageAsync();
            _btnSaveHistory.Click += BtnSaveHistory_Click;
            _txtMessage.KeyDown += TxtMessage_KeyDown;
            _lstUsers.DoubleClick += LstUsers_DoubleClick;
            FormClosing += (s, e) => _client.Disconnect();

            // İstemci olayları arka plandan gelebilir → arayüz iş parçacığına aktar
            _client.MessageReceived += message => RunOnUi(() => HandleMessage(message));
            _client.Disconnected += reason => RunOnUi(() => OnDisconnected(reason));

            UpdateUserList(Array.Empty<string>());
            SetConnectedState(false);
        }

        private void BuildUi()
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6) };
            top.Controls.Add(MakeLabel("Sunucu:"));
            top.Controls.Add(_txtHost);
            top.Controls.Add(MakeLabel("Port:"));
            top.Controls.Add(_numPort);
            top.Controls.Add(MakeLabel("Ad:"));
            top.Controls.AddRange(new Control[] { _txtUserName, _btnConnect, _btnDisconnect, _lblStatus });

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(6) };
            bottom.Controls.Add(MakeLabel("Alıcı:"));
            bottom.Controls.AddRange(new Control[] { _cmbRecipient, _txtMessage, _btnSend, _btnSaveHistory });

            var usersPanel = new Panel { Dock = DockStyle.Right, Width = 170, Padding = new Padding(6, 0, 6, 0) };
            usersPanel.Controls.Add(_lstUsers);
            usersPanel.Controls.Add(new Label
            {
                Text = "Çevrimiçi (çift tık: özel mesaj)",
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            });

            // Dock sırası: Fill önce, kenarlar sonra
            Controls.Add(_rtbMessages);
            Controls.Add(usersPanel);
            Controls.Add(bottom);
            Controls.Add(top);
        }

        private static Label MakeLabel(string text) =>
            new() { Text = text, AutoSize = true, Margin = new Padding(6, 7, 2, 0) };

        // ---------- Bağlantı ----------

        private async void BtnConnect_Click(object? sender, EventArgs e)
        {
            string host = _txtHost.Text.Trim();
            string userName = _txtUserName.Text.Trim();

            if (host.Length == 0 || userName.Length == 0)
            {
                MessageBox.Show("Sunucu adresi ve kullanıcı adı boş olamaz.", "Bilgi",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _btnConnect.Enabled = false;
            SetStatus("● Bağlanıyor...", Color.DarkOrange);

            try
            {
                await _client.ConnectAsync(host, (int)_numPort.Value, userName);
                SetConnectedState(true);
                AppendLine($"[{DateTime.Now:HH:mm:ss}] * {host}:{_numPort.Value} adresine '{userName}' olarak bağlanıldı.", Color.Gray, italic: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException or ArgumentException)
            {
                string detail = ex is OperationCanceledException
                    ? "Sunucu 5 saniye içinde cevap vermedi."
                    : ex.Message;

                SetConnectedState(false);
                MessageBox.Show($"Sunucuya bağlanılamadı. Sunucunun çalıştığından ve adresin doğru olduğundan emin olun.\n\n{detail}",
                    "Bağlantı hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnDisconnected(string reason)
        {
            SetConnectedState(false);
            UpdateUserList(Array.Empty<string>());
            AppendLine($"[{DateTime.Now:HH:mm:ss}] * {reason}", Color.Gray, italic: true);
        }

        private void SetConnectedState(bool connected)
        {
            _btnConnect.Enabled = !connected;
            _btnDisconnect.Enabled = connected;
            _txtHost.Enabled = !connected;
            _numPort.Enabled = !connected;
            _txtUserName.Enabled = !connected;
            _txtMessage.Enabled = connected;
            _btnSend.Enabled = connected;
            _cmbRecipient.Enabled = connected;

            if (connected)
            {
                SetStatus($"● Bağlı ({_client.UserName})", Color.Green);
                _txtMessage.Focus();
            }
            else
            {
                SetStatus("● Bağlı değil", Color.Gray);
            }
        }

        // ---------- Mesaj gönderme ----------

        private async void TxtMessage_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;

            e.SuppressKeyPress = true; // "ding" sesini ve yeni satırı engelle
            await SendCurrentMessageAsync();
        }

        private async Task SendCurrentMessageAsync()
        {
            string text = _txtMessage.Text.Trim();
            if (text.Length == 0 || !_client.IsConnected) return;

            string? recipient = _cmbRecipient.SelectedItem as string;
            string? privateTo = recipient == null || recipient == EveryoneOption ? null : recipient;

            try
            {
                await _client.SendAsync(text, privateTo);
                _txtMessage.Clear();
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                MessageBox.Show($"Mesaj gönderilemedi:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LstUsers_DoubleClick(object? sender, EventArgs e)
        {
            if (_lstUsers.SelectedItem is string user && user != _client.UserName)
            {
                _cmbRecipient.SelectedItem = user;
                _txtMessage.Focus();
            }
        }

        // ---------- Gelen mesajlar ----------

        private void HandleMessage(ChatMessage message)
        {
            string time = message.Timestamp.ToString("HH:mm:ss");

            switch (message.Type)
            {
                case MessageType.Chat:
                    bool mine = message.From == _client.UserName;
                    AppendLine($"[{time}] {message.From}: {message.Text}", mine ? Color.RoyalBlue : Color.Black, bold: mine);
                    break;

                case MessageType.Private:
                    AppendLine($"[{time}] (Özel) {message.From} → {message.To}: {message.Text}", Color.Purple);
                    break;

                case MessageType.System:
                    AppendLine($"[{time}] * {message.Text}", Color.Gray, italic: true);
                    break;

                case MessageType.Error:
                    AppendLine($"[{time}] Hata: {message.Text}", Color.Red, bold: true);
                    break;

                case MessageType.UserList:
                    UpdateUserList(message.Users);
                    break;
            }
        }

        private void UpdateUserList(IEnumerable<string> users)
        {
            string? previousRecipient = _cmbRecipient.SelectedItem as string;

            _lstUsers.Items.Clear();
            _cmbRecipient.Items.Clear();
            _cmbRecipient.Items.Add(EveryoneOption);

            foreach (string user in users)
            {
                _lstUsers.Items.Add(user);
                if (user != _client.UserName) _cmbRecipient.Items.Add(user); // kendine özel mesaj seçeneği gösterme
            }

            // Önceki seçili alıcı hâlâ çevrimiçiyse seçili kalsın
            _cmbRecipient.SelectedItem = previousRecipient != null && _cmbRecipient.Items.Contains(previousRecipient)
                ? previousRecipient
                : EveryoneOption;
        }

        private void AppendLine(string text, Color color, bool bold = false, bool italic = false)
        {
            FontStyle style = (bold ? FontStyle.Bold : FontStyle.Regular) | (italic ? FontStyle.Italic : FontStyle.Regular);

            _rtbMessages.SelectionStart = _rtbMessages.TextLength;
            _rtbMessages.SelectionLength = 0;
            _rtbMessages.SelectionColor = color;
            _rtbMessages.SelectionFont = new Font(_rtbMessages.Font, style);
            _rtbMessages.AppendText(text + Environment.NewLine);
            _rtbMessages.ScrollToCaret();
        }

        // ---------- Geçmişi kaydet ----------

        private void BtnSaveHistory_Click(object? sender, EventArgs e)
        {
            if (_rtbMessages.TextLength == 0)
            {
                MessageBox.Show("Kaydedilecek mesaj yok.", "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Filter = "Metin dosyası (*.txt)|*.txt",
                FileName = $"sohbet_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dialog.ShowDialog() != DialogResult.OK) return;

            try
            {
                File.WriteAllText(dialog.FileName, _rtbMessages.Text, System.Text.Encoding.UTF8);
                MessageBox.Show("Sohbet geçmişi kaydedildi.", "Kaydedildi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show($"Dosya kaydedilemedi:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- Yardımcılar ----------

        private void SetStatus(string text, Color color)
        {
            _lblStatus.Text = text;
            _lblStatus.ForeColor = color;
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch (InvalidOperationException) { }
            }
            else
            {
                action();
            }
        }
    }
}
