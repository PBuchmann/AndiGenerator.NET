// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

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
    /// <summary>Initialisiert die Seiten.</summary>
    public NormalAnsicht()
    {
        InitializeComponent();
        Ablage.AddHandler(DragDrop.DragOverEvent, Ueberziehen);
        Ablage.AddHandler(DragDrop.DropEvent, Ablegen);
        AddHandler(Button.ClickEvent, Geklickt, handledEventsToo: true);
    }

    private static void Ueberziehen(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Ein Klick auf eine Zahl der Pläne zur Wahl holt die Aufstellung darunter ins Bild (Peter, 26.12.2026).</summary>
    private void Geklickt(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button b && b.Classes.Contains("zelle"))
        {
            Dispatcher.UIThread.Post(() => Vergleichskarte.BringIntoView(new Rect(0, 0, 1, Math.Min(Vergleichskarte.Bounds.Height, Bounds.Height * 0.8))), DispatcherPriority.Background);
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
