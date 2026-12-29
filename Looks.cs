using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Clipper
{
    class ColorBox : Smooth
    {
        Func<Color> read;

        public ColorBox(Func<Color> read, Action<Color> picked)
        {
            this.read = read;
            Size = new Size(Theme.P(230), Theme.P(24));
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
            Click += (s, e) =>
            {
                using (var dialog = new ColorDialog { Color = read(), FullOpen = true })
                    if (dialog.ShowDialog() == DialogResult.OK)
                        picked(Color.FromArgb(dialog.Color.ToArgb()));
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            RectangleF area = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.Fill(e.Graphics, area, Theme.P(2), read());
            using (var path = Theme.Round(area, Theme.P(2)))
            using (var pen = new Pen(Theme.Mix(read(), Color.Gray, 0.5f + hover.Value * 0.5f)))
                e.Graphics.DrawPath(pen, path);
        }
    }

    class Looks : Sheet
    {
        Action<string> wear;
        List<Control> swatches = new List<Control>();
        List<Action> refresh = new List<Action>();
        int top;

        public Looks(Action<string> wear)
        {
            this.wear = wear;
            Dock = DockStyle.Fill;
            AutoScroll = true;
            Visible = false;
            Theme.Dark(this);
            Shade("Background", () => Themes.Current.Back, (skin, color) => skin.Back = color);
            Shade("Panels", () => Themes.Current.Surface, (skin, color) => skin.Surface = color);
            Shade("Buttons", () => Themes.Current.Raised, (skin, color) => skin.Raised = color);
            Shade("Accent colour 1", () => Themes.Current.Accent, (skin, color) => skin.Accent = color);
            Shade("Accent colour 2", () => Themes.Current.Warm, (skin, color) => skin.Warm = color);
            Shade("Text", () => Themes.Current.Text, (skin, color) => skin.Text = color);
            Shade("Faded text", () => Themes.Current.Muted, (skin, color) => skin.Muted = color);
            Range("Corner rounding", 0, 14, 1, " px", () => Themes.Current.Rounding, (skin, value) => skin.Rounding = value);
            Range("Letter spacing", -1, 5, 1, " px", () => Themes.Current.Spacing, (skin, value) => skin.Spacing = value);
            Pill face = new Pill("", 230, () =>
            {
                using (var dialog = new FontDialog { Font = new Font(Themes.Current.Face, 10), ShowEffects = false, FontMustExist = true })
                {
                    try
                    {
                        if (dialog.ShowDialog() == DialogResult.OK)
                            Edit(skin => skin.Face = dialog.Font.FontFamily.Name);
                    }
                    catch (ArgumentException) { MessageBox.Show("That font can't be used. Pick a TrueType font.", "Clipper"); }
                }
            }) { BackColor = Theme.Surface };
            refresh.Add(() => face.Text = Themes.Current.Face);
            Row("Font", face);
            Pill art = null;
            art = new Pill("", 230, () =>
            {
                ContextMenu menu = new ContextMenu();
                foreach (string name in new[] { "None" }.Concat(Themes.Arts.Keys))
                {
                    string choice = name;
                    menu.MenuItems.Add(choice, (s, e) => Edit(skin => skin.Art = choice));
                }
                menu.Show(art, new Point(0, art.Height));
            }) { BackColor = Theme.Surface };
            refresh.Add(() => art.Text = Themes.Current.Art);
            Row("Background art", art);
            Row("Your image", new Pill("Remove", 110, () =>
            {
                File.Delete(Themes.Picture(Themes.Current.Name));
                wear(Themes.Current.Name);
            }) { BackColor = Theme.Surface }, new Pill("Choose", 114, Choose) { BackColor = Theme.Surface });
            Row("Tiled images", new Pill("Clear", 110, () =>
            {
                if (Directory.Exists(Themes.Tiles(Themes.Current.Name)))
                    Directory.Delete(Themes.Tiles(Themes.Current.Name), true);
                wear(Themes.Current.Name);
            }) { BackColor = Theme.Surface }, new Pill("Add several", 114, Scatter) { BackColor = Theme.Surface });
            Row("Share theme", new Pill("Import", 110, Import) { BackColor = Theme.Surface }, new Pill("Export", 114, Export) { BackColor = Theme.Surface });
            Range("Image strength", 5, 100, 5, "%", () => Themes.Current.Strength, (skin, value) => skin.Strength = value);
            TextBox title = new TextBox { Width = Theme.P(110), BackColor = Theme.Raised, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, MaxLength = 24 };
            Row("Name", new Pill("Save as new", 114, () =>
            {
                Themes.Add(title.Text);
                title.Text = "";
                Build();
                wear(Themes.Current.Name);
            }) { BackColor = Theme.Surface }, title);
            Pill delete = new Pill("Delete this theme", 230, () =>
            {
                if (MessageBox.Show("Delete " + Themes.Current.Name + "?", "Clipper", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;
                Themes.Remove();
                Build();
                wear(Themes.All[0].Name);
            }) { BackColor = Theme.Surface };
            refresh.Add(() => delete.Parent.Visible = Themes.Current.Own);
            Row("My theme", delete);
            Build();
        }

        public void Sync()
        {
            foreach (Action action in refresh)
                action();
            Invalidate(true);
        }

        void Build()
        {
            AutoScrollPosition = Point.Empty;
            foreach (Control swatch in swatches)
                swatch.Dispose();
            swatches.Clear();
            for (int i = 0; i < Themes.All.Count; i++)
            {
                Skin skin = Themes.All[i];
                swatches.Add(new Swatch(skin, () => wear(skin.Name)) { Location = new Point(i % 2 * Theme.P(232), i / 2 * Theme.P(76)) });
            }
            Controls.AddRange(swatches.ToArray());
        }

        void Edit(Action<Skin> change)
        {
            try
            {
                bool copied = !Themes.Current.Own;
                if (copied)
                    Themes.Add("My theme");
                change(Themes.Current);
                Themes.Store();
                if (copied)
                    Build();
                wear(Themes.Current.Name);
            }
            catch (Exception error) { MessageBox.Show(error.Message, "Clipper"); }
        }

        void Choose()
        {
            using (var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Themes.Picture(Themes.Current.Name)));
                    using (var picked = Image.FromFile(dialog.FileName))
                        picked.Save(Themes.Picture(Themes.Current.Name), System.Drawing.Imaging.ImageFormat.Png);
                    wear(Themes.Current.Name);
                }
                catch (Exception error) { MessageBox.Show("Could not use that image: " + error.Message, "Clipper"); }
            }
        }

        void Export()
        {
            using (var dialog = new SaveFileDialog { Filter = "Clipper theme|*.json", FileName = Themes.Current.Name + ".clippertheme.json" })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;
                try { File.WriteAllText(dialog.FileName, Themes.Export(Themes.Current)); }
                catch (Exception error) { MessageBox.Show("Could not save that theme: " + error.Message, "Clipper"); }
            }
        }

        void Import()
        {
            using (var dialog = new OpenFileDialog { Filter = "Clipper theme|*.json" })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;
                try
                {
                    if (new FileInfo(dialog.FileName).Length > 40000000)
                        throw new Exception("That file is too big to be a theme.");
                    Skin imported = Themes.Import(File.ReadAllText(dialog.FileName));
                    Build();
                    wear(imported.Name);
                }
                catch (Exception error) { MessageBox.Show("Could not import that theme: " + error.Message, "Clipper"); }
            }
        }

        void Scatter()
        {
            using (var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Multiselect = true })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;
                try
                {
                    string folder = Themes.Tiles(Themes.Current.Name);
                    Directory.CreateDirectory(folder);
                    foreach (string file in dialog.FileNames)
                        using (var picked = Image.FromFile(file))
                            picked.Save(Path.Combine(folder, Directory.GetFiles(folder).Length + 1 + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    wear(Themes.Current.Name);
                }
                catch (Exception error) { MessageBox.Show("Could not use those images: " + error.Message, "Clipper"); }
            }
        }

        void Row(string label, params Control[] controls)
        {
            Smooth back = new Smooth();
            back.Paint += (s, e) =>
            {
                Theme.Fill(e.Graphics, new RectangleF(0, 0, back.Width, back.Height - 1), 0, Theme.Surface);
                Theme.Write(e.Graphics, label, 9, Theme.Text, new RectangleF(Theme.P(10), 0, Theme.P(120), back.Height));
            };
            back.SetBounds(Theme.P(476), top, Theme.P(376), Theme.P(33));
            int right = back.Width - Theme.P(10);
            foreach (Control control in controls)
            {
                right -= control.Width;
                control.Location = new Point(right, (back.Height - control.Height) / 2);
                right -= Theme.P(6);
                back.Controls.Add(control);
            }
            Controls.Add(back);
            top += Theme.P(33);
        }

        void Shade(string label, Func<Color> read, Action<Skin, Color> write)
        {
            Row(label, new ColorBox(read, color => Edit(skin => write(skin, color))));
        }

        void Range(string label, int minimum, int maximum, int step, string unit, Func<int> read, Action<Skin, int> write)
        {
            Slider slider = new Slider(read(), minimum, maximum, step, unit) { Width = Theme.P(230) };
            slider.MouseUp += (s, e) =>
            {
                if (slider.Value != read())
                    Edit(skin => write(skin, slider.Value));
            };
            refresh.Add(() => slider.Value = read());
            Row(label, slider);
        }
    }
}
