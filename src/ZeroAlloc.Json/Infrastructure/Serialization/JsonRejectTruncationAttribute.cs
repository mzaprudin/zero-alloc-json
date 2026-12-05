namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>Rejects JSON strings that exceed a writable FixedString member's UTF-8 capacity.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class JsonRejectTruncationAttribute : Attribute
{
}
