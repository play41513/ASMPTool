using ASMP.ViewModel;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ASMPTool
{
    /// <summary>
    /// 文件模擬模式自動截圖服務：
    /// 擷取範圍固定為螢幕 (0, 0) 至 ASMPTool 主視窗最右下角座標，
    /// 暫存於系統 Temp 目錄，測試結束後彈出資料夾選擇視窗讓使用者指定存放位置。
    /// </summary>
    internal sealed class DocScreenshotService : IDocScreenshotService
    {
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        private readonly Form _ownerForm;
        private readonly IntPtr _ownerHandle;
        private readonly object _captureLock = new();

        private string? _tempDir;
        private int _sequence = 0;
        private int _capturedCount = 0;

        public DocScreenshotService(Form ownerForm)
        {
            _ownerForm = ownerForm;
            _ownerHandle = ownerForm.Handle;
        }

        #region Win32 API

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        #endregion

        public void StartSession(string productModel, string workStation)
        {
            lock (_captureLock)
            {
                DiscardSessionNoLock();

                string safeModel = SanitizeFileName(productModel);
                string safeStation = SanitizeFileName(workStation);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

                _tempDir = Path.Combine(
                    Path.GetTempPath(),
                    "ASMPTool_DocScreenshots",
                    $"{safeModel}_{safeStation}_{stamp}");

                Directory.CreateDirectory(_tempDir);
                _sequence = 0;
                _capturedCount = 0;
                Console.WriteLine($"[DocScreenshot] 已建立截圖暫存工作階段: {_tempDir}");
            }
        }

        public void CaptureNow(string label, bool fromScreenOrigin = false)
        {
            lock (_captureLock)
            {
                if (string.IsNullOrEmpty(_tempDir) || !Directory.Exists(_tempDir))
                    return;

                try
                {
                    Rectangle captureRect = GetCaptureRectangle(fromScreenOrigin);
                    if (captureRect.Width <= 0 || captureRect.Height <= 0)
                        return;

                    _sequence++;
                    string safeLabel = SanitizeFileName(label);
                    string fileName = $"{_sequence:D3}_{safeLabel}.png";
                    string filePath = Path.Combine(_tempDir, fileName);

                    using (var bitmap = new Bitmap(captureRect.Width, captureRect.Height))
                    {
                        using (var g = Graphics.FromImage(bitmap))
                        {
                            g.CopyFromScreen(
                                captureRect.Left,
                                captureRect.Top,
                                0,
                                0,
                                captureRect.Size,
                                CopyPixelOperation.SourceCopy);
                        }
                        bitmap.Save(filePath, ImageFormat.Png);
                    }

                    _capturedCount++;
                    string modeText = fromScreenOrigin ? "Origin(0,0)->FormBR" : "FormOnly";
                    Console.WriteLine($"[DocScreenshot] 已自動截圖 [{modeText}] ({captureRect.Left},{captureRect.Top} {captureRect.Width}x{captureRect.Height}): {fileName}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DocScreenshot] 截圖失敗 ({label}): {ex.Message}");
                }
            }
        }

        public object? CaptureWindowSnapshot()
        {
            return GetVisibleProcessWindows();
        }

        public async Task WatchAndCaptureDialogAsync(object? windowSnapshot, string label, bool fromScreenOrigin, CancellationToken cancellationToken)
        {
            var beforeWindows = windowSnapshot as HashSet<IntPtr> ?? [];

            try
            {
                const int pollIntervalMs = 100;
                const int maxWaitForWindowMs = 2000;
                const int settleDelayMs = 700;

                int elapsedMs = 0;
                bool dialogDetected = false;

                while (elapsedMs < maxWaitForWindowMs && !cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(pollIntervalMs, cancellationToken);
                    elapsedMs += pollIntervalMs;

                    var currentWindows = GetVisibleProcessWindows();
                    foreach (IntPtr hwnd in currentWindows)
                    {
                        if (!beforeWindows.Contains(hwnd))
                        {
                            dialogDetected = true;
                            break;
                        }
                    }

                    if (dialogDetected)
                    {
                        // 偵測到 DLL 視窗彈出後，稍候讓圖片與清單繪製完成再截圖
                        await Task.Delay(settleDelayMs, cancellationToken);
                        CaptureNow(label, fromScreenOrigin);
                        return;
                    }
                }

                // 若逾時仍未偵測到同行程新視窗（例如外部子行程視窗），若尚未取消仍補截一張
                if (!cancellationToken.IsCancellationRequested)
                {
                    CaptureNow(label, fromScreenOrigin);
                }
            }
            catch (OperationCanceledException)
            {
                // DLL 已提前結束，略過彈窗截圖
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DocScreenshot] 監控彈窗截圖發生例外 ({label}): {ex.Message}");
            }
        }

        public void PromptSaveAndCleanup()
        {
            string? tempDirToSave;
            int countToSave;

            lock (_captureLock)
            {
                tempDirToSave = _tempDir;
                countToSave = _capturedCount;
            }

            if (string.IsNullOrEmpty(tempDirToSave) || !Directory.Exists(tempDirToSave) || countToSave == 0)
            {
                DiscardSession();
                return;
            }

            void ShowFolderDialogOnUi()
            {
                try
                {
                    _ownerForm.BringToFront();
                    using var folderDialog = new FolderBrowserDialog
                    {
                        Description = $"文件自動截圖完成（共 {countToSave} 張），請選擇存放資料夾",
                        UseDescriptionForTitle = true,
                        ShowNewFolderButton = true
                    };

                    if (folderDialog.ShowDialog(_ownerForm) == DialogResult.OK &&
                        !string.IsNullOrWhiteSpace(folderDialog.SelectedPath))
                    {
                        string destFolder = folderDialog.SelectedPath;
                        Directory.CreateDirectory(destFolder);

                        string[] pngFiles = Directory.GetFiles(tempDirToSave, "*.png");
                        int copied = 0;
                        foreach (string srcFile in pngFiles)
                        {
                            string destFile = Path.Combine(destFolder, Path.GetFileName(srcFile));
                            File.Copy(srcFile, destFile, overwrite: true);
                            copied++;
                        }

                        Console.WriteLine($"[DocScreenshot] 已將 {copied} 張截圖儲存至: {destFolder}");
                        MessageBox.Show(
                            _ownerForm,
                            $"已成功儲存 {copied} 張文件截圖至：\n{destFolder}",
                            "文件截圖儲存完成",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    else
                    {
                        Console.WriteLine("[DocScreenshot] 使用者取消選擇截圖存放資料夾。");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DocScreenshot] 儲存截圖失敗: {ex.Message}");
                    MessageBox.Show(
                        _ownerForm,
                        $"儲存文件截圖時發生錯誤：\n{ex.Message}",
                        "錯誤",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    DiscardSession();
                }
            }

            if (_ownerForm.InvokeRequired)
            {
                _ownerForm.Invoke(ShowFolderDialogOnUi);
            }
            else
            {
                ShowFolderDialogOnUi();
            }
        }

        public void DiscardSession()
        {
            lock (_captureLock)
            {
                DiscardSessionNoLock();
            }
        }

        private void DiscardSessionNoLock()
        {
            if (!string.IsNullOrEmpty(_tempDir))
            {
                try
                {
                    if (Directory.Exists(_tempDir))
                    {
                        Directory.Delete(_tempDir, recursive: true);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DocScreenshot] 清理暫存資料夾失敗: {ex.Message}");
                }
            }

            _tempDir = null;
            _sequence = 0;
            _capturedCount = 0;
        }

        private Rectangle GetCaptureRectangle(bool fromScreenOrigin)
        {
            RECT rect;
            bool gotRect = DwmGetWindowAttribute(
                _ownerHandle,
                DWMWA_EXTENDED_FRAME_BOUNDS,
                out rect,
                Marshal.SizeOf<RECT>()) == 0;

            if (!gotRect)
            {
                gotRect = GetWindowRect(_ownerHandle, out rect);
            }

            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            if (!gotRect || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            {
                Rectangle primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
                return primary;
            }

            if (fromScreenOrigin)
            {
                // MessageWindowDLL / USBDevConnInfoDLL：擷取螢幕 (0, 0) 至 ASMPTool 最右下角
                int width = Math.Max(1, Math.Min(rect.Right, virtualScreen.Right));
                int height = Math.Max(1, Math.Min(rect.Bottom, virtualScreen.Bottom));
                return new Rectangle(0, 0, width, height);
            }
            else
            {
                // 其他情境（主畫面、ScanDLL、測項 PASS、總 PASS）：只擷取 ASMPTool 視窗範圍
                int left = Math.Max(virtualScreen.Left, rect.Left);
                int top = Math.Max(virtualScreen.Top, rect.Top);
                int right = Math.Min(virtualScreen.Right, rect.Right);
                int bottom = Math.Min(virtualScreen.Bottom, rect.Bottom);
                return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
            }
        }

        private static HashSet<IntPtr> GetVisibleProcessWindows()
        {
            var result = new HashSet<IntPtr>();
            uint currentPid = (uint)Environment.ProcessId;

            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid != currentPid)
                    return true;

                if (GetWindowRect(hWnd, out RECT rect))
                {
                    int w = rect.Right - rect.Left;
                    int h = rect.Bottom - rect.Top;
                    if (w > 50 && h > 50)
                    {
                        result.Add(hWnd);
                    }
                }

                return true;
            }, IntPtr.Zero);

            return result;
        }

        private static string SanitizeFileName(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return "Step";

            string sanitized = input.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                sanitized = sanitized.Replace(c, '_');
            }
            sanitized = sanitized.Replace(' ', '_');
            return sanitized.Length > 60 ? sanitized[..60] : sanitized;
        }
    }
}
