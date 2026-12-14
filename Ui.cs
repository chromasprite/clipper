using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    static class Theme
    {
        public static Color Back = Color.FromArgb(14, 14, 20);
        public static Color Surface = Color.FromArgb(24, 24, 34);
        public static Color Raised = Color.FromArgb(38, 38, 52);
        public static Color Accent = Color.FromArgb(236, 64, 88);
        public static Color Warm = Color.FromArgb(255, 132, 86);
        public static Color Muted = Color.FromArgb(146, 146, 168);
        public static Color Good = Color.FromArgb(82, 224, 148);

        static float scale;

        public static int P(float value)
        {
            if (scale == 0)
                using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                    scale = graphics.DpiX / 96f;
            return (int)Math.Round(value * scale);
        }

        public static Color Mix(Color from, Color to, float amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb((int)(from.A + (to.A - from.A) * amount), (int)(from.R + (to.R - from.R) * amount), (int)(from.G + (to.G - from.G) * amount), (int)(from.B + (to.B - from.B) * amount));
        }

        public static GraphicsPath Round(RectangleF area, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float size = Math.Max(1, Math.Min(radius * 2, Math.Min(area.Width, area.Height)));
            path.AddArc(area.X, area.Y, size, size, 180, 90);
            path.AddArc(area.Right - size, area.Y, size, size, 270, 90);
            path.AddArc(area.Right - size, area.Bottom - size, size, size, 0, 90);
            path.AddArc(area.X, area.Bottom - size, size, size, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Fill(Graphics graphics, RectangleF area, float radius, Color color)
        {
            using (var path = Round(area, radius))
            using (var brush = new SolidBrush(color))
                graphics.FillPath(brush, path);
        }

        public static void Gradient(Graphics graphics, RectangleF area, float radius, float light)
        {
            if (area.Width < 1 || area.Height < 1)
                return;
            using (var path = Round(area, radius))
            using (var brush = new LinearGradientBrush(new RectangleF(area.X - 1, area.Y, area.Width + 2, area.Height), Mix(Accent, Color.White, light), Mix(Warm, Color.White, light), 0f))
                graphics.FillPath(brush, path);
        }

        public static void Write(Graphics graphics, string text, float size, Color color, RectangleF area, StringAlignment align = StringAlignment.Near, FontStyle style = FontStyle.Regular)
        {
            using (var font = new Font("Segoe UI", size, style))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                graphics.DrawString(text, font, brush, area, format);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string name, string list);

        public static void Dark(Control control)
        {
            control.HandleCreated += (s, e) =>
            {
                try
                {
                    int on = 1;
                    if (control is Form)
                        DwmSetWindowAttribute(control.Handle, 20, ref on, 4);
                    else
                        SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            };
        }
    }

    class Anim
    {
        static List<Anim> running = new List<Anim>();
        static System.Windows.Forms.Timer timer;
        static Stopwatch clock = new Stopwatch();

        public float Value, Target;
        Action changed;
        float speed;

        public Anim(Action changed, float speed = 0.22f)
        {
            this.changed = changed;
            this.speed = speed;
        }

        public void To(float target)
        {
            Target = target;
            if (timer == null)
            {
                timer = new System.Windows.Forms.Timer { Interval = 15 };
                timer.Tick += (s, e) =>
                {
                    double frames = Math.Min(8, clock.Elapsed.TotalMilliseconds / 15);
                    clock.Restart();
                    foreach (Anim anim in running.ToArray())
                    {
                        anim.Value += (anim.Target - anim.Value) * (float)(1 - Math.Pow(1 - anim.speed, frames));
                        if (Math.Abs(anim.Target - anim.Value) < 0.004f)
                        {
                            anim.Value = anim.Target;
                            running.Remove(anim);
                        }
                        anim.changed();
                    }
                    if (running.Count == 0)
                        timer.Stop();
                };
            }
            if (!running.Contains(this))
                running.Add(this);
            if (!timer.Enabled)
                clock.Restart();
            timer.Start();
        }
    }

    class Smooth : Control
    {
        protected Anim hover;

        public Smooth()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            hover = new Anim(Invalidate);
            BackColor = Theme.Back;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (BackColor == Theme.Back)
                Themes.Backdrop(e.Graphics, this);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover.To(1);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover.To(0);
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            base.OnPaint(e);
        }
    }

    class Pill : Smooth
    {
        public bool Primary;
        Anim press;

        public Pill(string text, int width, Action click)
        {
            Text = text;
            Size = new Size(Theme.P(width), Theme.P(40));
            Margin = new Padding(0, 0, Theme.P(10), 0);
            Cursor = Cursors.Hand;
            press = new Anim(Invalidate, 0.4f);
            Click += (s, e) => click();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            press.To(1);
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            press.To(0);
            base.OnMouseUp(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            RectangleF area = new RectangleF(0, 0, Width - 1, Height - 1);
            area.Inflate(-press.Value * Theme.P(3), -press.Value * Theme.P(2));
            if (Primary)
                Theme.Gradient(e.Graphics, area, Theme.P(12), hover.Value * 0.18f);
            else
                Theme.Fill(e.Graphics, area, Theme.P(12), Theme.Mix(Theme.Raised, Theme.Mix(Theme.Raised, Color.White, 0.12f), hover.Value));
            Theme.Write(e.Graphics, Text, 10, Color.White, area, StringAlignment.Center, FontStyle.Bold);
        }
    }

    class Toggle : Smooth
    {
        Anim knob;
        bool value;

        public Toggle(bool start)
        {
            Size = new Size(Theme.P(48), Theme.P(26));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
            knob = new Anim(Invalidate);
            value = start;
            knob.Value = knob.Target = start ? 1 : 0;
        }

        public bool Checked { get { return value; } }

        protected override void OnClick(EventArgs e)
        {
            value = !value;
            knob.To(value ? 1 : 0);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f, Theme.Mix(Theme.Raised, Theme.Accent, knob.Value));
            float size = Height - Theme.P(8) + hover.Value * Theme.P(2);
            using (var brush = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(brush, Theme.P(4) - hover.Value * Theme.P(1) + knob.Value * (Width - Height), (Height - 1 - size) / 2f, size, size);
        }
    }

    class Segments : Smooth
    {
        string[] items;
        Anim slide;
        public int Index;

        public Segments(string[] items, int index)
        {
            this.items = items;
            Index = Math.Max(0, Math.Min(index, items.Length - 1));
            Size = new Size(Theme.P(300), Theme.P(34));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
            slide = new Anim(Invalidate);
            slide.Value = slide.Target = Index;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Index = Math.Max(0, Math.Min(items.Length - 1, e.X * items.Length / Width));
            slide.To(Index);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float width = (Width - 1f) / items.Length;
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(10), Theme.Raised);
            Theme.Gradient(e.Graphics, new RectangleF(slide.Value * width + Theme.P(3), Theme.P(3), width - Theme.P(6), Height - Theme.P(7)), Theme.P(8), 0);
            for (int i = 0; i < items.Length; i++)
                Theme.Write(e.Graphics, items[i], 9.5f, Theme.Mix(Color.White, Theme.Muted, Math.Abs(slide.Value - i)), new RectangleF(i * width, 0, width, Height), StringAlignment.Center);
        }
    }

    class Slider : Smooth
    {
        int minimum, maximum, step;
        string unit;
        public int Value;

        public Slider(int value, int minimum, int maximum, int step, string unit)
        {
            this.minimum = minimum;
            this.maximum = maximum;
            this.step = step;
            this.unit = unit;
            Value = Math.Max(minimum, Math.Min(value, maximum));
            Size = new Size(Theme.P(300), Theme.P(34));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
        }

        int Track { get { return Width - Theme.P(90); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Move(e.X);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                Move(e.X);
            base.OnMouseMove(e);
        }

        new void Move(int x)
        {
            float amount = Math.Max(0, Math.Min(1, (x - Theme.P(10)) / (float)(Track - Theme.P(20))));
            Value = Math.Max(minimum, Math.Min(maximum, (int)Math.Round((minimum + amount * (maximum - minimum)) / step) * step));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float x = Theme.P(10) + (Value - minimum) / (float)(maximum - minimum) * (Track - Theme.P(20));
            float middle = Height / 2f;
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(4), middle - Theme.P(3), Track - Theme.P(8), Theme.P(6)), Theme.P(3), Theme.Raised);
            Theme.Gradient(e.Graphics, new RectangleF(Theme.P(4), middle - Theme.P(3), x - Theme.P(4), Theme.P(6)), Theme.P(3), 0);
            float size = Theme.P(14) + hover.Value * Theme.P(5);
            using (var brush = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(brush, x - size / 2, middle - size / 2, size, size);
            Theme.Write(e.Graphics, Value + unit, 9.5f, Color.White, new RectangleF(Track, 0, Width - Track, Height), StringAlignment.Far);
        }
    }

    class Nav : Smooth
    {
        string[] items = { "Library", "Settings" };
        Anim slide;
        int over = -1;
        int selected;
        public Action<int> Picked;

        public Nav()
        {
            slide = new Anim(Invalidate);
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
        }

        public void Select(int index)
        {
            selected = index;
            slide.To(index);
        }

        int Hit(int y)
        {
            int index = (y - Theme.P(90)) / Theme.P(52);
            return y >= Height - Theme.P(78) && y < Height - Theme.P(44) ? 2 : y >= Theme.P(90) && index < items.Length ? index : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (over != Hit(e.Y))
            {
                over = Hit(e.Y);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            over = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Hit(e.Y) >= 0)
                Picked(Hit(e.Y));
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var brush = new SolidBrush(Theme.Accent))
                e.Graphics.FillEllipse(brush, Theme.P(24), Theme.P(32), Theme.P(14), Theme.P(14));
            Theme.Write(e.Graphics, "Clipper", 15, Color.White, new RectangleF(Theme.P(46), Theme.P(22), Width, Theme.P(34)), StringAlignment.Near, FontStyle.Bold);
            Theme.Write(e.Graphics, "Statistics", 9, over == 2 || selected == 2 ? Color.White : Theme.Muted, new RectangleF(Theme.P(20), Height - Theme.P(74), Width, Theme.P(24)), StringAlignment.Near, selected == 2 ? FontStyle.Bold : FontStyle.Regular);
            if (selected < items.Length)
                Theme.Gradient(e.Graphics, new RectangleF(Theme.P(14), Theme.P(94) + slide.Value * Theme.P(52), Width - Theme.P(28), Theme.P(42)), Theme.P(12), 0);
            Theme.Write(e.Graphics, "Version " + Program.Version, 8.5f, Theme.Muted, new RectangleF(Theme.P(20), Height - Theme.P(40), Width, Theme.P(24)));
            for (int i = 0; i < items.Length; i++)
                Theme.Write(e.Graphics, items[i], 11, i == over || i == selected ? Color.White : Theme.Muted, new RectangleF(Theme.P(32), Theme.P(94 + i * 52), Width, Theme.P(42)));
        }
    }

    class StatusCard : Smooth
    {
        System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 33 };
        Stopwatch clock = Stopwatch.StartNew();
        Anim fill;
        string state = "Starting...";
        string detail = "";

        public StatusCard()
        {
            fill = new Anim(Invalidate, 0.1f);
            pulse.Tick += (s, e) => Invalidate(new Rectangle(0, 0, Theme.P(110), Theme.P(100)));
        }

        public void Set(string newState, string newDetail, float ratio)
        {
            if (fill.Target != ratio)
                fill.To(ratio);
            if (state == newState && detail == newDetail)
                return;
            state = newState;
            detail = newDetail;
            Invalidate();
        }

        public bool Pulsing { set { pulse.Enabled = value; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Color color = state == "Recording" ? Theme.Good : state == "Recording failed" ? Theme.Accent : Color.FromArgb(255, 200, 80);
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(18), Theme.Surface);
            float wave = state == "Recording" ? clock.ElapsedMilliseconds % 1600 / 1600f : 1;
            using (var ring = new SolidBrush(Color.FromArgb((int)(110 * (1 - wave)), color)))
                e.Graphics.FillEllipse(ring, Theme.P(50) - Theme.P(10 + 20 * wave), Theme.P(46) - Theme.P(10 + 20 * wave), Theme.P(20 + 40 * wave), Theme.P(20 + 40 * wave));
            using (var dot = new SolidBrush(color))
                e.Graphics.FillEllipse(dot, Theme.P(40), Theme.P(36), Theme.P(20), Theme.P(20));
            Theme.Write(e.Graphics, state, 18, Color.White, new RectangleF(Theme.P(90), Theme.P(14), Width - Theme.P(110), Theme.P(38)), StringAlignment.Near, FontStyle.Bold);
            Theme.Write(e.Graphics, detail, 10, Theme.Muted, new RectangleF(Theme.P(92), Theme.P(52), Width - Theme.P(110), Theme.P(22)));
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(30), Height - Theme.P(22), Width - Theme.P(60), Theme.P(6)), Theme.P(3), Theme.Raised);
            if (fill.Value > 0.01f)
                Theme.Gradient(e.Graphics, new RectangleF(Theme.P(30), Height - Theme.P(22), (Width - Theme.P(60)) * fill.Value, Theme.P(6)), Theme.P(3), 0);
        }
    }

    class ClipItem
    {
        public string Path, Name, Info;
        public Image Thumb;
        public Bitmap Ready;
        public Anim Hover;
    }

    class Gallery : Smooth
    {
        public List<ClipItem> Items = new List<ClipItem>();
        public ClipItem Selected;
        public Action Activated, Renamed, Deleted, Located, Copied, Uploaded, External;
        ContextMenu menu;
        Anim scroll, enter;
        ClipItem over;

        public Gallery()
        {
            scroll = new Anim(Invalidate);
            enter = new Anim(Invalidate, 0.14f);
            SetStyle(ControlStyles.Selectable, true);
            menu = new ContextMenu(new[]
            {
                new MenuItem("Play", (s, e) => Activated()),
                new MenuItem("Rename", (s, e) => Renamed()),
                new MenuItem("Delete", (s, e) => Deleted()),
                new MenuItem("Copy for Discord", (s, e) => Copied()),
                new MenuItem("Upload to Clipper Cloud", (s, e) => Uploaded()),
                new MenuItem("Show in folder", (s, e) => Located()),
                new MenuItem("Open externally", (s, e) => External())
            });
        }

        public void Reset()
        {
            foreach (ClipItem item in Items)
                if (item.Ready != null)
                    item.Ready.Dispose();
            Items.Clear();
            Selected = over = null;
            scroll.Value = scroll.Target = 0;
            enter.Value = 0;
            enter.To(1);
        }

        int Columns { get { return Math.Max(1, Width / Theme.P(230)); } }

        RectangleF Area(int index)
        {
            float width = (Width - Theme.P(14) * (Columns - 1f)) / Columns;
            float height = width * 9 / 16 + Theme.P(58);
            return new RectangleF(index % Columns * (width + Theme.P(14)), index / Columns * (height + Theme.P(14)) - scroll.Value + Theme.P(4), width, height);
        }

        RectangleF Chip(RectangleF card, int index)
        {
            return new RectangleF(card.Right - Theme.P(158 - index * 74), card.Y + Theme.P(14), Theme.P(68), Theme.P(26));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Selected != null && e.KeyCode == Keys.F2)
                Renamed();
            else if (Selected != null && e.KeyCode == Keys.Delete)
                Deleted();
            else if (Selected != null && e.KeyCode == Keys.Enter)
                Activated();
            base.OnKeyDown(e);
        }

        static Bitmap Picture(ClipItem item, Size size)
        {
            if (item.Ready != null && item.Ready.Size == size)
                return item.Ready;
            if (item.Ready != null)
                item.Ready.Dispose();
            item.Ready = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(item.Ready))
            using (var path = Theme.Round(new RectangleF(0, 0, size.Width, size.Height), Theme.P(10)))
            using (var brush = new SolidBrush(Color.Black))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(brush, path);
                if (item.Thumb != null)
                {
                    graphics.SetClip(path);
                    graphics.DrawImage(item.Thumb, 0, 0, size.Width, size.Height);
                }
            }
            return item.Ready;
        }

        ClipItem Hit(Point point)
        {
            return Items.Where((item, i) => Area(i).Contains(point)).FirstOrDefault();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Items.Count > 0)
                scroll.To(Math.Max(0, Math.Min(scroll.Target - e.Delta, Area(Items.Count - 1).Bottom + scroll.Value - Height + Theme.P(8))));
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            ClipItem hit = Hit(e.Location);
            if (hit != over)
            {
                if (over != null)
                    over.Hover.To(0);
                if (hit != null)
                    hit.Hover.To(1);
                over = hit;
                Cursor = hit == null ? Cursors.Default : Cursors.Hand;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (over != null)
                over.Hover.To(0);
            over = null;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            Selected = Hit(e.Location);
            Invalidate();
            if (Selected != null)
            {
                RectangleF card = Area(Items.IndexOf(Selected));
                card.Offset(0, -Selected.Hover.Value * Theme.P(4));
                if (e.Button == MouseButtons.Right)
                    menu.Show(this, e.Location);
                else if (Chip(card, 0).Contains(e.Location))
                    Renamed();
                else if (Chip(card, 1).Contains(e.Location))
                    Deleted();
                else if (e.Button == MouseButtons.Left)
                    Activated();
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Items.Count == 0)
                Theme.Write(e.Graphics, "No clips yet. Press your hotkey to save one.", 11, Theme.Muted, ClientRectangle, StringAlignment.Center);
            for (int i = 0; i < Items.Count; i++)
            {
                ClipItem item = Items[i];
                RectangleF card = Area(i);
                card.Offset(0, (1 - enter.Value) * Theme.P(20 + Math.Min(i, 12) * 14) - item.Hover.Value * Theme.P(4));
                if (card.Bottom < 0 || card.Top > Height)
                    continue;
                Theme.Fill(e.Graphics, card, Theme.P(14), Theme.Mix(Theme.Surface, Theme.Raised, item.Hover.Value));
                RectangleF picture = new RectangleF(card.X + Theme.P(8), card.Y + Theme.P(8), card.Width - Theme.P(16), (card.Width - Theme.P(16)) * 9 / 16);
                e.Graphics.DrawImageUnscaled(Picture(item, Size.Round(picture.Size)), Point.Round(picture.Location));
                if (item.Hover.Value > 0.02f)
                {
                    float x = picture.X + picture.Width / 2, y = picture.Y + picture.Height / 2;
                    using (var circle = new SolidBrush(Color.FromArgb((int)(190 * item.Hover.Value), 0, 0, 0)))
                        e.Graphics.FillEllipse(circle, x - Theme.P(22), y - Theme.P(22), Theme.P(44), Theme.P(44));
                    using (var play = new SolidBrush(Color.FromArgb((int)(255 * item.Hover.Value), Color.White)))
                        e.Graphics.FillPolygon(play, new[] { new PointF(x - Theme.P(6), y - Theme.P(10)), new PointF(x + Theme.P(11), y), new PointF(x - Theme.P(6), y + Theme.P(10)) });
                }
                for (int chip = 0; chip < 2 && item.Hover.Value > 0.02f; chip++)
                {
                    Theme.Fill(e.Graphics, Chip(card, chip), Theme.P(8), Color.FromArgb((int)(220 * item.Hover.Value), chip == 0 ? Theme.Raised : Theme.Accent));
                    Theme.Write(e.Graphics, chip == 0 ? "Rename" : "Delete", 8.5f, Color.FromArgb((int)(255 * item.Hover.Value), Color.White), Chip(card, chip), StringAlignment.Center);
                }
                Theme.Write(e.Graphics, item.Name, 9.5f, Color.White, new RectangleF(card.X + Theme.P(8), picture.Bottom + Theme.P(4), card.Width - Theme.P(16), Theme.P(22)));
                Theme.Write(e.Graphics, item.Info, 8.5f, Theme.Muted, new RectangleF(card.X + Theme.P(8), picture.Bottom + Theme.P(24), card.Width - Theme.P(16), Theme.P(20)));
                if (item == Selected)
                    using (var path = Theme.Round(card, Theme.P(14)))
                    using (var pen = new Pen(Theme.Accent, Theme.P(2)))
                        e.Graphics.DrawPath(pen, path);
            }
        }
    }

    class Toast : Form
    {
        static Toast current;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2600 };
        Anim show;
        string message;
        float ratio = -1;

        Toast(string text)
        {
            message = text;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Theme.Surface;
            Size = new Size(Theme.P(360), Theme.P(70));
            Opacity = 0;
            Location = new Point(Screen.PrimaryScreen.WorkingArea.Right, Screen.PrimaryScreen.WorkingArea.Bottom - Height - Theme.P(16));
            show = new Anim(Place, 0.45f);
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                show.To(0);
            };
        }

        void Place()
        {
            if (IsDisposed)
                return;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - (int)(show.Value * (Width + Theme.P(16))), area.Bottom - Height - Theme.P(16));
            Opacity = show.Value;
            if (Visible && show.Value == 0 && show.Target == 0)
                Close();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000080;
                return parameters;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Theme.Gradient(e.Graphics, new RectangleF(0, 0, Theme.P(6), Height), 0, 0);
            Theme.Write(e.Graphics, "Clipper", 10, Color.White, new RectangleF(Theme.P(20), Theme.P(10), Width - Theme.P(30), Theme.P(24)), StringAlignment.Near, FontStyle.Bold);
            Theme.Write(e.Graphics, message, 9, Theme.Muted, new RectangleF(Theme.P(20), Theme.P(34), Width - Theme.P(30), Theme.P(24)));
            if (ratio >= 0)
                Theme.Gradient(e.Graphics, new RectangleF(Theme.P(20), Height - Theme.P(9), (Width - Theme.P(36)) * ratio, Theme.P(4)), Theme.P(2), 0);
        }

        public static void Progress(string text, float amount)
        {
            if (current == null || current.IsDisposed || current.ratio < 0)
                Pop(text);
            if (current == null || current.IsDisposed)
                return;
            current.timer.Stop();
            current.show.To(1);
            current.message = text;
            current.ratio = amount;
            current.Invalidate();
        }

        public static void Pop(string text)
        {
            if (current != null && !current.IsDisposed)
                current.Close();
            try
            {
                current = new Toast(text);
                current.Show();
                current.show.To(1);
                current.timer.Start();
            }
            catch (Exception error) { global::Clipper.Log.Add("Popup failed: " + error.Message); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                timer.Dispose();
            base.Dispose(disposing);
        }
    }

    class KeyBox : Pill
    {
        public Keys Key;
        public Action<bool> Capturing;
        bool listening;

        public KeyBox(Keys key, Action<bool> capturing) : base(Settings.Describe(key), 200, () => { })
        {
            Key = key;
            Capturing = capturing;
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.Selectable, true);
        }

        void Finish(Keys key)
        {
            listening = false;
            Key = key;
            Text = Settings.Describe(key);
            Capturing(false);
        }

        protected override void OnClick(EventArgs e)
        {
            listening = true;
            Text = "Press any keys...";
            Capturing(true);
            Focus();
            base.OnClick(e);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            Keys code = data & Keys.KeyCode;
            if (!listening)
                return base.ProcessCmdKey(ref message, data);
            if (code == Keys.Escape)
                Finish(Key);
            else if (code != Keys.ControlKey && code != Keys.ShiftKey && code != Keys.Menu && code != Keys.LWin && code != Keys.RWin)
                Finish(data);
            return true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (listening && e.KeyCode == Keys.PrintScreen)
                Finish(e.KeyData);
            base.OnKeyUp(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (listening)
                Finish(Key);
            base.OnLostFocus(e);
        }
    }

    static class Chiptune
    {
        static System.Media.SoundPlayer[] players = { Make(330), Make(880) };

        public static void Play(bool success)
        {
            players[success ? 1 : 0].Play();
        }

        static System.Media.SoundPlayer Make(int pitch)
        {
            MemoryStream stream = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(stream);
            int total = 2646;
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + total * 2);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(22050);
            writer.Write(44100);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write(total * 2);
            for (int i = 0; i < total; i++)
                writer.Write((short)(Math.Sin(2 * Math.PI * pitch * i / 22050) * Math.Sin(Math.PI * i / total) * 2200));
            stream.Position = 0;
            System.Media.SoundPlayer player = new System.Media.SoundPlayer(stream);
            player.Load();
            return player;
        }
    }

    public class MainForm : Form
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOperation
        {
            public IntPtr Window;
            public uint Function;
            public string From, To;
            public ushort Flags;
            public bool Aborted;
            public IntPtr Mappings;
            public string Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref FileOperation operation);

        public Action Toggle = delegate { };
        public Action Apply = delegate { };
        public Action Quit = delegate { };
        public Action Upgrade = delegate { };
        public Action Save = delegate { };
        public Action<bool> Capturing = delegate { };

        Settings settings;
        Nav nav = new Nav();
        Panel host = new Sheet();
        List<Panel> pages = new List<Panel>();
        StatusCard card = new StatusCard();
        Pill toggle;
        Gallery gallery = new Gallery();
        StatsView statistics = new StatsView { Dock = DockStyle.Fill };
        Player player = new Player { Dock = DockStyle.Fill, Visible = false };
        Anim slide;
        int page;
        int generation;
        Dictionary<string, Image> thumbs = new Dictionary<string, Image>();

        public MainForm(Settings current)
        {
            settings = current;
            Text = "Clipper";
            Font = new Font("Segoe UI", 10);
            BackColor = Theme.Back;
            ForeColor = Color.White;
            ClientSize = new Size(Theme.P(980), Theme.P(680));
            MinimumSize = new Size(Theme.P(900), Theme.P(560));
            StartPosition = FormStartPosition.CenterScreen;
            Theme.Dark(this);
            slide = new Anim(Place);

            nav.Dock = DockStyle.Left;
            nav.Width = Theme.P(180);
            nav.Picked = Open;
            host.Dock = DockStyle.Fill;
            host.Resize += (s, e) => Place();
            Controls.Add(host);
            Controls.Add(nav);

            pages.Add(Library());
            pages.Add(Options());
            Panel stats = new Sheet();
            stats.Controls.Add(statistics);
            pages.Add(stats);
            foreach (Panel panel in pages)
            {
                panel.Visible = false;
                host.Controls.Add(panel);
            }
            Themes.Use(settings.Skin, this);
            VisibleChanged += (s, e) => card.Pulsing = Visible && page == 0;
            Open(0);
        }

        void Place()
        {
            if (page < pages.Count)
                pages[page].Bounds = new Rectangle(Theme.P(24), Theme.P(24) + (page == 1 ? 0 : (int)((1 - slide.Value) * Theme.P(26))), Math.Max(0, host.Width - Theme.P(48)), Math.Max(0, host.Height - Theme.P(48)));
            if (page < pages.Count && Themes.Current != Themes.All[0])
                pages[page].Invalidate(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate(true);
        }

        public void Open(int index)
        {
            if (index != 0 && pages.Count > 0)
                StopWatching();
            if (!pages[index].Visible)
            {
                page = index;
                slide.Value = 0;
                Place();
                for (int i = 0; i < pages.Count; i++)
                    pages[i].Visible = i == index;
                slide.To(1);
                nav.Select(index);
                if (index == 2)
                    statistics.Reload();
                card.Pulsing = Visible && index == 0;
            }
            if (index == 0 && IsHandleCreated)
                LoadClips();
        }

        static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new Strip { Dock = DockStyle.Top, Height = Theme.P(68), Padding = new Padding(0, Theme.P(14), 0, Theme.P(14)), WrapContents = false };
            row.Controls.AddRange(controls);
            return row;
        }

        Label detected = new Label { Size = new Size(Theme.P(290), Theme.P(30)), ForeColor = Color.White, BackColor = Theme.Surface, TextAlign = ContentAlignment.MiddleRight };

        public void ShowStatus(string state, string info, bool active, float ratio)
        {
            card.Set(state, info, ratio);
            detected.Text = settings.App != "auto" ? "Auto-detect is off" : settings.Game ?? (Games.Seen == "" ? "Nothing yet" : "No game, last: " + Games.Seen);
            string label = active ? "Pause" : "Record";
            if (toggle.Text != label)
                toggle.Text = label;
        }

        Panel Library()
        {
            Panel panel = new Sheet();
            gallery.Dock = DockStyle.Fill;
            gallery.Activated = () => Selected(path =>
            {
                Show(panel, true);
                player.Play(path);
            });
            gallery.Copied = () => Selected(path => Share.Copy(this, path));
            gallery.External = () => Selected(path => Process.Start(path));
            player.Copied = path => Share.Copy(this, path);
            gallery.Uploaded = () => Selected(path => Cloud.Upload(this, settings, path));
            player.Uploaded = path => Cloud.Upload(this, settings, path);
            player.Closed = () =>
            {
                Show(panel, false);
                LoadClips();
            };
            gallery.Renamed = () => Selected(Rename);
            gallery.Deleted = () => Selected(Recycle);
            gallery.Located = () => Selected(path => Process.Start("explorer.exe", "/select,\"" + path + "\""));
            card.Dock = DockStyle.Top;
            card.Height = Theme.P(108);
            toggle = new Pill("Pause", 110, () => Toggle());
            panel.Controls.Add(gallery);
            panel.Controls.Add(Row(
                new Pill("Save clip", 120, () => Save()) { Primary = true },
                toggle,
                new Pill("Open folder", 130, () =>
                {
                    Directory.CreateDirectory(settings.Folder);
                    Process.Start(settings.Folder);
                }),
                new Pill("Refresh", 100, LoadClips)));
            panel.Controls.Add(card);
            panel.Controls.Add(player);
            return panel;
        }

        void Show(Panel panel, bool watching)
        {
            foreach (Control control in panel.Controls)
                control.Visible = (control == player) == watching;
        }

        void StopWatching()
        {
            player.Shutdown();
            Show((Panel)player.Parent, false);
        }

        void Selected(Action<string> action)
        {
            if (gallery.Selected == null)
                return;
            try { action(gallery.Selected.Path); }
            catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
        }

        void Rename(string path)
        {
            using (var dialog = new Form { Text = "Rename clip", ClientSize = new Size(Theme.P(360), Theme.P(110)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Theme.Back })
            {
                Theme.Dark(dialog);
                var name = new TextBox { Text = Path.GetFileNameWithoutExtension(path), Bounds = new Rectangle(Theme.P(14), Theme.P(16), Theme.P(332), Theme.P(26)), BackColor = Theme.Raised, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
                var accept = new Pill("Rename", 110, () => dialog.DialogResult = DialogResult.OK) { Primary = true, Location = new Point(Theme.P(236), Theme.P(58)) };
                name.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                        dialog.DialogResult = DialogResult.OK;
                };
                dialog.Controls.Add(name);
                dialog.Controls.Add(accept);
                if (dialog.ShowDialog(this) != DialogResult.OK || name.Text.Trim().Length == 0)
                    return;
                if (name.Text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new Exception("That name has characters Windows does not allow.");
                File.Move(path, Path.Combine(Path.GetDirectoryName(path), name.Text.Trim() + ".mp4"));
            }
            LoadClips();
        }

        void Recycle(string path)
        {
            if (MessageBox.Show("Move " + Path.GetFileName(path) + " to the Recycle Bin?", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            FileOperation operation = new FileOperation { Window = Handle, Function = 3, From = path + "\0\0", Flags = 0x50 };
            SHFileOperation(ref operation);
            LoadClips();
        }

        public void LoadClips()
        {
            int current = ++generation;
            gallery.Reset();
            if (!Directory.Exists(settings.Folder))
                return;
            foreach (FileInfo file in new DirectoryInfo(settings.Folder).GetFiles("*.mp4").OrderByDescending(file => file.LastWriteTime))
                gallery.Items.Add(new ClipItem { Path = file.FullName, Name = Path.GetFileNameWithoutExtension(file.Name), Info = file.LastWriteTime.ToString("d MMM, h:mm tt") + "  |  " + (file.Length / 1048576.0).ToString("0.0") + " MB", Hover = new Anim(gallery.Invalidate) });
            ClipItem[] items = gallery.Items.ToArray();
            ThreadPool.QueueUserWorkItem(state =>
            {
                string cache = Path.Combine(Settings.Root, "thumbs");
                Directory.CreateDirectory(cache);
                foreach (ClipItem item in items)
                {
                    if (current != generation)
                        return;
                    try
                    {
                        string thumb = Path.Combine(cache, item.Name + "-" + File.GetLastWriteTime(item.Path).Ticks + "-large.jpg");
                        Image known;
                        lock (thumbs)
                            thumbs.TryGetValue(thumb, out known);
                        if (known != null)
                        {
                            BeginInvoke((Action)(() =>
                            {
                                if (current != generation)
                                    return;
                                item.Thumb = known;
                                item.Ready = null;
                                gallery.Invalidate();
                            }));
                            continue;
                        }
                        if (!File.Exists(thumb))
                            Recorder.Run("-ss 0.5 -i \"" + item.Path + "\" -frames:v 1 -vf scale=384:216:force_original_aspect_ratio=decrease,pad=384:216:-1:-1 \"" + thumb + "\"", cache);
                        Bitmap image;
                        using (var source = Image.FromFile(thumb))
                            image = new Bitmap(source);
                        lock (thumbs)
                            thumbs[thumb] = image;
                        BeginInvoke((Action)(() =>
                        {
                            if (current != generation)
                                return;
                            item.Thumb = image;
                            item.Ready = null;
                            gallery.Invalidate();
                        }));
                    }
                    catch (Exception error) { global::Clipper.Log.Add("Thumbnail failed: " + error.Message); }
                }
            });
        }

        static Pill Picker(Func<List<KeyValuePair<string, string>>> options, string label, Action<string> picked)
        {
            Pill pill = null;
            pill = new Pill(label, 300, () =>
            {
                ContextMenu menu = new ContextMenu();
                foreach (var entry in options())
                {
                    var option = entry;
                    menu.MenuItems.Add(option.Value, (s, e) =>
                    {
                        pill.Text = option.Value;
                        picked(option.Key);
                    });
                }
                menu.Show(pill, new Point(0, pill.Height));
            }) { BackColor = Theme.Surface };
            return pill;
        }

        static Pill Devices(int flow, string fallback, string chosen, Action<string> picked)
        {
            List<KeyValuePair<string, string>> devices = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", fallback) };
            try { devices.AddRange(Mixer.Devices(flow)); }
            catch (Exception error) { global::Clipper.Log.Add("Could not list devices: " + error.Message); }
            return Picker(() => devices, devices.Where(device => device.Key == chosen).Select(device => device.Value).DefaultIfEmpty(fallback).First(), picked);
        }

        Panel Options()
        {
            Panel panel = new Sheet();
            Panel list = new Sheet { Dock = DockStyle.Fill, AutoScroll = true };
            Theme.Dark(list);
            Panel sounds = new Sheet { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
            Theme.Dark(sounds);
            int top = 0;
            Panel into = list;
            Action<string, Control> add = (label, control) =>
            {
                Smooth back = new Smooth();
                back.Paint += (s, e) =>
                {
                    Theme.Fill(e.Graphics, new RectangleF(0, 0, back.Width - 1, back.Height - 1), Theme.P(12), Theme.Surface);
                    Theme.Write(e.Graphics, label, 10, Color.White, new RectangleF(Theme.P(18), 0, Theme.P(230), back.Height));
                };
                back.SetBounds(0, top, Theme.P(560), Theme.P(50));
                control.Location = new Point(back.Width - control.Width - Theme.P(18), (back.Height - control.Height) / 2);
                back.Controls.Add(control);
                into.Controls.Add(back);
                top += Theme.P(58);
            };
            int[] heights = { 720, 1080, 1440, 0 };
            int[] rates = { 30, 60, 120 };

            var seconds = new Slider(settings.Seconds, 5, 600, 5, " s");
            var height = new Segments(new[] { "720p", "1080p", "1440p", "Native" }, Array.IndexOf(heights, settings.Height));
            var fps = new Segments(new[] { "30", "60", "120" }, Array.IndexOf(rates, settings.Fps));
            var bitrate = new Slider(settings.Bitrate, 2, 100, 1, " Mbps");
            var screen = new Segments(Enumerable.Range(0, Screen.AllScreens.Length).Select(i => i == 0 ? "Main" : "Screen " + i).ToArray(), settings.Screen);
            var key = new KeyBox(settings.Hotkey, active => Capturing(active));
            var audio = new Toggle(settings.Audio);
            var delay = new Slider(settings.AudioDelay, -2000, 2000, 50, " ms");
            var volume = new Slider(settings.Volume, 0, 200, 5, "%");
            var mic = new Toggle(settings.Mic);
            var micVolume = new Slider(settings.MicVolume, 0, 200, 5, "%");
            string output = settings.Output;
            string microphone = settings.Microphone;
            var muted = new HashSet<string>(settings.Muted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            var sound = new Toggle(settings.Sound);
            var startup = new Toggle(settings.Startup);
            string only = settings.App;
            var appSound = new Toggle(settings.AppSound);
            var share = new Toggle(settings.Count);
            var token = new TextBox { Text = settings.CloudToken, Width = Theme.P(290), BackColor = Theme.Raised, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
            Pill storage = null;
            storage = new Pill("Check storage", 290, () =>
            {
                Settings entered = new Settings { CloudToken = token.Text };
                storage.Text = "Checking...";
                ThreadPool.QueueUserWorkItem(state =>
                {
                    string result;
                    try { result = Cloud.Storage(entered); }
                    catch (Exception error)
                    {
                        global::Clipper.Log.Add("Storage check failed: " + error.Message);
                        result = error is InvalidOperationException ? "Key not accepted" : "Could not connect";
                    }
                    BeginInvoke((Action)(() => storage.Text = result));
                });
            }) { BackColor = Theme.Surface };
            Panel online = new Sheet { Dock = DockStyle.Fill, Visible = false };
            List<KeyValuePair<string, string>> windows = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "Whole screen"), new KeyValuePair<string, string>("auto", "Auto-detect game"), new KeyValuePair<string, string>("RobloxPlayerBeta", "Roblox") };
            Pill source = Picker(() =>
            {
                foreach (Process found in Process.GetProcesses())
                    if (found.MainWindowHandle != IntPtr.Zero && found.Id != Process.GetCurrentProcess().Id && !windows.Any(window => window.Key == found.ProcessName))
                        windows.Add(new KeyValuePair<string, string>(found.ProcessName, found.ProcessName));
                return windows;
            }, only == "" ? "Whole screen" : only == "auto" ? "Auto-detect game" : only == "RobloxPlayerBeta" ? "Roblox" : only, id => only = id);
            var folder = new TextBox { Text = settings.Folder, Width = Theme.P(250), BackColor = Theme.Raised, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };

            add("Record", source);
            Pill more = null, less = null;
            more = Picker(() => Process.GetProcesses().Where(found => found.MainWindowHandle != IntPtr.Zero && found.Id != Process.GetCurrentProcess().Id).Select(found => new KeyValuePair<string, string>(found.ProcessName, (found.ProcessName + "  -  " + (found.MainWindowTitle.Length > 40 ? found.MainWindowTitle.Substring(0, 40) : found.MainWindowTitle)).Replace("&", "&&"))).ToList(), "Choose a window", name =>
            {
                Enlist(settings.Roster.Split('|').Concat(new[] { name }));
                more.Text = "Added " + name;
            });
            less = Picker(() => settings.Roster.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(name => new KeyValuePair<string, string>(name, name)).ToList(), "Choose a game", name =>
            {
                Enlist(settings.Roster.Split('|').Where(other => other != name));
                less.Text = "Removed " + name;
            });
            add("Auto-detect is seeing", detected);
            add("Add to auto-detect", more);
            add("Remove from auto-detect", less);
            add("Only that app's sound", appSound);
            add("Clip length", seconds);
            add("Resolution", height);
            add("Frame rate", fps);
            add("Video quality", bitrate);
            add("Monitor", screen);
            add("Clip hotkey", key);
            add("Save beep", sound);
            add("Count me in the global total", share);
            add("Start with Windows", startup);
            add("Save clips to", folder);

            Action build = () =>
            {
                foreach (Control row in sounds.Controls)
                    row.Controls.Clear();
                sounds.Controls.Clear();
                sounds.AutoScrollPosition = Point.Empty;
                into = sounds;
                top = 0;
                add("Record desktop sound", audio);
                add("Output device", Devices(0, "All devices", output, id => output = id));
                add("Desktop volume", volume);
                add("Record microphone", mic);
                add("Microphone", Devices(1, "Default", microphone, id => microphone = id));
                add("Microphone volume", micVolume);
                add("Audio delay", delay);
                List<string> apps = new List<string> { "Discord", "Spotify" };
                try { apps.AddRange(Mixer.Apps()); }
                catch (Exception error) { global::Clipper.Log.Add("Could not list apps: " + error.Message); }
                foreach (string app in apps.Concat(muted).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                {
                    string name = app;
                    Toggle record = new Toggle(!muted.Contains(name));
                    record.Click += (s, e) =>
                    {
                        if (record.Checked)
                            muted.Remove(name);
                        else
                            muted.Add(name);
                    };
                    add("Record " + name, record);
                }
            };
            into = online;
            top = 0;
            add("Upload key", token);
            add("Send to the server owner", new Pill("Copy my key", 290, () =>
            {
                try
                {
                    Clipboard.SetText(token.Text);
                    MessageBox.Show("Key copied. It needs to be in UPLOAD_TOKENS in Cloudflare before uploads work.", "Clipper");
                }
                catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
            }) { BackColor = Theme.Surface });
            add("Storage", storage);
            Panel looks = new Sheet { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
            Theme.Dark(looks);
            for (int i = 0; i < Themes.All.Length; i++)
            {
                Skin skin = Themes.All[i];
                looks.Controls.Add(new Swatch(skin, () => Wear(skin.Name)) { Location = new Point(i % 2 * Theme.P(285), i / 2 * Theme.P(94)) });
            }
            into = looks;
            top = Themes.All.Length / 2 * Theme.P(94);
            add("Your image on this theme", new Pill("Choose image", 140, () =>
            {
                using (var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
                {
                    if (dialog.ShowDialog() != DialogResult.OK)
                        return;
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Themes.Picture(Themes.Current.Name)));
                        using (var picked = Image.FromFile(dialog.FileName))
                            picked.Save(Themes.Picture(Themes.Current.Name), System.Drawing.Imaging.ImageFormat.Png);
                        Wear(Themes.Current.Name);
                    }
                    catch (Exception error) { MessageBox.Show("Could not use that image: " + error.Message, "Clipper"); }
                }
            }) { BackColor = Theme.Surface });
            add("Back to the theme's own art", new Pill("Remove image", 140, () =>
            {
                File.Delete(Themes.Picture(Themes.Current.Name));
                Wear(Themes.Current.Name);
            }) { BackColor = Theme.Surface });
            var tabs = new Segments(new[] { "General", "Audio", "Cloud", "Themes" }, 0) { Dock = DockStyle.Top, BackColor = Theme.Back };
            tabs.MouseDown += (s, e) =>
            {
                if (tabs.Index == 1 && !sounds.Visible)
                    build();
                sounds.Visible = tabs.Index == 1;
                list.Visible = tabs.Index == 0;
                online.Visible = tabs.Index == 2;
                looks.Visible = tabs.Index == 3;
            };

            panel.Controls.Add(list);
            panel.Controls.Add(sounds);
            panel.Controls.Add(online);
            panel.Controls.Add(looks);
            panel.Controls.Add(new Sheet { Dock = DockStyle.Top, Height = Theme.P(12) });
            panel.Controls.Add(tabs);
            FlowLayoutPanel actions = Row(new Pill("Apply settings", 160, () =>
            {
                try
                {
                    Directory.CreateDirectory(folder.Text);
                    settings.App = only;
                    settings.AppSound = appSound.Checked;
                    settings.Seconds = seconds.Value;
                    settings.Height = heights[height.Index];
                    settings.Fps = rates[fps.Index];
                    settings.Bitrate = bitrate.Value;
                    settings.Screen = screen.Index;
                    settings.Hotkey = key.Key;
                    settings.Audio = audio.Checked;
                    settings.AudioDelay = delay.Value;
                    settings.Volume = volume.Value;
                    settings.Mic = mic.Checked;
                    settings.MicVolume = micVolume.Value;
                    settings.Output = output;
                    settings.Microphone = microphone;
                    settings.Muted = string.Join("|", muted.ToArray());
                    settings.Sound = sound.Checked;
                    settings.Count = share.Checked;
                    settings.CloudToken = token.Text.Trim();
                    settings.Startup = startup.Checked;
                    settings.Folder = folder.Text;
                    settings.Save();
                    Apply();
                    Open(0);
                }
                catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
            }) { Primary = true }, new Pill("Change folder", 140, () =>
            {
                using (var dialog = new FolderBrowserDialog { SelectedPath = folder.Text })
                    if (dialog.ShowDialog() == DialogResult.OK)
                        folder.Text = dialog.SelectedPath;
            }), new Pill("Test beep", 110, () => Chiptune.Play(true)), new Pill("Updates", 100, () => Upgrade()), new Pill("Copy log", 100, () =>
            {
                if (global::Clipper.Log.Text().Length > 0)
                    Clipboard.SetText(global::Clipper.Log.Text());
            }));
            actions.Dock = DockStyle.Bottom;
            panel.Controls.Add(actions);
            return panel;
        }

        void Enlist(IEnumerable<string> names)
        {
            try
            {
                settings.Roster = string.Join("|", names.Where(name => name != "").Distinct().ToArray());
                settings.Save();
            }
            catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
        }

        void Wear(string name)
        {
            try
            {
                Themes.Use(name, this);
                settings.Skin = name;
                settings.Save();
            }
            catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                StopWatching();
                generation++;
                gallery.Reset();
                lock (thumbs)
                {
                    foreach (Image image in thumbs.Values)
                        image.Dispose();
                    thumbs.Clear();
                }
            }
            base.OnFormClosing(e);
        }
    }
}
