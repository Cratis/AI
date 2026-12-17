// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers;

/// <summary>Parses and compares configured Kubernetes resource quantities.</summary>
internal static class WorkerResourceQuantity
{
    /// <summary>Tries to parse a configured quantity using the Kubernetes client.</summary>
    /// <param name="value">The configured quantity.</param>
    /// <param name="amount">The quantity in base units, when present and valid.</param>
    /// <returns>Whether the quantity parsed successfully.</returns>
    internal static bool TryParse(string? value, out decimal amount)
    {
        amount = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            amount = new ResourceQuantity(value).ToDecimal();
            return true;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Compares two configured quantities when both parse successfully.</summary>
    /// <param name="left">The first configured quantity.</param>
    /// <param name="right">The second configured quantity.</param>
    /// <returns>Whether the first quantity is greater than the second.</returns>
    internal static bool IsGreater(string? left, string? right) =>
        TryParse(left, out var leftAmount) && TryParse(right, out var rightAmount) && leftAmount > rightAmount;
}
