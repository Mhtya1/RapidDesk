using System;
using System.IO;
using Microsoft.Win32;
using RapidDesk;

// No Forms, real startup entries, personal settings or network requests.
internal static class StartupTests {
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static int Main() {
        string testKey = @"Software\RapidDeskTests\Startup-" + Guid.NewGuid().ToString("N");
        try {
            Check(new Settings().StartWithWindows, "New install default");
            var legacy = Settings.FromJson("{\"ToChineseHotkey\":\"Alt+C\",\"ToForeignHotkey\":\"Alt+V\"}");
            Check(legacy.StartWithWindows && legacy.ToChineseHotkey == "Alt+C" && legacy.ToForeignHotkey == "Alt+V", "Legacy migration");
            var disabled = Settings.FromJson("{\"StartWithWindows\":false}");
            Check(!disabled.Copy().StartWithWindows && !Settings.FromJson(Paths.Json().Serialize(disabled)).StartWithWindows, "Disabled preference round trip");

            string first = @"C:\便携 软件\RapidDesk.exe", moved = @"D:\New Folder\RapidDesk.exe";
            using (var key = Registry.CurrentUser.CreateSubKey(testKey)) key.SetValue("Unrelated", "keep");
            bool saved = false;
            StartupRegistration.Update(true, first, testKey, delegate { saved = true; });
            using (var key = Registry.CurrentUser.OpenSubKey(testKey)) {
                Check(saved && (string)key.GetValue(StartupRegistration.ValueName) == "\"" + first + "\" --startup", "Quoted Unicode startup path");
            }
            StartupRegistration.Update(true, moved, testKey, null);
            StartupRegistration.Update(true, moved, testKey, null);
            using (var key = Registry.CurrentUser.OpenSubKey(testKey)) Check((string)key.GetValue(StartupRegistration.ValueName) == "\"" + moved + "\" --startup", "Relocation and repeat registration");
            try { StartupRegistration.Update(false, moved, testKey, delegate { throw new IOException("Simulated settings save failure"); }); throw new Exception("Save failure swallowed"); }
            catch (IOException) { }
            using (var key = Registry.CurrentUser.OpenSubKey(testKey)) Check(key.GetValue(StartupRegistration.ValueName) != null, "Rollback after disable/save failure");
            StartupRegistration.Update(false, moved, testKey, null);
            StartupRegistration.Update(false, moved, testKey, null);
            try { StartupRegistration.Update(true, moved, testKey, delegate { throw new IOException("Simulated settings save failure"); }); throw new Exception("Save failure swallowed"); }
            catch (IOException) { }
            using (var key = Registry.CurrentUser.OpenSubKey(testKey)) {
                Check(key.GetValue(StartupRegistration.ValueName) == null, "Disable and enable rollback");
                Check((string)key.GetValue("Unrelated") == "keep", "Preserve other startup entries");
            }
            Console.WriteLine("PASS: default on, legacy hotkeys preserved, disabled persists, quoted paths, relocation, enable/disable, save failure rollback; isolated registry only");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Registry.CurrentUser.DeleteSubKeyTree(testKey, false); }
    }
}
