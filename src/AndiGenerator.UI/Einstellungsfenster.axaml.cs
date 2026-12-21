// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia.Controls;

namespace AndiGenerator.UI;

/// <summary>Die Einstellungen der Staffel in einem eigenen Fenster, für den normalen Modus (Peter, 20.12.2026).</summary>
public partial class Einstellungsfenster : Window
{
    /// <summary>Initialisiert das Fenster (für den XAML-Designer).</summary>
    public Einstellungsfenster()
    {
        InitializeComponent();
    }

    /// <summary>Initialisiert das Fenster.</summary>
    /// <param name="einstellungen">ViewModel.</param>
    public Einstellungsfenster(OptionenAnsichtViewModel einstellungen)
        : this()
    {
        DataContext = einstellungen;
        Schliessen.Click += (_, _) => Close();
    }
}
