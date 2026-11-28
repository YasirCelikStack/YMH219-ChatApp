using System.Net;
using System.Net.Sockets;

namespace ChatApp.Server
{
    /// <summary>
    /// Sunucu penceresi: başlat/durdur, istatistik kartları, bağlı istemci listesi (sağ tık: at),
    /// herkese duyuru gönderme ve renkli olay günlüğü.
    /// </summary>
    public class ServerForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(79, 110, 247);
        private static readonly Color Background = Color.FromArgb(243, 244, 248);
        private static readonly Color CardColor = Color.White;
        private static readonly Color TextColor = Color.FromArgb(30, 33, 40);
        private static readonly Color MutedColor = Color.FromArgb(108, 114, 128);
        private static readonly Color BorderColor = Color.FromArgb(218, 221, 230);

        private readonly ChatServer _server = new();
        private readonly System.Windows.Forms.Timer _statsTimer = new() { Interval = 1000 };

        private readonly NumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Value = 5000, Width = 80, Font = new Font("Segoe UI", 10) };
        private readonly Button _btnStart = new() { Text = "▶  Sunucuyu Başlat", Width = 160, Height = 32 };
        private readonly Button _btnStop = new() { Text = "■  Durdur", Width = 100, Height = 32, Enabled = false };
        private readonly Label _lblStatus = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0), Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        private readonly Label _lblAddress = new() { AutoSize = true, Margin = new Padding(12, 9, 0, 0), ForeColor = MutedColor };

        // İstatistik kartları
        private readonly Label _statUsers = StatValue();
        private readonly Label _statMessages = StatValue();
        private readonly Label _statUptime = StatValue();

        private readonly ListView _lvClients = new()
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.75f)
        };
        private readonly ContextMenuStrip _clientMenu = new();

        private readonly TextBox _txtAnnouncement = new() { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), MaxLength = 300, PlaceholderText = "Herkese duyuru yazın ve Enter'a basın..." };
        private readonly Button _btnAnnounce = new() { Text = "📢  Duyur", Dock = DockStyle.Right, Width = 100, Enabled = false };

        private readonly ListBox _lstLog = new()
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9.5f),
            HorizontalScrollbar = true,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 20
        };

        public ServerForm()
        {
            Text = "Chat Sunucusu - YMH219";
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Background;
            ForeColor = TextColor;
            Size = new Size(760, 640);
            MinimumSize = new Size(640, 520);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();

            _btnStart.Click += BtnStart_Click;
            _btnStop.Click += (s, e) => _server.Stop();
            _btnAnnounce.Click += async (s, e) => await AnnounceAsync();
            _txtAnnouncement.KeyDown += async (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                await AnnounceAsync();
            };
            _lstLog.DrawItem += LstLog_DrawItem;
            _clientMenu.Opening += ClientMenu_Opening;
            _statsTimer.Tick += (s, e) => UpdateStats();
            FormClosing += (s, e) =>
            {
                _statsTimer.Stop();
                _server.Stop();
            };

            // Sunucu olayları arka plan iş parçacığından gelir → arayüz iş parçacığına aktar
            _server.Log += text => RunOnUi(() => AddLog(text));
            _server.ClientsChanged += () => RunOnUi(RefreshClientList);

            UpdateStatus();
            RefreshClientList();
            _statsTimer.Start();
        }

        // ---------- Arayüz ----------

        private void BuildUi()
        {
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, Padding = new Padding(12, 9, 12, 0), BackColor = CardColor };
            toolbar.Controls.Add(new Label { Text = "Port:", AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
            toolbar.Controls.AddRange(new Control[] { _numPort, _btnStart, _btnStop, _lblStatus, _lblAddress });

            // İstatistik kartları
            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = 92, ColumnCount = 3, Padding = new Padding(8, 10, 8, 4) };
            for (int i = 0; i < 3; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            stats.Controls.Add(StatCard("Bağlı kullanıcı", _statUsers), 0, 0);
            stats.Controls.Add(StatCard("Dağıtılan mesaj", _statMessages), 1, 0);
            stats.Controls.Add(StatCard("Çalışma süresi", _statUptime), 2, 0);

            // Bağlı istemciler
            _lvClients.Columns.Add("Kullanıcı", 150);
            _lvClients.Columns.Add("Adres (IP:Port)", 170);
            _lvClients.Columns.Add("Bağlanma", 90);
            _lvClients.Columns.Add("Mesaj", 70);
            _lvClients.ContextMenuStrip = _clientMenu;
            var clientsCard = Card("Bağlı istemciler (sağ tık: sohbetten çıkar)", _lvClients, 190);

            // Duyuru satırı
            var announcePanel = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(12, 8, 12, 4) };
            var announceInner = new Panel { Dock = DockStyle.Fill };
            announceInner.Controls.Add(_txtAnnouncement);
            announceInner.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
            announceInner.Controls.Add(_btnAnnounce);
            announcePanel.Controls.Add(announceInner);

            // Günlük
            var logCard = Card("Olay günlüğü", _lstLog, 0);
            logCard.Dock = DockStyle.Fill;

            // Dock sırası: Fill önce eklenir; Top olanlar sondan başa doğru yukarıdan dizilir.
            Controls.Add(logCard);
            Controls.Add(announcePanel);
            Controls.Add(clientsCard);
            Controls.Add(stats);
            Controls.Add(toolbar);

            StyleButton(_btnStart, primary: true);
            StyleButton(_btnStop, primary: false);
            StyleButton(_btnAnnounce, primary: true);
        }

        private static Label StatValue() => new()
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            ForeColor = TextColor,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "0"
        };

        private static Control StatCard(string title, Label value)
        {
            var card = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4), Padding = new Padding(14, 6, 8, 6), BackColor = CardColor };
            card.Paint += (s, e) => DrawBorder(e.Graphics, card);
            card.Controls.Add(value);
            card.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 20, ForeColor = MutedColor });
            return card;
        }

        /// <summary>Başlıklı, beyaz, kenarlıklı kart: içine verilen kontrol doldurulur.</summary>
        private static Panel Card(string title, Control content, int height)
        {
            var outer = new Panel { Dock = DockStyle.Top, Height = height, Padding = new Padding(12, 6, 12, 6) };
            var card = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 8), BackColor = CardColor };
            card.Paint += (s, e) => DrawBorder(e.Graphics, card);
            content.BackColor = CardColor;
            card.Controls.Add(content);
            card.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 26, Font = new Font("Segoe UI", 9.75f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft });
            outer.Controls.Add(card);
            return outer;
        }

        private static void DrawBorder(Graphics g, Control control)
        {
            using var pen = new Pen(BorderColor);
            g.DrawRectangle(pen, 0, 0, control.Width - 1, control.Height - 1);
        }

        private static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.Cursor = Cursors.Hand;
            button.BackColor = primary ? Accent : CardColor;
            button.ForeColor = primary ? Color.White : TextColor;
            button.FlatAppearance.BorderColor = primary ? Accent : BorderColor;
            button.Font = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        }

        // ---------- Komutlar ----------

        private void BtnStart_Click(object? sender, EventArgs e)
        {
            try
            {
                _server.Start((int)_numPort.Value);
                string ips = string.Join(", ", GetLocalIPv4Addresses());
                AddLog($"Yerel IP adres(ler)i: {ips}");
                _lblAddress.Text = $"Bağlanmak için: {ips} : {_numPort.Value}";
            }
            catch (SocketException ex)
            {
                MessageBox.Show($"Sunucu başlatılamadı. Port {_numPort.Value} başka bir uygulama tarafından kullanılıyor olabilir.\n\n{ex.Message}",
                    "Sunucu hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            UpdateStatus();
        }

        private async Task AnnounceAsync()
        {
            string text = _txtAnnouncement.Text.Trim();
            if (text.Length == 0 || !_server.IsRunning) return;

            await _server.AnnounceAsync(text);
            _txtAnnouncement.Clear();
        }

        private void ClientMenu_Opening(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _clientMenu.Items.Clear();
            if (_lvClients.SelectedItems.Count == 0)
            {
                e.Cancel = true;
                return;
            }

            string user = _lvClients.SelectedItems[0].Text;
            _clientMenu.Items.Add($"'{user}' kullanıcısını sohbetten çıkar", null, async (s, a) => await KickAsync(user));
        }

        private async Task KickAsync(string user)
        {
            if (MessageBox.Show($"'{user}' sohbetten çıkarılsın mı?", "Kullanıcıyı çıkar",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            if (!await _server.KickAsync(user))
            {
                MessageBox.Show($"'{user}' artık bağlı değil.", "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ---------- Görünümü güncelleme ----------

        private void RefreshClientList()
        {
            List<ClientSession> clients = _server.GetClients();

            _lvClients.BeginUpdate();
            _lvClients.Items.Clear();
            foreach (ClientSession client in clients)
            {
                var item = new ListViewItem(client.UserName) { ForeColor = TextColor };
                item.SubItems.Add(client.EndPoint);
                item.SubItems.Add(client.ConnectedAt.ToString("HH:mm:ss"));
                item.SubItems.Add(client.MessageCount.ToString());
                _lvClients.Items.Add(item);
            }
            _lvClients.EndUpdate();

            UpdateStatus();
            UpdateStats();
        }

        private void UpdateStatus()
        {
            bool running = _server.IsRunning;
            _lblStatus.Text = running ? $"● Çalışıyor (port {_server.Port})" : "● Durduruldu";
            _lblStatus.ForeColor = running ? Color.FromArgb(46, 160, 67) : MutedColor;
            _btnStart.Enabled = !running;
            _btnStop.Enabled = running;
            _numPort.Enabled = !running;
            _btnAnnounce.Enabled = running;
            _txtAnnouncement.Enabled = running;
            if (!running) _lblAddress.Text = "";
        }

        private void UpdateStats()
        {
            List<ClientSession> clients = _server.GetClients();
            _statUsers.Text = clients.Count.ToString();
            _statMessages.Text = _server.TotalMessages.ToString();

            if (_server.IsRunning)
            {
                TimeSpan up = DateTime.Now - _server.StartedAt;
                _statUptime.Text = up.TotalHours >= 1 ? $"{(int)up.TotalHours} sa {up.Minutes} dk" : $"{up.Minutes} dk {up.Seconds} sn";

                // Mesaj sayısı sütununu güncelle (liste yeniden kurulmadan)
                foreach (ListViewItem item in _lvClients.Items)
                {
                    ClientSession? session = clients.FirstOrDefault(c => c.UserName == item.Text);
                    if (session != null && item.SubItems.Count > 3) item.SubItems[3].Text = session.MessageCount.ToString();
                }
            }
            else
            {
                _statUptime.Text = "-";
            }
        }

        private void AddLog(string text)
        {
            _lstLog.Items.Add($"[{DateTime.Now:HH:mm:ss}] {text}");
            _lstLog.TopIndex = Math.Max(0, _lstLog.Items.Count - 1);
        }

        /// <summary>Günlük satırlarını türüne göre renklendirir (bağlanma yeşil, ayrılma turuncu, hata kırmızı...).</summary>
        private void LstLog_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            string line = _lstLog.Items[e.Index]?.ToString() ?? "";

            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? Color.FromArgb(228, 236, 255) : CardColor))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            Color color = line.Contains("bağlandı") || line.Contains("başlatıldı") ? Color.FromArgb(46, 160, 67)
                        : line.Contains("ayrıldı") || line.Contains("durduruldu") ? Color.FromArgb(230, 120, 20)
                        : line.Contains("çıkarıldı") || line.Contains("hata", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(220, 50, 50)
                        : line.Contains("Duyuru") ? Accent
                        : line.Contains("(özel mesaj)") ? Color.FromArgb(142, 36, 170)
                        : TextColor;

            TextRenderer.DrawText(e.Graphics, line, _lstLog.Font, e.Bounds, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        /// <summary>Başka iş parçacığından geliniyorsa işi arayüz iş parçacığına gönderir.</summary>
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

        /// <summary>Aynı ağdaki başka bilgisayardan bağlanmak için kullanılacak IPv4 adresleri.</summary>
        private static IEnumerable<string> GetLocalIPv4Addresses()
        {
            try
            {
                return Dns.GetHostAddresses(Dns.GetHostName())
                          .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                          .Select(a => a.ToString())
                          .DefaultIfEmpty("127.0.0.1");
            }
            catch (SocketException)
            {
                return new[] { "127.0.0.1" };
            }
        }
    }
}
