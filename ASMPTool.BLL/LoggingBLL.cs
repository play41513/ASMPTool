// ASMPTool.BLL/LoggingBLL.cs

using ASMPTool.DAL;
using ASMPTool.Model;
using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ASMPTool.BLL
{
    public class LoggingBLL
    {
        private const string PendingFolderName = "Pending";
        /// <summary>
        /// 儲存測試日誌，包含本地儲存和NAS儲存。
        /// </summary>
        /// <param name="loginInfo">包含登入使用者和產品資訊的模型。</param>
        /// <param name="testResult">包含測試結果的模型。</param>
        /// <param name="testPlan">包含測試項目的模型。</param>
        /// <returns>如果寫入 NAS 成功或無需寫入，則為 true。</returns>
        public static bool SaveToCSV(LoginInfoModel loginInfo, TestResultModel testResult)
        {
            // Debug 模式：輸入0則不儲存
            if (testResult.ScanBarcodeNumber == "0")
                return true;

            string date = DateTime.Now.ToString("yyMMdd_HHmmss_fff");
            string localLogFolder = @"C:\log";
            string pendingLogFolder = Path.Combine(localLogFolder, PendingFolderName);

            Directory.CreateDirectory(localLogFolder);
            Directory.CreateDirectory(pendingLogFolder);


            string jsonLogString = ConvertTestResultToJson(testResult);

            string finalResult = testResult.FinalResult;
            if (finalResult == "TESTTING")
            {
                // 判斷 jsonLogString 是否包含 "FAIL" 或 "ERROR"
                finalResult = (jsonLogString.Contains("\"Result\": \"FAIL\"") || jsonLogString.Contains("\"Result\": \"ERROR\"")) ? "FAIL" : "PASS";
            }
            string safeBarcodeForFileName = testResult.ScanBarcodeNumber;
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                safeBarcodeForFileName = safeBarcodeForFileName.Replace(c, '_');
            }
            string fileName = $"{date}_[{safeBarcodeForFileName}][Result_{finalResult}].csv";

            string localCsvPath = Path.Combine(localLogFolder, fileName);
            string pendingCsvPath = Path.Combine(pendingLogFolder, fileName);

            // 準備 CSV 內容
            // 1. 給 MES 的基礎資料 (無 LOG 欄位，避免違規字元破壞資料庫)
            string[] localHeaders = ["ProductName", "EmployeeID", "Version", "Barcode", "UnitNumber", "Date", "Result", "ErrorCode", "WorkOrder", "SN", "MAC1", "MAC2", "MAC3", "LOG"];
            string localContentLine = $"{loginInfo.ProductModel},{loginInfo.EmployeeID}," +
                                     $"{loginInfo.Version},{testResult.ScanBarcodeNumber}," +
                                     $"{testResult.UnitNumber},{date}," +
                                     $"{finalResult},{testResult.ErrorCode}," +
                                     $"{loginInfo.WorkOrder},{testResult.SerialNumber}," +
                                     $"{testResult.MACNumber1},{testResult.MACNumber2}," +
                                     $"{testResult.MACNumber3}";
            // 2. 給 NAS/Pending 的完整資料 (附加 csvSafeLogString)
            string[] nasHeaders = ["ProductName", "EmployeeID", "Version", "Barcode", "UnitNumber", "Date", "Result", "ErrorCode", "WorkOrder", "SN", "MAC1", "MAC2", "MAC3", "LOG"];
            string csvSafeLogString = $"\"{jsonLogString.Replace("\"", "\"\"")}\"";
            string pendingContentLine = $"{loginInfo.ProductModel},{loginInfo.EmployeeID}," +
                                 $"{loginInfo.Version},{testResult.ScanBarcodeNumber}," +
                                 $"{testResult.UnitNumber},{date}," +
                                 $"{finalResult},{testResult.ErrorCode}," +
                                 $"{loginInfo.WorkOrder},{testResult.SerialNumber}," +
                                 $"{testResult.MACNumber1},{testResult.MACNumber2}," +
                                 $"{testResult.MACNumber3},{csvSafeLogString}";

            try
            {
                // 1. 寫入本地 Log (C:\log) - 不帶 JSON LOG，專供 MES
                using (StreamWriter writer = new(localCsvPath))
                {
                    writer.WriteLine(string.Join(",", localHeaders));
                    writer.WriteLine(localContentLine);
                }

                // 2. 寫入暫存 Log (C:\log\Pending) - 作為斷網續傳 NAS 的備份，需保有完整 LOG
                using (StreamWriter writer = new(pendingCsvPath))
                {
                    writer.WriteLine(string.Join(",", nasHeaders));
                    writer.WriteLine(pendingContentLine);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"寫入本地檔案失敗: {ex.Message}");
                return false; 
            }

            // 3. 嘗試寫入 NAS
            bool nasSuccess = WriteToNas(loginInfo, testResult, finalResult, csvSafeLogString, date);

            if (nasSuccess)
            {
                // 如果 NAS 寫入成功，刪除 Pending 中的暫存檔
                try { File.Delete(pendingCsvPath); } catch { }
            }
            else
            {
                Console.WriteLine("NAS 寫入失敗，檔案已保留在 Pending 資料夾等待重傳。");
            }

            // 有斷網續傳機制，只要本地寫入成功，就視為成功 (避免跳出警告視窗干擾產線)
            return true;
        }

        /// <summary>
        /// 將日誌資訊寫入 NAS。
        /// </summary>
        private static bool WriteToNas(LoginInfoModel loginInfo, TestResultModel testResult, string finalResult, string logString, string date)
        {
            try
            {
                // 確保 NAS 的 LOG 路徑可用
                if (!Directory.Exists(loginInfo.NAS_IP_Address))
                {
                    Console.WriteLine($"NAS LOG 路徑 '{loginInfo.NAS_IP_Address}' 無法存取。");
                    return false;
                }

                string csvFolder = Path.Combine(loginInfo.NAS_IP_Address, loginInfo.ProductModel, loginInfo.WorkStation, loginInfo.WorkOrder);
                Directory.CreateDirectory(csvFolder);

                string csvPath = Path.Combine(csvFolder, $"{date}_[{testResult.ScanBarcodeNumber}][Result_{finalResult}].csv");

                string[] headers = ["ProductName", "EmployeeID", "Version", "Barcode", "UnitNumber", "Date", "Result", "ErrorCode", "WorkOrder", "SN", "MAC1", "MAC2", "MAC3", "LOG"];
                using (StreamWriter writer = new(csvPath))
                {
                    writer.WriteLine(string.Join(",", headers));
                    writer.WriteLine($"{loginInfo.ProductModel},{loginInfo.EmployeeID}," +
                                     $"{loginInfo.Version},{testResult.ScanBarcodeNumber}," +
                                     $"{testResult.UnitNumber},{date}," +
                                     $"{finalResult},{testResult.ErrorCode}," +
                                     $"{loginInfo.WorkOrder},{testResult.SerialNumber}," +
                                     $"{testResult.MACNumber1},{testResult.MACNumber2}," +
                                     $"{testResult.MACNumber3},{logString}");
                }

                Console.WriteLine("CSV 檔案成功寫入 NAS：" + csvPath);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"寫入 NAS LOG 時發生錯誤: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 檢查與 NAS 的基本連線狀態。
        /// </summary>
        /// <returns>如果可以連線到預設路徑，則為 true。</returns>
        public static bool CheckNasConnection(string dnsPath, string ipPath)
        {
            return NasConnectionDAL.CheckNasConnection(dnsPath, ipPath);
        }
        /// <summary>
        /// 將 TestResult 的所有步驟轉換為 JSON 格式的 Log 字串
        /// </summary>
        /// <param name="testResult">包含測試結果的物件</param>
        /// <returns>格式化後的 JSON 字串</returns>
        public static string ConvertTestResultToJson(TestResultModel testResult)
        {
            // 建立一個列表，用來存放所有步驟的 LogEntry 物件
            var logEntries = new List<LogEntry>();

            foreach (var stepResult in testResult.StepResults)
            {
                string errorCode = stepResult.Result; // 預設值
                JsonElement dataElement = JsonDocument.Parse("{}").RootElement.Clone(); // 預設為空的 JSON 物件 {}

                Match logMatch = Regex.Match(stepResult.Detail, @"LOG:(.*?)#");
                if (logMatch.Success)
                {
                    errorCode = logMatch.Groups[1].Value.Trim();
                }

                Match dataMatch = Regex.Match(stepResult.Detail, @"DATA:({.*}|\[.*\])#", RegexOptions.Singleline);
                if (dataMatch.Success)
                {
                    string jsonString = dataMatch.Groups[1].Value;
                    try
                    {
                        using (JsonDocument doc = JsonDocument.Parse(jsonString))
                        {
                            dataElement = doc.RootElement.Clone();
                        }
                    }
                    catch (JsonException)
                    {
                        // 解析失敗
                    }
                }

                var logEntry = new LogEntry
                {
                    TestStep = stepResult.TestItemName,
                    Result = stepResult.Result,
                    SpendTime = Math.Round(stepResult.SpendTime, 2), // 確保小數點位數
                    ErrorCode = errorCode,
                    Data = dataElement
                };

                logEntries.Add(logEntry);
            }

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
            };

            // 將整個列表序列化成一個 JSON 陣列字串
            return JsonSerializer.Serialize(logEntries, options);
        }

        /// <summary>
        /// 檢查並上傳 Pending 資料夾中的 Log (供背景執行緒呼叫)
        /// </summary>
        public static void UploadPendingLogs(LoginInfoModel currentLoginInfo)
        {
            string pendingLogFolder = @"C:\log\Pending";
            if (!Directory.Exists(pendingLogFolder)) return;

            var files = Directory.GetFiles(pendingLogFolder, "*.csv");
            if (files.Length == 0) return;

            if (!NasConnectionDAL.CheckLogPathConnection(currentLoginInfo.NAS_IP_Address)) return;

            foreach (var file in files)
            {
                try
                {
                    // 讀取 CSV 以獲取正確的資料夾路徑資訊 (ProductModel, WorkOrder)
                    // 讀取第二行資料
                    string[] lines = File.ReadAllLines(file);
                    if (lines.Length < 2)
                    {
                        File.Delete(file); // 檔案損毀，刪除
                        continue;
                    }

                    // 解析 CSV 資料行
                    var columns = lines[1].Split(',');
                    if (columns.Length < 9) continue;

                    string productModel = columns[0];
                    string workOrder = columns[8];
                    string workStation = currentLoginInfo.WorkStation;

                    // 組合 NAS 路徑
                    string nasFolder = Path.Combine(currentLoginInfo.NAS_IP_Address, productModel, workStation, workOrder);
                    if (!Directory.Exists(nasFolder))
                    {
                        Directory.CreateDirectory(nasFolder);
                    }

                    string fileName = Path.GetFileName(file);
                    string destPath = Path.Combine(nasFolder, fileName);

                    // 複製檔案到 NAS
                    File.Copy(file, destPath, true);

                    // 上傳成功後刪除本地暫存
                    File.Delete(file);
                    Console.WriteLine($"背景上傳成功: {fileName}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"背景上傳失敗 ({Path.GetFileName(file)}): {ex.Message}");
                }
            }
        }
    }
}