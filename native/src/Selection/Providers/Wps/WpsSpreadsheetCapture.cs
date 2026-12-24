// Read only the selected, bounded rectangle of the captured WPS grid.
// Selection (unlike RangeSelection) does not reuse cells behind a selected shape.
using System;
using System.Text;

namespace DshScreenKit
{
    internal static class WpsSpreadsheetCapture
    {
        internal const int MaxCells = 1024;

        internal static string ReadSelection(IntPtr pane, CaptureTrigger trigger, Native.POINT down,
            Native.POINT up, Func<bool> pending)
        {
            if (Native.ClassNameOf(pane) != "EXCEL7" || !pending()) return "";
            if (trigger != CaptureTrigger.Hotkey && trigger != CaptureTrigger.Drag) return "";
            using (var refs = new WpsCapture.Objects())
            {
                dynamic window = refs.Keep(WpsCapture.GetWindow(pane));
                if (window == null || (int)window.Hwnd != pane.ToInt32()) return "";
                dynamic range = refs.Keep((object)window.Selection);
                if (range == null) return "";
                dynamic areas = refs.Keep((object)range.Areas);
                if ((int)areas.Count != 1) return "";
                dynamic rows = refs.Keep((object)range.Rows);
                dynamic columns = refs.Keep((object)range.Columns);
                int height = rows.Count, width = columns.Count;
                // Check both dimensions before requesting any values. Full columns
                // and entire worksheets may contain more cells than an Int32.
                if (height < 1 || width < 1 || (long)height * width > MaxCells) return "";
                dynamic sheet = refs.Keep((object)range.Worksheet);
                int index = sheet.Index;
                string address = range.Address;
                if (trigger == CaptureTrigger.Drag)
                {
                    if (height == 1 && width == 1) return "";
                    dynamic first = refs.Keep((object)window.RangeFromPoint(down.X, down.Y));
                    dynamic last = refs.Keep((object)window.RangeFromPoint(up.X, up.Y));
                    if (first == null || last == null) return "";
                    if (!MatchesRectangle((int)range.Row, (int)range.Column, height, width,
                        (int)first.Row, (int)first.Column, (int)last.Row, (int)last.Column)) return "";
                }
                object source = (object)range;
                if (height > 1 || width > 1)
                {
                    // WPS reports a single merged cell as the whole merged area.
                    // Preserve the grid if the selection includes other cells too.
                    object merged = range.MergeCells;
                    if (merged is bool && (bool)merged)
                    {
                        dynamic cells = refs.Keep((object)range.Cells);
                        dynamic firstCell = refs.Keep((object)cells[1, 1]);
                        dynamic block = refs.Keep((object)firstCell.MergeArea);
                        if ((string)block.Address == address)
                        {
                            if (trigger == CaptureTrigger.Drag) return "";
                            source = (object)firstCell;
                            height = width = 1;
                        }
                    }
                }
                if (!pending()) return "";
                string text = ReadCells(refs, source, height, width, pending);
                if (string.IsNullOrWhiteSpace(text) || !pending()) return "";
                // Sheet tabs share the same EXCEL7 handle. Recheck both sheet and
                // address so a slow read cannot populate the next selection.
                dynamic active = refs.Keep((object)window.ActiveSheet);
                dynamic current = refs.Keep((object)window.Selection);
                if ((int)active.Index != index || current == null || (string)current.Address != address) return "";
                return text;
            }
        }

        internal static bool MatchesRectangle(int row, int col, int height, int width, int r1, int c1, int r2, int c2)
        {
            return Math.Min(r1, r2) == row && Math.Min(c1, c2) == col
                && Math.Max(r1, r2) == row + height - 1 && Math.Max(c1, c2) == col + width - 1;
        }

        private static string ReadCells(WpsCapture.Objects refs, object selection, int height, int width, Func<bool> pending)
        {
            dynamic range = selection;
            if (height == 1 && width == 1)
                return ClipboardReader.NormalizeText(Convert.ToString((object)range.Text));

            // Text on a mixed range returns DBNull. Fetch strings and blanks in
            // one call. For numbers, dates, booleans and errors ask WPS for the
            // displayed value so e.g. a percentage stays a percentage.
            Array data = (object)range.Value2 as Array;
            if (data == null || data.Rank != 2 || data.GetLength(0) != height || data.GetLength(1) != width) return "";
            int baseRow = data.GetLowerBound(0), baseColumn = data.GetLowerBound(1);
            var result = new StringBuilder();
            bool hasContent = false;
            dynamic cells = null;
            for (int r = 0; r < height; r++)
            {
                for (int c = 0; c < width; c++)
                {
                    if (!pending()) return "";
                    object value = data.GetValue(baseRow + r, baseColumn + c);
                    string field = value as string;
                    if (value != null && value != DBNull.Value && field == null)
                    {
                        if (cells == null) cells = refs.Keep((object)range.Cells);
                        using (var item = new WpsCapture.Objects())
                        {
                            dynamic cell = item.Keep((object)cells[r + 1, c + 1]);
                            field = Convert.ToString((object)cell.Text);
                        }
                    }
                    if (c > 0) result.Append('\t');
                    else if (r > 0) result.Append('\n');
                    if (!string.IsNullOrWhiteSpace(field)) hasContent = true;
                    AppendField(result, field);
                    if (result.Length > SelectionResult.MaxTextChars) return "";
                }
            }
            return hasContent ? result.ToString() : "";
        }

        // Keep leading, interior and trailing empty cells. Quote spreadsheet
        // fields with embedded tabs/newlines so pasted text retains its shape.
        internal static void AppendField(StringBuilder output, string field)
        {
            if (string.IsNullOrEmpty(field)) return;
            field = field.Replace("\0", "").Replace("\r\n", "\n").Replace('\r', '\n');
            if (field.Contains("\t") || field.Contains("\n") || field.Contains("\""))
                output.Append('"').Append(field.Replace("\"", "\"\"")).Append('"');
            else output.Append(field);
        }
    }
}
