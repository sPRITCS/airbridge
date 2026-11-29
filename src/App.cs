// App.cs: starts AirBridge and keeps a single copy running.
//
//   AirBridge.exe                  open the window (and the setup guide on first run)
//   AirBridge.exe --tray           start hidden in the tray (used for "start with Windows")
//   AirBridge.exe --write-icon F   write the app icon to F (used by the build)
//   AirBridge.exe --screenshots D  save pictures of every screen to folder D, then exit
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AirBridge
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            int at = Array.IndexOf(args, "--write-icon");
            if (at >= 0 && at + 1 < args.Length) { Icons.WriteIcoFile(args[at + 1]); return; }

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Install(app);

            at = Array.IndexOf(args, "--screenshots");
            if (at >= 0 && at + 1 < args.Length) { Screenshots.Save(args[at + 1]); return; }

            if (args.Contains("--quit")) { QuitRunningCopy(); return; }

            bool firstCopy;
            using (var mutex = new Mutex(true, @"Local\AirBridge.SingleInstance", out firstCopy))
            {
                if (!firstCopy)
                {
                    // Already running: ask that copy to show its window.
                    try { EventWaitHandle.OpenExisting(AppController.ShowSignalName).Set(); } catch { }
                    return;
                }
                Settings.Load();
                System.Windows.Forms.Application.EnableVisualStyles();
                var controller = new AppController(args.Contains("--tray"));
                app.Run();
                GC.KeepAlive(controller);
            }
        }

        // Used by the uninstaller: ask a running AirBridge to quit, and wait (up to
        // 5 s) until it has, so its files can be removed.
        static void QuitRunningCopy()
        {
            try { EventWaitHandle.OpenExisting(AppController.QuitSignalName).Set(); }
            catch { return; }   // not running
            try
            {
                using (var running = Mutex.OpenExisting(@"Local\AirBridge.SingleInstance"))
                {
                    if (running.WaitOne(5000)) running.ReleaseMutex();
                }
            }
            catch (AbandonedMutexException) { }   // it exited without releasing: fine
            catch { }
        }
    }

    sealed class AppController
    {
        public const string ShowSignalName = @"Local\AirBridge.Show";
        public const string QuitSignalName = @"Local\AirBridge.Quit";

        readonly PhoneBridge bridge;
        readonly MainWindow window;
        readonly TrayIcon tray;
        readonly EventWaitHandle showSignal, quitSignal;

        public AppController(bool startHidden)
        {
            bridge = new PhoneBridge(Settings.PhoneId, Settings.AutoConnect || !Settings.SetupDone);
            window = new MainWindow(bridge, false);
            tray = new TrayIcon(bridge, () => window.IsVisible);

            window.QuitRequested += (s, e) => Quit();
            window.HiddenToTray += (s, e) => tray.TellAboutTray();
            tray.OpenRequested += (s, e) => window.Reveal();
            tray.GuideRequested += (s, e) => { window.ShowSetup(window.IsVisible); window.Reveal(); };
            tray.QuitRequested += (s, e) => Quit();
            tray.StartupChanged += (s, e) => window.Home.RefreshStartup();

            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
            ThreadPool.RegisterWaitForSingleObject(showSignal,
                (state, timedOut) => window.Dispatcher.BeginInvoke(new Action(window.Reveal)), null, Timeout.Infinite, false);
            quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, QuitSignalName);
            ThreadPool.RegisterWaitForSingleObject(quitSignal,
                (state, timedOut) => window.Dispatcher.BeginInvoke(new Action(Quit)), null, Timeout.Infinite, true);

            Startup.RefreshPath();
            bridge.Start();

            if (!Settings.SetupDone)
            {
                window.ShowSetup(false);
                window.Reveal();
            }
            else if (!startHidden)
            {
                window.Reveal();
            }
        }

        void Quit()
        {
            bridge.Dispose();
            tray.Dispose();
            window.CloseForGood();
            Application.Current.Shutdown();
        }
    }

    // Renders every screen to PNG files, with made-up example data, for checking the design.
    // (The real window has a blurred-desktop backdrop that a rendering like this can't show.)
    static class Screenshots
    {
        public static void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            PhoneBridge.PcName = "MY-PC";   // keep the real computer name out of shared pictures
            var bridge = new PhoneBridge("", true);
            var window = new MainWindow(bridge, true);
            // Shown far off-screen so animations (toggle knobs, selected chips) can settle.
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.Top = -20000;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.Show();
            string[] phone = { "Alex’s iPhone" };
            string[] none = new string[0];
            const string headphones = "Headphones (AirPods Pro)";

            Shot(window, () => { window.ShowHome(false); bridge.Preview(BridgeState.Playing, phone, headphones, true); }, folder, "home-playing");
            Shot(window, () => bridge.Preview(BridgeState.Connected, phone, headphones, false), folder, "home-connected");
            Shot(window, () => bridge.Preview(BridgeState.Searching, phone, headphones, false), folder, "home-searching");
            Shot(window, () => bridge.Preview(BridgeState.NoPhone, none, headphones, false), folder, "home-nophone");
            for (int i = 0; i < 4; i++)
            {
                int page = i;
                Shot(window, () =>
                {
                    bridge.Preview(page == 3 ? BridgeState.Playing : BridgeState.Connected, page >= 2 ? phone : none, headphones, true);
                    window.ShowSetup(false);
                    window.Setup.ShowPage(page, false);
                }, folder, "setup-" + (i + 1));
            }
        }

        static void Shot(MainWindow window, Action prepare, string folder, string name)
        {
            prepare();
            Settle(900);
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(MainWindow.W, MainWindow.H));
            root.Arrange(new Rect(0, 0, MainWindow.W, MainWindow.H));
            root.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)(MainWindow.W * 1.5), (int)(MainWindow.H * 1.5), 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(folder, name + ".png"))) png.Save(file);
        }

        // Lets the dispatcher run (layout, rendering, animations) for a while.
        static void Settle(int ms)
        {
            var until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Thread.Sleep(15);
            }
        }
    }
}
