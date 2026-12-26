// ASMPTool/UIForm.cs

using ASMP.ViewModel;
using ASMPTool.BLL;
using ASMPTool.Model;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;
using System.Text;

namespace ASMPTool
{
    public partial class UIForm : Form
    {

        private readonly UIFormViewModel _viewModel;
        private readonly LoginInfoModel _loginInfo;

        public UIForm(LoginInfoModel loginInfo)
        {
            InitializeComponent();
            _loginInfo = loginInfo;
            _viewModel = new UIFormViewModel(this.Handle, loginInfo, new DocScreenshotService(this));
            SetupBindingsAndEvents();
        }

        private void SetupBindingsAndEvents()
        {
            // --- 資料繫結 (Data Bindings) ---
            // 將 UI 控制項的屬性與 ViewModel 的屬性一一對應。
            // 當 ViewModel 的屬性改變時，UI 會自動更新。

            // 底部資訊標籤
            lbWorkOrder.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.WorkOrder));
            lbEmployeeID.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.EmployeeID));
            lbProduct.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.ProductModel));
            lbWorkStation.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.WorkStation));
            lbVersion.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.Version));
            lbTime.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.CurrentTime));

            // 測試結果區域
            lbResult.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.OverallResult));
            lbResult.DataBindings.Add("BackColor", _viewModel, nameof(UIFormViewModel.OverallResultColor));
            lbTotalTime.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.TotalTestTime));
            lbLoopStatus.DataBindings.Add("Text", _viewModel, nameof(UIFormViewModel.LoopStatus));

            // DataGridView 的資料來源設定
            // 將 DataGridView 的 DataSource 指向 ViewModel 中的 BindingList<TestStepViewModel>。
            SetupDataGridViewColumns();
            dataGridView.DataSource = _viewModel.TestSteps;

            // --- 事件訂閱 (Event Subscriptions) ---
            // 訂閱 ViewModel 的事件，以便在 ViewModel 需要時，執行 View 才能做的操作。
            _viewModel.ScrollToRowRequested += OnScrollToRowRequested;
            _viewModel.ShowMessageRequested += OnShowMessageRequested;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            _viewModel.LogMessageAppended += OnLogMessageAppended;
            _viewModel.ShowMttSelectionDialogRequested += OnShowMttSelectionDialogRequested;
            _viewModel.RefreshUiRequested += OnRefreshUiRequested;

            _viewModel.ConfirmRetryRequested += (message) =>
            {
                var result = MessageBox.Show(this,message, "重測確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                return result == DialogResult.Yes;
            };
            AddDebugMenuOption();
        }
        private void openConfigFolderMenuItem_Click(object? sender, EventArgs e)
        {
            try
            {
                // 1. 取得相對路徑：ItemParameter\{ProductModel}\{WorkStation}
                string relativePath = Path.Combine(
                    "ItemParameter",
                    _viewModel.ProductModel,
                    _viewModel.WorkStation
                );

                // 2. 轉為完整路徑
                string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath);

                Console.WriteLine($"[UI] 嘗試開啟設定資料夾: {fullPath}");

                // 3. 檢查資料夾是否存在，若不存在則嘗試向上開啟一層或提示
                if (Directory.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = fullPath,
                        UseShellExecute = true,
                        Verb = "open"
                    });
                }
                else
                {
                    MessageBox.Show(this, $"找不到設定資料夾：\n{fullPath}", "路徑不存在", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UI] 開啟資料夾失敗: {ex.Message}");
                MessageBox.Show(this, $"開啟資料夾時發生錯誤: {ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void openDriverFolderMenuItem_Click(object? sender, EventArgs e)
        {
            try
            {
                // 1. 取得相對路徑：ItemParameter\{ProductModel}\Driver
                string relativePath = Path.Combine(
                    "ItemParameter",
                    _viewModel.ProductModel,
                    _viewModel.WorkStation,
                    "Driver"
                );

                // 2. 轉為完整路徑
                string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath);

                Console.WriteLine($"[UI] 嘗試開啟驅動安裝資料夾: {fullPath}");

                // 3. 檢查資料夾是否存在，若不存在則提示
                if (Directory.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = fullPath,
                        UseShellExecute = true,
                        Verb = "open"
                    });
                }
                else
                {
                    MessageBox.Show(this, $"找不到驅動安裝資料夾：\n{fullPath}", "路徑不存在", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UI] 開啟驅動安裝資料夾失敗: {ex.Message}");
                MessageBox.Show(this, $"開啟資料夾時發生錯誤: {ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void CaptureAndSaveScreenshot()
        {
            try
            {
                string baseLogPath = @"\\nas26\swtool\logs";
                string nasIpPath = @"\\192.168.14.26\swtool\logs";

                // 檢查連線
                bool connected = ASMPTool.DAL.NasConnectionDAL.CheckNasConnection(baseLogPath, nasIpPath);

                // 最終使用的資料夾路徑
                string finalPath = Path.Combine(baseLogPath, "ScreenShot");

                // 如果 DNS 不通但 IP 通，則切換路徑
                if (!Directory.Exists(baseLogPath) && Directory.Exists(nasIpPath))
                {
                    finalPath = Path.Combine(nasIpPath, "ScreenShot");
                }

                // 2. 建立資料夾
                if (!Directory.Exists(finalPath))
                {
                    Directory.CreateDirectory(finalPath);
                }

                string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string fileBaseName = $"{_viewModel.WorkOrder}_{_viewModel.ProductModel}_{timeStamp}";
                // 3. 執行截圖 (擷取整個主螢幕)

                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                using (Bitmap bitmap = new(bounds.Width, bounds.Height))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.CopyFromScreen(Point.Empty, Point.Empty, bounds.Size);
                    }

                    // 4. 命名檔案：工單_機型_時間.png
                    string imagePath = Path.Combine(finalPath, fileBaseName + ".png");
                    bitmap.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"[UI] 截圖已儲存: {imagePath}");
                    MessageBox.Show(this, $"截圖已儲存至：\n{imagePath}", "截圖成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                // 取得 DebugConsole 內容並儲存為同名 .log 檔
                try
                {
                    string debugContent = DebugConsoleForm.Instance.GetDisplayText();
                    if (!string.IsNullOrEmpty(debugContent))
                    {
                        string logPath = Path.Combine(finalPath, fileBaseName + ".log");
                        File.WriteAllText(logPath, debugContent, Encoding.UTF8);
                        Console.WriteLine($"[UI] Debug Log 已同步儲存: {logPath}");
                    }
                }
                catch (Exception logEx)
                {
                    Console.WriteLine($"[UI] 儲存 Debug Log 失敗: {logEx.Message}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UI] 截圖失敗: {ex.Message}");
                MessageBox.Show(this, $"截圖失敗: {ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void AddDebugMenuOption()
        {
            if (contextMenuStrip1 != null)
            {
                contextMenuStrip1.Items.Add(new ToolStripSeparator());

                var debugMenuItem = new ToolStripMenuItem("開啟除錯視窗 (Debug Console)");
                debugMenuItem.Click += (s, e) =>
                {
                    DebugConsoleForm.Instance.Show();
                    DebugConsoleForm.Instance.BringToFront();
                };

                contextMenuStrip1.Items.Add(debugMenuItem);

   
                var screenshotMenuItem = new ToolStripMenuItem("執行螢幕截圖 (Screenshot)");
                screenshotMenuItem.Click += (s, e) => {
                    CaptureAndSaveScreenshot();
                };
                contextMenuStrip1.Items.Add(screenshotMenuItem);


                var driverFolderMenuItem = new ToolStripMenuItem("開啟驅動安裝資料夾 (Driver Folder)");
                driverFolderMenuItem.Click += openDriverFolderMenuItem_Click;
                contextMenuStrip1.Items.Add(driverFolderMenuItem);

                var configFolderMenuItem = new ToolStripMenuItem("開啟本地設定資料夾 (Config Folder)");
                configFolderMenuItem.Click += openConfigFolderMenuItem_Click;
                contextMenuStrip1.Items.Add(configFolderMenuItem);

            }
        }

        #region ViewModel Event Handlers

        private void OnRefreshUiRequested()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(OnRefreshUiRequested);
                return;
            }
            dataGridView.Refresh();
            lbResult.Refresh();
            this.Update();
        }

        private MttSettings? OnShowMttSelectionDialogRequested(List<Tuple<string, int>> headers, INIFileModel testPlan)
        {
            using var mttForm = new frmMttSelection(headers, testPlan, _loginInfo);
            if (mttForm.ShowDialog(this) == DialogResult.OK)
            {
                return new MttSettings
                {
                    ModifiedTestPlan = mttForm.ModifiedTestPlan,
                    LoopCount = mttForm.LoopCount,
                    LoopDelaySeconds = mttForm.LoopDelaySeconds,
                    IsDocSimMode = mttForm.IsDocSimMode
                };
            }
            return null;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F1 && _viewModel.TryTriggerForcePassF1())
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            this.Invoke(() =>
            {
                if (e.PropertyName == nameof(UIFormViewModel.IsScanBarcodeVisible))
                {
                    plMessageBox.Visible = _viewModel.IsScanBarcodeVisible;
                    
                    if (_viewModel.IsScanBarcodeVisible)
                    {
                        plMessageBox.Top = this.Height / 2 - plMessageBox.Height / 2;
                        plMessageBox.Left = this.Width / 2 - plMessageBox.Width / 2;
                        lbMessageBoxTitle.Text = "掃描Barcode (Scan Barcode)";
                        lbMessageBoxTitle.ForeColor = Color.White;
                        tBoxScanBarcode.Clear();
                        WindowHelper.ForceFocus(this.Handle);
                        tBoxScanBarcode.Focus();
                    }
                }
                else if (e.PropertyName == nameof(UIFormViewModel.OverallResult) ||
                         e.PropertyName == nameof(UIFormViewModel.OverallResultColor))
                {
                    // 立即刷新結果標籤，確保總結果與顏色先顯示在畫面上（DeviceCleanupCmd 改於總結果顯示後、彈出下一輸入框前執行）
                    lbResult.Refresh();
                }
            });
        }

        private void OnScrollToRowRequested(int rowIndex)
        {
            this.Invoke(() =>
            {
                if (rowIndex >= 0 && rowIndex < dataGridView.RowCount)
                {
                    int firstDisplayed = dataGridView.FirstDisplayedScrollingRowIndex;
                    int displayedCount = dataGridView.DisplayedRowCount(true);
                    if (rowIndex < firstDisplayed || rowIndex >= firstDisplayed + displayedCount)
                    {
                        dataGridView.FirstDisplayedScrollingRowIndex = Math.Max(0, rowIndex);
                    }
                }
            });
        }
        private void OnShowMessageRequested(string message)
        {
            this.Invoke(() => MessageBox.Show(this, message, "Message", MessageBoxButtons.OK, MessageBoxIcon.Warning));
            tBoxScanBarcode.Focus();
        }

        private void OnLogMessageAppended(LogDisplayInfo logInfo)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(() => OnLogMessageAppended(logInfo));
                return;
            }

            if (logInfo.Text == "CLEAR_LOG")
            {
                textBox.Clear();
            }
            else
            {
                if(logInfo.Barcode == null || logInfo.Barcode == "0") 
                    return;
                if (textBox.TextLength > 20000)
                {
                    textBox.Select(0, textBox.TextLength / 2);
                    textBox.SelectedText = "";
                    textBox.AppendText("[系統] Log 已自動清理...\r\n");
                }
                // 產生帶有標題的格式化字串          
                string displayText = $"{logInfo.PassCount:D5} |" +
                                     $"{logInfo.Timestamp}| " +
                                     $"[Barcode :{logInfo.Barcode}] " +
                                     $"[Result :{logInfo.Result}] ";
                if (logInfo.Result != "PASS")
                {
                    displayText += $"[ErrorCode :{logInfo.ErrorCode}] " +
                                     $"[Detail :{logInfo.ErrorMessage}]";
                }
                displayText += "\r\n";

                textBox.SelectionStart = textBox.TextLength;
                textBox.SelectionLength = 0;
                textBox.SelectionColor = logInfo.IsFail ? Color.Red : Color.Black;
                textBox.AppendText(displayText);
                textBox.SelectionColor = textBox.ForeColor; // 還原預設顏色
            }
        }

        #endregion

        #region UI Event Handlers
        private void restartExplorerMenuItem_Click(object sender, EventArgs e)
        {
            Console.WriteLine("[UI] 使用者請求重啟檔案總管...");
            try
            {
                // 尋找所有名為 "explorer" 的處理程序
                Process[] explorerProcesses = Process.GetProcessesByName("explorer");
                foreach (Process process in explorerProcesses)
                {
                    // 強制結束處理程序
                    process.Kill();
                    Console.WriteLine($"[UI] 已結束 explorer 程序 ID: {process.Id}");
                }
                // Windows 會自動偵測到 explorer.exe 被關閉並重新啟動它
                MessageBox.Show(this, "Windows 檔案總管已成功重啟。", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UI] 重啟檔案總管失敗: {ex.Message}");
                MessageBox.Show(this, $"重啟檔案總管時發生錯誤: {ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void openDiagramMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                // 從 ViewModel 取得 ProductModel 和 WorkStation 來組合路徑
                string relativePath = Path.Combine(
                    "ItemParameter",
                    _viewModel.ProductModel,
                    _viewModel.WorkStation,
                    "EquipmentDiagram.jpg"
                );
                string fullPath = Path.Combine(Directory.GetCurrentDirectory(), relativePath);
                Console.WriteLine($"[UI] 嘗試開啟示意圖路徑: {fullPath}");

                if (File.Exists(fullPath))
                {
                    // 使用 Process.Start 開啟檔案，並設定 UseShellExecute = true
                    // 這樣會使用系統預設的圖片檢視器開啟
                    Process.Start(new ProcessStartInfo(fullPath)
                    {
                        UseShellExecute = true
                    });
                }
                else
                {
                    Console.WriteLine($"[UI] 找不到示意圖檔案");
                    MessageBox.Show(this, $"找不到示意圖檔案：\n{fullPath}", "檔案不存在", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UI] 開啟示意圖時發生錯誤: {ex.Message}");
                MessageBox.Show(this, $"開啟檔案時發生錯誤：\n{ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void tBoxScanBarcode_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)Keys.Enter)
            {
                e.Handled = true;
                string inputText = tBoxScanBarcode.Text.Trim();
                Console.WriteLine($"[UI] 收到條碼輸入: {inputText}");
                if (inputText.Equals("MTT", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("[UI] 偵測到 MTT 指令，進入工程模式");
                    lbMessageBoxTitle.Text = "掃描Barcode (Scan Barcode)";
                    lbMessageBoxTitle.ForeColor = Color.White;
                    _viewModel.EnterMttModeCommand.Execute(null);
                }
                else if (!string.IsNullOrWhiteSpace(inputText))
                {
                    if (!_viewModel.ValidateBarcode(inputText))
                    {
                        Console.WriteLine($"[UI] 條碼格式不符: {inputText} (允許格式: {_viewModel.AcceptedBarcodeFormatsDisplay})");
                        lbMessageBoxTitle.Text = "格式錯誤 (Invalid Format)";
                        lbMessageBoxTitle.ForeColor = Color.Yellow;
                        System.Media.SystemSounds.Beep.Play();
                        tBoxScanBarcode.Focus();
                        tBoxScanBarcode.SelectAll();
                        return;
                    }

                    lbMessageBoxTitle.Text = "掃描Barcode (Scan Barcode)";
                    lbMessageBoxTitle.ForeColor = Color.White;

                    // 寫入 Registry 
                    try
                    {
                        // 開啟或建立機碼 HKEY_CURRENT_USER\Software\MessageBoxResult
                        using RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\MessageBoxResult");
                        if (key != null)
                        {
                            key.SetValue("Barcode", inputText, RegistryValueKind.String);
                            Console.WriteLine($"[UI] 條碼已寫入 Registry: {inputText}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"寫入 Registry 失敗: {ex.Message}");
                        Console.WriteLine($"[UI] Registry 寫入失敗: {ex.Message}");
                    }

                    _viewModel.BarcodeEnteredCommand.Execute(inputText);
                }
            }
        }

        private void UIForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            System.Environment.Exit(0);
        }

        #endregion

        #region Pure UI Logic

        private void DataGridView_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == dataGridView.Columns["Result"]?.Index)
            {
                if (_viewModel.TestSteps.Count > e.RowIndex)
                {
                    var stepVM = _viewModel.TestSteps[e.RowIndex];
                    if (stepVM != null && e.CellStyle != null)
                    {
                        e.CellStyle.Font = new Font(e.CellStyle.Font, FontStyle.Bold);
                        e.CellStyle.ForeColor = stepVM.ResultColor;
                    }
                }
            }
        }

        private void UIForm_Resize(object sender, EventArgs e)
        {
            if (plMessageBox.Visible)
            {
                plMessageBox.Top = this.Height / 2 - plMessageBox.Height / 2;
                plMessageBox.Left = this.Width / 2 - plMessageBox.Width / 2;
            }
        }

        private void SetupDataGridViewColumns()
        {
            dataGridView.AutoGenerateColumns = false;
            // 隱藏最左邊的行標頭
            dataGridView.RowHeadersVisible = false;
            dataGridView.AllowUserToAddRows = false;

            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "IndexColumn", HeaderText = " ", DataPropertyName = "Index", Width = 50, ReadOnly = true });
            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "TestItemColumn", HeaderText = "Test Item", DataPropertyName = "TestItem", Width = 300, ReadOnly = true });
            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "TestStepColumn", HeaderText = "Test Step", DataPropertyName = "TestStep", Width = 300, ReadOnly = true });
            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "Result", HeaderText = "Result", DataPropertyName = "Result", Width = 120, ReadOnly = true });
            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpendTimeColumn", HeaderText = "Spend Time", DataPropertyName = "SpendTime", Width = 120, ReadOnly = true });
            dataGridView.Columns.Add(new DataGridViewTextBoxColumn { Name = "DetailColumn", HeaderText = "Detail", DataPropertyName = "Detail", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
        }

        private void textBox_TextChanged(object sender, EventArgs e)
        {
            textBox.SelectionStart = textBox.Text.Length;
            textBox.ScrollToCaret();
        }

        private void UIForm_Load(object sender, EventArgs e) { }

        private void lbResult_DoubleClick(object sender, EventArgs e)
        {
            plMessageBox.Visible = !plMessageBox.Visible;
            plMessageBox.Enabled = !plMessageBox.Enabled;
            if(plMessageBox.Visible)
                tBoxScanBarcode.Focus();
        }

        #endregion
    }
}