using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Axon;

/// <summary>Tabs für die Sitzung umbenennen. (Die Antwort-Pfeile sitzen in jeder <see cref="TerminalPane"/>.)</summary>
public partial class MainWindow
{
    // ───────────────────────────── Tab umbenennen ─────────────────────────────

    void BeginRename(ClaudeSession s)
    {
        foreach (var x in _sessions) if (x != s) x.IsRenaming = false;
        s.IsRenaming = true;
    }

    void EndRename(ClaudeSession s, string? text, bool commit)
    {
        if (!s.IsRenaming) return;
        s.IsRenaming = false;
        if (commit) s.CustomTitle = text;
        if (s == _current) Title = "Axon – " + s.TabTitle;
        FocusTerminal();
    }

    void RenameBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not ClaudeSession s || !box.IsVisible) return;
        box.Text = s.TabTitle;
        // nach dem Fokuswechsel aus Select() (läuft ebenfalls mit Input-Priorität), sonst holt sich das Terminal den Fokus zurück
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!box.IsVisible) return;
            box.Focus();
            Keyboard.Focus(box);
            box.SelectAll();
        }));
    }

    void RenameBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not ClaudeSession s) return;
        if (e.Key == Key.Enter) { EndRename(s, box.Text, true); e.Handled = true; }
        else if (e.Key == Key.Escape) { EndRename(s, null, false); e.Handled = true; }
    }

    void RenameBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Klick woanders hin übernimmt den Namen (wie im Explorer)
        if (sender is TextBox box && box.Tag is ClaudeSession s && s.IsRenaming && box.IsVisible) EndRename(s, box.Text, true);
    }

    static ClaudeSession? MenuSession(object sender) => (sender as FrameworkElement)?.DataContext as ClaudeSession;

    void TabMenuRename_Click(object sender, RoutedEventArgs e)
    {
        if (MenuSession(sender) is { } s) { Select(s); BeginRename(s); }
    }

    void TabMenuResetName_Click(object sender, RoutedEventArgs e)
    {
        if (MenuSession(sender) is not { } s) return;
        s.CustomTitle = null;
        if (s == _current) Title = "Axon – " + s.TabTitle;
    }

    void TabMenuClose_Click(object sender, RoutedEventArgs e)
    {
        if (MenuSession(sender) is { } s) _ = CloseSession(s);
    }
}
