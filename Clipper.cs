using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Clipper
{
    public class Settings
    {
        public int Seconds = 30;
        public int Height = 1080;
        public int Fps = 60;
        public int Bitrate = 20;
        public int Screen = 0;
        public int AudioDelay = 0;
        public bool Audio = true;
        public bool Sound = true;
        public bool Startup = true;
        public bool Mic = false;
        public int Volume = 100;
        public int MicVolume = 100;
        public bool MicAuto = true;
        public int MicClean = 50;
        public string Output = "";
        public string Microphone = "";
        public string Muted = "";
        public string App = "";
        public bool AppSound = true;
        public bool Count = true;
        public string CloudToken = "";
        public string Invite = "";
        public string Skin = "Graphite";
        public string Roster = "";
        public string Window = "";
        public int Notes = 0;
        public int PlayVolume = 100;
        public int PlayEnd = 0;
        public Keys Hotkey = Keys.F4;
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clips");

        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipper");

        public bool HasSound { get { return Audio || Mic; } }

        public string Game { get; set; }

        public string Only { get { return App == "auto" ? Game ?? "" : App; } }

        public static string Describe(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            return ((key & Keys.Control) != 0 ? "Ctrl + " : "") + ((key & Keys.Alt) != 0 ? "Alt + " : "") + ((key & Keys.Shift) != 0 ? "Shift + " : "") + (code >= Keys.D0 && code <= Keys.D9 ? ((char)code).ToString() : code.ToString());
        }

        public static Settings Load()
        {
            Settings settings = new Settings();
            try
            {
                foreach (string[] pair in File.ReadAllLines(Path.Combine(Root, "settings.ini")).Select(line => line.Split(new[] { '=' }, 2)))
                {
                    var field = typeof(Settings).GetField(pair[0]);
                    if (field != null && !field.IsStatic)
                        field.SetValue(settings, field.FieldType.IsEnum ? Enum.Parse(field.FieldType, pair[1]) : Convert.ChangeType(pair[1], field.FieldType));
                }
            }
            catch (Exception) { }
            return settings;
        }

        public void Save()
        {
            Directory.CreateDirectory(Root);
            File.WriteAllLines(Path.Combine(Root, "settings.ini"), typeof(Settings).GetFields().Where(field => !field.IsStatic).Select(field => field.Name + "=" + field.GetValue(this)).ToArray());
        }
    }

    static class Log
    {
        static List<string> lines = new List<string>();
        static System.Threading.Timer writer;
        static bool pending;
        public static int Version;

        public static void Flush()
        {
            lock (lines)
            {
                pending = false;
                try
                {
                    Directory.CreateDirectory(Settings.Root);
                    File.WriteAllLines(Path.Combine(Settings.Root, "log.txt"), lines.ToArray());
                }
                catch (IOException) { }
            }
        }

        public static void Add(string line)
        {
            lock (lines)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].EndsWith("  " + line))
                    return;
                lines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + line);
                if (lines.Count > 200)
                    lines.RemoveAt(0);
                Version++;
                if (pending)
                    return;
                pending = true;
                if (writer == null)
                    writer = new System.Threading.Timer(state => Flush(), null, 1000, -1);
                else
                    writer.Change(1000, -1);
            }
        }

        public static string Text()
        {
            lock (lines)
                return string.Join(Environment.NewLine, lines.ToArray());
        }
    }

    static class Job
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Basic
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr MinimumSet, MaximumSet;
            public uint ActiveProcesses;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Extended
        {
            public Basic Basic;
            public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll")]
        static extern bool SetInformationJobObject(IntPtr job, int type, ref Extended info, int length);

        [DllImport("kernel32.dll")]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        static IntPtr handle;

        public static void Add(Process process)
        {
            if (handle == IntPtr.Zero)
            {
                handle = CreateJobObject(IntPtr.Zero, null);
                Extended info = new Extended();
                info.Basic.Flags = 0x2000;
                SetInformationJobObject(handle, 9, ref info, Marshal.SizeOf(typeof(Extended)));
            }
            AssignProcessToJobObject(handle, process.Handle);
        }
    }

    class Recorder
    {
        public static string Ffmpeg = Path.Combine(Settings.Root, "ffmpeg.exe");
        static string buffer = Path.Combine(Settings.Root, "buffer");
        static string[] names = { "AMD graphics processing", "AMD graphics capture", "NVIDIA graphics capture", "AMD encoder with light CPU copy", "AMD encoder with CPU copy", "NVIDIA encoder with CPU copy", "Intel encoder", "CPU fallback" };

        [StructLayout(LayoutKind.Sequential)]
        struct Box
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr window, out Box box);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        Settings settings;
        Process process;
        IntPtr handle;
        Size size;
        bool waiting;
        Stopwatch uptime = new Stopwatch();
        Stopwatch progress = new Stopwatch();
        string latest;
        int mode;
        bool stopped = true;
        bool worked;
        bool failed;
        int ticks;
        TimeSpan recorderTime, appTime;
        Stopwatch cpu = new Stopwatch();
        int recorderLoad, appLoad, lag;
        bool measured, calibrated, retune;

        public bool Active { get { return !stopped; } }

        public float Ready
        {
            get { return stopped ? 0 : Math.Min(1f, Math.Max(0, Segments().Length - 1) / (float)settings.Seconds); }
        }

        public string Status
        {
            get { return failed ? "Recording failed" : waiting && !stopped ? "Waiting for app" : stopped ? "Paused" : latest != null && progress.ElapsedMilliseconds < 4000 ? "Recording" : "Starting..."; }
        }

        public string Detail
        {
            get { return stopped ? "" : waiting ? "Open " + (settings.App == "auto" ? "a game" + (Games.Seen == "" ? "" : "  |  Last window: " + Games.Seen) : settings.App) + (settings.App == "auto" ? "" : " to start recording") : (settings.App == "auto" ? settings.Game + "  |  " : "") + names[mode] + "  |  " + Math.Min(Math.Max(0, Segments().Length - 1), settings.Seconds) + " of " + settings.Seconds + " seconds ready  |  CPU: recorder " + recorderLoad + "%, app " + appLoad + "%"; }
        }

        static string[] Segments()
        {
            return Directory.Exists(buffer) ? Directory.GetFiles(buffer, "seg*.ts").OrderBy(name => name).ToArray() : new string[0];
        }

        public void Start(Settings current)
        {
            Stop();
            settings = current;
            Directory.CreateDirectory(buffer);
            foreach (string file in Segments())
                Delete(file);
            mode = 0;
            worked = false;
            calibrated = false;
            stopped = false;
            failed = false;
            Launch();
        }

        Size Target()
        {
            Size source;
            if (settings.App.Length > 0)
            {
                Box box;
                GetClientRect(handle, out box);
                source = new Size(Math.Max(2, box.Right), Math.Max(2, box.Bottom));
            }
            else
                source = (settings.Screen > 0 && settings.Screen < Screen.AllScreens.Length ? Screen.AllScreens[settings.Screen] : Screen.PrimaryScreen).Bounds.Size;
            int height = settings.Height > 0 && settings.Height < source.Height ? settings.Height : source.Height;
            return new Size(source.Width * height / source.Height / 2 * 2, height / 2 * 2);
        }

        string Video()
        {
            Screen screen = settings.Screen > 0 && settings.Screen < Screen.AllScreens.Length ? Screen.AllScreens[settings.Screen] : Screen.PrimaryScreen;
            bool app = settings.App.Length > 0;
            bool scale = !app && size.Height < screen.Bounds.Height;
            string audio = settings.HasSound ? "-itsoffset " + ((settings.AudioDelay - lag) / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " -f s16le -ar 48000 -ac 2 -i pipe:0 " : "";
            string map = settings.HasSound ? " -map 0:a" : "";
            string amd = " -c:v h264_amf -usage transcoding -quality speed -rc cbr";
            string nvidia = " -c:v h264_nvenc -preset p4 -rc cbr";
            string grab = "-filter_complex \"" + (app ? "gfxcapture=hwnd=" + handle.ToInt64() + ":max_framerate=" + settings.Fps + ":width=" + size.Width + ":height=" + size.Height + ":resize_mode=scale_aspect,fps=" + settings.Fps : "ddagrab=output_idx=" + settings.Screen + ":framerate=" + settings.Fps);
            string direct = audio + grab + (scale ? ",scale_d3d11=width=" + size.Width + ":height=" + size.Height + ":format=nv12" : "") + "[v]\" -map \"[v]\"" + map;
            string copied = audio + grab + ",hwdownload,format=bgra" + (scale ? ",scale=" + size.Width + ":" + size.Height : "");
            string matrix = ",scale=out_color_matrix=bt709:out_range=tv,format=nv12";
            string output = "[v]\" -map \"[v]\"" + map;
            switch (mode)
            {
                case 0: return audio + grab + ",vpp_amf=w=" + size.Width + ":h=" + size.Height + ":format=nv12" + (Profiled() ? ":color_profile=bt709" : "") + output + amd;
                case 1: return direct + amd;
                case 2: return direct + nvidia;
                case 3: return copied + matrix + output + amd;
                case 4: return copied + matrix + output + amd;
                case 5: return copied + matrix + output + nvidia;
                case 6: return copied + matrix + output + " -c:v h264_qsv -preset veryfast";
            }
            if (app)
                return copied + ",scale=out_color_matrix=bt709:out_range=tv,format=yuv420p" + output + " -c:v libx264 -preset ultrafast";
            return audio + "-f gdigrab -framerate " + settings.Fps + " -offset_x " + screen.Bounds.X + " -offset_y " + screen.Bounds.Y + " -video_size " + screen.Bounds.Width + "x" + screen.Bounds.Height + " -i desktop -map " + (settings.HasSound ? "1:v" : "0:v") + map + " -vf \"" + (scale ? "scale=" + size.Width + ":" + size.Height + "," : "") + "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p\" -c:v libx264 -preset ultrafast";
        }

        void Launch()
        {
            waiting = false;
            if (settings.App.Length > 0)
            {
                handle = Window();
                if (handle == IntPtr.Zero)
                {
                    waiting = true;
                    return;
                }
            }
            size = Target();
            foreach (string file in Segments())
                Delete(file);
            process = new Process();
            process.StartInfo = new ProcessStartInfo(Ffmpeg)
            {
                Arguments = "-hide_banner -loglevel warning -progress pipe:1 -stats_period 0.1 " + Video() + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -b:v " + settings.Bitrate + "M -g " + settings.Fps + " -bsf:v dump_extra" + (settings.HasSound ? " -c:a aac -b:a 192k" : "") + " -f segment -segment_time 1 -segment_format mpegts seg%08d.ts",
                WorkingDirectory = buffer,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            measured = false;
            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data == null || sender != process || measured || !settings.HasSound || !e.Data.StartsWith("frame=") || e.Data.Trim() == "frame=0")
                    return;
                measured = true;
                int found = (int)Math.Max(0, Math.Min(3000, (Stopwatch.GetTimestamp() - Mixer.Origin) * 1000 / Stopwatch.Frequency));
                if (!calibrated && Math.Abs(found - lag) > 100)
                {
                    calibrated = retune = true;
                    Log.Add("Lining up sound: video starts " + found + " ms after the audio clock.");
                }
                lag = found;
            };
            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                    Log.Add("ffmpeg: " + e.Data);
            };
            Log.Add("Starting: " + names[mode]);
            process.Start();
            Job.Add(process);
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();
            process.PriorityClass = ProcessPriorityClass.AboveNormal;
            uptime.Restart();
            progress.Restart();
            recorderTime = TimeSpan.Zero;
            cpu.Restart();
            latest = null;
            if (settings.HasSound)
            {
                Process recording = process;
                Settings current = settings;
                new Thread(() => Mixer.Run(recording, current)) { IsBackground = true }.Start();
            }
        }

        public void Tick()
        {
            if (stopped)
                return;
            if (retune)
            {
                retune = false;
                if (process != null && !process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit();
                }
                Launch();
                return;
            }
            if (process != null && !process.HasExited && cpu.ElapsedMilliseconds > 0)
            {
                TimeSpan recorded = process.TotalProcessorTime, own = Process.GetCurrentProcess().TotalProcessorTime;
                recorderLoad = (int)Math.Round((recorded - recorderTime).TotalMilliseconds * 100 / cpu.ElapsedMilliseconds / Environment.ProcessorCount);
                appLoad = (int)Math.Round((own - appTime).TotalMilliseconds * 100 / cpu.ElapsedMilliseconds / Environment.ProcessorCount);
                recorderTime = recorded;
                appTime = own;
                cpu.Restart();
            }
            if (settings.App.Length == 0 && ticks++ % 2 == 0)
                Games.Detect(settings.Roster);
            if (settings.App == "auto" && ticks++ % 2 == 0)
            {
                string game = Games.Detect(settings.Roster);
                if (game == "" && Window() == IntPtr.Zero)
                    game = Games.Open(settings.Roster);
                if (game != "" && game != settings.Game)
                {
                    Log.Add("Detected game: " + game);
                    settings.Game = game;
                    if (process != null && !process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit();
                    }
                    Launch();
                    return;
                }
            }
            if (waiting)
            {
                if (Window() != IntPtr.Zero)
                    Launch();
                return;
            }
            string[] segments = Segments();
            if (segments.Length > 0 && segments.Last() != latest && uptime.ElapsedMilliseconds > 1000)
            {
                latest = segments.Last();
                progress.Restart();
            }
            if (!worked && latest != null && uptime.ElapsedMilliseconds > 8000 && progress.ElapsedMilliseconds < 3000)
            {
                worked = true;
                Log.Add("Running well with " + names[mode] + ".");
            }
            if (!process.HasExited && progress.ElapsedMilliseconds > 15000)
            {
                Log.Add("No new footage for 15 seconds, restarting the recorder.");
                process.Kill();
                process.WaitForExit();
            }
            if (process.HasExited)
            {
                Log.Add("Recorder stopped with code " + process.ExitCode + ".");
                if (!worked && (settings.App.Length == 0 || Window() == handle))
                    mode++;
                if (mode >= names.Length)
                {
                    mode = 0;
                    stopped = true;
                    failed = true;
                    Log.Add("Every capture method failed. Use Copy log and send it over.");
                    return;
                }
                Launch();
                return;
            }
            foreach (string file in segments.Take(Math.Max(0, segments.Length - settings.Seconds - 15)))
                Delete(file);
        }

        static void Delete(string file)
        {
            try { File.Delete(file); }
            catch (IOException) { }
        }

        static long Bytes(string file)
        {
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return stream.Length;
        }

        public string Save(string game)
        {
            List<string> segments = Segments().ToList();
            if (segments.Count > 0 && Bytes(segments.Last()) < 2000)
                segments.RemoveAt(segments.Count - 1);
            if (segments.Count < 2)
                throw new Exception("Nothing recorded yet.");
            using (var joined = File.Create(Path.Combine(buffer, "joined.ts")))
                foreach (string file in segments.Skip(Math.Max(0, segments.Count - settings.Seconds - 1)))
                    using (var part = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        part.CopyTo(joined);
            Directory.CreateDirectory(settings.Folder);
            string output = Path.Combine(settings.Folder, "Clip " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + ".mp4");
            Run("-i joined.ts -c copy " + (game == "" ? "" : "-metadata comment=\"" + Origin.Marker + game + "\" ") + "\"" + output + "\"", buffer);
            Delete(Path.Combine(buffer, "joined.ts"));
            if (!described)
            {
                described = true;
                try
                {
                    using (Process task = Process.Start(new ProcessStartInfo(Ffmpeg, "-hide_banner -i \"" + output + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
                    {
                        global::Clipper.Log.Add("Clip format: " + System.Text.RegularExpressions.Regex.Match(task.StandardError.ReadToEnd(), @"Video: [^\r\n]*?(yuv|nv|rgb|bgr|gbr)[^\r\n]*").Value.Trim());
                        task.WaitForExit();
                    }
                }
                catch (Exception) { }
            }
            return output;
        }

        public static void Run(string arguments, string directory)
        {
            using (Process task = Process.Start(new ProcessStartInfo(Ffmpeg, "-hide_banner -loglevel error " + arguments) { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
            {
                string errors = task.StandardError.ReadToEnd();
                task.WaitForExit();
                if (task.ExitCode != 0)
                    throw new Exception(errors.Trim());
            }
        }

        IntPtr Window()
        {
            return settings.Only == "" ? IntPtr.Zero : Process.GetProcessesByName(settings.Only).Select(found => found.MainWindowHandle).FirstOrDefault(found => found != IntPtr.Zero && !IsIconic(found));
        }

        static bool described;
        static bool? profiled;

        static bool Profiled()
        {
            if (profiled == null)
                using (Process task = Process.Start(new ProcessStartInfo(Ffmpeg, "-hide_banner -h filter=vpp_amf") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    profiled = task.StandardOutput.ReadToEnd().Contains("color_profile");
                    task.WaitForExit();
                }
            return profiled.Value;
        }

        public static bool CanCaptureApps()
        {
            using (Process task = Process.Start(new ProcessStartInfo(Ffmpeg, "-hide_banner -h filter=gfxcapture") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                string help = task.StandardOutput.ReadToEnd();
                task.WaitForExit();
                return help.Contains("hwnd");
            }
        }

        public void Stop()
        {
            stopped = true;
            failed = false;
            waiting = false;
            if (process != null && !process.HasExited)
            {
                process.Kill();
                process.WaitForExit();
            }
        }
    }

    class HotkeyWindow : NativeWindow
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        public Action Pressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public bool Register(Keys key)
        {
            UnregisterHotKey(Handle, 1);
            return RegisterHotKey(Handle, 1, 0x4000 | ((key & Keys.Alt) != 0 ? 1 : 0) | ((key & Keys.Control) != 0 ? 2 : 0) | ((key & Keys.Shift) != 0 ? 4 : 0), (int)(key & Keys.KeyCode));
        }

        public void Release()
        {
            UnregisterHotKey(Handle, 1);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x312)
                Pressed();
            base.WndProc(ref message);
        }
    }

    class App : ApplicationContext
    {
        NotifyIcon tray = new NotifyIcon { Visible = true, Text = "Clipper - running in the background" };
        HotkeyWindow hotkey = new HotkeyWindow();
        Recorder recorder = new Recorder();
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        Settings settings = Settings.Load();
        MainForm window;
        bool saving;

        public App(EventWaitHandle wake, bool hidden)
        {
            if (settings.CloudToken == "")
            {
                settings.CloudToken = Guid.NewGuid().ToString("N");
                settings.Save();
            }
            window = new MainForm(settings) { Toggle = Toggle, Apply = Apply, Quit = Quit, Upgrade = Upgrade, Save = Clip, Capturing = active =>
            {
                if (active)
                    hotkey.Release();
                else
                    hotkey.Register(settings.Hotkey);
            } };
            IntPtr handle = window.Handle;
            window.Icon = tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.ContextMenu = new ContextMenu(new[]
            {
                new MenuItem("Open Clipper", (s, e) => Reveal(0)),
                new MenuItem("Save clip", (s, e) => Clip()),
                new MenuItem("Settings", (s, e) => Reveal(1)),
                new MenuItem("Exit", (s, e) => Quit())
            });
            tray.DoubleClick += (s, e) => Reveal(0);
            ThreadPool.RegisterWaitForSingleObject(wake, (state, timeout) => window.BeginInvoke((Action)(() => Reveal(0))), null, -1, false);
            ThreadPool.QueueUserWorkItem(state =>
            {
                Trash.Empty(Path.Combine(settings.Folder, ".trash"));
                Trash.Tidy();
            });
            hotkey.Pressed = Clip;
            timer.Tick += (s, e) => Refresh();
            Apply();
            timer.Start();
            if (!hidden)
                Reveal(0);
            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    if (Program.Newer())
                        window.BeginInvoke((Action)Upgrade);
                }
                catch (Exception error) { Log.Add("Update check failed: " + error.Message); }
            });
        }

        void Reveal(int page)
        {
            window.Show();
            window.WindowState = FormWindowState.Normal;
            window.Open(page);
            window.Activate();
        }

        void Refresh()
        {
            try { recorder.Tick(); }
            catch (Exception error) { Log.Add("Recorder error: " + error.Message); }
            window.ShowStatus(recorder.Status, recorder.Detail, recorder.Active, recorder.Ready);
        }

        void Notify(string message)
        {
            Log.Add(message);
            Toast.Pop(message);
        }

        void Toggle()
        {
            if (recorder.Active)
                recorder.Stop();
            else
                Record();
            Refresh();
        }

        void Record()
        {
            try { recorder.Start(settings); }
            catch (Exception error) { Notify("Recording could not start: " + error.Message); }
        }

        void Apply()
        {
            if (settings.App.Length > 0 && !Recorder.CanCaptureApps())
            {
                recorder.Stop();
                if (MessageBox.Show("Recording a single app needs a newer video engine. Download it now? (about 200 MB)", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes || !Program.Download("https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip") || !Recorder.CanCaptureApps())
                {
                    settings.App = "";
                    settings.Save();
                    Notify("Recording the whole screen instead.");
                }
            }
            try
            {
                using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (settings.Startup)
                        run.SetValue("Clipper", "\"" + Application.ExecutablePath + "\" --tray");
                    else
                        run.DeleteValue("Clipper", false);
                }
            }
            catch (Exception error) { Log.Add("Could not set startup: " + error.Message); }
            Record();
            if (hotkey.Register(settings.Hotkey))
                Log.Add("Press " + Settings.Describe(settings.Hotkey) + " to save the last " + settings.Seconds + " seconds.");
            else
                Notify(Settings.Describe(settings.Hotkey) + " is in use by another program. Pick another key in Settings.");
        }

        void Clip()
        {
            if (saving)
                return;
            saving = true;
            string game = settings.App.Length > 0 ? settings.Only : Stats.Foreground();
            int length = (int)Math.Round(recorder.Ready * settings.Seconds);
            bool audible = settings.Sound && (Mixer.Isolated || !settings.Audio);
            if (audible)
                Chiptune.Play(true);
            if (recorder.Ready > 0)
                Toast.Pop("Clip saved");
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message, saved = null;
                try
                {
                    saved = recorder.Save(Origin.Label(settings.App == "auto" ? settings.Game : settings.App.Length > 0 ? settings.Only : Games.Recent(settings.Seconds)));
                    Log.Add("Saved " + Path.GetFileName(saved));
                    message = null;
                    Stats.Record(length, game, settings.Count);
                }
                catch (Exception error)
                {
                    message = "Clip failed: " + error.Message;
                    if (audible)
                        Chiptune.Play(false);
                }
                window.BeginInvoke((Action)(() =>
                {
                    saving = false;
                    if (message != null)
                        Notify(message);
                    else
                        Toast.Offer("Clip saved - click to watch", () =>
                        {
                            Reveal(0);
                            window.Watch(saved);
                        });
                    if (window.Visible)
                        window.LoadClips();
                }));
            });
        }

        void Upgrade()
        {
            try
            {
                using (var client = new WebClient())
                {
                    if (!Program.Newer())
                    {
                        MessageBox.Show("You have version " + Program.Version + ", the newest one GitHub is offering.", "Clipper");
                        return;
                    }
                    if (MessageBox.Show("A new version is ready. Update and restart now? Unsaved footage will be cleared.", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes)
                        return;
                    client.DownloadFile(Program.Source + "Clipper.exe?t=" + DateTime.Now.Ticks, Application.ExecutablePath + ".new");
                }
                File.Delete(Application.ExecutablePath + ".old");
                File.Move(Application.ExecutablePath, Application.ExecutablePath + ".old");
                File.Move(Application.ExecutablePath + ".new", Application.ExecutablePath);
                Program.Restart = true;
                Quit();
            }
            catch (Exception error) { MessageBox.Show("Update failed: " + error.Message, "Clipper"); }
        }

        void Quit()
        {
            timer.Stop();
            recorder.Stop();
            tray.Visible = false;
            Trash.Empty(Path.Combine(settings.Folder, ".trash"));
            Log.Flush();
            ExitThread();
        }
    }

    static class Program
    {
        public const int Version = 49;
        public const string Source = "https://raw.githubusercontent.com/chromasprite/clipper/main/";
        public static bool Restart;

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        static bool Install()
        {
            return File.Exists(Recorder.Ffmpeg) || Download("https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip");
        }

        public static bool Newer()
        {
            using (var client = new WebClient())
                return int.Parse(client.DownloadString(Source + "version.txt?t=" + DateTime.Now.Ticks).Trim()) > Version;
        }

        public static bool Download(string url)
        {
            string zip = Path.Combine(Settings.Root, "ffmpeg.zip");
            Exception failure = null;
            Directory.CreateDirectory(Settings.Root);
            using (var window = new Form { Text = "Clipper", Width = 360, Height = 120, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false })
            using (var client = new WebClient())
            {
                var bar = new ProgressBar { Dock = DockStyle.Top, Height = 24 };
                window.Controls.Add(bar);
                window.Controls.Add(new Label { Text = "Downloading the video engine...", Dock = DockStyle.Top });
                client.DownloadProgressChanged += (s, e) => bar.Value = e.ProgressPercentage;
                client.DownloadFileCompleted += (s, e) =>
                {
                    failure = e.Cancelled ? new Exception("Download cancelled.") : e.Error;
                    window.Close();
                };
                window.Shown += (s, e) => client.DownloadFileAsync(new Uri(url), zip);
                window.FormClosing += (s, e) => { if (client.IsBusy) client.CancelAsync(); };
                window.ShowDialog();
                if (client.IsBusy)
                    return false;
            }
            try
            {
                if (failure != null)
                    throw failure;
                using (ZipArchive archive = ZipFile.OpenRead(zip))
                    archive.Entries.First(entry => entry.Name == "ffmpeg.exe").ExtractToFile(Recorder.Ffmpeg, true);
                File.Delete(zip);
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show("Could not install FFmpeg: " + error.Message, "Clipper");
                return false;
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "ClipperShow"))
            using (new Mutex(true, "ClipperSingleInstance", out first))
            {
                if (!first)
                {
                    wake.Set();
                    return;
                }
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                if (Install())
                    Application.Run(new App(wake, args.Contains("--tray")));
            }
            if (Restart)
                Process.Start(Application.ExecutablePath);
        }
    }
}
