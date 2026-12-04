namespace TailorFit.Modules.Compliance.Domain;

/// <summary>The person to contact if something happens to the user. One per user; saving again replaces it.</summary>
public sealed class NextOfKin
{
    private NextOfKin() { }

    public string UserId { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string Relationship { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Returns the error to show when a field is missing or invalid, otherwise null.</summary>
    public static string? Validate(string? fullName, string? relationship, string? phoneNumber, string? address)
    {
        if (!ComplianceValues.Text(fullName, ComplianceValues.MaxNameLength))
            return $"fullName is required (max {ComplianceValues.MaxNameLength} characters).";
        if (!ComplianceValues.Text(relationship, ComplianceValues.MaxRelationshipLength))
            return $"relationship is required (max {ComplianceValues.MaxRelationshipLength} characters).";
        if (ComplianceValues.Phone(phoneNumber) is null)
            return "phoneNumber must include the country code, for example +2348012345678.";
        if (!ComplianceValues.Text(address, ComplianceValues.MaxAddressLength))
            return $"address is required (max {ComplianceValues.MaxAddressLength} characters).";
        return null;
    }

    /// <summary>Call <see cref="Validate"/> first.</summary>
    public static NextOfKin Create(string userId, string fullName, string relationship, string phoneNumber, string address, DateTimeOffset now)
    {
        var kin = new NextOfKin { UserId = userId };
        kin.Update(fullName, relationship, phoneNumber, address, now);
        return kin;
    }

    /// <summary>Call <see cref="Validate"/> first.</summary>
    public void Update(string fullName, string relationship, string phoneNumber, string address, DateTimeOffset now)
    {
        FullName = fullName.Trim();
        Relationship = relationship.Trim();
        PhoneNumber = ComplianceValues.Phone(phoneNumber)!;
        Address = address.Trim();
        UpdatedAtUtc = now;
    }
}
