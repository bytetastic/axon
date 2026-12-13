using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Axon.Terminal;

namespace Axon;

/// <summary>
/// Eine Terminalfläche im Fenster. Zeigt genau eine Sitzung; deren <see cref="TerminalView"/> wird beim Zuweisen
/// hierher umgehängt (ein Visual kann nur einen Elternteil haben). Die Logik, welche Sitzung wohin gehört,
/// liegt im <see cref="MainWindow"/> (MainWindow.Split.cs).
/// </summary>
public partial class TerminalPane : UserControl
{
    const double AnswerNavIdle = 0.6;

    public TerminalPane()
    {
        InitializeComponent();
        AnswerNav.MouseEnter += (_, _) => FadeAnswerNav(1);
        AnswerNav.MouseLeave += (_, _) => FadeAnswerNav(AnswerNavIdle);
    }

    /// <summary>Die Sitzung, die hier gerade zu sehen ist (null = Fläche leer bzw. ausgeblendet).</summary>
    public ClaudeSession? Session { get; private set; }

    /// <summary>Animationen aus: Pfeile ohne Überblendung ein-/ausblenden.</summary>
    public bool AnimationsOff { get; set; }

    /// <summary>Zeigt die Sitzung hier an; die bisher gezeigte wird nur ausgeblendet (sie läuft weiter).</summary>
    public void Show(ClaudeSession s, bool fade)
    {
        if (Session != null && Session != s) Session.View.Visibility = Visibility.Collapsed;
        Session = s;
        var view = s.View;
        if (VisualTreeHelper.GetParent(view) is Panel parent && parent != TerminalHost) parent.Children.Remove(view);
        if (view.Parent == null) TerminalHost.Children.Add(view);
        view.Visibility = Visibility.Visible;
        if (fade)
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Fläche leeren – die Ansicht bleibt (ausgeblendet) hier hängen, bis eine andere Fläche sie braucht.</summary>
    public void Clear()
    {
        if (Session != null) Session.View.Visibility = Visibility.Collapsed;
        Session = null;
        UpdateAnswerNav();
        UpdateExitCard();
    }

    /// <summary>Ansicht einer geschlossenen Sitzung entfernen, egal in welcher Fläche sie hängt.</summary>
    public static void Detach(TerminalView view)
    {
        if (VisualTreeHelper.GetParent(view) is Panel parent) parent.Children.Remove(view);
    }

    /// <summary>Licht am Rand: die aktive Fläche voll, die andere gedämpft.</summary>
    public void SetActive(bool active, bool animate)
    {
        double to = active ? 1 : 0.42;
        if (!animate) { Aura.BeginAnimation(OpacityProperty, null); Aura.Opacity = to; return; }
        Aura.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // ───────────────────────────── Antwort-Pfeile ─────────────────────────────

    /// <summary>Pfeile an die Sitzung anpassen: nur sichtbar, wenn es Antworten gibt.</summary>
    public void UpdateAnswerNav()
    {
        var (any, up, down) = Session?.View.AnswerNav ?? default;
        AnswerUpButton.IsEnabled = up;
        AnswerDownButton.IsEnabled = down;
        if (any && AnswerNav.Visibility != Visibility.Visible)
        {
            AnswerNav.Visibility = Visibility.Visible;
            FadeAnswerNav(AnswerNav.IsMouseOver ? 1 : AnswerNavIdle);
        }
        else if (!any && AnswerNav.Visibility == Visibility.Visible)
        {
            AnswerNav.BeginAnimation(OpacityProperty, null);
            AnswerNav.Opacity = 0;
            AnswerNav.Visibility = Visibility.Collapsed;
        }
    }

    void FadeAnswerNav(double to)
    {
        if (AnimationsOff) { AnswerNav.BeginAnimation(OpacityProperty, null); AnswerNav.Opacity = to; return; }
        AnswerNav.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    // ───────────────────────────── Sitzung beendet ─────────────────────────────

    public void UpdateExitCard()
    {
        var s = Session;
        if (s != null && s.State == SessionState.Exited)
        {
            ExitText.Text = $"Claude Code wurde beendet (Code {s.ExitCode}). Das Gespräch ist gespeichert.";
            if (ExitCard.Visibility == Visibility.Visible) return;
            ExitCard.Visibility = Visibility.Visible;
            ExitCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
        }
        else ExitCard.Visibility = Visibility.Collapsed;
    }
}
