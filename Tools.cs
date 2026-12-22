using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    static class Stars
    {
        static HashSet<string> names;

        static HashSet<string> All()
        {
            if (names == null)
            {
                names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (string line in File.ReadAllLines(Path.Combine(Settings.Root, "stars.txt")))
                        if (line.Length > 0)
                            names.Add(line);
                }
                catch (IOException) { }
            }
            return names;
        }

        public static bool Has(string path)
        {
            return All().Contains(Path.GetFileName(path));
        }

        public static void Set(string path, bool on)
        {
            if (on ? !All().Add(Path.GetFileName(path)) : !All().Remove(Path.GetFileName(path)))
                return;
            try
            {
                Directory.CreateDirectory(Settings.Root);
                File.WriteAllLines(Path.Combine(Settings.Root, "stars.txt"), All().ToArray());
            }
            catch (IOException) { }
        }

        public static void Move(string from, string to)
        {
            if (!Has(from))
                return;
            Set(from, false);
            Set(to, true);
        }
    }

    static class Trash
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

        public static string Take(string path, string trash)
        {
            Directory.CreateDirectory(trash);
            try { new DirectoryInfo(trash).Attributes |= FileAttributes.Hidden; }
            catch (IOException) { }
            string target = Path.Combine(trash, DateTime.Now.Ticks + "-" + Path.GetFileName(path));
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(path, target);
                    return target;
                }
                catch (IOException)
                {
                    if (attempt >= 10)
                        return null;
                    Thread.Sleep(50);
                }
            }
        }

        public static void Empty(string trash)
        {
            if (!Directory.Exists(trash))
                return;
            string[] files = Directory.GetFiles(trash);
            if (files.Length == 0)
                return;
            FileOperation operation = new FileOperation { Function = 3, From = string.Join("\0", files) + "\0\0", Flags = 0x454 };
            SHFileOperation(ref operation);
        }

        public static void Tidy()
        {
            foreach (string name in new[] { "thumbs", "strips", "share" })
            {
                string folder = Path.Combine(Settings.Root, name);
                if (!Directory.Exists(folder))
                    continue;
                foreach (string file in Directory.GetFiles(folder))
                {
                    try
                    {
                        if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-60))
                            File.Delete(file);
                    }
                    catch (IOException) { }
                }
            }
        }
    }

    class Cheatsheet : Control
    {
        static string[][] library =
        {
            new[] { "Enter  /  click", "Watch the clip" },
            new[] { "Arrow keys", "Move around" },
            new[] { "Ctrl + click, Shift + click", "Pick several clips" },
            new[] { "Ctrl + A", "Pick every clip" },
            new[] { "Delete", "Delete (undo with Ctrl + Z)" },
            new[] { "F2", "Rename" },
            new[] { "Ctrl + D", "Star or unstar" },
            new[] { "Ctrl + C", "Copy for Discord" },
            new[] { "Ctrl + F", "Search" },
            new[] { "F5", "Refresh" },
            new[] { "Drag a clip", "Into Discord to share it" },
            new[] { "Drop an .mp4 here", "Add it to the library" }
        };

        static string[][] viewer =
        {
            new[] { "Space  /  click video", "Play or pause" },
            new[] { "Double-click  /  F", "Full screen" },
            new[] { "Left  /  Right", "Previous or next clip" },
            new[] { "Shift + Left / Right", "Skip 5 seconds" },
            new[] { "Mouse wheel", "Volume (on the timeline: skip)" },
            new[] { "Up  /  Down", "Volume" },
            new[] { "M", "Mute" },
            new[] { "[  and  ]", "Slower and faster" },
            new[] { ",  and  .", "Step one frame" },
            new[] { "I  and  O", "Start and end of a cut" },
            new[] { "S", "Copy the frame on screen" },
            new[] { "Delete  /  Ctrl + Z", "Delete  /  undo" },
            new[] { "Ctrl + D", "Star or unstar" },
            new[] { "Esc", "Back" }
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            e.Graphics.Clear(Theme.Back);
            for (int column = 0; column < 2; column++)
            {
                string[][] rows = column == 0 ? library : viewer;
                float x = Theme.P(20) + column * Theme.P(330);
                Theme.Write(e.Graphics, column == 0 ? "LIBRARY" : "VIEWER", 9, Theme.Accent, new RectangleF(x, Theme.P(14), Theme.P(300), Theme.P(24)), StringAlignment.Near, FontStyle.Bold);
                for (int i = 0; i < rows.Length; i++)
                {
                    Theme.Write(e.Graphics, rows[i][0], 9, Theme.Text, new RectangleF(x, Theme.P(44 + i * 28), Theme.P(150), Theme.P(26)), StringAlignment.Near, FontStyle.Bold);
                    Theme.Write(e.Graphics, rows[i][1], 9, Theme.Muted, new RectangleF(x + Theme.P(150), Theme.P(44 + i * 28), Theme.P(168), Theme.P(26)));
                }
            }
        }

        public static void Show(Form owner)
        {
            using (var dialog = new Form { Text = "Shortcuts", ClientSize = new Size(Theme.P(680), Theme.P(450)), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Back, KeyPreview = true })
            {
                Theme.Dark(dialog);
                dialog.KeyDown += (s, e) => dialog.Close();
                dialog.Controls.Add(new Cheatsheet { Dock = DockStyle.Fill });
                dialog.ShowDialog(owner);
            }
        }
    }
}
