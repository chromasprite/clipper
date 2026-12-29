using System;
using System.Diagnostics;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    [ComImport, Guid("A714590A-58AF-430A-85BF-44F5EC838D85"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMediaPlayer
    {
        void Play();
        void Pause();
        void Stop();
        void FrameStep();
        void SetPosition(ref Guid type, ref Variant value);
        void GetPosition(ref Guid type, out Variant value);
        void GetDuration(ref Guid type, out Variant value);
        void SetRate(float rate);
        void GetRate();
        void GetSupportedRates();
        void GetState(out int state);
        void CreateMediaItemFromURL();
        void CreateMediaItemFromObject();
        void SetMediaItem();
        void ClearMediaItem();
        void GetMediaItem();
        void GetVolume();
        void SetVolume(float volume);
        void GetBalance();
        void SetBalance();
        void GetMute();
        void SetMute();
        void GetNativeVideoSize();
        void GetIdealVideoSize();
        void SetVideoSourceRect();
        void GetVideoSourceRect();
        void SetAspectRatioMode();
        void GetAspectRatioMode();
        void GetVideoWindow();
        void UpdateVideo();
        void SetBorderColor();
        void GetBorderColor();
        void InsertEffect();
        void RemoveEffect();
        void RemoveAllEffects();
        void Shutdown();
    }

    class Surface : Control
    {
        public IMediaPlayer Media;

        public Surface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.Selectable, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Media == null)
                e.Graphics.Clear(Color.Black);
            else
                Refit();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Media != null)
                Refit();
        }

        void Refit()
        {
            try { Media.UpdateVideo(); }
            catch (COMException) { }
        }
    }

    class Seek : Smooth
    {
        public Action<float> Moved = delegate { };
        public Action<float, int> Hovered = delegate { };
        public Action Changed = delegate { }, Away = delegate { };
        public float From, To = 1;
        bool range;
        int grabbed, cursor = -1;
        float position;

        public Seek()
        {
            Cursor = Cursors.Hand;
        }

        public float Position
        {
            set
            {
                if (position == value)
                    return;
                position = value;
                Invalidate();
            }
        }

        public bool Range
        {
            get { return range; }
            set
            {
                range = value;
                Invalidate();
            }
        }

        float At(float amount)
        {
            return Theme.P(8) + amount * (Width - Theme.P(16));
        }

        float Amount(int x)
        {
            return Math.Max(0, Math.Min(1, (x - Theme.P(8)) / (float)Math.Max(1, Width - Theme.P(16))));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            grabbed = !range ? 0 : Math.Abs(e.X - At(From)) <= Theme.P(9) ? 1 : Math.Abs(e.X - At(To)) <= Theme.P(9) ? 2 : 0;
            Drag(e.X);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                Drag(e.X);
            cursor = e.X;
            Hovered(Amount(e.X), e.X);
            Invalidate();
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            cursor = -1;
            Away();
            Invalidate();
            base.OnMouseLeave(e);
        }

        void Drag(int x)
        {
            Position = Amount(x);
            if (grabbed == 1)
                Position = From = Math.Min(position, To);
            else if (grabbed == 2)
                Position = To = Math.Max(position, From);
            if (grabbed > 0)
                Changed();
            Moved(position);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float x = At(position);
            float middle = Height / 2f;
            float thickness = Theme.P(4) + hover.Value * Theme.P(3);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, Width - Theme.P(16), thickness), 0, Theme.Raised);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, x - Theme.P(8), thickness), 0, Theme.Warm);
            if (range)
            {
                Theme.Fill(e.Graphics, new RectangleF(At(From), middle - Theme.P(7), At(To) - At(From), Theme.P(14)), 0, Color.FromArgb(90, Theme.Accent));
                Theme.Fill(e.Graphics, new RectangleF(At(From) - Theme.P(4), middle - Theme.P(12), Theme.P(5), Theme.P(24)), Theme.P(1), Theme.Accent);
                Theme.Fill(e.Graphics, new RectangleF(At(To) - Theme.P(1), middle - Theme.P(12), Theme.P(5), Theme.P(24)), Theme.P(1), Theme.Accent);
            }
            if (cursor >= 0 && hover.Value > 0.05f)
                Theme.Fill(e.Graphics, new RectangleF(cursor - Theme.P(0.5f), middle - Theme.P(9), Theme.P(1), Theme.P(18)), 0, Color.FromArgb((int)(130 * hover.Value), Theme.Text));
            float size = Theme.P(11) + hover.Value * Theme.P(4);
            using (var brush = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(brush, x - size / 2, middle - size / 2, size, size);
        }
    }

    class Peek : Control
    {
        public Image Strip;
        public int Count;
        public float Amount;
        public string Label = "";

        public Peek()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Visible = false;
            Enabled = false;
            Fit();
        }

        public void Fit()
        {
            Size = Strip == null ? new Size(Theme.P(70), Theme.P(28)) : new Size(Theme.P(168), Theme.P(118));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.P(3), Theme.Surface);
            if (Strip != null && Count > 0)
            {
                int cell = Strip.Width / Count;
                int index = Math.Min(Count - 1, (int)(Amount * Count));
                e.Graphics.DrawImage(Strip, new RectangleF(Theme.P(4), Theme.P(4), Width - Theme.P(9), Theme.P(90)), new RectangleF(index * cell, 0, cell, Strip.Height), GraphicsUnit.Pixel);
            }
            Theme.Write(e.Graphics, Label, 9, Theme.Text, new RectangleF(0, Height - Theme.P(26), Width, Theme.P(24)), StringAlignment.Center);
        }
    }

    class Title : Smooth
    {
        public Action<string> Renamed;
        TextBox box;

        public Title()
        {
            Font = new Font("Segoe UI", 13, FontStyle.Bold);
        }

        public bool Editing { get { return box != null; } }

        public void Edit()
        {
            if (box != null)
                return;
            box = new TextBox { Text = Text, Font = Font, BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Bounds = new Rectangle(0, Theme.P(3), Math.Min(Width, Theme.P(460)), Height) };
            box.LostFocus += (s, args) => Finish(true);
            Controls.Add(box);
            box.Focus();
            box.SelectAll();
            Invalidate();
        }

        RectangleF Area
        {
            get { return new RectangleF(0, Theme.P(2), Math.Min(Width - 1, TextRenderer.MeasureText(Text, Font).Width + Theme.P(44)), Height - Theme.P(5)); }
        }

        protected override void OnMouseEnter(EventArgs e) { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool inside = Area.Contains(e.Location);
            Cursor = inside ? Cursors.Hand : Cursors.Default;
            if (hover.Target != (inside ? 1 : 0))
                hover.To(inside ? 1 : 0);
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Area.Contains(e.Location))
                Edit();
            base.OnMouseDown(e);
        }

        public void Finish(bool keep)
        {
            if (box == null)
                return;
            TextBox done = box;
            box = null;
            string name = done.Text.Trim();
            Controls.Remove(done);
            done.Dispose();
            Invalidate();
            if (keep && name.Length > 0 && name != Text)
                Renamed(name);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            if (box == null || (data != Keys.Enter && data != Keys.Escape))
                return base.ProcessCmdKey(ref message, data);
            Finish(data == Keys.Enter);
            return true;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (box != null)
                return;
            RectangleF area = Area;
            Theme.Fill(e.Graphics, area, Theme.P(9), Theme.Mix(Theme.Back, Theme.Raised, hover.Value));
            Theme.Write(e.Graphics, Text, 13, Theme.Text, new RectangleF(Theme.P(6), 0, area.Width - Theme.P(36), Height), StringAlignment.Near, FontStyle.Bold);
            if (hover.Value < 0.02f)
                return;
            var saved = e.Graphics.Save();
            e.Graphics.TranslateTransform(area.Right - Theme.P(18), Height / 2f);
            e.Graphics.RotateTransform(45);
            using (var brush = new SolidBrush(Color.FromArgb((int)(255 * hover.Value), Theme.Warm)))
            {
                e.Graphics.FillRectangle(brush, -Theme.P(3), -Theme.P(9), Theme.P(6), Theme.P(3));
                e.Graphics.FillRectangle(brush, -Theme.P(3), -Theme.P(5), Theme.P(6), Theme.P(9));
                e.Graphics.FillPolygon(brush, new[] { new PointF(-Theme.P(3), Theme.P(4)), new PointF(Theme.P(3), Theme.P(4)), new PointF(0, Theme.P(9)) });
            }
            e.Graphics.Restore(saved);
        }
    }

    class Arrow : Smooth
    {
        int way;

        public Arrow(int way, Action<int> click)
        {
            this.way = way;
            Width = Theme.P(40);
            Cursor = Cursors.Hand;
            Click += (s, e) => click(way);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            hover.To(0);
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(3), 0, Width - Theme.P(6), Height), Theme.P(2), Theme.Mix(Theme.Surface, Theme.Raised, hover.Value));
            float x = Width / 2f, y = Height / 2f;
            using (var pen = new Pen(Enabled ? Theme.Text : Theme.Raised, Theme.P(3)))
                e.Graphics.DrawLines(pen, new[] { new PointF(x - way * Theme.P(4), y - Theme.P(10)), new PointF(x + way * Theme.P(5), y), new PointF(x - way * Theme.P(4), y + Theme.P(10)) });
        }
    }

    class Player : Sheet
    {
        [DllImport("mfplay.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void MFPCreateMediaPlayer(string url, bool start, int options, IntPtr callback, IntPtr window, out IMediaPlayer player);

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);

        static float[] speeds = { 0.25f, 0.5f, 1f, 1.5f, 2f };
        static string[] endings = { "When done: stop", "When done: loop", "When done: next" };

        public Action Closed, Opened, Deleted;
        public Action<string> Copied, Uploaded;
        public Action<int> Stepped;
        public Action<bool> Expanded = delegate { };
        public int Ending;
        Arrow previous, next;
        Label count = new Label { Dock = DockStyle.Right, ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight };
        Label osd = new Label { Dock = DockStyle.Right, ForeColor = Theme.Warm, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight };
        ToolTip tips = new ToolTip();
        Surface surface = new Surface { Dock = DockStyle.Fill };
        Seek seek = new Seek { Dock = DockStyle.Bottom };
        Peek peek = new Peek();
        Title title = new Title { Dock = DockStyle.Fill };
        Label time = new Label { Dock = DockStyle.Right, ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight };
        Slider volume = new Slider(100, 0, 100, 5, "%") { BackColor = Theme.Back };
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 };
        Pill toggle, smooth, speedBox, endBox, starBox, create;
        Panel header;
        FlowLayoutPanel controls, trimming, exporting, smoothing;
        List<Label> readouts = new List<Label>();
        Segments rate = new Segments(new[] { "60 FPS", "120 FPS", "240 FPS" }, 1) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Segments pace = new Segments(new[] { "Normal", "0.5x", "0.25x" }, 0) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Segments method = new Segments(new[] { "Smooth motion", "Fast blend", "GPU smooth" }, 0) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Segments limit = new Segments(new[] { "10 MB", "25 MB", "50 MB" }, 0) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Image strip;
        bool preview, muted, full, held, pressed;
        string path;
        long length, resume, last;
        float applied = -1, speed = 1, tempo = 1;
        int clickedAt, eventAt, osdAt;

        public Player()
        {
            title.Renamed = Rename;
            time.Width = Theme.P(110);
            count.Width = Theme.P(70);
            osd.Width = Theme.P(190);
            header = new Sheet { Dock = DockStyle.Top, Height = Theme.P(34), Padding = new Padding(0, 0, 0, Theme.P(4)) };
            header.Controls.Add(title);
            header.Controls.Add(osd);
            header.Controls.Add(count);
            header.Controls.Add(time);
            previous = new Arrow(-1, Step) { Dock = DockStyle.Left };
            next = new Arrow(1, Step) { Dock = DockStyle.Right };
            surface.Cursor = Cursors.Hand;
            surface.MouseClick += (s, e) => Pressed(e.Button);
            surface.MouseDoubleClick += (s, e) => Pressed(e.Button);
            seek.Height = Theme.P(34);
            seek.Moved = amount => Jump((long)(amount * length));
            seek.Changed = Describe;
            seek.Hovered = Peeking;
            seek.Away = () => peek.Visible = false;
            toggle = new Pill("Pause", 80, Flip) { Primary = true };
            speedBox = new Pill("1x", 60, () => Speed(0));
            starBox = new Pill("\u2606 Star", 90, Star);
            endBox = new Pill(endings[0], 150, () => Finish((Ending + 1) % endings.Length));
            smooth = new Pill("Frame interpolation", 150, () => Tool(smoothing.Visible ? null : smoothing));
            rate.Width = pace.Width = limit.Width = Theme.P(195);
            method.Width = Theme.P(340);
            create = new Pill("Create", 90, () =>
            {
                if (Edit.Busy)
                    Edit.Cancel();
                else
                {
                    if (method.Index == 2)
                        Edit.Rife(this, path, 60 << rate.Index, 1.0 / (1 << pace.Index));
                    else
                        Edit.Smooth(this, path, 60 << rate.Index, 1.0 / (1 << pace.Index), method.Index == 1);
                }
            }) { Primary = true };
            trimming = Panel(Readout(), new Pill("Start here", 90, () => Mark(true)), new Pill("End here", 90, () => Mark(false)), new Pill("Preview", 80, Preview), new Pill("Save trim", 100, () => Make(() => Edit.Trim(this, path, Start, Span))) { Primary = true }, new Pill("Cancel", 80, () => Tool(null)));
            exporting = Panel(Readout(), limit, new Pill("Make small copy", 140, () => Make(() => Edit.Fit(this, path, Start, Span, new[] { 10, 25, 50 }[limit.Index]))) { Primary = true }, new Pill("Make GIF", 100, () => Make(() => Edit.Gif(this, path, Start, Span))), new Pill("Close", 80, () => Tool(null)));
            smoothing = Panel(rate, pace, method, create, new Pill("Close", 80, () => Tool(null)));
            controls = new Strip { Dock = DockStyle.Bottom, Height = Theme.P(76), WrapContents = true, Padding = new Padding(0, Theme.P(4), 0, 0) };
            volume.Margin = new Padding(0, Theme.P(2), 0, 0);
            volume.Width = Theme.P(170);
            Pill back = new Pill("Back", 70, Close), cut = new Pill("Trim", 70, () => Tool(seek.Range && trimming.Visible ? null : trimming)), export = new Pill("Export", 80, () => Tool(exporting.Visible ? null : exporting)), snap = new Pill("Copy frame", 100, Snap), delete = new Pill("Delete", 80, () => Deleted());
            Pill folder = new Pill("Open in folder", 130, () => Process.Start("explorer.exe", "/select,\"" + path + "\""));
            controls.Controls.AddRange(new Control[] { back, toggle, speedBox, cut, export, smooth, snap, starBox, delete, folder, new Pill("Copy for Discord", 160, () => Copied(path)), new Pill("Upload to Clipper Cloud", 210, () => Uploaded(path)), volume, endBox });
            foreach (Control control in controls.Controls)
                control.Margin = new Padding(0, control.Margin.Top, control.Margin.Right, Theme.P(6));
            tips.SetToolTip(previous, "Previous clip  (Left)");
            tips.SetToolTip(next, "Next clip  (Right)");
            tips.SetToolTip(back, "Back to library  (Esc)");
            tips.SetToolTip(toggle, "Space, or click the video.  Double-click for full screen");
            tips.SetToolTip(speedBox, "Playback speed  ( [  and  ] )");
            tips.SetToolTip(cut, "Cut off the start or end.  Drag the blue handles, or press I and O");
            tips.SetToolTip(export, "Make a smaller file or a GIF from the highlighted part");
            tips.SetToolTip(snap, "Copy the frame on screen as a picture  (S)");
            tips.SetToolTip(starBox, "Keep your best clips easy to find  (Ctrl + D)");
            tips.SetToolTip(delete, "Delete  (Delete).  Ctrl + Z brings it back");
            tips.SetToolTip(endBox, "What happens when the clip finishes");
            tips.SetToolTip(volume, "Volume  (mouse wheel, Up and Down, M to mute)");
            tips.SetToolTip(title, "Click or press F2 to rename");
            tips.SetToolTip(method, "Smooth motion looks best but is slow and heavy on the CPU. Fast blend is quick and softer. GPU smooth uses your graphics card and downloads a small add-on the first time.");
            tips.SetToolTip(pace, "Slow motion");
            tips.SetToolTip(limit, "Biggest file size to aim for");
            Controls.Add(surface);
            Controls.Add(previous);
            Controls.Add(next);
            Controls.Add(header);
            Controls.Add(trimming);
            Controls.Add(exporting);
            Controls.Add(smoothing);
            Controls.Add(seek);
            Controls.Add(controls);
            Controls.Add(peek);
            peek.BringToFront();
            timer.Tick += (s, e) => Poll();
        }

        FlowLayoutPanel Panel(params Control[] items)
        {
            FlowLayoutPanel panel = new Strip { Dock = DockStyle.Bottom, Height = Theme.P(40), Visible = false, Padding = new Padding(0, Theme.P(5), 0, 0) };
            panel.Controls.AddRange(items);
            return panel;
        }

        Label Readout()
        {
            Label label = new Label { Size = new Size(Theme.P(230), Theme.P(30)), ForeColor = Theme.Text, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            readouts.Add(label);
            return label;
        }

        public string Current { get { return path; } }

        public bool Wide { get { return full; } }

        public int Level
        {
            get { return volume.Value; }
            set
            {
                volume.Value = Math.Max(0, Math.Min(100, value));
                volume.Invalidate();
            }
        }

        double Start { get { return seek.From * length / 1e7; } }

        double Span { get { return (seek.To - seek.From) * length / 1e7; } }

        void Make(Action work)
        {
            if (length > 0)
                work();
        }

        void Tool(Control panel)
        {
            trimming.Visible = panel == trimming;
            exporting.Visible = panel == exporting;
            smoothing.Visible = panel == smoothing;
            seek.Range = panel == trimming || panel == exporting;
            preview = false;
            Describe();
        }

        public void Expand(bool on)
        {
            if (full == on)
                return;
            full = on;
            header.Visible = controls.Visible = previous.Visible = next.Visible = !on;
            Tool(null);
            Expanded(on);
        }

        void Osd(string text)
        {
            osd.Text = text;
            osdAt = Environment.TickCount;
        }

        void Shine()
        {
            starBox.Text = path != null && Stars.Has(path) ? "\u2605 Starred" : "\u2606 Star";
        }

        void Star()
        {
            if (path == null)
                return;
            Stars.Set(path, !Stars.Has(path));
            Shine();
            Osd(Stars.Has(path) ? "Starred" : "Star removed");
        }

        void Finish(int mode)
        {
            Ending = mode;
            endBox.Text = endings[Ending];
        }

        public void Ends(int mode)
        {
            Finish(Math.Max(0, Math.Min(endings.Length - 1, mode)));
        }

        void Speed(int way)
        {
            int index = Array.IndexOf(speeds, speed);
            index = way == 0 ? (index + 1) % speeds.Length : Math.Max(0, Math.Min(speeds.Length - 1, index + way));
            speed = speeds[index];
            speedBox.Text = speed + "x";
            Osd("Speed " + speed + "x");
        }

        void Louder(int amount)
        {
            muted = false;
            Level = volume.Value + amount;
            Osd("Volume " + volume.Value + "%");
        }

        void Mute()
        {
            muted = !muted;
            Osd(muted ? "Muted" : "Volume " + volume.Value + "%");
        }

        void Skip(long ticks)
        {
            if (surface.Media == null)
                return;
            try { Jump(Read(false) + ticks); }
            catch (COMException) { }
        }

        void Frame(int way)
        {
            if (surface.Media == null)
                return;
            try
            {
                int state;
                surface.Media.GetState(out state);
                if (state == 2)
                    surface.Media.Pause();
                if (way > 0)
                    surface.Media.FrameStep();
                else
                    Jump(Read(false) - 166667);
            }
            catch (COMException) { }
        }

        void Snap()
        {
            if (surface.Media == null || length == 0)
                return;
            try { Edit.Frame(this, path, Read(false) / 1e7); }
            catch (COMException) { }
        }

        void Pressed(MouseButtons button)
        {
            eventAt = Environment.TickCount;
            surface.Focus();
            if (button == MouseButtons.Left)
                Clicked();
        }

        void Clicked()
        {
            int now = Environment.TickCount;
            bool twice = clickedAt != 0 && now - clickedAt < SystemInformation.DoubleClickTime;
            clickedAt = twice ? 0 : now;
            Flip();
            if (twice)
                Expand(!full);
        }

        void Watch()
        {
            bool down = (GetAsyncKeyState(SystemInformation.MouseButtonsSwapped ? 2 : 1) & 0x8000) != 0;
            bool inside = Form.ActiveForm == FindForm() && surface.RectangleToScreen(surface.ClientRectangle).Contains(Cursor.Position);
            if (down && !held)
                pressed = inside;
            else if (!down && held && pressed && inside && Environment.TickCount - eventAt > 300)
                Clicked();
            held = down;
        }

        void Peeking(float amount, int x)
        {
            if (length == 0)
                return;
            peek.Amount = amount;
            peek.Label = Clock((long)(amount * length));
            peek.Fit();
            peek.Location = new Point(Math.Max(0, Math.Min(Width - peek.Width, seek.Left + x - peek.Width / 2)), seek.Top - peek.Height - Theme.P(2));
            peek.Visible = true;
            peek.Invalidate();
        }

        void Strips()
        {
            string wanted = path;
            Edit.Preview(wanted, length / 1e7, () => wanted == path, (image, frames) => BeginInvoke((Action)(() =>
            {
                if (wanted != path)
                {
                    image.Dispose();
                    return;
                }
                strip = image;
                peek.Strip = image;
                peek.Count = frames;
            })));
        }

        static string Exact(long ticks)
        {
            return Clock(ticks) + "." + (ticks / 1000000 % 10);
        }

        void Describe()
        {
            string text = Exact((long)(seek.From * length)) + "  to  " + Exact((long)(seek.To * length)) + "   (" + ((seek.To - seek.From) * length / 1e7).ToString("0.0") + " s)";
            foreach (Label label in readouts)
                label.Text = text;
        }

        void Mark(bool start)
        {
            if (surface.Media == null || length == 0)
                return;
            try
            {
                float now = Math.Min(1f, Read(false) / (float)length);
                if (start)
                {
                    seek.From = now;
                    seek.To = seek.To > now ? seek.To : 1;
                }
                else
                {
                    seek.To = now;
                    seek.From = seek.From < now ? seek.From : 0;
                }
                seek.Invalidate();
                Describe();
            }
            catch (COMException) { }
        }

        void Preview()
        {
            if (surface.Media == null)
                return;
            try
            {
                surface.Media.Play();
                Jump((long)(seek.From * length));
                preview = true;
            }
            catch (COMException) { }
        }

        public void Number(int index, int total)
        {
            count.Text = index < 0 ? "" : index + 1 + " / " + total;
            previous.Enabled = index > 0;
            next.Enabled = index >= 0 && index < total - 1;
        }

        void Step(int way)
        {
            title.Finish(true);
            Stepped(way);
        }

        public void Play(string file)
        {
            Shutdown();
            if (strip != null)
            {
                peek.Strip = null;
                strip.Dispose();
                strip = null;
            }
            peek.Visible = false;
            path = file;
            title.Text = Path.GetFileNameWithoutExtension(file);
            time.Text = "0:00 / 0:00";
            osd.Text = "";
            seek.Position = 0;
            length = last = 0;
            applied = -1;
            tempo = 1;
            resume = 0;
            seek.From = 0;
            seek.To = 1;
            Shine();
            Tool(null);
            try
            {
                IMediaPlayer media;
                MFPCreateMediaPlayer(file, true, 0, IntPtr.Zero, surface.Handle, out media);
                surface.Media = media;
                surface.Focus();
                timer.Start();
                Opened();
            }
            catch (Exception error)
            {
                Log.Add("Built-in player failed: " + error.Message);
                Close();
                Process.Start(file);
            }
        }

        void Rename(string name)
        {
            string old = path;
            string renamed = Path.Combine(Path.GetDirectoryName(old), name + Path.GetExtension(old));
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show("That name has characters Windows does not allow.", "Clipper");
                return;
            }
            long position = 0;
            if (surface.Media != null)
            {
                try { position = Read(false); }
                catch (COMException) { }
            }
            Shutdown();
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(old, renamed);
                    break;
                }
                catch (Exception error)
                {
                    if (attempt < 10 && !File.Exists(renamed))
                    {
                        Thread.Sleep(100);
                        continue;
                    }
                    MessageBox.Show("Could not rename: " + error.Message, "Clipper");
                    renamed = old;
                    break;
                }
            }
            Stars.Move(old, renamed);
            Play(renamed);
            resume = position;
        }

        static string Clock(long ticks)
        {
            return (ticks / 600000000) + ":" + (ticks / 10000000 % 60).ToString("00");
        }

        long Read(bool duration)
        {
            Guid type = Guid.Empty;
            Variant value;
            if (duration)
                surface.Media.GetDuration(ref type, out value);
            else
                surface.Media.GetPosition(ref type, out value);
            return value.Value.ToInt64();
        }

        void Poll()
        {
            smooth.Text = Edit.Busy ? "Working... " + (int)(Edit.Progress * 100) + "%" : "Frame interpolation";
            create.Text = Edit.Busy ? "Stop" : "Create";
            if (osd.Text.Length > 0 && Environment.TickCount - osdAt > 1600)
                osd.Text = "";
            Watch();
            try
            {
                float want = muted ? 0 : volume.Value / 100f;
                if (applied != want)
                {
                    surface.Media.SetVolume(want);
                    applied = want;
                }
                if (tempo != speed)
                {
                    tempo = speed;
                    try { surface.Media.SetRate(speed); }
                    catch (COMException)
                    {
                        speed = tempo = 1;
                        speedBox.Text = "1x";
                        Osd("That speed is not supported");
                    }
                }
                int state;
                surface.Media.GetState(out state);
                toggle.Text = state == 2 ? "Pause" : "Play";
                if (length != Read(true))
                {
                    length = Read(true);
                    Describe();
                    if (length > 0 && strip == null)
                        Strips();
                }
                if (resume > 0 && length > 0)
                {
                    Jump(resume);
                    resume = 0;
                }
                long position = state == 1 ? 0 : Read(false);
                if (state == 1 && length > 0 && last >= length - 5000000)
                {
                    if (Ending == 1)
                    {
                        Jump(0);
                        surface.Media.Play();
                    }
                    else if (Ending == 2 && next.Enabled)
                        Step(1);
                }
                last = position;
                if (preview && position >= (long)(seek.To * length))
                {
                    surface.Media.Pause();
                    preview = false;
                }
                time.Text = Clock(position) + " / " + Clock(length);
                seek.Position = length > 0 ? Math.Min(1f, position / (float)length) : 0;
            }
            catch (COMException) { }
        }

        void Jump(long ticks)
        {
            if (surface.Media == null || length == 0)
                return;
            try
            {
                Guid type = Guid.Empty;
                Variant value = new Variant { Type = 20, Value = (IntPtr)Math.Max(0, Math.Min(ticks, length - 1000000)) };
                surface.Media.SetPosition(ref type, ref value);
            }
            catch (COMException) { }
        }

        void Flip()
        {
            if (surface.Media == null)
                return;
            try
            {
                int state;
                surface.Media.GetState(out state);
                if (state == 2)
                    surface.Media.Pause();
                else
                    surface.Media.Play();
            }
            catch (COMException) { }
        }

        public void Shutdown()
        {
            timer.Stop();
            if (surface.Media == null)
                return;
            IMediaPlayer media = surface.Media;
            surface.Media = null;
            try { media.Shutdown(); }
            catch (COMException) { }
            Marshal.ReleaseComObject(media);
        }

        public void Close()
        {
            Expand(false);
            title.Finish(true);
            Shutdown();
            Closed();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (surface.Media == null)
                return;
            if (seek.Bounds.Contains(PointToClient(Cursor.Position)))
                Skip(e.Delta > 0 ? 20000000 : -20000000);
            else
                Louder(e.Delta > 0 ? 5 : -5);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            if (title.Editing)
                return base.ProcessCmdKey(ref message, data);
            if (data == Keys.Escape && full)
                Expand(false);
            else if (data == Keys.Escape && (seek.Range || smoothing.Visible))
                Tool(null);
            else if (data == Keys.Escape)
                Close();
            else if (seek.Range && (data == Keys.I || data == Keys.O))
                Mark(data == Keys.I);
            else if (data == Keys.Space)
                Flip();
            else if (data == Keys.Left || data == Keys.Right)
                Step(data == Keys.Left ? -1 : 1);
            else if (data == (Keys.Shift | Keys.Left) || data == (Keys.Shift | Keys.Right))
                Skip(data == (Keys.Shift | Keys.Left) ? -50000000 : 50000000);
            else if (data == Keys.Up || data == Keys.Down)
                Louder(data == Keys.Up ? 5 : -5);
            else if (data == Keys.M)
                Mute();
            else if (data == Keys.OemOpenBrackets || data == Keys.OemCloseBrackets)
                Speed(data == Keys.OemOpenBrackets ? -1 : 1);
            else if (data == Keys.Oemcomma || data == Keys.OemPeriod)
                Frame(data == Keys.Oemcomma ? -1 : 1);
            else if (data == Keys.F)
                Expand(!full);
            else if (data == Keys.S)
                Snap();
            else if (data == Keys.Delete)
                Deleted();
            else if (data == Keys.F2)
                title.Edit();
            else if (data == (Keys.Control | Keys.D))
                Star();
            else if (data == (Keys.Control | Keys.C))
                Copied(path);
            else
                return base.ProcessCmdKey(ref message, data);
            return true;
        }
    }
}
