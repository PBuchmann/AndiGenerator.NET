// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Wie die Ziele seit dem ersten Plan gesunken sind (Seite „Ihr Plan“): je Kriterium die Werte aller Pläne, die die Suche nacheinander
/// für den besten hielt. Ein einzelnes Ziel kann dabei auch steigen, wenn dafür ein wichtigeres sinkt.
/// </summary>
public sealed class Zielverlauf
{
    private readonly Dictionary<Kostenkriterium, List<Zielpunkt>> jeKriterium = [];
    private readonly List<Zielpunkt> ohneTermin = [];
    private IReadOnlyList<Spiel>? letzter;

    /// <summary>Holt den Verlauf der Spiele ohne gültigen Termin.</summary>
    public IReadOnlyList<Zielpunkt> OhneTermin => ohneTermin;

    /// <summary>Nimmt den besten Plan auf; derselbe Plan zählt nur einmal.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="merkmale">Seine Kennzahlen.</param>
    /// <param name="harte">Spiele ohne gültigen Termin.</param>
    /// <param name="zeit">Die Rechenzeit, zu der er gefunden war.</param>
    public void Aufnehmen(IReadOnlyList<Spiel> plan, Planmerkmale merkmale, int harte, TimeSpan zeit)
    {
        ArgumentNullException.ThrowIfNull(merkmale);
        if (ReferenceEquals(plan, letzter))
        {
            return;
        }

        letzter = plan;
        foreach ((Kostenkriterium k, int n) in merkmale.Anzahl)
        {
            if (!jeKriterium.TryGetValue(k, out List<Zielpunkt>? punkte))
            {
                jeKriterium[k] = punkte = [];
            }

            Anhaengen(punkte, new Zielpunkt(zeit, n));
        }

        Anhaengen(ohneTermin, new Zielpunkt(zeit, harte));
    }

    /// <summary>Der Verlauf eines Kriteriums: ein Punkt je Änderung.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Punkte, der älteste zuerst (eine Kopie, denn die Kurve zeigt den Stand von jetzt).</returns>
    public IReadOnlyList<Zielpunkt> Punkte(Kostenkriterium k) => jeKriterium.TryGetValue(k, out List<Zielpunkt>? punkte) ? [.. punkte] : [];

    private static void Anhaengen(List<Zielpunkt> punkte, Zielpunkt neu)
    {
        if (punkte.Count == 0 || punkte[^1].Wert != neu.Wert)
        {
            punkte.Add(neu);
        }
    }
}
