using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Clipper
{
    static class Games
    {
        static string[] folders = { @"\steamapps\common\", @"\epic games\", @"\riot games\", @"\xboxgames\", @"\gog galaxy\games\" };
        static string[] apps = { "explorer", "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "vlc", "discord", "spotify", "obs64", "powerpnt", "applicationframehost", "searchhost", "lockapp", "shellexperiencehost", "startmenuexperiencehost" };

        [StructLayout(LayoutKind.Sequential)]
        struct Box
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window, out int id);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr window, out Box box);

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(int access, bool inherit, int id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        public static string Seen = "";

        public static string Open(string roster)
        {
            return roster.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(name => Process.GetProcessesByName(name).Any(found => found.MainWindowHandle != IntPtr.Zero)) ?? "";
        }

        static string PathOf(int id)
        {
            StringBuilder path = new StringBuilder(1024);
            int size = path.Capacity;
            IntPtr process = OpenProcess(0x1000, false, id);
            if (process == IntPtr.Zero)
                return "";
            QueryFullProcessImageName(process, 0, path, ref size);
            CloseHandle(process);
            return path.ToString().ToLowerInvariant();
        }

        static bool Fullscreen(IntPtr window)
        {
            Box box;
            Rectangle screen = Screen.FromHandle(window).Bounds;
            return (GetWindowLong(window, -16) & 0xC00000) != 0xC00000 && GetWindowRect(window, out box) && box.Left <= screen.Left && box.Top <= screen.Top && box.Right >= screen.Right && box.Bottom >= screen.Bottom;
        }

        static int stamp;

        public static string Last = "";

        public static string Recent(int seconds)
        {
            return Environment.TickCount - stamp < seconds * 1000 ? Last : "";
        }

        public static string Detect(string roster)
        {
            string name = Find(roster);
            if (name != "")
            {
                Last = name;
                stamp = Environment.TickCount;
            }
            return name;
        }

        static string Find(string roster)
        {
            try
            {
                IntPtr window = GetForegroundWindow();
                int id;
                GetWindowThreadProcessId(window, out id);
                if (window == IntPtr.Zero || IsIconic(window) || id == Process.GetCurrentProcess().Id)
                    return "";
                using (Process found = Process.GetProcessById(id))
                {
                    string name = found.ProcessName;
                    Seen = name;
                    if (roster.Split('|').Contains(name))
                        return name;
                    if (found.MainWindowHandle == IntPtr.Zero || Regex.IsMatch(name, "launcher|riotclient|leagueclient|crash|helper|wallpaper|unrealeditor|setup", RegexOptions.IgnoreCase) || apps.Contains(name.ToLowerInvariant()))
                        return "";
                    string path = PathOf(id);
                    return name == "RobloxPlayerBeta" || name == "Minecraft.Windows" || (name == "javaw" || name == "java") && Regex.IsMatch(found.MainWindowTitle, "Minecraft|Lunar|Badlion|Feather", RegexOptions.IgnoreCase) || folders.Any(path.Contains) || Fullscreen(window) ? name : "";
                }
            }
            catch (Exception) { return ""; }
        }
    }
}
