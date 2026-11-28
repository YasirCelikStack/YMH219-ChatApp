using System.Net.Sockets;
using System.Runtime.InteropServices;
using ChatApp.Shared;

namespace ChatApp.Client
{
    /// <summary>
    /// İstemci penceresi: üstte bağlantı çubuğu, ortada mesaj balonları, sağda çevrimiçi kullanıcılar,
    /// altta "yazıyor..." göstergesi ve mesaj yazma alanı (alıcı, emoji, gönder).
    /// </summary>
    public class ClientForm : Form
    {
        private const string EveryoneOption = "Herkes";
        private const string WindowTitle = "Sohbet - YMH219";
        private static readonly TimeSpan TypingSendInterval = TimeSpan.FromSeconds(2);   // en fazla 2 sn'de bir "yazıyor" gönder
        private static readonly TimeSpan TypingShowDuration = TimeSpan.FromSeconds(3.5); // bu süre bildirim gelmezse "yazıyor" silinir

        private static readonly string[] Emojis =
        {
            "😀", "😂", "😊", "😍", "😎", "🤔", "😢", "😡",
            "👍", "👎", "👏", "🙏", "💪", "🔥", "🎉", "❤️",
            "✅", "❌", "⭐", "☕", "📚", "💻", "⚽", "👋"
        };

        private readonly ChatClient _client = new();
        private readonly ClientSettings _settings = ClientSettings.Load();
        private ChatTheme _theme;

        // "Yazıyor..." durumu: kullanıcı adı → son bildirim zamanı
        private readonly Dictionary<string, DateTime> _typingUsers = new();
        private readonly System.Windows.Forms.Timer _typingTimer = new() { Interval = 400 };
        private DateTime _lastTypingSent = DateTime.MinValue;
        private int _typingDots;

        // Pencere arka plandayken gelen okunmamış mesaj sayısı
        private int _unread;

        // Yeniden bağlanınca sunucu geçmişi tekrar gönderir: zaten gösterilenler tekrar eklenmesin
        private readonly HashSet<string> _shownMessageKeys = new();
        private bool _historyShownThisConnection;

