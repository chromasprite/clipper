using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Clipper
{
    static class Edit
    {
        static List<Process> running = new List<Process>();
        static bool cancelled;
        static object previewing = new object();
        public static bool Busy;
        public static float Progress;
        public static Action<string, string> Finished;

        static string Number(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        static string Free(string path, string suffix, string extension = ".mp4")
        {
            string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + " " + suffix);
            string output = stem + extension;
            for (int number = 2; File.Exists(output); number++)
                output = stem + " " + number + extension;
            return output;
        }

        static void Run(string arguments, Action<int> frames, string program = null)
        {
            using (Process task = new Process { StartInfo = new ProcessStartInfo(program ?? Recorder.Ffmpeg, (program == null ? "-hide_banner -loglevel error -nostats -progress pipe:1 " : "") + arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
            {
                StringBuilder errors = new StringBuilder();
                task.ErrorDataReceived += (s, e) => errors.AppendLine(e.Data);
                lock (running)
                {
                    if (cancelled)
                        throw new Exception("Stopped.");
                    task.Start();
                    running.Add(task);
                }
                try
                {
                    Job.Add(task);
                    try { task.PriorityClass = ProcessPriorityClass.BelowNormal; }
                    catch (InvalidOperationException) { }
                    task.BeginErrorReadLine();
                    for (string line = task.StandardOutput.ReadLine(); line != null; line = task.StandardOutput.ReadLine())
                        if (line.StartsWith("frame="))
                            frames(int.Parse(line.Substring(6).Trim()));
                    task.WaitForExit();
                }
                finally
                {
                    lock (running)
                        running.Remove(task);
                }
                if (task.ExitCode != 0)
                    throw new Exception(errors.ToString().Trim());
            }
        }

        public static void Cancel()
        {
            lock (running)
            {
                cancelled = true;
                foreach (Process task in running)
                {
                    try { task.Kill(); }
                    catch (Exception) { }
                }
            }
        }

        static void Begin(Control window, string path, string output, Action work)
        {
            if (Busy)
            {
                Toast.Pop("Still working on the last one.");
                return;
            }
            Busy = true;
            cancelled = false;
            Progress = 0;
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message = null;
                try { work(); }
                catch (Exception error)
                {
                    message = cancelled ? "Stopped." : "Could not make the clip: " + error.GetBaseException().Message;
                    Log.Add(message);
                    if (File.Exists(output))
                        File.Delete(output);
                }
                window.BeginInvoke((Action)(() =>
                {
                    Busy = false;
                    if (message != null)
                        Toast.Pop(message);
                    else
                        Finished(path, output);
                }));
            });
        }

        public static void Trim(Control window, string path, double start, double length)
        {
            string output = Free(path, "trim");
            Begin(window, path, output, () => Run("-ss " + Number(start) + " -i \"" + path + "\" -t " + Number(length) + " -map 0:v:0 -map 0:a? -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart \"" + output + "\"", done => Progress = (float)Math.Min(0.99, done / (length * 60))));
        }

        public static void Gif(Control window, string path, double start, double length)
        {
            if (length > 20)
                Toast.Pop("GIFs are capped at 20 seconds, so this one uses the first 20.");
            length = Math.Min(length, 20);
            string output = Free(path, "gif", ".gif");
            Begin(window, path, output, () => Run("-ss " + Number(start) + " -i \"" + path + "\" -t " + Number(length) + " -an -vf \"fps=15,scale='min(480,iw)':-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4\" -loop 0 \"" + output + "\"", done => Progress = (float)Math.Min(0.99, done / (length * 15))));
        }

        public static void Fit(Control window, string path, double start, double length, int megabytes)
        {
            string output = Free(path, megabytes + "MB");
            Begin(window, path, output, () =>
            {
                int rate = (int)(megabytes * 8e6 * 0.9 / length / 1000) - 128;
                if (rate < 100)
                    throw new Exception("That is too long to fit in " + megabytes + " MB.");
                for (int attempt = 0; ; attempt++, rate = rate * 4 / 5)
                {
                    Run("-y -ss " + Number(start) + " -i \"" + path + "\" -t " + Number(length) + " -vf \"scale=-2:'min(" + (rate >= 6000 ? 1080 : rate >= 1800 ? 720 : 480) + ",ih)'" + (rate < 3000 ? ",fps=30" : "") + "\" -c:v libx264 -preset veryfast -b:v " + rate + "k -maxrate " + rate + "k -bufsize " + rate * 2 + "k -pix_fmt yuv420p -c:a aac -b:a 128k -movflags +faststart \"" + output + "\"", done => Progress = (float)Math.Min(0.99, done / (length * 60)));
                    if (new FileInfo(output).Length <= megabytes * 1000000L - 200000)
                        return;
                    if (attempt == 2 || rate * 4 / 5 < 100)
                        throw new Exception("Could not get it down to " + megabytes + " MB.");
                }
            });
        }

        public static void Frame(Control window, string path, double seconds)
        {
            string output = Free(path, "frame " + TimeSpan.FromSeconds(seconds).ToString(@"m\-ss"), ".png");
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message = null;
                try { Recorder.Run("-ss " + Number(seconds) + " -i \"" + path + "\" -frames:v 1 \"" + output + "\"", Path.GetDirectoryName(path)); }
                catch (Exception error) { message = "Could not grab the frame: " + error.Message; }
                window.BeginInvoke((Action)(() =>
                {
                    if (message != null)
                    {
                        Toast.Pop(message);
                        return;
                    }
                    try
                    {
                        using (Image image = Image.FromFile(output))
                            Clipboard.SetImage(new Bitmap(image));
                        Toast.Pop("Frame copied. Click to find the file.", () => Process.Start("explorer.exe", "/select,\"" + output + "\""), 4500);
                    }
                    catch (Exception error) { Toast.Pop("Saved the frame, but could not copy it: " + error.Message); }
                }));
            });
        }

        public static void Preview(string path, double seconds, Func<bool> wanted, Action<Image, int> ready)
        {
            const int count = 24;
            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    string folder = Path.Combine(Settings.Root, "strips");
                    string strip = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + "-" + File.GetLastWriteTime(path).Ticks + ".jpg");
                    lock (previewing)
                    {
                        if (!wanted())
                            return;
                        if (!File.Exists(strip))
                        {
                            Directory.CreateDirectory(folder);
                            using (Process task = Process.Start(new ProcessStartInfo(Recorder.Ffmpeg, "-hide_banner -loglevel error -y -i \"" + path + "\" -an -vf \"fps=" + Number(count / seconds) + ",scale=160:90:force_original_aspect_ratio=decrease,pad=160:90:-1:-1,tile=" + count + "x1\" -frames:v 1 -q:v 4 \"" + strip + ".part.jpg\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
                            {
                                Job.Add(task);
                                try { task.PriorityClass = ProcessPriorityClass.BelowNormal; }
                                catch (InvalidOperationException) { }
                                task.StandardError.ReadToEnd();
                                task.WaitForExit();
                                if (task.ExitCode != 0)
                                    return;
                            }
                            File.Move(strip + ".part.jpg", strip);
                        }
                    }
                    using (Image source = Image.FromFile(strip))
                        ready(new Bitmap(source), count);
                }
                catch (Exception error) { Log.Add("Preview failed: " + error.Message); }
            });
        }

        const string EngineHash = "5c46cf60620328055cbb76c947cd2243ff439867570f0128fe866b814a9d6532";

        static string Engine { get { return Path.Combine(Settings.Root, "rife", "rife-ncnn-vulkan.exe"); } }

        static void Install()
        {
            if (File.Exists(Engine))
                return;
            string zip = Path.Combine(Settings.Root, "rife.zip"), folder = Path.Combine(Settings.Root, "rife");
            using (var client = new WebClient())
                client.DownloadFile(Program.Source + "rife.zip", zip);
            using (var stream = File.OpenRead(zip))
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != EngineHash)
                {
                    stream.Close();
                    File.Delete(zip);
                    throw new Exception("The GPU engine download was damaged. Try again.");
                }
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            ZipFile.ExtractToDirectory(zip, folder);
            File.Delete(zip);
        }

        static double Rate(string path)
        {
            using (Process task = Process.Start(new ProcessStartInfo(Recorder.Ffmpeg, "-hide_banner -i \"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
            {
                Match found = Regex.Match(task.StandardError.ReadToEnd(), @"Video:.*?(\d+(?:\.\d+)?) fps");
                task.WaitForExit();
                return found.Success ? double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) : 60;
            }
        }

        static string[] Frames(string folder)
        {
            return Directory.GetFiles(folder).OrderBy(file => file, StringComparer.Ordinal).ToArray();
        }

        public static void Rife(Control window, string path, int fps, double speed)
        {
            string output = Free(path, fps + "fps" + (speed < 1 ? " slow" : "") + " gpu");
            Begin(window, path, output, () =>
            {
                Install();
                double length = Share.Seconds(path), source = Rate(path);
                int passes = Math.Max(1, (int)Math.Ceiling(Math.Log(fps / (source * speed), 2) - 0.01)), block = (int)Math.Round(4 * source), parts = (int)Math.Ceiling(length * source / block);
                string folder = Path.Combine(Settings.Root, "edit"), pictures = Path.Combine(folder, "in"), doubled = Path.Combine(folder, "out");
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                try
                {
                    for (int part = 0; part < parts; part++)
                    {
                        bool last = part == parts - 1;
                        Directory.CreateDirectory(pictures);
                        Directory.CreateDirectory(doubled);
                        Run("-ss " + Number(part * block / source) + " -i \"" + path + "\" -an -vf fps=" + Number(source) + (last ? "" : " -frames:v " + (block + 1)) + " -q:v 2 \"" + Path.Combine(pictures, "%08d.jpg") + "\"", done => { });
                        int real = Frames(pictures).Length - (last ? 0 : 1);
                        if (real < 1)
                            break;
                        for (int pass = 0; pass < passes; pass++)
                        {
                            Run("-i \"" + pictures + "\" -o \"" + doubled + "\" -m \"" + Path.Combine(Settings.Root, "rife", "rife-v4.6") + "\" -f %08d.jpg", done => { }, Engine);
                            foreach (string file in Frames(doubled).Skip(real * 2 + (last ? 0 : 1)))
                                File.Delete(file);
                            real *= 2;
                            Directory.Delete(pictures, true);
                            Directory.Move(doubled, pictures);
                            Directory.CreateDirectory(doubled);
                        }
                        string[] made = Frames(pictures);
                        foreach (string file in made.Skip(real))
                            File.Delete(file);
                        Run("-framerate " + Number(source * (1 << passes) * speed) + " -start_number " + int.Parse(Path.GetFileNameWithoutExtension(made[0])) + " -i \"" + Path.Combine(pictures, "%08d.jpg") + "\" -vf fps=" + fps + " -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p \"" + Path.Combine(folder, part + ".mp4") + "\"", done => { });
                        Directory.Delete(pictures, true);
                        Directory.Delete(doubled, true);
                        Progress = (float)Math.Min(0.99, (part + 1) / (double)parts);
                    }
                    File.WriteAllLines(Path.Combine(folder, "parts.txt"), Enumerable.Range(0, parts).Select(part => "file '" + part + ".mp4'").ToArray());
                    Run("-f concat -safe 0 -i \"" + Path.Combine(folder, "parts.txt") + "\" -i \"" + path + "\" -map 0:v -map 1:a? -c:v copy" + (speed == 1 ? " -c:a copy" : " -af " + (speed < 0.5 ? "atempo=0.5,atempo=0.5" : "atempo=0.5") + " -c:a aac -b:a 192k") + " -movflags +faststart \"" + output + "\"", done => { });
                }
                finally { Directory.Delete(folder, true); }
            });
        }

        public static void Smooth(Control window, string path, int fps, double speed, bool blend)
        {
            string output = Free(path, fps + "fps" + (speed < 1 ? " slow" : ""));
            Begin(window, path, output, () =>
            {
                double length = Share.Seconds(path);
                int size = (int)Math.Ceiling(length / (blend ? 1 : Math.Max(1, Math.Min(4, Environment.ProcessorCount / 4))));
                int[] frames = new int[(int)Math.Ceiling(length / size)];
                string folder = Path.Combine(Settings.Root, "edit");
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                try
                {
                    Parallel.For(0, frames.Length, new ParallelOptions { MaxDegreeOfParallelism = frames.Length }, part => Run("-ss " + part * size + " -t " + Number(size + 0.2) + " -i \"" + path + "\" -an -vf \"setpts=PTS/" + Number(speed) + ",minterpolate=fps=" + fps + (blend ? ":mi_mode=blend" : ":mi_mode=mci:mc_mode=obmc:me_mode=bilat:vsbmc=0") + ",trim=duration=" + Number(size / speed) + "\" -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p \"" + Path.Combine(folder, part + ".mp4") + "\"", done =>
                    {
                        frames[part] = done;
                        Progress = (float)Math.Min(0.99, frames.Sum() / (length / speed * fps));
                    }));
                    File.WriteAllLines(Path.Combine(folder, "parts.txt"), Enumerable.Range(0, frames.Length).Select(part => "file '" + part + ".mp4'").ToArray());
                    Run("-f concat -safe 0 -i \"" + Path.Combine(folder, "parts.txt") + "\" -i \"" + path + "\" -map 0:v -map 1:a? -c:v copy" + (speed == 1 ? " -c:a copy" : " -af " + (speed < 0.5 ? "atempo=0.5,atempo=0.5" : "atempo=0.5") + " -c:a aac -b:a 192k") + " -movflags +faststart \"" + output + "\"", done => { });
                }
                finally { Directory.Delete(folder, true); }
            });
        }
    }
}
