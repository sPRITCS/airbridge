// Tray.cs: the system tray icon and its dark menu. WPF has no tray icon, so this one
// comes from Windows Forms (kept in its own file so the two frameworks' names don't clash).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AirBridge
{
    sealed class TrayIcon : IDisposable
    {
        readonly PhoneBridge bridge;
        readonly Func<bool> windowVisible;
        readonly NotifyIcon icon;
        readonly ToolStripMenuItem statusItem, connectItem, startupItem;
        BridgeState lastState;
        bool toldAboutTray;

        public event EventHandler OpenRequested;
        public event EventHandler GuideRequested;
        public event EventHandler QuitRequested;
        public event EventHandler StartupChanged;

        public TrayIcon(PhoneBridge bridge, Func<bool> windowVisible)
        {
            this.bridge = bridge;
            this.windowVisible = windowVisible;

            var menu = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                Font = new Font("Segoe UI", 9.5f),
                ShowImageMargin = true,
                Padding = new Padding(2, 4, 2, 4),
            };
            statusItem = new ToolStripMenuItem("") { Enabled = false };
            connectItem = new ToolStripMenuItem("Connect", null, (s, e) => bridge.SetEnabled(!bridge.Enabled));
            startupItem = new ToolStripMenuItem("Start with Windows", null, (s, e) =>
            {
                Startup.Set(!Startup.IsEnabled());
                Raise(StartupChanged);
            });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Open AirBridge", null, (s, e) => Raise(OpenRequested)) { Font = new Font("Segoe UI Semibold", 9.5f) });
            menu.Items.Add(connectItem);
            menu.Items.Add(new ToolStripMenuItem("Setup guide", null, (s, e) => Raise(GuideRequested)));
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Quit AirBridge", null, (s, e) => Raise(QuitRequested)));
            menu.Opening += (s, e) => startupItem.Checked = Startup.IsEnabled();
            foreach (ToolStripItem item in menu.Items) item.Padding = new Padding(4, 3, 4, 3);

            icon = new NotifyIcon { Icon = Icons.For(BridgeState.Off), Text = "AirBridge", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Raise(OpenRequested); };
            icon.BalloonTipClicked += (s, e) => Raise(OpenRequested);

            lastState = bridge.State;
            bridge.Changed += OnBridgeChanged;
            OnBridgeChanged(this, EventArgs.Empty);
        }

        void OnBridgeChanged(object sender, EventArgs e)
        {
            var state = bridge.State;
            icon.Icon = Icons.For(state);
            string tip = "AirBridge: " + bridge.Summary;
            icon.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
            statusItem.Text = bridge.Summary;
            connectItem.Text = bridge.Enabled && bridge.Selected != null ? "Disconnect" : "Connect";
            connectItem.Enabled = bridge.Selected != null;

            // Only speak up from the tray when the window isn't open.
            if (!windowVisible())
            {
                bool wasLinked = lastState == BridgeState.Connected || lastState == BridgeState.Playing;
                bool isLinked = state == BridgeState.Connected || state == BridgeState.Playing;
                if (isLinked && !wasLinked && bridge.Selected != null)
                    icon.ShowBalloonTip(3000, "Connected to " + bridge.Selected.Name, "Play something on your phone to hear it here.", ToolTipIcon.None);
                else if (wasLinked && state == BridgeState.Searching)
                    icon.ShowBalloonTip(3000, "Phone disconnected", "AirBridge will reconnect when the phone is back in range.", ToolTipIcon.None);
            }
            lastState = state;
        }

        public void TellAboutTray()
        {
            if (toldAboutTray) return;
            toldAboutTray = true;
            icon.ShowBalloonTip(4000, "AirBridge is still running",
                "It keeps your phone connected from the system tray. Click the icon to open it, or right-click to quit.",
                ToolTipIcon.None);
        }

        void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }
    }

    // Dark colours for the tray menu, to match the app.
    sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        static readonly Color Back = Color.FromArgb(0x20, 0x21, 0x23);
        static readonly Color Hover = Color.FromArgb(0x2E, 0x2F, 0x32);
        static readonly Color Line = Color.FromArgb(0x34, 0x35, 0x38);
        static readonly Color TextColor = Color.FromArgb(0xF2, 0xF2, 0xF2);
        static readonly Color Dim = Color.FromArgb(0x9E, 0x9E, 0xA2);
        static readonly Color Accent = Color.FromArgb(0xF2, 0xF2, 0xF2);

        public DarkMenuRenderer() : base(new Palette()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? TextColor : Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Accent, 2f))
            {
                e.Graphics.DrawLines(pen, new[]
                {
                    new PointF(r.Left + r.Width * 0.22f, r.Top + r.Height * 0.52f),
                    new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.72f),
                    new PointF(r.Left + r.Width * 0.78f, r.Top + r.Height * 0.30f),
                });
            }
        }

        sealed class Palette : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Back; } }
            public override Color ImageMarginGradientBegin { get { return Back; } }
            public override Color ImageMarginGradientMiddle { get { return Back; } }
            public override Color ImageMarginGradientEnd { get { return Back; } }
            public override Color MenuBorder { get { return Line; } }
            public override Color MenuItemBorder { get { return Hover; } }
            public override Color MenuItemSelected { get { return Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
            public override Color SeparatorDark { get { return Line; } }
            public override Color SeparatorLight { get { return Back; } }
            public override Color CheckBackground { get { return Back; } }
            public override Color CheckSelectedBackground { get { return Hover; } }
            public override Color CheckPressedBackground { get { return Hover; } }
        }
    }
}
