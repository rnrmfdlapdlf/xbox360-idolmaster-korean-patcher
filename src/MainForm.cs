using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ImasKoreanPatcher
{
    public sealed class MainForm : Form
    {
        private static readonly bool ShowCommunicationPerfectCheat = true;
        private const string HomePageUrl = "https://rnrmfdlapdlf.github.io/";

        private Panel dropPanel;
        private Label sourceStatusLabel;
        private Label titleUpdateStatusLabel;
        private Label dlcStatusLabel;
        private CheckBox doubleAuditionFansCheckBox;
        private CheckBox ensureAuditionPassCountCheckBox;
        private CheckBox doubleLessonGainsCheckBox;
        private CheckBox specialAudition3AlwaysOpenCheckBox;
        private CheckBox activityStopMenuCheckBox;
        private CheckBox koreanKeyboardCheckBox;
        private CheckBox communicationPerfectCheckBox;
        private CheckBox outputIsoCheckBox;
        private CheckBox outputGodCheckBox;
        private CheckBox outputXexCheckBox;
        private XboxButton patchButton;
        private ThemedProgressBar progressBar;
        private TextBox statusTextBox;

        private GameSource selectedSource;
        // xextool.exe 6.3은 Assets\Tools에 함께 들어 있다.
        private readonly string bundledXexToolPath = Path.Combine(
            FindAssetsRoot(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets")),
            Path.Combine("Tools", "xextool.exe"));
        private string selectedTitleUpdatePath;
        private readonly List<string> selectedDlcFolders = new List<string>();
        private BackgroundWorker patchWorker;

        // 작업(본편 1 + DLC 폴더 수)이 바뀔 때 보낸다. 이후 진행률은 이 작업의 몫으로 나눠 보여 준다.
        private sealed class PatchJobStart
        {
            public PatchJobStart(int jobIndex, int jobCount)
            {
                JobIndex = jobIndex;
                JobCount = jobCount;
            }

            public int JobIndex { get; private set; }
            public int JobCount { get; private set; }
        }

        private sealed class PatchProgressUpdate
        {
            public PatchProgressUpdate(string message, bool appendToLog)
            {
                Message = message;
                AppendToLog = appendToLog;
            }

            public string Message { get; private set; }
            public bool AppendToLog { get; private set; }
        }

        public MainForm()
        {
            UiTheme.LoadTitleFont(Path.Combine(
                FindAssetsRoot(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets")),
                Path.Combine("Fonts", "title_Medium.ttf")));

            Text = "아이돌마스터 한글 패치";
            Font = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = UiTheme.PageBackground;
            ForeColor = UiTheme.Text;
            MinimumSize = new Size(1000, 660);
            Size = new Size(1100, 680);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;

            TableLayoutPanel root = new TableLayoutPanel();
            root.ColumnCount = 3;
            root.RowCount = 3;
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(18, 16, 18, 14);
            root.BackColor = BackColor;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 110F));

            dropPanel = BuildDropPanel();
            root.Controls.Add(dropPanel, 0, 0);

            Panel optionsPanel = BuildOptionsPanel();
            root.Controls.Add(optionsPanel, 1, 0);

            Panel buttonPanel = BuildPatchButtonPanel();
            root.Controls.Add(buttonPanel, 2, 0);

            progressBar = new ThemedProgressBar();
            progressBar.Dock = DockStyle.Fill;
            progressBar.Margin = new Padding(0, 0, 0, 4);
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressBar.Value = 0;
            root.Controls.Add(progressBar, 0, 1);
            root.SetColumnSpan(progressBar, 3);

            CardPanel statusCard = new CardPanel();
            statusCard.Dock = DockStyle.Fill;
            statusCard.Margin = new Padding(0);
            statusCard.Padding = new Padding(14, 10, 10, 16);

            statusTextBox = new TextBox();
            statusTextBox.Dock = DockStyle.Fill;
            statusTextBox.BorderStyle = BorderStyle.None;
            statusTextBox.BackColor = UiTheme.CardBackground;
            statusTextBox.ForeColor = UiTheme.Text;
            statusTextBox.ReadOnly = true;
            statusTextBox.Multiline = true;
            statusTextBox.ScrollBars = ScrollBars.Vertical;
            statusTextBox.WordWrap = false;
            statusTextBox.ShortcutsEnabled = true;
            statusTextBox.TabStop = true;
            statusTextBox.Text = String.Join(Environment.NewLine, new string[]
            {
                "원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣고 [한글 패치] 버튼을 눌러 주세요.",
                "TU 파일을 함께 넣으면 타이틀 업데이트가 자동으로 반영됩니다.",
                "DLC 폴더를 함께 넣으면 DLC도 패치합니다."
            });
            statusCard.Controls.Add(statusTextBox);
            root.Controls.Add(statusCard, 0, 2);
            root.SetColumnSpan(statusCard, 3);

            // Dock 순서: 위쪽 막대를 먼저 붙이고, 본문(Fill)은 맨 앞으로 가져와 남은 공간을 채운다.
            Controls.Add(BuildTopBar());
            Controls.Add(root);
            root.BringToFront();

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            UpdateFileStatusDisplay();
        }

        private Panel BuildTopBar()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 60;
            bar.BackColor = UiTheme.TopBarBackground;
            bar.Padding = new Padding(22, 0, 18, 3);
            bar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (SolidBrush line = new SolidBrush(UiTheme.TopBarLine))
                {
                    e.Graphics.FillRectangle(line, 0, bar.Height - 3, bar.Width, 3);
                }
            };

            BrandTitle brandTitle = new BrandTitle("아이돌마스터 한글패치", "v" + Application.ProductVersion, LoadBrandIcon());
            brandTitle.Dock = DockStyle.Left;
            brandTitle.Width = 520;
            brandTitle.BackColor = bar.BackColor;
            bar.Controls.Add(brandTitle);

            XboxButton homePageButton = new XboxButton("배포 사이트", XboxButtonBadge.Y, 11.5F);
            homePageButton.Size = new Size(160, 42);
            homePageButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            homePageButton.Click += OnHomePageButtonClick;
            bar.Controls.Add(homePageButton);
            bar.Resize += delegate
            {
                homePageButton.Location = new Point(
                    bar.ClientSize.Width - bar.Padding.Right - homePageButton.Width,
                    (bar.ClientSize.Height - bar.Padding.Bottom - homePageButton.Height) / 2);
            };

            return bar;
        }

        // 배포 사이트와 같은 아이콘(Resources\brand-icon.png)을 실행 파일 안에서 읽는다.
        private static Image LoadBrandIcon()
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("ImasKoreanPatcher.BrandIcon.png"))
            {
                if (stream == null)
                {
                    return null;
                }

                using (Image image = Image.FromStream(stream))
                {
                    return new Bitmap(image);
                }
            }
        }

        private void OnHomePageButtonClick(object sender, EventArgs e)
        {
            try
            {
                Process.Start(HomePageUrl);
            }
            catch (Exception ex)
            {
                SetStatus("배포 사이트를 열 수 없습니다: " + HomePageUrl + Environment.NewLine + ex.Message);
            }
        }

        private Panel BuildDropPanel()
        {
            CardPanel panel = new CardPanel();
            panel.AllowDrop = true;
            panel.Dock = DockStyle.Fill;
            panel.Margin = new Padding(0, 0, 14, 14);
            panel.Cursor = Cursors.Hand;

            TableLayoutPanel inner = new TableLayoutPanel();
            inner.ColumnCount = 1;
            inner.RowCount = 7;
            inner.Dock = DockStyle.Fill;
            inner.BackColor = UiTheme.CardBackground;
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 12F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 18F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            panel.Controls.Add(inner);
            panel.Controls.Add(new PillLabel("원본 파일"));

            DropZone dropZone = new DropZone(
                "게임·TU 파일·DLC 폴더를 드래그 & 드롭",
                "ISO 파일 · XEX 폴더 · GOD 폴더 지원 (클릭해서 파일 선택)");
            dropZone.Dock = DockStyle.Fill;
            dropZone.Margin = new Padding(0);
            inner.Controls.Add(dropZone, 0, 1);

            sourceStatusLabel = CreateFileStatusLabel();
            inner.Controls.Add(sourceStatusLabel, 0, 3);

            titleUpdateStatusLabel = CreateFileStatusLabel();
            inner.Controls.Add(titleUpdateStatusLabel, 0, 4);

            dlcStatusLabel = CreateFileStatusLabel();
            inner.Controls.Add(dlcStatusLabel, 0, 5);

            AttachDropPanelHandlers(panel);

            return panel;
        }

        private Label CreateFileStatusLabel()
        {
            Label label = new Label();
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.AutoEllipsis = true;
            label.UseMnemonic = false;
            label.Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            label.BackColor = UiTheme.CardBackground;
            label.Margin = new Padding(0);
            return label;
        }

        private void AttachDropPanelHandlers(Control control)
        {
            control.AllowDrop = true;
            control.Click += OnDropPanelClick;
            control.DragEnter += OnDragEnter;
            control.DragDrop += OnDragDrop;
            foreach (Control child in control.Controls)
            {
                AttachDropPanelHandlers(child);
            }
        }

        private Panel BuildOptionsPanel()
        {
            CardPanel panel = new CardPanel();
            panel.Dock = DockStyle.Fill;
            panel.Margin = new Padding(0, 0, 14, 14);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.ColumnCount = 1;
            layout.RowCount = 14;
            layout.Dock = DockStyle.Fill;
            layout.BackColor = UiTheme.CardBackground;
            float sectionHeight = 28F;
            float sectionWithDividerHeight = sectionHeight + SectionLabel.DividerSpace;
            float optionHeight = 26F;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 4F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, sectionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, ShowCommunicationPerfectCheat ? optionHeight : 0F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, sectionWithDividerHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            panel.Controls.Add(layout);
            panel.Controls.Add(new PillLabel("패치 옵션"));

            layout.Controls.Add(CreateSectionLabel("치트", false), 0, 1);

            doubleAuditionFansCheckBox = CreateOptionCheckBox("오디션의 팬 증가량 2배");
            layout.Controls.Add(doubleAuditionFansCheckBox, 0, 2);

            ensureAuditionPassCountCheckBox = CreateOptionCheckBox("오디션의 합격자수 2명이상으로 변경");
            layout.Controls.Add(ensureAuditionPassCountCheckBox, 0, 3);

            doubleLessonGainsCheckBox = CreateOptionCheckBox("레슨의 능력치 상승 2배");
            layout.Controls.Add(doubleLessonGainsCheckBox, 0, 4);

            specialAudition3AlwaysOpenCheckBox = CreateOptionCheckBox("특별 오디션 3 상시 개방");
            specialAudition3AlwaysOpenCheckBox.Enabled = false;
            layout.Controls.Add(specialAudition3AlwaysOpenCheckBox, 0, 5);

            activityStopMenuCheckBox = CreateOptionCheckBox("활동 중단 메뉴 추가");
            activityStopMenuCheckBox.Enabled = false;
            layout.Controls.Add(activityStopMenuCheckBox, 0, 6);

            communicationPerfectCheckBox = CreateOptionCheckBox("영업 결과 항상 퍼펙트");
            communicationPerfectCheckBox.Visible = ShowCommunicationPerfectCheat;
            communicationPerfectCheckBox.TabStop = ShowCommunicationPerfectCheat;
            layout.Controls.Add(communicationPerfectCheckBox, 0, 7);

            // 시스템 키보드는 한 종류만 고를 수 있다(0x3000은 실기에서 일본어만 나옴).
            koreanKeyboardCheckBox = CreateOptionCheckBox("이름 입력 키보드를 한국어로 변경");
            koreanKeyboardCheckBox.Checked = true;
            koreanKeyboardCheckBox.Enabled = false;
            layout.Controls.Add(koreanKeyboardCheckBox, 0, 8);

            layout.Controls.Add(CreateSectionLabel("출력 형식", true), 0, 9);

            // 출력 형식은 여러 개를 함께 고를 수 있다.
            outputIsoCheckBox = CreateOptionCheckBox("ISO");
            outputIsoCheckBox.Checked = true;
            layout.Controls.Add(outputIsoCheckBox, 0, 10);

            outputGodCheckBox = CreateOptionCheckBox("GOD (Games on Demand)");
            layout.Controls.Add(outputGodCheckBox, 0, 11);

            outputXexCheckBox = CreateOptionCheckBox("XEX (폴더 추출형)");
            layout.Controls.Add(outputXexCheckBox, 0, 12);

            return panel;
        }

        private SectionLabel CreateSectionLabel(string text, bool drawDivider)
        {
            SectionLabel label = new SectionLabel(text, drawDivider);
            label.Dock = DockStyle.Fill;
            label.Margin = new Padding(0);
            return label;
        }

        private CheckBox CreateOptionCheckBox(string text)
        {
            CheckBox checkBox = new CheckBox();
            checkBox.Anchor = AnchorStyles.Left;
            checkBox.AutoSize = true;
            checkBox.Text = text;
            checkBox.ForeColor = UiTheme.Text;
            checkBox.BackColor = UiTheme.CardBackground;
            checkBox.Margin = new Padding(4, 0, 0, 0);
            return checkBox;
        }

        private Panel BuildPatchButtonPanel()
        {
            Panel panel = new Panel();
            panel.BackColor = BackColor;
            panel.Dock = DockStyle.Fill;
            panel.Margin = new Padding(0, 0, 0, 14);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.Dock = DockStyle.Fill;
            layout.BackColor = BackColor;
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            panel.Controls.Add(layout);

            patchButton = new XboxButton("한글 패치", XboxButtonBadge.A, 15F);
            patchButton.Anchor = AnchorStyles.None;
            patchButton.Size = new Size(190, 64);
            patchButton.Enabled = false;
            patchButton.Click += OnPatchButtonClick;
            layout.Controls.Add(patchButton, 0, 1);

            return panel;
        }

        private void OnDropPanelClick(object sender, EventArgs e)
        {
            if (patchWorker != null && patchWorker.IsBusy)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "원본 게임 및 TU 파일 선택 (XEX는 default.xex, GOD는 헤더 파일 선택)";
                dialog.Filter = "지원 파일 (*.iso; default.xex; GOD 헤더; TU*)|*.iso;default.xex;*.;TU*;*.xexp;*.tu|ISO files (*.iso)|*.iso|XEX (default.xex)|default.xex|Title Update files (TU*;*.xexp;*.tu)|TU*;*.xexp;*.tu|All files (*.*)|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    SelectRelatedFiles(dialog.FileNames);
                }
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            string[] paths = TryGetDroppedFiles(e);
            e.Effect = HasSupportedFile(paths) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] paths = TryGetDroppedFiles(e);
            if (!HasSupportedFile(paths))
            {
                SetStatus("지원하는 원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더), TU 파일 또는 DLC 폴더를 넣어 주세요.");
                return;
            }

            SelectRelatedFiles(paths);
        }

        private static string[] TryGetDroppedFiles(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return null;
            }

            return e.Data.GetData(DataFormats.FileDrop) as string[];
        }

        private static bool HasSupportedFile(string[] paths)
        {
            if (paths == null)
            {
                return false;
            }

            for (int index = 0; index < paths.Length; index++)
            {
                // 원본 게임이 아닌 폴더는 DLC 폴더로 받는다.
                if (GameSource.TryDetect(paths[index]) != null || IsTitleUpdatePath(paths[index]) || Directory.Exists(paths[index]))
                {
                    return true;
                }
            }

            return false;
        }

        private static string FormatUnsupportedXexToolMessage(string detectedVersion)
        {
            if (String.IsNullOrEmpty(detectedVersion))
            {
                return "내장 xextool.exe 6.3을 확인할 수 없습니다. Assets\\Tools 폴더를 확인해 주세요.";
            }

            return "내장 xextool.exe가 6.3 버전이 아닙니다. 감지된 버전: " + detectedVersion;
        }

        private static bool IsTitleUpdatePath(string path)
        {
            // default.xex나 GOD 헤더도 TU와 같은 매직을 쓰므로, 원본 게임으로 판별되면 TU가 아니다.
            if (String.IsNullOrEmpty(path) || !File.Exists(path) || GameSource.TryDetect(path) != null)
            {
                return false;
            }

            // DLC 패키지도 LIVE로 시작하므로 이름으로 먼저 걸러 낸다. DLC는 폴더로 넣는다.
            if (DlcPatcher.IsPackageFileName(Path.GetFileName(path)))
            {
                return false;
            }

            string extension = Path.GetExtension(path);
            string fileName = Path.GetFileName(path);
            if (String.Equals(extension, ".xexp", StringComparison.OrdinalIgnoreCase)
                || String.Equals(extension, ".tu", StringComparison.OrdinalIgnoreCase)
                || fileName.StartsWith("TU", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            try
            {
                using (FileStream stream = File.OpenRead(path))
                {
                    byte[] magic = new byte[4];
                    if (stream.Read(magic, 0, magic.Length) != magic.Length)
                    {
                        return false;
                    }

                    string signature = Encoding.ASCII.GetString(magic);
                    return signature == "LIVE" || signature == "PIRS" || signature == "CON " || signature == "XEX2";
                }
            }
            catch
            {
                return false;
            }
        }

        private void SelectRelatedFiles(string[] paths)
        {
            int unsupportedCount = 0;
            for (int index = 0; index < paths.Length; index++)
            {
                string path = paths[index];
                GameSource source = GameSource.TryDetect(path);
                if (source != null)
                {
                    selectedSource = source;
                }
                else if (IsTitleUpdatePath(path))
                {
                    selectedTitleUpdatePath = path;
                }
                else if (Directory.Exists(path))
                {
                    string folder = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (!selectedDlcFolders.Exists(delegate(string item) { return String.Equals(item, folder, StringComparison.OrdinalIgnoreCase); }))
                    {
                        selectedDlcFolders.Add(folder);
                    }
                }
                else
                {
                    unsupportedCount++;
                }
            }

            progressBar.Value = 0;
            UpdateFileStatusDisplay();
            int readyCount = (HasSelectedSource() ? 1 : 0)
                + (IsTitleUpdatePath(selectedTitleUpdatePath) ? 1 : 0)
                + selectedDlcFolders.Count;
            if (unsupportedCount > 0)
            {
                SetStatus(String.Format("파일 {0}개 준비됨, 지원하지 않는 파일 {1}개 제외", readyCount, unsupportedCount));
            }
            else
            {
                SetStatus(String.Format("파일 {0}개 준비됨", readyCount));
            }
        }

        private void UpdateFileStatusDisplay()
        {
            SetSourceStatus();
            SetFileStatus(titleUpdateStatusLabel, "(옵션) TU파일", selectedTitleUpdatePath, false);
            SetDlcStatus();

            bool workerBusy = patchWorker != null && patchWorker.IsBusy;
            bool hasXexTool = File.Exists(bundledXexToolPath);
            if (specialAudition3AlwaysOpenCheckBox != null)
            {
                specialAudition3AlwaysOpenCheckBox.Enabled = hasXexTool && !workerBusy;
                if (!hasXexTool)
                {
                    specialAudition3AlwaysOpenCheckBox.Checked = false;
                }
            }

            if (activityStopMenuCheckBox != null)
            {
                activityStopMenuCheckBox.Enabled = hasXexTool && !workerBusy;
                if (!hasXexTool)
                {
                    activityStopMenuCheckBox.Checked = false;
                }
            }

            if (koreanKeyboardCheckBox != null)
            {
                koreanKeyboardCheckBox.Enabled = hasXexTool && !workerBusy;
                if (!hasXexTool)
                {
                    koreanKeyboardCheckBox.Checked = false;
                }
            }

            if (patchButton != null)
            {
                // 원본 게임 패치에는 xextool이 필요하다. DLC만 패치할 때는 필요 없다.
                bool canPatchGame = HasSelectedSource() && hasXexTool;
                bool canPatchDlcOnly = !HasSelectedSource() && selectedDlcFolders.Count > 0;
                patchButton.Enabled = (canPatchGame || canPatchDlcOnly) && !workerBusy;
            }

            if (communicationPerfectCheckBox != null)
            {
                communicationPerfectCheckBox.Enabled = ShowCommunicationPerfectCheat && hasXexTool && !workerBusy;
                if (!hasXexTool)
                {
                    communicationPerfectCheckBox.Checked = false;
                }
            }
        }

        private bool HasSelectedSource()
        {
            return selectedSource != null && selectedSource.Exists();
        }

        private void SetSourceStatus()
        {
            if (HasSelectedSource())
            {
                sourceStatusLabel.Text = "✅ 원본 게임 [" + selectedSource.KindLabel + "]  —  " + selectedSource.DisplayName;
                sourceStatusLabel.ForeColor = UiTheme.Ready;
            }
            else
            {
                sourceStatusLabel.Text = "❌ (필수) 원본 게임 (ISO / XEX / GOD)";
                sourceStatusLabel.ForeColor = UiTheme.Missing;
            }
        }

        private void SetDlcStatus()
        {
            if (selectedDlcFolders.Count > 0)
            {
                List<string> names = new List<string>();
                foreach (string folder in selectedDlcFolders)
                {
                    names.Add(Path.GetFileName(folder));
                }

                dlcStatusLabel.Text = "✅ (옵션) DLC 폴더  —  " + String.Join(", ", names.ToArray());
                dlcStatusLabel.ForeColor = UiTheme.Ready;
            }
            else
            {
                dlcStatusLabel.Text = "○ (옵션) DLC 폴더";
                dlcStatusLabel.ForeColor = UiTheme.SubText;
            }
        }

        private static void SetFileStatus(Label label, string caption, string path, bool required)
        {
            if (label == null)
            {
                return;
            }

            bool ready = File.Exists(path);
            if (ready)
            {
                label.Text = "✅ " + caption + "  —  " + Path.GetFileName(path);
                label.ForeColor = UiTheme.Ready;
            }
            else if (required)
            {
                label.Text = "❌ " + caption;
                label.ForeColor = UiTheme.Missing;
            }
            else
            {
                label.Text = "○ " + caption;
                label.ForeColor = UiTheme.SubText;
            }
        }

        private void OnPatchButtonClick(object sender, EventArgs e)
        {
            bool patchGame = HasSelectedSource();
            if (!patchGame && selectedDlcFolders.Count == 0)
            {
                SetStatus("패치할 원본 게임(ISO / XEX / GOD)을 먼저 넣어 주세요.");
                return;
            }

            bool outputIso = outputIsoCheckBox.Checked;
            bool outputGod = outputGodCheckBox.Checked;
            bool outputXex = outputXexCheckBox.Checked;
            if (patchGame && !outputIso && !outputGod && !outputXex)
            {
                SetStatus("출력 형식을 하나 이상 선택해 주세요.");
                return;
            }

            GameSource source = patchGame ? selectedSource : null;
            string[] dlcFolders = selectedDlcFolders.ToArray();
            string xexToolPath = bundledXexToolPath;
            string titleUpdatePath = selectedTitleUpdatePath;
            // TU 파일을 넣었으면 타이틀 업데이트를 항상 반영한다.
            bool applyTitleUpdate = IsTitleUpdatePath(titleUpdatePath);
            bool unlockSpecialAudition3 = specialAudition3AlwaysOpenCheckBox != null && specialAudition3AlwaysOpenCheckBox.Checked;
            bool addActivityStopMenu = activityStopMenuCheckBox != null && activityStopMenuCheckBox.Checked;
            bool koreanKeyboard = koreanKeyboardCheckBox != null && koreanKeyboardCheckBox.Checked;
            string detectedXexToolVersion;
            if (patchGame && !XexToolValidator.IsSupported(xexToolPath, out detectedXexToolVersion))
            {
                SetStatus(FormatUnsupportedXexToolMessage(detectedXexToolVersion));
                return;
            }

            bool doubleAuditionFans = doubleAuditionFansCheckBox != null && doubleAuditionFansCheckBox.Checked;
            bool ensureAuditionPassCount = ensureAuditionPassCountCheckBox != null && ensureAuditionPassCountCheckBox.Checked;
            bool doubleLessonGains = doubleLessonGainsCheckBox != null && doubleLessonGainsCheckBox.Checked;
            bool communicationPerfect = ShowCommunicationPerfectCheat && communicationPerfectCheckBox != null && communicationPerfectCheckBox.Checked;
            patchButton.Enabled = false;
            doubleAuditionFansCheckBox.Enabled = false;
            ensureAuditionPassCountCheckBox.Enabled = false;
            doubleLessonGainsCheckBox.Enabled = false;
            specialAudition3AlwaysOpenCheckBox.Enabled = false;
            activityStopMenuCheckBox.Enabled = false;
            koreanKeyboardCheckBox.Enabled = false;
            communicationPerfectCheckBox.Enabled = false;
            outputIsoCheckBox.Enabled = false;
            outputGodCheckBox.Enabled = false;
            outputXexCheckBox.Enabled = false;
            dropPanel.Enabled = false;
            progressBar.Value = 0;
            SetStatus("패치 실행 중...");

            patchWorker = new BackgroundWorker();
            patchWorker.WorkerReportsProgress = true;
            patchWorker.DoWork += delegate(object workerSender, DoWorkEventArgs workerArgs)
            {
                RunPatches(
                    (BackgroundWorker)workerSender,
                    dlcFolders,
                    source,
                    xexToolPath,
                    titleUpdatePath,
                    applyTitleUpdate,
                    doubleAuditionFans,
                    ensureAuditionPassCount,
                    doubleLessonGains,
                    unlockSpecialAudition3,
                    addActivityStopMenu,
                    communicationPerfect,
                    koreanKeyboard,
                    outputIso,
                    outputGod,
                    outputXex);
            };
            int jobIndex = 0;
            int jobCount = 1;
            patchWorker.ProgressChanged += delegate(object workerSender, ProgressChangedEventArgs progressArgs)
            {
                PatchJobStart jobStart = progressArgs.UserState as PatchJobStart;
                if (jobStart != null)
                {
                    jobIndex = jobStart.JobIndex;
                    jobCount = jobStart.JobCount;
                }

                if (progressArgs.ProgressPercentage >= 0)
                {
                    int overall = (jobIndex * 100 + progressArgs.ProgressPercentage) / jobCount;
                    progressBar.Value = Math.Max(progressBar.Minimum, Math.Min(progressBar.Maximum, overall));
                }
                PatchProgressUpdate update = progressArgs.UserState as PatchProgressUpdate;
                if (update != null && update.AppendToLog)
                {
                    AppendStatus(update.Message);
                }
            };
            patchWorker.RunWorkerCompleted += delegate(object workerSender, RunWorkerCompletedEventArgs completedArgs)
            {
                dropPanel.Enabled = true;
                doubleAuditionFansCheckBox.Enabled = true;
                ensureAuditionPassCountCheckBox.Enabled = true;
                doubleLessonGainsCheckBox.Enabled = true;
                outputIsoCheckBox.Enabled = true;
                outputGodCheckBox.Enabled = true;
                outputXexCheckBox.Enabled = true;
                UpdateFileStatusDisplay();
                if (completedArgs.Error != null)
                {
                    ShowPatchError(completedArgs.Error);
                    return;
                }
            };
            patchWorker.RunWorkerAsync();
        }

        private void ShowPatchError(Exception error)
        {
            foreach (string line in FormatGameError(error))
            {
                AppendStatus(line);
            }
        }

        // 게임 파일이 예상한 원본과 다르면 "원본 게임이 아닙니다."를 먼저 알리고, 자세한 이유를 덧붙인다.
        private static string[] FormatGameError(Exception error)
        {
            for (Exception current = error; current != null; current = current.InnerException)
            {
                if (current is GameDataException)
                {
                    return new string[]
                    {
                        "오류: 원본 게임이 아닙니다. 패치하지 않은 원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣어 주세요.",
                        "상세: " + current.Message
                    };
                }
            }

            return new string[] { "오류: " + error.Message };
        }

        // 원본 게임을 먼저 패치하고, DLC 폴더가 있으면 이어서 하나씩 패치한다.
        // 하나가 실패해도 나머지는 계속하고, 끝에 실패한 항목을 모아 알린다.
        private void RunPatches(
            BackgroundWorker worker,
            string[] dlcFolders,
            GameSource source,
            string xexToolPath,
            string titleUpdatePath,
            bool applyTitleUpdate,
            bool doubleAuditionFans,
            bool ensureAuditionPassCount,
            bool doubleLessonGains,
            bool unlockSpecialAudition3,
            bool addActivityStopMenu,
            bool communicationPerfect,
            bool koreanKeyboard,
            bool outputIso,
            bool outputGod,
            bool outputXex)
        {
            int jobCount = dlcFolders.Length + (source != null ? 1 : 0);
            int jobIndex = 0;
            List<string> failures = new List<string>();

            if (source != null)
            {
                worker.ReportProgress(0, new PatchJobStart(jobIndex, jobCount));
                try
                {
                    RunIsoRoundTrip(
                        worker,
                        source,
                        xexToolPath,
                        titleUpdatePath,
                        applyTitleUpdate,
                        doubleAuditionFans,
                        ensureAuditionPassCount,
                        doubleLessonGains,
                        unlockSpecialAudition3,
                        addActivityStopMenu,
                        communicationPerfect,
                        koreanKeyboard,
                        outputIso,
                        outputGod,
                        outputXex);
                }
                catch (Exception error)
                {
                    if (dlcFolders.Length == 0)
                    {
                        throw;
                    }

                    foreach (string line in FormatGameError(error))
                    {
                        ReportStage(worker, 100, line);
                    }

                    failures.Add("원본 게임");
                }

                jobIndex++;
            }
            else if (dlcFolders.Length > 0)
            {
                ReportStage(worker, 0, "DLC만 패치합니다. 같은 버전 패처로 패치한 본편이 있어야 DLC 한글이 보입니다.");
            }

            if (dlcFolders.Length > 0)
            {
                DlcPatcher dlcPatcher = new DlcPatcher(FindAssetsRoot(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets")));
                foreach (string folder in dlcFolders)
                {
                    worker.ReportProgress(0, new PatchJobStart(jobIndex, jobCount));
                    ReportStage(worker, 0, "DLC 패치 시작: " + folder);
                    try
                    {
                        DlcPatchResult result = dlcPatcher.Patch(
                            folder,
                            delegate(int percent, string message) { Report(worker, percent, message); },
                            delegate(string line) { ReportStage(worker, -1, line); });
                        ReportStage(worker, 100, FormatDlcSummary(result));
                    }
                    catch (Exception error)
                    {
                        ReportStage(worker, 100, "DLC 오류: " + Path.GetFileName(folder) + " - " + error.Message);
                        failures.Add(Path.GetFileName(folder));
                    }

                    jobIndex++;
                }
            }

            if (failures.Count > 0)
            {
                throw new InvalidOperationException("실패한 항목이 있습니다: " + String.Join(", ", failures.ToArray()));
            }
        }

        private static string FormatDlcSummary(DlcPatchResult result)
        {
            string summary = String.Format(
                "DLC 완료: 패키지 {0:N0}개, 카탈로그 이미지 {1:N0}개, 아이도라 대사 {2:N0}개 반영, {3}",
                result.PackagesPatched,
                result.CatalogImagesPatched,
                result.IdolDramaMessagesPatched,
                result.OutputDirectory);
            if (result.MissingCatalogs.Count > 0)
            {
                List<string> missing = new List<string>();
                foreach (int catalog in result.MissingCatalogs)
                {
                    missing.Add(catalog.ToString());
                }

                summary += Environment.NewLine + "DLC 없음(건너뜀): 카탈로그 " + String.Join(", ", missing.ToArray());
            }

            return summary;
        }

        private void RunIsoRoundTrip(
            BackgroundWorker worker,
            GameSource source,
            string xexToolPath,
            string titleUpdatePath,
            bool applyTitleUpdate,
            bool doubleAuditionFans,
            bool ensureAuditionPassCount,
            bool doubleLessonGains,
            bool unlockSpecialAudition3,
            bool addActivityStopMenu,
            bool communicationPerfect,
            bool koreanKeyboard,
            bool outputIso,
            bool outputGod,
            bool outputXex)
        {
            ReportStage(worker, 8, "원본 게임 확인 중...");
            if (source == null || !source.Exists())
            {
                throw new FileNotFoundException("선택한 원본 게임이 존재하지 않습니다.", source == null ? null : source.Path);
            }

            string assetRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
            assetRoot = FindAssetsRoot(assetRoot);
            string exisoPath = Path.Combine(assetRoot, Path.Combine("Tools", "exiso.exe"));
            if (!File.Exists(exisoPath))
            {
                throw new FileNotFoundException("exiso.exe를 찾을 수 없습니다.", exisoPath);
            }

            string iso2GodPath = Path.Combine(assetRoot, Path.Combine("Tools", "iso2god.exe"));
            if (outputGod && !File.Exists(iso2GodPath))
            {
                throw new FileNotFoundException("iso2god.exe를 찾을 수 없습니다.", iso2GodPath);
            }

            string translationsPath = Path.Combine(assetRoot, "translations_text_id_ko.jsonl");
            if (!File.Exists(translationsPath))
            {
                throw new FileNotFoundException("번역 데이터를 찾을 수 없습니다.", translationsPath);
            }

            string defaultXexTranslationsPath = Path.Combine(assetRoot, "default_xex_text_id_ko.jsonl");
            if (!File.Exists(defaultXexTranslationsPath))
            {
                throw new FileNotFoundException("default.xex 번역 데이터를 찾을 수 없습니다.", defaultXexTranslationsPath);
            }

            string bxrTranslationsPath = Path.Combine(assetRoot, "bxr_texts.jsonl");
            if (!File.Exists(bxrTranslationsPath))
            {
                throw new FileNotFoundException("BXR 번역 데이터를 찾을 수 없습니다.", bxrTranslationsPath);
            }

            string remapPath = Path.Combine(assetRoot, Path.Combine("Remap", "xbox_hangul_unicode_font.json"));
            if (!File.Exists(remapPath))
            {
                throw new FileNotFoundException("한글 remap 데이터를 찾을 수 없습니다.", remapPath);
            }

            string outputDirectory = source.OutputDirectory;
            string baseName = source.BaseName;
            string workRoot = GetAvailableDirectoryPath(Path.Combine(outputDirectory, baseName + "_patcher_work"));
            string extractRoot = Path.Combine(workRoot, "xiso_root");

            // ISO는 체크했을 때만 원본 옆에 남긴다. GOD만 만들 때는 작업 폴더 안에 임시로 만들고 함께 지운다.
            string outputIsoPath = outputIso
                ? GetAvailableFilePath(Path.Combine(outputDirectory, baseName + "_repacked.iso"))
                : Path.Combine(workRoot, baseName + "_repacked.iso");
            string outputGodDirectory = outputGod
                ? GetAvailableDirectoryPath(Path.Combine(outputDirectory, baseName + "_GOD"))
                : null;
            string outputXexDirectory = outputXex
                ? GetAvailableDirectoryPath(Path.Combine(outputDirectory, baseName + "_XEX"))
                : null;

            try
            {
                Directory.CreateDirectory(extractRoot);
                PrepareExtractedGame(worker, source, exisoPath, workRoot, extractRoot);

                bool titleUpdateApplied = false;
                if (applyTitleUpdate)
                {
                    ReportStage(worker, 27, "타이틀 업데이트 반영 중...");
                    TitleUpdatePatcher.Apply(
                        extractRoot,
                        xexToolPath,
                        titleUpdatePath,
                        workRoot,
                        delegate(int percent, string message)
                        {
                            Report(worker, percent, message);
                        });
                    titleUpdateApplied = true;
                }

                ReportStage(worker, 32, "번역/remap 데이터 로드 중...");
                var translations = JsonTranslationStore.Load(translationsPath);
                var defaultXexTranslations = JsonTranslationStore.Load(defaultXexTranslationsPath);
                var bxrTranslations = BxrTextTranslationStore.Load(bxrTranslationsPath);
                HangulRemapper remapper = HangulRemapper.Load(remapPath);
                remapper.ValidateAll(translations.Values);
                remapper.ValidateAll(defaultXexTranslations.Values);
                remapper.ValidateAll(BxrTextTranslationStore.EnumerateTranslationTexts(bxrTranslations.Values));
                XboxTextPatcher textPatcher = new XboxTextPatcher(translations, remapper);

                ReportStage(worker, 35, "게임 텍스트 번역 중...");
                TranslationPatchResult patchResult = textPatcher.PatchExtractedRoot(
                    extractRoot,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                if (patchResult.MsgEntriesPatched == 0)
                {
                    throw new GameDataException("반영된 번역 문자열이 0개입니다.");
                }

                CreditLinePatchResult creditLineResult = null;
                /*
                Disabled: m0377 renders a fallback glyph in the credits screen.
                Keep this as a last-resort credit marker if no cleaner display path is found.
                creditLineResult = CreditLinePatcher.PatchExtractedRoot(
                    extractRoot,
                    remapper,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });
                ValidateCreditLinePatch(creditLineResult);
                */

                ReportStage(worker, 70, "BXR 번역 중...");
                BxrTextPatcher bxrPatcher = new BxrTextPatcher(bxrTranslations, remapper);
                BxrPatchResult bxrResult = bxrPatcher.PatchExtractedRoot(
                    extractRoot,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                if (bxrTranslations.Count > 0 && bxrResult.StringsPatched == 0)
                {
                    throw new GameDataException("BXR에 반영된 문자열이 0개입니다.");
                }

                ReportStage(worker, 72, "대사 시작 위치 조정 중...");
                DialogueLayoutPatcher.PatchExtractedRoot(extractRoot);

                LessonGainPatchResult lessonGainResult = null;
                if (doubleLessonGains)
                {
                    ReportStage(worker, 72, "레슨 능력치 상승 2배 적용 중...");
                    LessonGainPatcher lessonGainPatcher = new LessonGainPatcher();
                    lessonGainResult = lessonGainPatcher.PatchExtractedRoot(
                        extractRoot,
                        delegate(int percent, string message)
                        {
                            Report(worker, percent, message);
                        });

                    if (!lessonGainResult.TargetBnaFound || lessonGainResult.TargetBxrEntriesSeen != 1)
                    {
                        throw new GameDataException("레슨 능력치 패치 대상을 찾을 수 없습니다.");
                    }

                    if (lessonGainResult.NonzeroValuesPatched == 0 && lessonGainResult.NonzeroValuesAlreadyPatched == 0)
                    {
                        throw new GameDataException("레슨 능력치 상승 2배에 반영된 필드가 0개입니다.");
                    }
                }

                AuditionFanPatchResult auditionFanResult = null;
                if (doubleAuditionFans || ensureAuditionPassCount)
                {
                    ReportStage(worker, 73, "오디션 옵션 적용 중...");
                    AuditionFanPatcher auditionFanPatcher = new AuditionFanPatcher();
                    auditionFanResult = auditionFanPatcher.PatchExtractedRoot(
                        extractRoot,
                        doubleAuditionFans,
                        ensureAuditionPassCount,
                        delegate(int percent, string message)
                        {
                            Report(worker, percent, message);
                        });

                    if (auditionFanResult.TargetBxrFilesSeen == 0)
                    {
                        throw new GameDataException("오디션 팬 증가량 패치 대상을 찾을 수 없습니다.");
                    }

                    if (doubleAuditionFans && auditionFanResult.FanValuesPatched == 0 && auditionFanResult.FanValuesAlreadyPatched == 0)
                    {
                        throw new GameDataException("오디션 팬 증가량에 반영된 필드가 0개입니다.");
                    }

                    if (ensureAuditionPassCount && auditionFanResult.PassValuesPatched == 0 && auditionFanResult.PassValuesAlreadyAtLeastTwo == 0)
                    {
                        throw new GameDataException("오디션 합격자수에 반영된 필드가 0개입니다.");
                    }
                }

                ReportStage(worker, 75, "이미지 리소스 적용 중...");
                ImageTexturePatcher imagePatcher = ImageTexturePatcher.Load(assetRoot);
                ImageTexturePatchResult imageResult = imagePatcher.PatchExtractedRoot(
                    extractRoot,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                int imageTexturesChanged = imageResult.EntriesPatched + imageResult.EntriesAdded;
                if (imageResult.ManifestRows > 0 && imageTexturesChanged == 0)
                {
                    throw new GameDataException("이미지에 반영된 텍스처가 0개입니다.");
                }

                if (imageResult.MissingAssets > 0 || imageResult.MissingBnaFiles > 0 || imageResult.MissingEntries > 0 || imageResult.Errors > 0)
                {
                    throw new InvalidOperationException(
                        String.Format(
                            "이미지 패치 중 누락이 있습니다. 이미지 파일 {0:N0}개, BNA {1:N0}개, 항목 {2:N0}개, 오류 {3:N0}개",
                            imageResult.MissingAssets,
                            imageResult.MissingBnaFiles,
                            imageResult.MissingEntries,
                            imageResult.Errors));
                }

                ReportStage(worker, 78, "XEX 번역 중...");
                XexTextPatcher xexPatcher = new XexTextPatcher(defaultXexTranslations, remapper);
                XexPatchResult xexResult = xexPatcher.PatchExtractedRoot(
                    extractRoot,
                    xexToolPath,
                    workRoot,
                    true,
                    unlockSpecialAudition3,
                    addActivityStopMenu,
                    communicationPerfect,
                    koreanKeyboard,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                if (unlockSpecialAudition3 &&
                    xexResult.SpecialAudition3GatesPatched == 0 &&
                    xexResult.SpecialAudition3GatesAlreadyPatched == 0)
                {
                    throw new GameDataException("특별 오디션 3 상시 개방 패치가 반영되지 않았습니다.");
                }

                if (addActivityStopMenu &&
                    xexResult.ActivityStopMenusPatched == 0 &&
                    xexResult.ActivityStopMenusAlreadyPatched == 0)
                {
                    throw new GameDataException("활동 중단 메뉴 패치가 반영되지 않았습니다.");
                }

                if (koreanKeyboard && !xexResult.KoreanKeyboardApplied)
                {
                    throw new GameDataException("한국어 키보드 패치가 반영되지 않았습니다.");
                }

                if (communicationPerfect &&
                    (xexResult.CommunicationPerfect == null ||
                     xexResult.CommunicationPerfect.ResultBranchesPatched +
                     xexResult.CommunicationPerfect.ResultBranchesAlreadyPatched != 1))
                {
                    throw new GameDataException("영업 결과 퍼펙트 판정 패치가 반영되지 않았습니다.");
                }

                ReportStage(worker, 82, "폰트 적용 중...");
                FontPatchRunner.PatchExtractedRoot(
                    extractRoot,
                    assetRoot,
                    workRoot,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                ReportStage(worker, 89, "최종 리소스 정리 중...");
                BootLogoInfoPatchResult bootLogoInfoResult = BootLogoInfoPatcher.PatchExtractedRoot(
                    extractRoot,
                    assetRoot,
                    delegate(int percent, string message)
                    {
                        Report(worker, percent, message);
                    });

                if (!bootLogoInfoResult.TargetBnaFound)
                {
                    throw new GameDataException("필수 리소스 파일을 찾을 수 없습니다.");
                }

                if (!bootLogoInfoResult.TargetEntryFound)
                {
                    throw new GameDataException("필수 리소스 항목을 찾을 수 없습니다.");
                }

                if (!bootLogoInfoResult.EndingEntriesFound)
                {
                    throw new GameDataException("엔딩 패치 정보 로고 항목을 찾을 수 없습니다.");
                }

                List<string> outputPaths = new List<string>();
                if (outputIso || outputGod)
                {
                    ReportStage(worker, 90, "번역된 파일로 ISO 재생성 중...");
                    RunTool(
                        exisoPath,
                        "-c " + QuoteArgument(extractRoot) + " " + QuoteArgument(outputIsoPath),
                        Path.GetDirectoryName(exisoPath));

                    if (!File.Exists(outputIsoPath))
                    {
                        throw new FileNotFoundException("재생성된 ISO를 찾을 수 없습니다.", outputIsoPath);
                    }

                    if (new FileInfo(outputIsoPath).Length == 0)
                    {
                        throw new InvalidOperationException("재생성된 ISO 파일 크기가 0입니다.");
                    }

                    if (outputIso)
                    {
                        outputPaths.Add(outputIsoPath);
                    }
                }

                if (outputGod)
                {
                    ReportStage(worker, 94, "ISO를 GOD 형식으로 변환 중...");
                    Directory.CreateDirectory(outputGodDirectory);
                    RunTool(
                        iso2GodPath,
                        QuoteArgument(outputIsoPath) + " " + QuoteArgument(outputGodDirectory),
                        Path.GetDirectoryName(iso2GodPath));

                    if (Directory.GetFiles(outputGodDirectory, "*", SearchOption.AllDirectories).Length == 0)
                    {
                        throw new InvalidOperationException("GOD 변환 결과가 비어 있습니다.");
                    }

                    outputPaths.Add(outputGodDirectory);
                }

                if (outputXex)
                {
                    // ISO/GOD를 다 만든 뒤, 패치된 폴더를 그대로 결과 폴더로 옮긴다(같은 드라이브라 복사 없이 옮겨진다).
                    ReportStage(worker, 97, "XEX 폴더 저장 중...");
                    Directory.Move(extractRoot, outputXexDirectory);
                    outputPaths.Add(outputXexDirectory);
                }

                ReportStage(worker, 99, "임시 작업 폴더 정리 중...");
                DeleteTemporaryWorkDirectory(workRoot, outputDirectory, baseName + "_patcher_work");

                ReportStage(
                    worker,
                    100,
                    String.Format(
                        "완료: BNA {0:N0}개, BXR {1:N0}개, 이미지 {2:N0}개, XEX {3:N0}개 문자열 반영{4}{5}, {6}",
                        patchResult.MsgEntriesPatched,
                        bxrResult.StringsPatched,
                        imageTexturesChanged,
                        xexResult.StringsPatched,
                        FormatCreditLineSummary(creditLineResult),
                        FormatCommunicationPerfectSummary(xexResult.CommunicationPerfect) + FormatAuditionFanSummary(auditionFanResult) + FormatLessonGainSummary(lessonGainResult) + FormatSpecialAudition3Summary(xexResult) + FormatActivityStopMenuSummary(xexResult) + FormatKoreanKeyboardSummary(xexResult) + FormatTitleUpdateSummary(titleUpdateApplied),
                        String.Join(", ", outputPaths.ToArray())));
            }
            catch
            {
                // 중간에 실패하면 이번 실행에서 만든 작업 폴더와 덜 만들어진 결과물을 지우고, 오류는 그대로 알린다.
                ReportStage(worker, 0, "오류가 발생해 임시 파일을 정리하는 중...");
                CleanUpFailedRun(workRoot, outputDirectory, baseName, outputIso ? outputIsoPath : null, outputGodDirectory, outputXexDirectory);
                throw;
            }
        }

        // 결과물 경로는 실행을 시작할 때 비어 있는 이름으로 골랐으므로, 남아 있다면 이번 실행에서 만든 것이다.
        private static void CleanUpFailedRun(
            string workRoot,
            string outputDirectory,
            string baseName,
            string outputIsoPath,
            string outputGodDirectory,
            string outputXexDirectory)
        {
            TryCleanUp(delegate { DeleteTemporaryWorkDirectory(workRoot, outputDirectory, baseName + "_patcher_work"); });
            TryCleanUp(delegate
            {
                if (outputIsoPath != null && File.Exists(outputIsoPath))
                {
                    File.Delete(outputIsoPath);
                }
            });
            TryCleanUp(delegate { DeleteOutputDirectory(outputGodDirectory); });
            TryCleanUp(delegate { DeleteOutputDirectory(outputXexDirectory); });
        }

        private static void DeleteOutputDirectory(string directory)
        {
            if (directory != null && Directory.Exists(directory))
            {
                EnsureDirectoryTreeHasNoReparsePoints(directory);
                Directory.Delete(directory, true);
            }
        }

        // 정리 중에 생긴 오류가 원래 오류를 가리지 않도록 삼킨다.
        private static void TryCleanUp(Action cleanUp)
        {
            try
            {
                cleanUp();
            }
            catch (Exception)
            {
            }
        }

        // 원본 게임(ISO / XEX 폴더 / GOD)을 작업 폴더에 풀어 놓는다. 원본은 건드리지 않는다.
        private static void PrepareExtractedGame(
            BackgroundWorker worker,
            GameSource source,
            string exisoPath,
            string workRoot,
            string extractRoot)
        {
            switch (source.Kind)
            {
                case GameSourceKind.XexFolder:
                    ReportStage(worker, 12, "원본 XEX 폴더 복사 중...");
                    CopyDirectory(source.Path, extractRoot);
                    break;

                case GameSourceKind.God:
                    ReportStage(worker, 12, "원본 GOD를 ISO로 복원 중...");
                    string godIsoPath = Path.Combine(workRoot, "source_from_god.iso");
                    GodImageReader.WriteIso(
                        source.GodDataDirectory,
                        godIsoPath,
                        delegate(int done, int total)
                        {
                            Report(worker, 12 + 6 * done / total, String.Format("GOD 데이터 읽는 중... ({0}/{1})", done, total));
                        });
                    ExtractIso(worker, exisoPath, godIsoPath, extractRoot);
                    File.Delete(godIsoPath);
                    break;

                default:
                    ExtractIso(worker, exisoPath, source.Path, extractRoot);
                    break;
            }

            if (!File.Exists(Path.Combine(extractRoot, "default.xex")))
            {
                throw new GameDataException("원본 게임에서 default.xex를 찾을 수 없습니다.");
            }
        }

        private static void ExtractIso(BackgroundWorker worker, string exisoPath, string isoPath, string extractRoot)
        {
            ReportStage(worker, 20, "원본 ISO 해제 중...");
            RunTool(
                exisoPath,
                "-x -d " + QuoteArgument(extractRoot) + " " + QuoteArgument(isoPath),
                Path.GetDirectoryName(exisoPath));
        }

        private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
        {
            Directory.CreateDirectory(destinationDirectory);
            foreach (string file in Directory.GetFiles(sourceDirectory))
            {
                File.Copy(file, Path.Combine(destinationDirectory, Path.GetFileName(file)));
            }

            foreach (string directory in Directory.GetDirectories(sourceDirectory))
            {
                CopyDirectory(directory, Path.Combine(destinationDirectory, Path.GetFileName(directory)));
            }
        }

        internal static void DeleteTemporaryWorkDirectory(string workRoot, string isoDirectory, string expectedName)
        {
            string fullWorkRoot = new DirectoryInfo(Path.GetFullPath(workRoot)).FullName;
            string fullIsoDirectory = new DirectoryInfo(Path.GetFullPath(isoDirectory)).FullName;
            DirectoryInfo workDirectory = new DirectoryInfo(fullWorkRoot);
            if (!workDirectory.Exists)
            {
                return;
            }

            DirectoryInfo parent = workDirectory.Parent;
            if (parent == null || !String.Equals(parent.FullName, fullIsoDirectory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("임시 작업 폴더가 ISO 폴더 바로 아래에 있지 않습니다.");
            }

            if (!IsTemporaryWorkDirectoryName(workDirectory.Name, expectedName))
            {
                throw new InvalidOperationException("임시 작업 폴더 이름이 예상한 형식과 다릅니다.");
            }

            EnsureDirectoryTreeHasNoReparsePoints(workDirectory.FullName);
            Directory.Delete(workDirectory.FullName, true);
        }

        private static bool IsTemporaryWorkDirectoryName(string name, string expectedName)
        {
            if (String.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string numberedPrefix = expectedName + "_";
            if (!name.StartsWith(numberedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string suffix = name.Substring(numberedPrefix.Length);
            if (suffix.Length == 0)
            {
                return false;
            }

            for (int index = 0; index < suffix.Length; index++)
            {
                if (!Char.IsDigit(suffix[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private static void EnsureDirectoryTreeHasNoReparsePoints(string directoryPath)
        {
            if ((File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("임시 작업 폴더에 재분석 지점이 있어 안전하게 삭제할 수 없습니다.");
            }

            string[] entries = Directory.GetFileSystemEntries(directoryPath);
            for (int index = 0; index < entries.Length; index++)
            {
                FileAttributes attributes = File.GetAttributes(entries[index]);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("임시 작업 폴더에 재분석 지점이 있어 안전하게 삭제할 수 없습니다.");
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    EnsureDirectoryTreeHasNoReparsePoints(entries[index]);
                }
            }
        }

        private static void ValidateCreditLinePatch(CreditLinePatchResult result)
        {
            if (result == null || result.Errors > 0)
            {
                throw new GameDataException("크레딧 문구 패치에 실패했습니다.");
            }

            if (!result.TargetBnaFound)
            {
                throw new GameDataException("크레딧 문구 패치 대상 initialFix.bna를 찾을 수 없습니다.");
            }

            if (!result.TargetScbFound)
            {
                throw new GameDataException("크레딧 문구 패치 대상 f172_list_msg_etc.scb를 찾을 수 없습니다.");
            }

            if (!result.TargetMsgFound)
            {
                throw new GameDataException("크레딧 문구 패치 대상 MSG m0377을 찾을 수 없습니다.");
            }

            if (result.StringsPatched == 0 && !result.AlreadyPatched)
            {
                throw new GameDataException("크레딧 문구 패치가 MSG m0377을 바꾸지 못했습니다.");
            }
        }

        private static string FormatCreditLineSummary(CreditLinePatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            if (result.StringsPatched > 0)
            {
                return ", 크레딧 1개 반영";
            }

            if (result.AlreadyPatched)
            {
                return ", 크레딧 이미 적용";
            }

            return String.Empty;
        }

        private static string FormatCommunicationPerfectSummary(CommunicationPerfectPatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            if (result.ResultBranchesPatched > 0)
            {
                return ", 영업 결과 퍼펙트 적용";
            }

            if (result.ResultBranchesAlreadyPatched > 0)
            {
                return ", 영업 결과 퍼펙트 이미 적용";
            }

            return String.Empty;
        }

        private static string FormatAuditionFanSummary(AuditionFanPatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            StringBuilder builder = new StringBuilder();
            if (result.FanValuesPatched > 0)
            {
                builder.AppendFormat(", 오디션 팬 {0:N0}개 반영", result.FanValuesPatched);
            }
            else if (result.FanValuesAlreadyPatched > 0)
            {
                builder.AppendFormat(", 오디션 팬 이미 적용 {0:N0}개", result.FanValuesAlreadyPatched);
            }

            if (result.PassValuesPatched > 0)
            {
                builder.AppendFormat(", 합격자수 {0:N0}개 반영", result.PassValuesPatched);
            }
            else if (result.PassValuesAlreadyAtLeastTwo > 0)
            {
                builder.AppendFormat(", 합격자수 이미 2명이상 {0:N0}개", result.PassValuesAlreadyAtLeastTwo);
            }

            return builder.ToString();
        }

        private static string FormatLessonGainSummary(LessonGainPatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            if (result.NonzeroValuesPatched > 0)
            {
                return String.Format(", 레슨 능력치 상승 2배 {0:N0}개 반영", result.NonzeroValuesPatched);
            }

            if (result.NonzeroValuesAlreadyPatched > 0)
            {
                return String.Format(", 레슨 능력치 상승 2배 이미 적용 {0:N0}개", result.NonzeroValuesAlreadyPatched);
            }

            return String.Empty;
        }

        private static string FormatSpecialAudition3Summary(XexPatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            if (result.SpecialAudition3GatesPatched > 0)
            {
                return ", 특별 오디션 3 상시 개방";
            }

            if (result.SpecialAudition3GatesAlreadyPatched > 0)
            {
                return ", 특별 오디션 3 이미 상시 개방";
            }

            return String.Empty;
        }

        private static string FormatActivityStopMenuSummary(XexPatchResult result)
        {
            if (result == null)
            {
                return String.Empty;
            }

            if (result.ActivityStopMenusPatched > 0)
            {
                return ", 활동 중단 메뉴 추가";
            }

            if (result.ActivityStopMenusAlreadyPatched > 0)
            {
                return ", 활동 중단 메뉴 이미 적용";
            }

            return String.Empty;
        }

        private static string FormatKoreanKeyboardSummary(XexPatchResult result)
        {
            if (result == null || !result.KoreanKeyboardApplied)
            {
                return String.Empty;
            }

            return result.KoreanKeyboardsPatched > 0 ? ", 한국어 키보드 적용" : ", 한국어 키보드 이미 적용";
        }

        private static string FormatTitleUpdateSummary(bool applied)
        {
            return applied ? ", 타이틀 업데이트 반영" : String.Empty;
        }

        private static string FindAssetsRoot(string preferredPath)
        {
            if (Directory.Exists(preferredPath))
            {
                return preferredPath;
            }

            DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                string candidate = Path.Combine(directory.FullName, "Assets");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            return preferredPath;
        }

        private static string GetAvailableDirectoryPath(string desiredPath)
        {
            if (!Directory.Exists(desiredPath) && !File.Exists(desiredPath))
            {
                return desiredPath;
            }

            for (int i = 1; i < 1000; i++)
            {
                string candidate = desiredPath + "_" + i.ToString();
                if (!Directory.Exists(candidate) && !File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new IOException("사용 가능한 작업 폴더 이름을 찾을 수 없습니다.");
        }

        private static string GetAvailableFilePath(string desiredPath)
        {
            if (!File.Exists(desiredPath) && !Directory.Exists(desiredPath))
            {
                return desiredPath;
            }

            string directory = Path.GetDirectoryName(desiredPath);
            if (String.IsNullOrEmpty(directory))
            {
                directory = Environment.CurrentDirectory;
            }

            string name = Path.GetFileNameWithoutExtension(desiredPath);
            string extension = Path.GetExtension(desiredPath);
            for (int i = 1; i < 1000; i++)
            {
                string candidate = Path.Combine(directory, name + "_" + i.ToString() + extension);
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new IOException("사용 가능한 출력 ISO 이름을 찾을 수 없습니다.");
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static void RunTool(string fileName, string arguments, string workingDirectory)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = fileName;
            startInfo.Arguments = arguments;
            startInfo.WorkingDirectory = workingDirectory;
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;

            StringBuilder output = new StringBuilder();
            using (Process process = new Process())
            {
                process.StartInfo = startInfo;
                process.Start();
                output.Append(process.StandardOutput.ReadToEnd());
                output.Append(process.StandardError.ReadToEnd());
                process.WaitForExit();

                if (process.ExitCode != 0)
                {
                    string message = output.ToString().Trim();
                    if (message.Length == 0)
                    {
                        message = "exit code " + process.ExitCode.ToString();
                    }
                    throw new InvalidOperationException(Path.GetFileName(fileName) + " 실행 실패: " + message);
                }
            }
        }

        private static void Report(BackgroundWorker worker, int percent, string message)
        {
            worker.ReportProgress(percent, new PatchProgressUpdate(message, false));
        }

        // percent가 0보다 작으면 진행 막대는 그대로 두고 로그만 남긴다.
        private static void ReportStage(BackgroundWorker worker, int percent, string message)
        {
            worker.ReportProgress(percent, new PatchProgressUpdate(message, true));
        }

        private void SetStatus(string message)
        {
            statusTextBox.Text = message;
            statusTextBox.SelectionStart = statusTextBox.TextLength;
            statusTextBox.SelectionLength = 0;
            statusTextBox.ScrollToCaret();
        }

        private void AppendStatus(string message)
        {
            if (String.IsNullOrEmpty(message))
            {
                return;
            }

            string[] lines = statusTextBox.Lines;
            if (lines.Length > 0 && String.Equals(lines[lines.Length - 1], message, StringComparison.Ordinal))
            {
                return;
            }

            if (statusTextBox.TextLength > 0)
            {
                statusTextBox.AppendText(Environment.NewLine);
            }
            statusTextBox.AppendText(message);
            statusTextBox.SelectionStart = statusTextBox.TextLength;
            statusTextBox.SelectionLength = 0;
            statusTextBox.ScrollToCaret();
        }
    }
}
