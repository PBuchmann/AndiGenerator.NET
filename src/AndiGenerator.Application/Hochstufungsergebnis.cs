// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Ein Kann-Kriterium, das hochgestuft werden soll (<see cref="Hochstufung"/>).</summary>
/// <param name="Ziel">Die neue Stufe (A oder B).</param>
/// <param name="Vorher">Seine Verstöße jetzt.</param>
/// <param name="Nachher">Seine Verstöße im Plan von HiGHS.</param>
/// <param name="WuenscheVorher">Die Wunschverstöße jetzt.</param>
/// <param name="WuenscheNachher">Die Wunschverstöße im Plan von HiGHS.</param>
public sealed record Hochstufungsergebnis(Stufe Ziel, int Vorher, int Nachher, int WuenscheVorher, int WuenscheNachher);
