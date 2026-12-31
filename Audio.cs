using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Clipper
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort BlockAlign, Bits, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Variant
    {
        public ushort Type, First, Second, Third;
        public IntPtr Value, Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Set;
        public int Id;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IDeviceCollection devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out int count);
        void GetAt(int index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out Variant value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionManager
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        void GetSessionEnumerator(out ISessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out ISession session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        void GetState();
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        [PreserveSig]
        int GetProcessId(out int id);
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

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateOperation
    {
        void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object activated);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateHandler
    {
        void ActivateCompleted(IActivateOperation operation);
    }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    class ActivateHandler : IActivateHandler, IAgileObject
    {
        public ManualResetEvent Done = new ManualResetEvent(false);

        public void ActivateCompleted(IActivateOperation operation)
        {
            Done.Set();
        }
    }

    class Source : IDisposable
    {
        IAudioClient client;
        ICaptureClient capture;
        AutoResetEvent signal = new AutoResetEvent(false);
        List<short> pending = new List<short>();
        Func<int> volume;
        Func<bool> leveled;
        Func<int> cleaned;
        Denoiser[] filters = { new Denoiser(), new Denoiser() };
        float envelope, boost = 1;

        [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void ActivateAudioInterfaceAsync(string path, ref Guid id, ref Variant parameters, IActivateHandler handler, out IActivateOperation operation);

        Source(IAudioClient client, int flags, Func<int> volume, Func<bool> leveled, Func<int> cleaned)
        {
            this.client = client;
            this.volume = volume;
            this.leveled = leveled;
            this.cleaned = cleaned;
            WaveFormat format = new WaveFormat { Tag = 1, Channels = 2, Rate = 48000, BytesPerSecond = 192000, BlockAlign = 4, Bits = 16 };
            client.Initialize(0, unchecked((int)0x88000000) | flags, 10000000, 0, ref format, IntPtr.Zero);
            if ((flags & 0x40000) != 0)
                client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
            Guid guid = typeof(ICaptureClient).GUID;
            object service;
            client.GetService(ref guid, out service);
            capture = (ICaptureClient)service;
            client.Start();
        }

        public static Source Device(IDevice device, bool loopback, Func<int> volume, Func<bool> leveled, Func<int> cleaned = null)
        {
            Guid guid = typeof(IAudioClient).GUID;
            object client;
            device.Activate(ref guid, 23, IntPtr.Zero, out client);
            return new Source((IAudioClient)client, loopback ? 0x20000 : 0, volume, leveled, cleaned);
        }

        public static Source Process(int id, bool exclude, Func<int> volume)
        {
            IntPtr data = Marshal.AllocHGlobal(12);
            try
            {
                Marshal.Copy(new[] { 1, id, exclude ? 1 : 0 }, 0, data, 3);
                Variant parameters = new Variant { Type = 65, Value = (IntPtr)12, Data = data };
                Guid guid = typeof(IAudioClient).GUID;
                ActivateHandler handler = new ActivateHandler();
                IActivateOperation operation;
                ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref guid, ref parameters, handler, out operation);
                if (!handler.Done.WaitOne(3000))
                    throw new Exception("Windows did not answer.");
                int result;
                object client;
                operation.GetActivateResult(out result, out client);
                Marshal.ThrowExceptionForHR(result);
                return new Source((IAudioClient)client, 0x60000, volume, null, null);
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
        }

        public void Read(long late)
        {
            bool empty = pending.Count == 0;
            int size;
            capture.GetNextPacketSize(out size);
            while (size > 0)
            {
                IntPtr data;
                int frames, flags;
                long position, time;
                capture.GetBuffer(out data, out frames, out flags, out position, out time);
                short[] samples = new short[frames * 2];
                if ((flags & 2) == 0)
                    Marshal.Copy(data, samples, 0, samples.Length);
                capture.ReleaseBuffer(frames);
                if (cleaned != null)
                {
                    filters[0].Process(samples, 0, cleaned());
                    filters[1].Process(samples, 1, cleaned());
                }
                if ((flags & 1) != 0 && pending.Count > 0)
                    Log.Add("Sound: Windows dropped some audio.");
                pending.AddRange(samples);
                capture.GetNextPacketSize(out size);
            }
            if (empty && pending.Count > 0)
                pending.InsertRange(0, new short[Math.Max(0, late * 2 - pending.Count)]);
            if (pending.Count > 96000)
            {
                Log.Add("Sound: too much built up, skipping ahead.");
                pending.RemoveRange(0, pending.Count - 9600);
            }
        }

        public void Mix(int[] mix)
        {
            if (pending.Count > 14400)
                pending.RemoveRange(0, 2);
            else if (pending.Count > 1 && pending.Count < 6720)
                pending.InsertRange(0, pending.GetRange(0, 2));
            int count = Math.Min(mix.Length, pending.Count);
            float gain = volume() / 100f;
            if (leveled != null && leveled() && count > 0)
            {
                double sum = 0;
                for (int i = 0; i < count; i++)
                    sum += (double)pending[i] * pending[i];
                float level = (float)Math.Sqrt(sum / count) / 32768f;
                envelope += (level - envelope) * (level > envelope ? 0.3f : 0.02f);
                if (envelope > 0.006f)
                    boost += (Math.Max(1f, Math.Min(10f, 0.12f / envelope)) - boost) * (envelope * boost > 0.12f ? 0.2f : 0.005f);
                gain *= boost;
            }
            for (int i = 0; i < count; i++)
                mix[i] += (int)(pending[i] * gain);
            pending.RemoveRange(0, count);
        }

        public void Dispose()
        {
            try { client.Stop(); }
            catch (COMException) { }
            Marshal.ReleaseComObject(client);
            signal.Dispose();
        }
    }

    static class Mixer
    {
        public static bool Isolated = true;
        public static long Origin;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public int Size, Usage, Id;
            public UIntPtr Heap;
            public int Module, Threads, Parent, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string Name;
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr CreateToolhelp32Snapshot(int flags, int id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        static Dictionary<int, Entry> Processes()
        {
            Dictionary<int, Entry> found = new Dictionary<int, Entry>();
            IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
            Entry entry = new Entry { Size = Marshal.SizeOf(typeof(Entry)) };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                found[entry.Id] = entry;
            CloseHandle(snapshot);
            return found;
        }

        static IEnumerable<int> Ancestors(Dictionary<int, Entry> processes, int id)
        {
            for (int depth = 0; depth < 32 && processes.ContainsKey(id) && processes[id].Parent > 0; depth++)
                yield return id = processes[id].Parent;
        }

        static IDeviceEnumerator Enumerator()
        {
            return (IDeviceEnumerator)new DeviceEnumerator();
        }

        static string Id(IDevice device)
        {
            string id;
            device.GetId(out id);
            return id;
        }

        static IDevice Find(string id, int flow)
        {
            IDevice device;
            if (id.Length > 0 && Active(flow).Any(found => Id(found) == id))
                Enumerator().GetDevice(id, out device);
            else
                Enumerator().GetDefaultAudioEndpoint(flow, 0, out device);
            return device;
        }

        static List<IDevice> Active(int flow)
        {
            IDeviceCollection collection;
            Enumerator().EnumAudioEndpoints(flow, 1, out collection);
            int count;
            collection.GetCount(out count);
            return Enumerable.Range(0, count).Select(i =>
            {
                IDevice device;
                collection.Item(i, out device);
                return device;
            }).ToList();
        }

        public static List<KeyValuePair<string, string>> Devices(int flow)
        {
            return Active(flow).Select(device =>
            {
                IPropertyStore store;
                device.OpenPropertyStore(0, out store);
                PropertyKey key = new PropertyKey { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
                Variant value;
                store.GetValue(ref key, out value);
                string name = Marshal.PtrToStringUni(value.Value);
                Marshal.FreeCoTaskMem(value.Value);
                return new KeyValuePair<string, string>(Id(device), name);
            }).ToList();
        }

        static List<int> Sessions(string output)
        {
            List<int> found = new List<int>();
            foreach (IDevice device in Active(0).Where(device => output.Length == 0 || Id(device) == output))
            {
                Guid guid = typeof(ISessionManager).GUID;
                object manager;
                device.Activate(ref guid, 23, IntPtr.Zero, out manager);
                ISessionEnumerator sessions;
                ((ISessionManager)manager).GetSessionEnumerator(out sessions);
                int count;
                sessions.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    ISession session;
                    sessions.GetSession(i, out session);
                    int id;
                    if (session.GetProcessId(out id) == 0 && id > 0)
                        found.Add(id);
                }
            }
            return found.Distinct().ToList();
        }

        public static List<string> Apps()
        {
            Dictionary<int, Entry> processes = Processes();
            return Sessions("").Where(id => processes.ContainsKey(id) && id != Process.GetCurrentProcess().Id).Select(id => Path.GetFileNameWithoutExtension(processes[id].Name)).ToList();
        }

        static Dictionary<string, Func<Source>> Wanted(Settings settings)
        {
            Dictionary<string, Func<Source>> wanted = new Dictionary<string, Func<Source>>();
            if (settings.Audio && !Isolated)
            {
                IDevice device = Find(settings.Output, 0);
                wanted["device" + Id(device)] = () => Source.Device(device, true, () => settings.Volume, null);
            }
            else if (settings.Audio && settings.App.Length > 0 && settings.AppSound)
            {
                Dictionary<int, Entry> processes = Processes();
                List<int> chosen = processes.Values.Where(entry => string.Equals(Path.GetFileNameWithoutExtension(entry.Name), settings.Only, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Id).ToList();
                foreach (int id in chosen.Where(id => !Ancestors(processes, id).Any(chosen.Contains)))
                {
                    int target = id;
                    wanted["app" + target] = () => Source.Process(target, false, () => settings.Volume);
                }
            }
            else if (settings.Audio)
            {
                Dictionary<int, Entry> processes = Processes();
                string[] muted = settings.Muted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                List<int> blocked = processes.Values.Where(entry => muted.Contains(Path.GetFileNameWithoutExtension(entry.Name), StringComparer.OrdinalIgnoreCase)).Select(entry => entry.Id).ToList();
                int self = Process.GetCurrentProcess().Id;
                if (settings.Output.Length == 0 && blocked.Count == 0)
                    wanted["all"] = () => Source.Process(self, true, () => settings.Volume);
                else
                {
                    List<int> allowed = Sessions(settings.Output).Where(id => id != self && !blocked.Contains(id) && !Ancestors(processes, id).Any(blocked.Contains) && !blocked.Concat(new[] { self }).Any(other => Ancestors(processes, other).Contains(id))).ToList();
                    foreach (int id in allowed.Where(id => !Ancestors(processes, id).Any(allowed.Contains)))
                    {
                        int target = id;
                        wanted["app" + target] = () => Source.Process(target, false, () => settings.Volume);
                    }
                }
            }
            if (settings.Mic)
            {
                IDevice microphone = Find(settings.Microphone, 1);
                wanted["mic" + Id(microphone)] = () => Source.Device(microphone, false, () => settings.MicVolume, () => settings.MicAuto, () => settings.MicClean);
            }
            return wanted;
        }

        static void Sync(Dictionary<string, Source> sources, Settings settings)
        {
            try
            {
                Dictionary<string, Func<Source>> wanted = Wanted(settings);
                foreach (string key in sources.Keys.Except(wanted.Keys).ToList())
                {
                    sources[key].Dispose();
                    sources.Remove(key);
                }
                foreach (string key in wanted.Keys.Except(sources.Keys).ToList())
                {
                    try { sources[key] = wanted[key](); }
                    catch (Exception error) { Log.Add("Could not record a sound source: " + error.Message); }
                }
            }
            catch (Exception error) { Log.Add("Sound unavailable: " + error.Message); }
        }

        public static void Test(string id, Func<int> volume, Func<bool> leveled, Func<int> cleaned, Action<int> level)
        {
            MemoryStream recorded = new MemoryStream();
            using (Source source = Source.Device(Find(id, 1), false, volume, leveled, cleaned))
            {
                Stopwatch clock = Stopwatch.StartNew();
                int[] mix = new int[960];
                long written = 0;
                while (clock.ElapsedMilliseconds < 5100)
                {
                    source.Read(clock.ElapsedMilliseconds * 48 - written);
                    for (; (clock.ElapsedMilliseconds - 100) * 48 - written >= 480; written += 480)
                    {
                        Array.Clear(mix, 0, mix.Length);
                        source.Mix(mix);
                        float peak = mix.Max(sample => Math.Abs(sample)), scale = peak > 30000 ? 30000f / peak : 1;
                        foreach (int sample in mix)
                        {
                            short value = (short)(sample * scale);
                            recorded.WriteByte((byte)value);
                            recorded.WriteByte((byte)(value >> 8));
                        }
                        level((int)Math.Min(100, peak * scale / 327.68f));
                    }
                    Thread.Sleep(20);
                }
            }
            MemoryStream wave = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(wave);
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + (int)recorded.Length);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write(48000);
            writer.Write(192000);
            writer.Write((short)4);
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write((int)recorded.Length);
            writer.Write(recorded.ToArray());
            wave.Position = 0;
            level(-1);
            new System.Media.SoundPlayer(wave).PlaySync();
        }

        public static void Run(Process target, Settings settings)
        {
            Thread.CurrentThread.Priority = ThreadPriority.Highest;
            try
            {
                Source.Process(Process.GetCurrentProcess().Id, true, () => 100).Dispose();
                Isolated = true;
            }
            catch (Exception error)
            {
                Isolated = false;
                Log.Add("Per-app sound is unavailable, recording the whole device: " + error.Message);
            }
            Dictionary<string, Source> sources = new Dictionary<string, Source>();
            Stopwatch clock = Stopwatch.StartNew();
            Origin = Stopwatch.GetTimestamp();
            Stopwatch scan = new Stopwatch();
            long written = 0;
            int[] mix = new int[960];
            float limit = 1;
            BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>();
            try
            {
                Stream output = target.StandardInput.BaseStream;
                new Thread(() =>
                {
                    try
                    {
                        foreach (byte[] chunk in queue.GetConsumingEnumerable())
                        {
                            output.Write(chunk, 0, chunk.Length);
                            output.Flush();
                        }
                    }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
                while (!target.HasExited)
                {
                    if (!scan.IsRunning || scan.ElapsedMilliseconds > 2000)
                    {
                        Sync(sources, settings);
                        scan.Restart();
                    }
                    foreach (string key in sources.Keys.ToList())
                    {
                        try { sources[key].Read(clock.ElapsedMilliseconds * 48 - written); }
                        catch (Exception)
                        {
                            sources[key].Dispose();
                            sources.Remove(key);
                        }
                    }
                    for (; (clock.ElapsedMilliseconds - 100) * 48 - written >= 480; written += 480)
                    {
                        Array.Clear(mix, 0, mix.Length);
                        foreach (Source source in sources.Values)
                            source.Mix(mix);
                        byte[] bytes = new byte[1920];
                        float previous = limit, peak = mix.Max(sample => Math.Abs(sample));
                        limit = peak > 30000 ? Math.Min(limit, 30000f / peak) : limit + (1 - limit) * 0.01f;
                        for (int i = 0; i < mix.Length; i++)
                        {
                            mix[i] = (int)(mix[i] * (previous + (limit - previous) * i / mix.Length));
                            mix[i] = Math.Max(short.MinValue, Math.Min(short.MaxValue, mix[i]));
                            bytes[i * 2] = (byte)mix[i];
                            bytes[i * 2 + 1] = (byte)(mix[i] >> 8);
                        }
                        queue.Add(bytes);
                    }
                    if (queue.Count > 50)
                        Log.Add("Sound: the video recorder is taking audio late.");
                    Thread.Sleep(20);
                }
            }
            catch (InvalidOperationException) { }
            finally
            {
                queue.CompleteAdding();
                foreach (Source source in sources.Values)
                    source.Dispose();
            }
        }
    }
}
