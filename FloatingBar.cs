using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace QingJie
{
    internal sealed class FloatingBar : Form
    {
        private const int HotkeyId = 0x514A;
        private readonly AppSettings settings;
        private readonly ComboBox quality;
        private readonly CheckBox annotate;
        private readonly CheckBox quickCapture;
        private readonly Button folderButton;
        private readonly Button hotkeyButton;
        private readonly Label status;
        private readonly ToolTip tooltip = new ToolTip();
        private NotifyIcon tray;
        private bool explicitExit;
        private bool hotkeyRegistered;

        public FloatingBar()
        {
            settings = AppSettings.Load();
            Text = "轻截";
            Icon = AppIcon.Current;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(890, 102);
            BackColor = Color.FromArgb(31, 35, 41);
            ForeColor = Color.White;
            Font = new Font("微软雅黑 UI", 9F);
            StartPosition = FormStartPosition.Manual;

            Label title = new Label { Text = "轻截", Left = 14, Top = 9, Font = new Font(Font.FontFamily, 10.5F, FontStyle.Bold), AutoSize = true };
            Label dragTip = new Label { Text = "拖动窗口  ·  快捷键随时截图", Left = 62, Top = 11, ForeColor = Color.FromArgb(160, 168, 178), AutoSize = true };
            status = new Label { Text = "就绪", Left = 390, Top = 11, Width = 400, ForeColor = Color.FromArgb(119, 206, 144), TextAlign = ContentAlignment.TopRight };
            Button hide = SmallButton("—", 811, 4); hide.Click += delegate { HideToTray(); };
            Button close = SmallButton("×", 852, 4); close.Click += delegate { ExitApplication(); };

            Button region = MainButton("区域截图", 14, 43, 92, Color.FromArgb(38, 126, 214));
            region.Click += delegate { CaptureRegion(); };
            Button full = MainButton("全屏", 112, 43, 64, Color.FromArgb(57, 62, 72));
            full.Click += delegate { CaptureFullScreen(); };

            quickCapture = new CheckBox
            {
                Text = "速截模式", Left = 187, Top = 52, Width = 86,
                Checked = settings.QuickCapture, ForeColor = Color.White, BackColor = Color.Transparent
            };
            quickCapture.CheckedChanged += delegate
            {
                if (quickCapture.Checked) annotate.Checked = false;
                settings.QuickCapture = quickCapture.Checked;
                SaveSettings();
            };

            annotate = new CheckBox
            {
                Text = "截图后标注", Left = 276, Top = 52, Width = 104,
                Checked = settings.AnnotateAfterCapture, ForeColor = Color.White, BackColor = Color.Transparent
            };
            annotate.CheckedChanged += delegate
            {
                if (annotate.Checked) quickCapture.Checked = false;
                settings.AnnotateAfterCapture = annotate.Checked;
                SaveSettings();
            };

            quality = new ComboBox { Left = 387, Top = 47, Width = 125, Height = 30, DropDownStyle = ComboBoxStyle.DropDownList };
            quality.Items.AddRange(QualityOption.All);
            for (int i = 0; i < quality.Items.Count; i++)
                if (((QualityOption)quality.Items[i]).Id == settings.FormatId) quality.SelectedIndex = i;
            if (quality.SelectedIndex < 0) quality.SelectedIndex = 0;
            quality.SelectedIndexChanged += delegate
            {
                settings.FormatId = ((QualityOption)quality.SelectedItem).Id;
                SaveSettings();
            };

            folderButton = MainButton("", 519, 43, 178, Color.FromArgb(57, 62, 72));
            folderButton.TextAlign = ContentAlignment.MiddleLeft;
            folderButton.Click += delegate { ChooseFolder(); };
            UpdateFolderButton();

            hotkeyButton = MainButton("", 704, 43, 172, Color.FromArgb(57, 62, 72));
            hotkeyButton.Click += delegate { ChangeHotkey(); };
            UpdateHotkeyButton();

            Controls.AddRange(new Control[] { title, dragTip, status, hide, close, region, full, quickCapture, annotate, quality, folderButton, hotkeyButton });
            foreach (Control control in new Control[] { this, title, dragTip, status })
                control.MouseDown += DragWindow;

            InitializeTray();
            RestoreWindowPosition();
            FormClosing += OnFormClosing;
            Move += delegate
            {
                if (WindowState == FormWindowState.Normal && Visible)
                {
                    settings.WindowX = Left; settings.WindowY = Top;
                }
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyRoundedCorners();
            RegisterCurrentHotkey(true);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkeyRegistered) NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            hotkeyRegistered = false;
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                BeginInvoke(new MethodInvoker(CaptureRegion));
                return;
            }
            base.WndProc(ref m);
        }

        private void CaptureRegion()
        {
            if (!Enabled) return;
            Enabled = false;
            bool wasVisible = Visible;
            Hide();
            Application.DoEvents();
            Thread.Sleep(80);
            try
            {
                using (CaptureResult capture = ScreenCapture.CaptureVirtualScreen())
                using (RegionSelector selector = new RegionSelector(capture.Bitmap, capture.VirtualBounds))
                {
                    if (selector.ShowDialog() == DialogResult.OK && selector.SelectionBitmap != null)
                    {
                        using (Bitmap selected = selector.SelectionBitmap)
                            HandleCaptured(selected);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("截图失败：" + ex.Message, "轻截", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Enabled = true;
                if (wasVisible) { Show(); Activate(); }
            }
        }

        private void CaptureFullScreen()
        {
            if (!Enabled) return;
            Enabled = false;
            bool wasVisible = Visible;
            Hide();
            Application.DoEvents();
            Thread.Sleep(80);
            try
            {
                using (CaptureResult capture = ScreenCapture.CaptureVirtualScreen())
                    HandleCaptured(capture.Bitmap);
            }
            catch (Exception ex)
            {
                MessageBox.Show("截图失败：" + ex.Message, "轻截", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Enabled = true;
                if (wasVisible) { Show(); Activate(); }
            }
        }

        private void HandleCaptured(Bitmap bitmap)
        {
            settings.AnnotateAfterCapture = annotate.Checked;
            settings.QuickCapture = quickCapture.Checked;
            settings.FormatId = ((QualityOption)quality.SelectedItem).Id;
            SaveSettings();
            if (settings.AnnotateAfterCapture && !settings.QuickCapture)
            {
                using (AnnotationEditor editor = new AnnotationEditor(bitmap, settings))
                {
                    if (editor.ShowDialog() == DialogResult.OK && !String.IsNullOrEmpty(editor.SavedPath))
                        ShowSaved(editor.SavedPath);
                    else status.Text = "已取消标注";
                }
            }
            else
            {
                string path = ImageSaver.Save(bitmap, settings);
                bool copied = ClipboardHelper.SetImage(bitmap);
                ShowSaved(path);
                if (!copied) status.Text += "（剪贴板忙）";
            }
        }

        private void ShowSaved(string path)
        {
            status.Text = "已保存：" + Path.GetFileName(path);
            tooltip.SetToolTip(status, path);
            if (tray != null)
            {
                tray.BalloonTipTitle = "轻截已保存";
                tray.BalloonTipText = path + Environment.NewLine + "图片也已复制到剪贴板。";
                tray.ShowBalloonTip(2200);
            }
        }

        private void ChooseFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择轻截的图片保存位置";
                dialog.SelectedPath = Directory.Exists(settings.SaveFolder) ? settings.SaveFolder : "";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    settings.SaveFolder = dialog.SelectedPath;
                    SaveSettings();
                    UpdateFolderButton();
                    status.Text = "保存位置已更新";
                }
            }
        }

        private void ChangeHotkey()
        {
            using (HotkeyDialog dialog = new HotkeyDialog(settings.HotkeyModifiers, settings.HotkeyKey))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                uint oldModifiers = settings.HotkeyModifiers;
                Keys oldKey = settings.HotkeyKey;
                if (hotkeyRegistered) NativeMethods.UnregisterHotKey(Handle, HotkeyId);
                hotkeyRegistered = false;
                settings.HotkeyModifiers = dialog.Modifiers;
                settings.HotkeyKey = dialog.Hotkey;
                if (!RegisterCurrentHotkey(false))
                {
                    settings.HotkeyModifiers = oldModifiers;
                    settings.HotkeyKey = oldKey;
                    RegisterCurrentHotkey(false);
                    MessageBox.Show("这个快捷键已被其他软件占用，已恢复原快捷键。", "轻截",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                SaveSettings();
                UpdateHotkeyButton();
            }
        }

        private bool RegisterCurrentHotkey(bool showWarning)
        {
            if (!IsHandleCreated) return false;
            if (hotkeyRegistered) NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            hotkeyRegistered = NativeMethods.RegisterHotKey(Handle, HotkeyId,
                settings.HotkeyModifiers | NativeMethods.MOD_NOREPEAT, (uint)settings.HotkeyKey);
            if (!hotkeyRegistered && showWarning)
            {
                status.Text = "快捷键被占用，点右侧重新设置";
                status.ForeColor = Color.FromArgb(255, 177, 94);
            }
            return hotkeyRegistered;
        }

        private void UpdateFolderButton()
        {
            string name = new DirectoryInfo(settings.SaveFolder).Name;
            if (String.IsNullOrEmpty(name)) name = settings.SaveFolder;
            folderButton.Text = "  目录：" + Ellipsize(name, 14);
            tooltip.SetToolTip(folderButton, settings.SaveFolder);
        }

        private void UpdateHotkeyButton()
        {
            hotkeyButton.Text = "快捷键  " + AppSettings.HotkeyDisplay(settings.HotkeyModifiers, settings.HotkeyKey);
        }

        private void InitializeTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("区域截图", null, delegate { CaptureRegion(); });
            menu.Items.Add("全屏截图", null, delegate { CaptureFullScreen(); });
            menu.Items.Add("显示悬浮窗", null, delegate { ShowFromTray(); });
            menu.Items.Add("打开保存目录", null, delegate { OpenSaveFolder(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出轻截", null, delegate { ExitApplication(); });
            tray = new NotifyIcon
            {
                Text = "轻截 - " + AppSettings.HotkeyDisplay(settings.HotkeyModifiers, settings.HotkeyKey),
                Icon = AppIcon.Current,
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += delegate { ShowFromTray(); };
        }

        private void OpenSaveFolder()
        {
            try { Directory.CreateDirectory(settings.SaveFolder); Process.Start(settings.SaveFolder); }
            catch (Exception ex) { MessageBox.Show("无法打开目录：" + ex.Message, "轻截"); }
        }

        private void HideToTray()
        {
            Hide();
            tray.BalloonTipTitle = "轻截正在后台运行";
            tray.BalloonTipText = "按 " + AppSettings.HotkeyDisplay(settings.HotkeyModifiers, settings.HotkeyKey) + " 即可截图。";
            tray.ShowBalloonTip(1800);
        }

        private void ShowFromTray()
        {
            Show(); WindowState = FormWindowState.Normal; Activate(); TopMost = true;
        }

        private void ExitApplication()
        {
            explicitExit = true;
            SaveSettings();
            if (tray != null) tray.Visible = false;
            Close();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!explicitExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
        }

        private void SaveSettings()
        {
            try { settings.Save(); } catch { }
        }

        private void RestoreWindowPosition()
        {
            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            if (settings.WindowX >= virtualScreen.Left && settings.WindowX < virtualScreen.Right - 100 &&
                settings.WindowY >= virtualScreen.Top && settings.WindowY < virtualScreen.Bottom - 50)
                Location = new Point(settings.WindowX, settings.WindowY);
            else
            {
                Rectangle working = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(working.Right - Width - 22, working.Top + 22);
            }
        }

        private void ApplyRoundedCorners()
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                int radius = 14;
                path.AddArc(0, 0, radius, radius, 180, 90);
                path.AddArc(Width - radius, 0, radius, radius, 270, 90);
                path.AddArc(Width - radius, Height - radius, radius, radius, 0, 90);
                path.AddArc(0, Height - radius, radius, radius, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
        }

        private Button MainButton(string text, int x, int y, int width, Color color)
        {
            Button button = new Button
            {
                Text = text, Left = x, Top = y, Width = width, Height = 38,
                FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White,
                Cursor = Cursors.Hand, FlatAppearance = { BorderSize = 0 }
            };
            return button;
        }

        private Button SmallButton(string text, int x, int y)
        {
            return new Button
            {
                Text = text, Left = x, Top = y, Width = 35, Height = 28,
                FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, ForeColor = Color.FromArgb(200, 205, 212),
                Cursor = Cursors.Hand, FlatAppearance = { BorderSize = 0 }
            };
        }

        private static string Ellipsize(string value, int max)
        {
            if (String.IsNullOrEmpty(value) || value.Length <= max) return value;
            return value.Substring(0, max - 1) + "…";
        }
    }

    internal sealed class HotkeyDialog : Form
    {
        private readonly Label display;
        private readonly Button ok;
        public uint Modifiers { get; private set; }
        public Keys Hotkey { get; private set; }

        public HotkeyDialog(uint modifiers, Keys key)
        {
            Modifiers = modifiers; Hotkey = key;
            Text = "设置截图快捷键";
            Icon = AppIcon.Current;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            KeyPreview = true;
            ClientSize = new Size(420, 178);
            BackColor = Color.FromArgb(35, 39, 46); ForeColor = Color.White;
            Font = new Font("微软雅黑 UI", 9F);
            Label tip = new Label { Text = "请直接按下新的组合键（例如 Ctrl + Shift + A）", Left = 20, Top = 18, AutoSize = true };
            display = new Label
            {
                Left = 20, Top = 50, Width = 380, Height = 48, TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(24, 27, 32), ForeColor = Color.FromArgb(116, 190, 255),
                Font = new Font(Font.FontFamily, 14, FontStyle.Bold), Text = AppSettings.HotkeyDisplay(modifiers, key)
            };
            ok = new Button { Text = "保存", Left = 238, Top = 122, Width = 76, DialogResult = DialogResult.OK, Enabled = true };
            Button cancel = new Button { Text = "取消", Left = 324, Top = 122, Width = 76, DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { tip, display, ok, cancel });
            AcceptButton = ok; CancelButton = cancel;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin)
                return;
            uint modifiers = 0;
            if (e.Control) modifiers |= NativeMethods.MOD_CONTROL;
            if (e.Shift) modifiers |= NativeMethods.MOD_SHIFT;
            if (e.Alt) modifiers |= NativeMethods.MOD_ALT;
            if (modifiers == 0)
            {
                display.Text = "请至少加 Ctrl、Shift 或 Alt 中的一个";
                display.ForeColor = Color.FromArgb(255, 177, 94);
                ok.Enabled = false;
                return;
            }
            Modifiers = modifiers;
            Hotkey = e.KeyCode;
            display.Text = AppSettings.HotkeyDisplay(Modifiers, Hotkey);
            display.ForeColor = Color.FromArgb(116, 190, 255);
            ok.Enabled = true;
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
    }
}
