// Native.cs: small bridges to Windows APIs that .NET Framework doesn't wrap.
//
// Built with the C# 5 compiler that ships with Windows (see build.ps1), so no newer
// language features are used anywhere in this project.
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Foundation;

namespace AirBridge
{
    // Awaiting WinRT calls. The usual helpers in System.Runtime.WindowsRuntime don't line
    // up with Windows' split .winmd files, so these wire up the completion callback directly.
    static class WinRt
    {
        public static Task<T> AsTask<T>(IAsyncOperation<T> operation)
        {
            var done = new TaskCompletionSource<T>();
            operation.Completed = (op, status) =>
            {
                if (status == AsyncStatus.Completed) done.TrySetResult(op.GetResults());
                else if (status == AsyncStatus.Error) done.TrySetException(op.ErrorCode);
                else done.TrySetCanceled();
            };
            return done.Task;
        }

        public static Task AsTask(IAsyncAction action)
        {
            var done = new TaskCompletionSource<bool>();
            action.Completed = (a, status) =>
            {
                if (status == AsyncStatus.Completed) done.TrySetResult(true);
                else if (status == AsyncStatus.Error) done.TrySetException(a.ErrorCode);
                else done.TrySetCanceled();
            };
            return done.Task;
        }
    }

    // Asks Windows' audio engine whether the phone's sound is playing right now.
    //
    // Windows plays a connected phone from a system process, in an audio session named
    // after the phone's hidden input, "Microphone (<phone> A2DP SNK)". That session is
    // active while sound is flowing and inactive when the phone is paused or silent.
    static class CoreAudio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCom { }

        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        interface IMMDevice
        {
            void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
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
            void GetSession(int index, out IAudioSessionControl session);
        }

        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        interface IAudioSessionControl
        {
            void GetState(out int state);
            void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        const int SessionActive = 1;

        public static bool PhoneIsPlaying()
        {
            object device = null, manager = null, sessions = null;
            try
            {
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                IMMDevice output;
                enumerator.GetDefaultAudioEndpoint(0, 1, out output);   // render, multimedia
                device = output;
                Guid iid = typeof(IAudioSessionManager2).GUID;
                output.Activate(ref iid, 23, IntPtr.Zero, out manager);
                IAudioSessionEnumerator list;
                ((IAudioSessionManager2)manager).GetSessionEnumerator(out list);
                sessions = list;
                int count;
                list.GetCount(out count);
                bool playing = false;
                for (int i = 0; i < count && !playing; i++)
                {
                    IAudioSessionControl session;
                    list.GetSession(i, out session);
                    string name;
                    int state;
                    session.GetDisplayName(out name);
                    session.GetState(out state);
                    playing = state == SessionActive && name != null &&
                        name.IndexOf("A2DP SNK", StringComparison.OrdinalIgnoreCase) >= 0;
                    Marshal.ReleaseComObject(session);
                }
                return playing;
            }
            catch
            {
                return false;   // no output device, or the audio service is restarting
            }
            finally
            {
                foreach (var o in new[] { sessions, manager, device })
                {
                    if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
                }
            }
        }
    }

    static class User32
    {
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        // With the glass frame stretched over the whole window, Windows would draw its own
        // minimise/maximise/close buttons behind ours. Without the system-menu style it doesn't.
        public static void HideSystemCaptionButtons(IntPtr hwnd)
        {
            const int GWL_STYLE = -16, WS_SYSMENU = 0x80000;
            SetWindowLong(hwnd, GWL_STYLE, GetWindowLong(hwnd, GWL_STYLE) & ~WS_SYSMENU);
        }
    }

    // Window effects from the desktop window manager: dark title bar, rounded corners, and
    // the Windows 11 Mica backdrop (the material the Settings app uses).
    static class Dwm
    {
        public const int ImmersiveDarkMode = 20;
        public const int CornerPreference = 33;
        public const int SystemBackdropType = 38;
        public const int Round = 2;
        public const int Mica = 2;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static bool Set(IntPtr hwnd, int attribute, int value)
        {
            try { return DwmSetWindowAttribute(hwnd, attribute, ref value, 4) == 0; }
            catch { return false; }
        }

        // The backdrop attribute arrived in Windows 11 22H2 (build 22621).
        public static bool SupportsBackdrop
        {
            get
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    {
                        int build;
                        return key != null && int.TryParse((string)key.GetValue("CurrentBuild"), out build) && build >= 22621;
                    }
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
