// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Die Grenzen je Kriterium: wie viele Verstöße es mindestens bleiben (Peter, 01.01.2027).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>Meldet eine höhere Grenze; an der Anzeige des Schritts ändert sie nichts.</summary>
    private static void GrenzeMelden(Action<Schrankenfortschritt> fortschritt, IReadOnlyList<Kostenkriterium> kriterien, Func<Kostenkriterium, int> gewicht, int wert)
    {
        if (kriterien.Count > 0)
        {
            fortschritt(new Schrankenfortschritt("Grenzen", 0, 0, null, NurPlan: true) { Grenze = new Gruppengrenze(kriterien.Distinct().ToDictionary(k => k, gewicht), wert) });
        }
    }

    /// <summary>
    /// Hebt für ein Kriterium nach dem anderen die Grenze an, auf einem eigenen Faden neben der Suche. Gemessen in der Verbandsliga Süd-West:
    /// Heimkoppeln nach einer, Pausen nach anderthalb Minuten bewiesen; bei parallelen Spielen und beim Wechsel steigt sie nach zwei bis drei
    /// Minuten kaum noch.
    /// </summary>
    private sealed class Grenzlauf : IDisposable
    {
        private static readonly Laufzeitregel Regel = new(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(4), TimeSpan.FromSeconds(45));

        private readonly Task aufgabe;
        private volatile bool ende;

        /// <summary>Beginnt die Rechnung.</summary>
        /// <param name="modell">Das Modell (eine eigene Kopie), in dem alles Wichtigere festgehalten ist.</param>
        /// <param name="ziele">Die Kriterien mit ihren Zielen, das wichtigste zuerst.</param>
        /// <param name="loeser">Der Löser.</param>
        /// <param name="aufhoeren">Bricht ab, oder <c>null</c>.</param>
        /// <param name="melden">Bekommt jede höhere Grenze.</param>
        public Grenzlauf(Ganzzahlmodell modell, IReadOnlyList<(Kostenkriterium Kriterium, List<(int Spalte, double Faktor)> Ziel)> ziele, ISchrankenloeser loeser, Func<bool>? aufhoeren, Action<Kostenkriterium, int> melden)
        {
            bool Abbrechen() => ende || aufhoeren?.Invoke() == true;
            aufgabe = Task.Run(() =>
            {
                foreach ((Kostenkriterium k, List<(int Spalte, double Faktor)> ziel) in ziele)
                {
                    if (Abbrechen())
                    {
                        return;
                    }

                    (int schranke, _, _, _) = Minimieren(modell, ziel, loeser, Regel.Hoechstens, aufhoeren: Abbrechen, regel: Regel, ohneWarten: true, grenze: wert => melden(k, wert));
                    melden(k, schranke);
                }
            });
        }

        /// <summary>Wartet, bis alle Grenzen stehen oder abgebrochen wird.</summary>
        public void Abwarten()
        {
            // Die Schranke rechnet auf einem Hintergrund-Thread ohne Synchronisationskontext: Warten blockiert keine Oberfläche.
#pragma warning disable VSTHRD002
            aufgabe.Wait();
#pragma warning restore VSTHRD002
        }

        /// <summary>Beendet die Rechnung und wartet auf sie (höchstens ein paar Zehntelsekunden).</summary>
        public void Dispose()
        {
            ende = true;
            Abwarten();
        }
    }
}
