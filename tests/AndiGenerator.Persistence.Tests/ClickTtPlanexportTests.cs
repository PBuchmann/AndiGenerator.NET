// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Persistence.ClickTt;

namespace AndiGenerator.Persistence.Tests;

public class ClickTtPlanexportTests
{
    [Fact]
    public void Plan_steht_als_bestehender_Spielplan_in_der_Datei_und_der_Rest_bleibt()
    {
        string quelle = Directory.GetFiles(Testdaten.Ordner, "*.xml").Order(StringComparer.Ordinal).First(ClickTtLeser.IstClickTtDatei);
        ClickTtStaffel original = ClickTtLeser.Lesen(quelle);
        string a = original.Mannschaften[0].Name;
        string b = original.Mannschaften[1].Name;
        var hin = new DateTime(2026, 9, 5, 18, 30, 0, DateTimeKind.Unspecified);
        var rueck = new DateTime(2027, 1, 16, 14, 0, 0, DateTimeKind.Unspecified);
        string ziel = Path.Combine(Path.GetTempPath(), "andigen-planexport-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            ClickTtPlanexport.Schreiben(quelle, ziel, [(hin, a, b), (null, b, a), (rueck, b, a)]);

            ClickTtStaffel gelesen = ClickTtLeser.Lesen(ziel);
            Assert.Equal(
                [new ClickTtSpiel(hin, a, b, string.Empty), new ClickTtSpiel(rueck, b, a, string.Empty)],
                gelesen.BestehenderSpielplan.Select(s => s with { Halle = string.Empty }));
            Assert.Equal(original.Name, gelesen.Name);
            Assert.Equal(original.Mannschaften.Select(m => m.Name), gelesen.Mannschaften.Select(m => m.Name));
        }
        finally
        {
            File.Delete(ziel);
        }
    }
}