        // ---------- Üst çubuk ----------
        private readonly Panel _header = new() { Dock = DockStyle.Top, Height = 58, Padding = new Padding(14, 12, 14, 10) };
        private readonly Label _lblTitle = new() { Text = "💬 Sohbet", AutoSize = true, Font = new Font("Segoe UI", 14, FontStyle.Bold), Margin = new Padding(0, 2, 16, 0) };
        private readonly TextBox _txtHost = new() { Width = 120, Font = new Font("Segoe UI", 10), PlaceholderText = "Sunucu adresi", Margin = new Padding(0, 4, 6, 0) };
        private readonly NumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Value = 5000, Width = 70, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 4, 6, 0) };
        private readonly TextBox _txtUserName = new() { Width = 130, MaxLength = ChatLimits.MaxUserNameLength, Font = new Font("Segoe UI", 10), PlaceholderText = "Kullanıcı adı", Margin = new Padding(0, 4, 8, 0) };
        private readonly Button _btnConnect = new() { Text = "Bağlan", Width = 90, Height = 32 };
        private readonly Button _btnDisconnect = new() { Text = "Bağlantıyı Kes", Width = 120, Height = 32, Enabled = false };
        private readonly Label _lblStatus = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(10, 9, 0, 0) };
        private readonly Button _btnTheme = new() { Text = "🌙", Width = 40, Height = 32, Dock = DockStyle.Right };

        // ---------- Orta: mesajlar ve kullanıcılar ----------
        private readonly MessageView _messages = new() { Dock = DockStyle.Fill };
        private readonly ContextMenuStrip _messageMenu = new();
        private readonly Panel _usersPanel = new() { Dock = DockStyle.Right, Width = 220 };
        private readonly Label _lblUsers = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        private readonly UserListView _lstUsers = new() { Dock = DockStyle.Fill };

        // ---------- Alt: yazıyor + mesaj yazma ----------
        private readonly Label _lblTyping = new() { Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(16, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9, FontStyle.Italic) };
        private readonly Panel _composer = new() { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(12, 10, 12, 10) };
        private readonly ComboBox _cmbRecipient = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 6, 8, 0) };
        private readonly Panel _messageBox = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 9, 12, 6), Margin = new Padding(0, 0, 8, 0) };
        private readonly TextBox _txtMessage = new() { Dock = DockStyle.Fill, MaxLength = ChatLimits.MaxMessageLength, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 11), PlaceholderText = "Mesaj yazın...", Enabled = false };
        private readonly Button _btnEmoji = new() { Text = "😊", Dock = DockStyle.Fill, Font = new Font("Segoe UI Emoji", 12), Margin = new Padding(0, 0, 8, 0), Enabled = false };
        private readonly Button _btnSend = new() { Text = "Gönder  ➤", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = new Padding(0, 0, 8, 0), Enabled = false };
        private readonly Button _btnSaveHistory = new() { Text = "💾", Dock = DockStyle.Fill, Font = new Font("Segoe UI Emoji", 11), Margin = new Padding(0) };
        private readonly ContextMenuStrip _emojiMenu = new() { LayoutStyle = ToolStripLayoutStyle.Table, ShowImageMargin = false };
        private readonly ToolTip _toolTip = new();

        public ClientForm()
        {
            _theme = _settings.DarkTheme ? ChatTheme.Dark : ChatTheme.Light;

            Text = WindowTitle;
            Font = new Font("Segoe UI", 9.75f);
            Size = new Size(1000, 680);
            MinimumSize = new Size(820, 480);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();
            WireEvents();

            _txtHost.Text = _settings.Host;
            _numPort.Value = _settings.Port;
            _txtUserName.Text = _settings.UserName;

            UpdateUserList(Array.Empty<string>());
            SetConnectedState(false);
            ApplyTheme();
        }

        // =====================================================================
        // Arayüz kurulumu
        // =====================================================================

        private void BuildUi()
        {
            var headerFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            headerFlow.Controls.AddRange(new Control[] { _lblTitle, _txtHost, _numPort, _txtUserName, _btnConnect, _btnDisconnect, _lblStatus });
            _btnConnect.Margin = new Padding(0, 0, 6, 0);
            _btnDisconnect.Margin = new Padding(0, 0, 6, 0);
            _header.Controls.Add(headerFlow);
            _header.Controls.Add(_btnTheme);
            _toolTip.SetToolTip(_btnTheme, "Koyu / açık tema");
            _header.Paint += (s, e) => BottomLine(e.Graphics, _header);

            _usersPanel.Controls.Add(_lstUsers);
            _usersPanel.Controls.Add(_lblUsers);
            _usersPanel.Paint += (s, e) =>
            {
                using var pen = new Pen(_theme.Border);
                e.Graphics.DrawLine(pen, 0, 0, 0, _usersPanel.Height);
            };
            _usersPanel.Padding = new Padding(1, 0, 0, 0);

            // Mesaj yazma satırı: Alıcı | [ mesaj kutusu ] | 😊 | Gönder | 💾
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _messageBox.Controls.Add(_txtMessage);
            _messageBox.Paint += (s, e) => RoundedBorder(e.Graphics, _messageBox);
            row.Controls.Add(_cmbRecipient, 0, 0);
            row.Controls.Add(_messageBox, 1, 0);
            row.Controls.Add(_btnEmoji, 2, 0);
            row.Controls.Add(_btnSend, 3, 0);
            row.Controls.Add(_btnSaveHistory, 4, 0);
            _composer.Controls.Add(row);
            _composer.Paint += (s, e) =>
            {
                using var pen = new Pen(_theme.Border);
                e.Graphics.DrawLine(pen, 0, 0, _composer.Width, 0);
            };
            _toolTip.SetToolTip(_btnSaveHistory, "Sohbet geçmişini .txt olarak kaydet");
            _toolTip.SetToolTip(_btnEmoji, "Emoji ekle");
            _toolTip.SetToolTip(_cmbRecipient, "Mesajın kime gideceği (Herkes veya özel mesaj)");

            // Emoji menüsü: 8 sütunlu tablo
            ((TableLayoutSettings)_emojiMenu.LayoutSettings).ColumnCount = 8;
            foreach (string emoji in Emojis)
            {
                var item = new ToolStripMenuItem(emoji) { Font = new Font("Segoe UI Emoji", 14), AutoSize = false, Size = new Size(40, 36), Padding = new Padding(0) };
                item.Click += (s, e) => InsertEmoji(emoji);
                _emojiMenu.Items.Add(item);
            }

            _messageMenu.Items.Add("Mesajı kopyala", null, (s, e) => CopyMessageUnderMouse());
            _messages.ContextMenuStrip = _messageMenu;

            // Dock sırası: Fill önce, kenarlar sonra
            Controls.Add(_messages);
            Controls.Add(_usersPanel);
            Controls.Add(_lblTyping);
            Controls.Add(_composer);
            Controls.Add(_header);
        }

        private void WireEvents()
        {
            _btnConnect.Click += BtnConnect_Click;
            _btnDisconnect.Click += (s, e) => _client.Disconnect();
            _btnSend.Click += async (s, e) => await SendCurrentMessageAsync();
            _btnSaveHistory.Click += BtnSaveHistory_Click;
            _btnEmoji.Click += (s, e) => _emojiMenu.Show(_btnEmoji, new Point(0, -_emojiMenu.PreferredSize.Height));
            _btnTheme.Click += (s, e) => ToggleTheme();
            _txtMessage.KeyDown += TxtMessage_KeyDown;
            _txtMessage.TextChanged += TxtMessage_TextChanged;
            _txtUserName.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if (_btnConnect.Enabled) _btnConnect.PerformClick();
            };
            _lstUsers.DoubleClick += LstUsers_DoubleClick;
            _messageMenu.Opening += (s, e) =>
            {
                // Sağ tıklanan balonu hatırla; üzerinde balon yoksa menüyü açma
                _menuTarget = _messages.ItemAt(_messages.PointToClient(MousePosition));
                e.Cancel = _menuTarget == null;
            };
            _typingTimer.Tick += (s, e) => UpdateTypingIndicator();
            Activated += (s, e) => ClearUnread();
            FormClosing += (s, e) =>
            {
                SaveSettings();
                _client.Disconnect();
            };

            // İstemci olayları arka plandan gelebilir → arayüz iş parçacığına aktar
            _client.MessageReceived += message => RunOnUi(() => HandleMessage(message));
            _client.Disconnected += reason => RunOnUi(() => OnDisconnected(reason));
            _client.Reconnecting += (attempt, max) => RunOnUi(() => OnReconnecting(attempt, max));
            _client.Reconnected += () => RunOnUi(OnReconnected);

            _typingTimer.Start();
        }

        // =====================================================================
        // Tema
        // =====================================================================

        private void ToggleTheme()
        {
            _theme = _theme.IsDark ? ChatTheme.Light : ChatTheme.Dark;
            _settings.DarkTheme = _theme.IsDark;
            SaveSettings();
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            ChatTheme t = _theme;

            BackColor = t.Background;
            ForeColor = t.Text;

            foreach (Control panel in new Control[] { _header, _usersPanel, _composer, _lblUsers, _lstUsers })
            {
                panel.BackColor = t.Panel;
                panel.ForeColor = t.Text;
            }
            foreach (Control child in _header.Controls.Cast<Control>().Concat(_composer.Controls.Cast<Control>()))
            {
                child.BackColor = t.Panel;
            }

            _lblTitle.ForeColor = t.Text;
            _lblTyping.BackColor = t.Background;
            _lblTyping.ForeColor = t.Accent;

            foreach (Control input in new Control[] { _txtHost, _numPort, _txtUserName, _cmbRecipient })
            {
                input.BackColor = t.Input;
                input.ForeColor = t.Text;
            }
            _cmbRecipient.FlatStyle = FlatStyle.Flat;

            _messageBox.BackColor = t.Input;
            _txtMessage.BackColor = t.Input;
            _txtMessage.ForeColor = t.Text;

            StyleButton(_btnConnect, t, primary: true);
            StyleButton(_btnSend, t, primary: true);
            StyleButton(_btnDisconnect, t, primary: false);
            StyleButton(_btnEmoji, t, primary: false);
            StyleButton(_btnSaveHistory, t, primary: false);
            StyleButton(_btnTheme, t, primary: false);
            _btnTheme.Text = t.IsDark ? "☀️" : "🌙";

            var renderer = new ToolStripProfessionalRenderer(new MenuColors(t)) { RoundedEdges = false };
            foreach (ContextMenuStrip menu in new[] { _emojiMenu, _messageMenu })
            {
                menu.Renderer = renderer;
                menu.BackColor = t.Panel;
                foreach (ToolStripItem item in menu.Items) item.ForeColor = t.Text;
            }

            _messages.Theme = t;
            _lstUsers.Theme = t;
            UpdateStatusColor();
            DarkTitleBar(t.IsDark);
            Invalidate(true);
        }

        private static void StyleButton(Button button, ChatTheme t, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.Cursor = Cursors.Hand;
            button.BackColor = primary ? t.Accent : t.Input;
            button.ForeColor = primary ? Color.White : t.Text;
            button.FlatAppearance.BorderColor = primary ? t.Accent : t.Border;
            button.FlatAppearance.MouseOverBackColor = primary
                ? ControlPaint.Light(t.Accent, 0.1f)
                : (t.IsDark ? Color.FromArgb(52, 55, 66) : Color.FromArgb(232, 236, 245));
        }

        private void BottomLine(Graphics g, Control control)
        {
            using var pen = new Pen(_theme.Border);
            g.DrawLine(pen, 0, control.Height - 1, control.Width, control.Height - 1);
        }

        /// <summary>Mesaj kutusunun etrafına yuvarlak köşeli çerçeve.</summary>
        private void RoundedBorder(Graphics g, Control control)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(_theme.Panel);
            var r = new Rectangle(0, 0, control.Width - 1, control.Height - 1);
            int d = Math.Min(r.Height, 22);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            using var fill = new SolidBrush(_theme.Input);
            using var pen = new Pen(_txtMessage.Focused ? _theme.Accent : _theme.Border, 1.5f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }

        /// <summary>Menülerin temaya uygun renk tablosu.</summary>
        private sealed class MenuColors : ProfessionalColorTable
        {
            private readonly ChatTheme _t;
            public MenuColors(ChatTheme t) { _t = t; UseSystemColors = false; }
            private Color Hover => Color.FromArgb(_t.IsDark ? 70 : 40, _t.Accent);
            public override Color ToolStripDropDownBackground => _t.Panel;
            public override Color ImageMarginGradientBegin => _t.Panel;
            public override Color ImageMarginGradientMiddle => _t.Panel;
            public override Color ImageMarginGradientEnd => _t.Panel;
            public override Color MenuBorder => _t.Border;
            public override Color MenuItemBorder => _t.Accent;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private void DarkTitleBar(bool dark)
        {
            if (!IsHandleCreated) return;
            try
            {
                int value = dark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref value, sizeof(int)); // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTitleBar(_theme.IsDark);
        }

        // =====================================================================
        // Bağlantı
        // =====================================================================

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
                _historyShownThisConnection = false;
                await _client.ConnectAsync(host, (int)_numPort.Value, userName);
                SetConnectedState(true);
                SaveSettings();
                AddSystem($"{host}:{_numPort.Value} adresine '{userName}' olarak bağlanıldı.");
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
            _typingUsers.Clear();
            AddSystem(reason);
        }

        private void OnReconnecting(int attempt, int max)
        {
            SetConnectedState(false, reconnecting: true);
            SetStatus($"● Yeniden bağlanılıyor ({attempt}/{max})...", Color.DarkOrange);
            if (attempt == 1)
            {
                UpdateUserList(Array.Empty<string>());
                AddSystem("Bağlantı koptu. Otomatik olarak yeniden bağlanılıyor...");
            }
        }

        private void OnReconnected()
        {
            _historyShownThisConnection = false;
            SetConnectedState(true);
            AddSystem("Yeniden bağlanıldı ✓");
        }

        private void SetConnectedState(bool connected, bool reconnecting = false)
        {
            _btnConnect.Enabled = !connected && !reconnecting;
            _btnDisconnect.Enabled = connected || reconnecting;
            _btnDisconnect.Text = reconnecting ? "Vazgeç" : "Bağlantıyı Kes";
            _txtHost.Enabled = !connected && !reconnecting;
            _numPort.Enabled = !connected && !reconnecting;
            _txtUserName.Enabled = !connected && !reconnecting;
            _txtMessage.Enabled = connected;
            _btnSend.Enabled = connected;
            _btnEmoji.Enabled = connected;
            _cmbRecipient.Enabled = connected;

            if (connected)
            {
                SetStatus($"● Bağlı ({_client.UserName})", Color.FromArgb(46, 170, 80));
                _lstUsers.MyName = _client.UserName;
                _txtMessage.Focus();
            }
            else if (!reconnecting)
            {
                SetStatus("● Bağlı değil", _theme.Muted);
            }
        }

        // =====================================================================
        // Mesaj gönderme
        // =====================================================================

        private async void TxtMessage_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;

            e.SuppressKeyPress = true; // "ding" sesini ve yeni satırı engelle
            await SendCurrentMessageAsync();
        }

        /// <summary>Yazarken en fazla 2 saniyede bir "yazıyor..." bildirimi gönderir.</summary>
        private async void TxtMessage_TextChanged(object? sender, EventArgs e)
        {
            _messageBox.Invalidate();
            if (!_client.IsConnected || _txtMessage.TextLength == 0) return;
            if (DateTime.Now - _lastTypingSent < TypingSendInterval) return;

            _lastTypingSent = DateTime.Now;
            await _client.SendTypingAsync();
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
                _lastTypingSent = DateTime.MinValue;
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                MessageBox.Show($"Mesaj gönderilemedi:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void InsertEmoji(string emoji)
        {
            int position = _txtMessage.SelectionStart;
            _txtMessage.SelectedText = emoji;
            _txtMessage.SelectionStart = position + emoji.Length;
            _txtMessage.Focus();
        }

        private void LstUsers_DoubleClick(object? sender, EventArgs e)
        {
            if (_lstUsers.SelectedItem is string user && user != _client.UserName)
            {
                _cmbRecipient.SelectedItem = user;
                _txtMessage.Focus();
            }
        }

        // =====================================================================
        // Gelen mesajlar
        // =====================================================================

        private void HandleMessage(ChatMessage message)
        {
            switch (message.Type)
            {
                case MessageType.Chat:
                case MessageType.Private:
                    // Yeniden bağlanınca gelen geçmişte zaten gösterilen mesajları atla
                    string key = $"{message.Timestamp.Ticks}|{message.From}|{message.Text}";
                    if (!_shownMessageKeys.Add(key)) return;
                    if (message.IsHistory) _historyShownThisConnection = true;

                    _typingUsers.Remove(message.From); // mesajı gönderdi, artık yazmıyor
                    bool mine = message.From == _client.UserName;
                    _messages.AddItem(new ChatItem
                    {
                        Kind = message.Type == MessageType.Private ? ChatItemKind.Private : ChatItemKind.Public,
                        From = message.From,
                        To = message.To,
                        Text = message.Text,
                        Time = message.Timestamp,
                        IsMine = mine
                    });
                    if (!mine && !message.IsHistory) NotifyIfInactive();
                    break;

                case MessageType.System:
                    // Geçmişin sonundaki not: yeni geçmiş mesajı eklenmediyse gösterme
                    if (message.IsHistory && !_historyShownThisConnection) return;
                    AddSystem(message.Text, message.Timestamp);
                    break;

                case MessageType.Error:
                    _messages.AddItem(new ChatItem { Kind = ChatItemKind.Error, Text = message.Text, Time = message.Timestamp });
                    break;

                case MessageType.UserList:
                    UpdateUserList(message.Users);
                    break;

                case MessageType.Typing:
                    if (message.From != _client.UserName)
                    {
                        _typingUsers[message.From] = DateTime.Now;
                        UpdateTypingIndicator();
                    }
                    break;
            }
        }

        private void AddSystem(string text, DateTime? time = null)
        {
            _messages.AddItem(new ChatItem { Kind = ChatItemKind.System, Text = text, Time = time ?? DateTime.Now });
        }

        private void UpdateUserList(IEnumerable<string> users)
        {
            string? previousRecipient = _cmbRecipient.SelectedItem as string;
            List<string> list = users.ToList();

            _lstUsers.Items.Clear();
            _cmbRecipient.Items.Clear();
            _cmbRecipient.Items.Add(EveryoneOption);

            foreach (string user in list)
            {
                _lstUsers.Items.Add(user);
                if (user != _client.UserName) _cmbRecipient.Items.Add(user); // kendine özel mesaj seçeneği gösterme
            }

            // Önceki seçili alıcı hâlâ çevrimiçiyse seçili kalsın
            _cmbRecipient.SelectedItem = previousRecipient != null && _cmbRecipient.Items.Contains(previousRecipient)
                ? previousRecipient
                : EveryoneOption;

            _lblUsers.Text = $"Çevrimiçi ({list.Count})";
        }

        /// <summary>"Ali yazıyor..." satırını ve kullanıcı listesindeki durumları günceller; eski bildirimleri siler.</summary>
        private void UpdateTypingIndicator()
        {
            DateTime now = DateTime.Now;
            foreach (string user in _typingUsers.Where(p => now - p.Value > TypingShowDuration).Select(p => p.Key).ToList())
            {
                _typingUsers.Remove(user);
            }

            List<string> typing = _typingUsers.Keys.OrderBy(u => u).ToList();
            _typingDots = (_typingDots + 1) % 4;
            string dots = new string('.', _typingDots);

            _lblTyping.Text = typing.Count switch
            {
                0 => "",
                1 => $"{typing[0]} yazıyor{dots}",
                2 => $"{typing[0]} ve {typing[1]} yazıyor{dots}",
                _ => $"{typing.Count} kişi yazıyor{dots}"
            };

            bool changed = !_lstUsers.TypingUsers.SetEquals(typing);
            if (changed)
            {
                _lstUsers.TypingUsers.Clear();
                foreach (string user in typing) _lstUsers.TypingUsers.Add(user);
                _lstUsers.Invalidate();
            }
        }

        // =====================================================================
        // Bildirim (pencere arka plandayken)
        // =====================================================================

        [StructLayout(LayoutKind.Sequential)]
        private struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")]
        private static extern bool FlashWindowEx(ref FLASHWINFO info);

        private void NotifyIfInactive()
        {
            if (ActiveForm == this) return;

            _unread++;
            Text = $"({_unread}) {WindowTitle}";

            try
            {
                var info = new FLASHWINFO
                {
                    cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
                    hwnd = Handle,
                    dwFlags = 2 | 12, // FLASHW_TRAY | FLASHW_TIMERNOFG: pencere öne gelene kadar görev çubuğunda yanıp sön
                    uCount = 3,
                    dwTimeout = 0
                };
                FlashWindowEx(ref info);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
            }
        }

        private void ClearUnread()
        {
            _unread = 0;
            Text = WindowTitle;
        }

        // =====================================================================
        // Geçmişi kaydet / kopyala
        // =====================================================================

        private void BtnSaveHistory_Click(object? sender, EventArgs e)
        {
            if (_messages.Items.Count == 0)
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
                File.WriteAllLines(dialog.FileName, _messages.Items.Select(i => i.ToLogLine()), System.Text.Encoding.UTF8);
                MessageBox.Show("Sohbet geçmişi kaydedildi.", "Kaydedildi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show($"Dosya kaydedilemedi:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private ChatItem? _menuTarget; // sağ tıklanan mesaj balonu

        private void CopyMessageUnderMouse()
        {
            ChatItem? item = _menuTarget;
            if (item == null) return;

            try
            {
                Clipboard.SetText(item.Text);
            }
            catch (ExternalException)
            {
                // pano başka program tarafından kilitli: sessizce geç
            }
        }

        // =====================================================================
        // Yardımcılar
        // =====================================================================

        private Color _statusColor = Color.Gray;

        private void SetStatus(string text, Color color)
        {
            _lblStatus.Text = text;
            _statusColor = color;
            UpdateStatusColor();
        }

        private void UpdateStatusColor() => _lblStatus.ForeColor = _statusColor;

        private void SaveSettings()
        {
            _settings.Host = _txtHost.Text.Trim();
            _settings.Port = (int)_numPort.Value;
            _settings.UserName = _txtUserName.Text.Trim();
            _settings.Save();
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
