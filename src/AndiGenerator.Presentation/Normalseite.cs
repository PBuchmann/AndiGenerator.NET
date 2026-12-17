// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Die Seiten des normalen Modus.</summary>
public enum Normalseite
{
    /// <summary>Dateien ablegen und prüfen.</summary>
    Start,

    /// <summary>Die Planung läuft.</summary>
    Planung,

    /// <summary>Das Ergebnis.</summary>
    Ergebnis,

    /// <summary>Pläne zur Wahl (Peter, 16.12.2026): die Schwerpunkte als Kacheln, rechnend oder fertig.</summary>
    Wahl,
}
