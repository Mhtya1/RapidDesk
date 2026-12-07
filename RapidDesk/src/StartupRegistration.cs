using System;
using System.IO;
using Microsoft.Win32;

namespace RapidDesk {
    internal static class StartupRegistration {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string ValueName = "RapidDesk";
        internal static string LastError = "";

        internal static void Apply(bool enabled, string executable) {
            Update(enabled, executable, RunKey, null);
            LastError = "";
        }

        internal static void Save(Settings settings, string executable) {
            Update(settings.StartWithWindows, executable, RunKey, settings.Save);
            LastError = "";
        }

        // A dedicated registry key can be supplied by the headless tests.
        // Restore the prior startup entry if persisting settings fails.
        internal static void Update(bool enabled, string executable, string keyPath, Action persist) {
            string command = "\"" + Path.GetFullPath(executable) + "\" --startup";
            using (var key = enabled ? Registry.CurrentUser.CreateSubKey(keyPath) : Registry.CurrentUser.OpenSubKey(keyPath, true)) {
                if (key == null) { if (persist != null) persist(); return; }
                object previous = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var kind = previous == null ? RegistryValueKind.String : key.GetValueKind(ValueName);
                bool changed = enabled ? !Object.Equals(previous, command) || kind != RegistryValueKind.String : previous != null;
                if (changed) {
                    if (enabled) key.SetValue(ValueName, command, RegistryValueKind.String);
                    else key.DeleteValue(ValueName, false);
                }
                try { if (persist != null) persist(); }
                catch {
                    if (changed) {
                        if (previous == null) key.DeleteValue(ValueName, false);
                        else key.SetValue(ValueName, previous, kind);
                    }
                    throw;
                }
            }
        }
    }
}
