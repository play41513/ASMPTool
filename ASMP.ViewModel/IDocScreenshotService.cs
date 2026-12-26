using System.Threading;
using System.Threading.Tasks;

namespace ASMP.ViewModel
{
    /// <summary>
    /// 文件模擬模式專用的自動截圖服務介面。
    /// 負責擷取 螢幕 (0,0) 至 ASMPTool 右下角畫面，並於測試結束後詢問存放資料夾。
    /// </summary>
    public interface IDocScreenshotService
    {
        void StartSession(string productModel, string workStation);
        void CaptureNow(string label, bool fromScreenOrigin = false);
        object? CaptureWindowSnapshot();
        Task WatchAndCaptureDialogAsync(object? windowSnapshot, string label, bool fromScreenOrigin, CancellationToken cancellationToken);
        void PromptSaveAndCleanup();
        void DiscardSession();
    }
}
