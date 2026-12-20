// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia.Controls;

namespace AndiGenerator.UI;

/// <summary>Kleines Fenster beim ersten Start: Wahl des Verbands (Peter, 20.12.2026).</summary>
public partial class Verbandsdialog : Window
{
    /// <summary>Initialisiert das Fenster (für den XAML-Designer).</summary>
    public Verbandsdialog()
    {
        InitializeComponent();
    }

    /// <summary>Initialisiert das Fenster.</summary>
    /// <param name="wahl">ViewModel.</param>
    public Verbandsdialog(VerbandswahlViewModel wahl)
        : this()
    {
        DataContext = wahl;
        Uebernehmen.Click += (_, _) => Close();
    }
}
