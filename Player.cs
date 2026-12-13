using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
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
            Moved(position);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float x = Theme.P(8) + position * (Width - Theme.P(16));
            float middle = Height / 2f;
            float thickness = Theme.P(6) + hover.Value * Theme.P(2);
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, Width - Theme.P(16), thickness), thickness / 2, Theme.Raised);
            Theme.Gradient(e.Graphics, new RectangleF(Theme.P(8), middle - thickness / 2, x - Theme.P(8), thickness), thickness / 2, 0);
            float size = Theme.P(12) + hover.Value * Theme.P(5);
            using (var brush = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(brush, x - size / 2, middle - size / 2, size, size);
        }
    }

    class Player : Panel
    {
        [DllImport("mfplay.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void MFPCreateMediaPlayer(string url, bool start, int options, IntPtr callback, IntPtr window, out IMediaPlayer player);

        public Action Closed;
        Surface surface = new Surface { Dock = DockStyle.Fill };
        Seek seek = new Seek { Dock = DockStyle.Bottom };
        Label title = new Label { Dock = DockStyle.Top, AutoEllipsis = true, ForeColor = Color.White };
        Label time = new Label { AutoSize = true, ForeColor = Theme.Muted };
        Slider volume = new Slider(100, 0, 100, 5, "%") { BackColor = Theme.Back };
        Timer timer = new Timer { Interval = 100 };
        Pill toggle;
        string path;
        long length;
        int applied;

        public Player()
        {
            title.Font = new Font("Segoe UI", 13, FontStyle.Bold);
            title.Height = Theme.P(36);
            seek.Height = Theme.P(30);
            seek.Moved = amount => Jump((long)(amount * length));
            toggle = new Pill("Pause", 90, Flip) { Primary = true };
            FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.P(52), WrapContents = false, Padding = new Padding(0, Theme.P(8), 0, 0) };
            time.Margin = new Padding(0, Theme.P(10), Theme.P(10), 0);
            volume.Margin = new Padding(0, Theme.P(3), 0, 0);
            volume.Width = Theme.P(200);
            controls.Controls.AddRange(new Control[] { new Pill("Back", 80, Close), toggle, time, new Pill("Open externally", 150, () =>
            {
                string current = path;
                Close();
                Process.Start(current);
            }), volume });
            Controls.Add(surface);
            Controls.Add(title);
            Controls.Add(seek);
            Controls.Add(controls);
            timer.Tick += (s, e) => Poll();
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
            try
            {
                IMediaPlayer media;
                MFPCreateMediaPlayer(file, true, 0, IntPtr.Zero, surface.Handle, out media);
                surface.Media = media;
                surface.Focus();
                timer.Start();
            }
            catch (Exception error)
            {
                Log.Add("Built-in player failed: " + error.Message);
                Close();
                Process.Start(file);
            }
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
                length = Read(true);
                long position = state == 1 ? 0 : Read(false);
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

        void Close()
        {
            Shutdown();
            Closed();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys data)
        {
            if (data == Keys.Escape)
                Close();
            else if (data == Keys.Space)
                Flip();
            else if ((data == Keys.Left || data == Keys.Right) && surface.Media != null)
            {
                try { Jump(Read(false) + (data == Keys.Left ? -50000000 : 50000000)); }
                catch (COMException) { }
            }
            else
                return base.ProcessCmdKey(ref message, data);
            return true;
        }
    }
}
