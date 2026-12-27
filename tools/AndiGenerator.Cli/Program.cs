// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Cli;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Plandaten;

// Kommandozeile für Tests, Benchmarks und Läufe ohne Oberfläche (MIGRATIONSPLAN E5).
Console.OutputEncoding = System.Text.Encoding.UTF8;

// Lange Läufe nicht vom Energiesparmodus unterbrechen lassen.
Wachhalten.Einschalten();
try
{
    if (args.Length >= 2 && args[0] == "optimieren")
    {
        return await OptimierenBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "bewerten")
    {
        return await BewertenBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "einfach")
    {
        return await EinfachBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "einfachreihe")
    {
        return await EinfachreiheBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "varianten")
    {
        return VariantenBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "szenarien")
    {
        return SzenarienBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "schwerpunkte")
    {
        return SchwerpunkteBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "vergleich")
    {
        return VergleichBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "taeler")
    {
        return TaelerBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "ablauf")
    {
        return AblaufBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length >= 1 && args[0] == "schranke")
    {
        return SchrankeBefehl.Ausfuehren(args[1..]);
    }

    if (args.Length is 2 or 3 && args[0] == "pdftext")
    {
        return PdfTextBefehl.Ausfuehren(args[1], args.Length == 3 ? args[2] : null);
    }

    if (args.Length == 2 && args[0] == "info")
    {
        return InfoBefehl.Ausfuehren(args[1]);
    }
}
catch (Exception ex) when (ex is ClickTtFormatException or PlanDatenFormatException or FormatException or IOException or UnauthorizedAccessException)
{
    await Console.Error.WriteLineAsync("Fehler: " + ex.Message);
    return 2;
}

Console.WriteLine("Aufruf: andigen info <click-TT-Exportdatei.xml>");
Console.WriteLine("        andigen optimieren <click-TT-Exportdatei.xml> [Optionen]   (Hilfe: andigen optimieren --hilfe)");
Console.WriteLine("        andigen bewerten <click-TT-Exportdatei.xml> <Plan> [<Plan> ...] [Optionen]   (Hilfe: andigen bewerten --hilfe)");
Console.WriteLine("        andigen schranke <click-TT-Exportdatei.xml> [Optionen]   (untere Schranke der Stufe A mit HiGHS)");
Console.WriteLine("        andigen szenarien <click-TT-Exportdatei.xml> [Optionen]  (Versuch: Szenarien A + je ein B-Kriterium, dann übriges B)");
Console.WriteLine("        andigen einfach <click-TT-Exportdatei.xml> [Optionen]   (einfacher Modus; Hilfe: andigen einfach)");
Console.WriteLine("        andigen einfachreihe <Ordner oder Dateien> [Optionen]   (einfacher Modus über mehrere Klassen; Hilfe: andigen einfachreihe)");
Console.WriteLine("        andigen varianten <Ordner oder Dateien> [Optionen]   (misst die B-Varianten im Automodus; Hilfe: andigen varianten)");
Console.WriteLine("        andigen ablauf <Dateien> [Optionen]   (vergleicht 3-Tage-Abstand/2 Spiele pro Woche im normalen Modus; Hilfe: andigen ablauf)");
Console.WriteLine("        andigen schwerpunkte <Dateien> [Optionen]   (Pläne zur Wahl wie im normalen Modus; Hilfe: andigen schwerpunkte)");
Console.WriteLine("        andigen vergleich <Dateien> [Optionen]   (Mindestabstand gegen lange Serien; Hilfe: andigen vergleich)");
Console.WriteLine("        andigen taeler <Datei> [Optionen]   (Versuch: viele Grundpläne, kreuzen und nachoptimieren; Hilfe: andigen taeler)");
return 1;
