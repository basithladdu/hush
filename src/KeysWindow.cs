using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Hush
{
    /// The person's own window: which keys are kept for which project, and a way to add, replace and delete them. It never shows a value.
    sealed class KeysWindow : Window
    {
        readonly StackPanel list = new StackPanel();
        readonly TextBox project = Box("Project"), name = Box("Name, such as OPENAI_API_KEY");
        readonly PasswordBox value = new PasswordBox();
        readonly TextBlock news = new TextBlock { FontFamily = Look.Plain, FontSize = 12, Foreground = Look.Accent, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        public KeysWindow()
        {
            Title = "Hush keys";
            Width = 520;
            Height = 700;
            MinWidth = 420;
            MinHeight = 480;
            Background = Look.Paper;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;

            SourceInitialized += (s, e) =>
            {
                IntPtr window = new WindowInteropHelper(this).Handle;
                var work = Native.WorkAreaOf(window);
                double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, tall = (work.Bottom - work.Top) / scale;
                if (Height <= tall) return;
                Height = tall;
                Native.MoveTo(window, work.Left + (int)((work.Right - work.Left - Width * scale) / 2), work.Top);
            };

            var all = new DockPanel { Margin = new Thickness(28, 0, 28, 24) };
            Content = all;

            var top = new Grid { Height = 124, ClipToBounds = true, Margin = new Thickness(0, 0, 0, 14) };
            string chosen = Installation.Character;
            if (chosen != "none")
            {
                var character = new Character(chosen);
                character.Pose(0, 0, 0, -1, 1, 0, 0, 1, false);
                var stage = new Canvas { Width = 0, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, RenderTransform = new TransformGroup { Children = { new ScaleTransform(0.6, 0.6), new TranslateTransform(-170, 6) } } };
                stage.Children.Add(character.Back);
                stage.Children.Add(character.Front);
                top.Children.Add(stage);
            }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Width = 250, Margin = new Thickness(0, 0, 0, 10) };
            words.Children.Add(new TextBlock { Text = "Your keys", FontFamily = Look.Hand, FontSize = 24, Foreground = Look.Ink });
            words.Children.Add(new TextBlock { Text = "Kept in Windows Credential Manager, on this PC only.", FontFamily = Look.Plain, FontSize = 12, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap });
            top.Children.Add(words);
            DockPanel.SetDock(top, Dock.Top);
            all.Children.Add(top);

            var add = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            Dress(value, "Value");
            foreach (var box in new Control[] { project, name, value })
            {
                add.Children.Add(new TextBlock { Text = AutomationProperties.GetName(box), FontFamily = Look.Plain, FontSize = 12, Foreground = Look.Muted, Margin = new Thickness(0, 6, 0, 0) });
                add.Children.Add(box);
            }
            value.KeyDown += (s, e) => { if (e.Key == Key.Enter) Save(); };
            var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var save = Look.Solid("Keep", Save);
            DockPanel.SetDock(save, Dock.Right);
            bottom.Children.Add(save);
            var many = Look.Link("Add a copied .env", AddCopied);
            many.Margin = new Thickness(0, 0, 14, 0);
            many.ToolTip = "Copy the lines of a .env file first. Every NAME=value in them is kept for the project above.";
            bottom.Children.Add(many);
            bottom.Children.Add(news);
            add.Children.Add(bottom);
            DockPanel.SetDock(add, Dock.Bottom);
            all.Children.Add(add);

            all.Children.Add(new Border { BorderBrush = Look.Line, BorderThickness = new Thickness(0, 1, 0, 1), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = list } });
            Fill();
            Loaded += (s, e) => { Activate(); project.Focus(); };
        }

        static TextBox Box(string label) { var box = new TextBox(); Dress(box, label); return box; }

        static void Dress(Control box, string label)
        {
            box.Background = Brushes.Transparent;
            box.Foreground = Look.Ink;
            box.BorderBrush = Look.Line;
            box.BorderThickness = new Thickness(0, 0, 0, 2);
            box.FontFamily = Look.Code;
            box.FontSize = 14;
            box.Padding = new Thickness(0, 4, 0, 4);
            if (box is TextBox) ((TextBox)box).CaretBrush = Look.Accent; else ((PasswordBox)box).CaretBrush = Look.Accent;
            AutomationProperties.SetName(box, label);
        }

        void Fill()
        {
            list.Children.Clear();
            var entries = Vault.All();
            if (entries.Count == 0) list.Children.Add(new TextBlock { Text = "Nothing here yet. Keys you hand over with \u201CKeep\u201D ticked show up here, or add one below.", FontFamily = Look.Plain, FontSize = 13, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 14) });
            foreach (var group in entries.GroupBy(e => e.Project, StringComparer.OrdinalIgnoreCase))
            {
                list.Children.Add(new TextBlock { Text = group.Key, FontFamily = Look.Plain, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Look.Ink, Margin = new Thickness(0, 14, 0, 4) });
                foreach (var entry in group) list.Children.Add(Row(entry));
            }
        }

        UIElement Row(Vault.Entry entry)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 8, 5) };
            bool sure = false;
            Button delete = null;
            delete = Look.Link("Delete", () =>
            {
                if (!sure) { sure = true; ((TextBlock)delete.Content).Text = "Really delete?"; return; }
                Vault.Delete(entry.Project, entry.Name);
                news.Text = "Deleted " + entry.Name + ".";
                Fill();
            });
            AutomationProperties.SetName(delete, "Delete " + entry.Name + " of " + entry.Project);
            var replace = Look.Link("Replace", () => { project.Text = entry.Project; name.Text = entry.Name; value.Clear(); value.Focus(); });
            DockPanel.SetDock(delete, Dock.Right);
            DockPanel.SetDock(replace, Dock.Right);
            row.Children.Add(delete);
            row.Children.Add(replace);
            row.Children.Add(new TextBlock { Text = entry.Name, FontFamily = Look.Code, FontSize = 12.5, Foreground = Look.Ink, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        }

        void Save()
        {
            if (Keep(new[] { new KeyValuePair<string, string>(name.Text.Trim(), value.Password.Trim()) })) { name.Clear(); value.Clear(); name.Focus(); }
        }

        void AddCopied()
        {
            var lines = Regex.Matches(Clipboard.GetText(), @"^[ \t]*(?:export[ \t]+)?(\w+)[ \t]*=[ \t]*(""(?:\\.|[^""\\])*""|'[^']*'|[^\r\n]*?)[ \t]*(?:[ \t]#.*)?\r?$", RegexOptions.Multiline);
            var found = lines.Cast<Match>().Select(m => new KeyValuePair<string, string>(m.Groups[1].Value, Unquote(m.Groups[2].Value))).Where(v => v.Value != "").ToList();
            if (found.Count == 0) news.Text = "Copy some NAME=value lines first.";
            else Keep(found);
        }

        static string Unquote(string raw)
        {
            if (raw.Length < 2 || (raw[0] != '"' && raw[0] != '\'')) return raw;
            string inside = raw.Substring(1, raw.Length - 2);
            return raw[0] == '\'' ? inside : Regex.Replace(inside, @"\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value == "r" ? "\r" : m.Groups[1].Value);
        }

        bool Keep(IList<KeyValuePair<string, string>> values)
        {
            string where = project.Text.Trim();
            var bad = values.FirstOrDefault(v => !Regex.IsMatch(v.Key, @"\A[A-Za-z_][A-Za-z0-9_]*\z"));
            if (where == "" || where.Contains("/")) { news.Text = "Name the project first, without a slash."; project.Focus(); return false; }
            if (bad.Value != null) { news.Text = "A name has only letters, digits and _."; name.Focus(); return false; }
            if (values.Any(v => v.Value == "")) { news.Text = "Type the value."; value.Focus(); return false; }
            try { foreach (var v in values) Vault.Keep(where, v.Key, v.Value); }
            catch (Win32Exception e) { news.Text = "Not kept: " + e.Message; Fill(); return false; }
            news.Text = values.Count == 1 ? "Kept " + values[0].Key + "." : "Kept " + values.Count + " keys.";
            Fill();
            return true;
        }
    }
}
