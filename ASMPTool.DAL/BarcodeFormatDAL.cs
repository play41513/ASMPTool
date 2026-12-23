using System;
using System.Collections.Generic;
using System.IO;

namespace ASMPTool.DAL
{
    public class BarcodeFormatDAL
    {
        /// <summary>
        /// 從 CSV 檔案讀取指定產品型號與工站的可接受條碼格式清單。
        /// 檔案格式：產品型號,工站,可接受格式一,可接受格式二,...（可不填滿）
        /// 若檔案不存在或找不到對應設定，回傳空清單（代表不限制格式）。
        /// </summary>
        public static List<string> ReadBarcodeFormats(string filePath, string productModel, string workStation)
        {
            var exactFormats = new List<string>();
            var wildcardFormats = new List<string>();
            bool hasExactRow = false;

            if (!File.Exists(filePath))
            {
                Console.WriteLine($"[BarcodeFormatDAL] 找不到條碼格式設定檔: {filePath}（不限制條碼格式）");
                return exactFormats;
            }

            using var reader = new StreamReader(filePath);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#') || trimmed.StartsWith("//"))
                    continue;

                var columns = line.Split(',');
                if (columns.Length < 2)
                    continue;

                string rowProduct = columns[0].Trim();
                string rowStation = columns[1].Trim();

                // 略過標題列
                if (rowProduct.Equals("產品型號", StringComparison.OrdinalIgnoreCase) ||
                    rowProduct.Equals("ProductModel", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!rowProduct.Equals(productModel, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (rowStation.Equals(workStation, StringComparison.OrdinalIgnoreCase))
                {
                    hasExactRow = true;
                    AddNonEmptyFormats(columns, exactFormats);
                }
                else if (rowStation == "*" || string.IsNullOrEmpty(rowStation))
                {
                    AddNonEmptyFormats(columns, wildcardFormats);
                }
            }

            return hasExactRow ? exactFormats : wildcardFormats;
        }

        private static void AddNonEmptyFormats(string[] columns, List<string> target)
        {
            for (int i = 2; i < columns.Length; i++)
            {
                string format = columns[i].Trim();
                if (!string.IsNullOrEmpty(format))
                {
                    target.Add(format);
                }
            }
        }
    }
}
