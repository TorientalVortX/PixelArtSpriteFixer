using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;

namespace PixelArtSpriteFixer;

public class MainForm : Form
{
    private readonly PixelArtPictureBox _previewBefore;
    private readonly PixelArtPictureBox _previewAfter;
    private readonly SplitContainer _splitContainer;
    private readonly Panel _toolbarPanel;
    private readonly Panel _configPanel;
    private readonly Button _btnLoad;
    private readonly Button _btnProcess;
    private readonly Button _btnSave;
    private readonly Button _btnFitBefore;
    private readonly Button _btnFitAfter;
    private readonly Label _lblStatus;
    private readonly ProgressBar _progressBar;
    private readonly NumericUpDown _nudKColors;
    private readonly NumericUpDown _nudMaxIter;
    private readonly NumericUpDown _nudPeakDist;
    private readonly NumericUpDown _nudMinCuts;
    private readonly NumericUpDown _nudFallbackSeg;
    private readonly CheckBox _chkTargetSize;
    private readonly NumericUpDown _nudTargetWidth;
    private readonly NumericUpDown _nudTargetHeight;
    private readonly Label _lblBeforeTitle;
    private readonly Label _lblAfterTitle;

    private Bitmap? _sourceImage;
    private Bitmap? _resultImage;
    private Config _config = new();
    private string? _lastOpenPath;

    public MainForm()
    {
        Text = "Pixel Art Sprite Fixer";
        Size = new Size(1280, 800);
        MinimumSize = new Size(800, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(24, 24, 24);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9f);
        AllowDrop = true;
        Icon = SystemIcons.Application;

        _toolbarPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = Color.FromArgb(36, 36, 36),
            Padding = new Padding(6, 6, 6, 6),
        };

        _btnLoad = MakeButton("Ã°Å¸â€œâ€š Load Image", 110);
        _btnProcess = MakeButton("Ã¢Å¡Â¡ Process", 100);
        _btnProcess.Enabled = false;
        _btnSave = MakeButton("Ã°Å¸â€™Â¾ Save Result", 120);
        _btnSave.Enabled = false;
        _btnFitBefore = MakeButton("Ã°Å¸â€Â Fit Input", 100);
        _btnFitAfter = MakeButton("Ã°Å¸â€Â Fit Result", 100);

