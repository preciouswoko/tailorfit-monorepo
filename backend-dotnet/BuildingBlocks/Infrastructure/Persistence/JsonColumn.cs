using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TailorFit.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Stores a value object as a jsonb column. Changes are detected by comparing the JSON, so replacing the value is enough.</summary>
public static class JsonColumn
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static PropertyBuilder<T> HasJsonConversion<T>(this PropertyBuilder<T> property)
    {
        property.HasConversion(
                value => Serialize(value),
                json => Deserialize<T>(json),
                new ValueComparer<T>(
                    (a, b) => Serialize(a) == Serialize(b),
                    value => Serialize(value).GetHashCode(),
                    value => Deserialize<T>(Serialize(value))))
            .HasColumnType("jsonb");
        return property;
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    private static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
}
