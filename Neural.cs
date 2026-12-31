using System;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace Clipper
{
    static class Neural
    {
        const string Hash = "27c454c11e1af2cceee6ca783352e23985a141d5f6934e26c86495622ac7ac4e";
        static int state;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibrary(string path);

        [DllImport("rnnoise.dll")]
        public static extern IntPtr rnnoise_create(IntPtr model);

        [DllImport("rnnoise.dll")]
        public static extern void rnnoise_destroy(IntPtr state);

        [DllImport("rnnoise.dll")]
        public static extern float rnnoise_process_frame(IntPtr state, float[] output, float[] input);

        public static bool Ready { get { return state == 2; } }

        static bool Valid(string path)
        {
            if (!File.Exists(path))
                return false;
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == Hash;
        }

        public static void Prepare()
        {
            if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
                return;
            ThreadPool.QueueUserWorkItem(unused =>
            {
                try
                {
                    string path = Path.Combine(Settings.Root, "rnnoise.dll");
                    if (!Valid(path))
                    {
                        Directory.CreateDirectory(Settings.Root);
                        using (var client = new WebClient())
                            client.DownloadFile(Program.Source + "rnnoise.dll", path + ".part");
                        if (!Valid(path + ".part"))
                            throw new Exception("the download was damaged");
                        File.Copy(path + ".part", path, true);
                        File.Delete(path + ".part");
                    }
                    if (LoadLibrary(path) == IntPtr.Zero)
                        throw new Exception("Windows would not load it");
                    state = 2;
                    Log.Add("Sound: neural noise suppression is ready.");
                }
                catch (Exception error)
                {
                    state = 3;
                    Log.Add("Sound: neural noise suppression is unavailable, using the basic filter: " + error.Message);
                }
            });
        }
    }

    class Voice
    {
        const int Frame = 480;
        IntPtr handle = Neural.rnnoise_create(IntPtr.Zero);
        float[] input = new float[Frame], output = new float[Frame], ready = new float[Frame * 2];
        int filled, head, count = Frame;

        public void Process(short[] samples, int channel, float wet)
        {
            for (int i = channel; i < samples.Length; i += 2)
            {
                input[filled++] = samples[i];
                float produced = count > 0 ? ready[head] : 0;
                if (count > 0)
                {
                    head = (head + 1) % ready.Length;
                    count--;
                }
                samples[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, produced));
                if (filled == Frame)
                {
                    Neural.rnnoise_process_frame(handle, output, input);
                    for (int j = 0; j < Frame; j++)
                        ready[(head + count + j) % ready.Length] = input[j] + (output[j] - input[j]) * wet;
                    count += Frame;
                    filled = 0;
                }
            }
        }

        ~Voice()
        {
            Neural.rnnoise_destroy(handle);
        }
    }
}
