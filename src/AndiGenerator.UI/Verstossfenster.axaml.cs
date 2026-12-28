// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia.Controls;

namespace AndiGenerator.UI;

/// <summary>Zeigt zu einer angeklickten Zahl der Seite „Ihr Plan“, wen es in diesem Plan trifft und wann (Peter, 26.12.2026).</summary>
public partial class Verstossfenster : Window
{
    /// <summary>Initialisiert das Fenster (für den XAML-Designer).</summary>
    public Verstossfenster()
    {
        InitializeComponent();
    }

    /// <summary>Initialisiert das Fenster.</summary>
    /// <param name="normal">ViewModel.</param>
    /// <param name="besitzer">Das Hauptfenster; größer wird das Fenster nicht.</param>
    public Verstossfenster(NormalmodusViewModel normal, Window besitzer)
        : this()
    {
        ArgumentNullException.ThrowIfNull(besitzer);
        DataContext = normal;
        MaxWidth = Math.Max(MinWidth, besitzer.Bounds.Width);
        MaxHeight = Math.Max(MinHeight, besitzer.Bounds.Height * 0.95);
        Schliessen.Click += (_, _) => Close();
    }
}
