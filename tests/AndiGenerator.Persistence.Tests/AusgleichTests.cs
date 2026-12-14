// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Der Ausgleich (Peter, 29.11.2026): immer das schlechteste Kriterium drücken, ausgereizte festhalten.</summary>
public sealed class AusgleichTests
{
    private static readonly Stufeneinteilung Einteilung = new([Kostenkriterium.Hallenbelegung], [Kostenkriterium.Sperrtermine], [Kostenkriterium.WechselFenster, Kostenkriterium.DreiTageAbstand]);

    /// <summary>Der schlechteste wird gedrückt, die übrigen werden nicht schlechter; was nicht mehr geht, bleibt fest.</summary>
    [Fact]
    public void Drueckt_immer_das_schlechteste_Kriterium()
    {
        Staffel staffel = Anreicherung.R2();
        var a = new Ausgleich(staffel, Berechnungsoptionen.Standard, Einteilung, TimeSpan.FromSeconds(10), TimeSpan.Zero);
        var werte = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.WechselFenster] = 20, [Kostenkriterium.DreiTageAbstand] = 5 };

        // Beginn: Die langen Serien sind am schlechtesten und muss runter, 3-Tage-Abstand darf nicht steigen; Pflicht und Wünsche bleiben,
        // wie sie eingeteilt sind.
        (Dictionary<Kostenkriterium, int>? g, _) = a.Schritt(werte, TimeSpan.Zero);
        Assert.NotNull(g);
        Assert.Equal(18, g[Kostenkriterium.WechselFenster]);
        Assert.Equal(5, g[Kostenkriterium.DreiTageAbstand]);
        Assert.False(g.ContainsKey(Kostenkriterium.Sperrtermine));
        Assert.False(g.ContainsKey(Kostenkriterium.Hallenbelegung));
        Assert.Equal(Kostenkriterium.WechselFenster, a.Stand().Aktuell);

        // Erreicht: weiter runter.
        werte[Kostenkriterium.WechselFenster] = 18;
        (g, _) = a.Schritt(werte, TimeSpan.FromSeconds(3));
        Assert.Equal(16, g![Kostenkriterium.WechselFenster]);

        // Noch nicht erreicht, die Zeit läuft noch: nichts ändert sich.
        (g, _) = a.Schritt(werte, TimeSpan.FromSeconds(5));
        Assert.Null(g);

        // Zeit um: noch ein kleinerer Schritt (ein Verstoß weniger).
        (g, _) = a.Schritt(werte, TimeSpan.FromSeconds(14));
        Assert.Equal(17, g![Kostenkriterium.WechselFenster]);

        // Auch der gelingt nicht: Die Serien sind ausgereizt (bleibt bei 18), jetzt der 3-Tage-Abstand.
        (g, _) = a.Schritt(werte, TimeSpan.FromSeconds(25));
        Assert.Equal(18, g![Kostenkriterium.WechselFenster]);
        Assert.Equal(4, g[Kostenkriterium.DreiTageAbstand]);
        Assert.Contains(Kostenkriterium.WechselFenster, a.Stand().Ausgereizt);
        Assert.Equal(Kostenkriterium.DreiTageAbstand, a.Stand().Aktuell);

        // Alles ohne Verstöße außer dem ausgereizten: fertig.
        werte[Kostenkriterium.DreiTageAbstand] = 0;
        (_, string? meldung) = a.Schritt(werte, TimeSpan.FromSeconds(27));
        Assert.True(a.Fertig);
        Assert.Contains("fertig", meldung, StringComparison.Ordinal);
    }

    /// <summary>Verringern: Das Kriterium zählt doppelt, der Ausgleich beginnt neu und drückt es zuerst.</summary>
    [Fact]
    public void Bevorzugtes_Kriterium_kommt_zuerst()
    {
        Staffel staffel = Anreicherung.R2();
        var a = new Ausgleich(staffel, Berechnungsoptionen.Standard, Einteilung, TimeSpan.FromSeconds(10), TimeSpan.Zero);
        var werte = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.WechselFenster] = 12, [Kostenkriterium.DreiTageAbstand] = 10 };
        a.Schritt(werte, TimeSpan.Zero);
        Assert.Equal(Kostenkriterium.WechselFenster, a.Stand().Aktuell);

        a.Bevorzugen(Kostenkriterium.DreiTageAbstand);
        (Dictionary<Kostenkriterium, int>? g, _) = a.Schritt(werte, TimeSpan.FromSeconds(3));
        Assert.Equal(Kostenkriterium.DreiTageAbstand, a.Stand().Aktuell);
        Assert.True(g![Kostenkriterium.DreiTageAbstand] < 10);
        Assert.Equal([Kostenkriterium.DreiTageAbstand], a.Stand().Bevorzugt);

        // Ein Wunsch der Vereine kommt nur dazu, wenn er verringert werden soll (dann innerhalb der Wünsche).
        var b = new Ausgleich(staffel, Berechnungsoptionen.Standard, Einteilung, TimeSpan.FromSeconds(10), TimeSpan.Zero);
        var mitWunsch = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Sperrtermine] = 4, [Kostenkriterium.WechselFenster] = 12 };
        b.Schritt(mitWunsch, TimeSpan.Zero);
        Assert.Equal(Kostenkriterium.WechselFenster, b.Stand().Aktuell);
        b.Bevorzugen(Kostenkriterium.Sperrtermine);
        b.Bevorzugen(Kostenkriterium.Sperrtermine);
        (g, _) = b.Schritt(mitWunsch, TimeSpan.FromSeconds(3));
        Assert.Equal(Kostenkriterium.Sperrtermine, b.Stand().Aktuell);
        Assert.Equal(3, g![Kostenkriterium.Sperrtermine]);
    }
}
