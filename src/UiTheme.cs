using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace ImasKoreanPatcher
{
    // 배포 페이지(연두색 카드 + 분홍 머리띠 + 엑박 버튼)와 같은 느낌을 내기 위한 색과 글꼴.
    internal static class UiTheme
    {
        public static readonly Color PageBackground = Color.FromArgb(227, 244, 176);
        public static readonly Color TopBarBackground = Color.FromArgb(251, 253, 245);
        public static readonly Color TopBarLine = Color.FromArgb(159, 203, 58);
        public static readonly Color CardBackground = Color.FromArgb(251, 252, 244);
        public static readonly Color CardBorder = Color.FromArgb(185, 227, 65);
        public static readonly Color CardShadow = Color.FromArgb(205, 230, 137);
        public static readonly Color Text = Color.FromArgb(61, 58, 51);
        public static readonly Color SubText = Color.FromArgb(128, 122, 108);
        public static readonly Color Heading = Color.FromArgb(85, 112, 44);
        public static readonly Color Brand = Color.FromArgb(243, 78, 108);
        public static readonly Color PillTop = Color.FromArgb(242, 146, 192);
        public static readonly Color PillBottom = Color.FromArgb(233, 121, 171);
        public static readonly Color ButtonTop = Color.FromArgb(130, 182, 112);
        public static readonly Color ButtonBottom = Color.FromArgb(106, 159, 89);
        public static readonly Color ButtonRing = Color.FromArgb(169, 176, 168);
        public static readonly Color ProgressTop = Color.FromArgb(178, 221, 88);
        public static readonly Color ProgressBottom = Color.FromArgb(146, 189, 61);
        public static readonly Color Ready = Color.FromArgb(78, 138, 42);
        public static readonly Color Missing = Color.FromArgb(224, 70, 95);

        private static PrivateFontCollection titleFonts;

        // 배포 페이지 제목 글꼴(경기천년제목)과 같은 Assets\Fonts\title_Medium.ttf를 쓴다.
        public static void LoadTitleFont(string fontPath)
        {
            if (titleFonts != null || !File.Exists(fontPath))
            {
                return;
            }

            try
            {
                PrivateFontCollection fonts = new PrivateFontCollection();
                fonts.AddFontFile(fontPath);
                if (fonts.Families.Length > 0)
                {
                    titleFonts = fonts;
                }
            }
            catch
            {
                titleFonts = null;
            }
        }

        public static Font TitleFont(float size)
        {
            if (titleFonts != null)
            {
                return new Font(titleFonts.Families[0], size, FontStyle.Regular, GraphicsUnit.Point);
            }

            return new Font("Malgun Gothic", size, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            float diameter = Math.Min(radius * 2F, Math.Min(bounds.Width, bounds.Height));
            GraphicsPath path = new GraphicsPath();
            if (diameter <= 0F)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0F, 90F);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90F, 90F);
            path.CloseFigure();
            return path;
        }

        // 제목 글꼴은 힌팅을 쓰면 획이 깨져 보여서, 격자 맞춤 없이 부드럽게만 그린다.
        public static void PrepareGraphics(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static Color Mix(Color from, Color to, float amount)
        {
            return Color.FromArgb(
                (int)(from.R + (to.R - from.R) * amount),
                (int)(from.G + (to.G - from.G) * amount),
                (int)(from.B + (to.B - from.B) * amount));
        }
    }

    // 흰 바탕 + 연두 테두리 + 아래 그림자가 있는 둥근 카드.
    internal sealed class CardPanel : Panel
    {
        private const float Radius = 12F;
        private const float BorderWidth = 3F;
        private const int ShadowDepth = 4;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = UiTheme.CardBackground;
            Padding = new Padding(16, 14, 16, 16 + ShadowDepth);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outside = Parent != null ? Parent.BackColor : UiTheme.PageBackground;
            e.Graphics.Clear(outside);
            UiTheme.PrepareGraphics(e.Graphics);

            float half = BorderWidth / 2F;
            RectangleF card = new RectangleF(half, half, Width - BorderWidth - 1F, Height - BorderWidth - 1F - ShadowDepth);
            RectangleF shadow = card;
            shadow.Offset(0F, ShadowDepth);

            using (GraphicsPath shadowPath = UiTheme.RoundedRectangle(shadow, Radius))
            using (SolidBrush shadowBrush = new SolidBrush(UiTheme.CardShadow))
            {
                e.Graphics.FillPath(shadowBrush, shadowPath);
            }

            using (GraphicsPath cardPath = UiTheme.RoundedRectangle(card, Radius))
            using (SolidBrush fill = new SolidBrush(UiTheme.CardBackground))
            using (Pen border = new Pen(UiTheme.CardBorder, BorderWidth))
            {
                e.Graphics.FillPath(fill, cardPath);
                e.Graphics.DrawPath(border, cardPath);
            }
        }
    }

    // 상단 막대 왼쪽의 아이콘 + "아이돌마스터 한글패치" + 버전.
    internal sealed class BrandTitle : Control
    {
        private readonly Image icon;
        private readonly Font versionFont;

        public BrandTitle(string title, string version, Image icon)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = title;
            Version = version;
            this.icon = icon;
            Font = UiTheme.TitleFont(17F);
            versionFont = UiTheme.TitleFont(10.5F);
            ForeColor = UiTheme.Brand;
        }

        public string Version { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                versionFont.Dispose();
                if (icon != null)
                {
                    icon.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            UiTheme.PrepareGraphics(e.Graphics);

            float x = 0F;
            if (icon != null)
            {
                float iconHeight = 30F;
                float iconWidth = iconHeight * icon.Width / icon.Height;
                e.Graphics.DrawImage(icon, new RectangleF(x, (Height - iconHeight) / 2F, iconWidth, iconHeight));
                x += iconWidth + 10F;
            }

            SizeF titleSize = e.Graphics.MeasureString(Text, Font);
            float titleTop = (Height - titleSize.Height) / 2F;
            using (SolidBrush titleBrush = new SolidBrush(ForeColor))
            {
                e.Graphics.DrawString(Text, Font, titleBrush, x, titleTop);
            }

            if (!String.IsNullOrEmpty(Version))
            {
                // 버전은 제목 글자 아래쪽 줄에 맞춰 작게 붙인다.
                SizeF versionSize = e.Graphics.MeasureString(Version, versionFont);
                float versionTop = titleTop + titleSize.Height - versionSize.Height - 3F;
                using (SolidBrush versionBrush = new SolidBrush(UiTheme.Heading))
                {
                    e.Graphics.DrawString(Version, versionFont, versionBrush, x + titleSize.Width + 2F, versionTop);
                }
            }
        }
    }

    // 옵션 카드 안의 소제목. 첫 소제목이 아니면 위에 구분선을 긋는다.
    internal sealed class SectionLabel : Control
    {
        public const int DividerSpace = 14;

        public SectionLabel(string text, bool drawDivider)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = text;
            DrawDivider = drawDivider;
            Font = UiTheme.TitleFont(11.5F);
            ForeColor = UiTheme.Heading;
            BackColor = UiTheme.CardBackground;
        }

        public bool DrawDivider { get; private set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            UiTheme.PrepareGraphics(e.Graphics);

            float textTop = 0F;
            if (DrawDivider)
            {
                float lineY = DividerSpace / 2F;
                using (Pen divider = new Pen(UiTheme.CardShadow, 2F))
                {
                    e.Graphics.DrawLine(divider, 0F, lineY, Width, lineY);
                }
                textTop = DividerSpace;
            }

            RectangleF textBounds = new RectangleF(0F, textTop, Width, Height - textTop);
            using (StringFormat format = PillLabel.CreateCenteredFormat())
            using (SolidBrush brush = new SolidBrush(ForeColor))
            {
                format.Alignment = StringAlignment.Near;
                e.Graphics.DrawString(Text, Font, brush, textBounds, format);
            }
        }
    }

    // 카드 머리에 붙는 분홍색 띠 제목.
    internal sealed class PillLabel : Control
    {
        public PillLabel(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = text;
            Font = UiTheme.TitleFont(12F);
            ForeColor = Color.White;
            BackColor = UiTheme.CardBackground;
            Height = 34;
            Dock = DockStyle.Top;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            UiTheme.PrepareGraphics(e.Graphics);

            RectangleF bounds = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
            using (GraphicsPath path = UiTheme.RoundedRectangle(bounds, 8F))
            using (LinearGradientBrush brush = new LinearGradientBrush(bounds, UiTheme.PillTop, UiTheme.PillBottom, LinearGradientMode.Vertical))
            {
                e.Graphics.FillPath(brush, path);
            }

            using (StringFormat format = CreateCenteredFormat())
            using (SolidBrush textBrush = new SolidBrush(ForeColor))
            {
                e.Graphics.DrawString(Text, Font, textBrush, bounds, format);
            }
        }

        internal static StringFormat CreateCenteredFormat()
        {
            StringFormat format = new StringFormat();
            format.Alignment = StringAlignment.Center;
            format.LineAlignment = StringAlignment.Center;
            format.Trimming = StringTrimming.EllipsisCharacter;
            format.FormatFlags = StringFormatFlags.NoWrap;
            return format;
        }
    }

    internal enum XboxButtonBadge
    {
        A,
        B,
        X,
        Y
    }

    // 엑스박스 컨트롤러 버튼 모양의 둥근 아이콘이 붙은 초록 버튼.
    internal sealed class XboxButton : Control
    {
        private bool hovering;
        private bool pressing;

        public XboxButton(string text, XboxButtonBadge badge, float fontSize)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Text = text;
            Badge = badge;
            Font = UiTheme.TitleFont(fontSize);
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public XboxButtonBadge Badge { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovering = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovering = false;
            pressing = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressing = true;
                Focus();
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressing = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                OnClick(EventArgs.Empty);
            }
            base.OnKeyUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color outside = Parent != null ? Parent.BackColor : UiTheme.PageBackground;
            e.Graphics.Clear(outside);
            UiTheme.PrepareGraphics(e.Graphics);

            const float shadowDepth = 2F;
            float pressOffset = pressing && Enabled ? 1F : 0F;
            RectangleF body = new RectangleF(0F, pressOffset, Width - 1F, Height - 1F - shadowDepth);
            float radius = Math.Min(14F, body.Height / 3F);

            Color top = UiTheme.ButtonTop;
            Color bottom = UiTheme.ButtonBottom;
            if (!Enabled)
            {
                top = Color.FromArgb(196, 201, 190);
                bottom = Color.FromArgb(172, 178, 167);
            }
            else if (hovering)
            {
                top = UiTheme.Mix(top, Color.White, 0.12F);
                bottom = UiTheme.Mix(bottom, Color.White, 0.12F);
            }

            if (!pressing || !Enabled)
            {
                RectangleF shadow = body;
                shadow.Offset(0F, shadowDepth);
                using (GraphicsPath shadowPath = UiTheme.RoundedRectangle(shadow, radius))
                using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                {
                    e.Graphics.FillPath(shadowBrush, shadowPath);
                }
            }

            using (GraphicsPath path = UiTheme.RoundedRectangle(body, radius))
            using (LinearGradientBrush brush = new LinearGradientBrush(body, top, bottom, LinearGradientMode.Vertical))
            {
                e.Graphics.FillPath(brush, path);
            }

            RectangleF ring = RectangleF.Inflate(body, -1.5F, -1.5F);
            using (GraphicsPath ringPath = UiTheme.RoundedRectangle(ring, radius - 1.5F))
            using (Pen ringPen = new Pen(Focused && Enabled ? Color.White : UiTheme.ButtonRing, 3F))
            {
                e.Graphics.DrawPath(ringPen, ringPath);
            }

            float badgeSize = Math.Min(body.Height * 0.58F, 34F);
            float badgeLeft = body.Left + Math.Max(10F, body.Height * 0.22F);
            RectangleF badgeBounds = new RectangleF(badgeLeft, body.Top + (body.Height - badgeSize) / 2F, badgeSize, badgeSize);
            DrawBadge(e.Graphics, badgeBounds);

            RectangleF textBounds = new RectangleF(badgeBounds.Right + 6F, body.Top, body.Right - badgeBounds.Right - 14F, body.Height);
            using (StringFormat format = PillLabel.CreateCenteredFormat())
            using (SolidBrush textBrush = new SolidBrush(Enabled ? ForeColor : Color.FromArgb(245, 245, 240)))
            {
                e.Graphics.DrawString(Text, Font, textBrush, textBounds, format);
            }
        }

        private void DrawBadge(Graphics graphics, RectangleF bounds)
        {
            Color color = BadgeColor(Badge);
            if (!Enabled)
            {
                color = Color.FromArgb(150, 156, 146);
            }

            using (SolidBrush rim = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            {
                graphics.FillEllipse(rim, bounds);
            }

            RectangleF inner = RectangleF.Inflate(bounds, -2F, -2F);
            using (LinearGradientBrush fill = new LinearGradientBrush(inner, UiTheme.Mix(color, Color.White, 0.35F), color, LinearGradientMode.Vertical))
            {
                graphics.FillEllipse(fill, inner);
            }

            using (Font letterFont = new Font("Segoe UI", bounds.Height * 0.42F, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat format = PillLabel.CreateCenteredFormat())
            using (SolidBrush letterBrush = new SolidBrush(Color.White))
            {
                RectangleF letterBounds = inner;
                letterBounds.Offset(0F, 0.5F);
                graphics.DrawString(Badge.ToString(), letterFont, letterBrush, letterBounds, format);
            }
        }

        private static Color BadgeColor(XboxButtonBadge badge)
        {
            switch (badge)
            {
                case XboxButtonBadge.B:
                    return Color.FromArgb(214, 48, 56);
                case XboxButtonBadge.X:
                    return Color.FromArgb(40, 112, 214);
                case XboxButtonBadge.Y:
                    return Color.FromArgb(232, 172, 20);
                default:
                    return Color.FromArgb(96, 176, 44);
            }
        }
    }

    // 연두색으로 차오르는 둥근 진행 막대.
    internal sealed class ThemedProgressBar : Control
    {
        private int minimum;
        private int maximum = 100;
        private int value;

        public ThemedProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public int Minimum
        {
            get { return minimum; }
            set { minimum = value; Invalidate(); }
        }

        public int Maximum
        {
            get { return maximum; }
            set { maximum = value; Invalidate(); }
        }

        public int Value
        {
            get { return value; }
            set
            {
                this.value = Math.Max(minimum, Math.Min(maximum, value));
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color outside = Parent != null ? Parent.BackColor : UiTheme.PageBackground;
            e.Graphics.Clear(outside);
            UiTheme.PrepareGraphics(e.Graphics);

            RectangleF track = new RectangleF(1F, 3F, Width - 3F, Height - 7F);
            float radius = track.Height / 2F;
            using (GraphicsPath trackPath = UiTheme.RoundedRectangle(track, radius))
            using (SolidBrush trackBrush = new SolidBrush(UiTheme.CardBackground))
            {
                e.Graphics.FillPath(trackBrush, trackPath);
            }

            int range = Math.Max(1, maximum - minimum);
            float ratio = (value - minimum) / (float)range;
            if (ratio > 0F)
            {
                RectangleF fill = RectangleF.Inflate(track, -3F, -3F);
                fill.Width = Math.Max(fill.Height, fill.Width * ratio);
                using (GraphicsPath fillPath = UiTheme.RoundedRectangle(fill, fill.Height / 2F))
                using (LinearGradientBrush fillBrush = new LinearGradientBrush(fill, UiTheme.ProgressTop, UiTheme.ProgressBottom, LinearGradientMode.Vertical))
                {
                    e.Graphics.FillPath(fillBrush, fillPath);
                }
            }

            using (GraphicsPath borderPath = UiTheme.RoundedRectangle(track, radius))
            using (Pen border = new Pen(UiTheme.CardBorder, 2F))
            {
                e.Graphics.DrawPath(border, borderPath);
            }
        }
    }

    // 파일을 끌어다 놓는 점선 영역.
    internal sealed class DropZone : Control
    {
        private readonly Font hintFont;

        public DropZone(string title, string hint)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = title;
            Hint = hint;
            Font = UiTheme.TitleFont(13F);
            hintFont = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = UiTheme.CardBackground;
            Cursor = Cursors.Hand;
        }

        public string Hint { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hintFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            UiTheme.PrepareGraphics(e.Graphics);

            RectangleF zone = new RectangleF(1F, 1F, Width - 3F, Height - 3F);
            using (GraphicsPath path = UiTheme.RoundedRectangle(zone, 10F))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(244, 250, 226)))
            using (Pen border = new Pen(UiTheme.TopBarLine, 2F))
            {
                border.DashStyle = DashStyle.Dash;
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }

            // 제목과 안내 문구를 한 덩어리로 보고 세로 가운데에 놓는다.
            const float gap = 8F;
            float titleHeight = e.Graphics.MeasureString(Text, Font).Height;
            float hintHeight = e.Graphics.MeasureString(Hint, hintFont).Height;
            float top = zone.Top + (zone.Height - titleHeight - gap - hintHeight) / 2F;
            RectangleF titleBounds = new RectangleF(zone.Left + 8F, top, zone.Width - 16F, titleHeight);
            RectangleF hintBounds = new RectangleF(zone.Left + 8F, top + titleHeight + gap, zone.Width - 16F, hintHeight);
            using (StringFormat format = PillLabel.CreateCenteredFormat())
            using (SolidBrush titleBrush = new SolidBrush(UiTheme.Heading))
            using (SolidBrush hintBrush = new SolidBrush(UiTheme.SubText))
            {
                e.Graphics.DrawString(Text, Font, titleBrush, titleBounds, format);
                e.Graphics.DrawString(Hint, hintFont, hintBrush, hintBounds, format);
            }
        }
    }
}
