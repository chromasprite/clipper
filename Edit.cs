using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Clipper
{
    static class Edit
    {
        static List<Process> running = new List<Process>();
        static bool cancelled;
        public static bool Busy;
        public static float Progress;
        public static Action<string, string> Finished;

        static string Number(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        static string Free(string path, string suffix)
        {
            string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + " " + suffix);
            string output = stem + ".mp4";
            for (int number = 2; File.Exists(output); number++)
                output = stem + " " + number + ".mp4";
            return output;
        }

        static void Run(string arguments, Action<int> frames)
        {
            using (Process task = new Process { StartInfo = new ProcessStartInfo(Recorder.Ffmpeg, "-hide_banner -loglevel error -nostats -progress pipe:1 " + arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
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

        public static void Smooth(Control window, string path, int fps, double speed, bool blend)
        {
            string output = Free(path, fps + "fps" + (speed < 1 ? " slow" : ""));
            Begin(window, path, output, () =>
            {
                double length = Share.Seconds(path);
                int size = (int)Math.Ceiling(length / (blend ? 1 : Math.Max(1, Environment.ProcessorCount / 2)));
                int[] frames = new int[(int)Math.Ceiling(length / size)];
                string folder = Path.Combine(Settings.Root, "edit");
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                try
                {
                    Parallel.For(0, frames.Length, new ParallelOptions { MaxDegreeOfParallelism = frames.Length }, part => Run("-ss " + part * size + " -t " + Number(size + 0.5) + " -i \"" + path + "\" -an -vf \"setpts=PTS/" + Number(speed) + ",minterpolate=fps=" + fps + (blend ? ":mi_mode=blend" : ":mi_mode=mci:mc_mode=obmc:me_mode=bilat:vsbmc=0") + ",trim=duration=" + Number(size / speed) + "\" -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p \"" + Path.Combine(folder, part + ".mp4") + "\"", done =>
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
