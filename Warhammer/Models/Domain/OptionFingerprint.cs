using System.Globalization;
using System.Text;
using Warhammer.Models.Json;

namespace Warhammer.Models.Domain;

/// <summary>
/// A short, stable digest of what a unit's option list offers and in which order: each option's
/// type, role and upgrade, and its choices' names, sub-options included. Saved picks and pins are
/// positions in that list, so when the digest changes they may point at something else. Points
/// are left out: a price change moves no position.
/// </summary>
public static class OptionFingerprint
{
    private const ulong FnvOffsetBasis = 14695981039346656037;
    private const ulong FnvPrime = 1099511628211;

    /// <summary>The digest of <paramref name="options"/>, as 16 hex digits.</summary>
    /// <param name="options">The unit's options, in book order.</param>
    /// <returns>The same text for the same options on every run and machine.</returns>
    public static string Of(IReadOnlyList<UnitOption>? options)
    {
        StringBuilder layout = new();
        AppendOptions(layout, options);

        // FNV-1a, written out because string.GetHashCode differs per process.
        ulong hash = FnvOffsetBasis;
        foreach (byte value in Encoding.UTF8.GetBytes(layout.ToString()))
        {
            hash ^= value;
            hash *= FnvPrime;
        }

        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static void AppendOptions(StringBuilder layout, IReadOnlyList<UnitOption>? options)
    {
        foreach (UnitOption option in options ?? [])
        {
            layout.Append(option.Type).Append('|')
                .Append(option.Role).Append('|')
                .Append(option.Upgrade).Append('|');
            foreach (OptionChoice choice in option.Choices ?? [])
            {
                layout.AppendJoin('&', choice.Name).Append('/');
            }

            layout.Append('[');
            AppendOptions(layout, option.SubOptions);
            layout.Append("]\n");
        }
    }
}
