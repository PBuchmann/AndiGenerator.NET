// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Nachoptimieren mit dem Löser (Peter, 29.12.2026 und 01.01.2027): höchstens so viele Verstöße je Kriterium, wie der Klassenleiter verlangt.
/// Danach rechnet er wie sonst, also auch bis zum Beweis, was das mindestens kostet.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>Sucht einen Plan, der die Höchstzahlen einhält, und hält sie fest; die Pflicht steht schon.</summary>
    /// <param name="grenzen">Die Höchstzahlen.</param>
    /// <param name="plaene">Pläne als Startpunkt.</param>
    /// <param name="loeser">Der Löser.</param>
    /// <param name="unmoeglich">Ob bewiesen ist, dass es keinen gibt.</param>
    /// <returns>Der Plan mit allen Hilfsspalten, oder <c>null</c>.</returns>
    private double[]? Einhalten(IReadOnlyDictionary<Kostenkriterium, int> grenzen, IEnumerable<double[]?> plaene, ISchrankenloeser loeser, out bool unmoeglich)
    {
        // Was über einer Höchstzahl liegt, ist zunächst erlaubt und wird gesenkt: So kann jeder Plan der Startpunkt sein.
        var ziel = new List<(int Spalte, double Faktor)>();
        foreach ((Kostenkriterium k, int hoechstzahl) in grenzen.OrderBy(g => g.Key))
        {
            if (Ziel(k) is { Count: > 0 } verstoesse)
            {
                int ueber = modell.Zahl(0, 10_000);
                modell.Zeile([.. Zusammenfassen(verstoesse), (ueber, -1.0)], double.NegativeInfinity, hoechstzahl);
                ziel.Add((ueber, 1.0));
            }
        }

        double[]? start = plaene.OfType<double[]>().Select(p => MitHilfsspalten(p, ziel, loeser, Stockt, ohneWarten: true)).OfType<double[]>().MinBy(w => Wert(ziel, w));
        if (start is null || Wert(ziel, start) > 0.5)
        {
            // Daneben sucht ein Faden den Beweis, dass es keinen gibt; wer zuerst fertig ist, entscheidet.
            int grenze = 0;
            using Dauerlauf? daneben = loeser.Beweiser is { } beweiser
                ? new Dauerlauf(modell.Kopie(), ziel, beweiser, start, aufhoeren, _ => { }, _ => { }, g => Volatile.Write(ref grenze, g), gedaechtnis)
                : null;
            bool Genug() => aufhoeren?.Invoke() == true || Volatile.Read(ref grenze) > 0 || daneben?.Besser(1) is not null;
            (int schranke, _, double[]? werte, bool unloesbar) = Minimieren(modell, ziel, loeser, TimeSpan.FromHours(1), start, Genug, ohneWarten: true);
            unmoeglich = unloesbar || schranke > 0 || Volatile.Read(ref grenze) > 0;
            start = daneben?.Besser(1) ?? werte;
        }
        else
        {
            unmoeglich = false;
        }

        if (start is null || Wert(ziel, start) > 0.5)
        {
            return null;
        }

        modell.Zeile(ziel, double.NegativeInfinity, 0);
        return start;
    }
}
