using ASMPTool.DAL;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ASMPTool.BLL
{
    public class BarcodeFormatBLL
    {
        public const string DefaultFileName = "barcodeformat.csv";

        private readonly List<string> _rawFormats;
        private readonly List<Regex> _compiledPatterns = [];

        public IReadOnlyList<string> AcceptedFormats => _rawFormats;
        public bool HasFormatRestriction => _compiledPatterns.Count > 0;

        public BarcodeFormatBLL(string productModel, string workStation, string? filePath = null)
        {
            string resolvedPath = filePath ?? ResolveDefaultFilePath();
            _rawFormats = BarcodeFormatDAL.ReadBarcodeFormats(resolvedPath, productModel, workStation);

            foreach (string pattern in _rawFormats)
            {
                _compiledPatterns.Add(ConvertPatternToRegex(pattern));
            }

            if (HasFormatRestriction)
            {
                Console.WriteLine($"[BarcodeFormatBLL] 已載入 [{productModel} / {workStation}] 條碼格式 ({_rawFormats.Count} 組): {string.Join(", ", _rawFormats)}");
            }
            else
            {
                Console.WriteLine($"[BarcodeFormatBLL] [{productModel} / {workStation}] 未設定條碼格式，不限制輸入格式。");
            }
        }

        /// <summary>
        /// 驗證輸入條碼是否符合設定格式。
        /// 預設保留 "0"（除錯模式）與 "MTT"（工程模式），永遠允許通過；
        /// 若該機種/工站未設定任何格式，則不限制格式。
        /// </summary>
        public bool IsValid(string? barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return false;

            string trimmed = barcode.Trim();

            // 預設保留的 0（除錯條碼）與 MTT（工程模式）永遠放行
            if (trimmed == "0" || trimmed.Equals("MTT", StringComparison.OrdinalIgnoreCase))
                return true;

            // 未設定格式代表沒有規定格式
            if (!HasFormatRestriction)
                return true;

            foreach (var regex in _compiledPatterns)
            {
                if (regex.IsMatch(trimmed))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 將自訂格式規則轉為完整比對的正規表達式：
        /// - [9]   : 純數字 (0-9)
        /// - [A]   : 純英文 (A-Z, a-z)
        /// - [000] : 幾碼流水號 (每個 0 代表 1 碼數字 0-9，例如 [0000] 代表 4 碼數字)
        /// - [-]   : 英數皆可 (A-Z, a-z, 0-9)
        /// - 無中括號字元 : 指定字元（精確比對）
        /// 範例：ASF[9]-[A][0000] -> ^ASF[0-9]-[A-Za-z][0-9][0-9][0-9][0-9]$
        /// </summary>
        public static Regex ConvertPatternToRegex(string pattern)
        {
            var sb = new StringBuilder();
            sb.Append('^');

            for (int i = 0; i < pattern.Length; i++)
            {
                if (pattern[i] == '[')
                {
                    int closeIdx = pattern.IndexOf(']', i + 1);
                    if (closeIdx != -1)
                    {
                        string token = pattern.Substring(i + 1, closeIdx - i - 1);
                        foreach (char ch in token)
                        {
                            switch (ch)
                            {
                                case '9':
                                case '0':
                                    sb.Append("[0-9]");
                                    break;
                                case 'A':
                                case 'a':
                                    sb.Append("[A-Za-z]");
                                    break;
                                case '-':
                                    sb.Append("[A-Za-z0-9]");
                                    break;
                                default:
                                    sb.Append(Regex.Escape(ch.ToString()));
                                    break;
                            }
                        }

                        i = closeIdx;
                        continue;
                    }
                }

                sb.Append(Regex.Escape(pattern[i].ToString()));
            }

            sb.Append('$');
            return new Regex(sb.ToString(), RegexOptions.Compiled);
        }

        private static string ResolveDefaultFilePath()
        {
            string baseDirPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DefaultFileName);
            if (File.Exists(baseDirPath))
                return baseDirPath;

            return DefaultFileName;
        }
    }
}
