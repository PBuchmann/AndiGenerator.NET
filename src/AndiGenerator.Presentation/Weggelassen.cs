// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>Ein Kriterium, das der Staffelleiter nicht zählen lässt.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Name">Sein Name.</param>
/// <param name="ZaehlenCommand">Lässt es wieder zählen.</param>
public sealed record Weggelassen(Kostenkriterium Kriterium, string Name, IRelayCommand ZaehlenCommand);
