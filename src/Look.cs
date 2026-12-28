using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Hush
{
    /// Colors, fonts and buttons shared by the note and the window of kept keys.
    static class Look
    {
        public static readonly FontFamily Hand = new FontFamily("Segoe Print, Segoe UI"), Plain = new FontFamily("Segoe UI"), Code = new FontFamily("Cascadia Mono, Consolas");
        public static readonly Brush Paper, Ink, Muted, Line, Accent;

        static Look()
        {
            bool light = !Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0);
            Paper = Color(light ? "#FFFDF6" : "#2C2F36");
            Ink = Color(light ? "#23262D" : "#F1EEE6");
            Muted = Color(light ? "#696D75" : "#A9ADB5");
            Line = Color(light ? "#BDB8AA" : "#5B606B");
            Accent = Color(light ? "#2F5FA8" : "#9DBDF5");
        }

        static Brush Color(string hex) { return (Brush)new BrushConverter().ConvertFromInvariantString(hex); }

        /// A button with no chrome of its own, only the colors it is given.
        public static ControlTemplate Flat(double radius)
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            return new ControlTemplate(typeof(Button)) { VisualTree = border };
        }

        public static Button Link(string text, Action click)
        {
            var words = new TextBlock { Text = text, FontFamily = Plain, FontSize = 12, Foreground = Accent, TextDecorations = TextDecorations.Underline };
            var button = new Button { Content = words, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Focusable = false, Template = Flat(3), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            button.Click += (s, e) => click();
            return button;
        }

        public static Button Solid(string text, Action click)
        {
            var button = new Button { Content = text, FontFamily = Plain, FontSize = 13, FontWeight = FontWeights.SemiBold, Padding = new Thickness(18, 7, 18, 8), Background = Ink, Foreground = Paper, Cursor = Cursors.Hand, Template = Flat(3), HorizontalAlignment = HorizontalAlignment.Right };
            button.Click += (s, e) => click();
            return button;
        }
    }
}
