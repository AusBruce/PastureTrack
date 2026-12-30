namespace PastureTrack.Domain;

/// <summary>A human-assigned identifier, compared ignoring case and surrounding spaces (BR-001, BR-002).</summary>
public readonly record struct BusinessIdentifier
{
    public const int MaxLength = 50;

    private BusinessIdentifier(string value) => Value = value;

    /// <summary>The identifier as entered, without surrounding spaces.</summary>
    public string Value { get; }

    /// <summary>The form that must be unique.</summary>
    public string Normalised => Value.ToUpperInvariant();

    public static BusinessIdentifier Parse(string? input)
    {
        var value = Text.Required(input, nameof(input), MaxLength);
        return new BusinessIdentifier(value);
    }
}
