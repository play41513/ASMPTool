
using ASMPTool.BLL;
using ASMPTool.Commands;
using ASMPTool.Model;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Windows.Input;
using System.Diagnostics; // For Stopwatch

namespace ASMP.ViewModel
{
    //用於從 View 回傳 MTT 設定的資料結構
    public class MttSettings
    {
        public INIFileModel ModifiedTestPlan { get; set; } = new INIFileModel();
        public int LoopCount { get; set; } = 1;
        public int LoopDelaySeconds { get; set; } = 0;
        public bool IsDocSimMode { get; set; } = false;
    }
    // 用於控制流程跳轉的例外
    public class RetryException(int targetIndex) : Exception
    {
        public int TargetIndex { get; } = targetIndex;
    }
    public class UIFormViewModel : ViewModelBase, IDisposable
    {
        #region Private Fields
        // --- 錯誤資訊的私有儲存 ---
        private readonly object _firstErrorLock = new();
        private string? _firstErrorDetail = null;
        // --- 核心資料與依賴 ---
        private readonly LoginInfoModel _loginInfo;
        private readonly INIFileModel _originalTestPlan;
        private INIFileModel _testPlan;
        private readonly ErrorCodeBLL _errorCodeBLL;
        private readonly BarcodeFormatBLL _barcodeFormatBLL;
        private readonly IDocScreenshotService? _docScreenshotService;
        private readonly IntPtr _ownerHandle;
        private Task? _pendingMainScreenCaptureTask;

        // --- UI 狀態的私有儲存 ---
        private string _overallResult = "WAIT";
        private Color _overallResultColor = Color.Silver;
        private string _totalTestTime = "Total Time: 0.00";
        private bool _isScanBarcodeVisible = false;
        private string _currentTime = DateTime.Now.ToString("HH:mm:ss");
        private string _loopStatus = ""; 
        private int _loopCount = 1;
        private int _loopDelaySeconds = 0;
        private bool _isDocSimMode = false;
        private readonly object _f1WaitLock = new();
        private readonly Queue<TaskCompletionSource<bool>> _f1WaitQueue = new();
        private bool _nasWarningShown = false;
        private int _passCount;


        private readonly System.Threading.Timer _clockTimer;
        private readonly System.Threading.Timer _uploadTimer;
        // 用於從背景執行緒安全更新 UI 的同步上下文
        private readonly SynchronizationContext _uiSyncContext;
        // 用於非同步等待使用者輸入條碼的關鍵工具
        private TaskCompletionSource<string> _barcodeTcs = new();

        #endregion

        #region Public Properties (for Data Binding)

        // 這些是給 View (UIForm.cs) 進行資料繫結的公開屬性。
        // 當它們的值在 ViewModel 中改變時，UI 會自動更新。

        // 從登入資訊中傳遞過來的唯讀屬性

        public string WorkOrder => _loginInfo.WorkOrder;
        public string EmployeeID => _loginInfo.EmployeeID;
        public string ProductModel => _loginInfo.ProductModel;
        public string WorkStation => _loginInfo.WorkStation;
        public string Version => _loginInfo.Version;

        // 動態更新的 UI 屬性
        public string CurrentTime { get => _currentTime; private set => SetProperty(ref _currentTime, value); }
        public string TotalTestTime { get => _totalTestTime; private set => SetProperty(ref _totalTestTime, value); }
        public string OverallResult { get => _overallResult; private set => SetProperty(ref _overallResult, value); }
        public Color OverallResultColor { get => _overallResultColor; private set => SetProperty(ref _overallResultColor, value); }
        public bool IsScanBarcodeVisible { get => _isScanBarcodeVisible; private set => SetProperty(ref _isScanBarcodeVisible, value); }
        public string LoopStatus { get => _loopStatus; private set => SetProperty(ref _loopStatus, value); }

        public bool ValidateBarcode(string? barcode) => _barcodeFormatBLL.IsValid(barcode);
        public string AcceptedBarcodeFormatsDisplay => _barcodeFormatBLL.HasFormatRestriction
            ? string.Join(" / ", _barcodeFormatBLL.AcceptedFormats)
            : "無限制";

        /// <summary>
        /// 當文件模擬模式中有測項收到 ERROR 正在等待 F1 時，觸發放行並回傳 true。
        /// </summary>
        public bool TryTriggerForcePassF1()
        {
            TaskCompletionSource<bool>? waiter = null;
            lock (_f1WaitLock)
            {
                if (_f1WaitQueue.Count > 0)
                {
                    waiter = _f1WaitQueue.Dequeue();
                }
            }

            return waiter != null && waiter.TrySetResult(true);
        }

