// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Persistence.Tests;

public class GewichtungTests
{
    [Theory]
    [InlineData(PlanKostenart.UeberlappungSpieltage)]
    [InlineData(PlanKostenart.LaengeSpieltage)]
    [InlineData(PlanKostenart.UeberlappungLetzterSpieltag)]
    [InlineData(PlanKostenart.LaengeLetzterSpieltag)]
    [InlineData(PlanKostenart.VereinsinterneSpieleAmAnfang)]
    public void Plan_Kostenart_wird_einzeln_gesetzt(PlanKostenart art)
    {
        var ziel = new PlanGewichtungsziel(art);
        Berechnungsoptionen neu = ziel.Setzen(Berechnungsoptionen.Standard, Gewichtung.SehrHoch);

        Assert.Equal(Gewichtung.SehrHoch, ziel.Lesen(neu));
        int geaendert = Enum.GetValues<PlanKostenart>().Count(a => new PlanGewichtungsziel(a).Lesen(neu) != Gewichtung.Normal);
        Assert.Equal(1, geaendert);
    }

    [Fact]
    public void Kostenart_fuer_alle_Mannschaften()
    {
        var ziel = new KostenartGewichtungsziel(MannschaftsKostenart.Sperrtermine);
        Berechnungsoptionen neu = ziel.Setzen(Berechnungsoptionen.Standard, Gewichtung.Wenig);

        Assert.Equal(Gewichtung.Wenig, neu.Fuer(MannschaftsKostenart.Sperrtermine));
        Assert.Equal(Berechnungsoptionen.AnzahlKostenarten - 1, neu.JeKostenart.Count(g => g == Gewichtung.Normal));
        Assert.All(Berechnungsoptionen.Standard.JeKostenart, g => Assert.Equal(Gewichtung.Normal, g));
        Assert.Equal("Sperrtermine", ziel.Beschriftung);
    }

    [Fact]
    public void Mannschaft_wird_bei_Bedarf_angelegt_und_danach_geaendert()
    {
        var gesamt = new MannschaftsGewichtungsziel("4711", "TTC Test");
        var detail = new MannschaftsKostenartGewichtungsziel("4711", "TTC Test", MannschaftsKostenart.DreiTageAbstand);
        Assert.Equal(Gewichtung.Normal, gesamt.Lesen(Berechnungsoptionen.Standard));
        Assert.Equal(Gewichtung.Normal, detail.Lesen(Berechnungsoptionen.Standard));

        Berechnungsoptionen neu = detail.Setzen(Berechnungsoptionen.Standard, Gewichtung.ExtremHoch);
        neu = gesamt.Setzen(neu, Gewichtung.NichtBeruecksichtigen);

        MannschaftsGewichtung eintrag = Assert.Single(neu.Mannschaften);
        Assert.Equal("4711", eintrag.MannschaftsId);
        Assert.Equal(Gewichtung.NichtBeruecksichtigen, eintrag.Gesamt);
        Assert.Equal(Gewichtung.ExtremHoch, eintrag.JeKostenart[(int)MannschaftsKostenart.DreiTageAbstand]);
        Assert.Equal(Berechnungsoptionen.AnzahlKostenarten - 1, eintrag.JeKostenart.Count(g => g == Gewichtung.Normal));
        Assert.Equal(Gewichtung.ExtremHoch, detail.Lesen(neu));
    }

    [Theory]
    [InlineData(new[] { Gewichtung.Normal, Gewichtung.Normal, Gewichtung.Normal }, 0, "")]
    [InlineData(new[] { Gewichtung.Hoch, Gewichtung.SehrWenig, Gewichtung.Normal }, -1, "-1")]
    [InlineData(new[] { Gewichtung.ExtremHoch, Gewichtung.SehrHoch }, 5, "+5")]
    [InlineData(new[] { Gewichtung.ExtremHoch, Gewichtung.NichtBeruecksichtigen, Gewichtung.Hoch }, Gewichtungsanzeige.Ignoriert, "X")]
    public void Anzeige_summiert_wie_das_Original(Gewichtung[] stufen, int wert, string markierung)
    {
        Assert.Equal(wert, Gewichtungsanzeige.Wert(stufen));
        Assert.Equal(markierung, Gewichtungsanzeige.Markierung(Gewichtungsanzeige.Wert(stufen)));
    }

    /// <summary>
    /// Kriterien, die im Original nur Kosten haben, bekommen eine Anzahl (Pausen, zu lange bzw. überlappende Spieltage) – nur,
    /// wenn sie Kosten haben – und zählen bei den C-Verstößen mit.
    /// </summary>
    [Fact]
    public void Spielverteilung_und_Spieltage_bekommen_eine_Anzahl()
    {
        var zellen = Enumerable.Repeat(new Kostenzelle(-1, -1, 0), Berechnungsoptionen.AnzahlKostenarten).ToArray();
        zellen[(int)MannschaftsKostenart.Spielverteilung] = new Kostenzelle(-1, -1, 50);
        var zusatz = new Zusatzverstoesse([2, 1], 3, 4, 1, 0, [], [[], []], []);
        var bewertung = new Planbewertung(0, 0, 0, 0, 10, 20, 0, 30, 0, [MannschaftsKostenart.Spielverteilung], [new("A", zellen, 50, []), new("B", zellen, 50, [])], 0, zusatz);

        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung);

