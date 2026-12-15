using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace RadialConvert
{
    public enum QualityPreset
    {
        Fast,
        Bal,
        HQ
    }

    public enum FileCategory
    {
        Document,
        Image,
        Archive,
        Data,
        Audio,
        Video,
        Folder,
        Other
    }

    public sealed class FormatOption
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string CategoryLabel { get; set; }
        public string OutputExtension { get; set; }
        public string Description { get; set; }
        public bool IsExtract { get; set; }

        public FormatOption(string id, string label, string categoryLabel, string outputExtension, string description, bool isExtract = false)
        {
            Id = id;
            Label = label;
            CategoryLabel = categoryLabel;
            OutputExtension = outputExtension;
            Description = description;
            IsExtract = isExtract;
        }
    }

    public sealed class SelectionInfo
    {
        public string[] Paths { get; set; }
        public string DisplayName { get; set; }
        public string TypeAndCategory { get; set; }
        public string SizeText { get; set; }
        public FileCategory Category { get; set; }
        public bool IsMulti { get; set; }
        public bool IsDirectory { get; set; }
    }

    public sealed class ConversionResult
    {
        public bool Success { get; set; }
        public string OutputPath { get; set; }
        public string[] OutputPaths { get; set; }
        public string Message { get; set; }
    }

    public sealed class AppSettings
    {
        public string DefaultQuality { get; set; }
        public string Hotkey { get; set; }
        public bool SelectOutputInExplorer { get; set; }
        public bool AutoCloseAfterConvert { get; set; }

        public AppSettings()
        {
            DefaultQuality = "HQ";
            Hotkey = "Ctrl+Shift+C";
            SelectOutputInExplorer = false;
            AutoCloseAfterConvert = true;
        }

        private static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadialConvert"); }
        }

        private static string SettingsPath
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        public QualityPreset GetQualityPreset()
        {
            if (string.Equals(DefaultQuality, "Fast", StringComparison.OrdinalIgnoreCase)) return QualityPreset.Fast;
            if (string.Equals(DefaultQuality, "Bal", StringComparison.OrdinalIgnoreCase)) return QualityPreset.Bal;
            return QualityPreset.HQ;
        }

        public void SetQualityPreset(QualityPreset preset)
        {
            DefaultQuality = preset.ToString();
            Save();
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    var serializer = new JavaScriptSerializer();
                    var loaded = serializer.Deserialize<AppSettings>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                var serializer = new JavaScriptSerializer();
                File.WriteAllText(SettingsPath, serializer.Serialize(this));
            }
            catch { }
        }
    }
}
