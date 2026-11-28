// PhoneBridge.cs: keeps this PC connected to the phone as its Bluetooth speaker.
//
// Windows' AudioPlaybackConnection API makes the PC an A2DP sink for a paired phone. Once
// the connection is open, Windows plays the phone's audio on the default output and mixes
// it with the PC's own sound. Everything here runs on the UI thread, driven by a timer.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Devices;

namespace AirBridge
{
    enum BridgeState { NoPhone, Off, Searching, Connected, Playing }

    sealed class Phone
    {
        public string Id;
        public string Name;
        public override string ToString() { return Name; }
    }

    sealed class PhoneBridge : IDisposable
    {
        // This PC's Bluetooth name. (Screenshots swap in a made-up one.)
        public static string PcName = Environment.MachineName;

        public event EventHandler Changed;

        public List<Phone> Phones { get; private set; }
        public Phone Selected { get; private set; }
        public BridgeState State { get; private set; }
        public bool Enabled { get; private set; }
        public string OutputName { get; private set; }
        public string Headline { get; private set; }
        public string Detail { get; private set; }

        readonly DispatcherTimer timer = new DispatcherTimer();
        AudioPlaybackConnection connection;
        string connectionPhoneId;
        string preferredId;
        string lastProblem;
        bool busy, wasOpen, heardSound, preview;
        DateTime connectedAt, lastSound, nextOpen, nextPhoneScan, nextOutputCheck;

        public PhoneBridge(string preferredPhoneId, bool enabled)
        {
            preferredId = preferredPhoneId;
            Enabled = enabled;
            Phones = new List<Phone>();
            OutputName = "";
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += async (s, e) => await Tick();
            Describe();
        }

        public void Start()
        {
            timer.Start();
            var first = Tick();
        }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            if (!on) CloseConnection();
            nextOpen = DateTime.MinValue;
            Describe();
        }

        public void Select(Phone phone)
        {
            if (phone == null || (Selected != null && Selected.Id == phone.Id)) return;
            preferredId = phone.Id;
            Selected = phone;
            CloseConnection();
            nextOpen = DateTime.MinValue;
            Describe();
        }

        // Look again right away, e.g. after the user comes back from Bluetooth settings.
        public void CheckSoon()
        {
            nextPhoneScan = DateTime.MinValue;
            nextOutputCheck = DateTime.MinValue;
        }

        // The refresh button: drop the link, look at phones and the output again, and
        // reconnect straight away. Fixes a link that's stuck searching or connected but silent.
        public void Refresh()
        {
            CloseConnection();
            lastProblem = null;
            nextOpen = DateTime.MinValue;
            CheckSoon();
            if (Enabled && Selected != null) State = BridgeState.Searching;
            Describe();
            var now = Tick();
        }

        async Task Tick()
        {
            if (busy || preview) return;
            busy = true;
            try
            {
                DateTime now = DateTime.Now;
                if (now >= nextPhoneScan)
                {
                    nextPhoneScan = now.AddSeconds(4);
                    await ScanPhones();
                }
                if (now >= nextOutputCheck)
                {
                    nextOutputCheck = now.AddSeconds(3);
                    await CheckOutput();
                }
                await Step();
            }
            catch (Exception ex)
            {
                lastProblem = "Something went wrong (" + ex.Message + "). Trying again.";
                CloseConnection();
                nextOpen = DateTime.Now.AddSeconds(5);
            }
            finally
            {
                busy = false;
                Describe();
            }
        }

        async Task ScanPhones()
        {
            var found = await WinRt.AsTask(DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector()));
            Phones = found.Select(d => new Phone { Id = d.Id, Name = d.Name }).ToList();

