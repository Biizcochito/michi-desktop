using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Michi Desktop")]
[assembly: System.Reflection.AssemblyDescription("Tu gatito compañero de teclado")]
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.1.0.0")]

namespace MichiDesktop
{
    internal static class Native
    {
        internal delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", SetLastError = true)] internal static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct LASTINPUTINFO { public uint Size, Time; }
        internal static bool TryGetIdleSeconds(out double seconds)
        {
            var info = new LASTINPUTINFO { Size = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            bool available = GetLastInputInfo(ref info);
            // Unsigned subtraction also handles the tick counter's 49-day wrap.
            seconds = available ? unchecked((uint)Environment.TickCount - info.Time) / 1000.0 : 0;
            return available;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct INPUT { public uint Type; public INPUTUNION Data; }
        [StructLayout(LayoutKind.Explicit)] internal struct INPUTUNION
        {
            [FieldOffset(0)] public KEYBDINPUT Keyboard;
            [FieldOffset(0)] public MOUSEINPUT Mouse;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct KEYBDINPUT { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] internal struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    }

    // The callback intentionally never reads the keyboard event payload (data).
    // It sees only key-down notifications, never characters or key identities.
    internal sealed class KeyboardPulse : IDisposable
    {
        private readonly Native.HookProc callback;
        private readonly Action pulse;
        private IntPtr hook;
        internal bool Active { get { return hook != IntPtr.Zero; } }
        internal KeyboardPulse(Action onPulse) { pulse = onPulse; callback = Handle; }
        internal void Start()
        {
            if (Active) return;
            hook = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
            if (!Active) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        private IntPtr Handle(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && (message == (IntPtr)0x100 || message == (IntPtr)0x104)) pulse();
            return Native.CallNextHookEx(hook, code, message, data);
        }
        public void Dispose()
        {
            if (Active) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }
    }

    internal sealed class Preferences
    {
        internal double X = double.NaN, Y = double.NaN, Scale = 1;
        internal int Theme;
        internal bool Topmost = true;
        private static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MichiDesktop", "preferences.txt"); } }
        internal static Preferences Load()
        {
            var p = new Preferences();
            try
            {
                if (!File.Exists(FilePath)) return p;
                var lines = File.ReadAllLines(FilePath);
                if (lines.Length != 5) return p;
                p.X = double.Parse(lines[0], CultureInfo.InvariantCulture);
                p.Y = double.Parse(lines[1], CultureInfo.InvariantCulture);
                if (double.IsInfinity(p.X)) p.X = double.NaN;
                if (double.IsInfinity(p.Y)) p.Y = double.NaN;
                p.Scale = Math.Max(.65, Math.Min(1.6, double.Parse(lines[2], CultureInfo.InvariantCulture)));
                if (double.IsNaN(p.Scale)) p.Scale = 1;
                p.Theme = Math.Max(0, Math.Min(2, int.Parse(lines[3])));
                p.Topmost = bool.Parse(lines[4]);
            }
            catch { return new Preferences(); }
            return p;
        }
        internal void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[] { X.ToString(CultureInfo.InvariantCulture), Y.ToString(CultureInfo.InvariantCulture), Scale.ToString(CultureInfo.InvariantCulture), Theme.ToString(), Topmost.ToString() });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal enum CatMood { Awake, Grooming, Drowsy, Sleeping }

    internal sealed class CatCanvas : FrameworkElement
    {
        private static readonly Brush Ink = B("#42364B"), Pink = B("#EDA5AB"), White = B("#FFFDF9");
        private static readonly Pen Outline = new Pen(Ink, 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private double leftTime = -20, rightTime = -20, lastPulse = -20;
        private bool alternate;
        internal bool Paused;
        internal int Theme;
        internal double GazeX, GazeY;
        internal int PulseCount { get; private set; }
        internal double IdleSeconds { get; private set; }
        internal CatMood Mood
        {
            get
            {
                if (Paused) return CatMood.Sleeping;
                if (IdleSeconds >= 60) return CatMood.Sleeping;
                if (IdleSeconds >= 45) return CatMood.Drowsy;
                if ((IdleSeconds >= 12 && IdleSeconds < 19) || (IdleSeconds >= 34 && IdleSeconds < 41)) return CatMood.Grooming;
                return CatMood.Awake;
            }
        }
        internal void SetIdleSeconds(double seconds) { IdleSeconds = Math.Max(0, seconds); }
        internal void Pulse()
        {
            if (Paused) return;
            IdleSeconds = 0;
            alternate = !alternate;
            if (alternate) leftTime = clock.Elapsed.TotalSeconds; else rightTime = clock.Elapsed.TotalSeconds;
            lastPulse = clock.Elapsed.TotalSeconds;
            PulseCount++;
        }
        internal void ResetPose() { leftTime = rightTime = lastPulse = -20; GazeX = GazeY = 0; IdleSeconds = 0; }
        private static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
        private static Geometry G(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }
        private static readonly Geometry Tail = G("M 231,170 C 275,174 281,137 264,130 C 247,123 243,144 253,147 C 257,158 244,158 231,151 Z");
        private static readonly Geometry Body = G("M 75,177 C 68,150 70,109 84,82 L 80,41 Q 80,30 90,36 L 123,57 Q 150,48 179,57 L 211,36 Q 221,30 220,43 L 216,84 C 235,113 237,150 228,177 Z");
        private static readonly Geometry LeftEar = G("M 89,46 L 93,74 L 115,61 Z"), RightEar = G("M 210,46 L 188,61 L 209,74 Z");
        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            double t = clock.Elapsed.TotalSeconds;
            bool sleeping = Mood == CatMood.Sleeping;
            bool grooming = Mood == CatMood.Grooming;
            bool drowsy = Mood == CatMood.Drowsy;
            double activity = !Paused && t - lastPulse < .7 ? 1 : 0;
            double breath = sleeping ? 4 + Math.Sin(t * 1.3) * 2 : Math.Sin(t * 2) * 1.3;
            double l = Kick(t - leftTime), r = Kick(t - rightTime);
            Brush fur = Theme == 1 ? B("#C9C0EE") : Theme == 2 ? B("#646177") : B("#FFF0D8");
            Brush faceInk = Theme == 2 ? White : Ink;
            d.DrawEllipse(B("#19000000"), null, new Point(153, 230), 110, 7);
            d.PushTransform(new TranslateTransform(0, breath));
            d.PushTransform(new RotateTransform(sleeping ? -8 : Math.Sin(t * 2.2) * 4, 233, 166));
            d.DrawGeometry(fur, Outline, Tail);
            d.Pop();
            d.DrawGeometry(fur, Outline, Body);
            d.DrawGeometry(Pink, null, LeftEar); d.DrawGeometry(Pink, null, RightEar);
            d.DrawEllipse(Theme == 2 ? B("#858097") : White, null, new Point(151, 154), 49, 31);
            // Tiny forehead stripes.
            var stripe = new Pen(Theme == 2 ? B("#4D495D") : Theme == 1 ? B("#A99ACF") : B("#E9C89F"), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawLine(stripe, new Point(139, 63), new Point(141, 72));
            d.DrawLine(stripe, new Point(152, 61), new Point(152, 72));
            d.DrawLine(stripe, new Point(165, 63), new Point(163, 72));
            double blink = t % 5.7;
            bool eyesClosed = sleeping || grooming || (drowsy && blink % 2 < 1.6) || (blink > 5.46 && blink < 5.62);
            Eye(d, 121, 107, eyesClosed, faceInk); Eye(d, 181, 107, eyesClosed, faceInk);
            d.DrawEllipse(B(Theme == 2 ? "#B98098" : "#F3BCC1"), null, new Point(102, 124), 11, 5);
            d.DrawEllipse(B(Theme == 2 ? "#B98098" : "#F3BCC1"), null, new Point(200, 124), 11, 5);
            d.DrawGeometry(Pink, null, G("M 146,119 Q 151,116 156,119 L 151,124 Z"));
            var mouth = new Pen(faceInk, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            bool yawning = drowsy && t % 4 < 1.4;
            if (yawning) d.DrawEllipse(faceInk, null, new Point(151, 131), 6, 8);
            else d.DrawGeometry(null, mouth, G("M 151,124 C 151,133 142,133 140,128 M 151,124 C 151,133 160,133 162,128"));
            var whisker = new Pen(faceInk, 1.6);
            d.DrawLine(whisker, new Point(78, 116), new Point(96, 119));
            d.DrawLine(whisker, new Point(78, 128), new Point(96, 126));
            d.DrawLine(whisker, new Point(207, 119), new Point(225, 116));
            d.DrawLine(whisker, new Point(207, 126), new Point(225, 128));
            if (activity > 0)
            {
                Text(d, "♪", 241, 82 - Math.Sin(t * 9) * 3, 19, B("#B095DA"));
                Text(d, "·", 62, 92, 24, Pink);
            }
            if (sleeping)
            {
                double rise = (t % 3) / 3;
                d.PushOpacity(1 - rise * .8);
                Text(d, "z", 235 + rise * 8, 79 - rise * 12, 14, B("#B095DA"));
                Text(d, "z", 250 + rise * 10, 59 - rise * 16, 19, B("#B095DA"));
                Text(d, "Z", 267 + rise * 10, 35 - rise * 18, 23, B("#B095DA"));
                d.Pop();
            }
            d.Pop();
            // A miniature mechanical keyboard, drawn behind the tapping paws.
            d.DrawRoundedRectangle(B("#B7A6C9"), Outline, new Rect(45, 178, 213, 45), 12, 12);
            d.DrawRoundedRectangle(B("#E9E0F2"), null, new Rect(47, 173, 209, 42), 10, 10);
            for (int row = 0; row < 3; row++) for (int col = 0; col < 12; col++)
            {
                bool lit = (col < 6 ? l : r) > 3 && row == 1 && col == (alternate ? 3 : 8);
                d.DrawRoundedRectangle(lit ? Pink : White, null, new Rect(57 + col * 16, 179 + row * 10, 12, 6), 2, 2);
            }
            d.DrawRoundedRectangle(B("#D0BDD9"), null, new Rect(113, 202, 77, 5), 2, 2);
            Paw(d, 197, 165 + breath + r, fur);
            if (grooming)
            {
                // Lift a paw to the face and give it short, visible licks.
                double lick = Math.Max(0, Math.Sin(t * 10));
                Paw(d, 135, 147 + breath, fur);
                d.DrawRoundedRectangle(Pink, new Pen(Ink, 1.3), new Rect(141, 130 + breath, 8, 4 + lick * 9), 4, 4);
                d.DrawLine(new Pen(B("#D57B90"), 1), new Point(145, 133 + breath), new Point(145, 133 + breath + lick * 6));
            }
            else Paw(d, 105, 165 + breath + l, fur);
            // The pill also acts as a small drag handle and status indicator.
            d.DrawRoundedRectangle(B("#EE2C2636"), null, new Rect(77, 242, 148, 29), 14.5, 14.5);
            d.DrawEllipse(sleeping ? B("#D3BDD9") : B("#B9DDAC"), null, new Point(92, 256), 3, 3);
            string status = Paused ? "en pausa" : sleeping ? "soñando" : grooming ? "bañito" : drowsy ? "con sueño" : activity > 0 ? "tecleando" : "contigo";
            Text(d, "michi / " + status, 103, 248, 11, B("#FFF9F3"));
        }
        private double Kick(double age) { return !Paused && age >= 0 && age < .19 ? Math.Sin(age / .19 * Math.PI) * 16 : 0; }
        private void Eye(DrawingContext d, double x, double y, bool closed, Brush ink)
        {
            if (closed) { d.DrawGeometry(null, new Pen(ink, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, G(string.Format(CultureInfo.InvariantCulture, "M {0},{1} Q {2},{3} {4},{1}", x - 7, y, x, y + 5, x + 7))); return; }
            d.DrawEllipse(White, null, new Point(x, y), 12, 14);
            d.DrawEllipse(Ink, null, new Point(x + GazeX * 5, y + GazeY * 6), 6, 8);
            d.DrawEllipse(White, null, new Point(x + GazeX * 5 + 2, y + GazeY * 6 - 3), 2, 2.5);
        }
        private static void Paw(DrawingContext d, double x, double y, Brush fur)
        {
            d.DrawEllipse(fur, Outline, new Point(x, y), 22, 17);
            var pen = new Pen(Ink, 1.3);
            d.DrawLine(pen, new Point(x - 6, y + 8), new Point(x - 6, y + 13));
            d.DrawLine(pen, new Point(x + 3, y + 9), new Point(x + 3, y + 14));
        }
        private static void Text(DrawingContext d, string value, double x, double y, double size, Brush color)
        {
            d.DrawText(new FormattedText(value, CultureInfo.GetCultureInfo("es-CL"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, color, 1.0), new Point(x, y));
        }
    }

    internal sealed class PetWindow : Window
    {
        private readonly Preferences prefs;
        internal readonly CatCanvas Cat;
        internal readonly KeyboardPulse Keyboard;
        private readonly DispatcherTimer timer;
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayIcon;
        private readonly bool testing;
        private readonly Stopwatch session = Stopwatch.StartNew();
        private double idleOrigin;
        private bool paused, clickThrough;
        private IntPtr handle;
        private Point dragStart;
        private bool dragging;
        private bool disposed;
        internal PetWindow(bool selfTest)
        {
            testing = selfTest;
            prefs = testing ? new Preferences() : Preferences.Load();
            Title = "Michi · tu compañero de teclado";
            Width = 302 * prefs.Scale; Height = 282 * prefs.Scale;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = prefs.Topmost;
            Cat = new CatCanvas { Width = 302, Height = 282, Theme = prefs.Theme };
            Content = new Viewbox { Child = Cat, Stretch = Stretch.Uniform };
            Keyboard = new KeyboardPulse(Cat.Pulse);
            var work = SystemParameters.WorkArea;
            Left = double.IsNaN(prefs.X) ? work.Right - Width - 32 : prefs.X;
            Top = double.IsNaN(prefs.Y) ? work.Bottom - Height - 16 : prefs.Y;
            ConstrainPosition();
            Cat.ToolTip = "Arrástrame para moverme · clic derecho para opciones";
            MouseLeftButtonDown += BeginDrag;
            MouseMove += MoveDrag;
            MouseLeftButtonUp += delegate { EndDrag(); };
            LostMouseCapture += delegate { dragging = false; };
            MouseRightButtonUp += delegate { ShowMenu(); };
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                // WS_EX_NOACTIVATE keeps typing focus in the user's current app.
                Native.SetWindowLong(handle, -20, Native.GetWindowLong(handle, -20) | 0x08000000 | 0x80);
                HwndSource.FromHwnd(handle).AddHook(WindowMessages);
            };
            Loaded += delegate
            {
                try { Keyboard.Start(); }
                catch (Exception ex)
                {
                    if (testing) throw;
                    paused = Cat.Paused = true;
                    MessageBox.Show("No pude escuchar las pulsaciones. Puedes reintentar desde el menú.\n\n" + ex.Message, "Michi");
                }
                if (!testing) CreateTray();
            };
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += delegate
            {
                if (!paused && !dragging)
                {
                    // LastInputInfo covers keyboard, mouse movement, clicks and wheel
                    // across this Windows session, without reading input contents.
                    double idle;
                    if (Native.TryGetIdleSeconds(out idle)) Cat.SetIdleSeconds(Math.Min(idle, session.Elapsed.TotalSeconds - idleOrigin));
                    Native.POINT point;
                    if (Cat.Mood == CatMood.Awake && Native.GetCursorPos(out point))
                    {
                        var local = Cat.PointFromScreen(new Point(point.X, point.Y));
                        Cat.GazeX += (Math.Tanh((local.X - 151) / 180) - Cat.GazeX) * .18;
                        Cat.GazeY += (Math.Tanh((local.Y - 105) / 160) - Cat.GazeY) * .18;
                    }
                }
                Cat.InvalidateVisual();
            };
            timer.Start();
            Closed += delegate { Cleanup(); };
            SystemEventsSubscribe();
        }
        private void SystemEventsSubscribe() { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged; }
        private void DisplayChanged(object sender, EventArgs args) { Dispatcher.BeginInvoke(new Action(ConstrainPosition)); }
        private IntPtr WindowMessages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return (IntPtr)3; } // MA_NOACTIVATE
            return IntPtr.Zero;
        }
        private void ConstrainPosition()
        {
            var bounds = new Rect(Left, Top, Width, Height);
            bool visible = false;
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var transform = PresentationSource.FromVisual(this);
                var matrix = transform == null || transform.CompositionTarget == null ? Matrix.Identity : transform.CompositionTarget.TransformFromDevice;
                var a = screen.WorkingArea;
                var rect = new Rect(matrix.Transform(new Point(a.Left, a.Top)), matrix.Transform(new Point(a.Right, a.Bottom)));
                var overlap = Rect.Intersect(bounds, rect);
                if (!overlap.IsEmpty && overlap.Width >= Math.Min(Width, 80) && overlap.Height >= Math.Min(Height, 80)) visible = true;
            }
            if (!visible || double.IsInfinity(Left) || double.IsInfinity(Top))
            { Left = SystemParameters.WorkArea.Right - Width - 24; Top = SystemParameters.WorkArea.Bottom - Height - 16; }
        }
        private void BeginDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { TogglePause(); return; }
            dragStart = e.GetPosition(this); dragging = true; CaptureMouse(); e.Handled = true;
        }
        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!dragging || e.LeftButton != MouseButtonState.Pressed) return;
            var current = e.GetPosition(this); Left += current.X - dragStart.X; Top += current.Y - dragStart.Y;
        }
        private void EndDrag() { if (!dragging) return; dragging = false; ReleaseMouseCapture(); Save(); }
        internal void TogglePause()
        {
            if (paused)
            {
                try { Keyboard.Start(); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "No se pudo reanudar Michi"); return; }
            }
            else Keyboard.Dispose();
            paused = !paused; Cat.Paused = paused; Cat.ResetPose();
            idleOrigin = session.Elapsed.TotalSeconds;
            if (tray != null) tray.Text = paused ? "Michi · en pausa" : "Michi · escuchando pulsaciones";
        }
        private void SetClickThrough(bool enabled)
        {
            clickThrough = enabled;
            int style = Native.GetWindowLong(handle, -20);
            Native.SetWindowLong(handle, -20, enabled ? style | 0x20 : style & ~0x20);
        }
        private MenuItem Item(string text, Action action, bool check)
        {
            var item = new MenuItem { Header = text, IsChecked = check };
            item.Click += delegate { action(); };
            return item;
        }
        private void ShowMenu()
        {
            var menu = new ContextMenu { FontFamily = new FontFamily("Segoe UI"), FontSize = 13, MinWidth = 230 };
            menu.Items.Add(new MenuItem { Header = "MICHI · compañero de escritorio", IsEnabled = false });
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(paused ? "Despertar" : "Tomar una siesta", TogglePause, paused));
            var sizes = new MenuItem { Header = "Tamaño" };
            foreach (double factor in new[] { .75, 1.0, 1.25, 1.5 })
            {
                double scale = factor;
                sizes.Items.Add(Item((scale * 100).ToString("0") + " %", delegate { prefs.Scale = scale; Width = 302 * scale; Height = 282 * scale; ConstrainPosition(); Save(); }, Math.Abs(prefs.Scale - scale) < .01));
            }
            menu.Items.Add(sizes);
            var colors = new MenuItem { Header = "Pelaje" };
            string[] names = { "Vainilla", "Lavanda", "Medianoche" };
            for (int i = 0; i < names.Length; i++)
            {
                int theme = i;
                colors.Items.Add(Item(names[i], delegate { Cat.Theme = prefs.Theme = theme; Save(); }, prefs.Theme == i));
            }
            menu.Items.Add(colors);
            menu.Items.Add(Item("Siempre visible", delegate { Topmost = prefs.Topmost = !Topmost; Save(); }, Topmost));
            menu.Items.Add(Item("Dejar pasar los clics", delegate { SetClickThrough(!clickThrough); }, clickThrough));
            menu.Items.Add(Item("Volver a la esquina", delegate { SetClickThrough(false); Left = SystemParameters.WorkArea.Right - Width - 32; Top = SystemParameters.WorkArea.Bottom - Height - 16; Save(); }, false));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Acerca de Michi", delegate { MessageBox.Show("Michi 0.1.0\n\nMueve las patitas al detectar pulsaciones y mira hacia el cursor.\nSin actividad: se asea a los 12 segundos y se duerme al minuto.\nDespierta con el teclado o el mouse.\n\nArrastra para mover · doble clic para pausar.\nEl icono junto al reloj siempre permite abrir este menú.\n\nNo lee letras, no guarda pulsaciones y no usa internet.\nSolo guarda posición, tamaño y apariencia.\n\nNo recibe teclas en la pantalla de bloqueo ni en cuadros de seguridad de Windows.", "Hola, soy Michi", MessageBoxButton.OK, MessageBoxImage.Information); }, false));
            menu.Items.Add(Item("Salir", Close, false));
            menu.Closed += delegate { ContextMenu = null; };
            ContextMenu = menu;
            menu.PlacementTarget = this;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
        private void CreateTray()
        {
            using (var bitmap = new System.Drawing.Bitmap(32, 32))
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 240, 216)))
                {
                    g.FillPolygon(brush, new[] { new System.Drawing.Point(4, 17), new System.Drawing.Point(4, 3), new System.Drawing.Point(14, 10), new System.Drawing.Point(20, 10), new System.Drawing.Point(28, 3), new System.Drawing.Point(29, 20) });
                    g.FillEllipse(brush, 3, 9, 27, 21);
                }
                g.FillEllipse(System.Drawing.Brushes.Black, 9, 16, 3, 5); g.FillEllipse(System.Drawing.Brushes.Black, 21, 16, 3, 5);
                var iconHandle = bitmap.GetHicon();
                using (var borrowed = System.Drawing.Icon.FromHandle(iconHandle)) trayIcon = (System.Drawing.Icon)borrowed.Clone();
                Native.DestroyIcon(iconHandle);
            }
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "Michi · escuchando pulsaciones", Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs args) { Dispatcher.BeginInvoke(new Action(ShowMenu)); };
        }
        private void Save() { if (!testing) { prefs.X = Left; prefs.Y = Top; prefs.Save(); } }
        private void Cleanup()
        {
            if (disposed) return; disposed = true;
            timer.Stop(); Keyboard.Dispose(); Save();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--logic-test") return RunLogicTests(args.Length > 1 ? args[1] : "artifacts");
            bool test = args.Length > 0 && args[0] == "--self-test";
            using (var singleton = new Mutex(true, "Local\\MichiDesktop.Pet", out created))
            {
                if (!created && !test) { MessageBox.Show("Michi ya está abierto. Busca su carita en los iconos junto al reloj.", "Michi"); return 0; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var window = new PetWindow(test);
                if (test) window.Loaded += delegate { RunTest(window, args.Length > 1 ? args[1] : "artifacts"); };
                app.Run(window);
                return testExit;
            }
        }
        private static bool created;
        private static int testExit;
        private static void RunTest(PetWindow window, string directory)
        {
            int stage = 0, count = 0;
            var log = new System.Collections.Generic.List<string>();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            timer.Tick += delegate
            {
                try
                {
                    if (stage == 0)
                    {
                        Require(window.Keyboard.Active, "Hook instalado");
                        Native.POINT point; Require(Native.GetCursorPos(out point), "Cursor accesible");
                        double idle; Require(Native.TryGetIdleSeconds(out idle) && idle >= 0, "Inactividad de la sesión accesible");
                        int style = Native.GetWindowLong(new WindowInteropHelper(window).Handle, -20);
                        Require((style & 0x08000000) != 0, "Ventana no roba el foco");
                        SendTestPulse();
                    }
                    else if (stage == 1)
                    {
                        Require(window.Cat.PulseCount > 0, "Pulsación global recibida");
                        count = window.Cat.PulseCount;
                        window.TogglePause();
                        Require(!window.Keyboard.Active, "Pausa desinstala hook");
                        SendTestPulse();
                    }
                    else if (stage == 2)
                    {
                        Require(window.Cat.PulseCount == count, "Sin reacciones durante pausa");
                        window.TogglePause(); SendTestPulse();
                    }
                    else
                    {
                        Require(window.Cat.PulseCount > count, "Reanudar vuelve a recibir pulsaciones");
                        Directory.CreateDirectory(directory);
                        window.Cat.ResetPose();
                        for (int theme = 0; theme < 3; theme++)
                        {
                            window.Cat.Theme = theme;
                            RenderPreview(window.Cat, Path.Combine(directory, "michi-" + theme + ".png"));
                        }
                        log.Add("OK: renderizados los tres pelajes a 2x");
                        window.Cat.Theme = 0;
                        window.Cat.SetIdleSeconds(15);
                        RenderPreview(window.Cat, Path.Combine(directory, "grooming.png"));
                        window.Cat.SetIdleSeconds(48);
                        RenderPreview(window.Cat, Path.Combine(directory, "drowsy.png"));
                        window.Cat.SetIdleSeconds(65);
                        RenderPreview(window.Cat, Path.Combine(directory, "sleeping.png"));
                        log.Add("OK: renderizados aseo, somnolencia y sueño");
                        File.WriteAllLines(Path.Combine(directory, "self-test.txt"), log);
                        timer.Stop(); window.Close(); return;
                    }
                    stage++;
                }
                catch (Exception ex)
                {
                    testExit = 1; Directory.CreateDirectory(directory); log.Add("ERROR: " + ex);
                    File.WriteAllLines(Path.Combine(directory, "self-test.txt"), log); timer.Stop(); window.Close();
                }
            };
            testLog = log;
            timer.Start();
        }
        private static System.Collections.Generic.List<string> testLog;
        private static void Require(bool condition, string name) { if (!condition) throw new Exception(name); testLog.Add("OK: " + name); }
        private static void RenderPreview(CatCanvas cat, string path)
        {
            cat.InvalidateVisual(); cat.UpdateLayout();
            var image = new RenderTargetBitmap(604, 564, 192, 192, PixelFormats.Pbgra32);
            image.Render(cat);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(path)) png.Save(stream);
        }
        private static int RunLogicTests(string directory)
        {
            testLog = new System.Collections.Generic.List<string>();
            try
            {
                var cat = new CatCanvas();
                double[] boundaries = { 0, 11.99, 12, 18.99, 19, 33.99, 34, 40.99, 41, 44.99, 45, 59.99, 60, 3600 };
                CatMood[] expected = { CatMood.Awake, CatMood.Awake, CatMood.Grooming, CatMood.Grooming, CatMood.Awake, CatMood.Awake, CatMood.Grooming, CatMood.Grooming, CatMood.Awake, CatMood.Awake, CatMood.Drowsy, CatMood.Drowsy, CatMood.Sleeping, CatMood.Sleeping };
                for (int i = 0; i < boundaries.Length; i++)
                {
                    cat.SetIdleSeconds(boundaries[i]);
                    Require(cat.Mood == expected[i], "Estado a los " + boundaries[i].ToString(CultureInfo.InvariantCulture) + " s: " + expected[i]);
                }
                cat.Pulse();
                Require(cat.Mood == CatMood.Awake && cat.IdleSeconds == 0 && cat.PulseCount == 1, "Teclado despierta y anima la patita");
                cat.SetIdleSeconds(65); cat.SetIdleSeconds(0);
                Require(cat.Mood == CatMood.Awake, "Actividad del mouse despierta");
                cat.Paused = true; cat.Pulse();
                Require(cat.Mood == CatMood.Sleeping && cat.PulseCount == 1, "Pausa manual no despierta con teclas");
                cat.Paused = false; cat.ResetPose();
                Require(cat.Mood == CatMood.Awake && cat.IdleSeconds == 0, "Reanudar reinicia la espera");
                cat.SetIdleSeconds(-2);
                Require(cat.IdleSeconds == 0, "Inactividad negativa se limita a cero");
            }
            catch (Exception ex) { testLog.Add("ERROR: " + ex); testExit = 1; }
            Directory.CreateDirectory(directory);
            File.WriteAllLines(Path.Combine(directory, "logic-test.txt"), testLog);
            return testExit;
        }
        private static void SendTestPulse()
        {
            // F24 has no text representation. Only used by the explicit self-test.
            var inputs = new Native.INPUT[2];
            inputs[0].Type = inputs[1].Type = 1;
            inputs[0].Data.Keyboard.Key = inputs[1].Data.Keyboard.Key = 0x87;
            inputs[1].Data.Keyboard.Flags = 2;
            if (Native.SendInput(2, inputs, Marshal.SizeOf(typeof(Native.INPUT))) != 2) throw new Exception("SendInput falló");
        }
    }
}
