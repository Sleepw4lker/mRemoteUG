using System.ComponentModel;

using mRemoteUG.App;

namespace mRemoteUG.UI;

/// <summary>
/// Emptying a <see cref="ToolStripItemCollection"/> that is rebuilt from scratch, and hiding the
/// separators a menu does not need.
/// </summary>
/// <remarks>
/// <see cref="ToolStripItemCollection.Clear"/> disposes nothing, and disposing a
/// <see cref="ToolStripItem"/> does not reach its <see cref="ToolStripItem.Image"/> either. So a
/// drop-down rebuilt from scratch every time it opens leaks its items unless the old contents are
/// disposed first. The images are left alone: menus here take their artwork from the
/// <see cref="Glyphs"/> cache, which hands the same <see cref="System.Drawing.Bitmap"/> to every
/// caller and expects nobody to dispose it.
/// </remarks>
internal static class ToolStripItems
{
    /// <summary>
    /// Empties <paramref name="items"/>, disposing each item, every item on its submenus and the
    /// submenus' drop-down windows, and leaving every image alone.
    /// </summary>
    /// <remarks>
    /// For menus built from shared artwork, such as the connections menus, whose images come
    /// from the <see cref="Glyphs"/> cache. Order matters. Disposing an item removes it from its
    /// collection, so the collection is snapshotted first, or the loop would skip every other
    /// entry. Each item is disposed while it still has its owner, children before the item that
    /// owns them: measured on .NET 10, <see cref="ToolStripItem.IsDisposed"/> is only set when
    /// <c>Dispose</c> finds an <see cref="ToolStripItem.Owner"/>.
    /// </remarks>
    internal static void ClearAndDisposeTree(ToolStripItemCollection items)
    {
        if (items == null)
        {
            return;
        }

        var doomed = new ToolStripItem[items.Count];
        items.CopyTo(doomed, 0);

        foreach (ToolStripItem item in doomed)
        {
            try
            {
                // HasDropDownItems first: reading DropDown creates one when there is none.
                ToolStripDropDown? dropDown = null;
                if (item is ToolStripDropDownItem { HasDropDownItems: true } owner)
                {
                    dropDown = owner.DropDown;
                    ClearAndDisposeTree(dropDown.Items);
                }

                // Takes the item out of `items` as well.
                item.Dispose();
                dropDown?.Dispose();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(
                    "Couldn't dispose a menu item (UI.ToolStripItems)", ex);
            }
        }

        items.Clear();
    }

    /// <summary>
    /// Shows each separator only between two groups of shown items: never first, never last,
    /// never directly after another separator.
    /// </summary>
    /// <remarks>
    /// A <c>ToolStrip</c> draws a separator whether or not anything around it is shown, so
    /// hiding every item between two separators left two lines in a row (#267). Decided from
    /// <c>Available</c>, the visibility an item asks for: <c>Visible</c> also needs the menu
    /// itself on screen and reads false while it is closed. Every separator is set each time,
    /// so one hidden for the last Tab is shown again where this Tab needs it.
    /// </remarks>
    internal static void HideRedundantSeparators(ToolStripItemCollection items)
    {
        ToolStripSeparator? pending = null;
        bool shownItemAbove = false;
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripSeparator separator)
            {
                // Hidden unless a shown item comes after it; only the last of a run can be shown.
                separator.Available = false;
                if (shownItemAbove)
                {
                    pending = separator;
                }
            }
            else if (item.Available)
            {
                if (pending != null)
                {
                    pending.Available = true;
                    pending = null;
                }

                shownItemAbove = true;
            }
        }
    }

    /// <summary>
    /// Runs <see cref="HideRedundantSeparators"/> on <paramref name="menu"/>, and on each of its
    /// submenus, every time one opens, after the code that decides which of its items show.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a context menu or other drop-down, the pass is an <c>Opening</c> handler, and
    /// handlers run in the order they were added: <strong>call this after the menu's own
    /// <c>Opening</c> handlers are attached</strong>, so it runs after them (#464). For a menu
    /// bar or toolbar, it hooks each drop-down button.
    /// </para>
    /// <para>
    /// A submenu is hooked as its parent opens, and hooked again each time, which keeps the
    /// pass last on it and reaches submenus built while the menu was open, such as the
    /// connection tree's folders. The order a submenu runs in is the framework's, not ours: its
    /// owner item's <c>DropDownOpening</c>, where a submenu fills or hides its items, always
    /// comes before the submenu's own <c>Opening</c>, where the pass runs.
    /// </para>
    /// <para>
    /// A cancelled opening is tidied all the same. It is harmless, and it means nothing depends
    /// on whether a handler before or after the pass cancelled.
    /// </para>
    /// </remarks>
    internal static void HideRedundantSeparatorsOnOpening(ToolStrip menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        if (menu is ToolStripDropDown dropDown)
        {
            HookOpening(dropDown);
            return;
        }

        foreach (ToolStripItem item in menu.Items)
        {
            if (item is ToolStripDropDownItem owner)
            {
                HookOwner(owner);
            }
        }
    }

    /// <summary>
    /// Cancels every opening of <paramref name="dropDown"/> that finds it holding no items.
    /// </summary>
    /// <remarks>
    /// For a drop-down filled as it opens, which can be left with nothing in it, so it never
    /// shows as a blank popup (#467). Measured on .NET 10, the framework already arrives at
    /// <c>Opening</c> with <c>Cancel</c> set for an empty drop-down, and does not raise it at
    /// all for an empty one it created itself; this states the intent rather than relying on
    /// that. It only ever cancels, so its place among the <c>Opening</c> handlers does not
    /// matter, and <see cref="HideRedundantSeparatorsOnOpening"/> tidies a cancelled opening
    /// harmlessly.
    /// </remarks>
    internal static void CancelOpeningWhenEmpty(ToolStripDropDown dropDown)
    {
        ArgumentNullException.ThrowIfNull(dropDown);
        dropDown.Opening -= CancelWhenEmpty;
        dropDown.Opening += CancelWhenEmpty;
    }

    private static void CancelWhenEmpty(object? sender, CancelEventArgs e)
    {
        if (sender is ToolStripDropDown { Items.Count: 0 })
        {
            e.Cancel = true;
        }
    }

    private static void HookOpening(ToolStripDropDown dropDown)
    {
        // Removed first, so a drop-down hooked again has the pass once, and last.
        dropDown.Opening -= TidyOnOpening;
        dropDown.Opening += TidyOnOpening;
    }

    private static void HookOwner(ToolStripDropDownItem owner)
    {
        owner.DropDownOpening -= HookDropDownOnOpening;
        owner.DropDownOpening += HookDropDownOnOpening;
    }

    private static void HookDropDownOnOpening(object? sender, EventArgs e)
    {
        // Not read before it opens: reading DropDown creates one for an item that has none.
        if (sender is ToolStripDropDownItem { HasDropDownItems: true } owner)
        {
            HookOpening(owner.DropDown);
        }
    }

    private static void TidyOnOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ToolStripDropDown dropDown)
        {
            return;
        }

        HideRedundantSeparators(dropDown.Items);
        foreach (ToolStripItem item in dropDown.Items)
        {
            if (item is ToolStripDropDownItem owner)
            {
                HookOwner(owner);
            }
        }
    }
}
