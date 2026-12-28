using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Hush
{
    /// The paper note: who asks, why, one hidden field per key, and where the values go.
    sealed class Note : Border
    {
        public event Action Submitted, Dismissed, Minimized, Typed, Looked, Swapped, Fetching;

        public static readonly FontFamily Hand = new FontFamily("Segoe Print, Segoe UI");
        static readonly FontFamily Plain = new FontFamily("Segoe UI"), Code = new FontFamily("Cascadia Mono, Consolas");
        readonly Brush paper, ink, muted, line, accent;
        readonly List<Field> fields = new List<Field>();
        readonly ScrollViewer scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly CheckBox remember;
        readonly Button give;
        readonly TextBlock asking;
        string who;

        public double FieldsHeight { set { scroller.MaxHeight = value; } }
        public bool Remember { get { return remember.IsChecked == true; } }
        public bool AnyRevealed { get { return fields.Any(f => f.Revealed); } }
        /// Where the typing is, from -1 at the left edge to 1 at the right.
        public double LookX { get { var f = fields.FirstOrDefault(x => x.HasFocus); return f == null ? 0 : Math.Min(1, f.Value.Length / 18.0 - 0.8); } }

        /// Whether typing reaches this note or something behind it.
        public bool Listening
        {
            set
            {
                asking.Text = value ? who + " is asking" : "Click this note before you type";
                asking.Foreground = value ? muted : accent;
                asking.FontWeight = value ? FontWeights.Normal : FontWeights.Bold;
            }
        }

        static Brush Color(string hex) { return (Brush)new BrushConverter().ConvertFromInvariantString(hex); }

        public Note(Request request)
        {
            bool light = !Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0);
            paper = Color(light ? "#FFFDF6" : "#2C2F36");
            ink = Color(light ? "#23262D" : "#F1EEE6");
            muted = Color(light ? "#696D75" : "#A9ADB5");
            line = Color(light ? "#BDB8AA" : "#5B606B");
            accent = Color(light ? "#2F5FA8" : "#9DBDF5");

            Background = paper;
            CornerRadius = new CornerRadius(4);
            Padding = new Thickness(24, 16, 24, 18);
            var all = new StackPanel();
            Child = all;

            who = request.Mode == Mode.Welcome ? "A " + request.Character : Native.Requester();
            var top = new DockPanel();
            var close = IconButton("M 0 0 L 9 9 M 9 0 L 0 9", "Cancel");
            close.Click += (s, e) => Dismissed();
            var minimize = IconButton("M 0 5 L 9 5", "Minimize");
            minimize.Click += (s, e) => Minimized();
            DockPanel.SetDock(close, Dock.Right);
            DockPanel.SetDock(minimize, Dock.Right);
            top.Children.Add(close);
            top.Children.Add(minimize);
            asking = new TextBlock { FontFamily = Plain, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            top.Children.Add(asking);
            all.Children.Add(top);

            string many = request.Keys.Count > 1 ? "these" : "this";
            all.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(request.Reason) ? "Could I borrow " + many + ", please?" : request.Reason,
                FontFamily = Hand, FontSize = 16, Foreground = ink, TextWrapping = TextWrapping.Wrap, MaxHeight = 130, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 2),
            });

            var list = new StackPanel();
            foreach (var key in request.Keys)
            {
                var field = new Field(this, key, request.Mode >= Mode.Demo ? null : Native.SavedSecret(key.Name));
                fields.Add(field);
                list.Children.Add(field.View);
            }
            scroller.Content = list;
            all.Children.Add(scroller);

            string where, folder = "\nin " + Directory.GetCurrentDirectory();
            switch (request.Mode)
            {
                case Mode.Run: where = "Goes to: " + string.Join(" ", request.Command.Select(Output.QuoteArgument)); break;
                case Mode.Write: where = "Saved in: " + request.File; break;
                case Mode.Get: where = who + " will see what you type"; break;
                default: where = "Just a demo. Nothing you type is kept."; folder = ""; break;
            }
            var goes = new TextBlock
            {
                Text = where.Replace('\n', ' '), ToolTip = where + folder, FontFamily = request.Mode == Mode.Run ? Code : Plain, FontSize = 12, Foreground = muted,
                TextWrapping = TextWrapping.Wrap, MaxHeight = 52, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            };
            var middle = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            if (request.Mode == Mode.Welcome)
            {
                Button swap = null;
                Action offer = () => { who = "A " + request.Character; Listening = true; ((TextBlock)swap.Content).Text = request.Character == "dog" ? "Send the raccoon" : "Send the dog"; };
                swap = LinkButton("", () => { Swapped(); offer(); });
                offer();
                DockPanel.SetDock(swap, Dock.Right);
                middle.Children.Add(swap);
            }
            middle.Children.Add(goes);
            all.Children.Add(middle);

            var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            give = new Button { Content = "Hand it over", FontFamily = Plain, FontSize = 13, FontWeight = FontWeights.SemiBold, Padding = new Thickness(14, 7, 14, 8), Cursor = Cursors.Hand, Template = Flat(3) };
            give.Click += (s, e) => Submit();
            DockPanel.SetDock(give, Dock.Right);
            bottom.Children.Add(give);
            remember = new CheckBox
            {
                Content = "Remember on this PC", FontFamily = Plain, FontSize = 12, Foreground = muted, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Keeps the values in Windows Credential Manager. Programs you run can read them there.",
                Visibility = request.Mode == Mode.Demo ? Visibility.Hidden : Visibility.Visible,
            };
            bottom.Children.Add(remember);
            if (request.Mode == Mode.Welcome)
            {
                remember.Content = "Add me to Claude Code";
                remember.ToolTip = "Copies hush into the .claude folder of your user, so Claude Code asks for keys this way.";
                remember.IsChecked = true;
            }
            all.Children.Add(bottom);
            Refresh();
        }

        /// A button with no chrome of its own, only the colors it is given.
        static ControlTemplate Flat(double radius)
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            return new ControlTemplate(typeof(Button)) { VisualTree = border };
        }

        Button IconButton(string drawing, string name)
        {
            var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(drawing), Stroke = muted, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            var button = new Button { Content = icon, ToolTip = name, Padding = new Thickness(7), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Template = Flat(3), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, name);
            return button;
        }

        Button LinkButton(string text, Action click)
        {
            var words = new TextBlock { Text = text, FontFamily = Plain, FontSize = 12, Foreground = accent, TextDecorations = TextDecorations.Underline };
            var button = new Button { Content = words, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Focusable = false, Template = Flat(3), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            button.Click += (s, e) => click();
            return button;
        }

        /// The end of the first run: the note says what happened and what to do next.
        public void Tell(string title, string text)
        {
            fields.Clear();
            var all = new StackPanel();
            all.Children.Add(new TextBlock { Text = title, FontFamily = Hand, FontSize = 22, Foreground = ink });
            all.Children.Add(new TextBlock { Text = text, FontFamily = Plain, FontSize = 14, LineHeight = 21, Foreground = ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16) });
            var done = new Button { Content = "Got it", FontFamily = Plain, FontSize = 13, FontWeight = FontWeights.SemiBold, Padding = new Thickness(18, 7, 18, 8), Background = ink, Foreground = paper, Cursor = Cursors.Hand, Template = Flat(3), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
            done.Click += (s, e) => Submitted();
            all.Children.Add(done);
            Child = all;
            done.Focus();
        }

        void Refresh()
        {
            bool ready = fields.All(f => f.Value != "");
            give.Background = ready ? ink : Brushes.Transparent;
            give.Foreground = ready ? paper : muted;
            give.BorderBrush = ready ? ink : line;
            give.BorderThickness = new Thickness(1);
        }

        public void FocusFirst() { fields[0].Focus(); }

        /// Enter: on to the next empty field, or done when there is none.
        void Submit()
        {
            int from = Math.Max(0, fields.FindIndex(f => f.HasFocus));
            var empty = fields.Skip(from).Concat(fields.Take(from)).FirstOrDefault(f => f.Value == "");
            if (empty != null) empty.Focus(); else Submitted();
        }

        /// Hands the values over and empties the fields.
        public List<KeyValuePair<string, string>> Take()
        {
            // A saved line break is shown as an arrow, because these fields hold one line.
            var values = fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value.Replace('\u21B5', '\n'))).ToList();
            foreach (var field in fields) field.Clear();
            return values;
        }

        sealed class Field
        {
            public readonly string Name;
            public readonly StackPanel View = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            readonly Note note;
            readonly PasswordBox hidden;
            readonly TextBox shown;
            readonly Border underline;
            readonly Button eye;
            readonly System.Windows.Documents.Run hint;
            readonly KeySpec key;
            readonly Known.Service service;

            const string Eye = "M 0 6 C 4 0 12 0 16 6 C 12 12 4 12 0 6 Z M 6 6 A 2 2 0 1 1 10 6 A 2 2 0 1 1 6 6 Z";
            const string EyeShut = Eye + " M 2 12 L 14 0";
            const string Key = "M 0 5 A 4 4 0 1 1 8 5 A 4 4 0 1 1 0 5 Z M 8 5 L 17 5 M 13 5 L 13 9 M 17 5 L 17 8";

            public bool Revealed { get { return shown.Visibility == Visibility.Visible; } }
            public bool HasFocus { get { return hidden.IsKeyboardFocused || shown.IsKeyboardFocused; } }
            public string Value { get { return Revealed ? shown.Text : hidden.Password; } }

            public Field(Note note, KeySpec key, string saved)
            {
                this.note = note;
                this.key = key;
                Name = key.Name;
                service = Known.Find(key.Name);
                var title = new TextBlock { FontFamily = Code, FontSize = 12.5, Foreground = note.ink, TextWrapping = TextWrapping.Wrap };
                title.Inlines.Add(new System.Windows.Documents.Run(key.Name) { FontWeight = FontWeights.Bold });
                hint = new System.Windows.Documents.Run { FontFamily = Plain };
                title.Inlines.Add(hint);
                var top = new DockPanel();
                if (service != null)
                {
                    var get = note.LinkButton("Get a key", () => { note.Fetching(); Browse(service.Page); });
                    get.ToolTip = service.Page;
                    get.VerticalAlignment = VerticalAlignment.Top;
                    AutomationProperties.SetName(get, "Get a key for " + key.Name);
                    DockPanel.SetDock(get, Dock.Right);
                    top.Children.Add(get);
                }
                top.Children.Add(title);
                View.Children.Add(top);
                Advise();

                hidden = new PasswordBox { PasswordChar = '\u25CF', CaretBrush = note.accent };
                shown = new TextBox { Visibility = Visibility.Collapsed, CaretBrush = note.accent };
                foreach (Control box in new Control[] { hidden, shown })
                {
                    box.Background = Brushes.Transparent;
                    box.Foreground = note.accent;
                    box.BorderThickness = new Thickness(0);
                    box.FontFamily = Code;
                    box.FontSize = 14;
                    box.Padding = new Thickness(0, 5, 0, 5);
                    AutomationProperties.SetName(box, key.Name);
                    box.GotKeyboardFocus += (s, e) => Mark();
                    box.LostKeyboardFocus += (s, e) => Mark();
                    box.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; note.Submit(); } };
                    DataObject.AddPastingHandler(box, Paste);
                }
                hidden.PasswordChanged += (s, e) => Changed();
                shown.TextChanged += (s, e) => Changed();

                var row = new DockPanel();
                eye = note.IconButton(Eye, "Show");
                eye.Click += (s, e) => Reveal(!Revealed);
                DockPanel.SetDock(eye, Dock.Right);
                row.Children.Add(eye);
                if (saved != null)
                {
                    var use = note.IconButton(Key, "Use the remembered value");
                    use.Click += (s, e) => { Set(saved.Replace("\r\n", "\n").Replace('\n', '\u21B5')); Focus(); };
                    DockPanel.SetDock(use, Dock.Right);
                    row.Children.Add(use);
                }
                var boxes = new Grid();
                boxes.Children.Add(hidden);
                boxes.Children.Add(shown);
                row.Children.Add(boxes);
                underline = new Border { BorderThickness = new Thickness(0, 0, 0, 2), BorderBrush = note.line, Child = row };
                View.Children.Add(underline);
            }

            /// Without a browser to open it, the page stays readable in the link's tooltip.
            static void Browse(string page)
            {
                try { System.Diagnostics.Process.Start(page); }
                catch (System.ComponentModel.Win32Exception) { }
            }

            void Changed() { if (note.give == null) return; Advise(); note.Refresh(); note.Typed(); }

            /// The hint from the agent, or a word of doubt when this looks like some other key. It never blocks.
            void Advise()
            {
                bool fits = hidden == null || Known.Fits(service, Value);
                hint.Text = !fits ? "  usually starts with " + service.Starts[0] : key.Hint == "" ? "" : "  " + key.Hint;
                hint.Foreground = fits ? note.muted : note.accent;
            }

            void Mark() { underline.BorderBrush = HasFocus ? note.accent : note.line; if (note.Looked != null) note.Looked(); }

            /// Keeps every line of a pasted key file. The boxes alone would drop all but the first.
            void Paste(object sender, DataObjectPastingEventArgs e)
            {
                var text = e.SourceDataObject.GetData(DataFormats.UnicodeText, true) as string;
                if (text == null) return;
                e.DataObject = new DataObject(DataFormats.UnicodeText, text.Trim().Replace("\r\n", "\n").Replace('\n', '\u21B5'));
            }

            void Set(string value) { if (Revealed) shown.Text = value; else hidden.Password = value; }
            public void Clear() { hidden.Clear(); shown.Clear(); }

            public void Focus()
            {
                if (Revealed) { shown.Focus(); shown.CaretIndex = shown.Text.Length; return; }
                hidden.Focus();
            }

            void Reveal(bool on)
            {
                string value = Value;
                shown.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                hidden.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                Set(value);
                (on ? (Action)hidden.Clear : shown.Clear)();
                ((System.Windows.Shapes.Path)eye.Content).Data = Geometry.Parse(on ? EyeShut : Eye);
                eye.ToolTip = on ? "Hide" : "Show";
                AutomationProperties.SetName(eye, on ? "Hide" : "Show");
                Focus();
                note.Looked();
            }
        }
    }
}
