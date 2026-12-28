// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AndiGenerator.UI;

/// <summary>Die Seiten des normalen Modus (Dateien, Planung, Ergebnis); Dateien lassen sich auf die Ablage ziehen.</summary>
public partial class NormalAnsicht : UserControl
{
    private NormalmodusViewModel? beobachtet;
    private Verstossfenster? verstossfenster;

    /// <summary>Initialisiert die Seiten.</summary>
    public NormalAnsicht()
    {
        InitializeComponent();
        Ablage.AddHandler(DragDrop.DragOverEvent, Ueberziehen);
        Ablage.AddHandler(DragDrop.DropEvent, Ablegen);
        AddHandler(Button.ClickEvent, Geklickt, handledEventsToo: true);
        DataContextChanged += (_, _) => Beobachten((DataContext as HauptfensterViewModel)?.Normal);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change is not null && change.Property == IsVisibleProperty && !IsVisible)
        {
            // Wechsel in den Expertenmodus: Das Fenster gehört zur Tabelle.
            verstossfenster?.Close();
        }
    }

    private static void Ueberziehen(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Ein Klick auf eine Zahl der Seite „Ihr Plan“ öffnet das Fenster dazu (Peter, 26.12.2026), aber erst, wenn der Klick ganz
    /// verarbeitet ist. Ist es schon offen, hat sich nur sein Inhalt geändert; es kommt nach vorn.
    /// </summary>
    private void Geklickt(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button b && b.Classes.Contains("zelle"))
        {
            Dispatcher.UIThread.Post(VerstossfensterZeigen, DispatcherPriority.Background);
        }
    }

    private void VerstossfensterZeigen()
    {
        if (beobachtet is not { HatPlanbild: true } normal || TopLevel.GetTopLevel(this) is not Window besitzer)
        {
            return;
        }

        if (verstossfenster is not null)
        {
            verstossfenster.Activate();
            return;
        }

        verstossfenster = new Verstossfenster(normal, besitzer);
        verstossfenster.Closed += (_, _) =>
        {
            verstossfenster = null;
            normal.DiagrammSchliessenCommand.Execute(null);
        };
        verstossfenster.Show(besitzer);
    }

    private void Beobachten(NormalmodusViewModel? normal)
    {
        if (beobachtet is not null)
        {
            beobachtet.PropertyChanged -= Geaendert;
        }

        beobachtet = normal;
        if (normal is not null)
        {
            normal.PropertyChanged += Geaendert;
        }
    }

    /// <summary>Gilt die Zahl nicht mehr (Plan genommen, neue Planung, Staffel geschlossen), schließt sich auch ihr Fenster.</summary>
    private void Geaendert(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NormalmodusViewModel.HatPlanbild) && beobachtet is { HatPlanbild: false })
        {
            verstossfenster?.Close();
        }
    }

    private void Ablegen(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not HauptfensterViewModel { Normal: var normal } || e.DataTransfer.TryGetFiles() is not { Length: > 0 } dateien)
        {
            return;
        }

        string[] pfade = [.. dateien.Select(d => d.TryGetLocalPath()).OfType<string>()];
        if (pfade.Length > 0)
        {
            _ = normal.AblegenAsync(pfade);
        }
    }
}
