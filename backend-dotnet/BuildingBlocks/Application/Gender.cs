namespace TailorFit.BuildingBlocks.Application;

/// <summary>
/// Whether clothes are cut for a man or a woman (a boy or a girl). Recorded on accounts and on each measurement profile;
/// null means nobody has said yet, which is never guessed from a name or relationship.
/// </summary>
public enum Gender
{
    Male,
    Female
}

public static class Genders
{
    public static readonly string InvalidMessage = $"gender must be one of {string.Join(", ", Enum.GetNames<Gender>())}.";

    /// <summary>Parses an optional gender in any letter case (null or blank gives null). Returns false when it is unknown.</summary>
    public static bool TryParse(string? raw, out Gender? gender)
    {
        gender = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        foreach (var value in Enum.GetValues<Gender>())
        {
            if (!string.Equals(value.ToString(), raw.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            gender = value;
            return true;
        }
        return false;
    }
}
