using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    static class Share
    {
        const long Limit = 19500000;
        static bool busy;

        public static double Seconds(string path)
        {
            using (Process task = Process.Start(new ProcessStartInfo(Recorder.Ffmpeg, "-hide_banner -i \"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
            {
                Match found = Regex.Match(task.StandardError.ReadToEnd(), @"Duration: (\d+:\d+:\d+\.\d+)");
                task.WaitForExit();
                if (!found.Success)
                    throw new Exception("Could not read that clip.");
                return Math.Max(1, TimeSpan.Parse(found.Groups[1].Value).TotalSeconds);
            }
        }

        static string Shrink(string path)
        {
            if (new FileInfo(path).Length <= Limit)
                return path;
            string folder = Path.Combine(Settings.Root, "share");
            string output = Path.Combine(folder, Path.GetFileName(path));
            Directory.CreateDirectory(folder);
            int rate = (int)(Limit * 8 * 0.92 / Seconds(path) / 1000) - 128;
            for (int attempt = 0; attempt < 3 && rate > 100; attempt++, rate = rate * 4 / 5)
            {
                Recorder.Run("-y -i \"" + path + "\" -vf \"scale=-2:'min(" + (rate >= 6000 ? 1080 : rate >= 1800 ? 720 : 480) + ",ih)'\" -r " + (rate >= 3000 ? 60 : 30) + " -c:v libx264 -preset veryfast -b:v " + rate + "k -maxrate " + rate + "k -bufsize " + rate * 2 + "k -pix_fmt yuv420p -c:a aac -b:a 128k -movflags +faststart \"" + output + "\"", folder);
                if (new FileInfo(output).Length <= Limit)
                    return output;
            }
            throw new Exception("That clip is too long to fit in 20 MB.");
        }

        public static void Copy(Control window, string path)
        {
            if (busy)
                return;
            busy = true;
            Toast.Pop("Getting your clip ready for Discord...");
            ThreadPool.QueueUserWorkItem(state =>
            {
                string result = null;
                string message = "Copied. Press Ctrl + V in Discord.";
                try { result = Shrink(path); }
                catch (Exception error)
                {
                    Log.Add("Copy for Discord failed: " + error.Message);
                    message = "Copy failed: " + error.Message;
                }
                window.BeginInvoke((Action)(() =>
                {
                    busy = false;
                    try
                    {
                        if (result != null)
                            Clipboard.SetFileDropList(new StringCollection { result });
                    }
                    catch (Exception error) { message = "Copy failed: " + error.Message; }
                    Toast.Pop(message);
                }));
            });
        }
    }
}
