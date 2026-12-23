using Microsoft.Win32.SafeHandles;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ASMPTool
{
    /// <summary>
    /// 使用 Windows 匿名管線 (Anonymous Pipe) 攔截 Native C/C++ DLL 的 stdout / stderr
    /// （包含 printf、puts、fprintf、std::cout、std::cerr 與 Win32 WriteFile），
    /// 並將輸出即時轉發給指定的回呼（例如 DebugConsoleForm）。
    /// </summary>
    internal static class NativeConsoleRedirector
    {
        private const int STD_OUTPUT_HANDLE = -11;
        private const int STD_ERROR_HANDLE = -12;
        private const uint HANDLE_FLAG_INHERIT = 0x00000001;
        private const uint DUPLICATE_SAME_ACCESS = 0x00000002;
        private const uint CP_ACP = 0;

        private const int _O_TEXT = 0x4000;
        private const int _IONBF = 4;
        private const int PipeBufferSize = 64 * 1024;

        private static readonly object _syncLock = new();
        private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private static bool _isStarted = false;
        private static SafeFileHandle? _readPipe;
        private static SafeFileHandle? _writePipe;
        private static Thread? _readerThread;

        #region Win32 API

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bInheritHandle;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreatePipe(
            out SafeFileHandle hReadPipe,
            out SafeFileHandle hWritePipe,
            ref SECURITY_ATTRIBUTES lpPipeAttributes,
            int nSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetHandleInformation(
            SafeFileHandle hObject,
            uint dwMask,
            uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DuplicateHandle(
            IntPtr hSourceProcessHandle,
            IntPtr hSourceHandle,
            IntPtr hTargetProcessHandle,
            out IntPtr lpTargetHandle,
            uint dwDesiredAccess,
            [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
            uint dwOptions);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MultiByteToWideChar(
            uint codePage,
            uint dwFlags,
            byte[] lpMultiByteStr,
            int cbMultiByte,
            [Out] char[]? lpWideCharStr,
            int cchWideChar);

        #endregion

        #region CRT Delegates

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int OpenOsfHandleDelegate(IntPtr osfhandle, int flags);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Dup2Delegate(int fd1, int fd2);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CloseFdDelegate(int fd);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FileNoDelegate(IntPtr stream);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FreopenDelegate(
            [MarshalAs(UnmanagedType.LPStr)] string filename,
            [MarshalAs(UnmanagedType.LPStr)] string mode,
            IntPtr stream);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetVBufDelegate(IntPtr stream, IntPtr buffer, int mode, UIntPtr size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AcrtIobFuncDelegate(uint index);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr LegacyIobFuncDelegate();

        #endregion

        /// <summary>
        /// 建立匿名管線並重導 OS 標準輸出與各 C Runtime 的 stdout / stderr。
        /// 應於程式啟動、載入任何 Native DLL 之前呼叫。
        /// </summary>
        public static bool Start(Action<string> onOutput)
        {
            if (onOutput == null) throw new ArgumentNullException(nameof(onOutput));

            lock (_syncLock)
            {
                if (_isStarted) return true;

                try
                {
                    var sa = new SECURITY_ATTRIBUTES
                    {
                        nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                        lpSecurityDescriptor = IntPtr.Zero,
                        bInheritHandle = true
                    };

                    if (!CreatePipe(out SafeFileHandle readPipe, out SafeFileHandle writePipe, ref sa, PipeBufferSize))
                    {
                        int err = Marshal.GetLastWin32Error();
                        Console.WriteLine($"[NativeConsoleRedirector] CreatePipe 失敗，Win32 錯誤碼: {err}");
                        return false;
                    }

                    // 讀取端不應被子行程繼承，避免讀取端競爭或管線無法關閉
                    SetHandleInformation(readPipe, HANDLE_FLAG_INHERIT, 0);

                    _readPipe = readPipe;
                    _writePipe = writePipe;

                    IntPtr writeHandle = _writePipe.DangerousGetHandle();

                    // 1. 先設定 Win32 STD_OUTPUT_HANDLE / STD_ERROR_HANDLE
                    SetStdHandle(STD_OUTPUT_HANDLE, writeHandle);
                    SetStdHandle(STD_ERROR_HANDLE, writeHandle);

                    // 2. 重導常用 C Runtime 的 stdout (1) 與 stderr (2)
                    RedirectUcrt("ucrtbase.dll", writeHandle);
                    RedirectUcrt("ucrtbased.dll", writeHandle);
                    RedirectLegacyMsvcrt("msvcrt.dll", writeHandle);

                    // 3. 重新確認 OS 標準 Handle 指向我們持續存活的 _writePipe
                    // （因為 CRT 的 _dup2(..., 1/2) 會順帶改寫 STD_OUTPUT_HANDLE / STD_ERROR_HANDLE）
                    SetStdHandle(STD_OUTPUT_HANDLE, writeHandle);
                    SetStdHandle(STD_ERROR_HANDLE, writeHandle);

                    // 4. 啟動背景執行緒持續讀取管線內容
                    _readerThread = new Thread(() => ReadPipeLoop(readPipe, onOutput))
                    {
                        Name = "NativeConsolePipeReader",
                        IsBackground = true
                    };
                    _readerThread.Start();

                    _isStarted = true;
                    return true;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[NativeConsoleRedirector] 初始化失敗: {ex.Message}");
                    CleanupHandles();
                    return false;
                }
            }
        }

        /// <summary>
        /// 停止攔截並釋放管線資源。
        /// </summary>
        public static void Stop()
        {
            lock (_syncLock)
            {
                if (!_isStarted) return;
                _isStarted = false;
                CleanupHandles();
            }
        }

        private static void CleanupHandles()
        {
            try { _writePipe?.Dispose(); } catch { }
            try { _readPipe?.Dispose(); } catch { }
            _writePipe = null;
            _readPipe = null;
        }

        private static void RedirectUcrt(string dllName, IntPtr writeHandle)
        {
            if (!NativeLibrary.TryLoad(dllName, out IntPtr module))
                return;

            try
            {
                if (!TryGetCrtFunctions(module, out var funcs) ||
                    !NativeLibrary.TryGetExport(module, "__acrt_iob_func", out IntPtr iobPtr))
                {
                    return;
                }

                var acrtIobFunc = Marshal.GetDelegateForFunctionPointer<AcrtIobFuncDelegate>(iobPtr);
                IntPtr stdoutStream = acrtIobFunc(1);
                IntPtr stderrStream = acrtIobFunc(2);

                RedirectCrtStream(funcs, stdoutStream, 1, writeHandle);
                RedirectCrtStream(funcs, stderrStream, 2, writeHandle);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NativeConsoleRedirector] 重導 {dllName} 失敗: {ex.Message}");
            }
        }

        private static void RedirectLegacyMsvcrt(string dllName, IntPtr writeHandle)
        {
            if (!NativeLibrary.TryLoad(dllName, out IntPtr module))
                return;

            try
            {
                if (!TryGetCrtFunctions(module, out var funcs) ||
                    !NativeLibrary.TryGetExport(module, "__iob_func", out IntPtr iobPtr))
                {
                    return;
                }

                var iobFunc = Marshal.GetDelegateForFunctionPointer<LegacyIobFuncDelegate>(iobPtr);
                IntPtr iobBase = iobFunc();
                if (iobBase == IntPtr.Zero) return;

                // msvcrt.dll 的 _iobuf (FILE) 大小：x64 為 48 bytes，x86 為 32 bytes
                int fileStructSize = IntPtr.Size == 8 ? 48 : 32;
                IntPtr stdoutStream = IntPtr.Add(iobBase, 1 * fileStructSize);
                IntPtr stderrStream = IntPtr.Add(iobBase, 2 * fileStructSize);

                RedirectCrtStream(funcs, stdoutStream, 1, writeHandle);
                RedirectCrtStream(funcs, stderrStream, 2, writeHandle);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NativeConsoleRedirector] 重導 {dllName} 失敗: {ex.Message}");
            }
        }

        private readonly struct CrtFunctions
        {
            public required OpenOsfHandleDelegate OpenOsfHandle { get; init; }
            public required Dup2Delegate Dup2 { get; init; }
            public required CloseFdDelegate CloseFd { get; init; }
            public required FileNoDelegate FileNo { get; init; }
            public required FreopenDelegate Freopen { get; init; }
            public required SetVBufDelegate SetVBuf { get; init; }
        }

        private static bool TryGetCrtFunctions(IntPtr module, out CrtFunctions funcs)
        {
            funcs = default;

            if (!NativeLibrary.TryGetExport(module, "_open_osfhandle", out IntPtr openPtr) ||
                !NativeLibrary.TryGetExport(module, "_dup2", out IntPtr dup2Ptr) ||
                !NativeLibrary.TryGetExport(module, "_close", out IntPtr closePtr) ||
                !NativeLibrary.TryGetExport(module, "_fileno", out IntPtr filenoPtr) ||
                !NativeLibrary.TryGetExport(module, "freopen", out IntPtr freopenPtr) ||
                !NativeLibrary.TryGetExport(module, "setvbuf", out IntPtr setvbufPtr))
            {
                return false;
            }

            funcs = new CrtFunctions
            {
                OpenOsfHandle = Marshal.GetDelegateForFunctionPointer<OpenOsfHandleDelegate>(openPtr),
                Dup2 = Marshal.GetDelegateForFunctionPointer<Dup2Delegate>(dup2Ptr),
                CloseFd = Marshal.GetDelegateForFunctionPointer<CloseFdDelegate>(closePtr),
                FileNo = Marshal.GetDelegateForFunctionPointer<FileNoDelegate>(filenoPtr),
                Freopen = Marshal.GetDelegateForFunctionPointer<FreopenDelegate>(freopenPtr),
                SetVBuf = Marshal.GetDelegateForFunctionPointer<SetVBufDelegate>(setvbufPtr)
            };

            return true;
        }

        private static void RedirectCrtStream(CrtFunctions funcs, IntPtr streamPtr, int targetFd, IntPtr writeHandle)
        {
            if (streamPtr == IntPtr.Zero) return;

            // 為此 CRT 的 _open_osfhandle 複製一份獨立的 OS Handle（_open_osfhandle 會接管該 Handle 生命週期）
            IntPtr currentProcess = GetCurrentProcess();
            if (!DuplicateHandle(
                    currentProcess,
                    writeHandle,
                    currentProcess,
                    out IntPtr duplicatedHandle,
                    0,
                    true,
                    DUPLICATE_SAME_ACCESS))
            {
                return;
            }

            int pipeFd = funcs.OpenOsfHandle(duplicatedHandle, _O_TEXT);
            if (pipeFd == -1)
            {
                CloseHandle(duplicatedHandle);
                return;
            }

            // WinExe 下 stdout/stderr 預設 _file 為 -2 (_NO_CONSOLE_FILENO)，
            // 先以 freopen("NUL", "w", stream) 讓 FILE 結構綁定到有效的 lowio fd，再以 _dup2 替換成管線。
            IntPtr reopened = funcs.Freopen("NUL", "w", streamPtr);
            int currentFd = reopened != IntPtr.Zero ? funcs.FileNo(streamPtr) : -1;

            funcs.Dup2(pipeFd, targetFd);

            if (currentFd >= 0 && currentFd != targetFd)
            {
                funcs.Dup2(pipeFd, currentFd);
            }

            // 若臨時的 pipeFd 不是最終保留的 fd，釋放它以避免 fd 洩漏
            if (pipeFd != targetFd && pipeFd != currentFd)
            {
                funcs.CloseFd(pipeFd);
            }

            // 關閉緩衝，讓每次 printf 立即寫入管線顯示
            funcs.SetVBuf(streamPtr, IntPtr.Zero, _IONBF, UIntPtr.Zero);
        }

        private static void ReadPipeLoop(SafeFileHandle readPipe, Action<string> onOutput)
        {
            byte[] buffer = new byte[4096];
            byte[] pendingUtf8 = Array.Empty<byte>();
            bool atLineStart = true;

            try
            {
                using var stream = new FileStream(readPipe, FileAccess.Read, bufferSize: 4096, isAsync: false);

                while (true)
                {
                    int bytesRead = stream.Read(buffer, 0, buffer.Length);
                    if (bytesRead <= 0)
                        break;

                    byte[] chunk;
                    if (pendingUtf8.Length > 0)
                    {
                        chunk = new byte[pendingUtf8.Length + bytesRead];
                        Buffer.BlockCopy(pendingUtf8, 0, chunk, 0, pendingUtf8.Length);
                        Buffer.BlockCopy(buffer, 0, chunk, pendingUtf8.Length, bytesRead);
                        pendingUtf8 = Array.Empty<byte>();
                    }
                    else
                    {
                        chunk = new byte[bytesRead];
                        Buffer.BlockCopy(buffer, 0, chunk, 0, bytesRead);
                    }

                    // 若剛好讀滿緩衝區且尾端是不完整的 UTF-8 多位元組字元，保留至下一輪拼接
                    if (bytesRead == buffer.Length)
                    {
                        int trailingIncomplete = CountTrailingIncompleteUtf8Bytes(chunk);
                        if (trailingIncomplete > 0 && trailingIncomplete < chunk.Length)
                        {
                            pendingUtf8 = new byte[trailingIncomplete];
                            Buffer.BlockCopy(chunk, chunk.Length - trailingIncomplete, pendingUtf8, 0, trailingIncomplete);
                            Array.Resize(ref chunk, chunk.Length - trailingIncomplete);
                        }
                    }

                    string text = DecodeNativeBytes(chunk);
                    if (!string.IsNullOrEmpty(text))
                    {
                        string formatted = FormatWithTimestamps(text, ref atLineStart);
                        onOutput(formatted);
                    }
                }

                if (pendingUtf8.Length > 0)
                {
                    string text = DecodeNativeBytes(pendingUtf8);
                    if (!string.IsNullOrEmpty(text))
                    {
                        string formatted = FormatWithTimestamps(text, ref atLineStart);
                        onOutput(formatted);
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                // 正常結束
            }
            catch (IOException)
            {
                // 管線已關閉
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NativeConsoleRedirector] 讀取管線發生例外: {ex.Message}");
            }
        }

        /// <summary>
        /// 逐行解碼原生位元組：每一行優先以嚴格 UTF-8 解碼，
        /// 若該行包含非 UTF-8 位元組（例如繁體中文 Windows 的 Big5 / CP950），
        /// 則僅對該行退回系統 ANSI 字碼頁 (CP_ACP) 解碼，讓 UTF-8 與 Big5 DLL 可同時正常顯示。
        /// </summary>
        private static string DecodeNativeBytes(byte[] bytes)
        {
            if (bytes.Length == 0) return string.Empty;

            var sb = new StringBuilder(bytes.Length);
            int segmentStart = 0;

            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] == (byte)'\n')
                {
                    int segmentLength = i - segmentStart + 1;
                    sb.Append(DecodeSingleSegment(bytes, segmentStart, segmentLength));
                    segmentStart = i + 1;
                }
            }

            if (segmentStart < bytes.Length)
            {
                sb.Append(DecodeSingleSegment(bytes, segmentStart, bytes.Length - segmentStart));
            }

            return sb.ToString();
        }

        private static string DecodeSingleSegment(byte[] bytes, int offset, int count)
        {
            try
            {
                return _strictUtf8.GetString(bytes, offset, count);
            }
            catch (DecoderFallbackException)
            {
                byte[] slice;
                if (offset == 0 && count == bytes.Length)
                {
                    slice = bytes;
                }
                else
                {
                    slice = new byte[count];
                    Buffer.BlockCopy(bytes, offset, slice, 0, count);
                }

                int charCount = MultiByteToWideChar(CP_ACP, 0, slice, slice.Length, null, 0);
                if (charCount <= 0)
                {
                    return Encoding.UTF8.GetString(slice);
                }

                char[] chars = new char[charCount];
                int written = MultiByteToWideChar(CP_ACP, 0, slice, slice.Length, chars, charCount);
                return written > 0 ? new string(chars, 0, written) : Encoding.UTF8.GetString(slice);
            }
        }

        private static int CountTrailingIncompleteUtf8Bytes(byte[] bytes)
        {
            int len = bytes.Length;
            int maxCheck = Math.Min(3, len);

            for (int i = 1; i <= maxCheck; i++)
            {
                byte b = bytes[len - i];
                if ((b & 0x80) == 0)
                {
                    return 0; // ASCII，完整結束
                }

                if ((b & 0xC0) != 0x80)
                {
                    // 找到多 byte UTF-8 的起始位元組
                    int expectedLen;
                    if ((b & 0xE0) == 0xC0) expectedLen = 2;
                    else if ((b & 0xF0) == 0xE0) expectedLen = 3;
                    else if ((b & 0xF8) == 0xF0) expectedLen = 4;
                    else return 0; // 非合法 UTF-8 起始位元組（可能是 Big5）

                    return i < expectedLen ? i : 0;
                }
            }

            return 0;
        }

        private static string FormatWithTimestamps(string text, ref bool atLineStart)
        {
            var sb = new StringBuilder(text.Length + 32);
            string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '\r')
                {
                    // 將 \r\n 或單獨的 \r 統一正規化為 Environment.NewLine
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }
                    sb.Append(Environment.NewLine);
                    atLineStart = true;
                    continue;
                }

                if (c == '\n')
                {
                    sb.Append(Environment.NewLine);
                    atLineStart = true;
                    continue;
                }

                if (atLineStart)
                {
                    sb.Append('[').Append(timestamp).Append("] ");
                    atLineStart = false;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }
    }
}
