using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    internal sealed class AnnotationHistory
    {
        private const int Limit = 100;
        private readonly List<ScreenshotAnnotation> _document = new List<ScreenshotAnnotation>();
        private readonly Stack<ScreenshotAnnotation> _redo = new Stack<ScreenshotAnnotation>();
        private bool _restoreDeletion;

        public AnnotationHistory() { Items = _document.AsReadOnly(); }

        public IList<ScreenshotAnnotation> Items { get; private set; }
        public int RedoCount { get { return _redo.Count; } }
        public bool CanUndo { get { return _document.Count > 0 || _restoreDeletion; } }
        public bool ContainsRedaction
        {
            get { return _document.Exists(a => a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur); }
        }

        // One history operation per completed stroke, never per mouse move.
        public void Commit(ScreenshotAnnotation item, int index = -1)
        {
            if (index < 0) _document.Add(item);
            else _document.Insert(Math.Min(index, _document.Count), item);
            if (_document.Count > Limit) _document.RemoveAt(0);
            _redo.Clear();
            _restoreDeletion = false;
        }

        public int BeginTextEdit(ScreenshotAnnotation item)
        {
            int index = _document.IndexOf(item);
            if (index >= 0)
            {
                _document.RemoveAt(index);
                _restoreDeletion = false;
            }
            return index;
        }

        public void CancelTextEdit(ScreenshotAnnotation item, int index)
        {
            _document.Insert(Math.Max(0, Math.Min(index, _document.Count)), item);
        }

        public bool DeleteLast()
        {
            if (!PopLast()) return false;
            _restoreDeletion = true;
            return true;
        }

        private bool PopLast()
        {
            if (_document.Count == 0) return false;
            var item = _document[_document.Count - 1];
            _document.RemoveAt(_document.Count - 1);
            item.InvalidateDrawing();
            _redo.Push(item);
            return true;
        }

        // Preserve the existing delete shortcut: Ctrl+Z immediately after
        // Delete restores that item. Further undo steps remove strokes.
        public bool Undo() { return _restoreDeletion ? Redo() : PopLast(); }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            _restoreDeletion = false;
            _document.Add(_redo.Pop());
            return true;
        }

        public bool Clear()
        {
            if (_document.Count == 0 && _redo.Count == 0) return false;
            _document.Clear();
            _redo.Clear();
            _restoreDeletion = false;
            return true;
        }
    }
}
