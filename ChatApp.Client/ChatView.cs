using System.Drawing.Drawing2D;

namespace ChatApp.Client
{
    /// <summary>İstemcinin renk paleti: açık ve koyu tema.</summary>
    public sealed record ChatTheme(
        bool IsDark,
        Color Background,     // mesaj alanı
        Color Panel,          // üst çubuk, kullanıcı listesi, yazma alanı
        Color Text,
        Color Muted,
        Color Accent,         // kendi mesaj balonlarım, butonlar
        Color OtherBubble,    // başkalarının mesaj balonu
        Color PrivateBubble,  // bana gelen özel mesaj
        Color MyPrivateBubble,// benim gönderdiğim özel mesaj
        Color SystemPill,     // "Ali katıldı" gibi bildirimler
        Color ErrorPill,
        Color Border,
        Color Input)
    {
        public static readonly ChatTheme Light = new(
            false,
            Background: Color.FromArgb(236, 239, 245),
            Panel: Color.White,
            Text: Color.FromArgb(28, 31, 38),
            Muted: Color.FromArgb(110, 116, 130),
            Accent: Color.FromArgb(79, 110, 247),
            OtherBubble: Color.White,
            PrivateBubble: Color.FromArgb(243, 229, 250),
            MyPrivateBubble: Color.FromArgb(142, 68, 190),
            SystemPill: Color.FromArgb(222, 226, 236),
            ErrorPill: Color.FromArgb(253, 222, 222),
            Border: Color.FromArgb(218, 221, 230),
            Input: Color.FromArgb(244, 246, 250));

        public static readonly ChatTheme Dark = new(
            true,
            Background: Color.FromArgb(22, 24, 30),
            Panel: Color.FromArgb(32, 34, 41),
            Text: Color.FromArgb(232, 234, 240),
            Muted: Color.FromArgb(148, 154, 168),
            Accent: Color.FromArgb(96, 128, 255),
            OtherBubble: Color.FromArgb(44, 47, 56),
            PrivateBubble: Color.FromArgb(64, 44, 78),
            MyPrivateBubble: Color.FromArgb(132, 70, 180),
            SystemPill: Color.FromArgb(44, 47, 56),
            ErrorPill: Color.FromArgb(90, 36, 40),
            Border: Color.FromArgb(56, 59, 70),
            Input: Color.FromArgb(40, 42, 50));

        private static readonly Color[] AvatarPalette =
        {
            Color.FromArgb(239, 83, 80), Color.FromArgb(236, 64, 122), Color.FromArgb(171, 71, 188),
            Color.FromArgb(126, 87, 194), Color.FromArgb(66, 165, 245), Color.FromArgb(38, 166, 154),
            Color.FromArgb(102, 187, 106), Color.FromArgb(255, 167, 38), Color.FromArgb(141, 110, 99),
            Color.FromArgb(41, 182, 246)
        };

        /// <summary>
        /// Kullanıcı adına göre her zaman aynı avatar rengi. string.GetHashCode her çalıştırmada değiştiği için
        /// kendi basit hash'imizi hesaplıyoruz: böylece "Ali" hep aynı renkte görünür.
        /// </summary>
        public static Color AvatarColor(string name)
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in name.ToLowerInvariant()) hash = hash * 31 + c;
                return AvatarPalette[Math.Abs(hash % AvatarPalette.Length)];
            }
        }

        public static string Initial(string name) =>
            name.Length == 0 ? "?" : name[..1].ToUpper(new System.Globalization.CultureInfo("tr-TR"));
    }

    public enum ChatItemKind
    {
        Public,
        Private,
        System,
        Error
    }

    /// <summary>Mesaj alanında gösterilen tek satır/balon.</summary>
    public sealed class ChatItem
    {
        public ChatItemKind Kind { get; init; }
        public string From { get; init; } = "";
        public string To { get; init; } = "";
        public string Text { get; init; } = "";
        public DateTime Time { get; init; } = DateTime.Now;
        public bool IsMine { get; init; }

        // Yerleşim (MessageView hesaplar): balonun üst konumu ve yüksekliği
        internal int Top { get; set; }
        internal int Height { get; set; }

        public bool IsMessage => Kind is ChatItemKind.Public or ChatItemKind.Private;

        /// <summary>Sohbet geçmişi .txt dosyasına yazılırken kullanılan satır.</summary>
        public string ToLogLine() => Kind switch
        {
            ChatItemKind.Public => $"[{Time:HH:mm:ss}] {From}: {Text}",
            ChatItemKind.Private => $"[{Time:HH:mm:ss}] (Özel) {From} → {To}: {Text}",
            ChatItemKind.Error => $"[{Time:HH:mm:ss}] Hata: {Text}",
            _ => $"[{Time:HH:mm:ss}] * {Text}"
        };
    }

    /// <summary>
    /// Mesaj balonlarının ölçülmesi ve çizilmesi. Yazı ölçme/çizme işleri sanal (virtual) metotlardadır:
    /// varsayılan olarak TextRenderer (Windows'un metin motoru, emoji ve Türkçe karakterleri düzgün gösterir) kullanılır,
    /// istenirse alt sınıfta başka bir yöntemle değiştirilebilir.
    /// </summary>
    public class BubbleRenderer : IDisposable
    {
        private const int SidePadding = 14;
        private const int AvatarSize = 34;
        private const int AvatarGap = 8;
        private const int PadX = 12;
        private const int PadTop = 7;
        private const int PadBottom = 6;
        private const int GroupGap = 3;
        private const int NewGroupGap = 12;
        private const int Radius = 14;

        private const TextFormatFlags WrapFlags =
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        private const TextFormatFlags LineFlags =
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

        protected Font TextFont { get; }
        protected Font NameFont { get; }
        protected Font SmallFont { get; }
        protected Font AvatarFont { get; }

        /// <summary>Balonun içindeki yazının, balonun dış kenarından uzaklığı vb. yerleşim bilgisi.</summary>
        private readonly record struct Layout(
            int Height, Rectangle Bubble, Rectangle Text, Rectangle Name, Rectangle Label, Rectangle Time,
            Rectangle Avatar, bool Grouped, string LabelText);

        public BubbleRenderer(FontFamily family)
        {
            TextFont = new Font(family, 10.5f);
            NameFont = new Font(family, 9f, FontStyle.Bold);
            SmallFont = new Font(family, 8f);
            AvatarFont = new Font(family, 11f, FontStyle.Bold);
        }

        // ---------- Yazı ölçme / çizme (alt sınıflar değiştirebilir) ----------

        protected virtual Size MeasureText(Graphics g, string text, Font font, int maxWidth, bool wrap)
        {
            return wrap
                ? TextRenderer.MeasureText(g, text, font, new Size(maxWidth, int.MaxValue), WrapFlags)
                : TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), LineFlags);
        }

        protected virtual void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, bool wrap, bool center = false)
        {
            TextFormatFlags flags = wrap ? WrapFlags : LineFlags;
            if (center) flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
        }

        // ---------- Yerleşim ----------

        public int MeasureHeight(Graphics g, ChatItem item, ChatItem? previous, int width) =>
            Calculate(g, item, previous, width).Height;

        /// <summary>Art arda aynı kişiden gelen mesajlar gruplanır: isim ve avatar sadece ilkinde görünür.</summary>
        private static bool IsGrouped(ChatItem item, ChatItem? previous) =>
            previous != null && previous.IsMessage && item.IsMessage
            && previous.Kind == item.Kind
            && previous.From == item.From
            && (item.Time - previous.Time).TotalMinutes < 3;

        private Layout Calculate(Graphics g, ChatItem item, ChatItem? previous, int width)
        {
            if (!item.IsMessage)
            {
                // Bildirim: ortalanmış küçük hap (pill)
                Size size = MeasureText(g, item.Text, SmallFont, (int)(width * 0.8), wrap: true);
                int pillW = size.Width + 24;
                int pillH = size.Height + 10;
                var pill = new Rectangle((width - pillW) / 2, 10, pillW, pillH);
                return new Layout(pill.Bottom + 4, pill, Rectangle.Inflate(pill, -12, -5), default, default, default, default, false, "");
            }

            bool grouped = IsGrouped(item, previous);
            bool showName = !item.IsMine && !grouped;
            int maxBubble = Math.Max(120, Math.Min((int)(width * 0.68), 520));
            int maxText = maxBubble - 2 * PadX;

            Size text = MeasureText(g, item.Text, TextFont, maxText, wrap: true);
            Size name = showName ? MeasureText(g, item.From, NameFont, maxText, wrap: false) : Size.Empty;

            string labelText = item.Kind != ChatItemKind.Private ? ""
                             : item.IsMine ? $"🔒 Özel → {item.To}" : "🔒 Özel mesaj";
            Size label = labelText.Length > 0 ? MeasureText(g, labelText, SmallFont, maxText, wrap: false) : Size.Empty;

            string timeText = item.Time.ToString("HH:mm");
            Size time = MeasureText(g, timeText, SmallFont, maxText, wrap: false);

            int contentW = Math.Max(Math.Max(text.Width, name.Width), Math.Max(label.Width, time.Width));
            contentW = Math.Min(contentW, maxText);
            int bubbleW = Math.Max(contentW + 2 * PadX, 64);

            int top = grouped ? GroupGap : NewGroupGap;
            int x = item.IsMine ? width - SidePadding - bubbleW : SidePadding + AvatarSize + AvatarGap;

            int y = top + PadTop;
            Rectangle nameRect = Rectangle.Empty, labelRect = Rectangle.Empty;
            if (showName)
            {
                nameRect = new Rectangle(x + PadX, y, contentW, name.Height);
                y += name.Height + 2;
            }
            if (label.Height > 0)
            {
                labelRect = new Rectangle(x + PadX, y, contentW, label.Height);
                y += label.Height + 2;
            }
            var textRect = new Rectangle(x + PadX, y, contentW, text.Height);
            y += text.Height + 1;
            var timeRect = new Rectangle(x + bubbleW - PadX - time.Width, y, time.Width, time.Height);
            y += time.Height + PadBottom;

            var bubble = new Rectangle(x, top, bubbleW, y - top);
            Rectangle avatar = !item.IsMine && !grouped ? new Rectangle(SidePadding, top, AvatarSize, AvatarSize) : Rectangle.Empty;

            return new Layout(bubble.Bottom, bubble, textRect, nameRect, labelRect, timeRect, avatar, grouped, labelText);
        }

        // ---------- Çizim ----------

        /// <param name="offsetY">Öğenin ekrandaki üst konumu (kaydırma hesaba katılmış).</param>
        public void Draw(Graphics g, ChatItem item, ChatItem? previous, int offsetY, int width, ChatTheme theme)
        {
            Layout l = Calculate(g, item, previous, width);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (!item.IsMessage)
            {
                Rectangle pill = Offset(l.Bubble, offsetY);
                bool error = item.Kind == ChatItemKind.Error;
                FillRounded(g, pill, pill.Height / 2, error ? theme.ErrorPill : theme.SystemPill, 0, 0, 0, 0);
                Color color = error ? (theme.IsDark ? Color.FromArgb(255, 160, 160) : Color.FromArgb(198, 40, 40)) : theme.Muted;
                DrawText(g, item.Text, SmallFont, Offset(l.Text, offsetY), color, wrap: true, center: true);
                return;
            }

            bool isPrivate = item.Kind == ChatItemKind.Private;
            Color bubbleColor = item.IsMine
                ? (isPrivate ? theme.MyPrivateBubble : theme.Accent)
                : (isPrivate ? theme.PrivateBubble : theme.OtherBubble);
            Color textColor = item.IsMine ? Color.White : theme.Text;

            // Balon: gruptaki ilk mesajda konuşan tarafa bakan köşe sivri (konuşma balonu kuyruğu gibi)
            Rectangle bubble = Offset(l.Bubble, offsetY);
            int tl = Radius, tr = Radius;
            if (!l.Grouped)
            {
                if (item.IsMine) tr = 4;
                else tl = 4;
            }

            // Açık temada başkalarının beyaz balonuna hafif gölge
            if (!item.IsMine && !theme.IsDark)
            {
                var shadow = bubble;
                shadow.Offset(0, 1);
                FillRounded(g, shadow, Radius, Color.FromArgb(28, 0, 0, 0), tl, tr, Radius, Radius);
            }
            FillRounded(g, bubble, Radius, bubbleColor, tl, tr, Radius, Radius);

            if (!l.Avatar.IsEmpty) DrawAvatar(g, Offset(l.Avatar, offsetY), item.From);

            if (!l.Name.IsEmpty)
            {
                DrawText(g, item.From, NameFont, Offset(l.Name, offsetY), ChatTheme.AvatarColor(item.From), wrap: false);
            }
            if (!l.Label.IsEmpty)
            {
                Color labelColor = item.IsMine ? Color.FromArgb(235, 225, 255) : (theme.IsDark ? Color.FromArgb(206, 160, 240) : Color.FromArgb(142, 36, 170));
                DrawText(g, l.LabelText, SmallFont, Offset(l.Label, offsetY), labelColor, wrap: false);
            }

            DrawText(g, item.Text, TextFont, Offset(l.Text, offsetY), textColor, wrap: true);

            Color timeColor = item.IsMine ? Color.FromArgb(215, 225, 255) : theme.Muted;
            DrawText(g, item.Time.ToString("HH:mm"), SmallFont, Offset(l.Time, offsetY), timeColor, wrap: false);
        }

        /// <summary>Renkli daire içinde adın baş harfi.</summary>
        public void DrawAvatar(Graphics g, Rectangle bounds, string name)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(ChatTheme.AvatarColor(name)))
            {
                g.FillEllipse(brush, bounds);
            }
            DrawText(g, ChatTheme.Initial(name), AvatarFont, bounds, Color.White, wrap: false, center: true);
        }

        private static Rectangle Offset(Rectangle r, int dy) => new(r.X, r.Y + dy, r.Width, r.Height);

        /// <summary>Köşeleri ayrı ayrı yuvarlatılabilen dikdörtgen (0 = varsayılan yarıçap).</summary>
        protected static void FillRounded(Graphics g, Rectangle r, int radius, Color color, int tl, int tr, int br, int bl)
        {
            if (tl == 0) tl = radius;
            if (tr == 0) tr = radius;
            if (br == 0) br = radius;
            if (bl == 0) bl = radius;

            int max = Math.Min(r.Width, r.Height) / 2;
            tl = Math.Min(tl, max); tr = Math.Min(tr, max); br = Math.Min(br, max); bl = Math.Min(bl, max);

            using var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, tl * 2, tl * 2, 180, 90);
            path.AddArc(r.Right - tr * 2, r.Y, tr * 2, tr * 2, 270, 90);
            path.AddArc(r.Right - br * 2, r.Bottom - br * 2, br * 2, br * 2, 0, 90);
            path.AddArc(r.X, r.Bottom - bl * 2, bl * 2, bl * 2, 90, 90);
            path.CloseFigure();

            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }

        public void Dispose()
        {
            TextFont.Dispose();
            NameFont.Dispose();
            SmallFont.Dispose();
            AvatarFont.Dispose();
        }
    }

    /// <summary>
    /// Mesaj balonlarını alt alta gösteren, kaydırılabilir alan.
    /// Sadece ekranda görünen balonlar çizilir; en alttayken yeni mesaj gelince otomatik aşağı kayar.
    /// </summary>
    public class MessageView : Panel
    {
        private readonly List<ChatItem> _items = new();
        private BubbleRenderer _renderer = new(new FontFamily("Segoe UI"));

        public ChatTheme Theme { get; set; } = ChatTheme.Light;
        public IReadOnlyList<ChatItem> Items => _items;

        public MessageView()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        /// <summary>Çizim nesnesini değiştirir (ör. test için farklı yazı motoru).</summary>
        public void SetRenderer(BubbleRenderer renderer)
        {
            _renderer.Dispose();
            _renderer = renderer;
            RecalculateLayout();
        }

        public void AddItem(ChatItem item)
        {
            bool wasAtBottom = IsAtBottom();
            _items.Add(item);
            RecalculateLayout();
            if (wasAtBottom || item.IsMine) ScrollToBottom();
            Invalidate();
        }

        public void Clear()
        {
            _items.Clear();
            RecalculateLayout();
            Invalidate();
        }

        /// <summary>Verilen noktadaki balon (sağ tık → kopyala için).</summary>
        public ChatItem? ItemAt(Point clientPoint)
        {
            int y = clientPoint.Y - AutoScrollPosition.Y;
            return _items.FirstOrDefault(i => y >= i.Top && y < i.Top + i.Height);
        }

        private bool IsAtBottom() =>
            -AutoScrollPosition.Y + ClientSize.Height >= AutoScrollMinSize.Height - 30;

        public void ScrollToBottom()
        {
            AutoScrollPosition = new Point(0, Math.Max(0, AutoScrollMinSize.Height - ClientSize.Height));
            Invalidate();
        }

        /// <summary>Her balonun yüksekliğini genişliğe göre yeniden hesaplar (pencere boyutu değişince yazı yeniden kaydırılır).</summary>
        private void RecalculateLayout()
        {
            if (!IsHandleCreated) return;

            int width = ClientSize.Width;
            using Graphics g = CreateGraphics();

            int y = 6;
            ChatItem? previous = null;
            foreach (ChatItem item in _items)
            {
                item.Top = y;
                item.Height = _renderer.MeasureHeight(g, item, previous, width);
                y += item.Height;
                previous = item;
            }

            AutoScrollMinSize = new Size(0, y + 10);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RecalculateLayout();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            bool wasAtBottom = IsAtBottom();
            base.OnResize(eventargs);
            RecalculateLayout();
            if (wasAtBottom) ScrollToBottom();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Background);

            int scroll = -AutoScrollPosition.Y;
            int width = ClientSize.Width;
            int viewBottom = scroll + ClientSize.Height;

            if (_items.Count == 0)
            {
                TextRenderer.DrawText(g, "Henüz mesaj yok.\nSunucuya bağlanıp sohbete başlayın 👋", Font, ClientRectangle, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }

            ChatItem? previous = null;
            foreach (ChatItem item in _items)
            {
                if (item.Top + item.Height >= scroll && item.Top <= viewBottom)
                {
                    _renderer.Draw(g, item, previous, item.Top - scroll, width, Theme);
                }
                previous = item;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _renderer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Çevrimiçi kullanıcılar: avatar, ad ve "yazıyor..." durumu. ListBox'tan türer, kendisi çizer.</summary>
    public class UserListView : ListBox
    {
        private readonly BubbleRenderer _avatarRenderer = new(new FontFamily("Segoe UI"));
        private readonly Font _nameFont = new("Segoe UI", 10f, FontStyle.Bold);
        private readonly Font _statusFont = new("Segoe UI", 8.5f);

        public ChatTheme Theme { get; set; } = ChatTheme.Light;
        public string MyName { get; set; } = "";
        public ISet<string> TypingUsers { get; } = new HashSet<string>();

        public UserListView()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            using Graphics g = CreateGraphics();
            ItemHeight = (int)(46 * g.DpiY / 96f);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            string name = Items[e.Index]?.ToString() ?? "";
            Graphics g = e.Graphics;
            float scale = g.DpiY / 96f;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color back = selected ? Color.FromArgb(Theme.IsDark ? 70 : 35, Theme.Accent) : Theme.Panel;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, e.Bounds);
            using (var b = new SolidBrush(back)) g.FillRectangle(b, e.Bounds);

            int size = (int)(32 * scale);
            var avatar = new Rectangle(e.Bounds.X + (int)(8 * scale), e.Bounds.Y + (e.Bounds.Height - size) / 2, size, size);
            _avatarRenderer.DrawAvatar(g, avatar, name);

            // Çevrimiçi yeşil noktası
            int dot = (int)(10 * scale);
            using (var border = new SolidBrush(Theme.Panel)) g.FillEllipse(border, avatar.Right - dot + 1, avatar.Bottom - dot + 1, dot + 2, dot + 2);
            using (var green = new SolidBrush(Color.FromArgb(46, 190, 90))) g.FillEllipse(green, avatar.Right - dot + 2, avatar.Bottom - dot + 2, dot, dot);

            int textX = avatar.Right + (int)(10 * scale);
            var nameRect = new Rectangle(textX, e.Bounds.Y + (int)(5 * scale), e.Bounds.Right - textX - 4, e.Bounds.Height / 2);
            var statusRect = new Rectangle(textX, e.Bounds.Y + e.Bounds.Height / 2, e.Bounds.Right - textX - 4, e.Bounds.Height / 2 - (int)(4 * scale));

            string shownName = name == MyName ? $"{name} (sen)" : name;
            TextRenderer.DrawText(g, shownName, _nameFont, nameRect, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            bool typing = TypingUsers.Contains(name);
            TextRenderer.DrawText(g, typing ? "yazıyor…" : "çevrimiçi", _statusFont, statusRect, typing ? Theme.Accent : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _avatarRenderer.Dispose();
                _nameFont.Dispose();
                _statusFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
