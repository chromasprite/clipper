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
        public static Color Back = Color.FromArgb(24, 25, 27);
        public static Color Surface = Color.FromArgb(32, 34, 37);
        public static Color Raised = Color.FromArgb(46, 49, 53);
        public static Color Accent = Color.FromArgb(52, 126, 222);
        public static Color Warm = Color.FromArgb(52, 126, 222);
        public static Color Muted = Color.FromArgb(142, 148, 156);
        public static Color Good = Color.FromArgb(82, 224, 148);
        public static Color Danger = Color.FromArgb(196, 58, 58);
        public static Color Text = Color.FromArgb(255, 255, 255);
        public static int Rounding = 2, Spacing = 0;
        public static string Face = "Segoe UI";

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
            float size = Math.Max(1, Math.Min(radius > 0 ? P(Rounding) * 2 : 0, Math.Min(area.Width, area.Height)));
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

        public static void Highlight(Graphics graphics, RectangleF area, float radius, float light)
        {
            if (area.Width < 1 || area.Height < 1)
                return;
            Fill(graphics, area, radius, Mix(Accent, Color.White, light));
        }

        static Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public static Font Type(float size, FontStyle style)
        {
            string key = Face + "|" + size + "|" + style;
            Font font;
            if (!fonts.TryGetValue(key, out font))
            {
                try { font = new Font(Face, size, style); }
                catch (ArgumentException) { font = new Font("Segoe UI", size, style); }
                fonts[key] = font;
            }
            return font;
        }

        public static void Write(Graphics graphics, string text, float size, Color color, RectangleF area, StringAlignment align = StringAlignment.Near, FontStyle style = FontStyle.Regular)
        {
            Font font = Type(size, style);
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(Spacing == 0 ? StringFormat.GenericDefault : StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                if (Spacing == 0)
                {
                    format.Alignment = align;
                    graphics.DrawString(text, font, brush, area, format);
                    return;
                }
                float[] widths = text.Select(letter => graphics.MeasureString(letter.ToString(), font, PointF.Empty, format).Width + P(Spacing)).ToArray();
                if (widths.Sum() > area.Width - P(4))
                {
                    float squeeze = Math.Min(Math.Max(0, P(Spacing)), (widths.Sum() - area.Width + P(4)) / text.Length);
                    widths = widths.Select(width => width - squeeze).ToArray();
                }
                float x = align == StringAlignment.Center ? area.X + Math.Max(0, area.Width - widths.Sum()) / 2 : align == StringAlignment.Far ? Math.Max(area.X, area.Right - widths.Sum()) : area.X + P(2);
                for (int i = 0; i < text.Length && x + widths[i] <= area.Right + P(2); x += widths[i++])
                    graphics.DrawString(text[i].ToString(), font, brush, new RectangleF(x, area.Y, widths[i] + P(8), area.Height), format);
            }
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
            Size = new Size(Theme.P(width), Theme.P(30));
            Margin = new Padding(0, 0, Theme.P(6), 0);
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
            area.Inflate(-press.Value * Theme.P(1), -press.Value * Theme.P(1));
            if (Primary)
                Theme.Highlight(e.Graphics, area, Theme.P(2), hover.Value * 0.18f);
            else
            {
                Theme.Fill(e.Graphics, area, Theme.P(2), Theme.Mix(Theme.Raised, Theme.Mix(Theme.Raised, Color.White, 0.12f), hover.Value));
                using (var path = Theme.Round(area, Theme.P(2)))
                using (var pen = new Pen(Theme.Mix(Theme.Raised, Color.White, 0.14f)))
                    e.Graphics.DrawPath(pen, path);
            }
            Theme.Write(e.Graphics, Text, 9, Theme.Text, area, StringAlignment.Center);
        }
    }

    class Toggle : Smooth
    {
        Anim knob;
        bool value;

        public Toggle(bool start)
        {
            Size = new Size(Theme.P(36), Theme.P(18));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
            knob = new Anim(Invalidate, 0.5f);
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
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(2), Theme.Mix(Theme.Raised, Theme.Accent, knob.Value));
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(2) + knob.Value * (Width - Theme.P(17) - 1), Theme.P(2), Theme.P(13), Height - Theme.P(4) - 1), Theme.P(1), Theme.Mix(Color.FromArgb(215, 215, 215), Color.White, hover.Value));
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
            Size = new Size(Theme.P(300), Theme.P(26));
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
            bool tabs = BackColor == Theme.Back;
            if (tabs)
            {
                Theme.Fill(e.Graphics, new RectangleF(0, Height - Theme.P(1) - 1, Width, Theme.P(1)), 0, Theme.Raised);
                Theme.Fill(e.Graphics, new RectangleF(slide.Value * width, Height - Theme.P(2) - 1, width, Theme.P(2)), 0, Theme.Warm);
            }
            else
            {
                Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(2), Theme.Raised);
                Theme.Highlight(e.Graphics, new RectangleF(slide.Value * width + Theme.P(1), Theme.P(1), width - Theme.P(2), Height - Theme.P(2) - 1), Theme.P(2), 0);
            }
            for (int i = 0; i < items.Length; i++)
                Theme.Write(e.Graphics, items[i], 9, Theme.Mix(Theme.Text, Theme.Muted, Math.Abs(slide.Value - i)), new RectangleF(i * width, 0, width, Height), StringAlignment.Center);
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
            Size = new Size(Theme.P(300), Theme.P(26));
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
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(4), middle - Theme.P(1.5f), Track - Theme.P(8), Theme.P(3)), 0, Theme.Raised);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(4), middle - Theme.P(1.5f), x - Theme.P(4), Theme.P(3)), 0, Theme.Warm);
            Theme.Fill(e.Graphics, new RectangleF(x - Theme.P(4), middle - Theme.P(8), Theme.P(8), Theme.P(16)), Theme.P(1), Theme.Mix(Color.FromArgb(215, 215, 215), Color.White, hover.Value));
            Theme.Write(e.Graphics, Value + unit, 9, Theme.Text, new RectangleF(Track, 0, Width - Track, Height), StringAlignment.Far);
        }
    }

    class Nav : Smooth
    {
        string[] items = { "Library", "Settings", "Statistics", "Patch notes" };
        Anim slide;
        int over = -1;
        int selected;
        public Action<int> Picked;
        public Action Helped = delegate { };

        public Nav()
        {
            slide = new Anim(Invalidate, 0.4f);
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
        }

        public void Select(int index)
        {
            selected = index;
            slide.To(index);
        }

        int Hit(int x)
        {
            int index = (x - Theme.P(108)) / Theme.P(92);
            return x >= Theme.P(108) && index < items.Length ? index : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (over != Hit(e.X))
            {
                over = Hit(e.X);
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
            if (Hit(e.X) >= 0)
                Picked(Hit(e.X));
            else if (e.X >= Width - Theme.P(112) && e.X < Width - Theme.P(78))
                Helped();
            else if (e.X >= Width - Theme.P(70))
                Picked(3);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(14), (Height - Theme.P(10)) / 2f, Theme.P(10), Theme.P(10)), 0, Theme.Accent);
            Theme.Write(e.Graphics, "CLIPPER", 10, Theme.Text, new RectangleF(Theme.P(30), 0, Theme.P(80), Height), StringAlignment.Near, FontStyle.Bold);
            Theme.Fill(e.Graphics, new RectangleF(0, Height - Theme.P(1), Width, Theme.P(1)), 0, Theme.Raised);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(108) + slide.Value * Theme.P(92), Height - Theme.P(2), Theme.P(92), Theme.P(2)), 0, Theme.Warm);
            for (int i = 0; i < items.Length; i++)
                Theme.Write(e.Graphics, items[i], 9.5f, i == over || i == selected ? Theme.Text : Theme.Muted, new RectangleF(Theme.P(108 + i * 92), 0, Theme.P(92), Height), StringAlignment.Center);
            Theme.Fill(e.Graphics, new RectangleF(Width - Theme.P(108), (Height - Theme.P(20)) / 2f, Theme.P(20), Theme.P(20)), Theme.P(10), Theme.Raised);
            Theme.Write(e.Graphics, "?", 9, Theme.Text, new RectangleF(Width - Theme.P(108), 0, Theme.P(20), Height), StringAlignment.Center, FontStyle.Bold);
            Theme.Write(e.Graphics, "v" + Program.Version, 8.5f, Theme.Muted, new RectangleF(Width - Theme.P(70), 0, Theme.P(56), Height), StringAlignment.Far);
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
            pulse.Tick += (s, e) => Invalidate(new Rectangle(0, 0, Theme.P(36), Theme.P(48)));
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
            Color color = state == "Recording" ? Theme.Good : state == "Recording failed" ? Theme.Danger : Color.FromArgb(255, 200, 80);
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(2), Theme.Surface);
            float wave = state == "Recording" ? (float)Math.Abs(Math.Sin(clock.ElapsedMilliseconds / 500.0)) : 1;
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(16), Height / 2f - Theme.P(6), Theme.P(10), Theme.P(10)), 0, Color.FromArgb((int)(110 + 145 * wave), color));
            Theme.Write(e.Graphics, state, 11, Theme.Text, new RectangleF(Theme.P(36), 0, Theme.P(160), Height - Theme.P(3)), StringAlignment.Near, FontStyle.Bold);
            Theme.Write(e.Graphics, detail, 9, Theme.Muted, new RectangleF(Theme.P(200), 0, Width - Theme.P(212), Height - Theme.P(3)), StringAlignment.Far);
            Theme.Fill(e.Graphics, new RectangleF(0, Height - Theme.P(3), Width - 1, Theme.P(3)), 0, Theme.Raised);
            if (fill.Value > 0.01f)
                Theme.Fill(e.Graphics, new RectangleF(0, Height - Theme.P(3), (Width - 1) * fill.Value, Theme.P(3)), 0, Theme.Warm);
        }
    }

    class ClipItem
    {
        public string Path, Name, Info, Game = "";
        public Image Badge;
        public bool Star;
        public Image Thumb;
        public Bitmap Ready;
        public Anim Hover;
    }

    class Gallery : Smooth
    {
        public List<ClipItem> Items = new List<ClipItem>();
        public ClipItem Selected;
        public HashSet<ClipItem> Marked = new HashSet<ClipItem>();
        public Action Activated, Renamed, Deleted, Located, Copied, Uploaded, External, Starred;
        public bool Dragging;
        ContextMenu menu;
        Anim scroll;
        ClipItem over, pressed, anchor;
        Point start;
        public string Empty = "";

        public Gallery()
        {
            scroll = new Anim(Invalidate);
            SetStyle(ControlStyles.Selectable, true);
            menu = new ContextMenu(new[]
            {
                new MenuItem("Play", (s, e) => Activated()),
                new MenuItem("Star or unstar", (s, e) => Starred()),
                new MenuItem("Select all", (s, e) => SelectAll()),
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
            Marked.Clear();
            Selected = over = anchor = null;
            scroll.Value = scroll.Target = 0;
            Invalidate();
        }

        public List<ClipItem> Chosen()
        {
            return Marked.Count > 0 ? Items.Where(item => Marked.Contains(item)).ToList() : Selected == null ? new List<ClipItem>() : new List<ClipItem> { Selected };
        }

        public void SelectAll()
        {
            Marked = new HashSet<ClipItem>(Items);
            Invalidate();
        }

        void Extend()
        {
            int from = Items.IndexOf(anchor ?? Selected), to = Items.IndexOf(Selected);
            Marked.Clear();
            for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                if (i >= 0)
                    Marked.Add(Items[i]);
        }

        RectangleF Star(RectangleF card)
        {
            return new RectangleF(card.X + Theme.P(10), card.Y + Theme.P(14), Theme.P(30), Theme.P(26));
        }

        int Columns { get { return Math.Max(1, Width / Theme.P(210)); } }

        RectangleF Area(int index)
        {
            float width = (Width - Theme.P(8) * (Columns - 1f)) / Columns;
            float height = width * 9 / 16 + Theme.P(44);
            return new RectangleF(index % Columns * (width + Theme.P(8)), index / Columns * (height + Theme.P(8)) - scroll.Value, width, height);
        }

        RectangleF Chip(RectangleF card, int index)
        {
            return new RectangleF(card.Right - Theme.P(158 - index * 74), card.Y + Theme.P(14), Theme.P(68), Theme.P(26));
        }

        public void Pick(string path)
        {
            Selected = Items.FirstOrDefault(item => item.Path == path);
            if (Selected != null)
                Reveal();
            Invalidate();
        }

        void Reveal()
        {
            RectangleF card = Area(Items.IndexOf(Selected));
            if (card.Top < 0)
                scroll.Value = scroll.Target = card.Top + scroll.Value;
            else if (card.Bottom > Height)
                scroll.Value = scroll.Target = card.Bottom + scroll.Value - Height + Theme.P(8);
        }

        protected override bool IsInputKey(Keys data)
        {
            Keys code = data & Keys.KeyCode;
            return code == Keys.Left || code == Keys.Right || code == Keys.Up || code == Keys.Down || base.IsInputKey(data);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -Columns : e.KeyCode == Keys.Down ? Columns : e.KeyCode == Keys.Home ? -Items.Count : e.KeyCode == Keys.End ? Items.Count : 0;
            if (step != 0 && Items.Count > 0)
            {
                Selected = Items[Selected == null ? 0 : Math.Max(0, Math.Min(Items.Count - 1, Items.IndexOf(Selected) + step))];
                if (e.Shift)
                    Extend();
                else
                {
                    Marked.Clear();
                    anchor = Selected;
                }
                Reveal();
                Invalidate();
            }
            else if (e.Control && e.KeyCode == Keys.A)
                SelectAll();
            else if (e.KeyCode == Keys.Escape && Marked.Count > 0)
            {
                Marked.Clear();
                Invalidate();
            }
            else if (Selected != null && e.KeyCode == Keys.Space)
            {
                if (!Marked.Remove(Selected))
                    Marked.Add(Selected);
                Invalidate();
            }
            else if (Selected != null && e.Control && e.KeyCode == Keys.D)
                Starred();
            else if (Selected != null && e.Control && e.KeyCode == Keys.C)
                Copied();
            else if (Selected != null && e.KeyCode == Keys.F2)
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
            if (pressed != null && e.Button == MouseButtons.Left && (Math.Abs(e.X - start.X) > SystemInformation.DragSize.Width || Math.Abs(e.Y - start.Y) > SystemInformation.DragSize.Height))
            {
                string[] paths = Marked.Contains(pressed) ? Chosen().Select(item => item.Path).ToArray() : new[] { pressed.Path };
                pressed = null;
                Dragging = true;
                try { DoDragDrop(new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy); }
                finally { Dragging = false; }
                return;
            }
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
            ClipItem hit = Hit(e.Location);
            if (hit != null && e.Button == MouseButtons.Left && (ModifierKeys & (Keys.Control | Keys.Shift)) != 0)
            {
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    Selected = hit;
                    Extend();
                }
                else
                {
                    if (Marked.Count == 0 && Selected != null)
                        Marked.Add(Selected);
                    if (!Marked.Remove(hit))
                        Marked.Add(hit);
                    Selected = anchor = hit;
                }
                Invalidate();
                base.OnMouseDown(e);
                return;
            }
            if (!(e.Button == MouseButtons.Right && hit != null && Marked.Contains(hit)))
                Marked.Clear();
            Selected = anchor = hit;
            Invalidate();
            if (Selected != null)
            {
                RectangleF card = Area(Items.IndexOf(Selected));
                if (e.Button == MouseButtons.Right)
                    menu.Show(this, e.Location);
                else if (Star(card).Contains(e.Location))
                    Starred();
                else if (Chip(card, 0).Contains(e.Location))
                    Renamed();
                else if (Chip(card, 1).Contains(e.Location))
                    Deleted();
                else if (e.Button == MouseButtons.Left)
                {
                    pressed = Selected;
                    start = e.Location;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (pressed != null && Hit(e.Location) == pressed)
                Activated();
            pressed = null;
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Items.Count == 0)
                Theme.Write(e.Graphics, Empty, 11, Theme.Muted, ClientRectangle, StringAlignment.Center);
            for (int i = 0; i < Items.Count; i++)
            {
                ClipItem item = Items[i];
                RectangleF card = Area(i);
                if (card.Bottom < 0 || card.Top > Height)
                    continue;
                Theme.Fill(e.Graphics, card, Theme.P(14), Theme.Mix(Theme.Surface, Theme.Raised, item.Hover.Value));
                RectangleF picture = new RectangleF(card.X + 1, card.Y + 1, card.Width - 2, (card.Width - 2) * 9 / 16);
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
                    Theme.Fill(e.Graphics, Chip(card, chip), Theme.P(8), Color.FromArgb((int)(220 * item.Hover.Value), chip == 0 ? Theme.Raised : Theme.Danger));
                    Theme.Write(e.Graphics, chip == 0 ? "Rename" : "Delete", 8.5f, Color.FromArgb((int)(255 * item.Hover.Value), Theme.Text), Chip(card, chip), StringAlignment.Center);
                }
                if (item.Star || item.Hover.Value > 0.02f)
                {
                    Theme.Fill(e.Graphics, Star(card), Theme.P(8), Color.FromArgb(item.Star ? 200 : (int)(160 * item.Hover.Value), Theme.Raised));
                    Theme.Write(e.Graphics, item.Star ? "\u2605" : "\u2606", 11, item.Star ? Color.FromArgb(255, 200, 80) : Color.FromArgb((int)(255 * item.Hover.Value), Theme.Text), Star(card), StringAlignment.Center);
                }
                if (Marked.Contains(item))
                {
                    Theme.Fill(e.Graphics, new RectangleF(picture.Right - Theme.P(30), picture.Bottom - Theme.P(30), Theme.P(22), Theme.P(22)), Theme.P(11), Theme.Accent);
                    Theme.Write(e.Graphics, "\u2713", 9, Color.White, new RectangleF(picture.Right - Theme.P(30), picture.Bottom - Theme.P(30), Theme.P(22), Theme.P(22)), StringAlignment.Center, FontStyle.Bold);
                }
                Theme.Write(e.Graphics, item.Name, 9.5f, Theme.Text, new RectangleF(card.X + Theme.P(8), picture.Bottom + Theme.P(3), card.Width - Theme.P(16), Theme.P(22)));
                Theme.Write(e.Graphics, item.Info, 8.5f, Theme.Muted, new RectangleF(card.X + Theme.P(8), picture.Bottom + Theme.P(22), card.Width - Theme.P(16) - (item.Badge != null ? Theme.P(24) : item.Game != "" ? Theme.P(72) : 0), Theme.P(20)));
                if (item.Badge != null)
                    e.Graphics.DrawImage(item.Badge, new RectangleF(card.Right - Theme.P(28), picture.Bottom + Theme.P(23), Theme.P(18), Theme.P(18)));
                else if (item.Game != "")
                    Theme.Write(e.Graphics, item.Game, 8.5f, Theme.Muted, new RectangleF(card.Right - Theme.P(80), picture.Bottom + Theme.P(22), Theme.P(72), Theme.P(20)));
                if (item == Selected || Marked.Contains(item))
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
        Action clicked;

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
            Theme.Highlight(e.Graphics, new RectangleF(0, 0, Theme.P(6), Height), 0, 0);
            Theme.Write(e.Graphics, "Clipper", 10, Theme.Text, new RectangleF(Theme.P(20), Theme.P(10), Width - Theme.P(30), Theme.P(24)), StringAlignment.Near, FontStyle.Bold);
            Theme.Write(e.Graphics, message, 9, Theme.Muted, new RectangleF(Theme.P(20), Theme.P(34), Width - Theme.P(30), Theme.P(24)));
            if (ratio >= 0)
                Theme.Highlight(e.Graphics, new RectangleF(Theme.P(20), Height - Theme.P(9), (Width - Theme.P(36)) * ratio, Theme.P(4)), Theme.P(2), 0);
        }

        public static void Offer(string text, Action action)
        {
            if (current == null || current.IsDisposed || current.message != "Clip saved")
                return;
            current.message = text;
            current.clicked = action;
            current.Cursor = Cursors.Hand;
            current.timer.Stop();
            current.timer.Start();
            current.show.To(1);
            current.Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (clicked == null)
                return;
            Action action = clicked;
            Close();
            action();
        }

        public static void Pop(string text, Action action, int duration)
        {
            Pop(text);
            if (current == null || current.IsDisposed)
                return;
            current.clicked = action;
            current.Cursor = Cursors.Hand;
            current.timer.Stop();
            current.timer.Interval = duration;
            current.timer.Start();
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

        static string Own { get { return Path.Combine(Settings.Root, "beep.wav"); } }
        static System.Media.SoundPlayer custom = Open();

        static System.Media.SoundPlayer Open()
        {
            try
            {
                if (!File.Exists(Own))
                    return null;
                System.Media.SoundPlayer player = new System.Media.SoundPlayer(new MemoryStream(File.ReadAllBytes(Own)));
                player.Load();
                return player;
            }
            catch (Exception) { return null; }
        }

        public static void Play(bool success)
        {
            (success && custom != null ? custom : players[success ? 1 : 0]).Play();
        }

        public static string Choose(string source)
        {
            Directory.CreateDirectory(Settings.Root);
            string made = Own + ".new";
            try
            {
                using (Process task = Process.Start(new ProcessStartInfo(Recorder.Ffmpeg, "-hide_banner -loglevel error -y -i \"" + source + "\" -vn -t 5 -ac 1 -ar 44100 -c:a pcm_s16le -f wav \"" + made + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
                {
                    string errors = task.StandardError.ReadToEnd();
                    if (!task.WaitForExit(20000) || task.ExitCode != 0 || !File.Exists(made))
                        return errors.Trim() == "" ? "That file could not be used as a sound." : errors.Trim();
                }
                File.Copy(made, Own, true);
                custom = Open();
                Play(true);
                return null;
            }
            catch (Exception error) { return error.Message; }
            finally { File.Delete(made); }
        }

        public static void Reset()
        {
            custom = null;
            File.Delete(Own);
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
        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr window, int index, int value);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        public Action Toggle = delegate { };
        public Action Apply = delegate { };
        public Action Quit = delegate { };
        public Action Upgrade = delegate { };
        public Action Save = delegate { };
        public Action<bool> Capturing = delegate { };

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, string text);

        TextBox search = new TextBox { Width = Theme.P(160), Margin = new Padding(0, Theme.P(3), Theme.P(6), 0), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        static string[] orders = { "Newest", "Oldest", "Name", "Largest" };
        Pill order, starred;
        Label summary = new Label { Size = new Size(Theme.P(140), Theme.P(30)), ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(Theme.P(4), 0, 0, 0) };
        Stack<List<KeyValuePair<string, string>>> removed = new Stack<List<KeyValuePair<string, string>>>();
        Rectangle before;
        bool wide, maximized, onlyStars;
        int sort;

        Settings settings;
        Nav nav = new Nav();
        Panel host = new Sheet();
        Looks looks;
        List<Panel> pages = new List<Panel>();
        StatusCard card = new StatusCard();
        Pill toggle;
        Gallery gallery = new Gallery();
        StatsView statistics = new StatsView { Dock = DockStyle.Fill };
        Patches patches = new Patches();
        Player player = new Player { Dock = DockStyle.Fill, Visible = false };
        int page;
        int generation;
        Dictionary<string, Image> thumbs = new Dictionary<string, Image>();

        public MainForm(Settings current)
        {
            settings = current;
            Text = "Clipper";
            Font = new Font("Segoe UI", 10);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(Theme.P(980), Theme.P(680));
            MinimumSize = new Size(Theme.P(900), Theme.P(560));
            StartPosition = FormStartPosition.CenterScreen;
            Theme.Dark(this);
            int[] box = settings.Window.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(part =>
            {
                int value;
                return int.TryParse(part, out value) ? value : int.MinValue;
            }).ToArray();
            if (box.Length == 5 && !box.Contains(int.MinValue))
            {
                Rectangle area = new Rectangle(box[0], box[1], Math.Max(MinimumSize.Width, box[2]), Math.Max(MinimumSize.Height, box[3]));
                if (Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(area)))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = area;
                    if (box[4] == 1)
                        WindowState = FormWindowState.Maximized;
                }
            }
            AllowDrop = true;
            DragEnter += (s, e) => e.Effect = !gallery.Dragging && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => Import((string[])e.Data.GetData(DataFormats.FileDrop));

            nav.Dock = DockStyle.Top;
            nav.Height = Theme.P(42);
            nav.Picked = Open;
            nav.Helped = () => Cheatsheet.Show(this);
            host.Dock = DockStyle.Fill;
            host.Resize += (s, e) => Place();
            Controls.Add(host);
            Controls.Add(nav);

            pages.Add(Library());
            pages.Add(Options());
            Panel stats = new Sheet();
            stats.Controls.Add(statistics);
            pages.Add(stats);
            pages.Add(patches);
            foreach (Panel panel in pages)
            {
                panel.Visible = false;
                host.Controls.Add(panel);
            }
            Themes.Use(settings.Skin, this);
            looks.Sync();
            VisibleChanged += (s, e) => Pulse();
            Open(settings.Notes < Program.Version ? 3 : 0);
        }

        void Pulse()
        {
            card.Pulsing = Visible && page == 0 && WindowState != FormWindowState.Minimized;
        }

        void Widen(bool on)
        {
            if (on == wide)
                return;
            wide = on;
            try
            {
                if (on)
                {
                    maximized = WindowState == FormWindowState.Maximized;
                    if (maximized)
                        WindowState = FormWindowState.Normal;
                    before = Bounds;
                    nav.Visible = false;
                    SetWindowLong(Handle, -16, GetWindowLong(Handle, -16) & ~0x00C40000);
                    Rectangle screen = Screen.FromControl(this).Bounds;
                    SetWindowPos(Handle, IntPtr.Zero, screen.X, screen.Y, screen.Width, screen.Height, 0x24);
                }
                else
                {
                    SetWindowLong(Handle, -16, GetWindowLong(Handle, -16) | 0x00C40000);
                    SetWindowPos(Handle, IntPtr.Zero, before.X, before.Y, before.Width, before.Height, 0x24);
                    nav.Visible = true;
                    if (maximized)
                        WindowState = FormWindowState.Maximized;
                }
            }
            catch (Exception error) { global::Clipper.Log.Add("Full screen failed: " + error.Message); }
        }

        void Place()
        {
            if (page < pages.Count)
                pages[page].Bounds = new Rectangle(Theme.P(12), Theme.P(12), Math.Max(0, host.Width - Theme.P(24)), Math.Max(0, host.Height - Theme.P(16)));
            if (page < pages.Count)
                pages[page].Invalidate(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Pulse();
            Invalidate(true);
        }

        public void Open(int index)
        {
            if (index != 0 && pages.Count > 0)
                StopWatching();
            if (!pages[index].Visible)
            {
                page = index;
                Place();
                for (int i = 0; i < pages.Count; i++)
                    pages[i].Visible = i == index;
                nav.Select(index);
                if (index == 2)
                    statistics.Reload();
                if (index == 3)
                {
                    patches.Reveal(settings.Notes < Program.Version);
                    settings.Notes = Program.Version;
                    settings.Save();
                }
                Pulse();
            }
            if (index == 0 && IsHandleCreated)
                LoadClips();
        }

        static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new Strip { Dock = DockStyle.Top, Height = Theme.P(46), Padding = new Padding(0, Theme.P(8), 0, Theme.P(8)), WrapContents = false };
            row.Controls.AddRange(controls);
            return row;
        }

        Label detected = new Label { Size = new Size(Theme.P(290), Theme.P(26)), ForeColor = Theme.Text, BackColor = Theme.Surface, TextAlign = ContentAlignment.MiddleRight };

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
            gallery.Activated = () => Selected(Watch);
            player.Opened = () =>
            {
                if (gallery.Items.Any(item => item.Path == player.Current))
                    Number();
                else
                    LoadClips();
            };
            Edit.Finished = Present;
            player.Stepped = way =>
            {
                int index = Index();
                if (index >= 0 && index + way >= 0 && index + way < gallery.Items.Count)
                    player.Play(gallery.Items[index + way].Path);
            };
            player.Expanded = Widen;
            player.Level = settings.PlayVolume;
            player.Ends(settings.PlayEnd);
            player.Deleted = () =>
            {
                int index = Math.Max(0, Index());
                string gone = player.Current;
                if (!Remove(new List<string> { gone }, player.Shutdown))
                    player.Play(gone);
                else if (gallery.Items.Count > 0)
                    player.Play(gallery.Items[Math.Min(index, gallery.Items.Count - 1)].Path);
                else
                    player.Close();
            };
            gallery.Copied = () => Selected(path => Share.Copy(this, path));
            gallery.External = () => Selected(path => Process.Start(path));
            player.Copied = path => Share.Copy(this, path);
            gallery.Uploaded = () => Selected(path => Cloud.Upload(this, settings, path));
            player.Uploaded = path => Cloud.Upload(this, settings, path);
            player.Closed = () =>
            {
                Keep();
                Show(panel, false);
                LoadClips();
                gallery.Pick(player.Current);
                gallery.Focus();
            };
            gallery.Renamed = () => Selected(Rename);
            gallery.Deleted = () =>
            {
                List<ClipItem> chosen = gallery.Chosen();
                if (chosen.Count == 0)
                    return;
                int index = chosen.Min(item => gallery.Items.IndexOf(item));
                if (Remove(chosen.Select(item => item.Path).ToList(), delegate { }) && gallery.Items.Count > 0)
                    gallery.Pick(gallery.Items[Math.Min(index, gallery.Items.Count - 1)].Path);
            };
            gallery.Starred = () =>
            {
                List<ClipItem> chosen = gallery.Chosen();
                bool on = chosen.Any(item => !item.Star);
                foreach (ClipItem item in chosen)
                {
                    Stars.Set(item.Path, on);
                    item.Star = on;
                }
                gallery.Invalidate();
                if (onlyStars && !on)
                    LoadClips();
            };
            gallery.Located = () => Selected(path => Process.Start("explorer.exe", "/select,\"" + path + "\""));
            card.Dock = DockStyle.Top;
            card.Height = Theme.P(48);
            toggle = new Pill("Pause", 90, () => Toggle());
            starred = new Pill("All clips", 90, () =>
            {
                onlyStars = !onlyStars;
                starred.Text = onlyStars ? "\u2605 Starred" : "All clips";
                LoadClips();
            });
            search.HandleCreated += (s, e) => SendMessage(search.Handle, 0x1501, (IntPtr)1, "Search clips  (Ctrl+F)");
            search.TextChanged += (s, e) => LoadClips();
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    search.Text = "";
                else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) && gallery.Items.Count > 0)
                {
                    gallery.Pick(gallery.Items[0].Path);
                    gallery.Focus();
                }
                else
                    return;
                e.SuppressKeyPress = true;
            };
            order = new Pill(orders[sort], 90, () =>
            {
                sort = (sort + 1) % orders.Length;
                order.Text = orders[sort];
                LoadClips();
            });
            ToolTip tips = new ToolTip();
            tips.SetToolTip(order, "Change sort order");
            tips.SetToolTip(starred, "Show only your starred clips");
            tips.SetToolTip(summary, "What is in your clips folder");
            tips.SetToolTip(gallery, "Click to watch, drag into Discord to share, right-click for more");
            panel.Controls.Add(gallery);
            panel.Controls.Add(Row(
                new Pill("Save clip", 100, () => Save()) { Primary = true },
                toggle,
                new Pill("Folder", 80, () =>
                {
                    Directory.CreateDirectory(settings.Folder);
                    Process.Start(settings.Folder);
                }),
                new Pill("Refresh", 80, LoadClips),
                search,
                order,
                starred,
                summary));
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

        void Present(string source, string output)
        {
            if (!output.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                Toast.Pop("GIF saved. Click to find it.", () => Process.Start("explorer.exe", "/select,\"" + output + "\""), 5000);
                return;
            }
            if (Visible && player.Visible && player.Current == source)
            {
                LoadClips();
                Watch(output);
                return;
            }
            if (Visible)
                LoadClips();
            Toast.Pop("Clip saved");
            Toast.Offer("New clip ready - click to watch", () =>
            {
                Show();
                WindowState = FormWindowState.Normal;
                Open(0);
                Activate();
                Watch(output);
            });
        }

        public void Watch(string path)
        {
            Show((Panel)player.Parent, true);
            player.Play(path);
        }

        int Index()
        {
            return gallery.Items.FindIndex(item => item.Path == player.Current);
        }

        void Number()
        {
            player.Number(Index(), gallery.Items.Count);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            gallery.Focus();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            if (data == Keys.F1)
                Cheatsheet.Show(this);
            else if (page == 0 && data == (Keys.Control | Keys.Z) && !(ActiveControl is TextBox))
                Restore();
            else if (page == 0 && !player.Visible && data == (Keys.Control | Keys.F))
                search.Focus();
            else if (page == 0 && !player.Visible && data == Keys.F5)
                LoadClips();
            else
                return base.ProcessCmdKey(ref message, data);
            return true;
        }

        void Rename(string path)
        {
            using (var dialog = new Form { Text = "Rename clip", ClientSize = new Size(Theme.P(360), Theme.P(110)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Theme.Back })
            {
                Theme.Dark(dialog);
                var name = new TextBox { Text = Path.GetFileNameWithoutExtension(path), Bounds = new Rectangle(Theme.P(14), Theme.P(16), Theme.P(332), Theme.P(26)), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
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
                Stars.Move(path, Path.Combine(Path.GetDirectoryName(path), name.Text.Trim() + ".mp4"));
                LoadClips();
                gallery.Pick(Path.Combine(Path.GetDirectoryName(path), name.Text.Trim() + ".mp4"));
            }
        }

        bool Remove(List<string> paths, Action release)
        {
            release();
            List<KeyValuePair<string, string>> moved = new List<KeyValuePair<string, string>>();
            foreach (string path in paths)
            {
                string target = Trash.Take(path, Path.Combine(settings.Folder, ".trash"));
                if (target != null)
                    moved.Add(new KeyValuePair<string, string>(path, target));
            }
            if (moved.Count == 0)
            {
                Toast.Pop("Could not delete that. Another program may be using it.");
                return false;
            }
            removed.Push(moved);
            LoadClips();
            Toast.Pop(moved.Count == 1 ? "Deleted " + Path.GetFileNameWithoutExtension(moved[0].Key) + ". Click to undo." : "Deleted " + moved.Count + " clips. Click to undo.", Restore, 6000);
            return true;
        }

        void Restore()
        {
            if (removed.Count == 0)
            {
                Toast.Pop("Nothing to undo.");
                return;
            }
            string first = null;
            foreach (KeyValuePair<string, string> pair in removed.Pop())
            {
                if (!File.Exists(pair.Value))
                    continue;
                string target = pair.Key;
                for (int number = 1; File.Exists(target); number++)
                    target = Path.Combine(Path.GetDirectoryName(pair.Key), Path.GetFileNameWithoutExtension(pair.Key) + " restored" + (number > 1 ? " " + number : "") + Path.GetExtension(pair.Key));
                File.Move(pair.Value, target);
                first = first ?? target;
            }
            LoadClips();
            gallery.Pick(first);
            Toast.Pop("Restored.");
        }

        void Import(string[] files)
        {
            string folder = Path.GetFullPath(settings.Folder).TrimEnd('\\');
            string[] videos = files.Where(file => file.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) && !string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), folder, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (videos.Length == 0)
            {
                Toast.Pop("Only .mp4 files can be added here.");
                return;
            }
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message = "Added " + videos.Length + (videos.Length == 1 ? " clip." : " clips.");
                try
                {
                    Directory.CreateDirectory(folder);
                    foreach (string file in videos)
                    {
                        string target = Path.Combine(folder, Path.GetFileName(file));
                        for (int number = 2; File.Exists(target); number++)
                            target = Path.Combine(folder, Path.GetFileNameWithoutExtension(file) + " " + number + ".mp4");
                        File.Copy(file, target);
                    }
                }
                catch (Exception error) { message = "Could not add that: " + error.Message; }
                BeginInvoke((Action)(() =>
                {
                    LoadClips();
                    Toast.Pop(message);
                }));
            });
        }

        void Keep()
        {
            settings.PlayVolume = player.Level;
            settings.PlayEnd = player.Ending;
            settings.Save();
        }

        public void LoadClips()
        {
            int current = ++generation;
            string kept = gallery.Selected == null ? null : gallery.Selected.Path;
            gallery.Reset();
            gallery.Empty = search.Text.Trim().Length > 0 ? "No clips match your search." : onlyStars ? "No starred clips yet. Press Ctrl + D on a clip." : "No clips yet. Press your hotkey to save one.";
            summary.Text = "";
            if (!Directory.Exists(settings.Folder))
                return;
            FileInfo[] files = new DirectoryInfo(settings.Folder).GetFiles("*.mp4").Where(file => (!onlyStars || Stars.Has(file.Name)) && Path.GetFileNameWithoutExtension(file.Name).IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            long bytes = files.Sum(file => file.Length);
            summary.Text = files.Length + (files.Length == 1 ? " clip, " : " clips, ") + (bytes >= 1073741824 ? (bytes / 1073741824.0).ToString("0.0") + " GB" : (bytes / 1048576).ToString("0") + " MB");
            foreach (FileInfo file in sort == 1 ? files.OrderBy(file => file.LastWriteTime) : sort == 2 ? files.OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase) : sort == 3 ? files.OrderByDescending(file => file.Length) : files.OrderByDescending(file => file.LastWriteTime))
                gallery.Items.Add(new ClipItem { Star = Stars.Has(file.Name), Path = file.FullName, Name = Path.GetFileNameWithoutExtension(file.Name), Info = file.LastWriteTime.ToString("d MMM, h:mm tt") + "  |  " + (file.Length / 1048576.0).ToString("0.0") + " MB", Hover = new Anim(gallery.Invalidate) });
            gallery.Pick(kept);
            if (player.Visible)
                Number();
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
                        item.Game = Origin.Read(item.Path);
                        item.Badge = item.Game == "" ? null : Origin.Badge(item.Game);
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
                    Theme.Fill(e.Graphics, new RectangleF(0, 0, back.Width, back.Height - 1), 0, Theme.Surface);
                    Theme.Write(e.Graphics, label, 9, Theme.Text, new RectangleF(Theme.P(12), 0, Theme.P(230), back.Height));
                };
                back.SetBounds(0, top, Theme.P(560), Theme.P(36));
                control.Location = new Point(back.Width - control.Width - Theme.P(12), (back.Height - control.Height) / 2);
                back.Controls.Add(control);
                into.Controls.Add(back);
                top += Theme.P(36);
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
            var micVolume = new Slider(settings.MicVolume, 0, 400, 5, "%");
            var micAuto = new Toggle(settings.MicAuto);
            var micClean = new Slider(settings.MicClean, 0, 100, 5, "%");
            bool testing = false;
            string output = settings.Output;
            string microphone = settings.Microphone;
            var muted = new HashSet<string>(settings.Muted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            var sound = new Toggle(settings.Sound);
            var startup = new Toggle(settings.Startup);
            string only = settings.App;
            var appSound = new Toggle(settings.AppSound);
            var share = new Toggle(settings.Count);
            var token = new TextBox { Text = settings.CloudToken, Width = Theme.P(290), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
            var invite = new TextBox { Text = settings.Invite, Width = Theme.P(290), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
            Pill storage = null;
            storage = new Pill("Check storage", 290, () =>
            {
                Settings entered = new Settings { CloudToken = token.Text, Invite = invite.Text };
                storage.Text = "Checking...";
                ThreadPool.QueueUserWorkItem(state =>
                {
                    string result;
                    try { result = Cloud.Storage(entered); }
                    catch (Exception error)
                    {
                        global::Clipper.Log.Add("Storage check failed: " + error.Message);
                        result = error is InvalidOperationException ? "Invite code needed or wrong" : "Could not connect";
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
            var folder = new TextBox { Text = settings.Folder, Width = Theme.P(250), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };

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
            add("Your own beep sound", new Pill("Choose file", 130, () =>
            {
                using (var dialog = new OpenFileDialog { Filter = "Sound files|*.wav;*.mp3;*.ogg;*.flac;*.m4a;*.aac;*.wma;*.opus;*.mp4;*.webm|All files|*.*" })
                {
                    if (dialog.ShowDialog() != DialogResult.OK)
                        return;
                    string problem = Chiptune.Choose(dialog.FileName);
                    if (problem != null)
                        MessageBox.Show(problem, "Clipper");
                }
            }) { BackColor = Theme.Surface });
            add("Go back to the built-in beep", new Pill("Reset", 130, Chiptune.Reset) { BackColor = Theme.Surface });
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
                add("Auto mic level", micAuto);
                add("Mic noise suppression", micClean);
                Pill test = null;
                test = new Pill("Record a 5 s test", 260, () =>
                {
                    if (testing)
                        return;
                    testing = true;
                    test.Text = "Speak now...";
                    ThreadPool.QueueUserWorkItem(state =>
                    {
                        string result = "Test again";
                        try
                        {
                            Mixer.Test(microphone, () => micVolume.Value, () => micAuto.Checked, () => micClean.Value, level => BeginInvoke((Action)(() => test.Text = level < 0 ? "Playing back..." : "Speak now  [" + new string('#', level / 10) + new string('-', 10 - level / 10) + "]")));
                        }
                        catch (Exception error)
                        {
                            global::Clipper.Log.Add("Microphone test failed: " + error.Message);
                            result = "Could not use the microphone";
                        }
                        try { BeginInvoke((Action)(() => { testing = false; test.Text = result; })); }
                        catch (Exception) { }
                    });
                }) { BackColor = Theme.Surface };
                add("Test microphone", test);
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
            add("Invite code", invite);
            add("Storage", storage);
            looks = new Looks(Wear);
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
            panel.Controls.Add(new Sheet { Dock = DockStyle.Top, Height = Theme.P(8) });
            panel.Controls.Add(tabs);
            FlowLayoutPanel actions = Row(new Pill("Apply settings", 130, () =>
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
                    settings.MicAuto = micAuto.Checked;
                    settings.MicClean = micClean.Value;
                    settings.Output = output;
                    settings.Microphone = microphone;
                    settings.Muted = string.Join("|", muted.ToArray());
                    settings.Sound = sound.Checked;
                    settings.Count = share.Checked;
                    settings.CloudToken = token.Text.Trim();
                    settings.Invite = invite.Text.Trim();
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
                foreach (ClipItem item in gallery.Items.Where(item => item.Ready != null))
                {
                    item.Ready.Dispose();
                    item.Ready = null;
                }
                looks.Sync();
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
                Keep();
                player.Expand(false);
                Rectangle area = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                settings.Window = area.X + "," + area.Y + "," + area.Width + "," + area.Height + "," + (WindowState == FormWindowState.Maximized ? 1 : 0);
                settings.Save();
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
