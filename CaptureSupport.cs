using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace QingJie
{
    internal static class ScreenCapture
    {
        public static CaptureResult CaptureVirtualScreen()
        {
            Rectangle bounds = SystemInformation.VirtualScreen;
            // The desktop is opaque. A 24-bit buffer saves 25% compared with ARGB
            // and avoids carrying an alpha channel that can never be used here.
            Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }
            return new CaptureResult(bitmap, bounds);
        }
    }

    internal sealed class CaptureResult : IDisposable
    {
        public Bitmap Bitmap;
        public Rectangle VirtualBounds;

        public CaptureResult(Bitmap bitmap, Rectangle bounds)
        {
            Bitmap = bitmap; VirtualBounds = bounds;
        }

        public void Dispose()
        {
            if (Bitmap != null) { Bitmap.Dispose(); Bitmap = null; }
        }
    }

    internal static class ImageSaver
    {
        public static string Save(Bitmap bitmap, AppSettings settings)
        {
            QualityOption option = QualityOption.Find(settings.FormatId) ?? QualityOption.All[0];
            Directory.CreateDirectory(settings.SaveFolder);
            string stem = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string path = Path.Combine(settings.SaveFolder, stem + option.Extension);
            int suffix = 1;
            while (File.Exists(path))
            {
                path = Path.Combine(settings.SaveFolder, stem + "_" + suffix + option.Extension);
                suffix++;
            }
            SaveToPath(bitmap, path, option.Id);
            return path;
        }

        public static void SaveToPath(Bitmap bitmap, string path, string formatId)
        {
            QualityOption option = QualityOption.Find(formatId) ?? QualityOption.All[0];
            if (option.Extension == ".png")
            {
                bitmap.Save(path, ImageFormat.Png);
                return;
            }

            ImageCodecInfo codec = null;
            foreach (ImageCodecInfo item in ImageCodecInfo.GetImageEncoders())
                if (item.FormatID == ImageFormat.Jpeg.Guid) { codec = item; break; }

            if (codec == null) { bitmap.Save(path, ImageFormat.Jpeg); return; }
            using (EncoderParameters parameters = new EncoderParameters(1))
            {
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, option.JpegQuality);
                bitmap.Save(path, codec, parameters);
            }
        }
    }

    internal static class ClipboardHelper
    {
        public static bool SetImage(Image image)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    using (Bitmap copy = new Bitmap(image))
                        Clipboard.SetImage(copy);
                    return true;
                }
                catch
                {
                    Thread.Sleep(60);
                }
            }
            return false;
        }
    }

    internal sealed class RegionSelector : Form
    {
        private readonly Bitmap screenshot;
        private readonly Brush shadeBrush = new SolidBrush(Color.FromArgb(105, 0, 0, 0));
        private readonly Brush labelBrush = new SolidBrush(Color.FromArgb(220, 26, 30, 36));
        private readonly Pen borderPen = new Pen(Color.FromArgb(80, 190, 255), 2);
        private readonly Font tipFont = new Font("微软雅黑 UI", 11, FontStyle.Bold);
        private Point start;
        private Point current;
        private bool selecting;
        private Rectangle selection;

        public Bitmap SelectionBitmap { get; private set; }

        public RegionSelector(Bitmap source, Rectangle virtualBounds)
        {
            // The caller keeps the capture alive for the lifetime of this dialog.
            // Reusing it avoids a second full-desktop bitmap allocation.
            screenshot = source;
            Bounds = virtualBounds;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            BackColor = Color.Black;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            start = e.Location;
            current = e.Location;
            selecting = true;
            selection = Rectangle.Empty;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!selecting) return;
            current = e.Location;
            Rectangle previous = selection;
            selection = Normalize(start, current);
            InvalidateSelectionChange(previous, selection);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!selecting || e.Button != MouseButtons.Left) return;
            selecting = false;
            selection = Normalize(start, e.Location);
            if (selection.Width < 5 || selection.Height < 5)
            {
                selection = Rectangle.Empty;
                Invalidate();
                return;
            }
            Rectangle safe = Rectangle.Intersect(new Rectangle(Point.Empty, screenshot.Size), selection);
            SelectionBitmap = screenshot.Clone(safe, PixelFormat.Format24bppRgb);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(screenshot, 0, 0);
            Rectangle client = ClientRectangle;
            Brush shade = shadeBrush;
            {
                if (selection.IsEmpty) e.Graphics.FillRectangle(shade, client);
                else
                {
                    using (Region outside = new Region(client))
                    {
                        outside.Exclude(selection);
                        e.Graphics.FillRegion(shade, outside);
                    }
                }
            }

            if (!selection.IsEmpty)
            {
                e.Graphics.DrawRectangle(borderPen, selection);
                string size = selection.Width + " × " + selection.Height;
                SizeF textSize = e.Graphics.MeasureString(size, Font);
                float x = selection.Left;
                float y = selection.Bottom + 6;
                if (y + textSize.Height + 8 > Height) y = selection.Top - textSize.Height - 10;
                e.Graphics.FillRectangle(labelBrush, x, y, textSize.Width + 12, textSize.Height + 6);
                e.Graphics.DrawString(size, Font, Brushes.White, x + 6, y + 3);
            }

            string tip = "拖动鼠标选择区域    Esc / 右键取消";
            Font helpFont = tipFont;
            {
                SizeF tipSize = e.Graphics.MeasureString(tip, helpFont);
                float x = (Width - tipSize.Width) / 2;
                e.Graphics.FillRectangle(labelBrush, x - 14, 18, tipSize.Width + 28, tipSize.Height + 12);
                e.Graphics.DrawString(tip, helpFont, Brushes.White, x, 24);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                shadeBrush.Dispose();
                labelBrush.Dispose();
                borderPen.Dispose();
                tipFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InvalidateSelectionChange(Rectangle previous, Rectangle next)
        {
            if (previous.IsEmpty) previous = next;
            if (next.IsEmpty) next = previous;
            Rectangle dirty = Rectangle.Union(previous, next);
            dirty.Inflate(4, 4);
            Invalidate(dirty);

            // The live size badge sits just outside the box and changes every move.
            Rectangle oldBadge = new Rectangle(previous.Left - 2, previous.Bottom - 34, 150, 74);
            Rectangle newBadge = new Rectangle(next.Left - 2, next.Bottom - 34, 150, 74);
            Invalidate(Rectangle.Union(oldBadge, newBadge));
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            int left = Math.Min(a.X, b.X);
            int top = Math.Min(a.Y, b.Y);
            return new Rectangle(left, top, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }
    }
}
