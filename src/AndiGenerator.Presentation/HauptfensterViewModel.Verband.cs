// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der Verband der Staffeln (Peter, 19.12.2026): einmal gewählt, in den <see cref="Programmeinstellungen"/> gespeichert und in
/// den Einstellungen änderbar. Er gilt für alle Staffeln. Beim ersten Start fragt ein kleines Fenster einmal danach (Peter, 20.12.2026).
/// </summary>
public sealed partial class HauptfensterViewModel
{
    /// <summary>Holt den gewählten Verband (ohne Wahl der <see cref="Verband.Standard"/>).</summary>
    internal Verband GewaehlterVerband
    {
        get
        {
            try
            {
                return Programmeinstellungen.Laden(eigeneBasis).GewaehlterVerband;
            }
            catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
            {
                return Verband.Standard;
            }
        }
    }

    /// <summary>
    /// Fragt beim ersten Start einmal nach dem Verband (Peter, 20.12.2026) und speichert die Wahl; ist er schon gewählt, geschieht
    /// nichts.
    /// </summary>
    /// <returns>Erledigt, sobald gewählt und gespeichert ist.</returns>
    public async Task VerbandBeimErstenStartAsync()
    {
        try
        {
            if (Programmeinstellungen.Laden(eigeneBasis).VerbandFestgelegt)
            {
                return;
            }
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return;
        }

        var wahl = new VerbandswahlViewModel();
        await oberflaeche.VerbandWaehlenAsync(wahl).ConfigureAwait(true);
        VerbandWaehlen(wahl.GewaehlterVerband);
    }

    /// <summary>Speichert den gewählten Verband.</summary>
    /// <param name="verband">Der Verband.</param>
    internal void VerbandWaehlen(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        try
        {
            (Programmeinstellungen.Laden(eigeneBasis) with { VerbandKennung = verband.Kennung }).Speichern(eigeneBasis);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            Statuszeile = "Der Verband ließ sich nicht speichern: " + fehler.Message;
        }
    }
}
