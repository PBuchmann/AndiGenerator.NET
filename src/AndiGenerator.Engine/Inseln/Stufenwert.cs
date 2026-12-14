// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Bewertung eines Plans im Automodus (MIGRATIONSPLAN Abschnitt 11), immer mit den Gewichtungen des Anwenders:
/// Zahl der harten Fehler, der Verstöße der Stufen A und B (E14), der C-Verstöße und der C-Ausreißer (Mannschaften, die bei
/// einem C-Kriterium deutlich schlechter dastehen als im Grundlauf), zuletzt die C-Kosten. Verglichen wird in dieser
/// Reihenfolge: Ein besserer Plan hat bei gleichem A und B nie mehr C-Verstöße; die Ausreißer entscheiden erst bei gleich
/// vielen C-Verstößen, die Kosten erst bei gleichen Anzahlen.
/// </summary>
/// <param name="Harte">
/// Nicht terminierte, nicht erlaubte Spiele und Spiele an spielfreien Tagen; im Automodus dazu die Verstöße über den harten
/// Grenzen (siehe <paramref name="Ueber"/>).
/// </param>
/// <param name="A">Verstöße der Stufe A (Anzahlen über alle Mannschaften, ein Plan-Kriterium zählt 1).</param>
/// <param name="B">Verstöße der Stufe B.</param>
/// <param name="Ausreisser">C-Ausreißer: Mannschaften × C-Kriterien über dem erlaubten Spielraum (ohne Grundlauf: 0).</param>
/// <param name="CAnzahl">
/// Verstöße der Kriterien der Stufe C (Spieltagslänge und -überlappung mit den zusätzlichen Anzahlen, siehe
/// <c>KernPlan.ZusatzZaehlen</c>).
/// </param>
/// <param name="C">Kosten der Kriterien der Stufe C.</param>
/// <param name="Weich">
/// Verstöße über den weichen Grenzen (Peter, 15.11.2026): zählen nach B und vor den übrigen C-Verstößen – weniger davon, ohne
/// dass A oder B schlechter werden.
/// </param>
/// <param name="Ueber">
/// Der Teil von <paramref name="Harte"/>, der aus Verstößen über harten Grenzen kommt (Grenzen des Staffelleiters und
/// festgelegte Obergrenzen). Sie zählen wie harte Fehler, sind aber keine Spiele ohne gültigen Termin (Peter, 17.11.2026: der
/// Verlauf zeigte sie als „ohne gültigen Termin“, die Qualitätsansicht nicht).
/// </param>
public readonly record struct Stufenwert(int Harte, int A, int B, int Ausreisser, int CAnzahl, double C, int Weich = 0, int Ueber = 0)
{
    /// <summary>Holt die Spiele ohne gültigen Termin (nicht terminiert, nicht erlaubt, an spielfreien Tagen) – ohne die Verstöße über harten Grenzen.</summary>
    public int OhneTermin => Math.Max(0, Harte - Ueber);

    /// <summary>Weniger harte Fehler, dann weniger A- und B-Verstöße, weniger über den weichen Grenzen, weniger C-Verstöße, dann weniger C-Ausreißer, bei gleichen Anzahlen kleinere C-Kosten.</summary>
    /// <param name="andere">Der Vergleichswert.</param>
    /// <returns><c>true</c>, wenn dieser Wert besser ist.</returns>
    public bool IstBesserAls(Stufenwert andere) => Stufenvergleich.Besser(this, andere);

    /// <inheritdoc/>
    public override string ToString() =>
        HarteText() + $"A {A}, B {B}, " + (Weich > 0 ? $"über weichen Grenzen {Weich}, " : string.Empty) + $"C {CAnzahl} ({C:N0})" + (Ausreisser > 0 ? $", C-Ausreißer {Ausreisser}" : string.Empty);

    private string HarteText()
    {
        if (Harte <= 0)
        {
            return string.Empty;
        }

        string davon = Ueber > 0 ? $" (davon über harten Grenzen {Ueber})" : string.Empty;
        return $"H {Harte}{davon}, ";
    }
}
