using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Ampaian
{
    static class Native
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080;
        public const long WS_EX_APPWINDOW = 0x00040000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT p);

        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(POINT p);

        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr hwnd, System.Text.StringBuilder name, int max);

        /// <summary>
        /// The folder the pointer is over: the desktop, or the one an Explorer window shows.
        /// Null for anything else, or when an Explorer window has several tabs open on different folders.
        /// </summary>
        public static string? FolderUnderCursor()
        {
            try
            {
                if (!GetCursorPos(out var p)) return null;
                var root = GetAncestor(WindowFromPoint(p), 2); // GA_ROOT
                var name = new System.Text.StringBuilder(64);
                GetClassNameW(root, name, name.Capacity);
                var cls = name.ToString();
                if (cls is "Progman" or "WorkerW")
                    return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (cls != "CabinetWClass") return null;

                var type = Type.GetTypeFromProgID("Shell.Application");
                if (type == null) return null;
                dynamic shell = Activator.CreateInstance(type)!;
                dynamic windows = shell.Windows();
                string? found = null;
                for (int i = 0; i < (int)windows.Count; i++)
                {
                    object? win = windows.Item(i);
                    if (win == null) continue;
                    dynamic w = win;
                    if (Convert.ToInt64((object)w.HWND) != root.ToInt64()) continue;
                    string path = w.Document.Folder.Self.Path;
                    if (found != null && !string.Equals(found, path, StringComparison.OrdinalIgnoreCase)) return null;
                    found = path;
                }
                return found != null && System.IO.Directory.Exists(found) ? found : null;
            }
            catch (Exception ex) { Log.Write("Finding the folder under the pointer failed", ex); return null; }
        }

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);

        public static readonly Guid FOLDERID_Screenshots = new("b7bede81-df94-4682-a7d8-57a52620b86f");

        public static string? KnownFolder(Guid id)
        {
            if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        // Send to the Recycle Bin (not a permanent delete).
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string? pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string? lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        public static bool Recycle(string path)
        {
            const uint FO_DELETE = 3;
            const ushort FOF_ALLOWUNDO = 0x40, FOF_NOCONFIRMATION = 0x10, FOF_SILENT = 0x4, FOF_NOERRORUI = 0x400;
            var op = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = path + "\0\0",
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
            };
            return SHFileOperation(ref op) == 0;
        }

        public static void MakeToolWindow(IntPtr hwnd)
        {
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
        }
    }

    /// <summary>Hidden window that receives WM_CLIPBOARDUPDATE and WM_HOTKEY.</summary>
    sealed class MessageWindow : IDisposable
    {
        readonly HwndSource source;
        public IntPtr Handle => source.Handle;
        public event Action<int, IntPtr>? Message;

        public MessageWindow()
        {
            // A hidden top-level popup (never shown). Clipboard and hotkey messages arrive here.
            var p = new HwndSourceParameters("AmpaianMessages")
            {
                Width = 0,
                Height = 0,
                PositionX = -32000,
                PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000), // WS_POPUP, not visible
                ExtendedWindowStyle = (int)Native.WS_EX_TOOLWINDOW
            };
            source = new HwndSource(p);
            source.AddHook(Hook);
        }

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_CLIPBOARDUPDATE || msg == Native.WM_HOTKEY)
                Message?.Invoke(msg, wParam);
            return IntPtr.Zero;
        }

        public void Dispose() => source.Dispose();
    }

    /// <summary>A global shortcut such as "Ctrl+Alt+P".</summary>
    sealed class HotKey : IDisposable
    {
        const int Id = 0xA11;
        readonly IntPtr hwnd;
        bool registered;

        public HotKey(IntPtr hwnd) { this.hwnd = hwnd; }

        public bool Register(string spec)
        {
            Unregister();
            if (string.IsNullOrWhiteSpace(spec)) return true;
            uint mods = 0x4000; // MOD_NOREPEAT
            Key key = Key.None;
            foreach (var raw in spec.Split('+'))
            {
                var part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= 0x2; break;
                    case "alt": mods |= 0x1; break;
                    case "shift": mods |= 0x4; break;
                    case "win": mods |= 0x8; break;
                    default:
                        if (!Enum.TryParse(part, true, out key)) return false;
                        break;
                }
            }
            if (key == Key.None) return false;
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            registered = Native.RegisterHotKey(hwnd, Id, mods, vk);
            return registered;
        }

        public void Unregister()
        {
            if (registered) Native.UnregisterHotKey(hwnd, Id);
            registered = false;
        }

        public void Dispose() => Unregister();
    }
}
