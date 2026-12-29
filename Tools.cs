using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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

    static class Json
    {
        public static string Write(object value)
        {
            var text = new StringBuilder();
            Put(text, value);
            return text.ToString();
        }

        static void Put(StringBuilder text, object value)
        {
            if (value == null)
                text.Append("null");
            else if (value is string)
            {
                text.Append('"');
                foreach (char letter in (string)value)
                    if (letter == '"' || letter == '\\')
                        text.Append('\\').Append(letter);
                    else if (letter < ' ')
                        text.Append("\\u").Append(((int)letter).ToString("x4"));
                    else
                        text.Append(letter);
                text.Append('"');
            }
            else if (value is int)
                text.Append(((int)value).ToString(CultureInfo.InvariantCulture));
            else if (value is Dictionary<string, object>)
            {
                text.Append('{');
                bool first = true;
                foreach (var pair in (Dictionary<string, object>)value)
                {
                    text.Append(first ? "" : ",");
                    first = false;
                    Put(text, pair.Key);
                    text.Append(':');
                    Put(text, pair.Value);
                }
                text.Append('}');
            }
            else
            {
                text.Append('[');
                bool first = true;
                foreach (object item in (System.Collections.IEnumerable)value)
                {
                    text.Append(first ? "" : ",");
                    first = false;
                    Put(text, item);
                }
                text.Append(']');
            }
        }

        public static object Read(string text)
        {
            int at = 0;
            object value = Take(text, ref at);
            Skip(text, ref at);
            if (at != text.Length)
                throw new FormatException("Unexpected text at " + at);
            return value;
        }

        static void Skip(string text, ref int at)
        {
            while (at < text.Length && char.IsWhiteSpace(text[at]))
                at++;
        }

        static object Take(string text, ref int at)
        {
            Skip(text, ref at);
            if (at >= text.Length)
                throw new FormatException("Unexpected end");
            char head = text[at];
            if (head == '{')
            {
                var made = new Dictionary<string, object>();
                at++;
                Skip(text, ref at);
                if (text[at] == '}')
                {
                    at++;
                    return made;
                }
                while (true)
                {
                    Skip(text, ref at);
                    string key = Take(text, ref at) as string;
                    Skip(text, ref at);
                    if (key == null || text[at++] != ':')
                        throw new FormatException("Expected a name and a colon at " + at);
                    made[key] = Take(text, ref at);
                    Skip(text, ref at);
                    char next = text[at++];
                    if (next == '}')
                        return made;
                    if (next != ',')
                        throw new FormatException("Expected a comma at " + at);
                }
            }
            if (head == '[')
            {
                var made = new List<object>();
                at++;
                Skip(text, ref at);
                if (text[at] == ']')
                {
                    at++;
                    return made;
                }
                while (true)
                {
                    made.Add(Take(text, ref at));
                    Skip(text, ref at);
                    char next = text[at++];
                    if (next == ']')
                        return made;
                    if (next != ',')
                        throw new FormatException("Expected a comma at " + at);
                }
            }
            if (head == '"')
            {
                var made = new StringBuilder();
                for (at++; text[at] != '"'; at++)
                {
                    if (text[at] != '\\')
                        made.Append(text[at]);
                    else
                    {
                        char code = text[++at];
                        if (code == 'u')
                        {
                            made.Append((char)Convert.ToInt32(text.Substring(at + 1, 4), 16));
                            at += 4;
                        }
                        else
                            made.Append(code == 'n' ? '\n' : code == 't' ? '\t' : code == 'r' ? '\r' : code == 'b' ? '\b' : code == 'f' ? '\f' : code);
                    }
                }
                at++;
                return made.ToString();
            }
            foreach (string word in new[] { "true", "false", "null" })
                if (string.CompareOrdinal(text, at, word, 0, word.Length) == 0)
                {
                    at += word.Length;
                    return word == "null" ? null : (object)(word == "true");
                }
            int start = at;
            while (at < text.Length && "+-0123456789.eE".IndexOf(text[at]) >= 0)
                at++;
            if (at == start)
                throw new FormatException("Unexpected character at " + at);
            return double.Parse(text.Substring(start, at - start), CultureInfo.InvariantCulture);
        }
    }

    static class Origin
    {
        public const string Marker = "Clipper game: ";
        static Dictionary<string, string> paths, found = new Dictionary<string, string>();
        static Dictionary<string, Image> icons = new Dictionary<string, Image>();
        static Encoding bytes = Encoding.GetEncoding(28591);

        static string FilePath { get { return Path.Combine(Settings.Root, "games.txt"); } }

        static Dictionary<string, string> Paths()
        {
            if (paths == null)
            {
                paths = new Dictionary<string, string>();
                try
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                        if (line.IndexOf('|') > 0)
                            paths[line.Substring(0, line.IndexOf('|'))] = line.Substring(line.IndexOf('|') + 1);
                }
                catch (IOException) { }
            }
            return paths;
        }

        public static string Label(string process)
        {
            if (string.IsNullOrEmpty(process))
                return "";
            string name = process;
            try
            {
                Process game = Process.GetProcessesByName(process).FirstOrDefault();
                if (game == null)
                    return Regex.Replace(name, "[\\\"\\x00-\\x1f]", "");
                string path = game.MainModule.FileName, product = FileVersionInfo.GetVersionInfo(path).ProductName ?? "";
                if (Regex.IsMatch(process, "^javaw?$", RegexOptions.IgnoreCase))
                    name = Regex.Match(game.MainWindowTitle, "Minecraft|Lunar|Badlion|Feather", RegexOptions.IgnoreCase).Value;
                else if (product.Trim().Length > 1 && !Regex.IsMatch(product, "Microsoft|Windows|Java|Unity|Unreal", RegexOptions.IgnoreCase))
                    name = product.Trim();
                name = Regex.Replace(name, "[\\\"\\x00-\\x1f]", "").Trim();
                if (name == "")
                    name = process;
                lock (icons)
                {
                    if (!Paths().ContainsKey(name) || Paths()[name] != path)
                    {
                        Paths()[name] = path;
                        icons.Remove(name);
                        Directory.CreateDirectory(Settings.Root);
                        File.WriteAllLines(FilePath, Paths().Select(pair => pair.Key + "|" + pair.Value).ToArray());
                    }
                }
            }
            catch (Exception) { }
            return name;
        }

        static string Chunk(FileStream stream, long from, int length)
        {
            byte[] data = new byte[length];
            stream.Position = from;
            int count = stream.Read(data, 0, length);
            string text = bytes.GetString(data, 0, count);
            int at = text.IndexOf(Marker, StringComparison.Ordinal);
            if (at < 0)
                return null;
            int end = at + Marker.Length;
            while (end < text.Length && text[end] >= ' ')
                end++;
            return Encoding.UTF8.GetString(bytes.GetBytes(text.Substring(at + Marker.Length, end - at - Marker.Length))).Trim();
        }

        public static string Read(string clip)
        {
            lock (found)
            {
                string game;
                if (found.TryGetValue(clip, out game))
                    return game;
                try
                {
                    using (var stream = new FileStream(clip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        game = Chunk(stream, Math.Max(0, stream.Length - 1048576), (int)Math.Min(stream.Length, 1048576)) ?? Chunk(stream, 0, (int)Math.Min(stream.Length, 1048576)) ?? "";
                }
                catch (IOException) { game = ""; }
                return found[clip] = game;
            }
        }

        public static Image Badge(string game)
        {
            lock (icons)
            {
                Image icon;
                if (icons.TryGetValue(game, out icon))
                    return icon;
                string path;
                if (Paths().TryGetValue(game, out path) && File.Exists(path))
                    try
                    {
                        using (Icon source = Icon.ExtractAssociatedIcon(path))
                            icon = new Bitmap(source.ToBitmap());
                    }
                    catch (Exception) { }
                return icons[game] = icon;
            }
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
