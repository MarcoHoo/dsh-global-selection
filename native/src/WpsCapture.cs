// Resolve the foreground WPS pane. Bound native COM and UIA work separately.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal sealed class WpsCapture
    {
        private const uint NativeObjectModel = 0xFFFFFFF0; // OBJID_NATIVEOM
        private static readonly SemaphoreSlim Worker = new SemaphoreSlim(1, 1);

        private static readonly SemaphoreSlim EditWorker = new SemaphoreSlim(1, 1);
        private readonly IntPtr _frame;
        private readonly IntPtr _document;
        private readonly IntPtr _formulaBar;
        private enum PaneKind { Writer, Spreadsheet, CellEdit, Presentation }
        private readonly PaneKind _kind;
        public bool IsCellEdit { get { return _kind == PaneKind.CellEdit; } }
        public bool IsSheet { get { return _kind == PaneKind.Spreadsheet || IsCellEdit; } }
        public bool IsPresentation { get { return _kind == PaneKind.Presentation; } }
        public bool IsWriter { get { return _kind == PaneKind.Writer; } }
        public readonly IntPtr Editor;
        public readonly uint EditorPid;
        internal string Identity { get { return _kind + "|" + Editor + "|" + EditorPid + "|" + _document + "|" + _formulaBar; } }
        internal int BudgetMs { get { return IsSheet && !IsCellEdit ? 2850 : 1600; } }

        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint objectId, ref Guid iid,
            [MarshalAs(UnmanagedType.IDispatch)] out object instance);

        private WpsCapture(IntPtr frame, IntPtr document, IntPtr editor, PaneKind kind, IntPtr formulaBar = default(IntPtr))
        {
            _frame = frame;
            _document = document;
            _formulaBar = formulaBar;
            _kind = kind;
            Editor = editor;
            EditorPid = Native.PidOfWindow(editor);
        }

        // An online document in WPS uses an embedded Chromium (CEF) view.
        // The parent frame is shared with local tabs, and hidden tabs keep
        // their HWNDs. Use only native window metadata, never UIA or titles.
        internal static bool IsWebHostClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return cls == "KCefContainerWindow" || cls == "CefBrowserWindow"
                || cls == "Chrome_RenderWidgetHostHWND"
                || cls.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);
        }

        private static bool IsDocumentPane(string cls)
        {
            return cls == "_WwG" || cls == "EXCEL7" || cls == "mdiClass";
        }

        // Only Win32 class/handle metadata is inspected in the helper. Skip
        // unusually large window trees instead of continuing an incomplete match.
        private static bool VisitWindows(IntPtr parent, Native.EnumWindowProc inspect)
        {
            int remaining = 512;
            Native.EnumChildWindows(parent, delegate(IntPtr child, IntPtr param)
            {
                return --remaining >= 0 && inspect(child, param);
            }, IntPtr.Zero);
            return remaining >= 0;
        }

        internal static bool IsWebEditor(IntPtr frame)
        {
            if (frame == IntPtr.Zero) return false;
            IntPtr focus = Native.FocusedWindow();
            if (focus != IntPtr.Zero && Native.RootWindow(focus) == frame)
            {
                string cls = Native.ClassNameOf(focus);
                if (IsWebHostClass(cls)) return true;
                if (IsDocumentPane(cls) || cls == "EXCEL6" || cls == "EXCEL<") return false;
            }
            // The focus can be on the shared frame or missing during a tab switch.
            // Ignore hidden web tabs and do not confuse a sidebar with an editor.
            bool web = IsWebHostClass(Native.ClassNameOf(frame)), local = false;
            if (!VisitWindows(frame, delegate(IntPtr child, IntPtr unused)
            {
                if (!Native.IsWindowVisible(child)) return true;
                string cls = Native.ClassNameOf(child);
                if (IsDocumentPane(cls)) local = true;
                else if (IsWebHostClass(cls)) web = true;
                return !local;
            })) return true;
            return web && !local;
        }

        // A shared WPS frame can host Writer, Spreadsheets, Presentation or web tabs.
        // Do not search hidden tabs or guess if multiple panes are eligible.
        public static bool TryResolve(IntPtr frame, out WpsCapture target)
        {
            target = null;
            IntPtr focus = Native.FocusedWindow();
            string focusClass = Native.ClassNameOf(focus);
            if (focusClass == "EXCEL6" || focusClass == "EXCEL<")
                return TryResolveEdit(frame, focus, out target);
            IntPtr pane = IntPtr.Zero;
            bool found = false, ambiguous = false;
            if (!VisitWindows(frame, delegate(IntPtr child, IntPtr unused)
            {
                if (!Native.IsWindowVisible(child)) return true;
                string cls = Native.ClassNameOf(child);
                if (!IsDocumentPane(cls)) return true;
                found = true;
                // Allow the document, its editor, or a containing WPS frame.
                // A sibling control (e.g. a find box) must not expose old text.
                if (focus != IntPtr.Zero && focus != child && !Native.IsChild(focus, child)
                    && !Native.IsChild(child, focus)) return true;
                if (pane != IntPtr.Zero) { ambiguous = true; return false; }
                pane = child;
                return true;
            })) return false;
            if (!found) return true;
            if (ambiguous || pane == IntPtr.Zero) return false;

            if (Native.RootWindow(pane) != frame) return false;
            string paneClass = Native.ClassNameOf(pane);
            string proc = Native.ProcessNameOfWindow(pane);
            if (paneClass == "mdiClass" && AppRules.IsWpsPresentation(proc))
            {
                IntPtr client = Native.GetAncestor(pane, Native.GA_PARENT);
                if (Native.ClassNameOf(client) != "MDIClient" || Native.PidOfWindow(client) != Native.PidOfWindow(pane))
                    return false;
                target = new WpsCapture(frame, client, pane, PaneKind.Presentation);
            }
            else if (paneClass == "EXCEL7" && AppRules.IsWpsSpreadsheet(proc))
                target = new WpsCapture(frame, pane, pane, PaneKind.Spreadsheet);
            else if (paneClass == "_WwG" && AppRules.IsWpsWriter(proc))
            {
                IntPtr document = WpsWriterCapture.DocumentOf(pane);
                if (document == IntPtr.Zero) return false;
                target = new WpsCapture(frame, document, pane, PaneKind.Writer);
            }
            else return false;
            return true;
        }

        // In-cell editing moves focus from EXCEL7 to its sibling EXCEL6.
        // Only the matching formula bar exposes the selected substring through
        // TextPattern. Do not read the grid, another workbook or the entire value.
        private static bool TryResolveEdit(IntPtr frame, IntPtr focus, out WpsCapture target)
        {
            target = null;
            if (!Native.IsWindowVisible(focus) || Native.RootWindow(focus) != frame ||
                !AppRules.IsWpsSpreadsheet(Native.ProcessNameOfWindow(focus))) return false;
            IntPtr parent = Native.GetAncestor(focus, Native.GA_PARENT);
            bool inline = Native.ClassNameOf(focus) == "EXCEL6";
            IntPtr book = inline ? Native.GetAncestor(parent, Native.GA_PARENT) : parent;
            if (Native.ClassNameOf(book) != "XLMAIN") return false;
            uint pid = Native.PidOfWindow(focus);
            IntPtr grid = IntPtr.Zero, formula = IntPtr.Zero;
            bool ambiguous = false;
            if (!VisitWindows(book, delegate(IntPtr hwnd, IntPtr unused)
            {
                if (!Native.IsWindowVisible(hwnd) || Native.PidOfWindow(hwnd) != pid) return true;
                string cls = Native.ClassNameOf(hwnd);
                if (cls == "EXCEL7" && (!inline || Native.GetAncestor(hwnd, Native.GA_PARENT) == parent))
                {
                    if (grid != IntPtr.Zero) ambiguous = true;
                    grid = hwnd;
                }
                if (cls == "EXCEL<" && Native.GetAncestor(hwnd, Native.GA_PARENT) == book)
                {
                    if (formula != IntPtr.Zero) ambiguous = true;
                    formula = hwnd;
                }
                return !ambiguous;
            })) return false;
            if (ambiguous || grid == IntPtr.Zero || formula == IntPtr.Zero || (!inline && focus != formula)) return false;
            target = new WpsCapture(frame, grid, focus, PaneKind.CellEdit, formula);
            return true;
        }

        public bool Accepts(CaptureTrigger trigger, IntPtr downWindow, Native.POINT anchor)
        {
            if (trigger == CaptureTrigger.Hotkey) return true;
            if (IsPresentation)
            {
                // WPP's formatting popup includes transparent margins over
                // the mouse-up point. The COM reader still checks both points
                // against the selected text and hit-tests the original shape.
                if (!InsideEditor(downWindow)) return false;
                IntPtr end = Native.WindowFromPoint(anchor);
                return InsideEditor(end) || (Native.PidOfWindow(end) == EditorPid &&
                    Native.ClassNameOf(end) == "Qt5QWindowToolSaveBits" &&
                    Native.GetWindowRectSafe(Editor).Contains(anchor.X, anchor.Y));
            }
            if (IsCellEdit)
            {
                // The WPS formatting popup may cover the pointer on mouse-up.
                // The actual drag still has to start in the focused editor.
                if (!InsideEditor(downWindow)) return false;
                IntPtr end = Native.WindowFromPoint(anchor);
                return InsideEditor(end) || end == _document ||
                    (Native.PidOfWindow(end) == EditorPid && Native.GetWindowRectSafe(Editor).Contains(anchor.X, anchor.Y));
            }
            // A double-click in the grid starts editing. Leave that action alone.
            if (IsSheet && trigger != CaptureTrigger.Drag) return false;
            return InsideEditor(downWindow) && InsideEditor(Native.WindowFromPoint(anchor));
        }

        private bool InsideEditor(IntPtr hwnd)
        {
            return hwnd == Editor || Native.IsChild(Editor, hwnd);
        }

        public bool IsCurrent()
        {
            WpsCapture current;
            return Native.GetForegroundWindow() == _frame && TryResolve(_frame, out current)
                && current != null && current.Editor == Editor && current._document == _document
                && current.EditorPid == EditorPid && current._formulaBar == _formulaBar;
        }

        public Task<string> ReadAsync(CaptureTrigger trigger, Native.POINT down, Native.POINT up, Func<bool> pending)
        {
            if (IsCellEdit)
            {
                return ReadOnWorkerAsync(delegate
                {
                    if (!pending() || !IsCurrent()) return "";
                    return UiaCapture.ReadDirectSelection(_formulaBar, EditorPid);
                }, 1100, EditWorker, ApartmentState.MTA);
            }
            int timeout = IsSheet ? 2500 : IsPresentation ? 1200 : 500;
            return OnStaAsync(delegate
            {
                if (!pending() || !IsCurrent()) return "";
                if (IsPresentation) return WpsPresentationCapture.ReadSelection(Editor, trigger, down, up);
                if (IsWriter) return WpsWriterCapture.ReadSelection(Editor, _document, trigger, down, up);
                var timer = Stopwatch.StartNew();
                return WpsSpreadsheetCapture.ReadSelection(Editor, trigger, down, up,
                    () => pending() && timer.ElapsedMilliseconds < timeout && Native.GetForegroundWindow() == _frame);
            }, timeout);
        }

        internal static object GetWindow(IntPtr pane)
        {
            var dispatch = new Guid("00020400-0000-0000-C000-000000000046");
            object instance;
            int hr = AccessibleObjectFromWindow(pane, NativeObjectModel, ref dispatch, out instance);
            if (hr != 0 && UiaCapture.IsTimeout(new COMException("", hr))) throw new TimeoutException();
            return hr == 0 ? instance : null;
        }

        // Null means API unavailable (Writer may try scoped UIA). An empty
        // string is a definitive non-text selection, cancellation or stale target.
        internal static Task<string> OnStaAsync(Func<string> read, int timeoutMs)
        {
            return ReadOnWorkerAsync(read, timeoutMs, Worker, ApartmentState.STA);
        }

        private static async Task<string> ReadOnWorkerAsync(Func<string> read, int timeoutMs,
            SemaphoreSlim slot, ApartmentState apartment)
        {
            // A timed-out call can outlive its caller. Keep the slot until it
            // actually returns so repeated hotkeys cannot strand more threads.
            if (!await slot.WaitAsync(80).ConfigureAwait(false)) return "";
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var thread = new Thread(delegate()
                {
                    string text = null;
                    try { text = read(); }
                    catch (Exception ex)
                    {
                        if (UiaCapture.IsTimeout(ex)) result.TrySetException(new TimeoutException());
                        // COM exception messages can include document content.
                        Log.Info("WPS selection unavailable hr=" + ex.HResult.ToString("X8"));
                    }
                    finally
                    {
                        slot.Release();
                        result.TrySetResult(text);
                    }
                });
                thread.IsBackground = true;
                thread.Name = "wps-selection";
                thread.SetApartmentState(apartment);
                thread.Start();
            }
            catch
            {
                slot.Release();
                return null;
            }
            if (await Task.WhenAny(result.Task, Task.Delay(timeoutMs)).ConfigureAwait(false) == result.Task)
                return await result.Task.ConfigureAwait(false);
            throw new TimeoutException();
        }

        // Track only references obtained on this STA. Release them in reverse
        // order without tearing down any other consumer's COM references.
        internal sealed class Objects : IDisposable
        {
            private readonly Stack<object> _items = new Stack<object>();

            public dynamic Keep(object item)
            {
                if (item != null && Marshal.IsComObject(item)) _items.Push(item);
                return item;
            }

            public void Dispose()
            {
                while (_items.Count != 0) Marshal.ReleaseComObject(_items.Pop());
            }
        }
    }
}
