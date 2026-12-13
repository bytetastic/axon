using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Axon.Services;
using Axon.Visuals;

namespace Axon;

/// <summary>
/// Geteilte Ansicht: zwei Tabs nebeneinander. Links <see cref="PaneA"/> (auch die einzige Fläche, wenn nicht geteilt),
/// rechts <see cref="PaneB"/>. Aktiv ist die Fläche, in die zuletzt geklickt wurde – sie bekommt Tastatur, Statusleiste,
/// Spracheingabe und die Stimmung des Hintergrunds; die andere leuchtet gedämpft weiter.
/// Ein Tab-Klick ersetzt den Inhalt der aktiven Fläche – es sei denn, der Tab ist schon zu sehen, dann wird nur gewechselt.
/// </summary>
public partial class MainWindow
{
    /// <summary>Abstand zwischen den Flächen – zugleich die Griffbreite der Trennlinie.</summary>
    const double SplitGap = 14;
    const double MinPaneWidth = 360;

    int _activePane;              // 0 = links, 1 = rechts
    ClaudeSession? _previous;     // zuletzt aktiver anderer Tab – Vorschlag für „daneben“
    bool _openBeside;             // nächster neuer Tab kommt in die andere Fläche
    bool _dragSplit;

    bool IsSplit => PaneB.Visibility == Visibility.Visible;
    TerminalPane ActivePane => _activePane == 1 && IsSplit ? PaneB : PaneA;
    TerminalPane OtherPane => ActivePane == PaneA ? PaneB : PaneA;

    TerminalPane? PaneOf(ClaudeSession s) =>
        PaneA.Session == s ? PaneA : IsSplit && PaneB.Session == s ? PaneB : null;

    /// <summary>Ist die Sitzung gerade in einer der Flächen zu sehen?</summary>
    bool IsShown(ClaudeSession s) => PanelHost.Visibility == Visibility.Visible && PaneOf(s) != null;

    IEnumerable<TerminalPane> Panes => new[] { PaneA, PaneB };

