namespace Desktop.WinForms;

public static class CheckBoxClickBehavior
{
    public static void EnforceCheckboxOnlyMouseToggles(TreeView treeView)
    {
        ArgumentNullException.ThrowIfNull(treeView);
        if (!treeView.CheckBoxes) throw new ArgumentException("The TreeView must have checkboxes enabled.", nameof(treeView));

        treeView.BeforeCheck += (_, e) =>
        {
            if (e.Action == TreeViewAction.ByMouse &&
                (treeView.HitTest(treeView.PointToClient(Cursor.Position)).Location & TreeViewHitTestLocations.StateImage) == 0)
                e.Cancel = true;
        };
    }
}
