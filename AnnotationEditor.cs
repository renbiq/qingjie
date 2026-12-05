using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QingJie
{
    internal enum MarkTool { Pen, Highlighter, Rectangle, Arrow, Text }

    internal sealed class MarkItem
    {
        public MarkTool Tool;
        public Color Color;
        public float Width;
        public PointF Start;
        public PointF End;
        public List<PointF> Points = new List<PointF>();
        public string Text;

        public void Draw(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (Tool == MarkTool.Text)
            {
                using (Font font = new Font("微软雅黑 UI", Math.Max(14, Width * 5), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush brush = new SolidBrush(Color))
                    graphics.DrawString(Text ?? "", font, brush, Start);
                return;
            }

            Color drawColor = Tool == MarkTool.Highlighter ? Color.FromArgb(95, Color) : Color;
            float drawWidth = Tool == MarkTool.Highlighter ? Width * 3 : Width;
            using (Pen pen = new Pen(drawColor, drawWidth))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (Tool == MarkTool.Pen || Tool == MarkTool.Highlighter)
                {
                    if (Points.Count == 1) graphics.DrawEllipse(pen, Points[0].X, Points[0].Y, 1, 1);
                    else if (Points.Count > 1) graphics.DrawLines(pen, Points.ToArray());
                }
                else if (Tool == MarkTool.Rectangle)
                {
                    RectangleF rectangle = Normalize(Start, End);
                    graphics.DrawRectangle(pen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
                }
                else if (Tool == MarkTool.Arrow)
                {
                    using (AdjustableArrowCap cap = new AdjustableArrowCap(5, 6, true))
                    {
                        pen.CustomEndCap = cap;
                        graphics.DrawLine(pen, Start, End);
                    }
                }
            }
        }

        private static RectangleF Normalize(PointF a, PointF b)
        {
            return new RectangleF(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }
    }

    internal sealed class AnnotationCanvas : Control
    {
        private readonly Bitmap baseImage;
        private readonly List<MarkItem> items = new List<MarkItem>();
        private MarkItem active;
        private RectangleF imageDisplay;
        private float scale = 1;

        public MarkTool ActiveTool = MarkTool.Pen;
        public Color ActiveColor = Color.Red;
        public float Thickness = 4;

        public AnnotationCanvas(Bitmap bitmap)
        {
            baseImage = new Bitmap(bitmap);
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 27, 32);
            Cursor = Cursors.Cross;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            CalculateDisplay();
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(baseImage, imageDisplay);

            GraphicsState state = e.Graphics.Save();
            e.Graphics.TranslateTransform(imageDisplay.X, imageDisplay.Y);
            e.Graphics.ScaleTransform(scale, scale);
            foreach (MarkItem item in items) item.Draw(e.Graphics);
            e.Graphics.Restore(state);

            using (Pen pen = new Pen(Color.FromArgb(90, 255, 255, 255)))
                e.Graphics.DrawRectangle(pen, imageDisplay.X, imageDisplay.Y, imageDisplay.Width, imageDisplay.Height);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF point;
            if (!TryImagePoint(e.Location, out point)) return;

            if (ActiveTool == MarkTool.Text)
            {
                using (TextInputDialog dialog = new TextInputDialog())
                {
                    if (dialog.ShowDialog(FindForm()) == DialogResult.OK && !String.IsNullOrWhiteSpace(dialog.EnteredText))
                    {
                        MarkItem text = NewItem(point);
                        text.Text = dialog.EnteredText;
                        items.Add(text);
                        Invalidate();
                    }
                }
                return;
            }

            active = NewItem(point);
            active.End = point;
            if (ActiveTool == MarkTool.Pen || ActiveTool == MarkTool.Highlighter) active.Points.Add(point);
            items.Add(active);
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (active == null) return;
            PointF point = ToImagePointClamped(e.Location);
            active.End = point;
            if (active.Tool == MarkTool.Pen || active.Tool == MarkTool.Highlighter)
                active.Points.Add(point);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            active = null;
            Capture = false;
        }

        public void Undo()
        {
            if (items.Count == 0) return;
            items.RemoveAt(items.Count - 1);
            Invalidate();
        }

        public void ClearMarks()
        {
            items.Clear();
            Invalidate();
        }

        public Bitmap RenderImage()
        {
            Bitmap result = new Bitmap(baseImage);
            using (Graphics graphics = Graphics.FromImage(result))
                foreach (MarkItem item in items) item.Draw(graphics);
            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) baseImage.Dispose();
            base.Dispose(disposing);
        }

        private MarkItem NewItem(PointF point)
        {
            return new MarkItem
            {
                Tool = ActiveTool,
                Color = ActiveColor,
                Width = Thickness,
                Start = point,
                End = point
            };
        }

        private void CalculateDisplay()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            float availableWidth = Math.Max(1, ClientSize.Width - 32);
            float availableHeight = Math.Max(1, ClientSize.Height - 32);
            scale = Math.Min(availableWidth / baseImage.Width, availableHeight / baseImage.Height);
            if (scale <= 0) scale = 1;
            float width = baseImage.Width * scale;
            float height = baseImage.Height * scale;
            imageDisplay = new RectangleF((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
        }

        private bool TryImagePoint(Point screenPoint, out PointF point)
        {
            CalculateDisplay();
            if (!imageDisplay.Contains(screenPoint)) { point = PointF.Empty; return false; }
            point = new PointF((screenPoint.X - imageDisplay.X) / scale, (screenPoint.Y - imageDisplay.Y) / scale);
            return true;
        }

        private PointF ToImagePointClamped(Point point)
        {
            float x = (point.X - imageDisplay.X) / scale;
            float y = (point.Y - imageDisplay.Y) / scale;
            return new PointF(Math.Max(0, Math.Min(baseImage.Width - 1, x)),
                Math.Max(0, Math.Min(baseImage.Height - 1, y)));
        }
    }

    internal sealed class AnnotationEditor : Form
    {
        private readonly AnnotationCanvas canvas;
        private readonly AppSettings settings;
        private readonly Label status;
        private readonly List<Button> toolButtons = new List<Button>();

        public string SavedPath { get; private set; }

        public AnnotationEditor(Bitmap bitmap, AppSettings appSettings)
        {
            settings = appSettings;
            Text = "轻截 - 标注";
            Icon = AppIcon.Current;
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(900, 600);
            BackColor = Color.FromArgb(24, 27, 32);
            ForeColor = Color.White;
            KeyPreview = true;

            Panel bar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Color.FromArgb(35, 39, 46) };
            canvas = new AnnotationCanvas(bitmap);
            Controls.Add(canvas);
            Controls.Add(bar);
            bar.BringToFront();

            int x = 14;
            AddToolButton(bar, ref x, "画笔", MarkTool.Pen);
            AddToolButton(bar, ref x, "荧光笔", MarkTool.Highlighter);
            AddToolButton(bar, ref x, "矩形", MarkTool.Rectangle);
            AddToolButton(bar, ref x, "箭头", MarkTool.Arrow);
            AddToolButton(bar, ref x, "文字", MarkTool.Text);

            Button colorButton = MakeButton("颜色", x, 11, 62);
            colorButton.BackColor = Color.Red;
            colorButton.Click += delegate
            {
                using (ColorDialog dialog = new ColorDialog())
                {
                    dialog.Color = canvas.ActiveColor;
                    dialog.FullOpen = true;
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        canvas.ActiveColor = dialog.Color;
                        colorButton.BackColor = dialog.Color;
                    }
                }
            };
            bar.Controls.Add(colorButton); x += 70;

            ComboBox thickness = new ComboBox { Left = x, Top = 13, Width = 82, DropDownStyle = ComboBoxStyle.DropDownList };
            thickness.Items.AddRange(new object[] { "2 px", "4 px", "6 px", "10 px", "16 px" });
            thickness.SelectedIndex = 1;
            thickness.SelectedIndexChanged += delegate
            {
                float[] values = new float[] { 2, 4, 6, 10, 16 };
                canvas.Thickness = values[thickness.SelectedIndex];
            };
            bar.Controls.Add(thickness); x += 92;

            Button undo = MakeButton("撤销", x, 11, 60); undo.Click += delegate { canvas.Undo(); }; bar.Controls.Add(undo); x += 68;
            Button clear = MakeButton("清空标注", x, 11, 82); clear.Click += delegate { canvas.ClearMarks(); }; bar.Controls.Add(clear); x += 90;
            Button copy = MakeButton("复制", x, 11, 60); copy.Click += delegate { CopyCurrent(); }; bar.Controls.Add(copy); x += 68;
            Button save = MakeButton("保存并完成", x, 11, 106); save.BackColor = Color.FromArgb(38, 126, 214); save.Click += delegate { SaveAndClose(); }; bar.Controls.Add(save); x += 114;
            Button cancel = MakeButton("取消", x, 11, 60); cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; bar.Controls.Add(cancel);

            status = new Label { AutoSize = true, ForeColor = Color.FromArgb(160, 210, 255), Left = x + 72, Top = 19, Text = "Ctrl+Z 撤销  ·  Ctrl+S 保存" };
            bar.Controls.Add(status);
            SelectTool(MarkTool.Pen);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Z) { canvas.Undo(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.S) { SaveAndClose(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { SaveAndClose(); e.Handled = true; }
            else if (!e.Control && !e.Alt)
            {
                if (e.KeyCode == Keys.P) SelectTool(MarkTool.Pen);
                else if (e.KeyCode == Keys.H) SelectTool(MarkTool.Highlighter);
                else if (e.KeyCode == Keys.R) SelectTool(MarkTool.Rectangle);
                else if (e.KeyCode == Keys.A) SelectTool(MarkTool.Arrow);
                else if (e.KeyCode == Keys.T) SelectTool(MarkTool.Text);
                else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            }
            base.OnKeyDown(e);
        }

        private void AddToolButton(Control parent, ref int x, string text, MarkTool tool)
        {
            Button button = MakeButton(text, x, 11, text.Length > 3 ? 74 : 62);
            button.Tag = tool;
            button.Click += delegate { SelectTool(tool); };
            parent.Controls.Add(button);
            toolButtons.Add(button);
            x += button.Width + 8;
        }

        private void SelectTool(MarkTool tool)
        {
            canvas.ActiveTool = tool;
            foreach (Button button in toolButtons)
                button.BackColor = (MarkTool)button.Tag == tool ? Color.FromArgb(48, 132, 220) : Color.FromArgb(57, 62, 72);
        }

        private Button MakeButton(string text, int x, int y, int width)
        {
            return new Button
            {
                Text = text, Left = x, Top = y, Width = width, Height = 34,
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(57, 62, 72),
                ForeColor = Color.White, FlatAppearance = { BorderSize = 0 }, Cursor = Cursors.Hand
            };
        }

        private void CopyCurrent()
        {
            using (Bitmap image = canvas.RenderImage())
                status.Text = ClipboardHelper.SetImage(image) ? "已复制到剪贴板" : "剪贴板被占用，请再试一次";
        }

        private void SaveAndClose()
        {
            try
            {
                using (Bitmap image = canvas.RenderImage())
                {
                    SavedPath = ImageSaver.Save(image, settings);
                    ClipboardHelper.SetImage(image);
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "轻截", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal sealed class TextInputDialog : Form
    {
        private readonly TextBox input;
        public string EnteredText { get { return input.Text.Trim(); } }

        public TextInputDialog()
        {
            Text = "添加文字";
            Icon = AppIcon.Current;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(420, 126);
            BackColor = Color.FromArgb(35, 39, 46); ForeColor = Color.White;
            Label label = new Label { Text = "输入要标注的文字：", Left = 16, Top = 14, AutoSize = true };
            input = new TextBox { Left = 16, Top = 40, Width = 388 };
            Button ok = new Button { Text = "确定", Left = 246, Top = 79, Width = 76, DialogResult = DialogResult.OK };
            Button cancel = new Button { Text = "取消", Left = 328, Top = 79, Width = 76, DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { label, input, ok, cancel });
            AcceptButton = ok; CancelButton = cancel;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); input.Focus(); }
    }
}
