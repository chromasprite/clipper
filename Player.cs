using System;
using System.Diagnostics;
using System.Drawing;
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
        void SetRate();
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
        public Action<float> Moved;
        public Action Changed;
        public float From, To = 1;
        bool range;
        int grabbed;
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
            base.OnMouseMove(e);
        }

        void Drag(int x)
        {
            Position = Math.Max(0, Math.Min(1, (x - Theme.P(8)) / (float)Math.Max(1, Width - Theme.P(16))));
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
            float thickness = Theme.P(3) + hover.Value * Theme.P(2);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, Width - Theme.P(16), thickness), 0, Theme.Raised);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, x - Theme.P(8), thickness), 0, Theme.Warm);
            if (range)
            {
                Theme.Fill(e.Graphics, new RectangleF(At(From), middle - Theme.P(6), At(To) - At(From), Theme.P(12)), 0, Color.FromArgb(90, Theme.Accent));
                Theme.Fill(e.Graphics, new RectangleF(At(From) - Theme.P(4), middle - Theme.P(11), Theme.P(5), Theme.P(22)), Theme.P(1), Theme.Accent);
                Theme.Fill(e.Graphics, new RectangleF(At(To) - Theme.P(1), middle - Theme.P(11), Theme.P(5), Theme.P(22)), Theme.P(1), Theme.Accent);
            }
            Theme.Fill(e.Graphics, new RectangleF(x - Theme.P(3), middle - Theme.P(8), Theme.P(6), Theme.P(16)), Theme.P(1), Color.White);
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

        public Action Closed, Opened, Deleted;
        public Action<string> Copied, Uploaded;
        public Action<int> Stepped;
        Arrow previous, next;
        Label count = new Label { Dock = DockStyle.Right, ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight };
        ToolTip tips = new ToolTip();
        Surface surface = new Surface { Dock = DockStyle.Fill };
        Seek seek = new Seek { Dock = DockStyle.Bottom };
        Title title = new Title { Dock = DockStyle.Fill };
        Label time = new Label { Dock = DockStyle.Right, ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight };
        Slider volume = new Slider(100, 0, 100, 5, "%") { BackColor = Theme.Back };
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 100 };
        Pill toggle, smooth;
        FlowLayoutPanel trimming, smoothing;
        Label selection = new Label { Size = new Size(Theme.P(230), Theme.P(30)), ForeColor = Theme.Text, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
        Segments rate = new Segments(new[] { "60 FPS", "120 FPS", "240 FPS" }, 1) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Segments pace = new Segments(new[] { "Normal", "0.5x", "0.25x" }, 0) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Segments method = new Segments(new[] { "Smooth motion", "Fast blend" }, 0) { Margin = new Padding(0, Theme.P(2), Theme.P(6), 0) };
        Pill create;
        bool preview;
        string path;
        long length;
        int applied;
        long resume;

        public Player()
        {
            title.Renamed = Rename;
            time.Width = Theme.P(110);
            count.Width = Theme.P(80);
            Panel header = new Sheet { Dock = DockStyle.Top, Height = Theme.P(34), Padding = new Padding(0, 0, 0, Theme.P(4)) };
            header.Controls.Add(title);
            header.Controls.Add(count);
            header.Controls.Add(time);
            previous = new Arrow(-1, Step) { Dock = DockStyle.Left };
            next = new Arrow(1, Step) { Dock = DockStyle.Right };
            surface.Cursor = Cursors.Hand;
            surface.MouseClick += (s, e) =>
            {
                surface.Focus();
                if (e.Button == MouseButtons.Left)
                    Flip();
            };
            seek.Height = Theme.P(24);
            seek.Moved = amount => Jump((long)(amount * length));
            seek.Changed = Describe;
            toggle = new Pill("Pause", 80, Flip) { Primary = true };
            smooth = new Pill("Frame interpolation", 150, () => Tool(smoothing.Visible ? null : smoothing));
            rate.Width = pace.Width = Theme.P(195);
            method.Width = Theme.P(220);
            create = new Pill("Create", 90, () =>
            {
                if (Edit.Busy)
                    Edit.Cancel();
                else
                    Edit.Smooth(this, path, 60 << rate.Index, 1.0 / (1 << pace.Index), method.Index == 1);
            }) { Primary = true };
            trimming = new Strip { Dock = DockStyle.Bottom, Height = Theme.P(40), Visible = false, Padding = new Padding(0, Theme.P(5), 0, 0) };
            trimming.Controls.AddRange(new Control[] { selection, new Pill("Start here", 90, () => Mark(true)), new Pill("End here", 90, () => Mark(false)), new Pill("Preview", 80, Preview), new Pill("Save trim", 100, () => Edit.Trim(this, path, seek.From * (length / 1e7), (seek.To - seek.From) * (length / 1e7))) { Primary = true }, new Pill("Cancel", 80, () => Tool(null)) });
            smoothing = new Strip { Dock = DockStyle.Bottom, Height = Theme.P(40), Visible = false, Padding = new Padding(0, Theme.P(5), 0, 0) };
            smoothing.Controls.AddRange(new Control[] { rate, pace, method, create, new Pill("Close", 80, () => Tool(null)) });
            tips.SetToolTip(method, "Smooth motion looks best but takes a few minutes. Fast blend is quick and softer.");
            tips.SetToolTip(pace, "Slow motion");
            FlowLayoutPanel controls = new Strip { Dock = DockStyle.Bottom, Height = Theme.P(76), WrapContents = true, Padding = new Padding(0, Theme.P(4), 0, 0) };
            volume.Margin = new Padding(0, Theme.P(2), 0, 0);
            volume.Width = Theme.P(170);
            controls.Controls.AddRange(new Control[] { new Pill("Back", 70, Close), toggle, new Pill("Trim", 70, () => Tool(seek.Range ? null : trimming)), smooth, new Pill("Delete", 80, () => Deleted()), new Pill("Open in folder", 130, () => Process.Start("explorer.exe", "/select,\"" + path + "\"")), new Pill("Copy for Discord", 160, () => Copied(path)), new Pill("Upload to Clipper Cloud", 210, () => Uploaded(path)), volume });
            foreach (Control control in controls.Controls)
                control.Margin = new Padding(0, control.Margin.Top, control.Margin.Right, Theme.P(6));
            tips.SetToolTip(previous, "Previous clip  (Left)");
            tips.SetToolTip(next, "Next clip  (Right)");
            tips.SetToolTip(controls.Controls[0], "Back to library  (Esc)");
            tips.SetToolTip(toggle, "Space, or click the video.  Shift + Left / Right skips 5 seconds");
            tips.SetToolTip(controls.Controls[2], "Cut off the start or end.  Drag the blue handles, or press I and O");
            tips.SetToolTip(controls.Controls[4], "Move to Recycle Bin  (Delete)");
            tips.SetToolTip(controls.Controls[6], "Ctrl + C");
            tips.SetToolTip(title, "Click or press F2 to rename");
            Controls.Add(surface);
            Controls.Add(previous);
            Controls.Add(next);
            Controls.Add(header);
            Controls.Add(trimming);
            Controls.Add(smoothing);
            Controls.Add(seek);
            Controls.Add(controls);
            timer.Tick += (s, e) => Poll();
        }

        public string Current { get { return path; } }

        void Tool(Control panel)
        {
            trimming.Visible = panel == trimming;
            smoothing.Visible = panel == smoothing;
            seek.Range = panel == trimming;
            preview = false;
            Describe();
        }

        static string Exact(long ticks)
        {
            return Clock(ticks) + "." + (ticks / 1000000 % 10);
        }

        void Describe()
        {
            selection.Text = Exact((long)(seek.From * length)) + "  to  " + Exact((long)(seek.To * length)) + "   (" + ((seek.To - seek.From) * length / 1e7).ToString("0.0") + " s)";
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
            path = file;
            title.Text = Path.GetFileNameWithoutExtension(file);
            time.Text = "0:00 / 0:00";
            seek.Position = 0;
            length = 0;
            applied = -1;
            resume = 0;
            seek.From = 0;
            seek.To = 1;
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
            try
            {
                if (applied != volume.Value)
                {
                    surface.Media.SetVolume(volume.Value / 100f);
                    applied = volume.Value;
                }
                int state;
                surface.Media.GetState(out state);
                toggle.Text = state == 2 ? "Pause" : "Play";
                if (length != Read(true))
                {
                    length = Read(true);
                    Describe();
                }
                if (resume > 0 && length > 0)
                {
                    Jump(resume);
                    resume = 0;
                }
                long position = state == 1 ? 0 : Read(false);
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
            title.Finish(true);
            Shutdown();
            Closed();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            if (title.Editing)
                return base.ProcessCmdKey(ref message, data);
            if (data == Keys.Escape && (seek.Range || smoothing.Visible))
                Tool(null);
            else if (data == Keys.Escape)
                Close();
            else if (seek.Range && (data == Keys.I || data == Keys.O))
                Mark(data == Keys.I);
            else if (data == Keys.Space)
                Flip();
            else if (data == Keys.Left || data == Keys.Right)
                Step(data == Keys.Left ? -1 : 1);
            else if (data == Keys.Delete)
                Deleted();
            else if (data == Keys.F2)
                title.Edit();
            else if (data == (Keys.Control | Keys.C))
                Copied(path);
            else if ((data == (Keys.Shift | Keys.Left) || data == (Keys.Shift | Keys.Right)) && surface.Media != null)
            {
                try { Jump(Read(false) + (data == (Keys.Shift | Keys.Left) ? -50000000 : 50000000)); }
                catch (COMException) { }
            }
            else
                return base.ProcessCmdKey(ref message, data);
            return true;
        }
    }
}