            bool stillThere = Selected != null && Phones.Any(p => p.Id == Selected.Id);
            if (!stillThere)
            {
                Selected = Phones.FirstOrDefault(p => p.Id == preferredId) ?? Phones.FirstOrDefault();
            }
            else
            {
                Selected = Phones.First(p => p.Id == Selected.Id);   // picks up a renamed phone
            }
        }

        async Task CheckOutput()
        {
            string id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
            if (string.IsNullOrEmpty(id))
            {
                OutputName = "";
                return;
            }
            var info = await WinRt.AsTask(DeviceInformation.CreateFromIdAsync(id));
            OutputName = info.Name;
        }

        async Task Step()
        {
            if (Selected == null) { CloseConnection(); State = BridgeState.NoPhone; return; }
            if (!Enabled) { CloseConnection(); State = BridgeState.Off; return; }

            if (connection == null || connectionPhoneId != Selected.Id)
            {
                CloseConnection();
                var created = AudioPlaybackConnection.TryCreateFromId(Selected.Id);
                if (created == null)
                {
                    lastProblem = "Windows couldn't set up audio for this phone. Try pairing it again.";
                    State = BridgeState.Searching;
                    return;
                }
                connection = created;
                connectionPhoneId = Selected.Id;
                await WinRt.AsTask(created.StartAsync());
            }

            if (connection.State == AudioPlaybackConnectionState.Opened)
            {
                MarkOpen();
                bool playing = CoreAudio.PhoneIsPlaying();
                if (playing)
                {
                    heardSound = true;
                    lastSound = DateTime.Now;
                }
                // Short gaps (between videos, skipping a song) shouldn't flip the whole UI to
                // "Connected" and back, so stay "Playing" until it's been quiet a moment.
                bool recent = State == BridgeState.Playing && (DateTime.Now - lastSound).TotalSeconds < 2.5;
                State = playing || recent ? BridgeState.Playing : BridgeState.Connected;
                return;
            }

            wasOpen = false;
            State = BridgeState.Searching;
            if (DateTime.Now < nextOpen) return;

            var attempt = connection;
            var result = await WinRt.AsTask(attempt.OpenAsync());
            nextOpen = DateTime.Now.AddSeconds(5);
            if (attempt != connection) return;   // the user switched phones or disconnected meanwhile

            if (result.Status == AudioPlaybackConnectionOpenResultStatus.Success)
            {
                MarkOpen();
                State = BridgeState.Connected;
            }
            else
            {
                lastProblem = Explain(result.Status);
            }
        }

        void MarkOpen()
        {
            if (wasOpen) return;
            wasOpen = true;
            heardSound = false;
            lastProblem = null;
            connectedAt = DateTime.Now;
        }

        string Explain(AudioPlaybackConnectionOpenResultStatus status)
        {
            string phone = Selected.Name;
            switch (status)
            {
                case AudioPlaybackConnectionOpenResultStatus.RequestTimedOut:
                    return "Can't reach " + phone + ". Check that its Bluetooth is on and it's nearby.";
                case AudioPlaybackConnectionOpenResultStatus.DeniedBySystem:
                    return "Windows blocked the connection. Check that Bluetooth is on.";
                default:
                    return phone + " isn't connected yet. On the phone, open Bluetooth settings and tap " + PcName + ".";
            }
        }

        // A one-line summary, for the tray icon's tooltip and menu.
        public string Summary { get; private set; }

        void Describe()
        {
            string phone = Selected != null ? Selected.Name : "your phone";
            switch (State)
            {
                case BridgeState.NoPhone:
                    Headline = "No phone";
                    Detail = "Pair your phone with this PC in Bluetooth settings.";
                    Summary = "No phone paired";
                    break;
                case BridgeState.Off:
                    Headline = "Off";
                    Detail = "Connect to hear " + phone + " through this PC.";
                    Summary = "Off";
                    break;
                case BridgeState.Searching:
                    Headline = "Searching";
                    Detail = lastProblem ?? "Looking for " + phone + ". Check that its Bluetooth is on and it's nearby.";
                    Summary = "Looking for " + phone;
                    break;
                case BridgeState.Connected:
                    Headline = "Connected";
                    if (heardSound)
                        Detail = "Paused on " + phone + ".";
                    else if ((DateTime.Now - connectedAt).TotalSeconds > 8)
                        Detail = "Nothing playing yet. If the sound stays on the phone, choose " + PcName + " as its audio output.";
                    else
                        Detail = "Waiting for audio from " + phone + ".";
                    Summary = "Connected to " + phone;
                    break;
                default:
                    Headline = "Playing";
                    Detail = "From " + phone + ".";
                    Summary = "Playing from " + phone;
                    break;
            }
            var handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // For screenshots of the interface: show a made-up state without touching Bluetooth.
        public void Preview(BridgeState state, string[] phoneNames, string outputName, bool heard)
        {
            preview = true;
            Phones = phoneNames.Select((n, i) => new Phone { Id = "preview" + i, Name = n }).ToList();
            Selected = Phones.FirstOrDefault();
            Enabled = state != BridgeState.Off;
            OutputName = outputName;
            heardSound = heard;
            connectedAt = DateTime.Now.AddMinutes(-1);
            lastProblem = null;
            State = state;
            Describe();
        }

        void CloseConnection()
        {
            if (connection != null)
            {
                try { connection.Dispose(); } catch { }
                connection = null;
            }
            connectionPhoneId = null;
            wasOpen = false;
        }

        public void Dispose()
        {
            timer.Stop();
            CloseConnection();
        }
    }
}
