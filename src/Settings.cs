// Settings.cs: remembers the user's choices, and the "start with Windows" switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace AirBridge
{
    // Stored as simple key=value lines in %APPDATA%\AirBridge\settings.ini.
    static class Settings
    {
        static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AirBridge");
        static readonly string FilePath = Path.Combine(Folder, "settings.ini");

        public static bool SetupDone;
        public static bool AutoConnect = true;
        public static string PhoneId = "";

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                string v;
                if (values.TryGetValue("SetupDone", out v)) SetupDone = v == "1";
                if (values.TryGetValue("AutoConnect", out v)) AutoConnect = v != "0";
                if (values.TryGetValue("PhoneId", out v)) PhoneId = v;
            }
            catch
            {
                // A damaged settings file just means starting fresh.
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath, new[]
                {
                    "SetupDone=" + (SetupDone ? "1" : "0"),
                    "AutoConnect=" + (AutoConnect ? "1" : "0"),
                    "PhoneId=" + PhoneId,
                });
            }
            catch
            {
                // Not being able to save settings shouldn't stop the app.
            }
        }
    }

    // "Start AirBridge when I sign in": an entry under the current user's Run key.
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "AirBridge";

        static string Command
        {
            get { return "\"" + Assembly.GetEntryAssembly().Location + "\" --tray"; }
        }

        public static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return key != null && key.GetValue(Name) != null;
            }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) key.SetValue(Name, Command);
                    else key.DeleteValue(Name, false);
                }
            }
            catch
            {
                // Group policy can block the Run key; the checkbox simply won't stick.
            }
        }

        // If the app was moved, point the startup entry at its new location.
        public static void RefreshPath()
        {
            if (IsEnabled()) Set(true);
        }
    }
}
