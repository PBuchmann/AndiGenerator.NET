// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Die Wahl der Wechselregel (Peter, 14.12.2026): Wählt der Klassenleiter nichts, gilt die strenge Regel, solange höchstens ein
/// Viertel der Mannschaften Koppeltermine, Doppelspieltage oder Auswärtskoppeln hat; sonst die Regel im Fenster. Gekoppelte
/// Spiele zwingen zu Doppeln, und der strenge Wechsel ist dort für HiGHS schwer.
/// </summary>
public static class Wechselregeln
{
    /// <summary>Die Regel, die für eine Staffel gilt: die gewählte, bei <see cref="Wechselregel.Automatisch"/> nach der Klasse.</summary>
    /// <param name="staffel">Die Staffel (die Wahl steht in ihrer Einteilung).</param>
    /// <returns><see cref="Wechselregel.Streng"/> oder <see cref="Wechselregel.Fenster"/>.</returns>
    public static Wechselregel Wirksam(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        Stufeneinteilung einteilung = Stufeneinteilung.AusText(staffel.Kriterienstufen);
        if (einteilung.WieMeinl)
        {
            return Wechselregel.Streng;
        }

        Wechselregel gewaehlt = einteilung.Wechsel;
        return gewaehlt == Wechselregel.Automatisch ? NachKlasse(staffel).Regel : gewaehlt;
    }

    /// <summary>Die Regel nach der Klasse und warum, z. B. „3 von 12 Mannschaften haben Koppeltermine“.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die Regel und der Grund.</returns>
    public static (Wechselregel Regel, string Grund) NachKlasse(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        int alle = staffel.Mannschaften.Count;
        int mitKoppel = staffel.Mannschaften.Count(m => m.Auswaertskoppeln.Count > 0 || m.Heimspieltermine.Any(h => h.Koppelung != Terminkoppelung.Keine));
        string grund = mitKoppel == 0
            ? "keine Mannschaft hat Koppeltermine"
            : string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{mitKoppel} von {alle} Mannschaften haben Koppeltermine");
        return (mitKoppel * 4 > alle ? Wechselregel.Fenster : Wechselregel.Streng, grund);
    }
}
