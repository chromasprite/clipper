using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Clipper
{
    class Note
    {
        public int Version;
        public string Date;
        public string[] Lines;

        public Note(int version, string date, params string[] lines)
        {
            Version = version;
            Date = date;
            Lines = lines;
        }

        public string Title { get { return "Patch v" + Version + ".0  " + Date; } }
    }

    static class Notes
    {
        public static readonly Note[] All =
        {
            new Note(50, "31/12/2026", "Mic noise suppression now uses RNNoise, a free neural network noise remover, on top of the existing filter. It downloads once (about 350 KB) the first time you use suppression, and the basic filter is used until then."),
            new Note(49, "31/12/2026", "Added a microphone test in Settings, Audio. It records 5 seconds using your current volume, auto level and noise suppression settings, then plays it back so you can hear exactly what your clips will sound like."),
            new Note(48, "31/12/2026", "Noise suppression now catches keyboard clicks and other sharp sounds, and cuts them by roughly 25 dB while your voice stays the same."),
            new Note(47, "31/12/2026", "Noise suppression is much stronger. It now also quiets the mic between words, so steady background noise is far less audible when you are not talking."),
            new Note(46, "30/12/2026", "New microphone noise suppression slider in Settings, Audio. It removes steady background noise like fans and hiss from your mic. Set it to 0% to turn it off.", "It adds about 10 milliseconds of delay to the mic only, which you will not notice."),
            new Note(45, "30/12/2026", "Added this patch notes page. It lists every update, newest first, and opens by itself the first time you start a new version.", "Click the version number at the top right to open it any time."),
            new Note(44, "30/12/2026", "Fixed clips looking slightly darker or higher in contrast than your screen. Colours are now converted with the standard video settings and labelled so players show them correctly.", "The log now records the colour format of the first clip each session."),
            new Note(43, "29/12/2026", "You can replace the save beep with your own sound from Settings, Audio. Any common audio file works and the first 5 seconds are used.", "Reset goes back to the built-in beep."),
            new Note(42, "29/12/2026", "Themes can be exported to a .json file and imported by other people, including their background picture and tiled images."),
            new Note(41, "29/12/2026", "Themes can tile several of your own pictures across the background, with an Image strength slider.", "Pictures stay on your PC and are never sent anywhere."),
            new Note(40, "29/12/2026", "New dark red and warning yellow theme with scanlines."),
            new Note(39, "29/12/2026", "New GPU smooth option for frame interpolation. It runs on your graphics card, is much lighter on the CPU, and downloads a small add-on the first time you use it."),
            new Note(38, "29/12/2026", "Smooth motion now uses fewer workers so it no longer takes most of the CPU and memory."),
            new Note(37, "29/12/2026", "Smooth motion splits the clip across more CPU cores and re-processes less overlap between pieces."),
            new Note(36, "28/12/2026", "Microphone: new Auto mic level that brings quiet voices up, boost range up to 400%, and the slider now applies instantly.", "A limiter on the final mix stops loud sound from distorting when the mic is turned up."),
            new Note(35, "22/12/2026", "Each clip is tagged with the game it came from, including full screen clips.", "The library card shows the game's icon, or its name if the icon can't be found."),
            new Note(34, "22/12/2026", "Delete clips instantly, including from the viewer, with a 6 second undo (Ctrl+Z).", "Click the video to pause and double-click for full screen.", "Hover timeline with preview thumbnails, speed control, frame stepping, mouse wheel volume and mute.", "Export a GIF or a size-limited copy, and copy a single frame.", "Stars and a starred filter, multi-select, drag-drop import, window size memory, shortcut sheet (F1) and a lighter, smoother interface."),
            new Note(33, "15/12/2026", "Measures the gap between audio and video at the start of each recording and corrects it automatically."),
            new Note(32, "15/12/2026", "Wakes less often to save power and shows the recorder's CPU use in the status box."),
            new Note(31, "14/12/2026", "Trim clips and add frame interpolation (smooth motion, slow motion and higher frame rates) from the viewer."),
            new Note(30, "14/12/2026", "Upload keys are registered automatically with an invite code, so there is nothing to set up by hand."),
            new Note(29, "14/12/2026", "Previous and next arrows in the viewer, keyboard shortcuts, search, sort, drag clips to share them, and a clickable save popup."),
            new Note(28, "14/12/2026", "Removed a fixed sound delay that was added when mixing started."),
            new Note(27, "14/12/2026", "Theme editor: change colours, font, rounding and letter spacing, and save your own themes."),
            new Note(26, "14/12/2026", "Interface overhaul with a flat, compact style."),
            new Note(25, "14/12/2026", "Add games to the auto-detect list and see what Clipper currently detects."),
            new Note(24, "14/12/2026", "Automatic game detection in the Record option."),
            new Note(23, "14/12/2026", "Sound is captured without waiting for the video encoder to start, and audio glitches are logged."),
            new Note(22, "13/12/2026", "An upload key is created automatically on first start."),
            new Note(21, "13/12/2026", "Fixed the Clipper Cloud server address."),
            new Note(20, "13/12/2026", "Themes with background art and your own images."),
            new Note(19, "13/12/2026", "Corrected audio clock drift so long sessions no longer gap or skip."),
            new Note(18, "13/12/2026", "Fixed uploads failing on Windows."),
            new Note(17, "13/12/2026", "Upload keys can be made from the Cloud settings tab."),
            new Note(16, "13/12/2026", "Clipper Cloud: upload a clip and share a link that plays in the browser."),
            new Note(15, "13/12/2026", "Statistics page, seamless audio joins and a smoother interface."),
            new Note(13, "13/12/2026", "Copy for Discord: copies a clip shrunk to fit the free upload limit."),
            new Note(12, "13/12/2026", "Checks for updates when the app starts."),
            new Note(11, "13/12/2026", "Record a single app, and saves are confirmed instantly."),
            new Note(10, "13/12/2026", "Rename a clip from the player and open its folder."),
            new Note(9, "13/12/2026", "Play clips inside the app."),
            new Note(8, "13/12/2026", "Audio tab with device, microphone, volumes and per-app sound."),
            new Note(7, "13/12/2026", "The save beep is now a soft sine tone."),
            new Note(6, "13/12/2026", "Library home screen, any keybind, easier sharing, and NVIDIA and Intel support."),
            new Note(5, "12/12/2026", "Tries more GPU capture paths before copying frames through the CPU."),
            new Note(4, "12/12/2026", "Shows the version number, and the popup can no longer interrupt clipping."),
            new Note(3, "12/12/2026", "Fixed a popup crash that blocked further clips, plus a faster save and an instant beep."),
            new Note(2, "12/12/2026", "Animated interface, chiptune beep, popup, and starting with Windows by default."),
            new Note(1, "12/12/2026", "First release: press a hotkey to save the last seconds of your screen, with in-app updates.")
        };
    }

    class Entry : Smooth
    {
        public Note Note;
        public Action Moved = delegate { };
        Anim open;
        int body;
        bool opened;

        int Head { get { return Theme.P(36); } }

        public Entry(Note note)
        {
            Note = note;
            open = new Anim(() =>
            {
                Height = Head + (int)(body * open.Value);
                Moved();
                Invalidate();
            }, 0.2f);
            Height = Head;
        }

        public bool IsOpen { get { return opened; } }

        public void Measure()
        {
            using (Graphics graphics = CreateGraphics())
            using (var format = Wrap())
                body = Theme.P(14) + Note.Lines.Sum(line => (int)Math.Ceiling(graphics.MeasureString(line, Theme.Type(9, FontStyle.Regular), Math.Max(10, Width - Theme.P(48)), format).Height) + Theme.P(6));
            Height = Head + (int)(body * open.Value);
        }

        static StringFormat Wrap()
        {
            return new StringFormat(StringFormat.GenericDefault) { Trimming = StringTrimming.Word };
        }

        public void Toggle(bool on)
        {
            opened = on;
            Measure();
            open.To(on ? 1 : 0);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = e.Y < Head ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Y < Head)
                Toggle(!opened);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(Theme.Back);
            Theme.Fill(graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.Rounding, Theme.Surface);
            Theme.Fill(graphics, new RectangleF(0, 0, Theme.P(3), Head - 1), 0, Note.Version == Notes.All[0].Version ? Theme.Warm : Theme.Accent);
            Theme.Write(graphics, Note.Title, 9.5f, Theme.Text, new RectangleF(Theme.P(14), 0, Width - Theme.P(60), Head), StringAlignment.Near, FontStyle.Bold);
            float x = Width - Theme.P(24), y = Head / 2f, turn = open.Value;
            using (var pen = new Pen(Theme.Muted, Math.Max(1.5f, Theme.P(2) * 0.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float reach = Theme.P(5), rise = reach * (1 - 2 * turn) * 0.7f;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.DrawLines(pen, new[] { new PointF(x - reach, y - rise / 2), new PointF(x, y + rise / 2), new PointF(x + reach, y - rise / 2) });
            }
            if (body == 0 || Height <= Head)
                return;
            float top = Head + Theme.P(2);
            using (var brush = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1f, open.Value * 1.4f)), Theme.Text)))
            using (var dot = new SolidBrush(Theme.Warm))
            using (var format = Wrap())
                foreach (string line in Note.Lines)
                {
                    float height = e.Graphics.MeasureString(line, Theme.Type(9, FontStyle.Regular), Math.Max(10, Width - Theme.P(48)), format).Height;
                    graphics.FillEllipse(dot, Theme.P(16), top + Theme.P(6), Theme.P(4), Theme.P(4));
                    graphics.DrawString(line, Theme.Type(9, FontStyle.Regular), brush, new RectangleF(Theme.P(28), top, Width - Theme.P(48), height + Theme.P(2)), format);
                    top += height + Theme.P(6);
                }
        }
    }

    class Patches : Sheet
    {
        List<Entry> entries = new List<Entry>();

        public Patches()
        {
            AutoScroll = true;
            Theme.Dark(this);
            foreach (Note note in Notes.All)
            {
                var entry = new Entry(note) { Moved = Arrange };
                entries.Add(entry);
                Controls.Add(entry);
            }
            Resize += (s, e) => Arrange(true);
        }

        public void Reveal(bool newest)
        {
            AutoScrollPosition = Point.Empty;
            foreach (Entry entry in entries)
                if (entry.IsOpen)
                    entry.Toggle(false);
            if (newest && entries.Count > 0)
                entries[0].Toggle(true);
        }

        void Arrange()
        {
            Arrange(false);
        }

        void Arrange(bool remeasure)
        {
            int offset = AutoScrollPosition.Y;
            AutoScrollMinSize = new Size(0, entries.Sum(entry => entry.Height + Theme.P(6)));
            int top = offset, width = Math.Max(10, Width - SystemInformation.VerticalScrollBarWidth - Theme.P(10));
            SuspendLayout();
            foreach (Entry entry in entries)
            {
                if (remeasure && entry.Width != width)
                {
                    entry.Width = width;
                    entry.Measure();
                }
                entry.SetBounds(Theme.P(2), top, width, entry.Height);
                top += entry.Height + Theme.P(6);
            }
            ResumeLayout();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
                Arrange(true);
        }
    }
}
