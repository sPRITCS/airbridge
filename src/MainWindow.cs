// MainWindow.cs: the window that holds the home screen and the setup guide.
//
// On Windows 11 it uses the system's Mica material, like the Settings app, with a dark
// wash on top. Windows 10 gets a plain dark background.
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace AirBridge
{
    sealed class MainWindow : Window
    {
        public const double W = 440, H = 596;
        static readonly Color Solid = Color.FromRgb(0x18, 0x19, 0x1B);

        readonly PhoneBridge bridge;
        readonly bool wantBackdrop;
        readonly Grid root = new Grid();
        readonly Border wash = new Border();
        readonly Grid stage = new Grid { Margin = new Thickness(24, 46, 24, 22) };
        readonly TranslateTransform stageShift = new TranslateTransform();
        readonly HomeView home;
        readonly SetupView setup;
        FrameworkElement current;
        bool quitting, hiding;

        public event EventHandler QuitRequested;
        public event EventHandler HiddenToTray;

        public HomeView Home { get { return home; } }
        public SetupView Setup { get { return setup; } }

        public MainWindow(PhoneBridge bridge, bool screenshotMode)
        {
            this.bridge = bridge;
            wantBackdrop = !screenshotMode && Dwm.SupportsBackdrop;

            Title = "AirBridge";
            Width = W;
            Height = H;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = (FontFamily)Application.Current.Resources["Ui"];
            Background = wantBackdrop ? Brushes.Transparent : new SolidColorBrush(Solid);
            wash.Background = wantBackdrop ? new SolidColorBrush(Color.FromArgb(0x8C, 0x10, 0x11, 0x13)) : new SolidColorBrush(Solid);

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 40,
                GlassFrameThickness = wantBackdrop ? new Thickness(-1) : new Thickness(0),
                ResizeBorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false,
            });

            root.Children.Add(wash);
            root.Children.Add(BuildTitleBar());

            home = new HomeView(bridge);
            home.GuideRequested += (s, e) => ShowSetup(true);
            home.QuitRequested += (s, e) => Raise(QuitRequested);
            setup = new SetupView(bridge);
            setup.Finished += (s, e) => { home.RefreshStartup(); ShowHome(true); };
            setup.Visibility = Visibility.Collapsed;
            stage.Children.Add(home);
            stage.Children.Add(setup);
            stage.RenderTransform = stageShift;
            root.Children.Add(stage);
            current = home;
            Content = root;

            IsVisibleChanged += (s, e) => { if (IsVisible) OnShown(); else StopMotion(); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Dwm.Set(hwnd, Dwm.ImmersiveDarkMode, 1);
            Dwm.Set(hwnd, Dwm.CornerPreference, Dwm.Round);
            User32.HideSystemCaptionButtons(hwnd);
            if (!wantBackdrop) return;

            HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;
            if (!Dwm.Set(hwnd, Dwm.SystemBackdropType, Dwm.Mica))
            {
                WindowChrome.GetWindowChrome(this).GlassFrameThickness = new Thickness(0);
                Background = new SolidColorBrush(Solid);
                wash.Background = new SolidColorBrush(Solid);
            }
        }

        FrameworkElement BuildTitleBar()
        {
            var bar = new Grid { Height = 40, VerticalAlignment = VerticalAlignment.Top };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new LogoMark(16, false));
            brand.Children.Add(new TextBlock
            {
                Text = "AirBridge",
                Margin = new Thickness(9, 0, 0, 1),
                FontSize = 12,
                Foreground = Parts.Resource("SecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            bar.Children.Add(brand);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            var minimize = new Button { Content = "", Style = Parts.Style("ChromeButton") };
            minimize.Click += (s, e) => WindowState = WindowState.Minimized;
            var close = new Button { Content = "", Style = Parts.Style("CloseButton") };
            close.Click += (s, e) => Close();
            WindowChrome.SetIsHitTestVisibleInChrome(minimize, true);
            WindowChrome.SetIsHitTestVisibleInChrome(close, true);
            buttons.Children.Add(minimize);
            buttons.Children.Add(close);
            bar.Children.Add(buttons);
            return bar;
        }

        // ------------------------------------------------------------------ views

        public void ShowHome(bool animate) { SwitchTo(home, animate); }

        public void ShowSetup(bool animate)
        {
            setup.ShowPage(0, false);
            SwitchTo(setup, animate);
        }

        void SwitchTo(FrameworkElement view, bool animate)
        {
            if (view == current) return;
            var old = current;
            current = view;
            view.Visibility = Visibility.Visible;
            if (!animate || !IsVisible)
            {
                old.Visibility = Visibility.Collapsed;
                view.BeginAnimation(OpacityProperty, null);
                view.Opacity = 1;
                return;
            }
            var fadeOut = Theme.To(0, 120);
            fadeOut.Completed += (s, e) => { if (current != old) old.Visibility = Visibility.Collapsed; };
            old.BeginAnimation(OpacityProperty, fadeOut);
            var shift = new TranslateTransform(0, 8);
            view.RenderTransform = shift;
            view.Opacity = 0;
            var fadeIn = Theme.To(1, 240);
            fadeIn.BeginTime = TimeSpan.FromMilliseconds(100);
            view.BeginAnimation(OpacityProperty, fadeIn);
            var rise = Theme.FromTo(8, 0, 280);
            rise.BeginTime = TimeSpan.FromMilliseconds(100);
            shift.BeginAnimation(TranslateTransform.YProperty, rise);
        }

        // ------------------------------------------------------------------ showing and hiding

        void OnShown()
        {
            stage.Opacity = 0;
            stage.BeginAnimation(OpacityProperty, Theme.To(1, 260));
            stageShift.BeginAnimation(TranslateTransform.YProperty, Theme.FromTo(8, 0, 320));
            home.StartMotion();
            setup.StartMotion();
        }

        void StopMotion()
        {
            home.StopMotion();
            setup.StopMotion();
        }

        public void Reveal()
        {
            if (hiding)
            {
                // Asked to show again while fading out to the tray: cancel the hide.
                hiding = false;
                stage.BeginAnimation(OpacityProperty, Theme.To(1, 150));
            }
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            bridge.CheckSoon();   // the user may be back from Bluetooth settings
        }

        // Closing the window just tucks AirBridge into the tray.
        protected override void OnClosing(CancelEventArgs e)
        {
            if (quitting) { base.OnClosing(e); return; }
            e.Cancel = true;
            hiding = true;
            var fade = Theme.To(0, 120);
            fade.Completed += (s, a) =>
            {
                if (!hiding) return;
                hiding = false;
                Hide();
                Raise(HiddenToTray);
            };
            stage.BeginAnimation(OpacityProperty, fade);
        }

        public void CloseForGood()
        {
            quitting = true;
            Close();
        }

        void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
