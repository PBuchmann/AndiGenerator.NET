// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Die Grenzen je Kriterium: wie viele Verstöße es mindestens bleiben (Peter, 01.01.2027).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>
    /// Ein Fingerabdruck von allem, wovon die Grenzen einer Staffel abhängen: das Modell mit allen Kriterien, die das Programm kennt, und die
    /// Einteilung. Ist er gleich geblieben, gelten die Grenzen früherer Läufe noch.
    /// </summary>
    /// <param name="staffel">Die Staffel (ein bestehender Plan wird ignoriert).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung, nach der gerechnet wird.</param>
    /// <returns>Der Fingerabdruck, oder <c>null</c>, wenn es kein Modell gibt.</returns>
    public static string? Abdruck(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(einteilung);
        var d = new KernDefinition(RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen));
        if (Grund(d) is not null)
        {
            return null;
        }

        var s = new Ligaschranke(d) { straff = true, genauMoeglich = d.Vorgegeben.Length == 0 };
        var ziele = new List<(int Spalte, double Faktor)>();
        foreach (Kostenkriterium k in Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl))
        {
            // Der Faktor trennt die Ziele: Tauschen zwei Kriterien ihre Spalten, ist es nicht dasselbe.
            ziele.AddRange((s.Ziel(k) ?? []).Select(e => (e.Spalte, e.Faktor + (1000 * (1 + (int)k)))));
        }

        string text = $"{s.modell.Fingerabdruck(ziele)}|{einteilung.Text()}|{staffel.Kriteriengrenzen}";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>Meldet eine höhere Grenze; an der Anzeige des Schritts ändert sie nichts.</summary>
    private static void GrenzeMelden(Action<Schrankenfortschritt> fortschritt, IReadOnlyList<Kostenkriterium> kriterien, Func<Kostenkriterium, int> gewicht, int wert, Grenzart art)
    {
        if (kriterien.Count > 0)
        {
            fortschritt(new Schrankenfortschritt("Grenzen", 0, 0, null, NurPlan: true) { Grenze = new Gruppengrenze(kriterien.Distinct().ToDictionary(k => k, gewicht), wert) { Art = art } });
        }
    }

    /// <summary>
    /// Das Modell zu einer Grenze, unabhängig von dem der laufenden Rechnung: So ist es in jedem Lauf dasselbe, und was bewiesen ist, gilt auch
    /// beim nächsten Mal (<see cref="Grenzgedaechtnis"/>). Was das Modell nicht kennt, bleibt frei; die Grenze gilt dann trotzdem.
    /// </summary>
    private static (Ganzzahlmodell Modell, List<(int Spalte, double Faktor)> Ziel) Aufgabenmodell(KernDefinition d, int ohneTermin, Grenzaufgabe aufgabe)
    {
        var s = new Ligaschranke(d) { straff = true };
        s.modell.Zeile(Zusammenfassen(s.ohneTermin.Select(u => (u.Spalte, 1.0))), double.NegativeInfinity, ohneTermin);
        s.genauMoeglich = ohneTermin == 0 && d.Vorgegeben.Length == 0;
        foreach ((IReadOnlyDictionary<Kostenkriterium, int> gewichte, int hoechstens) in aufgabe.Fest)
        {
            List<(int Spalte, double Faktor)> summe = Zusammenfassen(gewichte.OrderBy(g => g.Key).SelectMany(g => (s.Ziel(g.Key) ?? []).Select(e => (e.Spalte, e.Faktor * g.Value))));
            if (summe.Count > 0)
            {
                s.modell.Zeile(summe, double.NegativeInfinity, hoechstens);
            }
        }

        return (s.modell, Zusammenfassen(s.Ziel(aufgabe.Kriterium) ?? []));
    }

    /// <summary>
    /// Hebt für ein Kriterium nach dem anderen die Grenze an, auf einem eigenen Faden neben der Suche. Gemessen in der Verbandsliga Süd-West:
    /// Heimkoppeln nach einer, Pausen nach anderthalb Minuten bewiesen; bei parallelen Spielen und beim Wechsel steigt sie nach zwei bis drei
    /// Minuten kaum noch. Spätere Läufe rechnen an jeder Aufgabe länger als die früheren und kommen so weiter.
    /// </summary>
    private sealed class Grenzlauf : IDisposable
    {
        private static readonly Laufzeitregel Regel = new(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(4), TimeSpan.FromSeconds(45));

        /// <summary>Für sich allein ist ein Ziel meist schnell geklärt.</summary>
        private static readonly Laufzeitregel Kurz = new(TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(20));

        private readonly Task aufgabe;
        private volatile bool ende;

        /// <summary>Beginnt die Rechnung.</summary>
        /// <param name="d">Die Staffel.</param>
        /// <param name="ohneTermin">So viele Spiele bleiben ohne Termin.</param>
        /// <param name="aufgaben">Die Kriterien, das wichtigste zuerst.</param>
        /// <param name="loeser">Der Löser.</param>
        /// <param name="gedaechtnis">Was schon bewiesen ist, oder <c>null</c>.</param>
        /// <param name="aufhoeren">Bricht ab, oder <c>null</c>.</param>
        /// <param name="melden">Bekommt jede höhere Grenze.</param>
        public Grenzlauf(KernDefinition d, int ohneTermin, IReadOnlyList<Grenzaufgabe> aufgaben, ISchrankenloeser loeser, Grenzgedaechtnis? gedaechtnis, Func<bool>? aufhoeren, Action<Grenzaufgabe, int> melden)
        {
            bool Abbrechen() => ende || aufhoeren?.Invoke() == true;
            aufgabe = Task.Run(() =>
            {
                // Erst melden, was schon bekannt ist, dann weiterrechnen, wo noch etwas offen ist.
                var offen = new List<(Grenzaufgabe Aufgabe, Ganzzahlmodell Modell, List<(int Spalte, double Faktor)> Ziel, TimeSpan Bisher)>();
                foreach (Grenzaufgabe a in aufgaben)
                {
                    if (Abbrechen())
                    {
                        return;
                    }

                    (Ganzzahlmodell modell, List<(int Spalte, double Faktor)> ziel) = Aufgabenmodell(d, ohneTermin, a);
                    Grenzeintrag? bekannt = ziel.Count == 0 ? null : gedaechtnis?.Holen(modell.Fingerabdruck(ziel));
                    if (bekannt is not null)
                    {
                        melden(a, bekannt.Wert);
                    }

                    if (ziel.Count > 0 && bekannt is not { Erreicht: true })
                    {
                        offen.Add((a, modell, ziel, bekannt?.Gerechnet ?? TimeSpan.Zero));
                    }
                }

                foreach ((Grenzaufgabe a, Ganzzahlmodell modell, List<(int Spalte, double Faktor)> ziel, TimeSpan bisher) in offen.OrderBy(o => o.Bisher))
                {
                    if (Abbrechen())
                    {
                        return;
                    }

                    Laufzeitregel regel = a.Art == Grenzart.Allein ? Kurz : Regel;
                    regel = new Laufzeitregel(regel.Mindestens, regel.Hoechstens + bisher, regel.Stillstand + (bisher / 2));
                    (int schranke, _, _, _) = Minimieren(modell, ziel, loeser, regel.Hoechstens, aufhoeren: Abbrechen, regel: regel, ohneWarten: true, grenze: wert => melden(a, wert), gedaechtnis: gedaechtnis);
                    melden(a, schranke);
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
