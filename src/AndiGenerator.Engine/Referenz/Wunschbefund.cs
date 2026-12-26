// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Referenz;

/// <summary>Was die Prüfung der gemeldeten Wünsche zu einem Thema gefunden hat (<see cref="Wunschpruefung"/>).</summary>
/// <param name="Loesbar">Ob jeder einzelne Wunsch für sich noch erfüllbar ist (dann ist es nur schwierig); sonst bleibt sicher etwas offen.</param>
/// <param name="Titel">Das Thema, z. B. „Mehr Heimkoppeln gewünscht, als es Heimspiele gibt“.</param>
/// <param name="Erklaerung">Was das für den Plan heißt.</param>
/// <param name="Einzelheiten">Die betroffenen Mannschaften, je eine Zeile.</param>
public sealed record Wunschbefund(bool Loesbar, string Titel, string Erklaerung, IReadOnlyList<string> Einzelheiten);