        _lblStatus = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Color.FromArgb(160, 160, 160),
            Text = "Ready Ã¢â‚¬â€ drag & drop an image to begin",
        };

        _progressBar = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            Visible = false,
            Width = 120,
            Height = 20,
            Dock = DockStyle.Right,
        };

        _toolbarPanel.Controls.Add(_lblStatus);
        _toolbarPanel.Controls.Add(_progressBar);
        _toolbarPanel.Controls.Add(_btnFitAfter);
        _toolbarPanel.Controls.Add(_btnFitBefore);
        _toolbarPanel.Controls.Add(_btnSave);
        _toolbarPanel.Controls.Add(_btnProcess);
        _toolbarPanel.Controls.Add(_btnLoad);

        _configPanel = new Panel
        {
            Dock = DockStyle.Right,
            Width = 220,
            BackColor = Color.FromArgb(32, 32, 32),
            Padding = new Padding(10),
            AutoScroll = true,
        };

        int yPos = 10;
        AddConfigLabel("Ã¢Å¡â„¢ Configuration", ref yPos, bold: true);
        yPos += 6;
        _nudKColors = AddConfigNumeric("Palette Colors (K):", 1, 256, _config.KColors, ref yPos);
        _nudMaxIter = AddConfigNumeric("Max K-Means Iter:", 1, 100, _config.MaxKMeansIterations, ref yPos);
        _nudPeakDist = AddConfigNumeric("Peak Distance:", 1, 50, _config.PeakDistanceFilter, ref yPos);
        _nudMinCuts = AddConfigNumeric("Min Cuts/Axis:", 2, 100, _config.MinCutsPerAxis, ref yPos);
        _nudFallbackSeg = AddConfigNumeric("Fallback Segments:", 2, 256, _config.FallbackTargetSegments, ref yPos);
        yPos += 6;

        AddConfigLabel("Ã°Å¸â€œÂ Output Size", ref yPos, bold: true);
        yPos += 2;

        _chkTargetSize = new CheckBox
        {
            Text = "Specify target size",
            Location = new Point(10, yPos),
            AutoSize = true,
            ForeColor = Color.FromArgb(200, 200, 200),
            Checked = false,
        };
        _configPanel.Controls.Add(_chkTargetSize);
        yPos += _chkTargetSize.Height + 4;

        _nudTargetWidth = AddConfigNumeric("Width (px):", 1, 4096, 64, ref yPos);
        _nudTargetHeight = AddConfigNumeric("Height (px):", 1, 4096, 64, ref yPos);
        _nudTargetWidth.Enabled = false;
        _nudTargetHeight.Enabled = false;

        _chkTargetSize.CheckedChanged += (_, _) =>
        {
            _nudTargetWidth.Enabled = _chkTargetSize.Checked;
            _nudTargetHeight.Enabled = _chkTargetSize.Checked;
        };

        yPos += 4;

        var btnReset = new Button
        {
            Text = "Reset Defaults",
            Location = new Point(10, yPos),
            Width = 195,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(50, 50, 50),
            ForeColor = Color.White,
        };
        btnReset.Click += (_, _) => ResetConfig();
        _configPanel.Controls.Add(btnReset);

        _splitContainer = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 4,
            BackColor = Color.FromArgb(50, 50, 50),
        };

        _lblBeforeTitle = new Label
        {
            Text = "Ã¢â€“Â¸ Input",
            Dock = DockStyle.Top,
            Height = 24,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(40, 40, 40),
            ForeColor = Color.FromArgb(180, 220, 255),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
        };
        _lblAfterTitle = new Label
        {
            Text = "Ã¢â€“Â¸ Result",
            Dock = DockStyle.Top,
            Height = 24,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(40, 40, 40),
            ForeColor = Color.FromArgb(180, 255, 180),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
        };

        _previewBefore = new PixelArtPictureBox { Dock = DockStyle.Fill };
        _previewAfter = new PixelArtPictureBox { Dock = DockStyle.Fill };

        _splitContainer.Panel1.Controls.Add(_previewBefore);
        _splitContainer.Panel1.Controls.Add(_lblBeforeTitle);
        _splitContainer.Panel2.Controls.Add(_previewAfter);
        _splitContainer.Panel2.Controls.Add(_lblAfterTitle);

        Controls.Add(_splitContainer);
        Controls.Add(_configPanel);
        Controls.Add(_toolbarPanel);

        _btnLoad.Click += OnLoadClick;
        _btnProcess.Click += OnProcessClick;
        _btnSave.Click += OnSaveClick;
        _btnFitBefore.Click += (_, _) => { _previewBefore.FitToView(); _previewBefore.Invalidate(); };
        _btnFitAfter.Click += (_, _) => { _previewAfter.FitToView(); _previewAfter.Invalidate(); };
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;

        Load += (_, _) =>
        {
            _splitContainer.SplitterDistance = _splitContainer.Width / 2;
        };
    }

    private static Button MakeButton(string text, int width)
    {
        return new Button
        {
            Text = text,
            Width = width,
            Height = 34,
            Dock = DockStyle.Left,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(55, 55, 55),
            ForeColor = Color.White,
            Margin = new Padding(2),
            Cursor = Cursors.Hand,
        };
    }

    private void AddConfigLabel(string text, ref int yPos, bool bold = false)
    {
        var lbl = new Label
        {
            Text = text,
            Location = new Point(10, yPos),
            AutoSize = true,
            ForeColor = Color.White,
            Font = bold ? new Font("Segoe UI", 10f, FontStyle.Bold) : Font,
        };
        _configPanel.Controls.Add(lbl);
        yPos += lbl.Height + 4;
    }

    private NumericUpDown AddConfigNumeric(string label, int min, int max, int value, ref int yPos)
    {
        var lbl = new Label
        {
            Text = label,
            Location = new Point(10, yPos),
            AutoSize = true,
            ForeColor = Color.FromArgb(200, 200, 200),
        };
        _configPanel.Controls.Add(lbl);
        yPos += lbl.Height + 2;

        var nud = new NumericUpDown
        {
            Location = new Point(10, yPos),
            Width = 195,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            BackColor = Color.FromArgb(45, 45, 45),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _configPanel.Controls.Add(nud);
        yPos += nud.Height + 10;
        return nud;
    }

    private void ApplyConfigFromUI()
    {
        _config.KColors = (int)_nudKColors.Value;
        _config.MaxKMeansIterations = (int)_nudMaxIter.Value;
        _config.PeakDistanceFilter = (int)_nudPeakDist.Value;
        _config.MinCutsPerAxis = (int)_nudMinCuts.Value;
        _config.FallbackTargetSegments = (int)_nudFallbackSeg.Value;
        _config.TargetWidth = _chkTargetSize.Checked ? (int)_nudTargetWidth.Value : 0;
        _config.TargetHeight = _chkTargetSize.Checked ? (int)_nudTargetHeight.Value : 0;
    }

    private void ResetConfig()
    {
        _config = new Config();
        _nudKColors.Value = _config.KColors;
        _nudMaxIter.Value = _config.MaxKMeansIterations;
        _nudPeakDist.Value = _config.PeakDistanceFilter;
        _nudMinCuts.Value = _config.MinCutsPerAxis;
        _nudFallbackSeg.Value = _config.FallbackTargetSegments;
        _chkTargetSize.Checked = false;
        _nudTargetWidth.Value = 64;
        _nudTargetHeight.Value = 64;
    }

    private void SetStatus(string text) => _lblStatus.Text = text;
    private void SetBusy(bool busy)
    {
        _progressBar.Visible = busy;
        _btnProcess.Enabled = !busy && _sourceImage != null;
        _btnLoad.Enabled = !busy;
    }

    private void LoadImage(string path)
    {
        try
        {
            Bitmap loaded;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
            {
                loaded = new Bitmap(fs);
            }
            var argb = new Bitmap(loaded.Width, loaded.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(argb))
                g.DrawImage(loaded, 0, 0, loaded.Width, loaded.Height);
            loaded.Dispose();

            _sourceImage?.Dispose();
            _sourceImage = argb;
            _previewBefore.Image = _sourceImage;

            _resultImage?.Dispose();
            _resultImage = null;
            _previewAfter.Image = null;

            _btnProcess.Enabled = true;
            _btnSave.Enabled = false;
            _lastOpenPath = Path.GetDirectoryName(path);

            _lblBeforeTitle.Text = $"Ã¢â€“Â¸ Input Ã¢â‚¬â€ {Path.GetFileName(path)}";
            _lblAfterTitle.Text = "Ã¢â€“Â¸ Result";
            SetStatus($"Loaded {argb.Width}Ãƒâ€”{argb.Height} Ã¢â‚¬â€ press Process");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load image:\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnLoadClick(object? sender, EventArgs e)
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Open Pixel Art Image",
            Filter = "Image files|*.png;*.bmp;*.gif;*.jpg;*.jpeg;*.tiff|PNG|*.png|All files|*.*",
            InitialDirectory = _lastOpenPath ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (ofd.ShowDialog() == DialogResult.OK)
            LoadImage(ofd.FileName);
    }

    private async void OnProcessClick(object? sender, EventArgs e)
    {
        if (_sourceImage == null) return;

        ApplyConfigFromUI();
        SetBusy(true);
        SetStatus("Processing...");

        var configCopy = _config.Clone();
        var sourceCopy = (Bitmap)_sourceImage.Clone();

        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Bitmap result = await Task.Run(() => PixelSnapperEngine.Process(sourceCopy, configCopy));
            sw.Stop();

            _resultImage?.Dispose();
            _resultImage = result;
            _previewAfter.Image = _resultImage;
            _btnSave.Enabled = true;

            _lblAfterTitle.Text = $"Ã¢â€“Â¸ Result Ã¢â‚¬â€ {result.Width}Ãƒâ€”{result.Height}";
            SetStatus($"Done in {sw.ElapsedMilliseconds} ms Ã¢â‚¬â€ {_sourceImage.Width}Ãƒâ€”{_sourceImage.Height} Ã¢â€ â€™ {result.Width}Ãƒâ€”{result.Height}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Processing failed:\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("Processing failed");
        }
        finally
        {
            sourceCopy.Dispose();
            SetBusy(false);
        }
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        if (_resultImage == null) return;

        using var sfd = new SaveFileDialog
        {
            Title = "Save Fixed Sprite",
            Filter = "PNG|*.png|BMP|*.bmp|All files|*.*",
            DefaultExt = "png",
            InitialDirectory = _lastOpenPath ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (sfd.ShowDialog() == DialogResult.OK)
        {
            try
            {
                _resultImage.Save(sfd.FileName, System.Drawing.Imaging.ImageFormat.Png);
                SetStatus($"Saved to {sfd.FileName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save:\n{ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            e.Effect = DragDropEffects.Copy;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            LoadImage(files[0]);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        _sourceImage?.Dispose();
        _resultImage?.Dispose();
    }
}