        private Task<bool> WaitForForcePassF1Async()
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_f1WaitLock)
            {
                _f1WaitQueue.Enqueue(tcs);
            }
            return tcs.Task;
        }

        private void CancelPendingF1Waiters()
        {
            lock (_f1WaitLock)
            {
                while (_f1WaitQueue.Count > 0)
                {
                    _f1WaitQueue.Dequeue().TrySetResult(false);
                }
            }
        }

        private static bool IsMessageWindowDll(string? functionTestType)
        {
            if (string.IsNullOrWhiteSpace(functionTestType))
                return false;

            return functionTestType.Contains("MessageWindowDLL", StringComparison.OrdinalIgnoreCase)
                || functionTestType.Contains("MessageWindowsDLL", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDocSimInteractiveDll(string? functionTestType)
        {
            if (string.IsNullOrWhiteSpace(functionTestType))
                return false;

            return functionTestType.Contains("ScanDLL", StringComparison.OrdinalIgnoreCase)
                || functionTestType.Contains("USBDevConnInfoDLL", StringComparison.OrdinalIgnoreCase);
        }

        // DataGridView 的資料來源。使用 BindingList<T>實現雙向資料繫結。
        public BindingList<TestStepViewModel> TestSteps { get; } = [];

        #endregion

        #region Commands

        // 詳解: 命令是 View 觸發 ViewModel 執行操作的標準方式。
        public ICommand BarcodeEnteredCommand { get; }
        public ICommand EnterMttModeCommand { get; }

        #endregion

        #region Events

        // 事件是 ViewModel 通知 View 執行某些無法透過資料繫結完成的 UI 操作（如滾動、彈窗）的方式。
        public event Action<int>? ScrollToRowRequested;
        public event Action<string>? ShowMessageRequested;
        public event Action<LogDisplayInfo>? LogMessageAppended;
        public event Func<List<Tuple<string, int>>, INIFileModel, MttSettings?>? ShowMttSelectionDialogRequested;
        // 詢問使用者是否重測 (回傳 true 表示重測)
        public event Func<string, bool>? ConfirmRetryRequested;
        // 要求 UI 立即刷新重繪（供文件模擬模式截圖前使用）
        public event Action? RefreshUiRequested;

        #endregion

        public UIFormViewModel(IntPtr ownerHandle, LoginInfoModel loginInfo, IDocScreenshotService? docScreenshotService = null)
        {
            _ownerHandle = ownerHandle;
            _loginInfo = loginInfo;
            _docScreenshotService = docScreenshotService;
            _errorCodeBLL = new ErrorCodeBLL();
            _barcodeFormatBLL = new BarcodeFormatBLL(_loginInfo.ProductModel, _loginInfo.WorkStation);
            _uiSyncContext = SynchronizationContext.Current ?? new SynchronizationContext();

            // 載入測試項目
            string filePath = $@"WorkStationFile\{_loginInfo.ProductModel}\{_loginInfo.WorkStation}\{_loginInfo.Version}";
            Console.WriteLine($"[ViewModel] 正在載入測試計畫: {filePath}");
            _originalTestPlan = new INIFileBLL(filePath).LoadToModel();
            _testPlan = new INIFileBLL(filePath).LoadToModel();
            // ==========================================
            // 檢查是否有設定開啟第三方程式
            // ==========================================
            var launchTask = _testPlan.Tasks.FirstOrDefault(t => t.Enable && !string.IsNullOrEmpty(t.LaunchPath));
            if (launchTask != null)
            {
                if (File.Exists(launchTask.LaunchPath))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = launchTask.LaunchPath,
                            UseShellExecute = true
                        });
                        Environment.Exit(0);
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[ViewModel] 啟動第三方程式失敗: {ex.Message}");
                    }
                }
            }
            // ==========================================
            // 初始化
            BarcodeEnteredCommand = new RelayCommand<string>(OnBarcodeEntered);
            EnterMttModeCommand = new RelayCommand(OnEnterMttMode);
            LoadLocalLogs();

            for (int i = 0; i < _testPlan.Tasks.Count; i++)
            {
                // 測試項加入到顯示列表中
                TestSteps.Add(new TestStepViewModel(i, _testPlan.Tasks[i]));
            }

            _clockTimer = new System.Threading.Timer(OnClockTick, null, 0, 1000);
            _uploadTimer = new System.Threading.Timer(OnUploadTimerTick, null, 5000, 30000);
            Console.WriteLine("[ViewModel] 初始化完成，啟動 MainTestLoop");
            Task.Run(MainTestLoop);
        }
        public void Dispose()
        {
            // 讀取並釋放 Timer
            _clockTimer?.Dispose();
            _uploadTimer?.Dispose();
            GC.SuppressFinalize(this); 
        }
        private void OnUploadTimerTick(object? state)
        {
            // 在背景執行緒執行上傳檢查
            LoggingBLL.UploadPendingLogs(_loginInfo);
        }
        private void LoadLocalLogs()
        {
            var (logs, passCount) = LogData.Load(_loginInfo);
            _passCount = passCount;
            _uiSyncContext.Post(_ =>
            {
                LogMessageAppended?.Invoke(new LogDisplayInfo { Text = "CLEAR_LOG" });
                foreach (var log in logs)
                {
                    LogMessageAppended?.Invoke(log);
                }
            }, null);
        }

        private void OnEnterMttMode(object? parameter)
        {
            Console.WriteLine("[ViewModel] 準備進入 MTT 工程模式...");
            _barcodeTcs.TrySetCanceled();
            _uiSyncContext.Post(_ => IsScanBarcodeVisible = false, null);

            _uiSyncContext.Post(_ =>
            {
                var testItemHeaders = new List<Tuple<string, int>>();
                for (int i = 0; i < _originalTestPlan.Tasks.Count; i++)
                {
                    if (!_originalTestPlan.Tasks[i].Enable)
                    {
                        testItemHeaders.Add(new Tuple<string, int>(_originalTestPlan.Tasks[i].Name, i));
                    }
                }

                MttSettings? settings = ShowMttSelectionDialogRequested?.Invoke(testItemHeaders, _testPlan);

                if (settings != null)
                {
                    Console.WriteLine($"[ViewModel] MTT 設定完成。LoopCount: {settings.LoopCount}, LoopDelay: {settings.LoopDelaySeconds}s, 文件模擬模式(單次): {settings.IsDocSimMode}");
                    _isDocSimMode = settings.IsDocSimMode;
                    _loopCount = _isDocSimMode ? 1 : settings.LoopCount;
                    _loopDelaySeconds = _isDocSimMode ? 0 : settings.LoopDelaySeconds;
                    _testPlan = settings.ModifiedTestPlan;
                    ResetForNewTest("WAIT");
                    TestSteps.Clear();
                    for (int i = 0; i < _testPlan.Tasks.Count; i++)
                    {
                        TestSteps.Add(new TestStepViewModel(i, _testPlan.Tasks[i]));
                    }

                    if (_isDocSimMode && _docScreenshotService != null)
                    {
                        _docScreenshotService.StartSession(_loginInfo.ProductModel, _loginInfo.WorkStation);
                        _pendingMainScreenCaptureTask = Task.Run(async () =>
                        {
                            // 等待 MTT 設定視窗完全關閉與主畫面重繪完成後，立即存一張主頁面截圖
                            await Task.Delay(350);
                            _uiSyncContext.Send(_ => RefreshUiRequested?.Invoke(), null);
                            await Task.Delay(100);
                            _docScreenshotService.CaptureNow("MainScreen");
                        });
                    }
                    else
                    {
                        _docScreenshotService?.DiscardSession();
                        _pendingMainScreenCaptureTask = null;
                    }
                }
                else
                    Console.WriteLine("[ViewModel] 使用者取消 MTT 設定");
            }, null);
        }

        private void OnBarcodeEntered(string? barcode)
        {
            if (!string.IsNullOrEmpty(barcode))
            {
                // 當使用者輸入條碼後，我們透過 TaskCompletionSource 來喚醒正在等待的主迴圈。
                Console.WriteLine($"[ViewModel] 接收到條碼: {barcode}，準備喚醒主流程");
                _barcodeTcs.TrySetResult(barcode);
            }
        }

        private void OnClockTick(object? state)
        {
            // 每秒更新時間
            _uiSyncContext.Post(_ => CurrentTime = DateTime.Now.ToString("HH:mm:ss"), null);
        }

        // 主測試流程 
        private async Task MainTestLoop()
        {
            Console.WriteLine("[ViewModel] 進入主測試迴圈 (MainTestLoop)");
            while (true)
            {
                string barcode = "";
                try
                {
                    // 1. 等待掃描MES條碼
                    Console.WriteLine("[ViewModel] 等待使用者掃描條碼...");
                    barcode = await RequestBarcodeScanAsync();
                    Console.WriteLine($"[ViewModel] 條碼確認: {barcode}");
                }
                catch (TaskCanceledException)
                {
                    Console.WriteLine("[ViewModel] 掃描等待被取消 (可能是進入 MTT 或其他操作)");
                    continue;
                }

                // 若 MTT 設定完成後的主畫面截圖尚在進行，先等它完成再隱藏條碼框開始測試
                var pendingMainCap = _pendingMainScreenCaptureTask;
                if (pendingMainCap != null)
                {
                    await pendingMainCap;
                    _pendingMainScreenCaptureTask = null;
                }

                _uiSyncContext.Post(_ => LoopStatus = "", null);
                _uiSyncContext.Post(_ => IsScanBarcodeVisible = false, null);
                bool overallSuccess = true;
                _firstErrorDetail = null;

                bool useDocSimMode = _isDocSimMode;
                int effectiveLoopCount = useDocSimMode ? 1 : _loopCount;
                if (useDocSimMode)
                {
                    Console.WriteLine("[ViewModel] 本次以「文件模擬模式」執行（僅執行 MessageWindowDLL / ScanDLL / USBDevConnInfoDLL，其餘不載入 DLL 直接等 F1 強制 PASS，執行一次後自動回復）。");
                }

                try
                {
                    for (int currentLoop = 1; currentLoop <= effectiveLoopCount; currentLoop++)
                    {
                        Console.WriteLine($"[ViewModel] --- 開始測試循環 {currentLoop} / {effectiveLoopCount} ---");
                        var testResult = new TestResultModel { ScanBarcodeNumber = barcode };
                        var logBuilder = new StringBuilder();
                        // 更新UI顯示當前循環次數
                        if (effectiveLoopCount > 1)
                        {
                            _uiSyncContext.Post(_ => LoopStatus = $"Loop: {currentLoop} / {effectiveLoopCount}", null);
                        }
                        // 2. 初始化測試
                        ResetForNewTest("TESTTING");
                        var totalTimeStopwatch = Stopwatch.StartNew();
                        var totalTimeTimer = new System.Threading.Timer(
                            _ => _uiSyncContext.Post(s => TotalTestTime = $"Total Time: {totalTimeStopwatch.Elapsed.TotalSeconds:F2}", null),
                            null, 0, 100);

                        // 3. 執行所有測試步驟
                        bool isPassed = await ExecuteTestStepsAsync(testResult, logBuilder, useDocSimMode);
                        if (testResult.FinalResult == "FAIL") isPassed = false;

                        // 4. 測試結束，停止計時並更新最終結果
                        totalTimeStopwatch.Stop();
                        totalTimeTimer.Dispose();
                        _uiSync_UpdateTotalTime(totalTimeStopwatch.Elapsed.TotalSeconds);
                        Console.WriteLine($"[ViewModel] 循環 {currentLoop} 結束。結果: {(isPassed ? "PASS" : "FAIL")}, 總耗時: {totalTimeStopwatch.Elapsed.TotalSeconds:F2}s");

                        if (currentLoop == effectiveLoopCount || !isPassed)
                        {
                            _uiSyncContext.Post(_ =>
                            {
                                OverallResult = isPassed ? "PASS" : "FAIL";
                                OverallResultColor = isPassed ? Color.Green : Color.Red;
                            }, null);
                        }
                        string finalResultStr = isPassed ? "PASS" : "FAIL";
                        string errorCode = "";
                        string errorMsg = "";

                        if (isPassed)
                        {
                            if(barcode != "0")
                                _passCount++; // 只有 PASS 才增加計數
                        }
                        else
                        {
                            string logForErrorCode = _firstErrorDetail ?? logBuilder.ToString();
                            errorCode = _errorCodeBLL.GetErrorCodeKey(logBuilder.ToString()) ?? "E999";
                            errorMsg = _errorCodeBLL.GetErrorDescription(errorCode);
                            Console.WriteLine($"[ViewModel] 測試失敗。ErrorCode: {errorCode}, Msg: {errorMsg}");
                        }

                        var logInfo = new LogDisplayInfo
                        {
                            Timestamp = DateTime.Now.ToString("MM:dd_HH:mm:ss"),
                            PassCount = _passCount,
                            Barcode = barcode,
                            Result = finalResultStr,
                            ErrorCode = errorCode,
                            ErrorMessage = errorMsg,
                            IsFail = !isPassed
                        };

                        _uiSyncContext.Post(_ => LogMessageAppended?.Invoke(logInfo), null);
                        LogData.Append(_loginInfo, logInfo);


                        testResult.FinalResult = finalResultStr;
                        testResult.ErrorCode = errorCode;

                        if (!LoggingBLL.SaveToCSV(_loginInfo, testResult) && !_nasWarningShown)
                        {
                            Console.WriteLine("[ViewModel] [警告] 無法連線至伺服器，Log 儲存於本地");
                            _uiSyncContext.Post(_ => ShowMessageRequested?.Invoke("沒有連線到伺服器，傳送LOG失敗!\nNot connected to the server, failed to send log file!"), null);
                            _nasWarningShown = true;
                        }

                        if (!isPassed)
                        {
                            overallSuccess = false;
                            if (effectiveLoopCount > 1)
                            {
                                _uiSyncContext.Post(_ => LoopStatus = $"FAIL at Loop: {currentLoop} / {effectiveLoopCount}", null);
                            }
                            break;
                        }
                        if (currentLoop < effectiveLoopCount)
                        {
                            if (_loopDelaySeconds > 0)
                            {
                                Console.WriteLine($"[ViewModel] 循環 {currentLoop} 完成，等待 {_loopDelaySeconds} 秒後進行下一次測試...");
                                for (int remaining = _loopDelaySeconds; remaining > 0; remaining--)
                                {
                                    int sec = remaining;
                                    _uiSyncContext.Post(_ => LoopStatus = $"Loop: {currentLoop} / {effectiveLoopCount} (等待 {sec}s 後繼續)", null);
                                    await Task.Delay(1000);
                                }
                            }
                            else
                            {
                                await Task.Delay(500);
                            }
                        }
                    }

                    _uiSyncContext.Send(_ =>
                    {
                        OverallResult = overallSuccess ? "PASS" : "FAIL";
                        OverallResultColor = overallSuccess ? Color.Green : Color.Red;
                    }, null);

                    if (useDocSimMode && overallSuccess && _docScreenshotService != null)
                    {
                        _uiSyncContext.Send(_ => RefreshUiRequested?.Invoke(), null);
                        await Task.Delay(200);
                        _docScreenshotService.CaptureNow("Final_PASS");
                    }
                }
                finally
                {
                    if (useDocSimMode)
                    {
                        _docScreenshotService?.PromptSaveAndCleanup();
                        _isDocSimMode = false;
                        CancelPendingF1Waiters();
                        Console.WriteLine("[ViewModel] 文件模擬模式已完成一次執行，已自動回復原本功能。");
                    }
                }

                // 先顯示總結果後，在彈出下一個輸入框前執行離線設備清理
                await Task.Run(RunDeviceCleanup);
            }
        }

        private static void RunDeviceCleanup()
        {
            try
            {
                string toolDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tool", "DeviceCleanupCmd");
                string exePath = Path.Combine(toolDir, "DeviceCleanupCmd.exe");

                if (!File.Exists(exePath))
                {
                    Console.WriteLine($"[系統] 找不到清理工具：{exePath}");
                    return;
                }

                ProcessStartInfo psi = new()
                {
                    FileName = exePath,
                    Arguments = "* -s",
                    UseShellExecute = false,
                    CreateNoWindow = true, // 產線執行時不彈出黑視窗
                    Verb = "runas"        // 確保管理員權限
                };

                using Process? process = Process.Start(psi);
                // 設定 10 秒超時以防萬一
                process?.WaitForExit(10000);
                Console.WriteLine("[系統] 離線設備紀錄清理完成 (已過濾 0BDA/17E9)。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[系統] 執行設備清理失敗: {ex.Message}");
            }
        }

        private async Task<string> RequestBarcodeScanAsync()
        {
            // 每次請求掃描時，都建立一個新的 TaskCompletionSource
            _barcodeTcs = new TaskCompletionSource<string>();
            // 更新 UI 狀態以顯示掃描面板
            _uiSyncContext.Post(_ => IsScanBarcodeVisible = true, null);
            // 非同步等待，直到 OnBarcodeEntered 被呼叫並設置了結果
            return await _barcodeTcs.Task;
        }

        private void ResetForNewTest(string? message = null)
        {
            _uiSyncContext.Post(_ =>
            {
                //LogMessageAppended?.Invoke(new LogDisplayInfo { Text = "CLEAR_LOG" });

                OverallResult = message ?? string.Empty;
                OverallResultColor = Color.Silver;
                TotalTestTime = "Total Time: 0.00";
                foreach (var step in TestSteps)
                {
                    step.Result = "";
                    step.SpendTime = "";
                    step.Detail = "";
                }
            }, null);
        }
        private void _uiSync_UpdateTotalTime(double seconds)
        {
            _uiSyncContext.Post(_ => TotalTestTime = $"Total Time: {seconds:F2}", null);
        }
        private async Task<bool> ExecuteTestStepsAsync(TestResultModel testResult, StringBuilder logBuilder, bool useDocSimMode)
        {
            // 1. 先將所有 Tasks 進行分組 (照您原有的 Enable 分組邏輯)
            var allSubGroups = new List<List<(ItemTask task, int index)>>();
            List<(ItemTask task, int index)>? currentSubGroup = null;

            foreach (var (task, index) in _testPlan.Tasks.Select((t, i) => (t, i)))
            {
                if (!task.Enable)
                {
                    if (currentSubGroup != null) allSubGroups.Add(currentSubGroup);
                    currentSubGroup = new List<(ItemTask task, int index)>();
                }
                currentSubGroup?.Add((task, index));
            }
            if (currentSubGroup != null) allSubGroups.Add(currentSubGroup);

            // 控制執行進度的索引
            int i = 0;
            var parallelWaitingList = new List<List<(ItemTask task, int index)>>();

            try
            {
                while (i < allSubGroups.Count)
                {
                    try
                    {
                        var group = allSubGroups[i];
                        var header = group.First().task;

                        // --- 這裡保留您原本的 Sync 判定邏輯 ---
                        if (header.Sync)
                        {
                            parallelWaitingList.Add(group);
                            if (parallelWaitingList.Count > 1)
                            {
                                var tasks = parallelWaitingList.Select(g =>
                                    ExecuteSingleGroupAsync(g, testResult, logBuilder, true, useDocSimMode: useDocSimMode)).ToList();

                                bool[] results = await Task.WhenAll(tasks);
                                parallelWaitingList.Clear();

                                if (results.Any(r => !r)) return false;
                            }
                            // 繼續下一組尋找結束標記
                        }
                        else
                        {
                            if (parallelWaitingList.Count > 0)
                            {
                                parallelWaitingList.Add(group);
                                var tasks = parallelWaitingList.Select(g =>
                                    ExecuteSingleGroupAsync(g, testResult, logBuilder, true, useDocSimMode: useDocSimMode)).ToList();

                                bool[] results = await Task.WhenAll(tasks);
                                parallelWaitingList.Clear();

                                if (results.Any(r => !r)) return false;
                            }
                            else
                            {
                                bool result = await ExecuteSingleGroupAsync(group, testResult, logBuilder, true, useDocSimMode: useDocSimMode);
                                if (!result) return false;
                            }
                        }

                        i++; // 正常執行，索引遞增
                    }
                    catch (RetryException retryEx)
                    {
                        // --- 核心不同點：攔截重測並修改索引 ---
                        Console.WriteLine($"[ViewModel] 捕獲重測請求，目標 Task Index: {retryEx.TargetIndex}");

                        // 1. 尋找 TargetIndex 屬於哪一個 SubGroup
                        int targetGroupIdx = FindGroupIndexByTaskIndex(allSubGroups, retryEx.TargetIndex);

                        if (targetGroupIdx != -1)
                        {
                            // 2. 清空並行等待清單，避免跳轉邏輯錯誤
                            parallelWaitingList.Clear();

                            // 3. 設定迴圈索引回到目標組別
                            i = targetGroupIdx;

                            // 4. 重置 UI 狀態 (清除舊的 FAILED 顯示)
                            ResetStepsStatusFrom(retryEx.TargetIndex);

                            Console.WriteLine($"[ViewModel] 已將執行指標跳回組別: {i}");
                            continue; // 重新開始 while 迴圈
                        }
                        else
                        {
                            throw new Exception($"重測失敗：找不到指定的索引 {retryEx.TargetIndex}");
                        }
                    }
                }
                return true;
            }
            catch (Exception ex) when (!(ex is RetryException))
            {
                // 攔截其他嚴重錯誤
                string errorMsg = $"CRITICAL ERROR: {ex.Message}";
                logBuilder.AppendLine(errorMsg);
                _uiSyncContext.Post(_ => ShowMessageRequested?.Invoke($"系統錯誤: {ex.Message}"), null);
                return false;
            }
        }

        // 輔助方法：根據 Task Index 找 Group Index
        private int FindGroupIndexByTaskIndex(List<List<(ItemTask task, int index)>> groups, int taskIndex)
        {
            for (int idx = 0; idx < groups.Count; idx++)
            {
                if (groups[idx].Any(item => item.index == taskIndex)) return idx;
            }
            return -1;
        }

        // 輔助方法：清空 UI 狀態
        private void ResetStepsStatusFrom(int startTaskIndex)
        {
            _uiSyncContext.Post(_ =>
            {
                foreach (var step in TestSteps.Where(s => int.Parse(s.Index) >= (startTaskIndex + 1)))
                {
                    step.Result = "";
                    step.SpendTime = "";
                    step.Detail = "";
                }
            }, null);
        }
        private async Task<bool> ExecuteSingleGroupAsync(List<(ItemTask task, int index)> group, TestResultModel testResult, StringBuilder logBuilder, bool canRequestScroll, int minTaskIndex = -1, bool useDocSimMode = false)
        {
            foreach (var (task, index) in group)
            {
                if (minTaskIndex != -1 && index < minTaskIndex)
                {
                    continue;
                }
                if (!task.Enable) continue;
                Console.WriteLine("\n\n  --------------------------------");
                Console.WriteLine($"[ViewModel] 執行測試項目 [{index + 1}]: {task.Name}");

                var correspondingStepVM = TestSteps[index];
                if (canRequestScroll)
                {
                    _uiSyncContext.Post(_ => ScrollToRowRequested?.Invoke(index), null);
                }
                _uiSyncContext.Post(_ =>
                {
                    correspondingStepVM.Result = "TESTTING";
                }, null);

                var stepStopwatch = Stopwatch.StartNew();
                var timerCts = new CancellationTokenSource();

                var timerTask = Task.Run(async () =>
                {
                    while (!timerCts.Token.IsCancellationRequested)
                    {
                        _uiSyncContext.Post(s =>
                        {
                            if (stepStopwatch.IsRunning)
                                correspondingStepVM.SpendTime = stepStopwatch.Elapsed.TotalSeconds.ToString("F2");
                        }, null);
                        await Task.Delay(100, timerCts.Token);
                    }
                }, timerCts.Token);


                string stepDetail = "";
                bool stepPassed = false;
                bool isMessageWindowDll = IsMessageWindowDll(task.FunctionTestType);
                bool isDocSimInteractiveDll = IsDocSimInteractiveDll(task.FunctionTestType);
                bool skipNativeExecution = useDocSimMode && !isMessageWindowDll && !isDocSimInteractiveDll;

                if (skipNativeExecution)
                {
                    Console.WriteLine($"[MTT-文件模式] 項目 [{task.Name}] ({Path.GetFileName(task.FunctionTestType)}) 不載入 DLL，等待使用者按下 F1 強制 PASS...");
                    bool forcedPass = await WaitForForcePassF1Async();
                    if (forcedPass)
                    {
                        stepPassed = true;
                        stepDetail = "LOG:PASS#";
                        Console.WriteLine($"[MTT-文件模式] 收到 F1，項目 [{task.Name}] 已轉為 PASSED (Detail: LOG:PASS#)");
                    }
                    else
                    {
                        stepPassed = false;
                        stepDetail = "LOG:ERROR_DOC_SIM_CANCELED#";
                    }
                }
                else
                {
                    bool shouldCaptureDialog = useDocSimMode && (isMessageWindowDll || isDocSimInteractiveDll) && _docScreenshotService != null;
                    bool captureDialogFromOrigin = isMessageWindowDll
                        || task.FunctionTestType.Contains("USBDevConnInfoDLL", StringComparison.OrdinalIgnoreCase);
                    object? windowSnapshot = shouldCaptureDialog ? _docScreenshotService!.CaptureWindowSnapshot() : null;
                    using var dialogCapCts = new CancellationTokenSource();
                    Task? dialogCapTask = shouldCaptureDialog
                        ? _docScreenshotService!.WatchAndCaptureDialogAsync(
                            windowSnapshot,
                            $"Step{index + 1:D2}_{task.Name}_Dialog",
                            captureDialogFromOrigin,
                            dialogCapCts.Token)
                        : null;

                    var executionTask = Task.Run(() =>
                    {
                        if (task.FunctionTestType.Contains("MessageWindows.exe"))
                        {//目前沒使用這個功能，已經用了MessageWindowsDLL替代
                            return MessageBoxBLL.ExecuteMessageBox(task.FunctionTestType, out stepDetail);
                        }
                        else
                        {
                            bool isRetry = (minTaskIndex != -1);
                            return DLLManagerBLL.ExecuteSpecificPlugin(
                                task.FunctionTestType,
                                task.FunctionTestPath,
                                out stepDetail,
                                _ownerHandle,
                                testResult,
                                isRetry
                            );
                        }
                    });

                    stepPassed = await executionTask;

                    if (dialogCapTask != null)
                    {
                        dialogCapCts.Cancel();
                        try { await dialogCapTask; } catch { }
                    }

                    if (useDocSimMode && !stepPassed && !isMessageWindowDll)
                    {
                        Console.WriteLine($"[MTT-文件模式] 項目 [{task.Name}] 收到 ERROR ({stepDetail})，等待使用者按下 F1 強制 PASS...");
                        bool forcedPass = await WaitForForcePassF1Async();
                        if (forcedPass)
                        {
                            stepPassed = true;
                            stepDetail = "LOG:PASS#";
                            Console.WriteLine($"[MTT-文件模式] 收到 F1，項目 [{task.Name}] 已轉為 PASSED (Detail: LOG:PASS#)");
                        }
                    }
                }


                stepStopwatch.Stop();
                timerCts.Cancel();

                var stepResultItem = new TestResultItem
                {
                    TestItemName = task.Name,
                    Result = stepPassed ? "PASSED" : "FAILED",
                    SpendTime = stepStopwatch.Elapsed.TotalSeconds,
                    Detail = stepDetail
                };
                Console.WriteLine($"[ViewModel] 項目 [{task.Name}] 完成。結果: {stepResultItem.Result}, 耗時: {stepResultItem.SpendTime:F2}s"); 
                if (!stepPassed) Console.WriteLine($"[ViewModel] 失敗詳情: {stepDetail}"); 

                testResult.StepResults.Add(stepResultItem);
                logBuilder.AppendLine(stepResultItem.Detail);

                if (useDocSimMode && stepPassed && _docScreenshotService != null)
                {
                    _uiSyncContext.Send(_ =>
                    {
                        correspondingStepVM.Result = stepResultItem.Result;
                        correspondingStepVM.SpendTime = stepResultItem.SpendTime.ToString("F2");
                        correspondingStepVM.Detail = stepResultItem.Detail;
                        RefreshUiRequested?.Invoke();
                    }, null);
                    await Task.Delay(150);
                    _docScreenshotService.CaptureNow($"Step{index + 1:D2}_{task.Name}_PASS");
                }
                else
                {
                    _uiSyncContext.Post(_ =>
                    {
                        correspondingStepVM.Result = stepResultItem.Result;
                        correspondingStepVM.SpendTime = stepResultItem.SpendTime.ToString("F2");
                        correspondingStepVM.Detail = stepResultItem.Detail;    
                    }, null);
                }

                if (!stepPassed)
                {
                    lock (_firstErrorLock)
                    {
                        _firstErrorDetail ??= stepResultItem.Detail;
                    }
                    bool userWantsRetry = false;

                    if (task.RetryTarget > 0)
                    {
                        Console.WriteLine($"[ViewModel] 檢測到 RetryTarget: {task.RetryTarget}，詢問使用者是否重測...");

                        if (ConfirmRetryRequested != null)
                        {
                            string message = $"項目 [{task.Name}] 失敗 \n" +
                                             $"設定要求跳回項目 {task.Name} 重測\n\n" +
                                             $"是否執行重測？\n" +
                                             $"(是: 重測 / 否: 執行失敗並執行清理程序)";

                            userWantsRetry = ConfirmRetryRequested.Invoke(message);
                        }

                        if (userWantsRetry)
                        {
                            Console.WriteLine("[ViewModel] 使用者選擇重測，跳過 NG 項目執行");
                            throw new RetryException(task.RetryTarget - 1);
                        }
                    }
                    Console.WriteLine("[ViewModel] 使用者放棄重測或無重測設定，開始執行 NG 關聯測試...");
                    foreach (int ngTaskIndex in task.NGTest)
                    {
                        int actualIndex = ngTaskIndex - 1;

                        if (actualIndex >= 0 && actualIndex < _testPlan.Tasks.Count)
                        {
                            var ngTask = _testPlan.Tasks[actualIndex];
                            Console.WriteLine($"[ViewModel] 執行 NG 關聯測試: {ngTask.Name}");

                            // 執行 NG 處理插件
                            DLLManagerBLL.ExecuteSpecificPlugin(
                                ngTask.FunctionTestType,
                                ngTask.FunctionTestPath,
                                out _,
                                IntPtr.Zero,
                                testResult,
                                false
                            );
                        }
                    }

                    return false; 
                }
            }
            return true;
        }
    }
}