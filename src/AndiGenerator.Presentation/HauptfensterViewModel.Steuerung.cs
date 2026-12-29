// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;

namespace AndiGenerator.Presentation;

/// <summary>
/// Steuerung von außen (MCP-Server): Spielplandaten lesen und ändern – mit derselben
/// Übernahme wie die Oberfläche (speichern, laufende Generierung mit den neuen Daten fortsetzen, Ansichten neu bewerten).
/// </summary>
public sealed partial class HauptfensterViewModel
{
    /// <summary>Liest aus den Spielplandaten (Arbeitskopie der aktuellen Daten).</summary>
    /// <typeparam name="T">Art des Ergebnisses.</typeparam>
    /// <param name="lesen">Was gelesen wird.</param>
    /// <returns>Das Ergebnis oder <c>default</c> ohne Staffel.</returns>
    public T? SpielplandatenLesen<T>(Func<Datenbearbeitung, T> lesen)
    {
        ArgumentNullException.ThrowIfNull(lesen);
        return sitzung is Plansitzung s ? lesen(s.DatenBearbeiten()) : default;
    }

    /// <summary>
    /// Ändert die Spielplandaten und übernimmt sie wie nach dem Dialog „Spielplandaten bearbeiten“: speichern, laufende
    /// Generierung mit den neuen Daten fortsetzen, Pläne neu bewerten, Ansichten aktualisieren.
    /// </summary>
    /// <param name="aenderung">Die Änderung; liefert einen Fehlertext, wenn sie nicht möglich ist (dann wird nichts gespeichert).</param>
    /// <returns><c>null</c> bei Erfolg, sonst der Grund.</returns>
    public async Task<string?> SpielplandatenAendernAsync(Func<Datenbearbeitung, string?> aenderung)
    {
        ArgumentNullException.ThrowIfNull(aenderung);
        if (sitzung is not Plansitzung s)
        {
            return "Es ist keine Staffel geöffnet.";
        }

        using (dienst.Anhalten())
        {
            Datenbearbeitung daten = s.DatenBearbeiten();
            try
            {
                if (aenderung(daten) is string fehler)
                {
                    return fehler;
                }
            }
            catch (ArgumentException fehler)
            {
                return fehler.Message;
            }

            if (!await UebernehmenAsync(s, daten))
            {
                return "Die Änderungen konnten nicht gespeichert werden.";
            }

            KopfAktualisieren(s);
            NachAenderung(s);
            optionenAnsicht?.Laden();
            return null;
        }
    }
}
