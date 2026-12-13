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
        public Keys Hotkey = Keys.F4;
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clips");

        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipper");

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
        public static int Version;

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
                try
                {
                    Directory.CreateDirectory(Settings.Root);
                    File.WriteAllLines(Path.Combine(Settings.Root, "log.txt"), lines.ToArray());
                }
                catch (IOException) { }
            }
        }

        public static string Text()
        {
            lock (lines)
                return string.Join(Environment.NewLine, lines.ToArray());
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort BlockAlign, Bits, Size;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore(int access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int mode, int flags, long duration, long period, ref WaveFormat format, IntPtr session);
        void GetBufferSize(out int frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out int frames);
        void IsFormatSupported(int mode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICaptureClient
    {
        void GetBuffer(out IntPtr data, out int frames, out int flags, out long position, out long time);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    class Loopback
    {
        static IDevice Default()
        {
            IDevice device;
            ((IDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 0, out device);
            return device;
        }

        static string Id(IDevice device)
        {
            string id;
            device.GetId(out id);
            return id;
        }

        public static void Run(Process target)
        {
            Stopwatch clock = Stopwatch.StartNew();
            long written = 0;
            byte[] silence = new byte[19200];
            Stream output = target.StandardInput.BaseStream;
            try
            {
                while (!target.HasExited)
                {
                    try
                    {
                        IDevice device = Default();
                        string id = Id(device);
                        Guid guid = typeof(IAudioClient).GUID;
                        object service;
                        device.Activate(ref guid, 23, IntPtr.Zero, out service);
                        IAudioClient client = (IAudioClient)service;
                        WaveFormat format = new WaveFormat { Tag = 1, Channels = 2, Rate = 48000, BytesPerSecond = 192000, BlockAlign = 4, Bits = 16 };
                        client.Initialize(0, unchecked((int)0x88020000), 10000000, 0, ref format, IntPtr.Zero);
                        guid = typeof(ICaptureClient).GUID;
                        client.GetService(ref guid, out service);
                        ICaptureClient capture = (ICaptureClient)service;
                        client.Start();
                        Stopwatch check = Stopwatch.StartNew();
                        while (!target.HasExited)
                        {
                            int size;
                            capture.GetNextPacketSize(out size);
                            while (size > 0)
                            {
                                IntPtr data;
                                int frames, flags;
                                long position, time;
                                capture.GetBuffer(out data, out frames, out flags, out position, out time);
                                byte[] buffer = new byte[frames * 4];
                                if ((flags & 2) == 0)
                                    Marshal.Copy(data, buffer, 0, buffer.Length);
                                capture.ReleaseBuffer(frames);
                                output.Write(buffer, 0, buffer.Length);
                                written += frames;
                                capture.GetNextPacketSize(out size);
                            }
                            while (clock.ElapsedMilliseconds * 48 - written > 2400)
                            {
                                output.Write(silence, 0, 5760);
                                written += 1440;
                            }
                            output.Flush();
                            if (check.ElapsedMilliseconds > 2000)
                            {
                                if (Id(Default()) != id)
                                    break;
                                check.Restart();
                            }
                            Thread.Sleep(10);
                        }
                        client.Stop();
                    }
                    catch (Exception error)
                    {
                        if (error is IOException || error is ObjectDisposedException)
                            throw;
                        Log.Add("Desktop sound unavailable: " + error.Message);
                        while (clock.ElapsedMilliseconds * 48 > written)
                        {
                            output.Write(silence, 0, silence.Length);
                            written += 4800;
                        }
                        output.Flush();
                        Thread.Sleep(100);
                    }
                }
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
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

        Settings settings;
        Process process;
        Stopwatch uptime = new Stopwatch();
        Stopwatch progress = new Stopwatch();
        string latest;
        int mode;
        bool stopped = true;
        bool worked;
        bool failed;

        public bool Active { get { return !stopped; } }

        public float Ready
        {
            get { return stopped ? 0 : Math.Min(1f, Math.Max(0, Segments().Length - 1) / (float)settings.Seconds); }
        }

        public string Status
        {
            get { return failed ? "Recording failed" : stopped ? "Paused" : latest != null && progress.ElapsedMilliseconds < 4000 ? "Recording" : "Starting..."; }
        }

        public string Detail
        {
            get { return stopped ? "" : names[mode] + "  |  " + Math.Min(Math.Max(0, Segments().Length - 1), settings.Seconds) + " of " + settings.Seconds + " seconds ready"; }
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
            stopped = false;
            failed = false;
            Launch();
        }

        string Video()
        {
            Screen screen = settings.Screen > 0 && settings.Screen < Screen.AllScreens.Length ? Screen.AllScreens[settings.Screen] : Screen.PrimaryScreen;
            bool scale = settings.Height > 0 && settings.Height < screen.Bounds.Height;
            int width = scale ? screen.Bounds.Width * settings.Height / screen.Bounds.Height / 2 * 2 : screen.Bounds.Width;
            int height = scale ? settings.Height : screen.Bounds.Height;
            string audio = settings.Audio ? "-itsoffset " + (settings.AudioDelay / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " -f s16le -ar 48000 -ac 2 -i pipe:0 " : "";
            string map = settings.Audio ? " -map 0:a" : "";
            string amd = " -c:v h264_amf -usage transcoding -quality speed -rc cbr";
            string nvidia = " -c:v h264_nvenc -preset p4 -rc cbr";
            string grab = "-filter_complex \"ddagrab=output_idx=" + settings.Screen + ":framerate=" + settings.Fps;
            string direct = audio + grab + (scale ? ",scale_d3d11=width=" + width + ":height=" + height + ":format=nv12" : "") + "[v]\" -map \"[v]\"" + map;
            string copied = audio + grab + ",hwdownload,format=bgra" + (scale ? ",scale=" + width + ":" + height : "");
            string output = "[v]\" -map \"[v]\"" + map;
            switch (mode)
            {
                case 0: return audio + grab + ",vpp_amf=w=" + width + ":h=" + height + ":format=nv12" + output + amd;
                case 1: return direct + amd;
                case 2: return direct + nvidia;
                case 3: return copied + output + amd;
                case 4: return copied + ",format=nv12" + output + amd;
                case 5: return copied + output + nvidia;
                case 6: return copied + ",format=nv12" + output + " -c:v h264_qsv -preset veryfast";
            }
            return audio + "-f gdigrab -framerate " + settings.Fps + " -offset_x " + screen.Bounds.X + " -offset_y " + screen.Bounds.Y + " -video_size " + screen.Bounds.Width + "x" + screen.Bounds.Height + " -i desktop -map " + (settings.Audio ? "1:v" : "0:v") + map + (scale ? " -vf scale=" + width + ":" + height : "") + " -c:v libx264 -preset ultrafast -pix_fmt yuv420p";
        }

        void Launch()
        {
            string[] segments = Segments();
            process = new Process();
            process.StartInfo = new ProcessStartInfo(Ffmpeg)
            {
                Arguments = "-hide_banner -loglevel warning " + Video() + " -b:v " + settings.Bitrate + "M -g " + settings.Fps + " -bsf:v dump_extra" + (settings.Audio ? " -c:a aac -b:a 160k" : "") + " -f segment -segment_time 1 -segment_format mpegts -reset_timestamps 1 -segment_start_number " + (segments.Length == 0 ? 0 : int.Parse(Path.GetFileNameWithoutExtension(segments.Last()).Substring(3)) + 1) + " seg%08d.ts",
                WorkingDirectory = buffer,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true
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
            process.PriorityClass = ProcessPriorityClass.AboveNormal;
            uptime.Restart();
            progress.Restart();
            latest = null;
            if (settings.Audio)
            {
                Process target = process;
                new Thread(() => Loopback.Run(target)) { IsBackground = true }.Start();
            }
        }

        public void Tick()
        {
            if (stopped)
                return;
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
                if (!worked)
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

        static long Size(string file)
        {
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return stream.Length;
        }

        public string Save()
        {
            List<string> segments = Segments().ToList();
            if (segments.Count > 0 && Size(segments.Last()) < 2000)
                segments.RemoveAt(segments.Count - 1);
            if (segments.Count < 2)
                throw new Exception("Nothing recorded yet.");
            File.WriteAllLines(Path.Combine(buffer, "list.txt"), segments.Skip(Math.Max(0, segments.Count - settings.Seconds - 1)).Select(file => "file '" + Path.GetFileName(file) + "'").ToArray());
            Directory.CreateDirectory(settings.Folder);
            string output = Path.Combine(settings.Folder, "Clip " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + ".mp4");
            Run("-f concat -safe 0 -i list.txt -c copy \"" + output + "\"", buffer);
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

        public void Stop()
        {
            stopped = true;
            failed = false;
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
            hotkey.Pressed = Clip;
            timer.Tick += (s, e) => Refresh();
            Apply();
            timer.Start();
            if (!hidden)
                Reveal(0);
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
            if (settings.Sound)
                Chiptune.Play(true);
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message;
                try
                {
                    message = "Saved " + Path.GetFileName(recorder.Save());
                }
                catch (Exception error)
                {
                    message = "Clip failed: " + error.Message;
                    if (settings.Sound)
                        Chiptune.Play(false);
                }
                window.BeginInvoke((Action)(() =>
                {
                    saving = false;
                    Notify(message);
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
                    if (int.Parse(client.DownloadString(Program.Source + "version.txt?t=" + DateTime.Now.Ticks).Trim()) <= Program.Version)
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
            ExitThread();
        }
    }

    static class Program
    {
        public const int Version = 7;
        public const string Source = "https://raw.githubusercontent.com/chromasprite/clipper/main/";
        public static bool Restart;

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        static bool Install()
        {
            if (File.Exists(Recorder.Ffmpeg))
                return true;
            string zip = Path.Combine(Settings.Root, "ffmpeg.zip");
            Exception failure = null;
            Directory.CreateDirectory(Settings.Root);
            using (var window = new Form { Text = "Clipper", Width = 360, Height = 120, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false })
            using (var client = new WebClient())
            {
                var bar = new ProgressBar { Dock = DockStyle.Top, Height = 24 };
                window.Controls.Add(bar);
                window.Controls.Add(new Label { Text = "First-time setup: downloading the video engine...", Dock = DockStyle.Top });
                client.DownloadProgressChanged += (s, e) => bar.Value = e.ProgressPercentage;
                client.DownloadFileCompleted += (s, e) =>
                {
                    failure = e.Cancelled ? new Exception("Download cancelled.") : e.Error;
                    window.Close();
                };
                window.Shown += (s, e) => client.DownloadFileAsync(new Uri("https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip"), zip);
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
