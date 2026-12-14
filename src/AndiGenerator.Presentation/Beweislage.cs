// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was über den besten Plan bis jetzt bekannt ist: seine Verstöße und die Untergrenzen von HiGHS.</summary>
/// <param name="SummeA">Verstöße gegen Muss-Kriterien (mit Spielen ohne Termin).</param>
/// <param name="UntenA">Bewiesene Untergrenze der Muss-Verstöße, oder <c>null</c>.</param>
/// <param name="SummeB">Verstöße gegen Soll-Kriterien.</param>
/// <param name="UntenB">Bewiesene Untergrenze der Soll-Verstöße (nur bei bestmöglichen Muss-Kriterien), oder <c>null</c>.</param>
/// <param name="HighsFertig">HiGHS hat seine Rechnungen abgeschlossen.</param>
/// <param name="SucheFertig">Die ganze Suche ist beendet.</param>
public sealed record Beweislage(int SummeA, int? UntenA, int SummeB, int? UntenB, bool HighsFertig, bool SucheFertig)
{
    /// <summary>Holt einen Wert, der angibt, ob die Muss-Kriterien bestmöglich sind (alle erfüllt oder die Untergrenze erreicht).</summary>
    public bool ABest => SummeA == 0 || (UntenA is int u && SummeA <= u);

    /// <summary>Holt einen Wert, der angibt, ob die Soll-Kriterien bestmöglich sind (alle erfüllt oder die Untergrenze erreicht).</summary>
    public bool BBest => SummeB == 0 || (UntenB is int u && SummeB <= u);
}
