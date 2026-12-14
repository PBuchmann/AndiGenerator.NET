// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;

namespace AndiGenerator.Engine.Referenz;

/// <summary>Ergebnis der Bewertung eines Plans (Inhalt des Kosten-Tabs im Original).</summary>
/// <param name="Gesamtkosten">Gesamtkosten (Original <c>CalculateKosten(-1)</c>).</param>
/// <param name="NichtTerminiert">Kosten nicht terminierter Spiele.</param>
/// <param name="UngueltigeSpiele">Kosten ungültiger Spiele.</param>
/// <param name="SpieleAnSpielfreienTagen">Kosten für Spiele an spielfreien Tagen.</param>
/// <param name="UeberlappungSpieltage">Überlappung der Spieltage.</param>
/// <param name="LaengeSpieltage">Länge der Spieltage.</param>
/// <param name="UeberlappungLetzterSpieltag">Überlappung des letzten Spieltags.</param>
/// <param name="LaengeLetzterSpieltag">Länge des letzten Spieltags.</param>
/// <param name="VereinsinterneSpieleAmAnfang">Vereinsinterne Spiele am Anfang.</param>
/// <param name="SichtbareKostenarten">Spalten der Kostentabelle (Original <c>HasValuesForType</c>).</param>
/// <param name="Mannschaften">Zeilen der Kostentabelle in der Reihenfolge des Originals.</param>
/// <param name="VereinsinterneAnzahl">
/// Spiele gegen fremde Vereine vor einem vereinsinternen Spiel derselben Runde (Original <c>getTeamsNotAtBegin</c>).
/// </param>
/// <param name="Zusatz">Anzahlen der Kriterien, die im Original nur Kosten haben (Spielverteilung, Spieltage).</param>
public sealed record Planbewertung(
    double Gesamtkosten,
    double NichtTerminiert,
    double UngueltigeSpiele,
    double SpieleAnSpielfreienTagen,
    double UeberlappungSpieltage,
    double LaengeSpieltage,
    double UeberlappungLetzterSpieltag,
    double LaengeLetzterSpieltag,
    double VereinsinterneSpieleAmAnfang,
    IReadOnlyList<MannschaftsKostenart> SichtbareKostenarten,
    IReadOnlyList<Mannschaftsbewertung> Mannschaften,
    int VereinsinterneAnzahl = 0,
    Zusatzverstoesse? Zusatz = null)
{
    /// <summary>
    /// Verstöße Wechsel H/A einer Mannschaft mit dem steigend gezählten Zuschlag (Automodus, Qualität, Kostenansicht).
    /// Der Zuschlag entsteht nur, wo schon Verstöße sind; die Kosten bleiben unverändert.
    /// </summary>
    /// <param name="t">Index der Mannschaft in <see cref="Mannschaften"/>.</param>
    /// <returns>Anzahl; 0, wenn die Mannschaft keine Verstöße hat.</returns>
    public int WechselAnzahl(int t)
    {
        int anzahl = Math.Max(0, Mannschaften[t].JeKostenart[(int)MannschaftsKostenart.WechselHeimAuswaerts].Anzahl);
        return anzahl + (anzahl > 0 && Zusatz?.Wechselzuschlag is { } z && t < z.Count ? z[t] : 0);
    }

    /// <summary>
    /// Verstöße Abstand Hin-/Rückspiel einer Mannschaft, wie Automodus und Qualitätsansicht zählen (Peter, 28.11.2026): die Gegner,
    /// bei denen Hin- und Rückspiel mehr als zwei Spiele vom Ideal entfernt liegen (<see cref="Zusatzverstoesse.HinRueckAusserhalb"/>);
    /// ohne Zusatzzählung wie das Original.
    /// </summary>
    /// <param name="t">Index der Mannschaft in <see cref="Mannschaften"/>.</param>
    /// <returns>Anzahl.</returns>
    public int AbstandAnzahl(int t) => Zusatz?.HinRueckAusserhalb is { } h && t < h.Count
        ? h[t]
        : Math.Max(0, Mannschaften[t].JeKostenart[(int)MannschaftsKostenart.AbstandHeimAuswaerts].Anzahl);

    /// <summary>Verstöße einer Kostenart einer Mannschaft, wie Automodus und Qualitätsansicht zählen (Wechsel und Abstand H/A anders als das Original).</summary>
    /// <param name="t">Index der Mannschaft.</param>
    /// <param name="art">Die Kostenart.</param>
    /// <returns>Anzahl (mindestens 0).</returns>
    public int Anzahl(int t, MannschaftsKostenart art) => art switch
    {
        MannschaftsKostenart.WechselHeimAuswaerts => WechselAnzahl(t),
        MannschaftsKostenart.AbstandHeimAuswaerts => AbstandAnzahl(t),
        _ => Math.Max(0, Mannschaften[t].JeKostenart[(int)art].Anzahl),
    };
}
