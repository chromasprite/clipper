using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    static class Stats
    {
        const string Counter = "https://abacus.jasoncameron.dev/";

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window, out int id);

        static string FilePath { get { return Path.Combine(Settings.Root, "stats.txt"); } }

        public static string Foreground()
        {
            try
            {
                int id;
                GetWindowThreadProcessId(GetForegroundWindow(), out id);
                string name = Process.GetProcessById(id).ProcessName;
                return id == Process.GetCurrentProcess().Id || name == "explorer" ? "Desktop" : name;
            }
            catch (Exception) { return "Desktop"; }
        }

        public static void Record(int seconds, string app, bool share)
        {
            try
            {
                Directory.CreateDirectory(Settings.Root);
                File.AppendAllText(FilePath, DateTime.Now.Ticks + "|" + seconds + "|" + app + Environment.NewLine);
                if (share)
                    using (var client = new WebClient())
                        client.DownloadString(Counter + "hit/chromasprite-clipper/clips");
            }
            catch (Exception error) { Log.Add("Statistics not saved: " + error.Message); }
        }

        public static List<string[]> Load()
        {
            return File.Exists(FilePath) ? File.ReadAllLines(FilePath).Select(line => line.Split('|')).Where(parts => parts.Length == 3).ToList() : new List<string[]>();
        }

        public static string Everyone()
        {
            try
            {
                using (var client = new WebClient())
                    return int.Parse(Regex.Match(client.DownloadString(Counter + "get/chromasprite-clipper/clips"), @"\d+").Value).ToString("N0");
            }
            catch (WebException error)
            {
                HttpWebResponse response = error.Response as HttpWebResponse;
                return response != null && response.StatusCode == HttpStatusCode.NotFound ? "0" : "Offline";
            }
            catch (Exception) { return "Offline"; }
        }
    }

    class StatsView : Smooth
    {
        List<string[]> clips = new List<string[]>();
        string everyone = "...";
        Anim grow;

        public StatsView()
        {
            grow = new Anim(Invalidate, 0.12f);
        }

        public void Reload()
        {
            clips = Stats.Load();
            everyone = "...";
            grow.Value = 0;
            grow.To(1);
            ThreadPool.QueueUserWorkItem(state =>
            {
                string total = Stats.Everyone();
                if (IsHandleCreated)
                    BeginInvoke((Action)(() =>
                    {
                        everyone = total;
                        Invalidate();
                    }));
            });
        }

        static string Friendly(string app)
        {
            return app == "RobloxPlayerBeta" ? "Roblox" : app;
        }

        void Tile(Graphics graphics, int index, string label, string value)
        {
            float width = (Width - 1 - Theme.P(36)) / 4f;
            RectangleF area = new RectangleF(index * (width + Theme.P(12)), Theme.P(46), width, Theme.P(92));
            Theme.Fill(graphics, area, Theme.P(14), Theme.Surface);
            Theme.Write(graphics, label, 9, Theme.Muted, new RectangleF(area.X + Theme.P(12), area.Y + Theme.P(12), width - Theme.P(16), Theme.P(22)));
            Theme.Write(graphics, value, 18, Color.White, new RectangleF(area.X + Theme.P(10), area.Y + Theme.P(40), width - Theme.P(14), Theme.P(40)), StringAlignment.Near, FontStyle.Bold);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var games = clips.Where(clip => clip[2] != "Desktop").GroupBy(clip => Friendly(clip[2])).OrderByDescending(group => group.Count()).Take(5).ToList();
            Theme.Write(e.Graphics, "Statistics", 18, Color.White, new RectangleF(0, 0, Width, Theme.P(36)), StringAlignment.Near, FontStyle.Bold);
            Tile(e.Graphics, 0, "Your clips", clips.Count.ToString("N0"));
            Tile(e.Graphics, 1, "Average length", clips.Count == 0 ? "-" : Math.Round(clips.Average(clip => double.Parse(clip[1]))) + " s");
            Tile(e.Graphics, 2, "Most clipped", games.Count == 0 ? "-" : games[0].Key);
            Tile(e.Graphics, 3, "Everyone's clips", everyone);

            float top = Theme.P(152);
            float height = (Height - top - Theme.P(13)) / 2f;
            Theme.Fill(e.Graphics, new RectangleF(0, top, Width - 1, height), Theme.P(14), Theme.Surface);
            Theme.Write(e.Graphics, "Most clipped apps", 10, Color.White, new RectangleF(Theme.P(16), top + Theme.P(8), Width, Theme.P(26)), StringAlignment.Near, FontStyle.Bold);
            float row = (height - Theme.P(46)) / 5f;
            for (int i = 0; i < games.Count; i++)
            {
                float y = top + Theme.P(40) + i * row;
                float length = (Width - Theme.P(230)) * games[i].Count() / (float)games[0].Count() * grow.Value;
                Theme.Write(e.Graphics, games[i].Key, 9, Theme.Muted, new RectangleF(Theme.P(16), y, Theme.P(140), row));
                Theme.Highlight(e.Graphics, new RectangleF(Theme.P(164), y + row * 0.2f, length, row * 0.6f), Theme.P(5), 0);
                Theme.Write(e.Graphics, games[i].Count().ToString(), 9, Color.White, new RectangleF(Theme.P(170) + length, y, Theme.P(50), row));
            }
            if (games.Count == 0)
                Theme.Write(e.Graphics, "Save a clip while a game is open to see it here.", 10, Theme.Muted, new RectangleF(0, top, Width, height), StringAlignment.Center);

            top += height + Theme.P(12);
            Theme.Fill(e.Graphics, new RectangleF(0, top, Width - 1, height), Theme.P(14), Theme.Surface);
            Theme.Write(e.Graphics, "Last 7 days", 10, Color.White, new RectangleF(Theme.P(16), top + Theme.P(8), Width, Theme.P(26)), StringAlignment.Near, FontStyle.Bold);
            int[] days = Enumerable.Range(0, 7).Select(i => clips.Count(clip => new DateTime(long.Parse(clip[0])).Date == DateTime.Today.AddDays(i - 6))).ToArray();
            float column = (Width - Theme.P(32)) / 7f;
            float space = height - Theme.P(86);
            for (int i = 0; i < 7; i++)
            {
                float x = Theme.P(16) + i * column;
                float bar = Math.Max(Theme.P(3), space * days[i] / Math.Max(1, days.Max()) * grow.Value);
                Theme.Highlight(e.Graphics, new RectangleF(x + column * 0.25f, top + height - Theme.P(30) - bar, column * 0.5f, bar), Theme.P(5), 0);
                Theme.Write(e.Graphics, days[i].ToString(), 9, Color.White, new RectangleF(x, top + height - Theme.P(52) - bar, column, Theme.P(20)), StringAlignment.Center);
                Theme.Write(e.Graphics, DateTime.Today.AddDays(i - 6).ToString("ddd"), 9, Theme.Muted, new RectangleF(x, top + height - Theme.P(26), column, Theme.P(20)), StringAlignment.Center);
            }
        }
    }
}
