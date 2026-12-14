namespace WtDeck
{
    using System;
    using System.Runtime.InteropServices;
    using System.Text;

    // The Win32 calls the helper is built on.
    internal static class Native
    {
        // ---- consoles -----------------------------------------------------------------------------

        public const UInt32 AttachParentProcess = 0xFFFFFFFF;
        public const UInt32 EnableProcessedInput = 0x0001;
        public const UInt32 CtrlCEvent = 0;

        public const UInt32 ShiftPressed = 0x0010, LeftCtrlPressed = 0x0008, LeftAltPressed = 0x0002, EnhancedKey = 0x0100;

        [StructLayout(LayoutKind.Sequential)]
        public struct Coord
        {
            public Int16 X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SmallRect
        {
            public Int16 Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ScreenBufferInfo
        {
            public Coord Size, Cursor;
            public UInt16 Attributes;
            public SmallRect Window;
            public Coord MaximumWindowSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KeyEventRecord
        {
            public Int32 KeyDown;
            public UInt16 RepeatCount, VirtualKeyCode, VirtualScanCode, UnicodeChar;
            public UInt32 ControlKeyState;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputRecord
        {
            [FieldOffset(0)] public UInt16 EventType;
            [FieldOffset(4)] public KeyEventRecord Key;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean AttachConsole(UInt32 processId);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetConsoleWindow();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean SetConsoleCtrlHandler(IntPtr handler, Boolean add);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean GenerateConsoleCtrlEvent(UInt32 ctrlEvent, UInt32 processGroupId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern UInt32 GetConsoleTitleW(StringBuilder title, UInt32 size);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean SetConsoleTitleW(String title);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern UInt32 GetConsoleProcessList([Out] UInt32[] processList, UInt32 count);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean GetConsoleMode(IntPtr handle, out UInt32 mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean GetConsoleScreenBufferInfo(IntPtr handle, out ScreenBufferInfo info);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean ReadConsoleOutputCharacterW(IntPtr handle, [Out] Char[] buffer, UInt32 length, Coord from, out UInt32 read);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean WriteConsoleInputW(IntPtr handle, [In] InputRecord[] buffer, UInt32 length, out UInt32 written);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean WriteConsoleW(IntPtr handle, String text, UInt32 length, out UInt32 written, IntPtr reserved);

        // ---- files and handles --------------------------------------------------------------------

        public const UInt32 GenericRead = 0x80000000, GenericWrite = 0x40000000, ShareReadWrite = 3, OpenExisting = 3;
        public const Int32 StdInput = -10, StdOutput = -11, StdError = -12;
        public const UInt32 FileTypeDisk = 1, FileTypePipe = 3;
        public const UInt32 MoveReplaceExisting = 1;

        public static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateFileW(String name, UInt32 access, UInt32 share, IntPtr security, UInt32 disposition, UInt32 flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GetStdHandle(Int32 which);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern UInt32 GetFileType(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean MoveFileExW(String from, String to, UInt32 flags);

        // ---- processes ----------------------------------------------------------------------------

        public const UInt32 QueryLimitedInformation = 0x1000;
        public const UInt32 SnapProcess = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct ProcessEntry
        {
            public UInt32 Size, Usage, ProcessId;
            public IntPtr DefaultHeapId;
            public UInt32 ModuleId, Threads, ParentProcessId;
            public Int32 PriorityBase;
            public UInt32 Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public String ExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateToolhelp32Snapshot(UInt32 flags, UInt32 processId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(UInt32 access, Boolean inherit, UInt32 processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern Boolean GetProcessTimes(IntPtr process, out Int64 creation, out Int64 exit, out Int64 kernel, out Int64 user);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern Boolean QueryFullProcessImageNameW(IntPtr process, UInt32 flags, StringBuilder name, ref UInt32 size);

        [DllImport("kernel32.dll")]
        public static extern UInt32 GetCurrentProcessId();

        [DllImport("kernel32.dll")]
        public static extern UInt32 GetCurrentThreadId();

        [DllImport("winmm.dll")]
        public static extern UInt32 timeBeginPeriod(UInt32 milliseconds);

        [DllImport("winmm.dll")]
        public static extern UInt32 timeEndPeriod(UInt32 milliseconds);

        // ---- windows ------------------------------------------------------------------------------

        public const UInt32 GwOwner = 4, GaParent = 1;
        public const Int32 SwRestore = 9;
        public const UInt32 KeyEventKeyUp = 2;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, String className, String title);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern Int32 GetClassNameW(IntPtr window, StringBuilder name, Int32 max);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern Int32 GetWindowTextW(IntPtr window, StringBuilder text, Int32 max);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr window, UInt32 command);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr window, UInt32 flags);

        [DllImport("user32.dll")]
        public static extern UInt32 GetWindowThreadProcessId(IntPtr window, out UInt32 processId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern Boolean SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern Boolean BringWindowToTop(IntPtr window);

        [DllImport("user32.dll")]
        public static extern Boolean IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        public static extern Boolean IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern Boolean ShowWindow(IntPtr window, Int32 command);

        [DllImport("user32.dll")]
        public static extern Boolean AttachThreadInput(UInt32 from, UInt32 to, Boolean attach);

        [DllImport("user32.dll")]
        public static extern void keybd_event(Byte virtualKey, Byte scanCode, UInt32 flags, UIntPtr extra);

        [DllImport("user32.dll")]
        public static extern UInt32 MapVirtualKeyW(UInt32 code, UInt32 mapType);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern UInt32 PrivateExtractIconsW(String file, Int32 index, Int32 width, Int32 height, IntPtr[] icons, UInt32[] ids, UInt32 count, UInt32 flags);

        [DllImport("user32.dll")]
        public static extern Boolean DestroyIcon(IntPtr icon);
    }

    // Something that cannot be done: its message goes to stderr and the exit code is 1.
    internal sealed class Fail : Exception
    {
        public Fail(String message) : base(message)
        {
        }
    }
}