        Assert.Equal(3, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spielverteilung).Anzahl);
        Assert.Equal(3, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spieltaglaenge).Anzahl);
        Assert.Equal(4, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spieltagueberlappung).Anzahl);
        Assert.Equal(1, kriterien.Single(k => k.Kriterium == Kostenkriterium.LetzterSpieltagLaenge).Anzahl);
        Assert.Equal(0, kriterien.Single(k => k.Kriterium == Kostenkriterium.LetzterSpieltagUeberlappung).Anzahl);

        // Je vier Tage zu langer Pausen zählen in der Summe wie ein Verstoß (Peter, 23.12.2026): 3 Tage zählen 1.
        Assert.Equal(1 + 3 + 4 + 1, Stufeneinteilung.Standard.Zaehlen(bewertung).CAnzahl);
    }

    [Fact]
    public void Qualitaet_zaehlt_Verstoesse_je_Kriterium()
    {
        static Kostenzelle[] Zellen(int sperrAnzahl, int sperrGesamt)
        {
            var zellen = Enumerable.Repeat(new Kostenzelle(-1, -1, 0), Berechnungsoptionen.AnzahlKostenarten).ToArray();
            zellen[(int)MannschaftsKostenart.Sperrtermine] = new Kostenzelle(sperrAnzahl, sperrGesamt, sperrAnzahl * 100.0);
            zellen[(int)MannschaftsKostenart.Hallenbelegung] = new Kostenzelle(0, -1, 0);
            return zellen;
        }

        var bewertung = new Planbewertung(
            2e10 + 500,
            0,
            2e10,
            0,
            0,
            0,
            0,
            0,
            0,
            [MannschaftsKostenart.Sperrtermine],
            [
                new Mannschaftsbewertung("A", Zellen(2, 10), 200, []),
                new Mannschaftsbewertung("B", Zellen(1, 5), 100, []),
            ]);

        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung);

        Qualitaetskriterium ohneTermin = kriterien.Single(k => k.Name == "Spiele ohne Termin");
        Assert.Equal(0, ohneTermin.Anzahl);
        Qualitaetskriterium ungueltig = kriterien.Single(k => k.Name == "Spiele mit ungültigem Termin");
        Assert.Equal(2, ungueltig.Anzahl);
        Assert.False(ungueltig.Erfuellt);
        Assert.True(ungueltig.IstPflicht);

        // Standard: Sperrtermine (von Mannschaften mit wenigen) in A (Peter, 15.12.2026).
        Qualitaetskriterium sperr = kriterien.Single(k => k.Kriterium == Kostenkriterium.Sperrtermine);
        Assert.Equal("A6", sperr.Stufe);
        Assert.Equal(3, sperr.Anzahl);
        Assert.Equal(15, sperr.Gesamtzahl);
        Assert.Equal(300.0, sperr.Kosten);

        // Standard: vereinsinterne Spiele am Anfang zuerst (A2), dann Hallenbelegung.
        Assert.Equal(Kostenkriterium.VereinsinterneSpieleAmAnfang, kriterien.Single(k => k.Stufe == "A2").Kriterium);
        Qualitaetskriterium halle = kriterien.Single(k => k.Stufe == "A3");
        Assert.Equal(Kostenkriterium.Hallenbelegung, halle.Kriterium);
        Assert.True(halle.Erfuellt);
        Assert.Null(kriterien.Single(k => k.Stufe == "B3").Anzahl); // Ausweichtermine; „Sperrtermine (viele)“ fehlt ohne solche Mannschaften
        Assert.DoesNotContain(kriterien, k => k.Stufe.StartsWith('C') && k.Name == "Sperrtermine");

        // Eigene Einteilung des Staffelleiters: Sperrtermine als erstes A-Kriterium (nach den harten Fehlern A1).
        Stufeneinteilung eigene = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.Sperrtermine, Stufe.A);
        for (int i = 0; i < 4; i++)
        {
            eigene = eigene.Verschieben(Kostenkriterium.Sperrtermine, -1);
        }

        IReadOnlyList<Qualitaetskriterium> umgestuft = Planqualitaet.Kriterien(bewertung, eigene);
        Assert.Equal("A2", umgestuft.Single(k => k.Kriterium == Kostenkriterium.Sperrtermine).Stufe);
        Assert.Equal("A4", umgestuft.Single(k => k.Kriterium == Kostenkriterium.Hallenbelegung).Stufe);
        Assert.Equal(eigene.Text(), Stufeneinteilung.AusText(eigene.Text()).Text());

        // Nach unten umgestuft kommt ein Kriterium an die erste Stelle der neuen Stufe, nach oben ans Ende.
        Stufeneinteilung runter = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.Hallenbelegung, Stufe.B);
        Assert.Equal(Kostenkriterium.Hallenbelegung, runter.B[0]);
        Stufeneinteilung hoch = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.DreiTageAbstand, Stufe.B);
        Assert.Equal(Kostenkriterium.DreiTageAbstand, hoch.B[^1]);

        // Ziehen und Ablegen: Das Kriterium übernimmt Stufe und Stelle seines Nachbarn; Spieltage bleiben in C.
        Stufeneinteilung abgelegt = Stufeneinteilung.Standard.Platzieren(Kostenkriterium.DreiTageAbstand, Kostenkriterium.Hallenbelegung, davor: false);
        Assert.Equal(Stufe.A, abgelegt.StufeVon(Kostenkriterium.DreiTageAbstand));
        Assert.Equal(abgelegt.Position(Kostenkriterium.Hallenbelegung) + 1, abgelegt.Position(Kostenkriterium.DreiTageAbstand));
        Assert.Same(Stufeneinteilung.Standard, Stufeneinteilung.Standard.Platzieren(Kostenkriterium.Spieltaglaenge, Kostenkriterium.Sperrtermine, davor: true));
    }
}
