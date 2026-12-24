namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        /// <summary>Selects one pin (blue glow); all other pins become inactive (gray-white glow).</summary>
        public void SelectPin(PinWindow pin)
        {
            if (pin == null || !_pins.Contains(pin)) return;
            if (ReferenceEquals(_selectedPin, pin)) return;
            _selectedPin = pin;
            for (int i = 0; i < _pins.Count; i++) _pins[i].SetSelected(ReferenceEquals(_pins[i], pin));
        }

        /// <summary>Global mouse-down: the pin under the cursor is selected, any other click clears selection.</summary>
        public void HandlePinMouseDown(int x, int y)
        {
            for (int i = _pins.Count - 1; i >= 0; i--)
            {
                PinWindow pin = _pins[i];
                if (!pin.ClickThrough && pin.ContainsWindowPoint(x, y)) { SelectPin(pin); return; }
            }
            ClearPinSelection();
        }

        /// <summary>Clicking outside every pin clears the selected state of all pins.</summary>
        public void ClearPinSelection()
        {
            if (_selectedPin == null) return;
            _selectedPin = null;
            for (int i = 0; i < _pins.Count; i++) _pins[i].SetSelected(false);
        }
    }
}
