using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Clipper
{
    class Skin
    {
        public string Name, Art, Face = "Segoe UI";
        public Color Back, Surface, Raised, Accent, Warm, Muted, Text = Color.FromArgb(255, 255, 255);
        public int Rounding = 2, Spacing = 0, Strength = 30;
        public bool Own;

        public Skin(string name, int back, int surface, int raised, int accent, int warm, int muted, string art)
        {
            Name = name;
            Back = Color.FromArgb(255, Color.FromArgb(back));
            Surface = Color.FromArgb(255, Color.FromArgb(surface));
            Raised = Color.FromArgb(255, Color.FromArgb(raised));
            Accent = Color.FromArgb(255, Color.FromArgb(accent));
            Warm = Color.FromArgb(255, Color.FromArgb(warm));
            Muted = Color.FromArgb(255, Color.FromArgb(muted));
            Art = art;
        }

        public Skin Copy(string name)
        {
            Skin copy = (Skin)MemberwiseClone();
            copy.Name = name;
            copy.Own = true;
            return copy;
        }
    }

    static class Themes
    {
        public static Dictionary<string, Action<Graphics, Rectangle>> Arts = new Dictionary<string, Action<Graphics, Rectangle>>
        {
            { "Depths", Depths }, { "Studs", Studs }, { "Sunset grid", Synth }, { "Petals", Petals }, { "Scanlines", Scanlines }, { "Bubbles", Bubbles }, { "Equalizer", Equalizer }
        };

        public static List<Skin> All = new List<Skin>
        {
            new Skin("Graphite", 0x18191B, 0x202225, 0x2E3135, 0x347EDE, 0x347EDE, 0x8E949C, "None"),
            new Skin("Deepwoken", 0x04100D, 0x0A1C17, 0x142E26, 0x2E8C70, 0x68B292, 0x8AAA9E, "Depths"),
            new Skin("Retro studs", 0x565C66, 0x30343C, 0x444A56, 0xD6342C, 0xF59C1E, 0xC6CBD6, "Studs"),
            new Skin("Synthwave", 0x16082A, 0x24103C, 0x381C58, 0xFF38A0, 0x785AFF, 0xB49CD0, "Sunset grid"),
            new Skin("Sakura", 0x22141E, 0x34202E, 0x4A2E42, 0xE86A9A, 0xFFA4B4, 0xC8A4B8, "Petals"),
            new Skin("Terminal", 0x040A04, 0x0A140A, 0x142614, 0x24963C, 0x50BE50, 0x7CAA7C, "Scanlines"),
            new Skin("Ocean", 0x06122A, 0x0C1E40, 0x14305C, 0x2482E0, 0x30C8D2, 0x8CAACC, "Bubbles"),
            new Skin("Soundwave", 0x100C14, 0x1C1622, 0x2C2436, 0x8E5CF6, 0x3CC8F0, 0xA49AB4, "Equalizer"),
            new Skin("Forsaken", 0x0E0808, 0x1A0E0E, 0x2E1818, 0xC0282A, 0xE8B83A, 0xA08C8C, "Scanlines")
        };

        public static Skin Current = All[0];
        static Bitmap backdrop;
        static Image picture;
        static List<Bitmap> tiles = new List<Bitmap>();

        static string Saved { get { return Path.Combine(Settings.Root, "themes", "custom.txt"); } }

        static Themes()
        {
            try
            {
                if (File.Exists(Saved))
                    foreach (string[] part in File.ReadAllLines(Saved).Select(line => line.Split('|')).Where(part => part.Length == 13))
                        All.Add(new Skin(part[0], int.Parse(part[2]), int.Parse(part[3]), int.Parse(part[4]), int.Parse(part[5]), int.Parse(part[6]), int.Parse(part[7]), part[1]) { Text = Color.FromArgb(int.Parse(part[8])), Rounding = int.Parse(part[9]), Face = part[10], Spacing = int.Parse(part[11]), Strength = int.Parse(part[12]), Own = true });
            }
            catch (Exception error) { Log.Add("Could not load your themes: " + error.Message); }
        }

        public static void Store()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Saved));
            File.WriteAllLines(Saved, All.Where(skin => skin.Own).Select(skin => string.Join("|", new object[] { skin.Name, skin.Art, skin.Back.ToArgb(), skin.Surface.ToArgb(), skin.Raised.ToArgb(), skin.Accent.ToArgb(), skin.Warm.ToArgb(), skin.Muted.ToArgb(), skin.Text.ToArgb(), skin.Rounding, skin.Face, skin.Spacing, skin.Strength })).ToArray());
        }

        static string Unique(string wanted)
        {
            string name = string.Concat((wanted ?? "").Split(Path.GetInvalidFileNameChars())).Replace("|", "").Trim();
            if (name == "")
                name = "My theme";
            if (name.Length > 24)
                name = name.Substring(0, 24).Trim();
            string free = name;
            for (int i = 2; All.Any(skin => string.Equals(skin.Name, free, StringComparison.OrdinalIgnoreCase)); i++)
                free = name + " " + i;
            return free;
        }

        static string Pack(string path, int largest)
        {
            using (var source = Image.FromFile(path))
            {
                float scale = Math.Min(1f, largest / (float)Math.Max(source.Width, source.Height));
                using (var small = new Bitmap(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale))))
                using (var stream = new MemoryStream())
                {
                    small.Save(stream, ImageFormat.Png);
                    return Convert.ToBase64String(stream.ToArray());
                }
            }
        }

        static void Unpack(object packed, string path)
        {
            using (var stream = new MemoryStream(Convert.FromBase64String((string)packed)))
            using (var source = Image.FromStream(stream))
            using (var small = new Bitmap(source, Math.Max(1, (int)(source.Width * Math.Min(1f, 1600f / Math.Max(source.Width, source.Height)))), Math.Max(1, (int)(source.Height * Math.Min(1f, 1600f / Math.Max(source.Width, source.Height))))))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                small.Save(path, ImageFormat.Png);
            }
        }

        static string Hex(Color color)
        {
            return "#" + (color.ToArgb() & 0xFFFFFF).ToString("X6");
        }

        static int Shade(object value)
        {
            return Convert.ToInt32(((string)value).TrimStart('#'), 16) & 0xFFFFFF;
        }

        static int Clamp(object value, int low, int high)
        {
            return Math.Max(low, Math.Min(high, Convert.ToInt32(value)));
        }

        public static string Export(Skin skin)
        {
            var theme = new Dictionary<string, object>
            {
                { "format", "clipper-theme" }, { "version", 1 }, { "name", skin.Name }, { "art", skin.Art }, { "back", Hex(skin.Back) }, { "surface", Hex(skin.Surface) }, { "raised", Hex(skin.Raised) },
                { "accent", Hex(skin.Accent) }, { "accent2", Hex(skin.Warm) }, { "muted", Hex(skin.Muted) }, { "text", Hex(skin.Text) }, { "rounding", skin.Rounding }, { "font", skin.Face },
                { "spacing", skin.Spacing }, { "strength", skin.Strength }
            };
            if (File.Exists(Picture(skin.Name)))
                theme["picture"] = Pack(Picture(skin.Name), 1280);
            if (Directory.Exists(Tiles(skin.Name)))
                theme["tiles"] = Directory.GetFiles(Tiles(skin.Name)).Take(40).Select(file => Pack(file, 256)).ToArray();
            return Json.Write(theme);
        }

        public static Skin Import(string json)
        {
            var theme = Json.Read(json) as Dictionary<string, object>;
            if (theme == null || !theme.ContainsKey("format") || (string)theme["format"] != "clipper-theme")
                throw new Exception("That is not a Clipper theme file.");
            string name = Unique(theme.ContainsKey("name") ? theme["name"] as string : null), art = theme.ContainsKey("art") ? theme["art"] as string : "None";
            var skin = new Skin(name, Shade(theme["back"]), Shade(theme["surface"]), Shade(theme["raised"]), Shade(theme["accent"]), Shade(theme["accent2"]), Shade(theme["muted"]), art != null && Arts.ContainsKey(art) ? art : "None")
            {
                Text = Color.FromArgb(255, Color.FromArgb(Shade(theme["text"]))),
                Rounding = Clamp(theme["rounding"], 0, 20),
                Spacing = Clamp(theme["spacing"], -5, 20),
                Strength = Clamp(theme["strength"], 5, 100),
                Face = theme.ContainsKey("font") && theme["font"] is string && ((string)theme["font"]).Length > 0 && ((string)theme["font"]).Length < 60 ? (string)theme["font"] : "Segoe UI",
                Own = true
            };
            if (theme.ContainsKey("picture") && theme["picture"] is string)
                Unpack(theme["picture"], Picture(name));
            if (theme.ContainsKey("tiles") && theme["tiles"] is List<object>)
            {
                int number = 1;
                foreach (object tile in ((List<object>)theme["tiles"]).Take(40))
                    Unpack(tile, Path.Combine(Tiles(name), number++ + ".png"));
            }
            All.Add(skin);
            Current = skin;
            Store();
            return skin;
        }

        public static void Add(string wanted)
        {
            string free = Unique(wanted);
            if (File.Exists(Picture(Current.Name)))
                File.Copy(Picture(Current.Name), Picture(free), true);
            if (Directory.Exists(Tiles(Current.Name)))
            {
                Directory.CreateDirectory(Tiles(free));
                foreach (string file in Directory.GetFiles(Tiles(Current.Name)))
                    File.Copy(file, Path.Combine(Tiles(free), Path.GetFileName(file)), true);
            }
            Current = Current.Copy(free);
            All.Add(Current);
            Store();
        }

        public static void Remove()
        {
            if (!Current.Own)
                return;
            File.Delete(Picture(Current.Name));
            if (Directory.Exists(Tiles(Current.Name)))
                Directory.Delete(Tiles(Current.Name), true);
            All.Remove(Current);
            Store();
        }

        public static string Picture(string name)
        {
            return Path.Combine(Settings.Root, "themes", name + ".png");
        }

        public static string Tiles(string name)
        {
            return Path.Combine(Settings.Root, "themes", name + " tiles");
        }

        static Color Apart(Color color, params Color[] taken)
        {
            while (taken.Contains(color))
                color = Color.FromArgb(color.R, color.G, (color.B + 1) % 256);
            return color;
        }

        public static void Use(string name, Control root)
        {
            Color[] old = { Theme.Back, Theme.Surface, Theme.Raised, Theme.Text, Theme.Muted };
            Current = All.FirstOrDefault(skin => skin.Name == name) ?? All[0];
            Theme.Back = Current.Back;
            Theme.Surface = Apart(Current.Surface, Theme.Back);
            Theme.Raised = Apart(Current.Raised, Theme.Back, Theme.Surface);
            Theme.Text = Current.Text;
            Theme.Muted = Apart(Current.Muted, Theme.Text);
            Theme.Accent = Current.Accent;
            Theme.Warm = Current.Warm;
            Theme.Rounding = Current.Rounding;
            Theme.Spacing = Current.Spacing;
            Theme.Face = Current.Face;
            if (picture != null)
                picture.Dispose();
            picture = null;
            try
            {
                if (File.Exists(Picture(Current.Name)))
                    using (var source = Image.FromFile(Picture(Current.Name)))
                        picture = new Bitmap(source);
            }
            catch (Exception error) { Log.Add("Could not load the theme image: " + error.Message); }
            foreach (Bitmap tile in tiles)
                tile.Dispose();
            tiles.Clear();
            if (Directory.Exists(Tiles(Current.Name)))
                foreach (string file in Directory.GetFiles(Tiles(Current.Name)).Take(40))
                    try
                    {
                        using (var source = Image.FromFile(file))
                        {
                            float scale = Math.Min(1f, 256f / Math.Max(source.Width, source.Height));
                            tiles.Add(new Bitmap(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale))));
                        }
                    }
                    catch (Exception error) { Log.Add("Could not load a tile: " + error.Message); }
            if (backdrop != null)
                backdrop.Dispose();
            backdrop = null;
            Recolor(root, old);
            root.Invalidate(true);
        }

        static void Recolor(Control control, Color[] old)
        {
            if (control.BackColor == old[0])
                control.BackColor = Theme.Back;
            else if (control.BackColor == old[1])
                control.BackColor = Theme.Surface;
            else if (control.BackColor == old[2])
                control.BackColor = Theme.Raised;
            if (control.ForeColor == old[3])
                control.ForeColor = Theme.Text;
            else if (control.ForeColor == old[4])
                control.ForeColor = Theme.Muted;
            foreach (Control child in control.Controls)
                Recolor(child, old);
            control.Invalidate();
        }

        public static void Backdrop(Graphics graphics, Control control)
        {
            MainForm form = control.FindForm() as MainForm;
            if (form == null || !Arts.ContainsKey(Current.Art) && picture == null && tiles.Count == 0 || form.ClientSize.Width < 1 || form.ClientSize.Height < 1)
                return;
            if (backdrop == null || backdrop.Size != form.ClientSize)
            {
                if (backdrop != null)
                    backdrop.Dispose();
                backdrop = new Bitmap(form.ClientSize.Width, form.ClientSize.Height, PixelFormat.Format32bppPArgb);
                using (Graphics canvas = Graphics.FromImage(backdrop))
                    Draw(canvas, new Rectangle(Point.Empty, backdrop.Size));
            }
            Point origin = form.PointToClient(control.PointToScreen(Point.Empty));
            graphics.DrawImageUnscaled(backdrop, -origin.X, -origin.Y);
        }

        static void Draw(Graphics graphics, Rectangle area)
        {
            graphics.Clear(Current.Back);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (Arts.ContainsKey(Current.Art))
                Arts[Current.Art](graphics, area);
            if (picture != null)
                Cover(graphics, area);
            if (tiles.Count > 0)
                Tile(graphics, area);
        }

        static void Tile(Graphics graphics, Rectangle area)
        {
            int cell = Theme.P(170);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using (var faded = new ImageAttributes())
            {
                faded.SetColorMatrix(new ColorMatrix { Matrix33 = Current.Strength / 100f });
                for (int row = -1; row * cell < area.Height + cell; row++)
                    for (int column = -1; column * cell < area.Width + cell; column++)
                    {
                        Bitmap tile = tiles[Math.Abs(column * 7 + row * 13 + column * row) % tiles.Count];
                        float scale = cell * 0.78f / Math.Max(tile.Width, tile.Height);
                        GraphicsState state = graphics.Save();
                        graphics.TranslateTransform(column * cell + (row % 2 == 0 ? 0 : cell / 2) + cell / 2, row * cell + cell / 2);
                        graphics.RotateTransform((column + row) % 2 == 0 ? -8 : 8);
                        graphics.DrawImage(tile, new Rectangle((int)(-tile.Width * scale / 2), (int)(-tile.Height * scale / 2), (int)(tile.Width * scale), (int)(tile.Height * scale)), 0, 0, tile.Width, tile.Height, GraphicsUnit.Pixel, faded);
                        graphics.Restore(state);
                    }
            }
        }

        static void Cover(Graphics graphics, Rectangle area)
        {
            float scale = Math.Max(area.Width / (float)picture.Width, area.Height / (float)picture.Height);
            using (var faded = new ImageAttributes())
            {
                faded.SetColorMatrix(new ColorMatrix { Matrix33 = Current.Strength / 100f });
                graphics.DrawImage(picture, new Rectangle((int)(area.Width - picture.Width * scale) / 2, (int)(area.Height - picture.Height * scale) / 2, (int)(picture.Width * scale), (int)(picture.Height * scale)), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, faded);
            }
        }

        static void Depths(Graphics graphics, Rectangle area)
        {
            using (var fade = new LinearGradientBrush(area, Color.FromArgb(70, 46, 140, 112), Color.FromArgb(0, 4, 16, 13), 90f))
                graphics.FillRectangle(fade, area);
            for (int wave = 0; wave < 6; wave++)
                using (var pen = new Pen(Color.FromArgb(16 + wave * 5, 150, 220, 190), Theme.P(2)))
                    graphics.DrawCurve(pen, Enumerable.Range(0, 13).Select(i => new PointF(area.Width * i / 12f, area.Height * (0.52f + wave * 0.085f) + (float)Math.Sin(i * 1.3 + wave * 2) * Theme.P(18))).ToArray());
            Random random = new Random(7);
            using (var speck = new SolidBrush(Color.FromArgb(60, 190, 240, 215)))
                for (int i = 0; i < 90; i++)
                    graphics.FillEllipse(speck, random.Next(area.Width), random.Next(area.Height), Theme.P(1 + i % 3), Theme.P(1 + i % 3));
        }

        static void Studs(Graphics graphics, Rectangle area)
        {
            using (var shadow = new SolidBrush(Color.FromArgb(105, 0, 0, 0)))
            using (var light = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            using (var face = new SolidBrush(Color.FromArgb(86, 92, 102)))
                for (int y = 0; y < area.Height; y += Theme.P(40))
                    for (int x = 0; x < area.Width; x += Theme.P(40))
                    {
                        RectangleF stud = new RectangleF(x + Theme.P(10), y + Theme.P(10), Theme.P(20), Theme.P(20));
                        using (var path = Theme.Round(new RectangleF(stud.X - Theme.P(3), stud.Y + Theme.P(3), stud.Width, stud.Height), Theme.P(4)))
                            graphics.FillPath(shadow, path);
                        using (var path = Theme.Round(new RectangleF(stud.X + Theme.P(2), stud.Y - Theme.P(2), stud.Width, stud.Height), Theme.P(4)))
                            graphics.FillPath(light, path);
                        using (var path = Theme.Round(stud, Theme.P(4)))
                            graphics.FillPath(face, path);
                    }
        }

        static void Synth(Graphics graphics, Rectangle area)
        {
            float horizon = area.Height * 0.68f, size = area.Height * 0.5f;
            using (var sun = new LinearGradientBrush(new RectangleF(0, horizon - size, area.Width, size + 1), Color.FromArgb(120, 255, 190, 90), Color.FromArgb(120, 255, 40, 150), 90f))
                graphics.FillPie(sun, area.Width * 0.72f - size / 2, horizon - size / 2, size, size, 180, 180);
            using (var gap = new SolidBrush(Color.FromArgb(22, 8, 40)))
                for (int i = 1; i < 6; i++)
                    graphics.FillRectangle(gap, area.Width * 0.72f - size / 2, horizon - i * size / 14, size, i < 3 ? Theme.P(5) : Theme.P(2));
            using (var pen = new Pen(Color.FromArgb(70, 255, 56, 160), Theme.P(1)))
            {
                for (int i = 0; i < 8; i++)
                    graphics.DrawLine(pen, 0, horizon + (area.Height - horizon) * i * i / 49f, area.Width, horizon + (area.Height - horizon) * i * i / 49f);
                for (int i = -12; i <= 12; i++)
                    graphics.DrawLine(pen, area.Width / 2f + i * area.Width / 30f, horizon, area.Width / 2f + i * area.Width / 8f, area.Height);
            }
        }

        static void Petals(Graphics graphics, Rectangle area)
        {
            Random random = new Random(3);
            using (var petal = new SolidBrush(Color.FromArgb(55, 255, 170, 195)))
                for (int i = 0; i < 70; i++)
                {
                    GraphicsState state = graphics.Save();
                    graphics.TranslateTransform(random.Next(area.Width), random.Next(area.Height));
                    graphics.RotateTransform(random.Next(360));
                    graphics.FillEllipse(petal, 0, 0, Theme.P(8 + i % 4 * 3), Theme.P(5 + i % 4 * 2));
                    graphics.Restore(state);
                }
        }

        static void Scanlines(Graphics graphics, Rectangle area)
        {
            using (var line = new SolidBrush(Color.FromArgb(28, 80, 220, 90)))
                for (int y = 0; y < area.Height; y += Theme.P(4))
                    graphics.FillRectangle(line, 0, y, area.Width, Theme.P(1));
            Random random = new Random(5);
            for (int i = 0; i < 160; i++)
                Theme.Write(graphics, random.Next(2).ToString(), 9, Color.FromArgb(30 + random.Next(50), 90, 230, 100), new RectangleF(random.Next(area.Width), random.Next(area.Height), Theme.P(20), Theme.P(20)));
        }

        static void Bubbles(Graphics graphics, Rectangle area)
        {
            Random random = new Random(11);
            using (var pen = new Pen(Color.FromArgb(50, 150, 220, 255), Theme.P(2)))
                for (int i = 0; i < 45; i++)
                    graphics.DrawEllipse(pen, random.Next(area.Width), random.Next(area.Height), Theme.P(8 + i % 6 * 7), Theme.P(8 + i % 6 * 7));
        }

        static void Equalizer(Graphics graphics, Rectangle area)
        {
            Random random = new Random(9);
            using (var bar = new LinearGradientBrush(area, Color.FromArgb(75, 60, 200, 240), Color.FromArgb(75, 142, 92, 246), 0f))
                for (int x = 0; x < area.Width; x += Theme.P(16))
                {
                    float height = area.Height * (0.05f + (float)random.NextDouble() * 0.2f + 0.12f * (float)Math.Abs(Math.Sin(x / (float)Theme.P(110))));
                    graphics.FillRectangle(bar, x, area.Height - height, Theme.P(10), height);
                }
        }
    }

    class Swatch : Smooth
    {
        Skin skin;

        public Swatch(Skin skin, Action click)
        {
            this.skin = skin;
            Size = new Size(Theme.P(228), Theme.P(70));
            Cursor = Cursors.Hand;
            Click += (s, e) => click();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            RectangleF area = new RectangleF(Theme.P(2), Theme.P(2), Width - Theme.P(4), Height - Theme.P(4));
            using (var path = Theme.Round(area, Theme.P(14)))
            {
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SetClip(path);
                using (var brush = new SolidBrush(skin.Back))
                    e.Graphics.FillPath(brush, path);
                if (Themes.Arts.ContainsKey(skin.Art))
                    Themes.Arts[skin.Art](e.Graphics, new Rectangle(0, 0, Width, Height));
                e.Graphics.Restore(state);
                using (var pen = new Pen(Themes.Current == skin ? Color.White : Theme.Mix(skin.Raised, Color.White, hover.Value * 0.5f), Theme.P(2)))
                    e.Graphics.DrawPath(pen, path);
            }
            Theme.Fill(e.Graphics, new RectangleF(Theme.P(12), Height - Theme.P(40), Width - Theme.P(24), Theme.P(30)), Theme.P(9), skin.Surface);
            Theme.Write(e.Graphics, skin.Name, 10, skin.Text, new RectangleF(Theme.P(22), Height - Theme.P(40), Width, Theme.P(30)), StringAlignment.Near, FontStyle.Bold);
            using (var accent = new SolidBrush(skin.Accent))
                e.Graphics.FillRectangle(accent, Width - Theme.P(58), Height - Theme.P(32), Theme.P(14), Theme.P(14));
            using (var warm = new SolidBrush(skin.Warm))
                e.Graphics.FillRectangle(warm, Width - Theme.P(38), Height - Theme.P(32), Theme.P(14), Theme.P(14));
        }
    }

    class Sheet : Panel
    {
        public Sheet()
        {
            DoubleBuffered = true;
            BackColor = Theme.Back;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (BackColor == Theme.Back)
                Themes.Backdrop(e.Graphics, this);
        }

        protected override void OnScroll(ScrollEventArgs e)
        {
            base.OnScroll(e);
            Invalidate(true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate(true);
        }
    }

    class Strip : FlowLayoutPanel
    {
        public Strip()
        {
            DoubleBuffered = true;
            BackColor = Theme.Back;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (BackColor == Theme.Back)
                Themes.Backdrop(e.Graphics, this);
        }
    }
}
