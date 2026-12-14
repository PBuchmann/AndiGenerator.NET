// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AndiGenerator.UI.Ansichten;

/// <summary>
/// Qualitätsansicht: Verstöße je Kriterium nach der Rangfolge A/B/C. Im Automodus lassen sich Zeilen am Griff ziehen:
/// Die Zeile hängt dann am Mauszeiger, und die Tabelle zeigt an der Ablagestelle eine Lücke mit der Nummerierung, die beim
/// Ablegen entstünde (Vorschau im ViewModel).
/// </summary>
public partial class QualitaetAnsicht : UserControl
{
    /// <summary>So weit (Pixel, im Fenster) muss sich die Maus bewegen, bis die Zeile wirklich verschoben wird.</summary>
    private const double Ziehschwelle = 4;

    private bool ziehen;
    private bool bewegt;
    private Point start;
    private double griffhoehe;

    /// <summary>Initialisiert die Ansicht.</summary>
    public QualitaetAnsicht()
    {
        InitializeComponent();

        // Den Fokus (für Escape) holen, ohne dass die umgebende Bildlaufleiste dorthin springt: Sonst rutscht die Liste unter
        // dem ruhenden Mauszeiger weg, und ein Klick auf den Griff verschiebt die Zeile.
        AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= ReferenceEquals(e.TargetObject, this));
        Ansichtszoom.Anmelden(this);
        Focusable = true;

        // Enter im Feld einer Grenze übernimmt sie (die Bindung schreibt beim Verlassen des Felds).
        AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if (e.Key == Key.Enter && e.Source is TextBox { Classes: var klassen } && klassen.Contains("grenze"))
                {
                    Focus();
                    e.Handled = true;
                }
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (ziehen && e.Key == Key.Escape)
            {
                Beenden(uebernehmen: false, null);
                e.Handled = true;
            }
        };
    }

    private QualitaetAnsichtViewModel? Modell => DataContext as QualitaetAnsichtViewModel;

    /// <summary>
    /// Druck auf einen Griff (Border der Klasse <c>griff</c>) beginnt das Ziehen seiner Zeile; Klick sonst auf die Zeile
    /// wählt sie (Verstöße rechts daneben). Knöpfe der Zeile behandeln ihren Klick selbst.
    /// </summary>
    private void ListeGedrueckt(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // Ins Feld einer Grenze klicken: nur das Feld, nicht die Zeile wählen.
        if ((e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<TextBox>().Any() == true)
        {
            return;
        }

        Border? griff = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("griff"));
        if (griff is { DataContext: Qualitaetszeile zeile } && Modell is { } modell && modell.ZiehenBeginnen(zeile))
        {
            ziehen = true;
            bewegt = false;
            start = e.GetPosition(TopLevel.GetTopLevel(this));
            Border? zeilenrand = griff.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("zeile"));
            griffhoehe = zeilenrand is null ? 0 : e.GetPosition(zeilenrand).Y;
            Schwebezeile.Width = Liste.Bounds.Width;
            Mitfuehren(e);
            e.Pointer.Capture(Liste);
            Focus();
            e.Handled = true;
            return;
        }

        Border? zeilenrahmen = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("zeile"));
        if (zeilenrahmen is { DataContext: Qualitaetszeile gewaehlt } && Modell is { } m)
        {
            m.Waehlen(gewaehlt);
            DetailBildlauf.ScrollToHome();
            e.Handled = true;
        }
    }

    private void ListeBewegt(object? sender, PointerEventArgs e)
    {
        if (!ziehen || Modell is not { } modell)
        {
            return;
        }

        Mitfuehren(e);

        // Erst eine echte Mausbewegung (in Fensterkoordinaten, nicht bloßer Bildlauf) verschiebt die Zeile.
        bewegt |= Point.Distance(e.GetPosition(TopLevel.GetTopLevel(this)), start) >= Ziehschwelle;
        if (!bewegt)
        {
            return;
        }

        // Zeile unter dem Zeiger: obere Hälfte = davor, untere Hälfte = dahinter.
        foreach (Control behaelter in Liste.GetRealizedContainers())
        {
            Point p = e.GetPosition(behaelter);
            if (p.Y >= 0 && p.Y < behaelter.Bounds.Height && behaelter.DataContext is Qualitaetszeile ziel)
            {
                modell.ZiehenUeber(ziel, p.Y < behaelter.Bounds.Height / 2);
                return;
            }
        }
    }

    /// <summary>Hängt die schwebende Zeile an den Mauszeiger (senkrecht beweglich, bündig mit der Tabelle).</summary>
    private void Mitfuehren(PointerEventArgs e)
    {
        Canvas.SetLeft(Schwebezeile, Liste.TranslatePoint(default, Schwebeebene)?.X ?? 0);
        Canvas.SetTop(Schwebezeile, e.GetPosition(Schwebeebene).Y - griffhoehe);
    }

    private void ListeLosgelassen(object? sender, PointerReleasedEventArgs e) => Beenden(uebernehmen: true, e.Pointer);

    private void ListeVerloren(object? sender, PointerCaptureLostEventArgs e) => Beenden(uebernehmen: false, null);

    private void Beenden(bool uebernehmen, IPointer? zeiger)
    {
        if (!ziehen)
        {
            return;
        }

        ziehen = false;
        zeiger?.Capture(null);
        Modell?.ZiehenBeenden(uebernehmen && bewegt);
    }
}
