// AirBridgeAudio.cs: low-latency audio helpers for AirBridge.
//
// AirBridge.ps1 and Measure-Delay.ps1 compile this with Add-Type, which in Windows
// PowerShell 5.1 means the .NET Framework compiler, so this file sticks to C# 5.
//
// Windows exposes the phone's incoming Bluetooth audio as a hidden capture endpoint
// ("Microphone (<phone> A2DP SNK)") and plays it to the default output from svchost
// with generous buffering. LowLatencyPlayer replaces that step: it reads the endpoint
// with WASAPI and writes straight to the output with a small, self-adjusting buffer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AirBridgeAudio
{
    // ---------------------------------------------------------------- Core Audio COM

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(int access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    interface IAudioClient
    {
        void Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    interface IAudioRenderClient
    {
        void GetBuffer(uint frames, out IntPtr data);
        void ReleaseBuffer(uint frames, uint flags);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out int count);
        void SetMasterVolumeLevel(float levelDb, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float levelDb);
        void GetMasterVolumeLevelScalar(out float level);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
    interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid grouping);
        void SetGroupingParam(ref Guid grouping, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr notification);
        void UnregisterAudioSessionNotification(IntPtr notification);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint processId);
    }

    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    static class Native
    {
        public const int ClsctxAll = 23;
        public const uint StreamFlagsLoopback = 0x00020000;
        public const uint StreamFlagsEventCallback = 0x00040000;
        public const uint StreamFlagsSrcDefaultQuality = 0x08000000;
        public const uint StreamFlagsAutoConvertPcm = 0x80000000;
        public const uint BufferFlagsSilent = 0x2;
        public const uint BufferFlagsTimestampError = 0x4;

        [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

        [DllImport("avrt.dll")]
        public static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

        public static IMMDeviceEnumerator Enumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        public static IMMDevice GetDevice(string id)
        {
            IMMDevice device;
            Enumerator().GetDevice(id, out device);
            return device;
        }

        public static T Activate<T>(IMMDevice device) where T : class
        {
            Guid iid = typeof(T).GUID;
            object o;
            device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out o);
            return (T)o;
        }

        public static T Service<T>(IAudioClient client) where T : class
        {
            Guid iid = typeof(T).GUID;
            object o;
            client.GetService(ref iid, out o);
            return (T)o;
        }

        public static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        public static void Release(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }
    }

    // ---------------------------------------------------------------- Formats

    public sealed class WaveFormat
    {
        public int Channels;
        public int SampleRate;
        public int BlockAlign;
        public int Bits;
        public bool IsFloat;

        public static WaveFormat Read(IntPtr p)
        {
            var f = new WaveFormat();
            int tag = (ushort)Marshal.ReadInt16(p, 0);
            f.Channels = (ushort)Marshal.ReadInt16(p, 2);
            f.SampleRate = Marshal.ReadInt32(p, 4);
            f.BlockAlign = (ushort)Marshal.ReadInt16(p, 12);
            f.Bits = (ushort)Marshal.ReadInt16(p, 14);
            if (tag == 3)
            {
                f.IsFloat = true;
            }
            else if (tag == 0xFFFE)
            {
                var g = new byte[16];
                Marshal.Copy(IntPtr.Add(p, 24), g, 0, 16);
                f.IsFloat = new Guid(g) == new Guid("00000003-0000-0010-8000-00aa00389b71");
            }
            return f;
        }

        public override string ToString()
        {
            return string.Format("{0} Hz, {1} ch, {2}-bit {3}", SampleRate, Channels, Bits, IsFloat ? "float" : "PCM");
        }

        // Averages the channels of an interleaved buffer into dst.
        public void MixToMono(IntPtr data, int frames, float[] dst)
        {
            int stride = BlockAlign / Channels;
            var buf = new byte[frames * BlockAlign];
            Marshal.Copy(data, buf, 0, buf.Length);
            for (int i = 0; i < frames; i++)
            {
                float sum = 0;
                for (int c = 0; c < Channels; c++)
                {
                    int o = i * BlockAlign + c * stride;
                    if (IsFloat && stride == 4) sum += BitConverter.ToSingle(buf, o);
                    else if (stride == 2) sum += BitConverter.ToInt16(buf, o) / 32768f;
                    else if (stride == 4) sum += BitConverter.ToInt32(buf, o) / 2147483648f;
                    else if (stride == 3) sum += ((buf[o] << 8 | buf[o + 1] << 16 | buf[o + 2] << 24) >> 8) / 8388608f;
                }
                dst[i] = sum / Channels;
            }
        }
    }

    // ---------------------------------------------------------------- Endpoints and sessions

    public static class Endpoints
    {
        delegate bool ConsoleCtrlHandler(int ctrlType);

        [DllImport("kernel32.dll")]
        static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandler handler, bool add);

        static ConsoleCtrlHandler closeHandler;   // kept in a field so it is not garbage collected
        static volatile string mutedRenderId;

        public static string DefaultRenderId()
        {
            IMMDevice device;
            Native.Enumerator().GetDefaultAudioEndpoint(0, 1, out device);
            string id;
            device.GetId(out id);
            Native.Release(device);
            return id;
        }

        // Mutes or unmutes Windows' own playback of the phone (the svchost session whose
        // name contains "A2DP SNK") on a render device. Returns how many sessions changed.
        public static int SetPhonePlaybackMute(string renderId, bool mute)
        {
            var device = Native.GetDevice(renderId);
            var manager = Native.Activate<IAudioSessionManager2>(device);
            IAudioSessionEnumerator sessions;
            manager.GetSessionEnumerator(out sessions);
            int count, changed = 0;
            sessions.GetCount(out count);
            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl2 session;
                sessions.GetSession(i, out session);
                string name;
                session.GetDisplayName(out name);
                if (name != null && name.IndexOf("A2DP SNK", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var volume = (ISimpleAudioVolume)session;
                    bool current;
                    volume.GetMute(out current);
                    if (current != mute)
                    {
                        Guid context = Guid.Empty;
                        volume.SetMute(mute, ref context);
                        changed++;
                    }
                }
                Native.Release(session);
            }
            Native.Release(sessions);
            Native.Release(manager);
            Native.Release(device);
            mutedRenderId = mute ? renderId : null;
            return changed;
        }

        // If the console window is closed (rather than Ctrl+C), unmute Windows' playback
        // so the phone is never left silent.
        public static void InstallCloseGuard()
        {
            if (closeHandler != null) return;
            closeHandler = delegate (int ctrlType)
            {
                string id = mutedRenderId;
                if (ctrlType >= 2 && id != null)
                {
                    try { SetPhonePlaybackMute(id, false); } catch { }
                }
                return false;
            };
            SetConsoleCtrlHandler(closeHandler, true);
        }
    }

    // ---------------------------------------------------------------- Low-latency player

    sealed class ByteFifo
    {
        readonly byte[] buf;
        int start, count;

        public ByteFifo(int capacity) { buf = new byte[capacity]; }

        public int Count { get { return count; } }

        public void Write(IntPtr src, int bytes, bool silent)
        {
            if (bytes > buf.Length)
            {
                if (!silent) src = IntPtr.Add(src, bytes - buf.Length);
                bytes = buf.Length;
            }
            int overflow = count + bytes - buf.Length;
            if (overflow > 0) Discard(overflow);
            int end = (start + count) % buf.Length;
            int first = Math.Min(bytes, buf.Length - end);
            if (silent)
            {
                Array.Clear(buf, end, first);
                if (bytes > first) Array.Clear(buf, 0, bytes - first);
            }
            else
            {
                Marshal.Copy(src, buf, end, first);
                if (bytes > first) Marshal.Copy(IntPtr.Add(src, first), buf, 0, bytes - first);
            }
            count += bytes;
        }

        public void ReadTo(IntPtr dst, int bytes)
        {
            int first = Math.Min(bytes, buf.Length - start);
            Marshal.Copy(buf, start, dst, first);
            if (bytes > first) Marshal.Copy(buf, 0, IntPtr.Add(dst, first), bytes - first);
            Discard(bytes);
        }

        public void Discard(int bytes)
        {
            bytes = Math.Min(bytes, count);
            start = (start + bytes) % buf.Length;
            count -= bytes;
        }
    }

    public sealed class LowLatencyPlayer
    {
        readonly string captureId;
        readonly string renderId;
        readonly int minTargetMs;
        readonly int maxTargetMs;
        Thread thread;
        volatile bool stopRequested;

        public volatile bool Running;
        public volatile string Error;
        public volatile string FormatText;
        public volatile int TargetMs;
        public volatile int Underruns;
        public volatile int Skips;
        public volatile bool Muted;   // keep running but play silence (used when comparing delays)

        // How full the output buffer was each time the loop woke: 0, <5, <10, <20, <30, 30+ ms.
        readonly int[] paddingHistogram = new int[6];
        volatile int maxWakeGapMs;

        readonly Stopwatch life = new Stopwatch();
        volatile int lastSoundMs = -1000000;

        // Milliseconds since the phone last sent anything louder than silence.
        public int MsSinceSound { get { return (int)life.ElapsedMilliseconds - lastSoundMs; } }

        public string Stats()
        {
            var h = paddingHistogram;
            return string.Format("output buffer at wake: 0ms:{0} <5:{1} <10:{2} <20:{3} <30:{4} 30+:{5}; longest wake gap {6} ms; buffer {7} ms; dropouts {8}; skips {9}",
                h[0], h[1], h[2], h[3], h[4], h[5], maxWakeGapMs, TargetMs, Underruns, Skips);
        }

        public LowLatencyPlayer(string captureId, string renderId, int targetMs, int maxTargetMs)
        {
            this.captureId = captureId;
            this.renderId = renderId;
            this.minTargetMs = targetMs;
            this.maxTargetMs = Math.Max(targetMs, maxTargetMs);
            TargetMs = targetMs;
        }

        public void Start()
        {
            stopRequested = false;
            Running = true;
            life.Restart();
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.Highest;
            thread.Start();
        }

        public void Stop()
        {
            stopRequested = true;
            if (thread != null) thread.Join(3000);
        }

        void Run()
        {
            uint taskIndex = 0;
            IntPtr mmcss = IntPtr.Zero;
            IntPtr format = IntPtr.Zero;
            IAudioClient capture = null, render = null;
            IAudioCaptureClient captureClient = null;
            IAudioRenderClient renderClient = null;
            var packetReady = new AutoResetEvent(false);
            try
            {
                mmcss = Native.AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);

                capture = Native.Activate<IAudioClient>(Native.GetDevice(captureId));
                capture.GetMixFormat(out format);
                var f = WaveFormat.Read(format);
                FormatText = f.ToString();
                capture.Initialize(0, Native.StreamFlagsEventCallback, 1000000, 0, format, IntPtr.Zero);
                capture.SetEventHandle(packetReady.SafeWaitHandle.DangerousGetHandle());
                captureClient = Native.Service<IAudioCaptureClient>(capture);

                // The output plays the phone's own format; Windows converts if the rates differ.
                render = Native.Activate<IAudioClient>(Native.GetDevice(renderId));
                render.Initialize(0, Native.StreamFlagsAutoConvertPcm | Native.StreamFlagsSrcDefaultQuality,
                    2000000, 0, format, IntPtr.Zero);
                uint renderSize;
                render.GetBufferSize(out renderSize);
                renderClient = Native.Service<IAudioRenderClient>(render);

                int rate = f.SampleRate, block = f.BlockAlign;
                int maxTarget = Math.Min(maxTargetMs, (int)(renderSize * 1000L / rate) - 20);
                var fifo = new ByteFifo(rate * block);   // one second, far more than ever needed

                WriteSilence(renderClient, Math.Min((int)renderSize, TargetMs * rate / 1000));
                render.Start();
                capture.Start();

                var clock = life;
                var samples = new float[rate * f.Channels];   // scratch for the loudness check
                long lastPacket = -1000, lastAdjust = 0, lastWake = 0, windowStart = 0;
                bool playing = false;
                int lowWater = int.MaxValue;   // least audio queued at any wake in this window
                int dropFrames = 0;            // stale audio still to be thrown away

                while (!stopRequested)
                {
                    packetReady.WaitOne(100);

                    // 1. Take everything the phone has delivered.
                    while (true)
                    {
                        uint next;
                        Native.Check(captureClient.GetNextPacketSize(out next));
                        if (next == 0) break;
                        IntPtr data;
                        uint frames, flags;
                        ulong devicePosition, qpc;
                        int hr = captureClient.GetBuffer(out data, out frames, out flags, out devicePosition, out qpc);
                        Native.Check(hr);
                        if (hr != 0) break;   // AUDCLNT_S_BUFFER_EMPTY
                        bool silent = (flags & Native.BufferFlagsSilent) != 0;
                        if (!silent && f.IsFloat && f.Bits == 32)
                        {
                            int count = Math.Min(samples.Length, (int)frames * f.Channels);
                            Marshal.Copy(data, samples, 0, count);
                            for (int i = 0; i < count; i += 4)
                            {
                                if (samples[i] > 0.0005f || samples[i] < -0.0005f)
                                {
                                    lastSoundMs = (int)clock.ElapsedMilliseconds;
                                    break;
                                }
                            }
                        }
                        fifo.Write(data, (int)frames * block, silent);
                        Native.Check(captureClient.ReleaseBuffer(frames));
                        lastPacket = clock.ElapsedMilliseconds;
                    }

                    // The Bluetooth link to the AirPods takes audio in uneven bursts, so the
                    // output buffer swings up and down. TargetMs is the cushion we want left at
                    // its lowest point: enough to ride out a burst, and no more.
                    uint padding;
                    render.GetCurrentPadding(out padding);
                    long now = clock.ElapsedMilliseconds;
                    int paddingMs = (int)(padding * 1000L / rate);
                    paddingHistogram[padding == 0 ? 0 : paddingMs < 5 ? 1 : paddingMs < 10 ? 2 : paddingMs < 20 ? 3 : paddingMs < 30 ? 4 : 5]++;
                    if (lastWake > 0) maxWakeGapMs = Math.Max(maxWakeGapMs, (int)(now - lastWake));
                    lastWake = now;
                    bool flowing = now - lastPacket < 200;
                    int targetFrames = TargetMs * rate / 1000;

                    // 2. The output ran dry: raise the cushion and refill it with silence.
                    if (playing && flowing && padding == 0)
                    {
                        Underruns++;
                        TargetMs = Math.Min(maxTarget, TargetMs + 5);
                        targetFrames = TargetMs * rate / 1000;
                        int fill = Math.Min((int)renderSize, targetFrames);
                        WriteSilence(renderClient, fill);
                        padding = (uint)fill;
                        lastAdjust = now;
                        lowWater = int.MaxValue;
                        windowStart = now;
                    }
                    else if (playing && flowing)
                    {
                        lowWater = Math.Min(lowWater, (int)padding);
                    }

                    // 3. Hand everything we have to the output (minus any stale audio owed).
                    if (dropFrames > 0)
                    {
                        int d = Math.Min(dropFrames, fifo.Count / block);
                        fifo.Discard(d * block);
                        dropFrames -= d;
                    }
                    int n = Math.Min((int)renderSize - (int)padding, fifo.Count / block);
                    if (n > 0 && Muted)
                    {
                        fifo.Discard(n * block);
                        WriteSilence(renderClient, n);
                        playing = true;
                    }
                    else if (n > 0)
                    {
                        IntPtr dst;
                        renderClient.GetBuffer((uint)n, out dst);
                        fifo.ReadTo(dst, n * block);
                        renderClient.ReleaseBuffer((uint)n, 0);
                        playing = true;
                    }

                    // 4. Every 2 s: if the buffer never dipped below the cushion, the extra was
                    //    just delay. Trim it a little at a time (each trim is a tiny skip).
                    if (now - windowStart >= 2000)
                    {
                        if (lowWater != int.MaxValue && lowWater - targetFrames > 5 * rate / 1000)
                        {
                            dropFrames += Math.Min(lowWater - targetFrames, 10 * rate / 1000);
                            Skips++;
                        }
                        lowWater = int.MaxValue;
                        windowStart = now;
                        if (now - lastAdjust > 30000 && TargetMs > minTargetMs)
                        {
                            TargetMs = Math.Max(minTargetMs, TargetMs - 2);
                            lastAdjust = now;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
            finally
            {
                try { if (capture != null) capture.Stop(); } catch { }
                try { if (render != null) render.Stop(); } catch { }
                Native.Release(captureClient);
                Native.Release(renderClient);
                Native.Release(capture);
                Native.Release(render);
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                if (mmcss != IntPtr.Zero) Native.AvRevertMmThreadCharacteristics(mmcss);
                packetReady.Dispose();
                Running = false;
            }
        }

        static void WriteSilence(IAudioRenderClient client, int frames)
        {
            if (frames <= 0) return;
            IntPtr dst;
            client.GetBuffer((uint)frames, out dst);
            client.ReleaseBuffer((uint)frames, Native.BufferFlagsSilent);
        }
    }

    // ---------------------------------------------------------------- Delay measurement

    sealed class Recorder : IDisposable
    {
        readonly IAudioClient client;
        readonly IAudioCaptureClient capture;
        IntPtr format;
        public readonly WaveFormat Format;
        // When each packet was picked up, in 100 ns units. The packets' own timestamps can't
        // be trusted: the phone input's run at double speed from an unrelated starting point.
        public readonly List<long> Arrivals = new List<long>();
        public readonly List<float[]> Packets = new List<float[]>();
        static readonly double TicksTo100ns = 1e7 / Stopwatch.Frequency;

        public Recorder(string deviceId, bool loopback)
        {
            client = Native.Activate<IAudioClient>(Native.GetDevice(deviceId));
            client.GetMixFormat(out format);
            Format = WaveFormat.Read(format);
            client.Initialize(0, loopback ? Native.StreamFlagsLoopback : 0u, 2000000, 0, format, IntPtr.Zero);
            capture = Native.Service<IAudioCaptureClient>(client);
        }

        public void Start() { client.Start(); }

        public void Poll()
        {
            while (true)
            {
                uint next;
                Native.Check(capture.GetNextPacketSize(out next));
                if (next == 0) return;
                IntPtr data;
                uint frames, flags;
                ulong devicePosition, qpc;
                int hr = capture.GetBuffer(out data, out frames, out flags, out devicePosition, out qpc);
                Native.Check(hr);
                if (hr != 0) return;
                var mono = new float[frames];
                if ((flags & Native.BufferFlagsSilent) == 0) Format.MixToMono(data, (int)frames, mono);
                Native.Check(capture.ReleaseBuffer(frames));
                Arrivals.Add((long)(Stopwatch.GetTimestamp() * TicksTo100ns));
                Packets.Add(mono);
            }
        }

        public void Dispose()
        {
            try { client.Stop(); } catch { }
            Native.Release(capture);
            Native.Release(client);
            if (format != IntPtr.Zero) { Marshal.FreeCoTaskMem(format); format = IntPtr.Zero; }
        }
    }

    public static class DelayMeter
    {
        internal const int BinRate = 8000;   // compare the two signals at 8 kHz resolution (0.125 ms)

        // Records the phone's incoming audio and what the output device actually plays,
        // then finds the time shift that lines them up best.
        public static string Measure(string phoneInputId, string renderId, int seconds, int maxLagMs)
        {
            using (var phone = new Recorder(phoneInputId, false))
            using (var output = new Recorder(renderId, true))
            {
                phone.Start();
                output.Start();
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < seconds * 1000L)
                {
                    phone.Poll();
                    output.Poll();
                    Thread.Sleep(5);
                }
                phone.Poll();
                output.Poll();
                return Analyze(phone, output, maxLagMs,
                    "The phone is silent. Play something on the phone and measure again.",
                    "Nothing is playing on the output device.");
            }
        }

        // Finds how far 'later' lags behind 'earlier'.
        internal static string Analyze(Recorder phone, Recorder output, int maxLagMs, string firstSilent, string secondSilent)
        {
            if (phone.Packets.Count < 10 || output.Packets.Count < 10)
                return "Too few audio packets arrived. Is AirBridge connected?";

            long phoneStart = StreamStart(phone), outputStart = StreamStart(output);
            long t0 = Math.Min(phoneStart, outputStart);
            long t1 = Math.Max(StreamEnd(phone, phoneStart), StreamEnd(output, outputStart));
            int bins = (int)((t1 - t0) * BinRate / 10000000L) + 1;
            float[] a = Bin(phone, phoneStart - t0, bins), b = Bin(output, outputStart - t0, bins);

            double ea = 0, eb = 0;
            for (int i = 0; i < bins; i++) { ea += a[i] * a[i]; eb += b[i] * b[i]; }
            if (Math.Sqrt(ea / bins) < 1e-4) return firstSilent;
            if (Math.Sqrt(eb / bins) < 1e-4) return secondSilent;

            int maxLag = maxLagMs * BinRate / 1000;
            double best = double.MinValue;
            int bestLag = 0;
            for (int lag = 0; lag <= maxLag; lag++)
            {
                double sum = 0;
                int n = bins - lag;
                for (int i = 0; i < n; i++) sum += a[i] * b[i + lag];
                if (sum > best) { best = sum; bestLag = lag; }
            }
            double strength = best / Math.Sqrt(ea * eb);
            double ms = bestLag * 1000.0 / BinRate;
            string confidence = strength >= 0.3 ? "clear match" : strength >= 0.1 ? "weak match" : "no reliable match";
            return string.Format("{0:F0} ms|{1:F2}|{2}|phone {3}; output {4}", ms, strength, confidence, phone.Format, output.Format);
        }

        // Treats the stream as continuous and finds when its first sample was available:
        // every packet gives an upper bound (pickup time minus the audio before its end),
        // and the smallest bound is the one least affected by polling delays.
        internal static long StreamStart(Recorder r)
        {
            long best = long.MaxValue, frames = 0;
            for (int p = 0; p < r.Packets.Count; p++)
            {
                frames += r.Packets[p].Length;
                best = Math.Min(best, r.Arrivals[p] - frames * 10000000L / r.Format.SampleRate);
            }
            return best;
        }

        internal static long StreamEnd(Recorder r, long start)
        {
            long frames = 0;
            foreach (var p in r.Packets) frames += p.Length;
            return start + frames * 10000000L / r.Format.SampleRate;
        }

        internal static float[] Bin(Recorder r, long offset, int bins)
        {
            var sum = new double[bins];
            var count = new int[bins];
            long frame = 0;
            foreach (var packet in r.Packets)
            {
                for (int k = 0; k < packet.Length; k++, frame++)
                {
                    long idx = (offset + frame * 10000000L / r.Format.SampleRate) * BinRate / 10000000L;
                    if (idx >= 0 && idx < bins) { sum[idx] += packet[k]; count[idx]++; }
                }
            }
            var result = new float[bins];
            for (int i = 0; i < bins; i++) result[i] = count[i] > 0 ? (float)(sum[i] / count[i]) : 0f;
            return result;
        }
    }

    // ---------------------------------------------------------------- AirPods delay (by microphone)

    // Plays 40 ms chirps (1 -> 4 kHz) at irregular 400-900 ms intervals on an output device.
    // Chirps survive Bluetooth codecs (random noise doesn't: AAC re-synthesises it), and
    // the irregular spacing means only one time shift can line the pattern up.
    sealed class BurstPlayer : IDisposable
    {
        readonly IAudioClient client;
        readonly IAudioRenderClient render;
        readonly WaveFormat format;
        readonly uint size;
        readonly Random spacing = new Random(1234);
        IntPtr formatPtr;
        long frame;
        long nextChirp;

        public BurstPlayer(string renderId)
        {
            client = Native.Activate<IAudioClient>(Native.GetDevice(renderId));
            client.GetMixFormat(out formatPtr);
            format = WaveFormat.Read(formatPtr);
            if (!format.IsFloat || format.Bits != 32) throw new NotSupportedException("the output doesn't use 32-bit float audio");
            client.Initialize(0, 0, 2000000, 0, formatPtr, IntPtr.Zero);
            client.GetBufferSize(out size);
            render = Native.Service<IAudioRenderClient>(client);
        }

        public void Start() { Feed(); client.Start(); }

        public void Feed()
        {
            uint padding;
            client.GetCurrentPadding(out padding);
            int n = (int)size - (int)padding;
            if (n <= 0) return;
            int rate = format.SampleRate, chirpLength = rate * 4 / 100;
            var buf = new float[n * format.Channels];
            for (int i = 0; i < n; i++, frame++)
            {
                if (frame >= nextChirp + chirpLength) nextChirp = frame + rate * (400 + spacing.Next(500)) / 1000;
                float v = 0f;
                long k = frame - nextChirp;
                if (k >= 0 && k < chirpLength)
                {
                    double t = (double)k / rate, duration = (double)chirpLength / rate;
                    double phase = 2 * Math.PI * (1000 * t + (3000 / (2 * duration)) * t * t);
                    double window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * k / chirpLength);
                    v = (float)(0.9 * window * Math.Sin(phase));
                }
                for (int c = 0; c < format.Channels; c++) buf[i * format.Channels + c] = v;
            }
            IntPtr dst;
            render.GetBuffer((uint)n, out dst);
            Marshal.Copy(buf, 0, dst, buf.Length);
            render.ReleaseBuffer((uint)n, 0);
        }

        public void Dispose()
        {
            try { client.Stop(); } catch { }
            Native.Release(render);
            Native.Release(client);
            if (formatPtr != IntPtr.Zero) { Marshal.FreeCoTaskMem(formatPtr); formatPtr = IntPtr.Zero; }
        }
    }

    public static class AirPodsMeter
    {
        delegate bool ConsoleCtrlHandler(int ctrlType);

        [DllImport("kernel32.dll")]
        static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandler handler, bool add);

        static ConsoleCtrlHandler closeHandler;
        static volatile string savedRender, savedMic;
        static float savedRenderLevel, savedMicLevel;

        static float GetLevel(string id)
        {
            var v = Native.Activate<IAudioEndpointVolume>(Native.GetDevice(id));
            float level;
            v.GetMasterVolumeLevelScalar(out level);
            Native.Release(v);
            return level;
        }

        static void SetLevel(string id, float level)
        {
            var v = Native.Activate<IAudioEndpointVolume>(Native.GetDevice(id));
            Guid context = Guid.Empty;
            v.SetMasterVolumeLevelScalar(level, ref context);
            Native.Release(v);
        }

        static void RestoreLevels()
        {
            string r = savedRender, m = savedMic;
            savedRender = null;
            savedMic = null;
            if (r != null) { try { SetLevel(r, savedRenderLevel); } catch { } }
            if (m != null) { try { SetLevel(m, savedMicLevel); } catch { } }
        }

        // Plays chirps through the output while a microphone held against an AirPod records
        // them. The lag between what Windows sent and what the mic heard is the Bluetooth
        // trip to the AirPods (plus the mic's own small, fixed delay). The output and mic
        // are turned up to 100% while measuring and put back afterwards, even if the window
        // is closed mid-test.
        public static string Measure(string renderId, string micId, int seconds, int maxLagMs)
        {
            if (closeHandler == null)
            {
                closeHandler = delegate (int ctrlType) { RestoreLevels(); return false; };
                SetConsoleCtrlHandler(closeHandler, true);
            }
            savedRenderLevel = GetLevel(renderId);
            savedMicLevel = GetLevel(micId);
            savedRender = renderId;
            savedMic = micId;
            try
            {
                SetLevel(renderId, 1f);
                SetLevel(micId, 1f);
                using (var sent = new Recorder(renderId, true))
                using (var heard = new Recorder(micId, false))
                using (var bursts = new BurstPlayer(renderId))
                {
                    sent.Start();
                    heard.Start();
                    bursts.Start();
                    var clock = Stopwatch.StartNew();
                    while (clock.ElapsedMilliseconds < seconds * 1000L)
                    {
                        bursts.Feed();
                        sent.Poll();
                        heard.Poll();
                        Thread.Sleep(5);
                    }
                    sent.Poll();
                    heard.Poll();
                    return AnalyzeLoudness(sent, heard, maxLagMs);
                }
            }
            finally
            {
                RestoreLevels();
            }
        }

        // Lines up how loud each recording is over time (1 ms steps) rather than the exact
        // waveforms, so the codec and the AirPods' own sound processing don't matter.
        // Returns "delay ms|strength|confidence|heard-ratio".
        internal static string AnalyzeLoudness(Recorder sent, Recorder heard, int maxLagMs)
        {
            if (sent.Packets.Count < 10 || heard.Packets.Count < 10)
                return "Too few audio packets arrived from the output or the mic.";

            long sentStart = DelayMeter.StreamStart(sent), heardStart = DelayMeter.StreamStart(heard);
            long t0 = Math.Min(sentStart, heardStart);
            long t1 = Math.Max(DelayMeter.StreamEnd(sent, sentStart), DelayMeter.StreamEnd(heard, heardStart));
            int bins = (int)((t1 - t0) * DelayMeter.BinRate / 10000000L) + 1;
            return AnalyzeLevels(Loudness(DelayMeter.Bin(sent, sentStart - t0, bins)),
                Loudness(DelayMeter.Bin(heard, heardStart - t0, bins)), maxLagMs);
        }

        // a and b are loudness per millisecond. Returns
        // "delay ms|strength|confidence|heard-ratio|stands-out|agreeing chirps/total".
        internal static string AnalyzeLevels(float[] a, float[] b, int maxLagMs)
        {
            // Where the chirps start in what Windows sent: rises past 30% of the loudest level
            // after at least 100 ms of quiet.
            var onsets = new List<int>();
            float peak = 0;
            foreach (float v in a) peak = Math.Max(peak, v);
            int quietFor = 1000;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] > 0.3f * peak)
                {
                    if (quietFor >= 100) onsets.Add(i);
                    quietFor = 0;
                }
                else
                {
                    quietFor++;
                }
            }

            // Did the mic hear anything stand out from the room? Loudest moment vs a typical one.
            var sorted = (float[])b.Clone();
            Array.Sort(sorted);
            double typical = Math.Max(1e-6, sorted[sorted.Length / 2]);
            double heardRatio = sorted[sorted.Length - 1] / typical;

            Center(a);
            Center(b);
            double ea = 0, eb = 0;
            for (int i = 0; i < a.Length; i++) { ea += a[i] * a[i]; eb += b[i] * b[i]; }
            if (ea <= 0) return "Windows didn't play the test sound.";
            if (eb <= 0) return "The microphone heard nothing. Is it muted?";

            int lags = Math.Min(maxLagMs, a.Length - 1) + 1;
            var scores = new double[lags];
            double best = double.MinValue;
            int bestLag = 0;
            for (int lag = 0; lag < lags; lag++)
            {
                double sum = 0;
                for (int i = 0; i + lag < a.Length; i++) sum += a[i] * b[i + lag];
                scores[lag] = sum;
                if (sum > best) { best = sum; bestLag = lag; }
            }

            // How far the winner stands out from the best alignment elsewhere (20+ ms away).
            double runnerUp = 0;
            for (int lag = 0; lag < lags; lag++)
            {
                if (Math.Abs(lag - bestLag) > 20) runnerUp = Math.Max(runnerUp, scores[lag]);
            }
            double standsOut = runnerUp > 0 ? best / runnerUp : 99;

            // Check each chirp on its own: a real delay is the same for all of them, while a
            // chance alignment with room sounds (typing, voices) is not.
            int agree = 0, total = 0;
            foreach (int o in onsets)
            {
                int from = Math.Max(0, o - 5), to = Math.Min(a.Length, o + 45);
                double chirpBest = double.MinValue;
                int chirpLag = 0;
                for (int lag = 0; lag < lags; lag++)
                {
                    if (to + lag > b.Length) break;
                    double sum = 0;
                    for (int i = from; i < to; i++) sum += a[i] * b[i + lag];
                    if (sum > chirpBest) { chirpBest = sum; chirpLag = lag; }
                }
                if (o + 45 + bestLag > b.Length) continue;   // its echo fell after the recording ended
                total++;
                if (Math.Abs(chirpLag - bestLag) <= 5) agree++;
            }

            double strength = best / Math.Sqrt(ea * eb);
            string confidence = total >= 4 && agree >= Math.Max(4, (int)Math.Ceiling(0.6 * total)) ? "clear match"
                : agree >= 2 ? "weak match" : "no reliable match";
            return string.Format("{0} ms|{1:F2}|{2}|{3:F1}|{4:F1}|{5}/{6}",
                bestLag, strength, confidence, heardRatio, standsOut, agree, total);
        }

        // Average absolute level per millisecond (8 bins of 0.125 ms each).
        internal static float[] Loudness(float[] x)
        {
            int per = DelayMeter.BinRate / 1000;
            var result = new float[x.Length / per];
            for (int j = 0; j < result.Length; j++)
            {
                double sum = 0;
                for (int k = 0; k < per; k++) sum += Math.Abs(x[j * per + k]);
                result[j] = (float)(sum / per);
            }
            return result;
        }

        static void Center(float[] x)
        {
            double mean = 0;
            foreach (float v in x) mean += v;
            mean /= Math.Max(1, x.Length);
            for (int i = 0; i < x.Length; i++) x[i] = (float)(x[i] - mean);
        }
    }
}
