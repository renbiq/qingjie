using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace QingJie
{
    internal static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            if (args != null && Array.IndexOf(args, "--self-test") >= 0)
                return SelfTest.Run();

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "QingJieScreenshotAppSingleton", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("轻截已经在运行，请查看屏幕上的悬浮窗或右下角托盘。", "轻截",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new FloatingBar());
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }

    internal static class SelfTest
    {
        public static int Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "QingJieSelfTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);

                AppSettings original = AppSettings.CreateDefault();
                original.SaveFolder = Path.Combine(root, "截图测试");
                original.FormatId = "jpg95";
                string settingsFile = Path.Combine(root, "settings.ini");
                original.Save(settingsFile);
                AppSettings loaded = AppSettings.Load(settingsFile);
                if (loaded.SaveFolder != original.SaveFolder || loaded.FormatId != "jpg95")
                    throw new InvalidOperationException("设置读写测试失败。");

                string legacyFile = Path.Combine(root, "legacy-settings.ini");
                File.WriteAllText(legacyFile,
                    "folder=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(original.SaveFolder)) + Environment.NewLine +
                    "format=png" + Environment.NewLine + "annotate=True" + Environment.NewLine,
                    System.Text.Encoding.UTF8);
                AppSettings migrated = AppSettings.Load(legacyFile);
                if (!migrated.QuickCapture || migrated.AnnotateAfterCapture)
                    throw new InvalidOperationException("旧设置迁移测试失败。");

                using (Bitmap bitmap = new Bitmap(320, 180))
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.White);
                    graphics.DrawLine(Pens.Red, 10, 10, 300, 160);
                    graphics.DrawString("QingJie Test", SystemFonts.DefaultFont, Brushes.Black, 20, 70);
                    string png = Path.Combine(root, "test.png");
                    string jpg = Path.Combine(root, "test.jpg");
                    ImageSaver.SaveToPath(bitmap, png, "png");
                    ImageSaver.SaveToPath(bitmap, jpg, "jpg80");
                    if (!File.Exists(png) || !File.Exists(jpg))
                        throw new InvalidOperationException("图片保存测试失败。");
                    using (Image verify = Image.FromFile(png))
                    {
                        if (verify.Width != 320 || verify.Height != 180)
                            throw new InvalidOperationException("图片尺寸测试失败。");
                    }
                }

                Console.WriteLine("PASS: settings and image encoding");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex);
                return 1;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root) && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
                        Directory.Delete(root, true);
                }
                catch { }
            }
        }
    }
}
