using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

/// <summary>How many models a configured unit stands for on the table, and on the shelf.</summary>
public static class PhysicalModels
{
    /// <summary>
    /// The models <paramref name="configuration"/> stands for. A character is one model, however
    /// it is mounted and whatever its count says; anything else is its model count.
    /// </summary>
    /// <param name="configuration">The configured unit.</param>
    /// <returns>At least one.</returns>
    public static int PhysicalModelCount(this UnitConfiguration configuration)
    {
        bool isCharacter = configuration.ResolvedUnit.Category.IsCharacterCategory()
            || configuration.TroopType.IsCharacter;
        return isCharacter ? 1 : Math.Max(1, configuration.ModelCount);
    }
}