    void WireSplit()
    {
        SplitButton.Click += (_, _) => ToggleSplit();
        foreach (var pane in Panes)
        {
            var p = pane;
            p.AnswerUpButton.Click += (_, _) => JumpAnswer(p, -1);
            p.AnswerDownButton.Click += (_, _) => JumpAnswer(p, +1);
            p.ExitContinueButton.Click += (_, _) => p.Session?.Restart(true);
            p.ExitNewButton.Click += (_, _) => p.Session?.Restart(false);
            p.ExitCloseButton.Click += (_, _) => { if (p.Session != null) _ = CloseSession(p.Session); };
            // Klick irgendwo in die Fläche (Terminal, Rand, Pfeile, Karte) macht sie zur aktiven
            p.PreviewMouseDown += (_, _) => { if (p.Session != null && p.Session != _current) Select(p.Session); };
        }

        Splitter.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount == 2) { SetSplitRatio(0.5); _settings.Save(); return; }
            _dragSplit = Splitter.CaptureMouse();
        };
        Splitter.MouseMove += (_, e) =>
        {
            if (!_dragSplit) return;
            double w = PanelHost.ActualWidth - SplitGap;
            if (w > 0) SetSplitRatio((e.GetPosition(PanelHost).X - SplitGap / 2) / w);
        };
        Splitter.MouseLeftButtonUp += (_, _) => { if (_dragSplit) Splitter.ReleaseMouseCapture(); };
        Splitter.LostMouseCapture += (_, _) =>
        {
            if (!_dragSplit) return;
            _dragSplit = false;
            _settings.Save();
            HighlightSplitter(Splitter.IsMouseOver);
            FocusTerminal();
        };
        Splitter.MouseEnter += (_, _) => HighlightSplitter(true);
        Splitter.MouseLeave += (_, _) => { if (!_dragSplit) HighlightSplitter(false); };
        PanelHost.SizeChanged += (_, _) => { if (IsSplit) ApplySplitColumns(); };
    }

    // ───────────────────────────── Ein-/Ausschalten ─────────────────────────────

    /// <summary>Knopf bzw. Strg+Umschalt+E: teilen (mit dem zuletzt benutzten anderen Tab) oder wieder zusammenführen.</summary>
    void ToggleSplit()
    {
        if (IsSplit) { Unsplit(_current); return; }
        if (_current == null) { ShowToast("Erst einen Tab öffnen"); return; }
        var other = _previous != null && _previous != _current && _sessions.Contains(_previous)
            ? _previous
            : NeighborOf(_current);
        if (other != null) { ShowBeside(other, focus: false); return; }
        // nur ein Tab: daneben einen neuen öffnen
        _openBeside = true;
        PickFolderAndOpen();
        _openBeside = false;
    }

    ClaudeSession? NeighborOf(ClaudeSession s)
    {
        int i = _sessions.IndexOf(s);
        if (i < 0 || _sessions.Count < 2) return null;
        return _sessions[i + 1 < _sessions.Count ? i + 1 : i - 1];
    }

    /// <summary>Zeigt die Sitzung in der anderen Fläche; die aktive bleibt, wo sie ist (außer focus).</summary>
    void ShowBeside(ClaudeSession s, bool focus)
    {
        if (_current == null || s == _current) { Select(s); return; }
        if (PaneOf(s) == null)
        {
            if (IsSplit) OtherPane.Show(s, fade: true);
            else
            {
                PaneB.Show(s, fade: false);
                OpenSplitLayout();
            }
            s.View.RefreshAnswerNav();
            var pane = PaneOf(s)!;
            pane.UpdateAnswerNav();
            pane.UpdateExitCard();
        }
        if (focus) Select(s);
        else
        {
            SyncPanes(true);
            UpdateMood();
            FocusTerminal();
        }
    }

    void OpenSplitLayout()
    {
        PaneB.Visibility = Visibility.Visible;
        Splitter.Visibility = Visibility.Visible;
        ApplySplitColumns();
        UpdateSplitButton();
        if (_settings.Animation == "aus") return;
        // rechte Fläche gleitet weich herein; die Breiten springen sofort (sonst würde Claude bei jedem Bild neu umbrechen)
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var shift = new TranslateTransform(28, 0);
        PaneB.RenderTransform = shift;
        PaneB.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(560)) { EasingFunction = ease });
        Splitter.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromMilliseconds(200) });
    }

    /// <summary>Zurück zu einer Fläche; <paramref name="keep"/> bleibt sichtbar (Standard: die aktive).</summary>
    void Unsplit(ClaudeSession? keep)
    {
        if (!IsSplit) return;
        keep ??= ActivePane.Session ?? OtherPane.Session;
        bool moveLeft = keep != null && PaneB.Session == keep;
        PaneB.Clear();
        if (moveLeft) PaneA.Show(keep!, fade: false);
        PaneB.BeginAnimation(OpacityProperty, null);
        PaneB.Visibility = Visibility.Collapsed;
        Splitter.Visibility = Visibility.Collapsed;
        _activePane = 0;
        ApplySplitColumns();
        UpdateSplitButton();
        if (keep == null) return;
        _current = keep;
        keep.View.RefreshAnswerNav();
        AfterActiveChanged();
    }

    void UpdateSplitButton()
    {
        if (IsSplit) SplitButton.SetResourceReference(ForegroundProperty, "MintBrush");
        else SplitButton.ClearValue(ForegroundProperty);
        SplitButton.ToolTip = IsSplit ? "Geteilte Ansicht beenden (Strg+Umschalt+E)" : "Zwei Tabs nebeneinander (Strg+Umschalt+E)";
    }

    // ───────────────────────────── Aktive Fläche ─────────────────────────────

    /// <summary>Markierungen der Tabs und Licht der Flächen an die aktive Fläche anpassen.</summary>
    void SyncPanes(bool animate)
    {
        foreach (var x in _sessions)
        {
            x.IsSelected = x == _current;
            x.IsBeside = x != _current && IsSplit && PaneOf(x) != null;
        }
        bool off = _settings.Animation == "aus";
        PaneA.SetActive(!IsSplit || ActivePane == PaneA, animate && !off);
        PaneB.SetActive(ActivePane == PaneB, animate && !off);
    }

    void JumpAnswer(TerminalPane pane, int dir)
    {
        if (pane.Session == null) return;
        if (pane.Session != _current) Select(pane.Session);
        pane.Session.View.JumpToAnswer(dir);
        FocusTerminal();
    }

    // ───────────────────────────── Trennlinie ─────────────────────────────

    void SetSplitRatio(double r)
    {
        _settings.SplitRatio = ClampRatio(r);
        ApplySplitColumns();
    }

    double ClampRatio(double r)
    {
        if (double.IsNaN(r)) r = 0.5;
        double w = PanelHost.ActualWidth - SplitGap;
        double min = w > 0 ? Math.Min(0.5, MinPaneWidth / w) : 0.2;
        return Math.Clamp(r, min, 1 - min);
    }

    void ApplySplitColumns()
    {
        if (!IsSplit)
        {
            PaneColA.Width = new GridLength(1, GridUnitType.Star);
            SplitCol.Width = new GridLength(0);
            PaneColB.Width = new GridLength(0);
            return;
        }
        double r = ClampRatio(_settings.SplitRatio);
        PaneColA.Width = new GridLength(r, GridUnitType.Star);
        SplitCol.Width = new GridLength(SplitGap);
        PaneColB.Width = new GridLength(1 - r, GridUnitType.Star);
    }

    void HighlightSplitter(bool on)
    {
        var d = TimeSpan.FromMilliseconds(on ? 180 : 420);
        SplitterGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, d));
        SplitterGrip.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0.7, d));
        if (on) SplitterGrip.SetResourceReference(Shape.FillProperty, "MintBrush");
        else SplitterGrip.SetResourceReference(Shape.FillProperty, "Accent3ABrush");
    }

    /// <summary>Spracheingabe: Klangkurve unter die Fläche setzen, in die diktiert wird.</summary>
    double PaneCenterOffset(ClaudeSession? s)
    {
        if (s == null || !IsSplit || PaneOf(s) is not { } pane || ContentArea.ActualWidth <= 0) return 0;
        try
        {
            var c = pane.TransformToAncestor(ContentArea).Transform(new Point(pane.ActualWidth / 2, 0));
            return c.X - ContentArea.ActualWidth / 2;
        }
        catch (InvalidOperationException) { return 0; }
    }

    // ───────────────────────────── Tab-Menü ─────────────────────────────

    void TabMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu || menu.DataContext is not ClaudeSession s) return;
        bool beside = _current != null && !IsShown(s);
        foreach (var item in menu.Items.OfType<Control>())
        {
            switch (item.Tag as string)
            {
                case "beside": item.Visibility = beside ? Visibility.Visible : Visibility.Collapsed; break;
                case "unsplit": item.Visibility = IsSplit ? Visibility.Visible : Visibility.Collapsed; break;
                case "splitsep": item.Visibility = beside || IsSplit ? Visibility.Visible : Visibility.Collapsed; break;
            }
        }
    }

    void TabMenuBeside_Click(object sender, RoutedEventArgs e)
    {
        if (MenuSession(sender) is { } s) ShowBeside(s, focus: false);
    }

    void TabMenuUnsplit_Click(object sender, RoutedEventArgs e) => Unsplit(_current);

    // ───────────────────────────── Test ─────────────────────────────

    /// <summary>
    /// Nur für Tests: <c>AXON_TEST_SPLIT=split,swap,tab2,beside3,r0.62,unsplit,close</c> – ab 1,2 s alle 450 ms ein Schritt.
    /// split = Knopf, swap = andere Fläche aktivieren, tabN = Tab N wählen (ab 1), besideN = Tab N daneben,
    /// rX = Verhältnis, close = aktiven Tab schließen. Ergebnis im axon.log.
    /// </summary>
    void ScheduleTestSplit()
    {
        if (Environment.GetEnvironmentVariable("AXON_TEST_SPLIT") is not { Length: > 0 } script) return;
        var steps = new Queue<string>(script.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        t.Tick += (_, _) =>
        {
            t.Interval = TimeSpan.FromMilliseconds(450);
            if (steps.Count == 0) { t.Stop(); return; }
            string step = steps.Dequeue();
            ClaudeSession? Tab(string n) => int.TryParse(n, out int i) && i >= 1 && i <= _sessions.Count ? _sessions[i - 1] : null;
            if (step == "split") ToggleSplit();
            else if (step == "unsplit") Unsplit(_current);
            else if (step == "swap") { if (OtherPane.Session is { } o && IsSplit) Select(o); }
            else if (step == "close") { if (_current != null) _ = CloseSession(_current); }
            else if (step.StartsWith("beside") && Tab(step[6..]) is { } b) ShowBeside(b, focus: false);
            else if (step.StartsWith("tab") && Tab(step[3..]) is { } s) Select(s);
            else if (step.StartsWith('r') && double.TryParse(step[1..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double r)) SetSplitRatio(r);
            AppPaths.Log($"Test-Split {step}: geteilt={IsSplit} links={PaneA.Session?.TabTitle} rechts={(IsSplit ? PaneB.Session?.TabTitle : "-")} aktiv={_current?.TabTitle} " +
                         $"Raster links={PaneA.Session?.View.Cols}x{PaneA.Session?.View.RowsCount} rechts={(IsSplit ? $"{PaneB.Session?.View.Cols}x{PaneB.Session?.View.RowsCount}" : "-")}");
        };
        t.Start();
    }
}
