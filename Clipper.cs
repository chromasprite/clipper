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
        public Keys Hotkey = Keys.F4;
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clips");

        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipper");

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
        static string[] names = { "AMD graphics capture", "AMD encoder with CPU copy", "CPU fallback" };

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
            string encoder = " -c:v h264_amf -usage transcoding -quality speed -rc cbr";
            string grab = "-filter_complex \"ddagrab=output_idx=" + settings.Screen + ":framerate=" + settings.Fps;
            if (mode == 0)
                return audio + grab + (scale ? ",scale_d3d11=width=" + width + ":height=" + height + ":format=nv12" : "") + "[v]\" -map \"[v]\"" + map + encoder;
            if (mode == 1)
                return audio + grab + ",hwdownload,format=bgra" + (scale ? ",scale=" + width + ":" + height : "") + ",format=nv12[v]\" -map \"[v]\"" + map + encoder;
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
            worked |= latest != null && uptime.ElapsedMilliseconds > 8000 && progress.ElapsedMilliseconds < 3000;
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
            Run("-f concat -safe 0 -i list.txt -c copy -movflags +faststart \"" + output + "\"", buffer);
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

    public class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static Color Back = Color.FromArgb(22, 22, 28);
        static Color Surface = Color.FromArgb(36, 36, 46);
        static Color Accent = Color.FromArgb(226, 62, 72);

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

        public Action Clip = delegate { };
        public Action Toggle = delegate { };
        public Action Apply = delegate { };
        public Action Quit = delegate { };
        public Action Upgrade = delegate { };

        Settings settings;
        Label status = new Label { AutoSize = true };
        Label detail = new Label { AutoSize = true, ForeColor = Color.Silver };
        Button toggle;
        TextBox log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        ListView library = new ListView { Dock = DockStyle.Fill, View = View.LargeIcon, LabelWrap = true, MultiSelect = false, BorderStyle = BorderStyle.None, HideSelection = false };
        ImageList images = new ImageList { ImageSize = new Size(192, 108), ColorDepth = ColorDepth.Depth32Bit };
        List<Panel> pages = new List<Panel>();
        List<Button> tabs = new List<Button>();
        int version = -1;
        int generation;

        static Button MakeButton(string text, EventHandler click)
        {
            Button button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = Color.White, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 8) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += click;
            return button;
        }

        static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 8) };
            row.Controls.AddRange(controls);
            return row;
        }

        public MainForm(Settings current)
        {
            settings = current;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Clipper";
            Font = new Font("Segoe UI", 10);
            BackColor = Back;
            ForeColor = Color.White;
            ClientSize = new Size(960, 600);
            MinimumSize = new Size(760, 560);
            StartPosition = FormStartPosition.CenterScreen;

            Panel content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
            FlowLayoutPanel sidebar = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 160, FlowDirection = FlowDirection.TopDown, BackColor = Surface, Padding = new Padding(10) };
            foreach (var entry in new[] { Tuple.Create("Home", Home()), Tuple.Create("Library", Library()), Tuple.Create("Settings", Options()) })
            {
                int index = pages.Count;
                pages.Add(entry.Item2);
                content.Controls.Add(entry.Item2);
                tabs.Add(MakeButton(entry.Item1, (s, e) => Open(index)));
                sidebar.Controls.Add(tabs[index]);
            }
            sidebar.Controls.Add(MakeButton("Quit", (s, e) => Quit()));
            foreach (Button button in sidebar.Controls)
            {
                button.AutoSize = false;
                button.Size = new Size(140, 40);
            }
            Controls.Add(content);
            Controls.Add(sidebar);
            Open(0);
            ResumeLayout();
        }

        public void Open(int index)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == index;
                tabs[i].BackColor = i == index ? Accent : Surface;
            }
            if (index == 1)
                LoadClips();
        }

        Panel Home()
        {
            Panel page = new Panel { Dock = DockStyle.Fill };
            status.Font = new Font("Segoe UI", 22, FontStyle.Bold);
            toggle = MakeButton("Pause recording", (s, e) => Toggle());
            Button clip = MakeButton("Save clip", (s, e) => Clip());
            clip.BackColor = Accent;
            log.BackColor = Surface;
            log.ForeColor = Color.Gainsboro;
            log.Font = new Font("Consolas", 9);
            page.Controls.Add(log);
            page.Controls.Add(Row(clip, toggle, MakeButton("Copy log", (s, e) =>
            {
                if (Log.Text().Length > 0)
                    Clipboard.SetText(Log.Text());
            }), MakeButton("Check for updates", (s, e) => Upgrade())));
            page.Controls.Add(Row(detail));
            page.Controls.Add(Row(status));
            return page;
        }

        public void ShowStatus(string state, string info, bool active)
        {
            status.Text = state;
            status.ForeColor = state == "Recording" ? Color.FromArgb(90, 210, 120) : state == "Recording failed" ? Accent : Color.Gold;
            detail.Text = info;
            toggle.Text = active ? "Pause recording" : "Start recording";
            if (version != Log.Version)
            {
                version = Log.Version;
                log.Text = Log.Text();
                log.SelectionStart = log.TextLength;
                log.ScrollToCaret();
            }
        }

        Panel Library()
        {
            Panel page = new Panel { Dock = DockStyle.Fill };
            library.BackColor = Surface;
            library.ForeColor = Color.White;
            library.LargeImageList = images;
            library.ItemActivate += (s, e) => Selected(path => Process.Start(path));
            page.Controls.Add(library);
            page.Controls.Add(Row(
                MakeButton("Play", (s, e) => Selected(path => Process.Start(path))),
                MakeButton("Rename", (s, e) => Selected(Rename)),
                MakeButton("Delete", (s, e) => Selected(Recycle)),
                MakeButton("Show in folder", (s, e) => Selected(path => Process.Start("explorer.exe", "/select,\"" + path + "\""))),
                MakeButton("Open folder", (s, e) =>
                {
                    Directory.CreateDirectory(settings.Folder);
                    Process.Start(settings.Folder);
                }),
                MakeButton("Refresh", (s, e) => LoadClips())));
            return page;
        }

        void Selected(Action<string> action)
        {
            if (library.SelectedItems.Count == 0)
                return;
            try { action((string)library.SelectedItems[0].Tag); }
            catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
        }

        void Rename(string path)
        {
            using (var dialog = new Form { Text = "Rename clip", ClientSize = new Size(360, 90), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false })
            {
                var name = new TextBox { Text = Path.GetFileNameWithoutExtension(path), Bounds = new Rectangle(12, 12, 336, 26) };
                var accept = new Button { Text = "Rename", DialogResult = DialogResult.OK, Bounds = new Rectangle(248, 50, 100, 30) };
                dialog.Controls.Add(name);
                dialog.Controls.Add(accept);
                dialog.AcceptButton = accept;
                if (dialog.ShowDialog(this) != DialogResult.OK || name.Text.Trim().Length == 0)
                    return;
                if (name.Text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new Exception("That name has characters Windows does not allow.");
                File.Move(path, Path.Combine(Path.GetDirectoryName(path), name.Text.Trim() + ".mp4"));
            }
            LoadClips();
        }

        void Recycle(string path)
        {
            if (MessageBox.Show("Move " + Path.GetFileName(path) + " to the Recycle Bin?", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            FileOperation operation = new FileOperation { Window = Handle, Function = 3, From = path + "\0\0", Flags = 0x50 };
            SHFileOperation(ref operation);
            LoadClips();
        }

        public void LoadClips()
        {
            int current = ++generation;
            library.Items.Clear();
            images.Images.Clear();
            Bitmap blank = new Bitmap(192, 108);
            using (Graphics graphics = Graphics.FromImage(blank))
                graphics.Clear(Color.Black);
            images.Images.Add(blank);
            if (!Directory.Exists(settings.Folder))
                return;
            FileInfo[] files = new DirectoryInfo(settings.Folder).GetFiles("*.mp4").OrderByDescending(file => file.LastWriteTime).ToArray();
            foreach (FileInfo file in files)
                library.Items.Add(new ListViewItem(Path.GetFileNameWithoutExtension(file.Name) + " (" + (file.Length / 1048576.0).ToString("0.0") + " MB)", 0) { Tag = file.FullName });
            ThreadPool.QueueUserWorkItem(state =>
            {
                string cache = Path.Combine(Settings.Root, "thumbs");
                Directory.CreateDirectory(cache);
                for (int i = 0; i < files.Length && current == generation; i++)
                {
                    string thumb = Path.Combine(cache, Path.GetFileNameWithoutExtension(files[i].Name) + "-" + files[i].LastWriteTime.Ticks + ".jpg");
                    try
                    {
                        if (!File.Exists(thumb))
                            Recorder.Run("-ss 0.5 -i \"" + files[i].FullName + "\" -frames:v 1 -vf scale=192:108:force_original_aspect_ratio=decrease,pad=192:108:-1:-1 \"" + thumb + "\"", cache);
                        Bitmap image;
                        using (var source = Image.FromFile(thumb))
                            image = new Bitmap(source);
                        int index = i;
                        BeginInvoke((Action)(() =>
                        {
                            if (current != generation)
                                return;
                            images.Images.Add(image);
                            library.Items[index].ImageIndex = images.Images.Count - 1;
                        }));
                    }
                    catch (Exception error) { Log.Add("Thumbnail failed: " + error.Message); }
                }
            });
        }

        T Add<T>(TableLayoutPanel table, string label, T control) where T : Control
        {
            control.Width = 280;
            control.Margin = new Padding(3, 4, 3, 4);
            if (control is ComboBox || control is NumericUpDown || control is TextBox)
            {
                control.BackColor = Surface;
                control.ForeColor = Color.White;
            }
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            table.Controls.Add(control);
            return control;
        }

        static ComboBox Choice(object[] items, int selected)
        {
            ComboBox box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            box.Items.AddRange(items);
            box.SelectedIndex = Math.Max(0, Math.Min(selected, items.Length - 1));
            return box;
        }

        static NumericUpDown Number(int value, int minimum, int maximum)
        {
            return new NumericUpDown { Minimum = minimum, Maximum = maximum, Value = Math.Max(minimum, Math.Min(value, maximum)) };
        }

        Panel Options()
        {
            Panel page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            TableLayoutPanel table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
            int[] heights = { 720, 1080, 1440, 0 };
            Keys[] keys = { Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.Insert, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Pause, Keys.Scroll };

            var seconds = Add(table, "Clip length (seconds)", Number(settings.Seconds, 5, 600));
            var height = Add(table, "Resolution", Choice(new object[] { "720p", "1080p", "1440p", "Native" }, Array.IndexOf(heights, settings.Height)));
            var fps = Add(table, "Frame rate", Choice(new object[] { 30, 60, 120 }, Array.IndexOf(new[] { 30, 60, 120 }, settings.Fps)));
            var bitrate = Add(table, "Video bitrate (Mbps)", Number(settings.Bitrate, 2, 100));
            var screen = Add(table, "Monitor (0 = main)", Choice(Enumerable.Range(0, Screen.AllScreens.Length).Cast<object>().ToArray(), settings.Screen));
            var key = Add(table, "Clip hotkey", Choice(keys.Cast<object>().ToArray(), Array.IndexOf(keys, settings.Hotkey)));
            var audio = Add(table, "Record desktop sound", new CheckBox { Checked = settings.Audio });
            var delay = Add(table, "Audio delay (ms)", Number(settings.AudioDelay, -2000, 2000));
            var sound = Add(table, "Beep when saved", new CheckBox { Checked = settings.Sound });
            var startup = Add(table, "Start with Windows", new CheckBox());
            var folder = Add(table, "Save clips to", new TextBox { Text = settings.Folder });

            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey))
                startup.Checked = run != null && run.GetValue("Clipper") != null;

            Button browse = MakeButton("Browse...", (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog { SelectedPath = folder.Text })
                    if (dialog.ShowDialog() == DialogResult.OK)
                        folder.Text = dialog.SelectedPath;
            });

            Button save = MakeButton("Apply settings", (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(folder.Text);
                    settings.Seconds = (int)seconds.Value;
                    settings.Height = heights[height.SelectedIndex];
                    settings.Fps = (int)fps.SelectedItem;
                    settings.Bitrate = (int)bitrate.Value;
                    settings.Screen = screen.SelectedIndex;
                    settings.Hotkey = (Keys)key.SelectedItem;
                    settings.Audio = audio.Checked;
                    settings.AudioDelay = (int)delay.Value;
                    settings.Sound = sound.Checked;
                    settings.Folder = folder.Text;
                    settings.Save();
                    using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (startup.Checked)
                            run.SetValue("Clipper", "\"" + Application.ExecutablePath + "\" --tray");
                        else
                            run.DeleteValue("Clipper", false);
                    }
                    Apply();
                    Open(0);
                }
                catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
            });
            save.BackColor = Accent;

            page.Controls.Add(table);
            table.Controls.Add(new Label());
            table.Controls.Add(Row(browse, save));
            return page;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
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
            return RegisterHotKey(Handle, 1, 0x4000, (int)key);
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
        NotifyIcon tray = new NotifyIcon { Visible = true, Text = "Clipper" };
        HotkeyWindow hotkey = new HotkeyWindow();
        Recorder recorder = new Recorder();
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        Settings settings = Settings.Load();
        MainForm window;
        bool saving;

        public App(EventWaitHandle wake, bool hidden)
        {
            window = new MainForm(settings) { Clip = Clip, Toggle = Toggle, Apply = Apply, Quit = Quit, Upgrade = Upgrade };
            IntPtr handle = window.Handle;
            window.Icon = tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.ContextMenu = new ContextMenu(new[]
            {
                new MenuItem("Open Clipper", (s, e) => Reveal(0)),
                new MenuItem("Save clip", (s, e) => Clip()),
                new MenuItem("Clip library", (s, e) => Reveal(1)),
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
            window.ShowStatus(recorder.Status, recorder.Detail, recorder.Active);
        }

        void Notify(string message)
        {
            Log.Add(message);
            tray.ShowBalloonTip(3000, "Clipper", message, ToolTipIcon.Info);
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
            Record();
            if (hotkey.Register(settings.Hotkey))
                Log.Add("Press " + settings.Hotkey + " to save the last " + settings.Seconds + " seconds.");
            else
                Notify(settings.Hotkey + " is in use by another program. Pick another key in Settings.");
        }

        void Clip()
        {
            if (saving)
                return;
            saving = true;
            ThreadPool.QueueUserWorkItem(state =>
            {
                string message;
                try
                {
                    message = "Saved " + Path.GetFileName(recorder.Save());
                    if (settings.Sound)
                        System.Media.SystemSounds.Asterisk.Play();
                }
                catch (Exception error)
                {
                    message = "Clip failed: " + error.Message;
                }
                window.BeginInvoke((Action)(() =>
                {
                    Notify(message);
                    window.LoadClips();
                    saving = false;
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
                        MessageBox.Show("You have the latest version.", "Clipper");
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
        public const int Version = 1;
        public const string Source = "https://raw.githubusercontent.com/chromasprite/clipper/main/";
        public static bool Restart;

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        static bool Install()
        {
            if (File.Exists(Recorder.Ffmpeg))
                return true;
            if (MessageBox.Show("Clipper needs FFmpeg to record. Download it now? (about 100 MB, one time only)", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return false;
            string zip = Path.Combine(Settings.Root, "ffmpeg.zip");
            Exception failure = null;
            Directory.CreateDirectory(Settings.Root);
            using (var window = new Form { Text = "Clipper", Width = 360, Height = 120, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false })
            using (var client = new WebClient())
            {
                var bar = new ProgressBar { Dock = DockStyle.Top, Height = 24 };
                window.Controls.Add(bar);
                window.Controls.Add(new Label { Text = "Downloading FFmpeg...", Dock = DockStyle.Top });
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
