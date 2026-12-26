using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace DouyinPlayback
{
    internal sealed class Settings
    {
        private const string StateKey = @"Software\DouyinPlaybackHelper";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "DouyinPlaybackHelper";
        public static readonly int[] Cooldowns = { 15, 30, 60, 120 };
        public string Path = "", Language = "zh-TW";
        public int Cooldown = 30;
        public bool Optimize, Startup;

        public Settings Copy() { return (Settings)MemberwiseClone(); }

        public static Settings Load()
        {
            var settings = new Settings();
            using (var key = Registry.CurrentUser.OpenSubKey(StateKey))
            {
                if (key != null)
                {
                    settings.Path = key.GetValue("Path", "") as string ?? "";
                    string language = key.GetValue("Language", "").ToString();
                    if (language == "en" || language == "zh-CN") settings.Language = language;
                    int cooldown = Convert.ToInt32(key.GetValue("Cooldown", 30));
                    if (Cooldowns.Contains(cooldown)) settings.Cooldown = cooldown;
                    settings.Optimize = Convert.ToInt32(key.GetValue("Optimize", 0)) == 1;
                }
            }
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                settings.Startup = key != null && key.GetValue(RunName) != null;
            return settings;
        }

        public void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(StateKey))
            {
                key.SetValue("Path", Path);
                key.SetValue("Language", Language);
                key.SetValue("Cooldown", Cooldown);
                key.SetValue("Optimize", Optimize ? 1 : 0);
            }
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (Startup) key.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --background");
                else key.DeleteValue(RunName, false);
            }
        }

        public static Dictionary<string, NodeHistory> LoadHistory()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(StateKey))
            {
                string json = key == null ? null : key.GetValue("History") as string;
                if (!String.IsNullOrEmpty(json))
                    try
                    {
                        var history = new JavaScriptSerializer().Deserialize<Dictionary<string, NodeHistory>>(json);
                        if (history != null)
                            return history.Where(entry => entry.Value != null &&
                                DateTime.UtcNow.Subtract(entry.Value.Seen).TotalDays < 14)
                                .OrderByDescending(entry => entry.Value.Seen).Take(200)
                                .ToDictionary(entry => entry.Key, entry => entry.Value);
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
            }
            return new Dictionary<string, NodeHistory>();
        }

        public static void SaveHistory(Dictionary<string, NodeHistory> history)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(StateKey))
                key.SetValue("History", new JavaScriptSerializer().Serialize(history));
        }

        public static void Unregister()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (key != null) key.DeleteValue(RunName, false);
            Registry.CurrentUser.DeleteSubKeyTree(StateKey, false);
        }
    }

    public sealed class NodeHistory
    {
        public DateTime Seen { get; set; }
        public DateTime LastAvoided { get; set; }
        public int Samples { get; set; }
        public int TimesAvoided { get; set; }
        public double MeanLatency { get; set; }
        public DateTime LastProbe { get; set; }
        public int LastSuccess { get; set; }
        public int LastQuality { get; set; }
        public double? LastMedian { get; set; }
        public double? LastJitter { get; set; }
    }
}
