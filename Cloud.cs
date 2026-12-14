using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Clipper
{
    static class Cloud
    {
        const string Server = "https://clipper-cloud.chromasprite.workers.dev";
        static bool busy;

        public static bool Configured(Settings settings)
        {
            return settings.CloudToken.Length > 0;
        }

        static Uri Secure(string address)
        {
            Uri uri = new Uri(address);
            if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
                throw new Exception("The server address must start with https://");
            return uri;
        }

        static Exception Explain(WebException error)
        {
            if (error.Response == null)
                return error;
            using (var reader = new StreamReader(error.Response.GetResponseStream()))
            {
                string reply = reader.ReadToEnd().Trim();
                return reply.Length == 0 || reply.StartsWith("<") || reply.Length > 200 ? (Exception)error : new InvalidOperationException(reply);
            }
        }

        static string Request(Settings settings, string route, string body, bool join = true)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Secure(Server + route));
            request.Headers["Authorization"] = "Bearer " + settings.CloudToken.Trim();
            request.Timeout = 60000;
            try
            {
                if (body != null)
                {
                    request.Method = "POST";
                    request.ContentType = "text/plain";
                    request.ContentLength = Encoding.UTF8.GetByteCount(body);
                    using (var writer = new StreamWriter(request.GetRequestStream()))
                        writer.Write(body);
                }
                using (var reader = new StreamReader(request.GetResponse().GetResponseStream()))
                    return reader.ReadToEnd();
            }
            catch (WebException error)
            {
                HttpWebResponse response = error.Response as HttpWebResponse;
                if (!join || response == null || response.StatusCode != HttpStatusCode.Unauthorized || settings.Invite.Trim().Length == 0)
                    throw Explain(error);
                response.Close();
                Request(settings, "/api/join", settings.Invite.Trim(), false);
                return Request(settings, route, body, false);
            }
        }

        static void Put(string address, string path, Action<float> progress)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Secure(address));
            request.Method = "PUT";
            request.ContentType = "video/mp4";
            request.AllowWriteStreamBuffering = false;
            request.ServicePoint.Expect100Continue = false;
            request.Timeout = 120000;
            request.ReadWriteTimeout = 60000;
            using (var file = File.OpenRead(path))
            {
                request.ContentLength = file.Length;
                using (Stream stream = request.GetRequestStream())
                {
                    byte[] chunk = new byte[65536];
                    for (int count = file.Read(chunk, 0, chunk.Length); count > 0; count = file.Read(chunk, 0, chunk.Length))
                    {
                        stream.Write(chunk, 0, count);
                        progress(file.Position / (float)file.Length);
                    }
                }
            }
            request.GetResponse().Close();
        }

        static T Retry<T>(Func<T> attempt, Action waiting)
        {
            for (int tries = 1; ; tries++)
            {
                try { return attempt(); }
                catch (Exception error)
                {
                    if (tries == 3 || !(error is WebException || error is IOException))
                        throw;
                    Log.Add("Upload interrupted, retrying: " + error.Message);
                    waiting();
                    Thread.Sleep(2000 * tries);
                }
            }
        }

        static bool Online(string link)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(link);
                request.Method = "HEAD";
                request.Timeout = 15000;
                request.GetResponse().Close();
                return true;
            }
            catch (Exception) { return false; }
        }

        public static string Send(Settings settings, string path, Action<string, float> progress)
        {
            string history = Path.Combine(Settings.Root, "uploads.txt");
            FileInfo clip = new FileInfo(path);
            string key = clip.Length + " " + clip.LastWriteTimeUtc.Ticks + " " + Server;
            string known = File.Exists(history) ? File.ReadAllLines(history).Where(line => line.StartsWith(key + "|")).Select(line => line.Substring(key.Length + 1)).LastOrDefault() : null;
            if (known != null && Online(known))
                return known;
            string folder = Path.Combine(Settings.Root, "share");
            string copy = Path.Combine(folder, "upload-" + Guid.NewGuid().ToString("N") + ".mp4");
            Directory.CreateDirectory(folder);
            try
            {
                progress("Preparing your clip...", 0);
                Recorder.Run("-y -i \"" + path + "\" -map 0 -c copy -movflags +faststart \"" + copy + "\"", folder);
                long size = new FileInfo(copy).Length;
                string[] ticket = Request(settings, "/api/upload", size.ToString(CultureInfo.InvariantCulture)).Split('\n');
                int shown = -1;
                Retry(() =>
                {
                    Put(ticket[1], copy, amount =>
                    {
                        if ((int)(amount * 100) == shown)
                            return;
                        shown = (int)(amount * 100);
                        progress("Uploading... " + shown + "%", amount);
                    });
                    return true;
                }, () => progress("Connection lost, retrying...", 0));
                string link = Retry(() => Request(settings, "/api/complete", ticket[0]), () => progress("Finishing...", 1));
                File.AppendAllText(history, key + "|" + link + Environment.NewLine);
                return link;
            }
            finally
            {
                if (File.Exists(copy))
                    File.Delete(copy);
            }
        }

        public static string Storage(Settings settings)
        {
            string[] parts = Request(settings, "/api/usage", null).Split(' ');
            return (long.Parse(parts[0]) / 1e9).ToString("0.00") + " of " + (long.Parse(parts[1]) / 1e9).ToString("0.0") + " GB used";
        }

        public static void Upload(Control window, Settings settings, string path)
        {
            if (!Configured(settings))
            {
                Toast.Pop("Add your upload key in Settings, Cloud first.");
                return;
            }
            if (busy)
            {
                Toast.Pop("An upload is already running.");
                return;
            }
            busy = true;
            ThreadPool.QueueUserWorkItem(state =>
            {
                string link = null;
                string message = "Uploaded. Link copied.";
                try { link = Send(settings, path, (text, amount) => window.BeginInvoke((Action)(() => Toast.Progress(text, amount)))); }
                catch (Exception error)
                {
                    Log.Add("Upload failed: " + error.Message);
                    message = "Upload failed: " + error.Message;
                }
                window.BeginInvoke((Action)(() =>
                {
                    busy = false;
                    try
                    {
                        if (link != null)
                            Clipboard.SetText(link);
                    }
                    catch (Exception) { message = "Uploaded, but could not copy. The link is in Copy log."; }
                    if (link != null)
                        Log.Add("Uploaded: " + link);
                    Toast.Pop(message);
                }));
            });
        }
    }
}
