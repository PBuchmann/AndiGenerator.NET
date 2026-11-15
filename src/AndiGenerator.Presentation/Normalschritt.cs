// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Schritt der Planung im normalen Modus (Leiste oben): erster Plan, Pflicht, Wünsche, Feinschliff.</summary>
/// <param name="Nummer">Die Nummer (1 …).</param>
/// <param name="Titel">Der Titel.</param>
/// <param name="Erledigt">Ob der Schritt erledigt ist (Haken).</param>
/// <param name="Aktiv">Ob gerade an diesem Schritt gearbeitet wird.</param>
public sealed record Normalschritt(int Nummer, string Titel, bool Erledigt, bool Aktiv)
{
    /// <summary>Holt einen Wert, der angibt, ob der Schritt noch offen ist (weder erledigt noch aktiv).</summary>
    public bool Offen => !Erledigt && !Aktiv;

    /// <summary>Holt die Nummer als Text.</summary>
    public string NummerText => Nummer.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
