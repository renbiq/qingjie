using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QingJie
{
    internal sealed class AppSettings
    {
        public string SaveFolder;
        public string FormatId;
        public bool AnnotateAfterCapture;
        public bool QuickCapture;
        public Keys HotkeyKey;
        public uint HotkeyModifiers;
        public int WindowX;
        public int WindowY;

        public static string DefaultSettingsFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "QingJie", "settings.ini");
            }
        }

        public static AppSettings CreateDefault()
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (String.IsNullOrEmpty(pictures)) pictures = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return new AppSettings
            {
                SaveFolder = Path.Combine(pictures, "轻截"),
                FormatId = "png",
                AnnotateAfterCapture = false,
                QuickCapture = true,
                HotkeyKey = Keys.F2,
                HotkeyModifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT,
                WindowX = -1,
                WindowY = -1
            };
        }

        public static AppSettings Load()
        {
            return Load(DefaultSettingsFile);
        }

        public static AppSettings Load(string path)
        {
            AppSettings settings = CreateDefault();
            bool hasQuickSetting = false;
            try
            {
                if (!File.Exists(path)) return settings;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    int index = raw.IndexOf('=');
                    if (index <= 0) continue;
                    string key = raw.Substring(0, index).Trim();
                    string value = raw.Substring(index + 1).Trim();
                    int number;
                    uint unsignedNumber;
                    bool boolean;
                    if (key == "folder")
                        settings.SaveFolder = Encoding.UTF8.GetString(Convert.FromBase64String(value));
                    else if (key == "format") settings.FormatId = value;
                    else if (key == "annotate" && Boolean.TryParse(value, out boolean)) settings.AnnotateAfterCapture = boolean;
                    else if (key == "quick" && Boolean.TryParse(value, out boolean))
                    {
                        settings.QuickCapture = boolean;
                        hasQuickSetting = true;
                    }
                    else if (key == "hotkey" && Int32.TryParse(value, out number)) settings.HotkeyKey = (Keys)number;
                    else if (key == "modifiers" && UInt32.TryParse(value, out unsignedNumber)) settings.HotkeyModifiers = unsignedNumber;
                    else if (key == "x" && Int32.TryParse(value, out number)) settings.WindowX = number;
                    else if (key == "y" && Int32.TryParse(value, out number)) settings.WindowY = number;
                }
            }
            catch { return CreateDefault(); }

            // Migrate settings created before quick capture existed. The new safe
            // default is to finish immediately instead of unexpectedly opening the editor.
            if (!hasQuickSetting)
            {
                settings.QuickCapture = true;
                settings.AnnotateAfterCapture = false;
            }

            if (String.IsNullOrWhiteSpace(settings.SaveFolder)) settings.SaveFolder = CreateDefault().SaveFolder;
            if (QualityOption.Find(settings.FormatId) == null) settings.FormatId = "png";
            return settings;
        }

        public void Save()
        {
            Save(DefaultSettingsFile);
        }

        public void Save(string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            string content = "folder=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(SaveFolder ?? "")) + Environment.NewLine +
                "format=" + (FormatId ?? "png") + Environment.NewLine +
                "annotate=" + AnnotateAfterCapture + Environment.NewLine +
                "quick=" + QuickCapture + Environment.NewLine +
                "hotkey=" + (int)HotkeyKey + Environment.NewLine +
                "modifiers=" + HotkeyModifiers + Environment.NewLine +
                "x=" + WindowX + Environment.NewLine +
                "y=" + WindowY + Environment.NewLine;
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, content, Encoding.UTF8);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }

        public static string HotkeyDisplay(uint modifiers, Keys key)
        {
            List<string> parts = new List<string>();
            if ((modifiers & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((modifiers & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((modifiers & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
            if ((modifiers & NativeMethods.MOD_WIN) != 0) parts.Add("Win");
            parts.Add(key.ToString());
            return String.Join("+", parts.ToArray());
        }
    }

    internal sealed class QualityOption
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly string Extension;
        public readonly long JpegQuality;

        public QualityOption(string id, string displayName, string extension, long jpegQuality)
        {
            Id = id; DisplayName = displayName; Extension = extension; JpegQuality = jpegQuality;
        }

        public override string ToString() { return DisplayName; }

        public static readonly QualityOption[] All = new QualityOption[]
        {
            new QualityOption("png", "PNG 无损（推荐）", ".png", 100),
            new QualityOption("jpg95", "JPG 超清 95", ".jpg", 95),
            new QualityOption("jpg80", "JPG 标准 80", ".jpg", 80),
            new QualityOption("jpg60", "JPG 省空间 60", ".jpg", 60)
        };

        public static QualityOption Find(string id)
        {
            foreach (QualityOption item in All)
                if (String.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)) return item;
            return null;
        }
    }
}
