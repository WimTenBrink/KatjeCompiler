namespace Desktop.WinForms;

public sealed class CheckboxOnlyListView : ListView
{
    private const int MouseLeftButtonDown = 0x0201;
    private const int MouseLeftButtonUp = 0x0202;
    private const int MouseLeftButtonDoubleClick = 0x0203;
    private const int CancelMode = 0x001F;
    private const int CaptureChanged = 0x0215;
    private ListViewItem? _clickedItem;
    private bool _checkedBeforeClick;
    private bool _clickStartedOnCheckbox;

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == MouseLeftButtonDown)
            BeginMouseClick(message);

        if (message.Msg == MouseLeftButtonDoubleClick)
        {
            BeginMouseClick(message);
            base.WndProc(ref message);
            RestoreNonCheckboxToggle();
            return;
        }

        if (message.Msg == MouseLeftButtonUp)
        {
            base.WndProc(ref message);
            RestoreNonCheckboxToggle();
            ResetMouseClick();
            return;
        }

        if (message.Msg is CancelMode or CaptureChanged)
        {
            base.WndProc(ref message);
            RestoreNonCheckboxToggle();
            ResetMouseClick();
            return;
        }

        base.WndProc(ref message);
    }

    private void BeginMouseClick(Message message)
    {
        Point location = PointFromMessage(message);
        ListViewHitTestInfo hit = HitTest(location);
        _clickedItem = hit.Item;
        _checkedBeforeClick = _clickedItem?.Checked ?? false;
        _clickStartedOnCheckbox = (hit.Location & ListViewHitTestLocations.StateImage) != 0;
    }

    private void RestoreNonCheckboxToggle()
    {
        if (!_clickStartedOnCheckbox && _clickedItem?.ListView == this && _clickedItem.Checked != _checkedBeforeClick)
            _clickedItem.Checked = _checkedBeforeClick;
    }

    private void ResetMouseClick()
    {
        _clickedItem = null;
        _checkedBeforeClick = false;
        _clickStartedOnCheckbox = false;
    }

    private static Point PointFromMessage(Message message)
    {
        long coordinates = message.LParam.ToInt64();
        int x = unchecked((short)(coordinates & 0xFFFF));
        int y = unchecked((short)((coordinates >> 16) & 0xFFFF));
        return new Point(x, y);
    }
}
