using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Hush
{
    enum Outcome { Waiting, Provided, Canceled, TimedOut }

    /// The see-through window that holds the note and the character, and moves them.
    sealed class Prompt : Window
    {
        const double Wide = 560, NoteWidth = 400, Darkness = 0.38;

        public event Action<List<KeyValuePair<string, string>>, bool> Provided;
        public Outcome Outcome { get; private set; }
        public bool Remember { get { return note.Remember; } }

        readonly Request request;
        readonly Note note;
        readonly Character character;
        readonly Canvas stage = new Canvas(), rig = new Canvas(), paper = new Canvas();
        readonly Rectangle shadow = new Rectangle { Fill = Brushes.Black, Opacity = 0.32, RadiusX = 4, RadiusY = 4, Effect = new BlurEffect { Radius = 16 } };
        readonly Line rope = new Line { Stroke = new SolidColorBrush(Color.FromRgb(0xB8, 0x9B, 0x6E)), StrokeThickness = 6, StrokeDashArray = new DoubleCollection { 1.6, 0.25 } };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly DispatcherTimer ticker = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
        IntPtr shade;
        double noteTop, noteHeight;

        sealed class Spring
        {
            public double Now, Target, Speed, Stiffness = 170, Damping = 26;
            public bool Still { get { return Math.Abs(Target - Now) < 0.002 * Math.Max(1, Math.Abs(Target)) && Math.Abs(Speed) < 0.01; } }
            public void Step(double seconds) { Speed += ((Target - Now) * Stiffness - Speed * Damping) * seconds; Now += Speed * seconds; }
            public void Snap() { Now = Target; Speed = 0; }
        }
        readonly Spring height = new Spring { Stiffness = 120, Damping = 17 }, swing = new Spring { Stiffness = 90, Damping = 7, Now = -7 },
            dark = new Spring(), cover = new Spring { Stiffness = 320, Damping = 30 }, lookX = new Spring(), lookY = new Spring(),
            sad = new Spring(), wag = new Spring { Stiffness = 60, Damping = 7 }, bag = new Spring { Stiffness = 300, Damping = 14, Now = 1, Target = 1 },
            ropeEnd = new Spring { Stiffness = 90, Damping = 19 };
        readonly Spring[] springs;

        bool moving, bagged, done;
        double last, blinkAt = -1, hideUntil = -1, leftAt = -1;

        public Prompt(Request request)
        {
            this.request = request;
            Title = "Hush";
            ticker.Tick += Frame;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ResizeMode = ResizeMode.CanMinimize;
            Topmost = true;
            UseLayoutRounding = true;
            springs = new[] { height, swing, dark, cover, lookX, lookY, sad, wag, bag, ropeEnd };

            note = new Note(request) { Width = NoteWidth };
            // Enter in the first second was meant for whatever the person was typing before.
            note.Submitted += () => { if (Now > 1) Leave(Outcome.Provided); };
            note.Dismissed += () => Leave(Outcome.Canceled);
            note.Minimized += () => WindowState = WindowState.Minimized;
            note.Typed += () => { hideUntil = Now + 0.9; Wake(); };
            note.Looked += Wake;
            note.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            if (request.Character != "none") character = new Character(request.Character);
            Content = stage;
            stage.Children.Add(rope);
            stage.Children.Add(rig);
            if (character != null)
            {
                character.Back.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 7, Direction = 300, Opacity = 0.35 };
                Canvas.SetLeft(character.Back, Wide / 2 - Character.Middle);
                Canvas.SetLeft(character.Front, Wide / 2 - Character.Middle);
                rig.Children.Add(character.Back);
            }
            rope.Visibility = character == null ? Visibility.Collapsed : Visibility.Visible;
            paper.Children.Add(shadow);
            paper.Children.Add(note);
            rig.Children.Add(paper);
            if (character != null) rig.Children.Add(character.Front);

            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Leave(Outcome.Canceled); } };
            StateChanged += (s, e) => { dark.Target = WindowState == WindowState.Minimized ? 0 : Darkness; Wake(); };
            Activated += (s, e) => note.Listening = true;
            Deactivated += (s, e) => note.Listening = false;
            Loaded += (s, e) =>
            {
                // Without the keyboard, a key typed at the raccoon would land in the chat behind it.
                Native.TakeKeyboard(new WindowInteropHelper(this).Handle);
                note.Listening = IsActive;
                note.FocusFirst();
                Wake();
            };
        }

        double Now { get { return clock.Elapsed.TotalSeconds; } }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var screen = Native.ScreenWithMouse();
            shade = Native.CreateShade(screen);
            IntPtr window = new WindowInteropHelper(this).Handle;
            // Move first, so the window takes on that screen's scaling before anything is measured.
            Native.MoveTo(window, screen.Left, screen.Top);
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double tall = (screen.Bottom - screen.Top) / scale;

            noteTop = Math.Max(Character.Edge + 30, tall * 0.27);
            note.FieldsHeight = Math.Max(120, tall - noteTop - 240);
            note.Measure(new Size(NoteWidth, double.PositiveInfinity));
            noteHeight = note.DesiredSize.Height;
            Width = Wide;
            Height = noteTop + Math.Max(noteHeight, 180) + 60;
            Native.MoveTo(window, screen.Left + (int)((screen.Right - screen.Left - Wide * scale) / 2), screen.Top);

            double left = (Wide - NoteWidth) / 2;
            Canvas.SetLeft(note, left); Canvas.SetTop(note, noteTop);
            Canvas.SetLeft(shadow, left + 4); Canvas.SetTop(shadow, noteTop + 9);
            shadow.Width = NoteWidth; shadow.Height = noteHeight;
            if (character != null)
            {
                Canvas.SetTop(character.Back, noteTop - Character.Edge);
                Canvas.SetTop(character.Front, noteTop - Character.Edge);
            }
            rope.X1 = rope.X2 = Wide / 2;

            height.Now = -Height;
            ropeEnd.Now = 0;
            dark.Target = Darkness;
            Draw();

            var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.4) };
            idle.Tick += (s, a) => { if (WindowState == WindowState.Minimized || !SystemParameters.ClientAreaAnimation) return; blinkAt = Now; wag.Speed = 45; Wake(); };
            idle.Start();
            if (request.Timeout != null)
            {
                var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(request.Timeout.Value) };
                limit.Tick += (s, a) => { limit.Stop(); Leave(Outcome.TimedOut); };
                limit.Start();
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!done) { e.Cancel = true; Leave(Outcome.Canceled); }
        }

        void Leave(Outcome outcome)
        {
            if (Outcome != Outcome.Waiting) return;
            Outcome = outcome;
            leftAt = Now;
            dark.Target = 0;
            note.IsHitTestVisible = false;
            var values = outcome == Outcome.Provided ? note.Take() : null;
            if (outcome != Outcome.Provided) { note.Take(); sad.Target = 1; }
            Wake();
            // Let one frame through first, so starting a slow command doesn't freeze the note.
            if (values != null) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Provided(values, note.Remember)));
        }

        // Motion. The timer runs only while something moves, so a waiting note uses no processor time.
        // A timer of our own, because CompositionTarget.Rendering hardly fires on screens without a vertical sync.

        void Wake()
        {
            if (moving) return;
            moving = true;
            last = Now;
            ticker.Start();
        }

        void Frame(object sender, EventArgs e)
        {
            double now = Now, passed = Math.Min(0.05, now - last);
            last = now;
            bool hiding = Outcome == Outcome.Waiting && (note.AnyRevealed || now < hideUntil);
            cover.Target = hiding ? 1 : 0;
            lookY.Target = Outcome == Outcome.Waiting ? 1 : 0;
            lookX.Target = Outcome == Outcome.Waiting ? note.LookX : 0;
            double gone = leftAt < 0 ? 0 : now - leftAt;
            if (leftAt >= 0) ScheduleExit(gone);
            // The rope hangs beside the character on the way down, then is pulled up out of the way.
            ropeEnd.Target = leftAt < 0 && (height.Now > -30 || !SystemParameters.ClientAreaAnimation) ? -40 : noteTop + 60;

            if (SystemParameters.ClientAreaAnimation) for (int i = 0; i < 8; i++) foreach (var spring in springs) spring.Step(passed / 8);
            else foreach (var spring in springs) spring.Snap();
            Draw();

            if (leftAt >= 0 && (gone > ExitSeconds || !SystemParameters.ClientAreaAnimation))
            {
                done = true;
                Stop();
                Native.Shade(shade, 0);
                Hide();
                // The command may still be starting: finish after it, not before.
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Application.Current.Shutdown()));
            }
            else if (leftAt < 0 && !hiding && now > blinkAt + 0.3 && springs.All(s => s.Still)) Stop();
        }

        void Stop() { moving = false; ticker.Stop(); }

        double ExitSeconds { get { return character == null ? 0.3 : Outcome == Outcome.Provided ? 1.25 : 0.95; } }

        void ScheduleExit(double gone)
        {
            if (Outcome == Outcome.Provided && gone > 0.3 && !bagged) { bagged = true; bag.Speed = 6; }
            if (gone < (character == null ? 0 : Outcome == Outcome.Provided ? 0.65 : 0.35)) return;
            height.Target = -Height - 60;
            height.Stiffness = 150;
            height.Damping = 20;
        }

        void Draw()
        {
            double lift = height.Now, middle = Wide / 2;
            rig.RenderTransform = new TransformGroup { Children = { new RotateTransform(swing.Now, middle, noteTop - 160), new TranslateTransform(0, lift) } };
            rope.Y1 = -10;
            rope.Y2 = Math.Max(-10, Math.Min(ropeEnd.Now, noteTop + lift - 120));

            double gone = leftAt < 0 ? 0 : last - leftAt;
            if (gone > 0) DrawPaperLeaving(gone);
            Native.Shade(shade, dark.Now);
            if (character == null) return;
            double blink = blinkAt < 0 ? 0 : Math.Max(0, 1 - Math.Abs(last - blinkAt - 0.09) / 0.09);
            character.Pose(Math.Max(0, cover.Now), blink, lookX.Now, lookY.Now, sad.Now, wag.Now, bag.Now);
        }

        /// Given: the note folds away into the bag. Refused: it drops.
        void DrawPaperLeaving(double gone)
        {
            double part = Math.Min(1, gone / 0.32), ease = part * part;
            double middle = Wide / 2;
            if (Outcome == Outcome.Provided && character != null)
            {
                double size = 1 - 0.95 * ease;
                paper.RenderTransform = new TransformGroup
                {
                    Children = { new ScaleTransform(size, size, middle, noteTop), new RotateTransform(-50 * ease, middle, noteTop), new TranslateTransform(-92 * ease, 12 * ease) }
                };
                paper.Opacity = part < 1 ? 1 : 0;
            }
            else
            {
                paper.RenderTransform = new TransformGroup { Children = { new RotateTransform(character == null ? 0 : 9 * ease, middle, noteTop), new TranslateTransform(0, 90 * ease) } };
                paper.Opacity = 1 - part;
            }
        }
    }
}
